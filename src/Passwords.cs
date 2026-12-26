using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace GPUDesk {
 partial class Desk {
    void ManagePasswords(){
        if(hosts.Count==0||demo){MessageBox.Show(this,demo?"请退出演示后管理密码。":"请先添加服务器。","GPUDesk");return;}
        var w=Dialog("管理密码",680);
        var p=Stack();w.Content=Box(p,White,0,22,20);
        p.Children.Add(T("管理密码",21,Ink,true));Gap(p,6);
        p.Children.Add(Para("只填写要新增或替换的登录密码，留空保留原设置。验证通过后由当前 Windows 账户加密保存。此操作不会修改远程账号密码。"));Gap(p,14);
        var list=Stack();
        var fields=new Dictionary<Connection,PasswordBox>();
        var error=Para("",Red);
        foreach(var h in hosts){
            var target=h.Info.Target;
            var row=GridOf(-1,10,185,8,72,6,62);
            var meta=Stack();
            meta.Children.Add(T(h.Info.Name,14,Ink,true));meta.Children.Add(T(target,12,Muted));
            Put(row,meta,0);
            var pass=new PasswordBox{Padding=new Thickness(8,6,8,6),MaxLength=512,BorderBrush=B(Line),VerticalAlignment=VerticalAlignment.Center};
            System.Windows.Automation.AutomationProperties.SetName(pass,target);
            fields.Add(h,pass);Put(row,pass,2);
            bool saved=SessionLogin.Saved(target)!=null;
            var state=T(saved?"已保存":"未保存",12,saved?Green:Muted);
            Put(row,state,4);
            Button forget=null;
            forget=Btn("忘记",()=>{
                if(h.Busy){error.Text="请等当前连接完成后再忘记密码。";return;}
                if(MessageBox.Show(w,"忘记 "+target+" 在本机保存的密码？当前会话保持连接。","忘记密码",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                try{SessionLogin.Forget(target);pass.Clear();state.Text="未保存";state.Foreground=B(Muted);forget.IsEnabled=false;}
                catch(Exception e){error.Text=e.Message;}
            },Bg,Red,8);
            forget.IsEnabled=saved;Put(row,forget,6);
            row.Margin=new Thickness(0,5,10,5);list.Children.Add(row);
        }
        p.Children.Add(new ScrollViewer{Content=list,MaxHeight=Math.Max(140,Math.Min(495,SystemParameters.WorkArea.Height-245)),VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        Gap(p,8);p.Children.Add(error);
        var buttons=Stack(true);buttons.HorizontalAlignment=HorizontalAlignment.Right;p.Children.Add(buttons);
        buttons.Children.Add(Btn("关闭",()=>w.DialogResult=false));Gap(buttons,8);
        var updates=new Dictionary<Connection,string>();
        var ok=Btn("验证并保存",()=>{
            updates.Clear();
            foreach(var item in fields){
                if(item.Value.SecurePassword.Length==0)continue;
                if(item.Key.Busy){error.Text=item.Key.Info.Name+" 正在连接，请稍后重试。";return;}
                try{updates.Add(item.Key,SessionLogin.Protect(item.Key.Info.Target,item.Value.Password));}
                catch(Exception e){error.Text=e.Message;return;}
            }
            if(updates.Count==0){error.Text="请至少填写一个新密码。";return;}
            w.DialogResult=true;
        },Blue,White);
        buttons.Children.Add(ok);ok.IsDefault=true;
        w.PreviewKeyDown+=(o,e)=>{if(e.Key==System.Windows.Input.Key.Escape)w.DialogResult=false;};
        bool submit=w.ShowDialog()==true;
        foreach(var box in fields.Values)box.Clear();
        if(!submit)return;
        foreach(var item in updates)item.Key.Update(Dispatcher,()=>cfg.Seconds,Render,true,item.Value);
        page=0;Select(null);
    }
 }
}
