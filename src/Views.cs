using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Collections.Generic;
using System.Linq;
namespace GPUDesk {
 partial class Desk {
    static string Num(double n,string unit=""){return n<0?"—":n.ToString("0.#")+unit;}
    static string Size(double gib){
        if(gib<0)return "—";
        if(gib>=1024)return (gib/1024).ToString("0.##")+" TiB";
        if(gib>0&&gib<1)return Num(gib*1024," MiB");
        return Num(gib," GiB");
    }
    static Border LineRow(UIElement e,double height=10,string bg=White){
        var b=Box(e,bg,0,17,height);
        b.BorderBrush=B("#EAF0F6");b.BorderThickness=new Thickness(0,0,0,1);return b;
    }
    static Grid Table(double[] cols,params string[] labels){
        var row=GridOf(cols);
        for(int i=0;i<labels.Length;i++)Put(row,T(labels[i],12,Muted,true),i);
        return row;
    }
    static Border Badge(string s,string color,string bg){
        var b=Box(T(s,12,color,true),bg,5,8,3);b.HorizontalAlignment=HorizontalAlignment.Left;b.VerticalAlignment=VerticalAlignment.Center;return b;
    }
    static FrameworkElement Meter(double value,string color){
        var g=GridOf(-Math.Max(0.0001,Math.Min(100,value)),-Math.Max(0.0001,100-Math.Max(0,value)));
        if(value>0)Put(g,Box(null,color,3),0);
        var b=Box(g,"#E6EDF5",3);b.Height=5;return b;
    }
    static StackPanel Gauge(double value,string text,string color){
        var p=Stack();p.VerticalAlignment=VerticalAlignment.Center;p.Margin=new Thickness(0,0,19,0);
        p.Children.Add(T(text,13,Ink,true));Gap(p,6);p.Children.Add(Meter(value,color));return p;
    }
    bool Match(string text){return text.IndexOf(query.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0;}
    static string Who(Sample s,Job j){
        Proc p;return s.Procs.TryGetValue(j.Pid,out p)?p.Display:"用户未知";
    }
    static string Identity(Sample s,Job j){
        Proc p;return s.Procs.TryGetValue(j.Pid,out p)?p.Identity:"用户未知";
    }
    static string ProgramName(Sample s,Job j){
        Proc p;return s.Procs.TryGetValue(j.Pid,out p)?p.Name:"已退出或不可见";
    }
    void Cards(StackPanel p,Sample s){
        if(s.Cards.Count==0)return;
        double[] cols={-1.4,-1.03,-1.65,-1.0,-2.4};
        p.Children.Add(LineRow(Table(cols,"显卡","利用率","显存占用","温度 / 功耗","占用用户  ·  PID  ·  显存"),8,"#F6F9FC"));
        foreach(var c in OrderCards(s)){
            var row=GridOf(cols);
            var id=Stack();id.VerticalAlignment=VerticalAlignment.Center;id.Margin=new Thickness(0,0,10,0);
            id.Children.Add(T("GPU "+c.Id,14,Ink,true));Gap(id,2);
            var model=T(c.Model,12,Muted);model.ToolTip=c.Model+"\n"+c.Uuid;id.Children.Add(model);Put(row,id,0);
            Put(row,Gauge(c.Util,Num(c.Util,"%"),Blue),1);
            var memory=Gauge(c.Total>0?100*c.Used/c.Total:0,c.Used>=0&&c.Total>0?(c.Used<1024?Size(c.Used/1024):Num(c.Used/1024))+" / "+Size(c.Total/1024):"—",Green);
            memory.ToolTip=Num(c.Used," MiB")+" / "+Num(c.Total," MiB");
            Put(row,memory,2);
            var tp=Stack();tp.VerticalAlignment=VerticalAlignment.Center;
            tp.Children.Add(T(Num(c.Temp," °C"),13,c.Temp>=85?Orange:Ink,true));Gap(tp,3);tp.Children.Add(T(Num(c.Power," W"),12,Muted));Put(row,tp,3);
            var usage=Stack();usage.VerticalAlignment=VerticalAlignment.Center;
            if(c.Jobs.Count==0){
                if(!s.JobsOk)usage.Children.Add(Badge("占用未知",Orange,"#FFF2DE"));
                else if(c.Idle)usage.Children.Add(Badge("空闲",Green,"#E2F7F0"));
                else usage.Children.Add(T("未见计算进程",13,Muted));
            }
            foreach(var j in c.Jobs.OrderByDescending(x=>x.Mb)){
                var detail=GridOf(-1,0);
                var user=T(Who(s,j)+"  ·  "+j.Pid,13,Ink,true);user.ToolTip=Identity(s,j)+"  ·  "+ProgramName(s,j)+"  ·  PID "+j.Pid;
                Put(detail,user,0);Put(detail,T(Size(j.Mb/1024),12,Muted),1);detail.Margin=new Thickness(0,2,0,2);
                usage.Children.Add(detail);
            }
            Put(row,usage,4);p.Children.Add(LineRow(row,11));
        }
    }
    void Drives(StackPanel p,Sample s){
        if(s.Disks.Count==0)return;
        if(page==0){
            var panel=GridOf(-1,22,-1);int i=0;
            foreach(var v in OrderDisks(s)){
                bool warn=v.Percent>=90;
                if(i%2==0)panel.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
                var disk=Stack();var label=GridOf(-1,0);
                var path=T(v.Path,13,Ink,true);path.ToolTip=v.Device+"   "+v.Path;Put(label,path,0);
                Put(label,T("剩余 "+Size(v.Free)+" / "+Size(v.Total)+"    "+Num(v.Percent,"%"),12,warn?Orange:Muted,warn),1);
                disk.Children.Add(label);Gap(disk,6);disk.Children.Add(Meter(v.Percent,warn?"#E99234":"#7B91B0"));disk.Margin=new Thickness(0,6,0,6);
                Grid.SetRow(disk,i/2);Put(panel,disk,(i%2)*2);i++;
            }
            p.Children.Add(Box(panel,White,8,17,8));
        }else{
            double[] cols={-1.7,-1.5,-1,-1.1,-1.5};
            p.Children.Add(LineRow(Table(cols,"挂载路径","设备","总容量","可用空间","使用率"),8,"#F6F9FC"));
            foreach(var v in OrderDisks(s)){
                var row=GridOf(cols);row.ToolTip=v.Device+"   "+v.Path;
                Put(row,T(v.Path,14,Ink,true),0);Put(row,T(v.Device,13,Muted),1);Put(row,T(Size(v.Total)),2);
                Put(row,T(Size(v.Free),14,v.Percent>=90?Orange:Green,true),3);Put(row,Gauge(v.Percent,Num(v.Percent,"%"),v.Percent>=90?"#E99234":Blue),4);p.Children.Add(LineRow(row));
            }
        }
    }
    Dictionary<Connection,int> offsets=new Dictionary<Connection,int>();
    void Processes(StackPanel p,Connection h){
        Sample s=h.Data;
        int count=0;
        if(page==1){
            double[] cols={-1,-1.6,-1,-2,-1.25};
            p.Children.Add(LineRow(Table(cols,"显卡","所属用户","PID","进程名","占用显存"),8,"#F6F9FC"));
            foreach(var card in OrderCards(s))foreach(var job in card.Jobs.OrderByDescending(a=>a.Mb)){
                string who=Who(s,job),name=ProgramName(s,job);
                if(!Match(who+" "+Identity(s,job)+" "+job.Pid+" "+name))continue;
                var r=GridOf(cols);Put(r,T("GPU "+card.Id,13,Blue,true),0);Put(r,T(who,14,Ink,true),1);Put(r,T(job.Pid),2);Put(r,T(name),3);Put(r,T(Size(job.Mb/1024)),4);
                r.ToolTip=Identity(s,job)+"   "+name;p.Children.Add(LineRow(r));count++;
            }
        }else{
            var items=s.Procs.Values.Where(a=>Match(a.Display+" "+a.User+" "+a.Id+" "+a.Name)).OrderByDescending(a=>a.Ram).ThenBy(a=>a.Id).ToList();
            int start;offsets.TryGetValue(h,out start);
            if(start>=items.Count)start=0;
            const int limit=40;
            if(items.Count>limit){
                var nav=Stack(true);
                nav.Children.Add(T((start+1)+" – "+Math.Min(start+limit,items.Count)+"  /  "+items.Count+" 个进程",13,Muted));Gap(nav,15);
                if(start>0)nav.Children.Add(Btn("上一页",()=>{offsets[h]=start-limit;RenderBody();},Bg,Blue));
                if(start+limit<items.Count)nav.Children.Add(Btn("下一页",()=>{offsets[h]=start+limit;RenderBody();},Bg,Blue));
                p.Children.Add(LineRow(nav,5));
            }
            double[] cols={-1,-1.55,-2,-1.2,-1.2};
            p.Children.Add(LineRow(Table(cols,"PID","所属用户","进程名","平均 CPU","常驻内存 ↓"),8,"#F6F9FC"));
            foreach(var a in items.Skip(start).Take(limit)){
                var r=GridOf(cols);Put(r,T(a.Id),0);Put(r,T(a.Display,14,Ink,true),1);Put(r,T(a.Name),2);Put(r,T(a.Cpu+"%"),3);Put(r,T(Size(a.Ram/1024)),4);
                r.ToolTip=a.Identity+"   "+a.Name;p.Children.Add(LineRow(r,7));count++;
            }
        }
        if(count==0)p.Children.Add(LineRow(T(query.Text.Length>0?"没有匹配的进程":page==1&&s.JobsOk?"当前没有可见的 GPU 计算进程":"无可显示的进程",13,Muted),17));
    }
    Border HostView(Connection h){
        var p=Stack();
        bool closed=folded.Contains(h);
        var top=GridOf(0,10,-1,0,0,0,0,0);
        Put(top,h.Demo?Badge("演示",Blue,"#E5F0FF"):h.Live?Badge("在线",Green,"#E2F7F0"):h.Busy?Badge("连接中",Blue,"#E5F0FF"):Badge(h.KeyChanged?"指纹异常":h.FirstContact?"待验证":h.Manual?"待登录":"离线",Orange,"#FFF2DE"),0);
        var name=GridOf(0,12,-1);var title=T(h.Info.Name,16,Ink,true);title.MaxWidth=220;Put(name,title,0);
        Put(name,T(h.Info.Target,12,Muted),2);name.ToolTip=h.Info.Name+"\n"+h.Info.Target;Put(top,name,2);
        if(closed&&h.Live){
            var s=h.Data;var free=s.Disks.Count>0?"   最大可用 "+Size(s.Disks.Max(v=>v.Free)):"";
            Put(top,T("空闲 "+(s.JobsOk?s.Idle.ToString():"—")+" / "+s.Cards.Count+free+"  ",12,Green,true),3);
        }else if(h.Data!=null&&!h.Demo)Put(top,T(h.Data.At.ToString("MM-dd HH:mm")+"   ",12,Muted),3);
        if(!h.Demo){
            if(!h.Busy&&!h.Live){
                bool retry=!h.Manual&&SessionLogin.Saved(h.Info.Target)!=null;
                Put(top,Btn(h.FirstContact?"核对指纹":h.KeyChanged?"重新检查":retry?"重连":"登录",()=>{
                    if(retry){h.Update(Dispatcher,()=>cfg.Seconds,Render,false);Render();}
                    else Connect(h);
                },Blue,White,11),4);
            }
            Put(top,Btn("编辑",()=>Edit(h),White,Blue,10),5);Put(top,Btn("移除",()=>Remove(h),White,Muted,8),6);
        }
        Put(top,Btn(closed?"展开 ﹀":"收起 ︿",()=>{
            if(!folded.Remove(h))folded.Add(h);RenderBody();
        },"#EFF5FF",Blue,9),7);
        p.Children.Add(LineRow(top,9));
        if(closed)return Box(p);
        if(h.Busy&&h.Error!="")p.Children.Add(Box(Para("正在重新连接…",Blue),White,7,16,12));
        else if(h.Error!=""){
            var notice=GridOf(-1,0);
            string hint=h.Manual?"":cfg.AutoRefresh?"  将于 "+h.Next.ToLocalTime().ToString("HH:mm:ss")+" 自动重连。":"  请手动重试。";
            Put(notice,Para(h.Error+hint,Orange),0);
            if(h.Detail!=""&&h.Detail!=h.Error)
                Put(notice,Btn("SSH 详情",()=>MessageBox.Show(this,h.Detail,h.Info.Name+" · SSH"),"#FFF5E6",Blue,9),1);
            p.Children.Add(Box(notice,"#FFF5E6",6,16,8));
        }else if(h.Data==null)p.Children.Add(Box(T(!cfg.AutoRefresh&&!h.Busy?"自动刷新已关闭，点击「立即刷新」获取数据。":"正在建立 SSH 连接，等待首批数据…",13,Muted),White,7,16,16));
        else {
            var s=h.Data;
            if(s.Warnings.Count>0)p.Children.Add(Box(Para(string.Join("  ·  ",s.Warnings),Orange),"#FFF5E6",4,16,8));
            if(page==0)Cards(p,s);
            if(page==3||page==0)Drives(p,s);
            if(page==1||page==2)Processes(p,h);
        }
        return Box(p);
    }
 }
 static class Example {
    public static List<Connection> Make(){
        return new List<Connection>{
            Host("训练节点 01","gpu-a.example",@"@@GPU
0, GPU-AA, NVIDIA A100-SXM4-80GB, 96, 65536, 81920, 72, 345
1, GPU-AB, NVIDIA A100-SXM4-80GB, 54, 37888, 81920, 64, 228
2, GPU-AC, NVIDIA A100-SXM4-80GB, 0, 8, 81920, 33, 48
@@APP
GPU-AA, 21842, 65520
GPU-AB, 29501, 26624
GPU-AB, 31822, 11248
@@PS
21842 boot 75.6 12582912 python3
29501 demo01 38.3 8912896 python
31822 demo02 18.5 6291456 torchrun
510 root 0.1 4896 sshd
@@CWD
21842 /data/team-alpha/train
@@DISK
/dev/sda1 524288000 253755392 270532608 49% /
/dev/md0 8589934592 7945689498 644245094 93% /data"),
            Host("推理节点 02","gpu-b.example",@"@@GPU
0, GPU-BA, NVIDIA GeForce RTX 4090, 78, 17920, 24564, 69, 316
1, GPU-BB, NVIDIA GeForce RTX 4090, 0, 12, 24564, 39, 24
@@APP
GPU-BA, 12046, 17900
@@PS
12046 demo03 54.3 12948256 python
2301 root 0.1 4470 sshd
@@DISK
/dev/nvme0n1p2 1048576000 314572800 734003200 30% /
/dev/sdb1 4194304000 2726297600 1468006400 65% /models")
        };
    }
    static Connection Host(string name,string address,string text){
        return new Connection(new Server{Name=name,Host=address,User="lab"}){Demo=true,Data=Sample.Parse(text)};
    }
 }
}
