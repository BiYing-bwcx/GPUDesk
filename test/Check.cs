using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace GPUDesk {
 class Check {
    public static void Assert(bool ok,string msg){if(!ok)throw new Exception(msg);Console.WriteLine("PASS "+msg);}
    [STAThread] public static int Main(string[] args){
        try{
            TerminalAssets.Register();
            System.Windows.Media.RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
            SessionLogin.VaultFile=Path.GetFullPath("test/vault-fixture.dat");
            return RunTests(args);
        }
        catch(Exception e){Console.WriteLine(e.GetType().Name+" "+e.Message+"\n"+e.StackTrace);return 1;}
    }
    static int RunTests(string[] args){
        if(args.Length>0&&args[0]=="terminal")return VerifyTerminal();
        var envelope=Environment.GetEnvironmentVariable(SessionLogin.Envelope);
        if(envelope!=null)return SessionLogin.Answer(Environment.GetEnvironmentVariable("GPUDESK_PROMPT"),string.Join(" ",args),envelope);
        if(Environment.GetEnvironmentVariable("GPUDESK_PROMPT")!=null && Environment.GetEnvironmentVariable("GPUDESK_LOCAL_TEST")=="1"){
            using(var output=new StreamWriter(Console.OpenStandardOutput(),new System.Text.UTF8Encoding(false))){
                output.NewLine="\n";output.WriteLine("local-test-only");
            }
            return 0;
        }
        if(args.Length>0 && args[0]=="ssh"){
            var s=new Server{Host="127.0.0.1",User="fixture",Port=args[1]};
            using(var c=new Connection(s)){
                try{c.Fetch(false).GetAwaiter().GetResult();throw new Exception("unexpected login");}
                catch(IOException e){c.Report(e.Message,false);}
                Assert(c.FirstContact&&c.Manual&&c.Detail.Contains("Host key verification failed"),"unknown host error preserved");
                File.WriteAllText("test/fixture_hosts","[127.0.0.1]:"+args[1]+" ssh-rsa "+args[2]+"\n");
                try{c.Fetch(false).GetAwaiter().GetResult();throw new Exception("unexpected login");}
                catch(IOException e){c.Report(e.Message,false);}
                Assert(!c.FirstContact&&c.Manual&&c.Detail.Contains("Permission denied"),"password required, not a pipe error");
                var d=c.Fetch(true).GetAwaiter().GetResult();
                Assert(d.Cards.Count==2 && d.Cards[0].Jobs.Count==1 && d.Idle==1,"card mapping");
                Assert(d.Procs["456"].User=="alice" && d.Disks.First().Path=="/mnt/lab data","username and mount");
                Assert(c.Fetch(false).GetAwaiter().GetResult().Cards[1].Temp==51,"SSH connection reused");
                Assert(c.Fetch(true).GetAwaiter().GetResult().Cards[1].Temp==50,"reconnect with password");
            }
            File.WriteAllText("test/fixture_hosts","");
            var config=new Settings();config.Servers.Add(s);
            SessionLogin.Load(config);
            using(var c=new Connection(s)){
                Assert(c.Fetch(false).GetAwaiter().GetResult().Cards.Count==2,"one-time sign-in and new host");
                Assert(SessionLogin.Take(s.Target)==null,"one-time credential consumed");
            }
        }
        if(args.Length==0){
            var auth=new Settings();
            var fixture=new Server{Host="fixture.invalid",User="example",Port="22"};
            auth.Servers.Add(fixture);
            var blob=SessionLogin.Protect(fixture.Target,"local-test-only");
            using(var channel=new SessionLogin.Attempt()){
                SessionLogin.Attempt.Send(channel.Name,blob);
                Assert(channel.Read()==blob,"encrypted prompt handoff");
            }
            SessionLogin.Commit(fixture.Target,blob);
            SessionLogin.LoadVault(auth);
            Assert(SessionLogin.Saved(fixture.Target)==blob&&!File.ReadAllText(SessionLogin.VaultFile).Contains("local-test-only"),"encrypted restart");
            var next=SessionLogin.Protect(fixture.Target,"changed-test-only");
            Assert(Connection.Options(fixture,true,next).EnvironmentVariables[SessionLogin.Envelope]==next&&SessionLogin.Saved(fixture.Target)==blob,"candidate separate from saved password");
            SessionLogin.Commit(fixture.Target,next);
            SessionLogin.LoadVault(auth);
            for(int i=0;i<2;i++)Assert(Connection.Options(fixture,false).EnvironmentVariables[SessionLogin.Envelope]==next,"reusable saved login");
            SessionLogin.Forget(fixture.Target);
            SessionLogin.LoadVault(auth);
            Assert(SessionLogin.Saved(fixture.Target)==null,"forget survives restart");
            Assert(!SessionLogin.PasswordPrompt("Enter passphrase for key:")&&!SessionLogin.PasswordPrompt("OTP:")&&SessionLogin.PasswordPrompt("user@host's password: "),"only remember SSH passwords");
            var failed=new Connection(new Server());
            Assert(Connection.RetryDelay(86400,0)==86400&&Connection.RetryDelay(86400,1)==10&&Connection.RetryDelay(86400,6)==300,"network retry independent of sample interval");
            failed.Report("WARNING: REMOTE HOST IDENTIFICATION HAS CHANGED!\nHost key verification failed.",false);
            Assert(failed.KeyChanged&&failed.Manual&&!failed.FirstContact,"key change blocks auto-retry");
            failed.Report("ssh: connect to host example port 22: Permission denied",false);
            Assert(!failed.Manual&&!failed.KeyChanged,"network failure distinct from login failure");
            var data=Sample.Parse("@@GPU\n0, GPU-a, NVIDIA RTX, 0, 6, 8192, [N/A], 30\n@@APP\n@@APP_ERR\n@@PS\n345 abc 2.5 2000 python\n@@DISK\n/dev/vda 1048576 524288 524288 50% /");
            Assert(data.Idle==0&&!data.JobsOk&&data.Cards[0].Temp<0&&data.Disks.Count==1,"unknown process occupancy");
            Assert(Sample.Parse("@@NO_GPU\n@@DISK\n/dev/vda 4096 2048 2048 50% /").Disks.Count==1,"disk independent of GPU");
            var settings=new Settings();
            Settings.FileName=Path.GetFullPath("test/config.json");
            settings.Servers.Add(new Server{Host="test",Name="测试",Port="23"});
            settings.Save();settings.Save();Assert(Settings.Load().Servers[0].Name=="测试","configuration roundtrip");
            bool bad=false;
            try{new Server{Host="-oBadOption"}.Validate();}catch{bad=true;}
            Assert(bad,"reject invalid host");
            var app=new Application();
            var d=new Desk(new Settings(),true);
            Draw(d,1320,865,"preview");
            Draw(d,990,745,"test/narrow");
            Assert(ContainsText(d,"team-alpha *")&&ContainsText(d,"lab@gpu-a.example"),"inferred label and sidebar target");
            var testProc=new Proc{User="boot"};
            testProc.Attribute("/mnt/raid/team-beta/train",new[]{new Volume{Path="/mnt"},new Volume{Path="/mnt/raid"}});
            Assert(testProc.Display=="team-beta *","longest mount");
            testProc.Attribute("/data2/x/lab",new Volume[0]);
            Assert(testProc.Display=="x *","data mount fallback");
            testProc.Attribute("/home/boot",new Volume[0]);
            Assert(testProc.Display=="boot","unresolved cwd");
            testProc.User="alice";testProc.Attribute("/data2/team-alpha",new Volume[0]);
            Assert(testProc.Display=="alice","preserve non-shared username");
            var jobs=Sample.Parse("@@GPU\n0, GPU-A, RTX, 1, 10, 8192, 32, 9\n@@APP\nGPU-A, 1, 5\nGPU-A, 2, 5\nGPU-A, 3, 5\n@@PS\n1 user 0 1 python\n2 root 0 1 python\n3 boot 0 1 python\n@@CWD\n1 @/data2/team-alpha\n2 !denied\n3 /models/project/run\n@@DISK\n/dev/test 10 5 5 50% /models");
            Assert(jobs.Procs["1"].Display=="team-alpha *"&&jobs.Procs["1"].Mapped,"GPU mount mapping");
            Assert(jobs.Procs["2"].Display=="root"&&jobs.Procs["3"].Display=="boot","shared GPU account fallback");
            Click(d,"全部收起");
            Draw(d,1100,720,"test/folded");
            Assert(!Contents(d,"GPU 0"),"fold all");
            Click(d,"全部展开");Assert(Contents(d,"GPU 0"),"expand all");
            Click(d,"空闲卡数 ↕");Assert(Contents(d,"空闲卡数 ↓"),"idle sort");
            Assert(Desc((DependencyObject)d.Content).OfType<System.Windows.Controls.TextBlock>().First(x=>x.Text.StartsWith("GPU ")&&x.Text.Length==5).Text=="GPU 2","idle card first");
            Click(d,"空闲卡数 ↓");Assert(Contents(d,"空闲卡数 ↑"),"reverse sort");
            Click(d,"重置");Assert(Contents(d,"占用卡数 ↕"),"reset sort");
            Draw(new Desk(new Settings(),false),1120,720,"test/empty");
            var custom=new Desk(settings,true);
            Draw(custom,1030,720,"test/custom");
            var controls=Desc((DependencyObject)custom.Content).OfType<System.Windows.Controls.ComboBox>();
            var rate=controls.Single(x=>x.Name=="IntervalValue");
            var units=controls.Single(x=>x.Name=="IntervalUnit");
            Assert(rate.IsEditable&&rate.Text=="1"&&units.Text=="小时","default one hour");
            rate.Text="0.5";Click(custom,"应用");
            Assert(Settings.Load().Seconds==1800,"fractional hour");
            units.SelectedIndex=1;rate.Text="1.5";Click(custom,"应用");
            Assert(Settings.Load().Seconds==129600&&settings.Days,"one and a half days");
            foreach(var value in new[]{"","0","-1","0.001","abc","366","99999999999"}){
                rate.Text=value;Click(custom,"应用");
                Assert(Settings.Load().Seconds==129600,"reject input ["+value+"]");
            }
            rate.Text="1.5";Click(custom,"应用");
            Toggle(custom,"AutoRefresh");Assert(!Settings.Load().AutoRefresh,"disabled persists");
            Toggle(custom,"StartOnLogin");Assert(Startup.Enabled&&!settings.AutoRefresh,"independent switches (mock startup)");
            Toggle(custom,"StartOnLogin");Assert(!Startup.Enabled,"startup off (mock)");
            var restored=new Desk(Settings.Load(),true);
            Draw(restored,990,745,"test/custom");
            var restoredBoxes=Desc((DependencyObject)restored.Content).OfType<System.Windows.Controls.ComboBox>();
            Assert(restoredBoxes.Any(b=>b.Text=="1.5")&&restoredBoxes.Any(b=>b.Text=="天"),"restored interval and unit");
            Toggle(restored,"AutoRefresh");Assert(Settings.Load().AutoRefresh,"re-enable");
            File.WriteAllText(Settings.FileName,"{\"Seconds\":5,\"Servers\":[{\"Name\":\"old\",\"Host\":\"lab\"}]}");
            Assert(Settings.Load().Period=="1 小时"&&Settings.Load().Servers[0].Host=="lab","migrate short interval, retain hosts");
            File.WriteAllText(Settings.FileName,"{\"Seconds\":7200}");
            Assert(Settings.Load().Period=="2 小时","migrate compatible interval");
            settings.Save();
            Click(d,"GPU 进程  4");
            Draw(d,1150,705,"test/gpu");
            var search=Desc(d.Content as DependencyObject).OfType<System.Windows.Controls.TextBox>().Single(t=>t.TemplatedParent==null);
            search.Text="demo01";
            Assert(Contents(d,"demo01")&&!Contents(d,"demo02"),"filter by user");
            search.Clear();
            Click(d,"系统进程");
            Draw(d,1150,705,"test/processes");
            Assert(Contents(d,"sshd")&&Contents(d,"root"),"host process owner");
            Click(d,"磁盘空间");
            Draw(d,1150,705,"test/disk");
            Assert(Contents(d,"614.4 GiB")&&Contents(d,"/models"),"all hosts mount free space");
            Click(d,"跨机排名");Assert(Contents(d,"按服务器分组"),"all disks ranking");
            Click(d,"总容量 ↕");Draw(d,1120,720,"test/ranking");
            Assert(Desc((DependencyObject)d.Content).OfType<System.Windows.Controls.TextBlock>().First(x=>x.Text.StartsWith("/")).Text=="/data","largest volume first");
            Click(d,"SSH 终端");Draw(d,1120,720,"test/terminal");
            Assert(Contents(d,"连接终端"),"terminal tab");
            Assert(Pty.Arguments(new Server{Host="lab",Port="2222",User="test"}).EndsWith("-p 2222 -l test lab"),"terminal target");
        }
        return 0;
    }
    static int VerifyTerminal(){
        var app=new Application();
        var window=new Window{Width=820,Height=490,ShowInTaskbar=false,ShowActivated=true,Opacity=1,WindowStyle=WindowStyle.ToolWindow};
        string state="waiting";
        var terminal=new Terminal(new Server{Host="terminal-fixture"},s=>state=s);
        window.Content=terminal.View;
        int rc=1;
        window.Loaded+=async (o,e)=>{
            try{
                for(int i=0;i<120&&state!="已结束"&&!state.Contains("失败");i++)await System.Threading.Tasks.Task.Delay(125);
                Console.WriteLine(state+" "+terminal.TestError);
                await System.Threading.Tasks.Task.Delay(1500);
                Assert(state=="已结束","terminal process lifecycle");
                rc=0;
            }catch(Exception ex){Console.WriteLine(ex);}
            finally{terminal.Dispose();window.Close();}
        };
        app.Run(window);return rc;
    }
    static System.Collections.Generic.IEnumerable<DependencyObject> Desc(DependencyObject obj){
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(obj);i++){
            var child=VisualTreeHelper.GetChild(obj,i);
            yield return child;
            foreach(var x in Desc(child))yield return x;
        }
    }
    static bool Contents(Desk d,string text){
        ((FrameworkElement)d.Content).UpdateLayout();
        return Desc((DependencyObject)d.Content).OfType<System.Windows.Controls.TextBlock>().Any(t=>t.Text==text);
    }
    static bool ContainsText(Desk d,string text){
        ((FrameworkElement)d.Content).UpdateLayout();
        return Desc((DependencyObject)d.Content).OfType<System.Windows.Controls.TextBlock>().Any(t=>t.Text!=null&&t.Text.Contains(text));
    }
    static void Toggle(Desk d,string name){
        var b=Desc((DependencyObject)d.Content).OfType<System.Windows.Controls.Button>().Single(a=>a.Name==name);
        b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
    }
    static void Click(Desk d,string text){
        var button=Desc((DependencyObject)d.Content).OfType<System.Windows.Controls.Button>().First(b=>(b.Content as string)==text);
        button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
    }
    static void Draw(Desk d,int w,int h,string path){
        var target=(FrameworkElement)d.Content;
        target.Measure(new Size(w,h));target.Arrange(new Rect(0,0,w,h));target.UpdateLayout();
        var bm=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);bm.Render(target);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bm));
        using(var f=File.Create(path+".png"))enc.Save(f);
    }
 }
}

