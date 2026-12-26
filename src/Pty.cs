using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace GPUDesk {
 // Windows pseudo console. No command is passed via a local shell.
 sealed class Pty:IDisposable {
    [StructLayout(LayoutKind.Sequential)]
    struct Coord {
        short x,y;
        internal Coord(int cols,int rows){x=(short)Math.Max(2,Math.Min(800,cols));y=(short)Math.Max(2,Math.Min(400,rows));}
    }
    [StructLayout(LayoutKind.Sequential)]
    struct StartupEx {
        public int cb;
        public IntPtr reserved,desktop,title;
        public int x,y,w,h,cols,rows,fill,flags;
        public short show,bytes;
        public IntPtr reserved2,stdin,stdout,stderr,attributes;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct ProcInfo {public IntPtr process,thread;public int pid,tid;}
    [DllImport("kernel32",SetLastError=true)]static extern bool CreatePipe(out SafeFileHandle read,out SafeFileHandle write,IntPtr sa,int size);
    [DllImport("kernel32")]static extern int CreatePseudoConsole(Coord size,SafeFileHandle read,SafeFileHandle write,uint flags,out IntPtr handle);
    [DllImport("kernel32")]static extern int ResizePseudoConsole(IntPtr handle,Coord size);
    [DllImport("kernel32")]static extern void ClosePseudoConsole(IntPtr h);
    [DllImport("kernel32",SetLastError=true)]static extern bool InitializeProcThreadAttributeList(IntPtr list,int count,int flags,ref IntPtr size);
    [DllImport("kernel32",SetLastError=true)]static extern bool UpdateProcThreadAttribute(IntPtr list,int flags,IntPtr attr,IntPtr value,IntPtr size,IntPtr prev,IntPtr ret);
    [DllImport("kernel32")]static extern void DeleteProcThreadAttributeList(IntPtr list);
    [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CreateProcessW(string exe,StringBuilder cmd,IntPtr a,IntPtr b,bool inherit,uint flags,IntPtr env,string cwd,ref StartupEx si,out ProcInfo pi);
    [DllImport("kernel32")]static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32")]static extern bool TerminateProcess(IntPtr h,int code);
    [DllImport("kernel32")]static extern uint WaitForSingleObject(IntPtr handle,uint wait);
    IntPtr console,process;
    FileStream input,output;
    volatile bool dead;
    public bool Active {get{return !dead&&process!=IntPtr.Zero;}}
    static void Check(bool result){if(!result)throw new Win32Exception(Marshal.GetLastWin32Error());}
    public static string Arguments(Server s){
        s.Validate();
        return "-tt -o ForwardAgent=no -o ForwardX11=no -o ClearAllForwardings=yes -o PermitLocalCommand=no -o StrictHostKeyChecking=ask -o ServerAliveInterval=30 -o ConnectTimeout=12 "
            +(s.Port==""?"":"-p "+s.Port+" ")+(s.User==""?"":"-l "+s.User+" ")
            +(s.Key==""?"":"-o IdentitiesOnly=yes -i \""+s.Key+"\" ")+s.Host;
    }
    static IntPtr LoginEnvironment(string target,string envelope){
        var env=new System.Collections.Generic.SortedDictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(System.Collections.DictionaryEntry pair in Environment.GetEnvironmentVariables())
            env[(string)pair.Key]=(string)pair.Value;
        env.Remove(SessionLogin.Channel);
        env[SessionLogin.Envelope]=envelope;
        env["GPUDESK_PROMPT"]=target;
        env["SSH_ASKPASS"]=System.Reflection.Assembly.GetExecutingAssembly().Location;
        env["SSH_ASKPASS_REQUIRE"]="force";
        env["DISPLAY"]="GPUDesk";
        var block=new StringBuilder();
        foreach(var item in env)block.Append(item.Key).Append('=').Append(item.Value).Append('\0');
        return Marshal.StringToHGlobalUni(block.ToString());
    }
    public void Start(string arguments,int cols,int rows,Action<string> receive,Action ended,string target){
        string ssh=Path.Combine(Environment.SystemDirectory,@"OpenSSH\ssh.exe");
        if(!File.Exists(ssh))throw new IOException("找不到 Windows OpenSSH 客户端。");
        SafeFileHandle r=null,w=null,read=null,write=null;
        IntPtr ptr=IntPtr.Zero,size=IntPtr.Zero;bool initialized=false;
        try{
            Check(CreatePipe(out r,out write,IntPtr.Zero,0));
            Check(CreatePipe(out read,out w,IntPtr.Zero,0));
            Marshal.ThrowExceptionForHR(CreatePseudoConsole(new Coord(cols,rows),r,w,0,out console));
            r.Dispose();w.Dispose();
            InitializeProcThreadAttributeList(IntPtr.Zero,1,0,ref size);
            ptr=Marshal.AllocHGlobal(size);
            Check(InitializeProcThreadAttributeList(ptr,1,0,ref size));initialized=true;
            Check(UpdateProcThreadAttribute(ptr,0,new IntPtr(0x20016),console,new IntPtr(IntPtr.Size),IntPtr.Zero,IntPtr.Zero));
            var si=new StartupEx{cb=Marshal.SizeOf(typeof(StartupEx)),attributes=ptr};
            ProcInfo pi;
            var saved=SessionLogin.Saved(target);
            var env=IntPtr.Zero;
            try{
                if(saved!=null){
                    arguments="-o StrictHostKeyChecking=yes -o NumberOfPasswordPrompts=1 -o PreferredAuthentications=password "+arguments;
                    env=LoginEnvironment(target,saved);
                }
                Check(CreateProcessW(ssh,new StringBuilder("\""+ssh+"\" "+arguments),IntPtr.Zero,IntPtr.Zero,false,0x80000u|(env==IntPtr.Zero?0u:0x400u),env,null,ref si,out pi));
            }finally{if(env!=IntPtr.Zero)Marshal.FreeHGlobal(env);}
            process=pi.process;CloseHandle(pi.thread);
            input=new FileStream(write,FileAccess.Write,4096,false);output=new FileStream(read,FileAccess.Read,4096,false);
            var proc=process;
            Task.Run(()=>{
                try{
                    using(var reader=new StreamReader(output,new UTF8Encoding(false))){
                        char[] buffer=new char[8192];int n;
                        while((n=reader.Read(buffer,0,buffer.Length))>0)if(!dead)receive(new string(buffer,0,n));
                    }
                }catch(IOException){}catch(ObjectDisposedException){}
                if(!dead)ended();
            });
            Task.Run(()=>{
                WaitForSingleObject(proc,0xffffffff);
                lock(this){process=IntPtr.Zero;CloseHandle(proc);CloseConsole();}
            });
        }catch{
            if(write!=null)write.Dispose();if(read!=null)read.Dispose();
            Dispose();throw;
        }finally{
            if(r!=null)r.Dispose();if(w!=null)w.Dispose();
            if(initialized)DeleteProcThreadAttributeList(ptr);
            if(ptr!=IntPtr.Zero)Marshal.FreeHGlobal(ptr);
        }
    }
    public void Resize(int cols,int rows){
        lock(this){if(!dead&&console!=IntPtr.Zero)ResizePseudoConsole(console,new Coord(cols,rows));}
    }
    readonly SemaphoreSlim writing=new SemaphoreSlim(1);
    public async void Send(string text){
        await writing.WaitAsync();
        try{
            if(!Active)return;
            byte[] data=Encoding.UTF8.GetBytes(text);
            await Task.Run(()=>{input.Write(data,0,data.Length);input.Flush();});
        }catch(IOException){}catch(ObjectDisposedException){}finally{writing.Release();}
    }
    void CloseConsole(){
        var h=console;console=IntPtr.Zero;
        if(h!=IntPtr.Zero)Task.Run(()=>ClosePseudoConsole(h));
    }
    public void Dispose(){
        lock(this){
            if(dead)return;dead=true;
            if(process!=IntPtr.Zero)TerminateProcess(process,1);
            CloseConsole();
            if(input!=null)Task.Run(()=>{try{input.Dispose();}catch(IOException){}});
        }
    }
 }
}
