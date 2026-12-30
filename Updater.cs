using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyVersion("1.6.0.0")]
[assembly: AssemblyFileVersion("1.6.0.0")]
[assembly: AssemblyProduct("Harvest QuickTrack Updater")]

static class QuickUpdate {
    // Match the exact distributed file for this edition.
    internal const string OldHash="0B3D6D9425A9DE1C9D50507367CA1E7F760708E339DE2AD4DA91FAA10FDDAA76";
    internal const string PreviousHash="86FB0945D0AB6EB91372A1AA0633C045442BB0F12665AF636B9CA55AF0515A95";
    internal const string InlineHash="D2739A58D019AA15D99591672B5211ABECFA6BBE1E61618A93F1EF9E205699EF";
    internal const string FilterHash="D0EAD6D631AEA212D1ECCB603CF5A986411175E78499BAF8DFF03367273B7A3F";
    internal const string BatchHash="C1A6CE0F16C0DC96A0DC5DF75766608AD06D63DC759FBD3C1B6E3D20E7EE1260";
    internal const string Edition="Public edition";
    const string Product="{24CBFE77-BCE2-4F2A-8F65-85A845D31FEC}";
    internal const string Title="Harvest QuickTrack  ·  Update to 1.6.0";
    internal static readonly string Local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    internal static readonly string Installed=Path.Combine(Local,"Programs","Harvest QuickTrack","HarvestQuickTrack.exe");
    internal static readonly byte[] App=Resource("QuickTrack16");
    internal static readonly byte[] Package=Resource("Setup16");
    internal static readonly string NewHash=Hash(App);
    [DllImport("msi.dll",CharSet=CharSet.Unicode)]
    static extern uint MsiGetProductInfo(string product,string property,StringBuilder value,ref uint size);
    static byte[] Resource(string name){
        using(var input=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using(var output=new MemoryStream()){input.CopyTo(output);return output.ToArray();}
    }
    static string Hex(byte[] hash){return BitConverter.ToString(hash).Replace("-","");}
    internal static string Hash(byte[] bytes){using(var h=SHA256.Create())return Hex(h.ComputeHash(bytes));}
    internal static string FileHash(string path){
        using(var f=File.OpenRead(path))using(var h=SHA256.Create())return Hex(h.ComputeHash(f));
    }
    internal static bool Same(string a,string b){return String.Equals(Path.GetFullPath(a),Path.GetFullPath(b),StringComparison.OrdinalIgnoreCase);}
    internal static string ProductVersion(){
        uint length=128;
        var answer=new StringBuilder((int)length);
        var code=MsiGetProductInfo(Product,"VersionString",answer,ref length);
        if(code==1605)return null;
        if(code!=0)throw new InvalidOperationException("Cannot verify the Windows Installer registration. Try again after closing other installers.");
        return answer.ToString();
    }
    internal static void CheckFile(string path){
        var f=new FileInfo(path);
        if(!f.Exists || !String.Equals(f.Extension,".exe",StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Choose your existing QuickTrack 1.3–1.5 executable.");
        if((f.Attributes & FileAttributes.ReparsePoint)!=0 || f.Length>2097152)
            throw new InvalidOperationException("Choose the original local QuickTrack file.");
        string digest=FileHash(path);
        if(digest==NewHash)throw new InvalidOperationException("This copy is already on QuickTrack 1.6.0.");
        if(digest!=OldHash && digest!=PreviousHash && digest!=InlineHash && digest!=FilterHash && digest!=BatchHash)throw new InvalidOperationException("This file does not match the original QuickTrack 1.3–1.5 "+Edition.ToLowerInvariant()+". Check the edition and select the original file.");
    }
    static bool Candidate(string path){
        try{return File.Exists(path)&&new FileInfo(path).Length<2097152 && new[]{OldHash,PreviousHash,InlineHash,FilterHash,BatchHash}.Contains(FileHash(path));}catch{return false;}
    }
    internal static List<string> FindCopies(){
        var paths=new List<string>{Installed};
        try{
            var start=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run","Harvest QuickTrack",null) as string;
            if(!String.IsNullOrEmpty(start))paths.Add(start.Trim('"'));
        }catch{}
        foreach(var process in Process.GetProcesses()){
            using(process)try{
                if(process.ProcessName.StartsWith("HarvestQuickTrack",StringComparison.OrdinalIgnoreCase))
                    paths.Add(process.MainModule.FileName);
            }catch{}
        }
        try{
            paths.AddRange(Directory.GetFiles(AppDomain.CurrentDomain.BaseDirectory,"HarvestQuickTrack*.exe",SearchOption.TopDirectoryOnly));
        }catch{}
        return paths.Where(p=>!String.IsNullOrEmpty(p) && !p.StartsWith(@"\\") && Candidate(p))
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
    internal static void WriteNew(string path,byte[] data){
        using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            file.Write(data,0,data.Length);file.Flush(true);
        }
    }
    internal static string BackupName(string path){
        return path+".previous-"+Guid.NewGuid().ToString("N").Substring(0,8)+".bak";
    }
    internal static string Portable(string path,Func<string,bool> verify){
        CheckFile(path);
        string temp=Path.Combine(Path.GetDirectoryName(path),Guid.NewGuid().ToString("N")+".tmp");
        string backup=BackupName(path);string sourceHash=FileHash(path);
        try{
            WriteNew(temp,App);
            if(FileHash(temp)!=NewHash)throw new IOException("Incomplete update. The original is unchanged.");
            CheckFile(path);
            File.Replace(temp,path,backup);
            try{
                if(FileHash(backup)!=sourceHash || FileHash(path)!=NewHash || !verify(path))
                    throw new IOException("The new file did not pass verification.");
            }catch{
                try{File.Replace(backup,path,null);}
                catch{throw new IOException("Could not restore automatically. Keep your backup at "+backup);}
                throw new IOException("Verification failed. The original file was restored.");
            }
            return backup;
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal static bool VerifyVersion(string file){
        return FileVersionInfo.GetVersionInfo(file).FileVersion=="1.6.0.0";
    }
    internal static string StageMsi(string root){
        string folder=Path.Combine(root,"QuickTrack Updates","1.6.0",Hash(Package).Substring(0,16));
        Directory.CreateDirectory(folder);
        string target=Path.Combine(folder,"QuickTrackSetup.msi");
        if(!File.Exists(target))WriteNew(target,Package);
        if(FileHash(target)!=Hash(Package))throw new IOException("Installer cache verification failed. No update was started.");
        return target;
    }
    internal static string InstallerArguments(string file){
        return "/i \""+file+"\" REINSTALL=ALL REINSTALLMODE=vamus /qb! /norestart";
    }
    internal static bool InstalledUpdate(){
        CheckFile(Installed);
        if(!new[]{"1.3.0","1.4.0","1.4.1","1.4.2","1.5.0"}.Contains(ProductVersion()))throw new InvalidOperationException("Windows Installer did not confirm a supported installation. No files were changed.");
        var package=StageMsi(Local);
        var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"msiexec.exe"),InstallerArguments(package)){
            UseShellExecute=false,WorkingDirectory=Environment.SystemDirectory
        };
        int code;
        using(var process=Process.Start(info)){process.WaitForExit();code=process.ExitCode;}
        if(code==3010)return true;
        if(code!=0)throw new IOException("Windows Installer returned "+code+". Close QuickTrack and any other installer, then retry. Do not uninstall first.");
        if(ProductVersion()!="1.6.0" || !File.Exists(Installed) || FileHash(Installed)!=NewHash)
            throw new IOException("Windows Installer finished but the 1.6.0 installation could not be verified. Check Installed apps before retrying.");
        return false;
    }
    internal static bool Apply(string path,out string backup){
        backup=null;
        bool owner;
        using(var mutex=new Mutex(true,@"Local\HarvestQuickTrack",out owner)){
            if(!owner)throw new InvalidOperationException("Exit QuickTrack from its system tray menu, then click Update again. Your timer can continue in Harvest.");
            CheckFile(path);
            if(Same(path,Installed))return InstalledUpdate();
            backup=Portable(path,VerifyVersion);
            return false;
        }
    }
    [STAThread] static void Main(){
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new UpdateWindow());
    }
}

class UpdateWindow : Form {
    readonly ComboBox targets=new ComboBox();
    readonly Button update=new Button(),browse=new Button(),cancel=new Button();
    readonly Label status=new Label();
    bool working;
    public UpdateWindow(){
        Text=QuickUpdate.Title;StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;MinimizeBox=false;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Font=new Font("Segoe UI",10);AutoScaleMode=AutoScaleMode.Font;
        ClientSize=new Size(550,336);BackColor=Color.FromArgb(28,29,37);ForeColor=Color.White;
        LabelText("QUICKTRACK     /     "+QuickUpdate.Edition.ToUpperInvariant(),22,16,25,10,Color.FromArgb(255,169,86));
        LabelText("Update to 1.6.0",22,42,44,20,Color.White);
        LabelText("Exit QuickTrack from the tray first. Choose your existing app below. Your credentials, settings and pending time entries stay on this PC.",22,91,58,10,Color.Gainsboro);
        targets.SetBounds(22,157,397,30);targets.DropDownStyle=ComboBoxStyle.DropDownList;
        targets.DropDownWidth=700;Controls.Add(targets);
        MakeButton(browse,"Browse…",428,154,100,false);
        status.SetBounds(22,199,506,62);status.ForeColor=Color.Gainsboro;Controls.Add(status);
        MakeButton(cancel,"Cancel",244,274,100,false);
        MakeButton(update,"Update to 1.6.0",354,274,174,true);
        CancelButton=cancel;cancel.Click+=(o,e)=>Close();
        FormClosing+=(o,e)=>{if(working)e.Cancel=true;};
        browse.Click+=(o,e)=>Browse();update.Click+=(o,e)=>Install();
        targets.SelectedIndexChanged+=(o,e)=>Describe();
        foreach(var path in QuickUpdate.FindCopies())targets.Items.Add(path);
        if(targets.Items.Count==1)targets.SelectedIndex=0;
        Describe();
    }
    void LabelText(string text,int x,int y,int h,float size,Color color){
        var label=new Label{Text=text,ForeColor=color,Font=new Font("Segoe UI",size,size==10?FontStyle.Regular:FontStyle.Bold)};
        label.SetBounds(x,y,506,h);Controls.Add(label);
    }
    void MakeButton(Button b,string text,int x,int y,int width,bool primary){
        b.Text=text;b.SetBounds(x,y,width,38);b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;
        b.BackColor=primary?Color.FromArgb(255,130,25):Color.FromArgb(62,62,72);
        b.ForeColor=primary?Color.Black:Color.White;b.Cursor=Cursors.Hand;Controls.Add(b);
    }
    void Describe(){
        string path=targets.SelectedItem as string;update.Enabled=path!=null;
        status.Text=path==null?(targets.Items.Count>0?"Select the copy to update.":"Use Browse to locate the original 1.3–1.5 executable."):
            (QuickUpdate.Same(path,QuickUpdate.Installed)?"Windows Installer will update this installation in place.":"Portable copy. A backup will be kept beside the original executable.");
    }
    void Browse(){
        using(var d=new OpenFileDialog{Title="Choose Harvest QuickTrack 1.3–1.5",Filter="Windows application (*.exe)|*.exe",CheckFileExists=true}){
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            try{
                QuickUpdate.CheckFile(d.FileName);
                if(!targets.Items.Contains(d.FileName))targets.Items.Add(d.FileName);
                targets.SelectedItem=d.FileName;Describe();
            }catch(Exception ex){MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        }
    }
    async void Install(){
        string path=targets.SelectedItem as string;
        if(working || path==null)return;
        working=true;targets.Enabled=browse.Enabled=update.Enabled=cancel.Enabled=false;
        status.Text="Verifying and updating QuickTrack…";string backup=null;
        try{
            bool restart=await System.Threading.Tasks.Task.Run(()=>QuickUpdate.Apply(path,out backup));
            working=false;
            if(restart)MessageBox.Show(this,"Windows Installer requires a restart. Restart Windows before opening QuickTrack.",Text);
            else MessageBox.Show(this,"QuickTrack 1.6.0 is ready. Open it from the same location as before."+(backup==null?"":"\n\nPrevious version backup\n"+backup),Text,MessageBoxButtons.OK,MessageBoxIcon.Information);
            Close();
        }catch(Exception ex){
            working=false;targets.Enabled=browse.Enabled=update.Enabled=cancel.Enabled=true;
            Describe();MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
    }
}

