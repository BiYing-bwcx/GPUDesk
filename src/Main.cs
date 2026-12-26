using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Collections.Generic;
using System.Globalization;
using Forms=System.Windows.Forms;
using DrawingIcon=System.Drawing.Icon;

namespace GPUDesk {
 partial class Desk : UI {
    Settings cfg;
    List<Connection> hosts=new List<Connection>();
    List<Connection> samples=Example.Make();
    IEnumerable<Connection> Active { get{return demo?samples:hosts;} }
    Connection selected;
    bool demo;
    int page;
    StackPanel actions=Stack(true),nav=Stack(),summary=Stack(),body=Stack(),tabs=Stack();
    ScrollViewer scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    Button example;
    Forms.NotifyIcon tray;
    bool exiting;
    TextBlock status=T("",12,Muted);
    TextBox query=Field();
    TextBlock hint=T("搜索用户、PID 或进程名",13,Muted);
    DispatcherTimer ticker=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
    public Desk(Settings settings,bool preview){
        cfg=settings;demo=preview;
        hosts=cfg.Servers.Select(x=>new Connection(x)).ToList();
        Title="GPUDesk   ·   服务器监控";
        Width=Math.Min(1350,SystemParameters.WorkArea.Width);Height=Math.Min(860,SystemParameters.WorkArea.Height);
        MinWidth=760;MinHeight=505;
        var shell=GridOf(239,-1);shell.Background=B(Bg);Content=shell;
        SizeChanged+=(o,e)=>{double scale=Math.Min(1,Math.Max(.69,(ActualWidth-18)/1020));shell.LayoutTransform=new ScaleTransform(scale,scale);};
        var left=new DockPanel{Background=B(Navy)};Put(shell,left,0);
        var logo=Stack(true);
        var mark=new System.Windows.Shapes.Path{Data=Geometry.Parse("M0,15 L6,15 10,4 16,24 21,10 24,15 30,15"),Stroke=B("#56E5C6"),StrokeThickness=2.6,StrokeLineJoin=PenLineJoin.Round,VerticalAlignment=VerticalAlignment.Center};
        logo.Children.Add(mark);Gap(logo,10);logo.Children.Add(T("GPUDesk",22,White,true));
        DockItem(left,Box(logo,Navy,0,22,23));
        var foot=Stack();
        example=Btn("",()=>{demo=!demo;Select(null);}, "#233D5D",White);
        bool onLogin=false;string startupError=null;
        try{onLogin=Startup.Enabled;}catch(Exception ex){startupError=ex.Message;}
        var startup=Switch("开机自启",onLogin,true,value=>{
            try{Startup.Set(value);return value;}
            catch(Exception ex){MessageBox.Show(this,"无法更改开机自启设置。\n"+ex.Message,"GPUDesk");return !value;}
        });
        startup.IsEnabled=startupError==null;
        startup.ToolTip=startupError??"当前 Windows 用户登录时打开 GPUDesk";
        foot.Children.Add(Btn("管理密码",ManagePasswords,"#233D5D",White));Gap(foot,8);
        foot.Children.Add(startup);Gap(foot,10);
        foot.Children.Add(example);Gap(foot,14);
        foot.Children.Add(T("SSH   /   服务器监控     v1.8",12,Soft));
        DockItem(left,Box(foot,Navy,0,16,20),Dock.Bottom);
        left.Children.Add(new ScrollViewer{Content=nav,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(12,4,12,8)});
        var main=new DockPanel{Margin=new Thickness(24,20,24,12)};Put(shell,main,1);
        var header=GridOf(-1,0,12,0,8,0,12,0);
        Put(header,T("资源总览",24,Ink,true),0);
        var rate=new ComboBox{IsEditable=true,IsTextSearchEnabled=false,Name="IntervalValue",
            Text=cfg.Amount,Padding=new Thickness(7,6,7,6),Width=84,VerticalContentAlignment=VerticalAlignment.Center,
            ToolTip="可输入小数，例如 0.5 小时。按回车或点击应用确认。"};
        var units=new ComboBox{ItemsSource=new[]{"小时","天"},SelectedIndex=cfg.Days?1:0,Name="IntervalUnit",
            Padding=new Thickness(7,6,7,6),Width=72,VerticalContentAlignment=VerticalAlignment.Center};
        Action presets=()=>{
            string text=rate.Text;
            rate.ItemsSource=units.SelectedIndex==1?new[]{"1","2","3","7","14","30"}:new[]{"0.5","1","2","4","6","12","24"};
            rate.Text=text;
        };
        presets();units.SelectionChanged+=(o,e)=>presets();
        var interval=Stack(true);
        interval.Children.Add(T("每",13,Muted));Gap(interval,6);interval.Children.Add(rate);
        Gap(interval,6);interval.Children.Add(units);Gap(interval,8);
        var error=Para("请输入正数，最多两位小数，上限为 8760 小时或 365 天。",Red);
        error.Visibility=Visibility.Collapsed;error.HorizontalAlignment=HorizontalAlignment.Right;
        Func<bool> apply=()=>{
            decimal n;bool days=units.SelectedIndex==1;
            if(!decimal.TryParse(rate.Text.Trim(),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out n)||!Settings.ValidInterval(n,days)){
                error.Visibility=Visibility.Visible;return false;
            }
            error.Visibility=Visibility.Collapsed;
            bool changed=n!=cfg.Interval||days!=cfg.Days;
            cfg.Interval=n;cfg.Days=days;rate.Text=cfg.Amount;
            if(changed){
                foreach(var h in hosts)h.Schedule(cfg.Seconds);
                Save();Render();Tick();
            }
            return true;
        };
        rate.PreviewKeyDown+=(o,e)=>{
            if(rate.IsDropDownOpen)return;
            if(e.Key==System.Windows.Input.Key.Enter){apply();e.Handled=true;}
            if(e.Key==System.Windows.Input.Key.Escape){units.SelectedIndex=cfg.Days?1:0;rate.Text=cfg.Amount;error.Visibility=Visibility.Collapsed;e.Handled=true;}
        };
        interval.Children.Add(Btn("应用",()=>apply(),"#DCEAFF",Blue,11));
        var auto=Switch("自动刷新",cfg.AutoRefresh,false,value=>{
            if(value&&!apply())return false;
            cfg.AutoRefresh=value;Save();
            if(value)Refresh();else Render();
            return value;
        });
        auto.ToolTip="开启后立即刷新并按间隔采集。关闭后可手动刷新。";
        Put(header,auto,1);
        Put(header,interval,3);Put(header,Btn("立即刷新",Refresh),5);
        Put(header,Btn("＋  添加服务器",()=>Edit(null),Blue,White,16),7);
        DockItem(main,header);
        DockItem(main,error);
        summary.Margin=new Thickness(0,18,0,14);DockItem(main,summary);
        var toolbar=GridOf(-1,0);
        Put(toolbar,tabs,0);
        var finder=GridOf(-1);Put(toolbar,finder,1);query.Width=200;query.ToolTip="搜索用户名、PID 或进程名";
        Put(finder,query,0);
        hint.Margin=new Thickness(12,0,4,0);hint.IsHitTestVisible=false;Put(finder,hint,0);
        hint.Visibility=Visibility.Collapsed;
        query.TextChanged+=(o,e)=>{hint.Visibility=query.Text==""?query.Visibility:Visibility.Collapsed;offsets.Clear();scroll.ScrollToTop();RenderBody();};
        DockItem(main,toolbar);toolbar.Margin=new Thickness(0,0,0,9);
        DockItem(main,actions);
        var work=new Grid();work.Children.Add(scroll);work.Children.Add(terminalPage);
        status.Margin=new Thickness(0,9,0,0);DockItem(main,status,Dock.Bottom);
        scroll.Content=body;main.Children.Add(work);
        ticker.Tick+=(o,e)=>Tick();Loaded+=(o,e)=>{ticker.Start();Tick();};
        Closed+=(o,e)=>{ticker.Stop();if(tray!=null){tray.Visible=false;tray.Dispose();}CloseTerminals();foreach(var h in hosts)h.Dispose();};
        Render();
    }
    public void EnableTray(){
        if(tray!=null)return;
        tray=new Forms.NotifyIcon();
        try{tray.Icon=DrawingIcon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);}catch{}
        tray.Text="GPUDesk 服务器监控";
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add("打开 GPUDesk",null,(s,e)=>ShowFromTray());
        menu.Items.Add("立即刷新",null,(s,e)=>Refresh());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出 GPUDesk",null,(s,e)=>ExitFromTray());
        tray.ContextMenuStrip=menu;
        tray.MouseDoubleClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left)ShowFromTray();};
        tray.Visible=true;
        Closing+=(s,e)=>{
            if(exiting)return;
            e.Cancel=true;Hide();
            try{tray.ShowBalloonTip(1200,"GPUDesk","程序仍在后台运行，可从系统托盘打开。",Forms.ToolTipIcon.Info);}catch{}
        };
    }
    void ShowFromTray(){
        Show();
        if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
        Activate();
    }
    void ExitFromTray(){
        exiting=true;
        Close();
        if(Application.Current!=null)Application.Current.Shutdown();
    }
    bool Save(){
        cfg.Servers=hosts.Select(x=>x.Info).ToList();
        try{cfg.Save();return true;}catch(Exception e){MessageBox.Show(this,"设置未能保存。\n"+e.Message,"GPUDesk");return false;}
    }
    void ForgetUnused(string target){
        if(hosts.Any(x=>x.Info.Target==target))return;
        try{SessionLogin.Forget(target);}
        catch(Exception e){MessageBox.Show(this,"旧登录凭据清除失败。\n"+e.Message,"GPUDesk");}
    }
    void Edit(Connection h){
        var info=Editor(h==null?null:h.Info);
        if(info==null)return;
        var c=new Connection(info);
        if(hosts.Any(x=>x!=h&&x.Info.Target==info.Target)){MessageBox.Show(this,"此账号、地址和端口已存在。","GPUDesk");return;}
        if(h!=null&&!ReleaseTerminal(h))return;
        if(h==null)hosts.Add(c);else hosts[hosts.IndexOf(h)]=c;
        if(!Save()){
            if(h==null)hosts.Remove(c);else hosts[hosts.IndexOf(c)]=h;
            cfg.Servers=hosts.Select(x=>x.Info).ToList();return;
        }
        if(h!=null){h.Dispose();folded.Remove(h);ForgetUnused(h.Info.Target);}
        demo=false;selected=terminalTarget=null;page=0;
        c.Update(Dispatcher,()=>cfg.Seconds,Render,SessionLogin.Saved(info.Target)==null);
        Render();scroll.ScrollToTop();
    }
    void Remove(Connection h){
        if(MessageBox.Show(this,"从本机移除「"+h.Info.Name+"」和保存的密码？\n"+h.Info.Target+"\n不会删除服务器上的数据。","移除服务器",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        if(!ReleaseTerminal(h))return;
        int index=hosts.IndexOf(h);hosts.Remove(h);
        if(!Save()){hosts.Insert(index,h);cfg.Servers=hosts.Select(x=>x.Info).ToList();return;}
        h.Dispose();folded.Remove(h);ForgetUnused(h.Info.Target);Select(null);
    }
    void Connect(Connection h){h.Update(Dispatcher,()=>cfg.Seconds,Render,true);Render();}
    void Tick(){
        if(!cfg.AutoRefresh||demo)return;
        bool changed=false;
        foreach(var h in hosts)if(h.Due()){
            h.Update(Dispatcher,()=>cfg.Seconds,Render,false);
            changed=true;
        }
        if(changed)Render();
    }
    internal void Refresh(){
        if(!demo)foreach(var h in hosts)if(!h.Manual)h.Update(Dispatcher,()=>cfg.Seconds,Render,false);
        Render();
    }
    void Select(Connection h){selected=h;if(h!=null)folded.Remove(h);terminalTarget=h;offsets.Clear();scroll.ScrollToTop();Render();Tick();}
    void Tab(int i){page=i;if(i==4&&selected!=null)terminalTarget=selected;scroll.ScrollToTop();Render();}
    Button NavItem(Connection h){
        bool picked=h==selected;
        var b=Btn("",()=>Select(h),picked?"#233D5D":Navy,picked?White:Soft,12);
        var g=GridOf(16,-1,0);
        Put(g,T(h==null?"≡":"●",h==null?17:10,h==null?White:h.Live?"#4DDFC0":h.Error!=""?"#F2AA77":Soft,true),0);
        var meta=Stack();meta.VerticalAlignment=VerticalAlignment.Center;
        meta.Children.Add(T(h==null?"全部服务器":h.Info.Name,14,picked?White:"#D0DEEE",true));
        if(h!=null){
            Gap(meta,2);
            meta.Children.Add(T(h.Info.Target,12,picked?"#D2E6FF":Soft));
        }
        Put(g,meta,1);
        var amount=T(h==null?Active.Count().ToString():h.Live?h.Data.Cards.Count+" 卡":"",12,Soft);
        amount.VerticalAlignment=VerticalAlignment.Top;Put(g,amount,2);
        b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.Content=g;b.Height=h==null?40:56;b.ToolTip=h==null?"汇总所有连接":h.Info.Target;
        return b;
    }
    static Border Metric(string label,string value,string color,string note){
        var a=Stack();a.Children.Add(T(label,13,Muted));Gap(a,3);
        var line=Stack(true);line.Children.Add(T(value,26,color,true));Gap(line,9);line.Children.Add(T(note,12,Muted));
        a.Children.Add(line);return Box(a,White,10,16,11);
    }
    IEnumerable<Connection> Scope {get{return selected==null?Active:new[]{selected};}}
    public void Render(){
        nav.Children.Clear();nav.Children.Add(NavItem(null));Gap(nav,25);
        var caption=T(demo?"演示主机":"我的服务器",12,Soft,true);caption.Margin=new Thickness(12,0,0,10);nav.Children.Add(caption);
        foreach(var h in OrderHosts(Active))nav.Children.Add(NavItem(h));
        example.Content=demo?"退出演示":"查看演示";
        var list=Scope.ToList();var online=list.Where(x=>x.Live).Select(x=>x.Data).ToList();
        summary.Children.Clear();
        var stats=GridOf(-1,12,-1,12,-1,12,-1);
        int jobs=online.Sum(s=>s.Cards.Sum(c=>c.Jobs.Count));
        int warn=online.Sum(s=>s.Disks.Count(d=>d.Percent>=90));
        Put(stats,Metric("在线服务器",online.Count+" / "+list.Count,Ink,"台"),0);
        Put(stats,Metric("可见显卡",online.Sum(s=>s.Cards.Count).ToString(),Blue,"张"),2);
        Put(stats,Metric("空闲显卡",online.Sum(s=>s.Idle).ToString(),Green,"张"),4);
        Put(stats,Metric("磁盘使用率 ≥ 90%",warn.ToString(),warn>0?Orange:Ink,"个挂载点"),6);
        summary.Children.Add(stats);
        tabs.Children.Clear();
        var bar=Stack(true);tabs.Children.Add(bar);
        string[] labels={"综合视图","GPU 进程  "+jobs,"系统进程","磁盘空间","SSH 终端"};
        for(int i=0;i<labels.Length;i++){
            int k=i;bar.Children.Add(Btn(labels[i],()=>Tab(k),i==page?"#DCEAFF":Bg,i==page?Blue:Muted,12));Gap(bar,4);
        }
        BuildActions();
        query.Visibility=(page==1||page==2)?Visibility.Visible:Visibility.Collapsed;
        hint.Visibility=query.Text==""?query.Visibility:Visibility.Collapsed;
        status.Text=(demo?"演示模式   ·   以下为模拟数据，未连接演示主机":!cfg.AutoRefresh?"自动刷新已关闭":"每 "+cfg.Period+" 采集   ·   "+(selected==null?"全部服务器":selected.Info.Name))+"    |    * 按占卡进程的数据盘一级目录推断，悬停查看依据";
        if(page==4)status.Text="点击终端即可输入    ·    Ctrl + C 中断    ·    Ctrl + Shift + C 复制    ·    Ctrl + Shift + V 粘贴    ·    切换主机保留会话";
        RenderBody();
    }
    void RenderBody(){
        body.Children.Clear();
        scroll.Visibility=page==4?Visibility.Collapsed:Visibility.Visible;
        terminalPage.Visibility=page==4?Visibility.Visible:Visibility.Collapsed;
        if(page==4){RenderTerminal();return;}
        if(!Scope.Any()){
            var empty=Stack();empty.HorizontalAlignment=HorizontalAlignment.Center;empty.Margin=new Thickness(15,56,15,56);
            var icon=T("⌁",46,Blue,true);icon.HorizontalAlignment=HorizontalAlignment.Center;empty.Children.Add(icon);
            var t=T("连接第一台服务器",22,Ink,true);t.HorizontalAlignment=HorizontalAlignment.Center;empty.Children.Add(t);Gap(empty,12);
            empty.Children.Add(T("输入主机地址或 SSH 别名，即可查看显卡、进程和磁盘。",14,Muted));Gap(empty,24);
            var row=Stack(true);row.HorizontalAlignment=HorizontalAlignment.Center;
            row.Children.Add(Btn("＋  添加服务器",()=>Edit(null),Blue,White,20));Gap(row,10);row.Children.Add(Btn("先看演示",()=>{demo=true;Select(null);},Bg,Blue,20));empty.Children.Add(row);
            body.Children.Add(Box(empty));return;
        }
        if(page==3&&rankDisks){DiskTable();return;}
        foreach(var h in OrderHosts(Scope)){
            body.Children.Add(HostView(h));Gap(body,14);
        }
    }
 }
 class Program {
    [STAThread] public static int Main(string[] args){
        try{
            var host=Environment.GetEnvironmentVariable("GPUDESK_PROMPT");
            var envelope=Environment.GetEnvironmentVariable(SessionLogin.Envelope);
            if(envelope!=null){
                var prompt=string.Join(" ",args);
                if(prompt.Contains("yes/no")||Environment.GetEnvironmentVariable("SSH_ASKPASS_PROMPT")=="confirm")return UI.Ask(host,prompt);
                return SessionLogin.Answer(host,prompt,envelope);
            }
            if(host!=null)return UI.Ask(host,string.Join(" ",args));
            TerminalAssets.Register();
            var settings=Settings.Load();
            bool once=args.Contains("--session-stdin");
            if(once)SessionLogin.Load(settings);
            using(var single=new InstanceGuard()){
            if(!single.Primary)return 0;
            try{SessionLogin.LoadVault(settings);}
            catch(Exception e){MessageBox.Show("无法读取已保存的登录凭据。\n"+e.Message,"GPUDesk");}
            var app=new Application();
            app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
            var desk=new Desk(settings,args.Contains("--demo"));
            if(once&&!settings.AutoRefresh)desk.Loaded+=(o,e)=>desk.Refresh();
            single.Listen(desk);
            desk.EnableTray();
            return app.Run(desk);
            }
        }catch(Exception e){
            MessageBox.Show("启动或运行失败，请检查配置文件。\n"+Settings.FileName+"\n"+e.Message,"GPUDesk");return 1;
        }
    }
 }
}
