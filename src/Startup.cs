using System;
using System.Reflection;
using Microsoft.Win32;

namespace GPUDesk {
 static class Startup {
    // Never register on launch. Only the explicit local switch changes this entry.
#if TEST
    public static bool Enabled {get;private set;}
    public static void Set(bool value){Enabled=value;}
#else
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Entry="GPUDesk";
    public static bool Enabled {
        get {
            using(var key=Registry.CurrentUser.OpenSubKey(RunKey))
                return key!=null&&key.GetValue(Entry)!=null;
        }
    }
    public static void Set(bool value){
        using(var key=Registry.CurrentUser.CreateSubKey(RunKey)){
            if(value)key.SetValue(Entry,"\""+Assembly.GetExecutingAssembly().Location+"\"",RegistryValueKind.String);
            else key.DeleteValue(Entry,false);
        }
    }
#endif
 }
}
