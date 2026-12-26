using System;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Text;
using System.Diagnostics;

namespace GPUDesk {
 static class TerminalAssets {
    static byte[] Read(string name){
        using(var input=Assembly.GetExecutingAssembly().GetManifestResourceStream(name)){
            if(input==null)throw new IOException("缺少终端资源 "+name);
            using(var ms=new MemoryStream()){input.CopyTo(ms);return ms.ToArray();}
        }
    }
    public static void Register(){
        AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{
            var name=new AssemblyName(e.Name).Name;
            if(name!="Microsoft.Web.WebView2.Core"&&name!="Microsoft.Web.WebView2.Wpf")return null;
            lock(typeof(TerminalAssets)){
                return AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(x=>x.GetName().Name==name)
                    ??Assembly.Load(Read("vendor."+name+".dll"));
            }
        };
    }
    // Keep WebView2 data isolated per process. This avoids stale locks and ACLs
    // left by an older GPUDesk instance from blocking a new terminal session.
    internal static string Folder {get{return Path.Combine(Path.GetTempPath(),"GPUDesk-Terminal-"+Process.GetCurrentProcess().Id);}}
    public static string Loader(){
        var bytes=Read("vendor.WebView2Loader.dll");
        string folder=Path.Combine(Folder,"1.0.2903.40");
        Directory.CreateDirectory(folder);
        var file=Path.Combine(folder,"WebView2Loader.dll");
        if(!File.Exists(file)||!File.ReadAllBytes(file).SequenceEqual(bytes)){
            string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                File.WriteAllBytes(temp,bytes);
                if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
        return folder;
    }
    static string html;
    public static string Html(){
        if(html==null)html=Encoding.UTF8.GetString(Read("terminal.html"))
            .Replace("/*CSS*/",Encoding.UTF8.GetString(Read("vendor.xterm.css")))
            .Replace("/*TERM*/",Encoding.UTF8.GetString(Read("vendor.xterm.js")))
            .Replace("/*FIT*/",Encoding.UTF8.GetString(Read("vendor.addon-fit.js")));
        return html;
    }
 }
}
