using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace GPUDesk {
 class Connection : IDisposable {
    public Server Info;
    public Sample Data;
    public bool Busy,Demo,Manual;
    public string Error="";
    public string Detail="";
    public bool FirstContact,KeyChanged;
    public DateTime Next {get; private set;}
    DateTime completed;
    int failures;
    internal static int RetryDelay(int seconds,int count){
        return count<=0?seconds:Math.Min(seconds,Math.Min(300,10<<Math.Min(5,count-1)));
    }
    public void Schedule(int seconds){
        if(completed==DateTime.MinValue)return;
        Next=completed.AddSeconds(RetryDelay(seconds,failures));
    }
    public bool Due(){
        if(Busy||Manual||disposed)return false;
        if(Next<=DateTime.UtcNow)return true;
        if(!Live)return false;
        lock(gate){
            if(child!=null&&!child.HasExited)return false;
        }
        Error="SSH 会话已中断。";
        return true;
    }
    public bool Live {get{return Data!=null&&Error=="";}}
    public Connection(Server s){Info=s;}
    volatile bool disposed;
    Process child;
    readonly object gate=new object();
    static string Probe(){
        using(var r=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("probe.sh")))
            return r.ReadToEnd().Replace("\r","")+"\n";
    }
    internal static ProcessStartInfo Options(Server s,bool interactive,string replacement=null,string channel=null){
        s.Validate();
        string ssh=Path.Combine(Environment.SystemDirectory,@"OpenSSH\ssh.exe");
        if(!File.Exists(ssh))throw new Exception("请在 Windows 可选功能中安装 OpenSSH 客户端。");
        string args="-T -o ClearAllForwardings=yes -o ForwardAgent=no -o ForwardX11=no -o PermitLocalCommand=no -o ConnectTimeout=10 -o ServerAliveInterval=12 -o ServerAliveCountMax=2 -o NumberOfPasswordPrompts=1 ";
        var one=interactive?null:SessionLogin.Take(s.Target);
        var envelope=replacement??one??(interactive?null:SessionLogin.Saved(s.Target));
        if(envelope!=null)args+="-o BatchMode=no -o PreferredAuthentications=password -o StrictHostKeyChecking="+(one!=null?"accept-new":interactive?"ask":"yes")+" ";
        else args+=interactive?"-o BatchMode=no -o StrictHostKeyChecking=ask ":"-o BatchMode=yes -o StrictHostKeyChecking=yes ";
        if(s.Port!="")args+="-p "+s.Port+" ";
        if(s.User!="")args+="-l "+s.User+" ";
        if(s.Key!="")args+="-o IdentitiesOnly=yes -i \""+s.Key+"\" ";
#if TEST
        if(Environment.GetEnvironmentVariable("GPUDESK_LOCAL_TEST")=="1")args+="-F none -o UserKnownHostsFile=test/fixture_hosts ";
#endif
        var psi=new ProcessStartInfo(ssh,args+s.Host+" sh -c 'echo GPUDESK_READY; exec sh -s'"){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardError=true,
            RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
        };
        psi.EnvironmentVariables.Remove(SessionLogin.Envelope);
        psi.EnvironmentVariables.Remove(SessionLogin.Channel);
        if(channel!=null)psi.EnvironmentVariables[SessionLogin.Channel]=channel;
        if(interactive||envelope!=null){
            if(envelope!=null)psi.EnvironmentVariables[SessionLogin.Envelope]=envelope;
            psi.EnvironmentVariables["SSH_ASKPASS"]=Assembly.GetExecutingAssembly().Location;
            psi.EnvironmentVariables["SSH_ASKPASS_REQUIRE"]="force";
            psi.EnvironmentVariables["DISPLAY"]="GPUDesk";
            psi.EnvironmentVariables["GPUDESK_PROMPT"]=s.Target;
        }
        return psi;
    }
    void CloseChild(){
        lock(gate){
            if(child==null)return;
            try{
                if(!child.HasExited){
                    child.StandardInput.Close();
                    if(!child.WaitForExit(150))child.Kill();
                }
            }catch{try{child.Kill();}catch{}}
            try{child.Dispose();}catch{}
            child=null;
        }
    }
    public void Dispose(){disposed=true; CloseChild();}
    sealed class Diagnostics {
        readonly StringBuilder lines=new StringBuilder();
        public void Append(object sender,DataReceivedEventArgs e){
            if(String.IsNullOrWhiteSpace(e.Data))return;
            lock(lines){
                lines.AppendLine(e.Data.Trim());
                if(lines.Length>8192)lines.Remove(0,lines.Length-8192);
            }
        }
        public string Read(){
            lock(lines)return lines.ToString().Trim();
        }
    }
    Diagnostics diagnostics;
    internal void Report(string raw,bool interactive){
        Detail=raw.Trim();
        string msg=Detail.ToLowerInvariant();
        Manual=false;FirstContact=false;KeyChanged=false;
        if(msg.Contains("identification has changed")||msg.Contains("offending ")||msg.Contains("key has changed")||msg.Contains("revoked host key")){
            Manual=true;KeyChanged=true;
            Error="主机指纹已更改或被吊销。请先联系管理员核实，客户端已停止自动重试。";
        }else if(msg.Contains("host key verification failed")||msg.Contains("host key is known")){
            Manual=true;FirstContact=true;
            Error="尚未验证服务器身份。点击「核对指纹」，与管理员确认后再登录。";
        }else if(msg.Contains("connection timed out")||msg.Contains("operation timed out")||msg.Contains("no route to host")||msg.Contains("network is unreachable")){
            Error="无法连接服务器，请检查内网或 VPN、地址及端口。";
        }else if(msg.Contains("connection refused")){
            Error="服务器拒绝连接，请检查 SSH 服务和端口。";
        }else if(msg.Contains("connect to host")&&msg.Contains("permission denied")){
            Error="网络连接被拒绝，请检查本机网络权限和防火墙。";
        }else if(msg.Contains("permission denied")||msg.Contains("authentication failed")||msg.Contains("too many authentication")){
            Manual=true;
            Error=interactive?"SSH 认证未通过，请核对账号、密码或私钥。":"自动登录未通过，请点「登录」重新验证或在「管理密码」中更新密码。";
        }else{
            Manual=interactive||msg.Contains("私钥");
            Error=Detail;
        }
    }
    static async Task<string> ReadLine(Process p){
        var line=await p.StandardOutput.ReadLineAsync();
        if(line==null)throw new EndOfStreamException();
        return line;
    }
    async Task<Sample> Collect(bool interactive,string replacement,string channel){
        if(interactive)CloseChild();
        Process p;
        bool fresh;
        lock(gate){
            if(disposed)throw new OperationCanceledException();
            fresh=child==null||child.HasExited;
            if(fresh){
                CloseChild();
                diagnostics=new Diagnostics();
                child=Process.Start(Options(Info,interactive,replacement,channel));
                child.ErrorDataReceived+=diagnostics.Append;
                child.BeginErrorReadLine();
            }
            p=child;
        }
        try{
            if(fresh){
                // Wait for an authenticated remote shell before writing to ssh's input pipe.
                while((await ReadLine(p)).Trim()!="GPUDESK_READY"){}
            }
            return await Snapshot(p,fresh);
        }catch(IOException e){
            if(p.WaitForExit(1200))p.WaitForExit();
            string reason=diagnostics.Read();
            if(reason=="")reason=fresh?"SSH 会话在采集开始前关闭，请检查登录方式及远程 sh 权限。":"SSH 会话已中断，请重新连接。";
            throw new IOException(reason,e);
        }
    }
    static async Task<Sample> Snapshot(Process p,bool fresh){
        byte[] bytes=Encoding.ASCII.GetBytes((fresh?Probe():"")+"snapshot\n");
        await p.StandardInput.BaseStream.WriteAsync(bytes,0,bytes.Length);
        await p.StandardInput.BaseStream.FlushAsync();
        var data=new StringBuilder();
        bool started=false;
        while(true){
            string line=await ReadLine(p);
            if(line=="@@BEGIN"){started=true;continue;}
            if(!started)continue;
            if(line=="@@END")return Sample.Parse(data.ToString());
            if(data.Length>16*1024*1024)throw new InvalidDataException("采集数据过大。");
            data.AppendLine(line);
        }
    }
    public async Task<Sample> Fetch(bool interactive,string replacement=null,string channel=null){
        try{
            var run=Collect(interactive,replacement,channel);
            if(await Task.WhenAny(run,Task.Delay(interactive?150000:40000))!=run){
                CloseChild();
                try{await run;}catch{}
                throw new TimeoutException("连接或采集超时");
            }
            return await run;
        }catch{ CloseChild(); throw; }
    }
    public void Update(Dispatcher ui,Func<int> interval,Action render,bool interactive,string replacement=null){
        if(Busy||Demo||disposed)return;
        Busy=true;
        if(interactive){Manual=false;Error=Detail="";FirstContact=KeyChanged=false;}
        Task.Run(async delegate{
            Sample result=null;string error="";
            try{
                using(var attempt=interactive&&replacement==null?new SessionLogin.Attempt():null){
                    result=await Fetch(interactive,replacement,attempt==null?null:attempt.Name);
                    if(attempt!=null)replacement=attempt.Read();
                }
            }
            catch(Exception ex){error=ex.Message;}
            if(disposed||ui.HasShutdownStarted)return;
            await ui.InvokeAsync(new Action(delegate{
                if(disposed)return;
                Busy=false;
                if(result!=null){
                    Data=result;Manual=FirstContact=KeyChanged=false;Error=Detail="";
                    try{SessionLogin.Commit(Info.Target,replacement);}
                    catch(Exception ex){System.Windows.MessageBox.Show(Info.Name+" 已连接，但未能保存密码。\n"+ex.Message,"GPUDesk");}
                }else Report(error,interactive);
                failures=result==null&&!Manual?Math.Min(6,failures+1):0;
                completed=DateTime.UtcNow;
                Schedule(interval());
                render();
            }));
        });
    }
 }
}
