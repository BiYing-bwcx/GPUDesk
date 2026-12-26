using System;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace GPUDesk {
 static class SessionLogin {
    public const string Envelope="GPUDESK_ONCE";
    public const string Channel="GPUDESK_CHANNEL";
    public static string VaultFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GPUDesk","credentials.dat");
    static readonly Dictionary<string,string> once=new Dictionary<string,string>();
    static readonly Dictionary<string,string> saved=new Dictionary<string,string>();
    static byte[] Entropy(string target){return Encoding.UTF8.GetBytes("GPUDesk credential v1\n"+target);}
    public static string Protect(string target,string password){
        if(String.IsNullOrEmpty(password)||password.IndexOfAny(new[]{'\0','\r','\n'})>=0)
            throw new ArgumentException("请输入非空的单行密码。");
        var data=Encoding.UTF8.GetBytes(password);
        try{return Convert.ToBase64String(ProtectedData.Protect(data,Entropy(target),DataProtectionScope.CurrentUser));}
        finally{Array.Clear(data,0,data.Length);}
    }
    static byte[] Unprotect(string target,string envelope){
        var blob=Convert.FromBase64String(envelope);
        try{return ProtectedData.Unprotect(blob,Entropy(target),DataProtectionScope.CurrentUser);}
        catch(CryptographicException){return ProtectedData.Unprotect(blob,Encoding.UTF8.GetBytes(target),DataProtectionScope.CurrentUser);}
    }
    static Dictionary<string,string> ReadVault(){
        if(!File.Exists(VaultFile))return new Dictionary<string,string>();
        var values=new JavaScriptSerializer().Deserialize<Dictionary<string,string>>(File.ReadAllText(VaultFile,Encoding.UTF8).TrimStart('\uFEFF'));
        if(values==null)throw new InvalidDataException("凭据文件格式有误。");
        return values;
    }
    static void WriteVault(Dictionary<string,string> values){
        Directory.CreateDirectory(Path.GetDirectoryName(VaultFile));
        string temp=VaultFile+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(temp,new JavaScriptSerializer().Serialize(values),Encoding.UTF8);
            if(File.Exists(VaultFile))File.Replace(temp,VaultFile,null);else File.Move(temp,VaultFile);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public static void LoadVault(Settings settings){
        lock(saved){
            saved.Clear();
            var vault=ReadVault();
            foreach(var server in settings.Servers){
                string value;
                if(!vault.TryGetValue(server.Target,out value)||String.IsNullOrEmpty(value))continue;
                try{
                    var bytes=Unprotect(server.Target,value);
                    Array.Clear(bytes,0,bytes.Length);
                    saved[server.Target]=value;
                }catch(CryptographicException){}catch(FormatException){}
            }
        }
    }
    public static string Saved(string target){
        lock(saved){string item;return saved.TryGetValue(target,out item)?item:null;}
    }
    public static void Commit(string target,string value){
        if(String.IsNullOrEmpty(value))return;
        lock(saved){
            var vault=ReadVault();
            vault[target]=value;
            WriteVault(vault);
            saved[target]=value;
        }
    }
    public static void Forget(string target){
        lock(saved){
            once.Remove(target);saved.Remove(target);
            var vault=ReadVault();
            if(vault.Remove(target))WriteVault(vault);
        }
    }
    public static void Load(Settings settings){
        string line;
        using(var reader=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8))line=reader.ReadLine();
        if(String.IsNullOrEmpty(line))throw new IOException("未收到本次登录信息。");
        var values=new JavaScriptSerializer().Deserialize<Dictionary<string,string>>(line);
        lock(saved)foreach(var server in settings.Servers){
            string value;
            if(values.TryGetValue(server.Target,out value)&&!String.IsNullOrEmpty(value))once[server.Target]=value;
        }
    }
    public static string Take(string target){
        lock(saved){
            string value;
            if(!once.TryGetValue(target,out value))return null;
            once.Remove(target);return value;
        }
    }
    // The OpenSSH prompt is a separate process. Share only a DPAPI blob,
    // per login attempt, and keep it in memory until authentication succeeds.
    public sealed class Attempt:IDisposable {
        public readonly string Name=@"Local\GPUDesk."+Guid.NewGuid().ToString("N");
        const int Size=32768;
        readonly MemoryMappedFile map;
        public Attempt(){map=MemoryMappedFile.CreateNew(Name,Size);}
        public static void Send(string name,string value){
            if(String.IsNullOrEmpty(name))return;
            var bytes=Encoding.ASCII.GetBytes(value);
            if(bytes.Length>Size-4)throw new ArgumentException("密码过长。");
            using(var file=MemoryMappedFile.OpenExisting(name,MemoryMappedFileRights.Write))
            using(var view=file.CreateViewAccessor(0,Size,MemoryMappedFileAccess.Write)){
                view.WriteArray(4,bytes,0,bytes.Length);view.Write(0,bytes.Length);
            }
        }
        public string Read(){
            using(var view=map.CreateViewAccessor(0,Size,MemoryMappedFileAccess.Read)){
                int count=view.ReadInt32(0);
                if(count<=0||count>Size-4)return null;
                var bytes=new byte[count];view.ReadArray(4,bytes,0,count);
                return Encoding.ASCII.GetString(bytes);
            }
        }
        public void Dispose(){map.Dispose();}
    }
    public static bool PasswordPrompt(string prompt){
        return prompt!=null&&prompt.TrimEnd().EndsWith("password:",StringComparison.OrdinalIgnoreCase);
    }
    public static int Answer(string target,string prompt,string envelope){
        if(String.IsNullOrEmpty(target)||!PasswordPrompt(prompt))return 1;
        byte[] secret=null;
        try{
            secret=Unprotect(target,envelope);
            if(secret.Length==0||Array.IndexOf(secret,(byte)10)>=0||Array.IndexOf(secret,(byte)13)>=0)return 1;
            using(var output=Console.OpenStandardOutput()){
                output.Write(secret,0,secret.Length);output.WriteByte(10);
            }
            return 0;
        }catch{return 1;}
        finally{if(secret!=null)Array.Clear(secret,0,secret.Length);}
    }
 }
}
