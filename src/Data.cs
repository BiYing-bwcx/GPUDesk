using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Web.Script.Serialization;

namespace GPUDesk {
 public class Server {
    public string Name="", Host="", User="", Port="", Key="";
    public string Target { get { return (User==""?"":User+"@")+Host+(Port==""?"":":"+Port); } }
    public void Validate(){
        if(!Regex.IsMatch(Host,@"^[a-zA-Z0-9_][a-zA-Z0-9_.:-]{0,252}$|^:[0-9a-fA-F:]+$"))
            throw new Exception("请输入有效的主机名、IP 或 SSH 别名。用户名与端口请分开填写。");
        if(User!="" && !Regex.IsMatch(User,@"^[a-zA-Z0-9_][a-zA-Z0-9_.@-]{0,126}$")) throw new Exception("用户名格式不正确。");
        int n;
        if(Port!="" && (!Regex.IsMatch(Port,@"^\d{1,5}$") || !int.TryParse(Port,out n) || n<1 || n>65535)) throw new Exception("端口应在 1 到 65535 之间。");
        if(Key!="" && (!Path.IsPathRooted(Key) || Key.IndexOfAny(new[]{'"','\r','\n','%'})>=0 || !File.Exists(Key))) throw new Exception("请选择可读的私钥文件，路径不能含有 %。");
        if(String.IsNullOrWhiteSpace(Name)) Name=Host;
    }
 }
 public class Settings {
    public List<Server> Servers=new List<Server>();
    public decimal Interval=1m;
    public bool Days=false, AutoRefresh=true;
    [ScriptIgnore] public string Amount {get{return Interval.ToString("0.##",CultureInfo.InvariantCulture);}}
    [ScriptIgnore] public string Period {get{return Amount+(Days?" 天":" 小时");}}
    [ScriptIgnore] public int Seconds {get{return (int)(Interval*(Days?86400:3600));}}
    public static bool ValidInterval(decimal value,bool days){
        return value>=0.01m&&value<=(days?365:8760)&&decimal.Round(value,2)==value;
    }
    public static string FileName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GPUDesk","servers.json");
    public static Settings Load(){
        if(!File.Exists(FileName))return new Settings();
        var json=File.ReadAllText(FileName);
        var serializer=new JavaScriptSerializer();
        var s=serializer.Deserialize<Settings>(json);
        if(s==null||s.Servers==null||s.Servers.Any(a=>a==null)) throw new Exception("服务器列表损坏");
        var fields=serializer.Deserialize<Dictionary<string,object>>(json);
        if(!fields.ContainsKey("Interval")&&fields.ContainsKey("Seconds")){
            int old;
            if(int.TryParse(Convert.ToString(fields["Seconds"]),out old))s.Interval=old/3600m;
            s.Days=false;
        }
        if(!ValidInterval(s.Interval,s.Days)){s.Interval=1m;s.Days=false;}
        return s;
    }
    public void Save(){
        Directory.CreateDirectory(Path.GetDirectoryName(FileName));
        string t=FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
        File.WriteAllText(t,new JavaScriptSerializer().Serialize(this));
        if(File.Exists(FileName)) File.Replace(t,FileName,null); else File.Move(t,FileName);
    }
 }
 class Proc {
    public string Id,User,Name,Cpu,OwnerPath;
    public bool OnGpu,Mapped;
    public double Ram;
    static readonly Regex shared=new Regex(@"^(boot|user|root)$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex dataRoot=new Regex(@"^/data[0-9]*(?=/|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex dataMount=new Regex(@"/data[0-9]*$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    public bool SharedGpu {get{return OnGpu&&shared.IsMatch(User);}}
    public string Unresolved="未取得可用的数据盘一级目录";
    public string Display {get{
        if(OwnerPath!=null)return OwnerPath.Substring(OwnerPath.LastIndexOf('/')+1)+" *";
        // Never replace the real SSH account with an error label.  If the
        // data-disk lookup is inconclusive, keep the original boot/user/root
        // account so the row remains truthful and actionable.
        return User;
    }}
    public string Identity {get{
        if(OwnerPath!=null)return (Mapped?"挂载映射 ":"工作目录 ")+OwnerPath+" · 系统账号 "+User;
        return SharedGpu?"系统账号 "+User:User;
    }}
    public void Attribute(string cwd,IEnumerable<Volume> volumes){
        OwnerPath=null;
        Mapped=false;
        Unresolved="未取得可用的数据盘一级目录";
        if(!shared.IsMatch(User)||String.IsNullOrEmpty(cwd)||cwd.EndsWith(" (deleted)",StringComparison.Ordinal))return;
        if(!OnGpu){
            string mount0=volumes.Select(v=>v.Path).Where(x=>x!="/"&&cwd.StartsWith(x+"/",StringComparison.Ordinal))
                .OrderByDescending(x=>x.Length).FirstOrDefault();
            if(mount0==null){
                var m=Regex.Match(cwd,@"^/data\d*(?=/)",RegexOptions.IgnoreCase);
                if(!m.Success)return;
                mount0=m.Value;
            }
            var part0=cwd.Substring(mount0.Length+1).Split('/')[0];
            if(String.IsNullOrWhiteSpace(part0)||part0.StartsWith(".")||part0.Any(char.IsControl))return;
            OwnerPath=mount0+"/"+part0;
            return;
        }
        if(cwd=="!denied"){Unresolved="当前 SSH 账号无权读取工作目录，保留系统账号";return;}
        if(cwd=="!ambiguous"){Unresolved="工作目录存在多个数据盘映射，保留系统账号";return;}
        if(cwd.StartsWith("@/",StringComparison.Ordinal)){Mapped=true;cwd=cwd.Substring(1);}
        Unresolved="工作目录不在可用的数据盘个人目录下，保留系统账号";
        // /data1/Alice may itself be mounted. It must still resolve to Alice,
        // never the project name or a nested directory named data.
        var root=dataRoot.Match(cwd);
        string mount=root.Success?root.Value:volumes.Select(v=>v.Path.TrimEnd('/'))
            .Where(x=>dataMount.IsMatch(x)&&cwd.StartsWith(x+"/",StringComparison.Ordinal))
            .OrderBy(x=>x.Length).FirstOrDefault();
        if(mount==null||cwd.Length<=mount.Length+1)return;
        var part=cwd.Substring(mount.Length+1).Split('/')[0];
        if(String.IsNullOrWhiteSpace(part)||part=="."||part==".."||part.Any(char.IsControl)||shared.IsMatch(part))return;
        OwnerPath=mount+"/"+part;
    }
 }
 class Job { public string Pid,Uuid; public double Mb; }
 class Card {
    public string Id,Uuid,Model;
    public double Util,Used,Total,Temp,Power;
    public List<Job> Jobs=new List<Job>();
    public bool Idle {get{return Jobs.Count==0 && Util>=0 && Util<5 && Used>=0 && Used<256;}}
 }
 class Volume {
    public string Path, Device;
    public double Total,Free,Percent;
 }
 class Sample {
    public List<Card> Cards=new List<Card>();
    public List<Volume> Disks=new List<Volume>();
    public Dictionary<string,Proc> Procs=new Dictionary<string,Proc>();
    public List<string> Warnings=new List<string>();
    public bool JobsOk=true;
    public DateTime At=DateTime.Now;
    public int Idle {get{return JobsOk ? Cards.Count(c=>c.Idle):0;}}
    static double Number(string s){
        double d;
        return double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out d)&&d>=0&&!double.IsInfinity(d)?d:-1;
    }
    static readonly Regex disk=new Regex(@"^(.+?)\s+(\d+)\s+(\d+)\s+(-?\d+)\s+(\d+)%\s+(.+)$");
    static readonly Regex process=new Regex(@"^(\d+)\s+(\S+)\s+(\S+)\s+(\d+)\s+(.+)$");
    public static Sample Parse(string raw){
        var s=new Sample();
        var apps=new List<Job>();
        var paths=new Dictionary<string,string>();
        string section="";
        bool gpuError=false, appSeen=false, diskError=false, missing=false;
        foreach(string row in raw.Split('\n')){
            string l=row.Trim();
            if(l=="")continue;
            if(l.StartsWith("@@")){
                section=l;
                if(l=="@@APP")appSeen=true;
                if(l=="@@NO_GPU")missing=true;
                if(l=="@@GPU_ERR")gpuError=true;
                if(l=="@@APP_ERR")s.JobsOk=false;
                if(l=="@@DISK_ERR")diskError=true;
                continue;
            }
            if(section=="@@GPU"){
                var f=l.Split(',').Select(x=>x.Trim()).ToArray();
                if(f.Length<8||Number(f[0])<0){gpuError=true;continue;}
                int i=f.Length-5;
                s.Cards.Add(new Card{Id=f[0],Uuid=f[1],Model=string.Join(", ",f.Skip(2).Take(i-2)).Replace("NVIDIA ",""),
                    Util=Number(f[i]),Used=Number(f[i+1]),Total=Number(f[i+2]),Temp=Number(f[i+3]),Power=Number(f[i+4])});
            }else if(section=="@@APP"){
                var f=l.Split(',').Select(x=>x.Trim()).ToArray();
                if(f.Length!=3||Number(f[1])<0){s.JobsOk=false;continue;}
                apps.Add(new Job{Uuid=f[0],Pid=f[1],Mb=Number(f[2])});
            }else if(section=="@@PS"){
                Match m=process.Match(l);
                if(m.Success){
                    var g=m.Groups;
                    s.Procs[g[1].Value]=new Proc{Id=g[1].Value,User=g[2].Value,Cpu=g[3].Value,Ram=Number(g[4].Value)/1024,Name=g[5].Value};
                }
            }else if(section=="@@CWD"){
                int sep=l.IndexOf(' ');
                if(sep>0&&l.Length>sep+1)paths[l.Substring(0,sep)]=l.Substring(sep+1);
            }else if(section=="@@DISK"){
                Match m=disk.Match(l);
                if(m.Success){
                    var g=m.Groups;
                    if(Number(g[2].Value)>0)s.Disks.Add(new Volume{Path=g[6].Value,Device=g[1].Value,Total=Number(g[2].Value)/1048576,Free=Math.Max(0,Number(g[4].Value))/1048576,Percent=Number(g[5].Value)});
                }
            }
        }
        foreach(var a in apps){
            var c=s.Cards.FirstOrDefault(x=>x.Uuid==a.Uuid);
            if(c==null){s.JobsOk=false;continue;}
            c.Jobs.Add(a);
            Proc proc;
            if(s.Procs.TryGetValue(a.Pid,out proc))proc.OnGpu=true;
        }
        // The owner lookup uses a stricter directory rule for GPU jobs.
        foreach(var path in paths){
            Proc proc;
            if(s.Procs.TryGetValue(path.Key,out proc))proc.Attribute(path.Value,s.Disks);
        }
        s.JobsOk=s.JobsOk&&appSeen&&!gpuError&&!missing;
        if(missing)s.Warnings.Add("未找到 nvidia-smi");
        else if(gpuError||s.Cards.Count==0)s.Warnings.Add("显卡查询失败或无可见设备");
        if(!s.JobsOk&&s.Cards.Count>0)s.Warnings.Add("GPU 进程信息不完整");
        if(s.Procs.Count==0)s.Warnings.Add("无法读取进程表，请检查 ps 权限");
        if(diskError||s.Disks.Count==0)s.Warnings.Add("远端 df 没有返回有效挂载点");
        return s;
    }
 }
}
