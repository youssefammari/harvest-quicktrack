using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

class UpgradeTests {
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
    static void Reject(Action fn,string name){
        try{fn();}catch(InvalidOperationException){Check(true,name);return;}
        throw new Exception("Not rejected: "+name);
    }
    [STAThread] public static int Main(string[] args){
        try{
            string root=Path.Combine(Path.GetFullPath("upgrade-tests"),Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            Check(QuickUpdate.FileHash(Path.Combine(args[0],"HarvestQuickTrack.exe"))==QuickUpdate.NewHash,"bundled executable matches 1.4.2");
            var cache=QuickUpdate.StageMsi(root);
            Check(QuickUpdate.FileHash(cache)==QuickUpdate.FileHash(Path.Combine(args[0],"QuickTrackSetup.msi")),"bundled MSI matches 1.4.2");
            Check(QuickUpdate.StageMsi(root)==cache,"installer cache reuse");
            File.WriteAllText(cache,"corrupt test copy");
            bool refused=false;
            try{QuickUpdate.StageMsi(root);}catch(IOException){refused=true;}
            Check(refused,"damaged MSI rejected");
            Check(QuickUpdate.InstallerArguments("C:\\My files\\QuickTrackSetup.msi").Contains("\"C:\\My files\\QuickTrackSetup.msi\" REINSTALL=ALL REINSTALLMODE=vamus"),"MSI in-place options and path quoting");
            var other=Path.Combine(root,"other.exe");File.WriteAllText(other,"Unrelated");
            Reject(()=>QuickUpdate.CheckFile(other),"foreign executable refused");
            Check(File.ReadAllText(other)=="Unrelated","unrelated file unchanged");
            if(args.Length>1 && args[1]!="--window"){
                var old=Path.Combine(root,"HarvestQuickTrack-1.3.0.exe");
                File.Copy(args[1],old);
                var sentinel=Path.Combine(root,"workspace.bin");File.WriteAllText(sentinel,"pending data");
                var backup=QuickUpdate.Portable(old,QuickUpdate.VerifyVersion);
                Check(QuickUpdate.FileHash(old)==QuickUpdate.NewHash && QuickUpdate.VerifyVersion(old),"previous copy replaced in place with verified 1.4.2");
                Check(QuickUpdate.FileHash(backup)==QuickUpdate.FileHash(args[1]),"exact original backed up");
                Reject(()=>QuickUpdate.CheckFile(old),"already current refused");
                string failed=Path.Combine(root,"test.exe");File.Copy(args[1],failed);
                bool restored=false;
                try{QuickUpdate.Portable(failed,p=>false);}catch(IOException){restored=true;}
                Check(restored && QuickUpdate.FileHash(failed)==QuickUpdate.FileHash(args[1]),"rollback after injected verification failure");
                Check(File.ReadAllText(sentinel)=="pending data","data file unchanged");
                string tmp=null;
                using(var lockTest=new Mutex(false,@"Local\HarvestQuickTrack"))
                    Reject(()=>QuickUpdate.Apply(failed,out tmp),"running tracker guard");
                if(args.Length>2 && args[2]!="--window")Reject(()=>QuickUpdate.CheckFile(args[2]),"wrong edition refused");
            }
            if(Array.IndexOf(args,"--window")>=0){
                Application.EnableVisualStyles();
                using(var w=new UpdateWindow()){
                    w.Opacity=0;w.ShowInTaskbar=false;w.Show();w.PerformLayout();
                    foreach(Control control in w.Controls){
                        if(!w.ClientRectangle.Contains(control.Bounds))throw new Exception("Updater control clipped");
                        if(control is ComboBox)((ComboBox)control).Items.Clear();
                    }
                    Check(true,"updater controls fit");
                    using(var b=new System.Drawing.Bitmap(w.ClientSize.Width,w.ClientSize.Height)){

                        w.DrawToBitmap(b,new System.Drawing.Rectangle(0,0,b.Width,b.Height));
                        b.Save("upgrade-tests/window.png",System.Drawing.Imaging.ImageFormat.Png);
                    }
                    w.Close();
                }
            }
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}


