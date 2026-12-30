using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

static class Store {
    internal static string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Harvest QuickTrack Personal");
    internal static JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength=32000000 };
    internal static string FileName { get {return Path.Combine(Root,"workspace.bin");} }
    internal static void Log(string category) {
        try {
            Directory.CreateDirectory(Root);
            var path=Path.Combine(Root,"events.log");
            if(File.Exists(path) && new FileInfo(path).Length>262144) File.WriteAllText(path,"");
            File.AppendAllText(path,DateTime.UtcNow.ToString("s")+"Z "+category+Environment.NewLine);
        } catch {}
    }
    internal static Workspace Load() {
        if(!File.Exists(FileName))return new Workspace();
        var bytes=ProtectedData.Unprotect(File.ReadAllBytes(FileName),null,DataProtectionScope.CurrentUser);
        return Json.Deserialize<Workspace>(Encoding.UTF8.GetString(bytes));
    }
    internal static void Save(Workspace state) {
        Directory.CreateDirectory(Root);
        var data=ProtectedData.Protect(Encoding.UTF8.GetBytes(Json.Serialize(state)),null,DataProtectionScope.CurrentUser);
        using(var f=new FileStream(FileName+".tmp",FileMode.Create,FileAccess.Write,FileShare.None)){
            f.Write(data,0,data.Length); f.Flush(true);
        }
        if(File.Exists(FileName))File.Replace(FileName+".tmp",FileName,null);
        else File.Move(FileName+".tmp",FileName);
    }
}
static class Vault {
    const string Name="Harvest QuickTrack/Personal";
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Credential {
        public uint Flags,Type;
        public string Target,Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME Written;
        public uint Size;
        public IntPtr Blob;
        public uint Persist,Count;
        public IntPtr Attributes;
        public string Alias,User;
    }
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool CredWrite(ref Credential c,int flags);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool CredRead(string name,int type,int flags,out IntPtr ptr);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool CredDelete(string name,int type,int flags);
    [DllImport("advapi32.dll")] static extern void CredFree(IntPtr ptr);
    internal static void Put(string account,string token) {
        var c=new Credential{Type=1,Target=Name,User=account,Persist=2,Size=(uint)token.Length*2,Blob=Marshal.StringToCoTaskMemUni(token)};
        try {if(!CredWrite(ref c,0))throw new Problem("Windows Credential Manager could not save the token.");}
        finally {Marshal.ZeroFreeCoTaskMemUnicode(c.Blob);}
    }
    internal static Harvest Read() {
        IntPtr p;
        if(!CredRead(Name,1,0,out p))return null;
        try {
            var c=(Credential)Marshal.PtrToStructure(p,typeof(Credential));
            return new Harvest(c.User,Marshal.PtrToStringUni(c.Blob,(int)c.Size/2));
        } finally {CredFree(p);}
    }
    internal static void Clear() {
        if(!CredDelete(Name,1,0) && Marshal.GetLastWin32Error()!=1168)throw new Problem("Remove the QuickTrack credential in Windows Credential Manager.");
    }
}
