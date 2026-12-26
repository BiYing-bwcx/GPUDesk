using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Collections.Generic;
using Microsoft.Win32;
using System.IO;
using System.Linq;

namespace GPUDesk {
 class UI : Window {
    public const string Ink="#14273F",Muted="#60758E",Line="#E1E8F0",Blue="#2263D4",Green="#008569",Orange="#B85D0A",Red="#C83C36",White="#FFFFFF",Bg="#F2F6FB",Navy="#112239",Soft="#9DB3CD";
    static Dictionary<string,SolidColorBrush> brushes=new Dictionary<string,SolidColorBrush>();
    public static SolidColorBrush B(string c){
        if(!brushes.ContainsKey(c)){
            var b=(SolidColorBrush)new BrushConverter().ConvertFromString(c);b.Freeze();brushes.Add(c,b);
        }
        return brushes[c];
    }
    public UI(){
        FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI");
        FontSize=14;Background=B(Bg);Foreground=B(Ink);
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        UseLayoutRounding=true; SnapsToDevicePixels=true;
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
    }
    public static TextBlock T(string text,double size=14,string color=Ink,bool bold=false){
        return new TextBlock{Text=text,FontSize=size,Foreground=B(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
            TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
    }
    public static StackPanel Stack(bool row=false){return new StackPanel{Orientation=row?Orientation.Horizontal:Orientation.Vertical};}
    public static Border Box(UIElement child,string bg=White,double radius=10,double h=0,double v=0){
        return new Border{Child=child,Background=B(bg),CornerRadius=new CornerRadius(radius),Padding=new Thickness(h,v,h,v)};
    }
    public static Grid GridOf(params double[] cols){
        var g=new Grid();
        foreach(double c in cols)g.ColumnDefinitions.Add(new ColumnDefinition{Width=c<0?new GridLength(-c,GridUnitType.Star):c==0?GridLength.Auto:new GridLength(c)});
        return g;
    }
    public static void Put(Grid g,UIElement obj,int col){
        Grid.SetColumn(obj,col);g.Children.Add(obj);
    }
    public static void DockItem(DockPanel d,UIElement e,Dock side=Dock.Top){DockPanel.SetDock(e,side);d.Children.Add(e);}
    public static Button Btn(string text, Action click,string bg=White,string fg=Ink,double pad=14){
        var btn=new Button{Content=text,Background=B(bg),Foreground=B(fg),Padding=new Thickness(pad,8,pad,8),
            Cursor=Cursors.Hand,BorderThickness=new Thickness(0),FontSize=13,FontWeight=FontWeights.Medium};
        var b=new FrameworkElementFactory(typeof(Border));
        b.SetValue(Border.CornerRadiusProperty,new CornerRadius(7));
        b.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
        b.SetValue(Border.PaddingProperty,new TemplateBindingExtension(Control.PaddingProperty));
        var content=new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);
        content.SetValue(HorizontalAlignmentProperty,new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
        b.AppendChild(content);
        btn.Template=new ControlTemplate(typeof(Button)){VisualTree=b};
        btn.MouseEnter+=(s,e)=>btn.Background=B(bg==Navy||bg=="#233D5D"?"#304D70":bg==Blue?"#174FAF":"#D9E7FA");
        btn.MouseLeave+=(s,e)=>btn.Background=B(bg);
        btn.Click+=(s,e)=>click();
        return btn;
    }
    public static Button Switch(string label,bool initial,bool dark,Func<bool,bool> change){
        bool enabled=initial;
        var dot=Box(null,White,8);dot.Width=dot.Height=14;
        var track=Box(dot,Muted,11,3,3);track.Width=36;track.Height=20;
        var row=Stack(true);row.Children.Add(track);Gap(row,7);row.Children.Add(T(label,13,dark?White:Ink,true));
        Button button=null;
        Action draw=()=>{
            dot.HorizontalAlignment=enabled?HorizontalAlignment.Right:HorizontalAlignment.Left;
            track.Background=B(enabled?Green:dark?"#526983":"#8899AE");
            button.Tag=enabled;
            System.Windows.Automation.AutomationProperties.SetName(button,label+(enabled?"，已开启":"，已关闭"));
        };
        button=Btn(label,()=>{enabled=change(!enabled);draw();},dark?Navy:White,dark?White:Ink,9);
        button.Content=row;button.Name=dark?"StartOnLogin":"AutoRefresh";draw();
        return button;
    }
    public static TextBox Field(string text=""){
        return new TextBox{Text=text,Padding=new Thickness(9,6,9,6),BorderBrush=B("#C9D5E5"),MaxLength=300,VerticalContentAlignment=VerticalAlignment.Center};
    }
    public static void Gap(Panel p,int px){p.Children.Add(new Border{Width=px,Height=px});}
    public static TextBlock Para(string text,string color=Muted){
        var t=T(text,13,color); t.TextWrapping=TextWrapping.Wrap;t.TextTrimming=TextTrimming.None;t.LineHeight=21;return t;
    }
    public static void Label(Panel p,string label,UIElement element){
        var t=T(label,13,Ink,true);t.Margin=new Thickness(0,13,0,6);p.Children.Add(t);p.Children.Add(element);
    }
    public UI Dialog(string title,int width){
        var w=new UI{Title=title+"  ·  GPUDesk",Width=width,SizeToContent=SizeToContent.Height,Background=B(White),ResizeMode=ResizeMode.NoResize};
        if(IsVisible){w.Owner=this;w.WindowStartupLocation=WindowStartupLocation.CenterOwner;}
        return w;
    }
    public static int Ask(string host,string prompt){
        bool confirm=prompt.Contains("yes/no")||Environment.GetEnvironmentVariable("SSH_ASKPASS_PROMPT")=="confirm";
        var w=new UI{Width=490,SizeToContent=SizeToContent.Height,Topmost=true,Title="GPUDesk  ·  SSH",ResizeMode=ResizeMode.NoResize};
        var p=Stack();w.Content=Box(p,White,0,25,24);
        p.Children.Add(T(confirm?"确认服务器指纹":"SSH 身份验证",20,Ink,true));Gap(p,8);
        p.Children.Add(Para(host,Blue));Gap(p,12);p.Children.Add(Para(prompt,Ink));Gap(p,15);
        var pass=new PasswordBox{Padding=new Thickness(8),BorderBrush=B(Line)};
        if(!confirm){p.Children.Add(pass);Gap(p,10);w.Loaded+=(o,e)=>pass.Focus();}
        bool remember=!confirm&&SessionLogin.PasswordPrompt(prompt)&&Environment.GetEnvironmentVariable(SessionLogin.Channel)!=null;
        p.Children.Add(Para(confirm?"请与管理员核对指纹。确认后 OpenSSH 会将主机加入 known_hosts。":remember?"登录成功后，密码会由当前 Windows 账户加密保存。可在「管理密码」中更改或忘记。":"这次验证的内容不会保存。"));
        var buttons=Stack(true);buttons.HorizontalAlignment=HorizontalAlignment.Right;Gap(p,20);p.Children.Add(buttons);
        buttons.Children.Add(Btn("取消",()=>w.DialogResult=false));Gap(buttons,8);
        var yes=Btn(confirm?"信任并连接":"登录",()=>w.DialogResult=true,Blue,White);
        yes.IsDefault=!confirm;buttons.Children.Add(yes);
        w.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Escape)w.DialogResult=false;};
        var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(110)};
        timer.Tick+=(o,e)=>w.Close();timer.Start();
        bool ok=w.ShowDialog()==true;timer.Stop();
        if(!ok)return 1;
        if(remember&&!String.IsNullOrEmpty(pass.Password))
            SessionLogin.Attempt.Send(Environment.GetEnvironmentVariable(SessionLogin.Channel),SessionLogin.Protect(host,pass.Password));
        using(var output=new StreamWriter(Console.OpenStandardOutput(),new System.Text.UTF8Encoding(false))){
            output.NewLine="\n";output.WriteLine(confirm?"yes":pass.Password);
        }
        return 0;
    }
    public Server Editor(Server old){
        var w=Dialog(old==null?"添加服务器":"编辑服务器",500);
        var p=Stack();w.Content=Box(p,White,0,26,24);
        p.Children.Add(T(old==null?"添加服务器":"编辑服务器",21,Ink,true));Gap(p,6);
        p.Children.Add(Para("通过 Windows OpenSSH 连接 Linux 主机，支持 SSH 配置别名。"));
        var s=old??new Server();
        var name=Field(s.Name);name.MaxLength=45;Label(p,"显示名称（可选）",name);
        var host=Field(s.Host);Label(p,"主机名、IP 或 SSH 别名",host);
        var g=GridOf(-2,14,-1);p.Children.Add(g);
        var u=Stack();var portBox=Stack();Put(g,u,0);Put(g,portBox,2);
        var user=Field(s.User);var port=Field(s.Port);
        Label(u,"用户名（可选）",user);Label(portBox,"端口（默认 22）",port);
        var key=Field(s.Key);var row=GridOf(-1,8,0);Put(row,key,0);
        Put(row,Btn("浏览",()=>{var fd=new OpenFileDialog{Title="选择 SSH 私钥"};if(fd.ShowDialog(w)==true)key.Text=fd.FileName;},Bg,Blue),2);
        Label(p,"私钥文件（可选）",row);Gap(p,10);
        p.Children.Add(Para(old==null?"如需密码，连接时会单独提示。":"仅改名称时保留密码。更改地址、账号或端口会移除旧凭据。要更新密码，请打开「管理密码」。"));
        var error=Para("",Red);Gap(p,8);p.Children.Add(error);
        Server result=null;
        var buttons=Stack(true);buttons.HorizontalAlignment=HorizontalAlignment.Right;Gap(p,10);p.Children.Add(buttons);
        buttons.Children.Add(Btn("取消",()=>w.DialogResult=false));Gap(buttons,8);
        var ok=Btn("保存并连接",()=>{
            var n=new Server{Name=name.Text.Trim(),Host=host.Text.Trim(),User=user.Text.Trim(),Port=port.Text.Trim(),Key=key.Text.Trim()};
            try{n.Validate();}catch(Exception ex){error.Text=ex.Message;return;}
            result=n;w.DialogResult=true;
        },Blue,White);ok.IsDefault=true;buttons.Children.Add(ok);
        w.Loaded+=(o,e)=>host.Focus();w.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Escape)w.DialogResult=false;};
        w.ShowDialog();return result;
    }
 }
}
