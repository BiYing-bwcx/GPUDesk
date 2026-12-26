using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Threading;
namespace GPUDesk {
 class InstanceGuard:IDisposable {
    readonly EventWaitHandle activate;
    RegisteredWaitHandle listener;
    public readonly bool Primary;
    public InstanceGuard(){
        activate=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\GPUDesk.Main.1",out Primary);
        if(!Primary)activate.Set();
    }
    public void Listen(Window window){
        listener=ThreadPool.RegisterWaitForSingleObject(activate,(o,b)=>window.Dispatcher.BeginInvoke(new Action(()=>{
            if(!window.IsVisible)window.Show();
            if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;
            window.Activate();
        })),null,Timeout.Infinite,false);
    }
    public void Dispose(){if(listener!=null)listener.Unregister(null);activate.Dispose();}
 }
 partial class Desk {
    HashSet<Connection> folded=new HashSet<Connection>();
    enum SortBy { Normal,Idle,Busy,Free,Total,Percent }
    SortBy sort;
    bool ascending,rankDisks;
    bool DiskSort {get{return sort>=SortBy.Free;}}
    double DiskKey(Volume d){
        return sort==SortBy.Free?d.Free:sort==SortBy.Total?d.Total:d.Percent;
    }
    IEnumerable<Volume> OrderDisks(Sample s){
        return s.Disks.OrderBy(d=>DiskKey(d)*(DiskSort&&ascending?1:-1));
    }
    IEnumerable<Connection> OrderHosts(IEnumerable<Connection> hostsToOrder){
        if(sort==SortBy.Normal)return hostsToOrder;
        return hostsToOrder.OrderBy(h=>{
            if(!h.Live)return double.PositiveInfinity;
            var s=h.Data;
            if(DiskSort){
                if(s.Disks.Count==0)return double.PositiveInfinity;
                return DiskKey(OrderDisks(s).First())*(ascending?1:-1);
            }
            if(!s.JobsOk||s.Cards.Count==0)return double.PositiveInfinity;
            return (sort==SortBy.Idle?s.Idle:s.Cards.Count(c=>c.Jobs.Count!=0||c.Util>=5||c.Used>=256))*(ascending?1:-1);
        });
    }
    IEnumerable<Card> OrderCards(Sample s){
        if(!s.JobsOk||DiskSort||sort==SortBy.Normal)return s.Cards;
        bool idleFirst=(sort==SortBy.Idle)!=ascending;
        return s.Cards.OrderBy(c=>c.Idle==idleFirst?0:1).ThenBy(c=>idleFirst?c.Used:-c.Util);
    }
    void FoldAll(bool hide){
        foreach(var h in Scope)if(hide)folded.Add(h);else folded.Remove(h);
        scroll.ScrollToTop();RenderBody();
    }
    void BuildActions(){
        actions.Children.Clear();
        actions.Visibility=page==4?Visibility.Collapsed:Visibility.Visible;
        actions.Margin=new Thickness(0,0,0,10);
        Action<string,Action,bool> add=(text,fn,on)=>{
            var b=Btn(text,fn,on?Blue:White,on?White:Muted,10);
            b.Padding=new Thickness(10,6,10,6);
            actions.Children.Add(b);Gap(actions,5);
        };
        if(page==4)return;
        if(page==3)add(rankDisks?"按服务器分组":"跨机排名",()=>{rankDisks=!rankDisks;scroll.ScrollToTop();Render();},rankDisks);
        if(page!=3||!rankDisks){
            add("全部展开",()=>FoldAll(false),false);
            add("全部收起",()=>FoldAll(true),false);
        }
        if(page==2)return;
        if(page==0||page==1){
            SortAction(add,"空闲卡数",SortBy.Idle);
            SortAction(add,"占用卡数",SortBy.Busy);
        }
        if(page==0||page==3){
            SortAction(add,"可用空间",SortBy.Free);
            SortAction(add,"总容量",SortBy.Total);
            if(page==3)SortAction(add,"使用率",SortBy.Percent);
        }
        if(sort!=SortBy.Normal)add("重置",()=>{sort=SortBy.Normal;ascending=false;scroll.ScrollToTop();Render();},false);
    }
    void SortAction(Action<string,Action,bool> add,string label,SortBy key){
        add(label+(sort==key?(ascending?" ↑":" ↓"):" ↕"),()=>{
            ascending=sort==key&&!ascending;sort=key;
            scroll.ScrollToTop();Render();
        },sort==key);
        var b=(Button)actions.Children[actions.Children.Count-2];
        b.ToolTip=key==SortBy.Idle||key==SortBy.Busy?"按卡数排序，卡片内同步排列。再次点击反向。":"分组时以每台排在首位的挂载点排序。再次点击反向。";
    }
    void DiskTable(){
        var p=Stack();body.Children.Add(Box(p));
        double[] cols={-1.7,-1.5,-1.1,-1.1,-1.1};
        p.Children.Add(LineRow(Table(cols,"服务器","挂载路径","总容量","可用空间","使用率"),10,"#F6F9FC"));
        var rows=Scope.Where(h=>h.Live).SelectMany(h=>h.Data.Disks.Select(v=>new {h,v})).OrderBy(x=>DiskKey(x.v)*(DiskSort&&ascending?1:-1));
        foreach(var pair in rows){
            var r=GridOf(cols);var v=pair.v;var h=pair.h;
            var meta=Stack();meta.Children.Add(T(h.Info.Name,13,Ink,true));meta.Children.Add(T(h.Info.Target,11,Muted));Put(r,meta,0);
            Put(r,T(v.Path,13,Ink,true),1);Put(r,T(Size(v.Total),13),2);Put(r,T(Size(v.Free),13,v.Percent>=90?Orange:Green,true),3);
            Put(r,Gauge(v.Percent,Num(v.Percent,"%"),v.Percent>=90?"#E99234":Blue),4);
            r.ToolTip=h.Info.Target+"\n"+v.Device+"  "+v.Path;
            p.Children.Add(LineRow(r,8));
        }
        if(p.Children.Count==1)p.Children.Add(LineRow(T("暂无可用的磁盘数据",13,Muted)));
    }
 }
}
