using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace GPUDesk {
 interface ITerminal:IDisposable {
    FrameworkElement View{get;}
    bool Active{get;}
    void Post(string data);
    void Paste();
 }
 class Terminal:ITerminal {
    readonly Grid pane=UI.GridOf(-1);
    readonly WebView2 web=new WebView2();
    readonly Pty shell=new Pty();
    readonly Server info;
    readonly Action<string> changed;
    bool disposed,started,ready,ended;
    int cols=100,rows=32;
    static Task<CoreWebView2Environment> environment;
    public FrameworkElement View{get{return pane;}}
    public bool Active{get{return shell.Active;}}
    public Terminal(Server server,Action<string> onState){
        info=server;changed=onState;
        pane.Background=UI.B("#101E31");
        web.DefaultBackgroundColor=System.Drawing.Color.FromArgb(16,30,49);
        web.AllowExternalDrop=false;
        pane.Children.Add(web);
        pane.Loaded+=(s,e)=>{if(!started)Start();else Focus();};
        pane.IsVisibleChanged+=(s,e)=>{if(pane.IsVisible)Focus();};
    }
    void Focus(){
        if(!ready||disposed||!pane.IsVisible)return;
        web.Focus();Post("F");
    }
    void Fail(string reason){
        if(disposed||ended)return;
        ended=true;ready=false;shell.Dispose();
        web.Visibility=Visibility.Collapsed;
        var msg=UI.Para("无法打开终端。请确认已安装 Microsoft Edge WebView2 运行时。\n"+reason,UI.White);
#if TEST
        TestError=reason;
#endif
        msg.Margin=new Thickness(20);pane.Children.Add(msg);changed("无法打开");
    }
    async void Start(){
        if(started||disposed)return;
        started=true;changed("正在启动");
        try{
            if(environment==null||environment.IsFaulted){
                CoreWebView2Environment.SetLoaderDllFolderPath(TerminalAssets.Loader());
                environment=CoreWebView2Environment.CreateAsync(null,Path.Combine(TerminalAssets.Folder,"WebView"));
            }
            var env=await environment;
            if(disposed)return;
            await web.EnsureCoreWebView2Async(env);
            if(disposed)return;
            var core=web.CoreWebView2;
            var cfg=core.Settings;
            cfg.AreDevToolsEnabled=false;cfg.AreBrowserAcceleratorKeysEnabled=false;
            cfg.AreDefaultContextMenusEnabled=false;cfg.IsStatusBarEnabled=false;
            cfg.AreHostObjectsAllowed=false;cfg.IsZoomControlEnabled=false;
            cfg.IsWebMessageEnabled=true;cfg.AreDefaultScriptDialogsEnabled=false;
            core.NewWindowRequested+=(s,e)=>e.Handled=true;
            core.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
            core.NavigationStarting+=(s,e)=>{if(ready||!(e.Uri=="about:blank"||e.Uri.StartsWith("data:text/html",StringComparison.OrdinalIgnoreCase)))e.Cancel=true;};
            core.WebMessageReceived+=Message;
            core.ProcessFailed+=(s,e)=>{if(e.ProcessFailedKind==CoreWebView2ProcessFailedKind.RenderProcessExited||e.ProcessFailedKind==CoreWebView2ProcessFailedKind.BrowserProcessExited)Fail("终端显示进程已退出，请重新连接。");};
            core.NavigateToString(TerminalAssets.Html());
            await Task.Delay(15000);
            if(!ready&&!disposed&&!ended)Fail("启动终端超时。");
        }catch(Exception ex){Fail(ex.Message);}
    }
    void Message(object sender,CoreWebView2WebMessageReceivedEventArgs e){
        if(disposed||ended)return;
        try{
            var text=e.TryGetWebMessageAsString();
            if(String.IsNullOrEmpty(text))return;
            if(text=="READY"){
                if(ready)return;
                ready=true;Focus();
                var arguments=Pty.Arguments(info);
#if TEST
                if(info.Host=="terminal-fixture")arguments="-V";
                if(info.Host=="127.0.0.1"&&Environment.GetEnvironmentVariable("GPUDESK_LOCAL_TEST")=="1")
                    arguments="-F none -o UserKnownHostsFile=test/fixture_hosts "+arguments;
#endif
                shell.Start(arguments,cols,rows,
                    value=>pane.Dispatcher.BeginInvoke(new Action(()=>Post("O"+value))),
                    ()=>pane.Dispatcher.BeginInvoke(new Action(()=>{
                        if(disposed||ended)return;
                        Post("O\r\n\r\n[SSH 会话已结束]\r\n");ended=true;changed("已结束");
                    })),info.Target);
                changed("会话中");
                return;
            }
            var body=text.Substring(1);
            switch(text[0]){
                case 'R':
                    var size=body.Split(',');
                    if(size.Length==2&&int.TryParse(size[0],out cols)&&int.TryParse(size[1],out rows)&&Active)shell.Resize(cols,rows);
                    break;
                // ConPTY may pass xterm's carriage return through literally.  Normalize
                // Enter to LF so the remote shell's line discipline executes the command.
                case 'I': if(Active)shell.Send(body.Replace("\r","\n"));break;
                case 'C': if(body.Length>0)try{Clipboard.SetText(body);}catch{}break;
                case 'P': Paste();break;
            }
        }catch(Exception ex){Fail(ex.Message);}
    }
    public void Post(string data){
        if(disposed||!ready)return;
        try{
            web.CoreWebView2.PostWebMessageAsString(data);
            if(data=="C"||data.StartsWith("P",StringComparison.Ordinal))Focus();
        }catch(Exception ex){Fail(ex.Message);}
    }
    public void Paste(){
        if(!Active||disposed)return;
        try{
            var text=Clipboard.GetText();
            if(text.Length>65536){MessageBox.Show("粘贴内容过长，请分段粘贴。");return;}
            if(text.Any(c=>char.IsControl(c)&&c!='\t')&&MessageBox.Show(Window.GetWindow(pane),"粘贴内容包含换行或控制符，可能立即执行命令。继续吗？","确认粘贴",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            Post("P"+text);
        }catch(Exception){MessageBox.Show("无法读取剪贴板。");}
    }
#if TEST
    public string TestError="";
    public Task<string> InspectTestScreen(){
        return web.CoreWebView2.ExecuteScriptAsync("Array.from({length:term.buffer.active.length},(_,i)=>term.buffer.active.getLine(i).translateToString(true)).join(' ')");
    }
    public Task<string> FixtureInput(){
        if(info.Host!="127.0.0.1")throw new InvalidOperationException();
        return web.CoreWebView2.ExecuteScriptAsync("term.input('ab');term.input('C 12-_./');term.input('中文');term.input('\\r')");
    }
#endif
    public void Dispose(){if(disposed)return;disposed=true;shell.Dispose();web.Dispose();}
 }
 partial class Desk {
    DockPanel terminalPage=new DockPanel();
    Connection terminalTarget;
    Dictionary<Connection,ITerminal> sessions=new Dictionary<Connection,ITerminal>();
    Dictionary<Connection,string> states=new Dictionary<Connection,string>();
    bool ReleaseTerminal(Connection h){
        ITerminal t;if(!sessions.TryGetValue(h,out t))return true;
        if(t.Active&&MessageBox.Show(this,"断开 "+h.Info.Target+" 的交互式终端？未保存的终端操作可能中断。","关闭终端",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
        sessions.Remove(h);states.Remove(h);t.Dispose();return true;
    }
    void CloseTerminals(){foreach(var t in sessions.Values)t.Dispose();sessions.Clear();}
    void OpenTerminal(Connection h){
        if(h==null||h.Demo||!ReleaseTerminal(h))return;
        try{states[h]="正在启动";sessions[h]=new Terminal(h.Info,s=>{states[h]=s;if(page==4&&terminalTarget==h)UpdateTerminalState();});RenderTerminal();}
        catch(Exception ex){MessageBox.Show(this,ex.Message,"无法启动终端");}
    }
    TextBlock termStatus;Button startTerminal;
    void UpdateTerminalState(){
        if(terminalTarget==null||termStatus==null)return;
        string value;termStatus.Text=states.TryGetValue(terminalTarget,out value)?value:"尚未连接";
        if(startTerminal!=null&&value!=null&&value!="会话中"&&value!="正在启动")startTerminal.Visibility=Visibility.Visible;
    }
    void RenderTerminal(){
        var list=Active.ToList();
        if(terminalTarget==null||!list.Contains(terminalTarget))terminalTarget=list.FirstOrDefault();
        var h=terminalTarget;terminalPage.Children.Clear();
        if(h==null){terminalPage.Children.Add(Box(T("请先添加服务器。",16,Muted),White,10,28,18));return;}
        ITerminal t;sessions.TryGetValue(h,out t);
        var header=GridOf(-1,12,0,10,0,6,0,6,0,6,0);
        var chooser=new ComboBox{Padding=new Thickness(9,7,9,7),ItemsSource=list.Select(x=>(sessions.ContainsKey(x)?"●  ":"")+x.Info.Name+"     "+x.Info.Target).ToArray(),SelectedIndex=list.IndexOf(h)};
        chooser.SelectionChanged+=(o,e)=>{if(chooser.SelectedIndex>=0){terminalTarget=list[chooser.SelectedIndex];selected=terminalTarget;Render();}};
        Put(header,chooser,0);termStatus=T("",12,Muted,true);Put(header,termStatus,2);
        startTerminal=Btn(t==null?"连接终端":"重新连接",()=>OpenTerminal(h),Blue,White);startTerminal.IsEnabled=!h.Demo;Put(header,startTerminal,4);
        if(t!=null){
            startTerminal.Visibility=Visibility.Collapsed;
            Put(header,Btn("复制",()=>t.Post("C"),White,Blue),6);Put(header,Btn("粘贴",()=>t.Paste(),White,Blue),8);
            Put(header,Btn("关闭会话",()=>{if(ReleaseTerminal(h))RenderTerminal();},White,Red),10);
        }
        UpdateTerminalState();header.Margin=new Thickness(0,0,0,10);DockItem(terminalPage,header);
        if(t!=null)terminalPage.Children.Add(t.View);
        else{
            var p=Stack();p.VerticalAlignment=VerticalAlignment.Center;p.HorizontalAlignment=HorizontalAlignment.Center;
            p.Children.Add(T(">_    SSH 终端",24,"#68DAC6",true));Gap(p,12);p.Children.Add(T(h.Info.Target,19,White,true));Gap(p,16);
            p.Children.Add(T(h.Demo?"演示主机不建立网络连接。":SessionLogin.Saved(h.Info.Target)!=null?"点击「连接终端」即可使用已保存的密码登录。":"选择服务器后点击「连接终端」，按 SSH 提示登录。",14,Soft));Gap(p,9);
            p.Children.Add(T("切换主机保留会话    ·    Ctrl + Shift + C 复制    ·    Ctrl + Shift + V 粘贴",13,Soft));terminalPage.Children.Add(Box(p,Navy,10,15,15));
        }
    }
 }
}

