using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyVersion("2.1.0.0")]
[assembly: AssemblyFileVersion("2.1.0.0")]
[assembly: AssemblyProduct("Harvest QuickTrack")]

partial class Desktop {
    Window w;
    Workspace s;
    Harvest api;
    Forms.NotifyIcon tray;
    bool preview,busy,loading,online,expanded=true,verified,hotH,hotT;
    DateTime next,assignments,remind=DateTime.Now.AddHours(2);
    Entry editing;
    List<Pick> shortcuts=new List<Pick>();
    ComboBox projects,tasks,quick;
    ScrollViewer details;
    T Find<T>(string n) where T:class{return (T)w.FindName(n);}
    Button B(string n){return Find<Button>(n);}
    TextBlock L(string n){return Find<TextBlock>(n);}
    TextBox Box(string n){return Find<TextBox>(n);}
    CheckBox Check(string n){return Find<CheckBox>(n);}
    void Show(string n,bool show){Find<UIElement>(n).Visibility=show?Visibility.Visible:Visibility.Collapsed;}
    void Notice(string message){L("Notice").Text=message;Show("Notice",!String.IsNullOrEmpty(message));}
    void Persist(){if(!preview)Store.Save(s);}
    bool Confirm(string question){return MessageBox.Show(w,question,"Harvest QuickTrack",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;}
    void Bind(string name,Action fn){B(name).Click+=(a,b)=>fn();}
    [STAThread] public static void Main(string[] args){
        MeetingFiles.EnableLongPaths();
        if(args.Length>0&&args[0]=="--benchmark"){Environment.Exit(MeetingBenchmark.Run(args));return;}
        bool demo=args.Contains("--demo");
        bool owner;
        using(var mutex=new Mutex(true,@"Local\HarvestQuickTrack"+(demo?"Preview":""),out owner)){
            if(!owner){MessageBox.Show("QuickTrack is already running. Open it from the system tray.");return;}
            try {
                var app=new Application();
                app.DispatcherUnhandledException+=(o,e)=>{Store.Log(e.Exception.GetType().Name);MessageBox.Show("QuickTrack could not complete the operation. Check local storage and reopen the widget.");app.Shutdown(1);e.Handled=true;};
                System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
                var desktop=new Desktop(demo);
                desktop.Attach();app.Run(desktop.w);
            }catch(Exception ex){Store.Log(ex.GetType().Name);MessageBox.Show("QuickTrack could not start. Check access to its local data and Windows Credential Manager.");}
        }
    }
    public Desktop(bool demo){
        preview=demo;
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Widget.xaml"))w=(Window)XamlReader.Load(stream);
        s=demo?Sample():Store.Load();
        api=demo?null:Vault.Read();
        projects=Find<ComboBox>("Projects");tasks=Find<ComboBox>("Tasks");quick=Find<ComboBox>("Quick");
        details=Find<ScrollViewer>("Details");
        details.MaxHeight=Math.Max(200,Math.Min(580,SystemParameters.WorkArea.Height-205));
        if(s.X>=0 && s.Y>=0){w.WindowStartupLocation=WindowStartupLocation.Manual;w.Left=s.X;w.Top=s.Y;}
        w.SizeChanged+=(a,b)=>Fit();
        Find<Grid>("Grip").MouseLeftButtonDown+=(a,b)=>{if(b.LeftButton==MouseButtonState.Pressed){w.DragMove();Fit();s.X=w.Left;s.Y=w.Top;Persist();}};
        Bind("ExitDot",()=>{if(s.Recording.CloseToTray)w.Hide();else Exit();});
        Bind("ZoomDot",()=>{if(!busy){if(Find<StackPanel>("MainPanel").IsVisible)Expand(!expanded);else Home();}});
        Find<Slider>("Transparency").ValueChanged+=(o,e)=>PreviewTheme();
        Check("Light").Click+=(o,e)=>PreviewTheme();
        Bind("Pin",()=>{s.Pinned=!s.Pinned;Theme();Persist();});
        Bind("HideBtn",()=>w.Hide());
        Bind("Expand",()=>Expand(!expanded));
        Bind("Prefs",()=>{if(!busy){if(Find<StackPanel>("Settings").IsVisible)Home();else Settings();}});
        Bind("Apply",Apply);
        Bind("Quit",Exit);
        Bind("Relink",()=>Page("Account"));
        Bind("Logout",Logout);
        Bind("Back",Home);
        Bind("Portal",()=>{try{Process.Start("https://id.getharvest.com/developers");}catch{Notice("Visit id.getharvest.com/developers for your token.");}});
        Bind("Connect",()=>Run(Connect));
        Bind("Refresh",()=>Run(()=>Refresh(true)));
        Bind("Play",()=>Run(()=>Toggle(false)));
        Bind("Go",()=>Run(()=>Toggle(true)));
        Bind("Manual",()=>Edit(null));
        Bind("Cancel",Cancel);
        Bind("Save",()=>Run(SaveEntry));
        Bind("Star",()=>{var p=Picked();if(p==null)return;if(!s.Stars.Remove(p.Key))s.Stars.Insert(0,p.Key);Persist();Shortcuts();Tick();});
        projects.SelectionChanged+=(a,b)=>{if(!loading)SelectTasks(null);};
        tasks.SelectionChanged+=(a,b)=>{if(!loading)Selected();};
        quick.SelectionChanged+=(a,b)=>{
            if(loading||quick.SelectedIndex<=0)return;
            var p=shortcuts[quick.SelectedIndex-1];quick.SelectedIndex=0;
            if(busy)return;
            Cancel();Choose(p);Box("Notes").Clear();
            if(s.Running()==null||s.Running().Key!=p.Key)Run(()=>Toggle(true));
        };
        Find<DatePicker>("Day").DisplayDateEnd=DateTime.Today;
        InitCalendar();InitReports();InitDescriptions();InitRecording();InitMeeting();Theme();Home();
    }
    public void Attach(){
        w.SourceInitialized+=(a,b)=>Shell();
        w.Loaded+=(a,b)=>{
            Fit();
            var pulse=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
            pulse.Tick+=(o,e)=>{
                Tick();
                if(!busy && !DraftOpen && api!=null && DateTime.Now>=next && Find<StackPanel>("MainPanel").Visibility==Visibility.Visible)
                    Run(()=>Refresh(false));
            };
            pulse.Start();
            if(api!=null)Run(()=>Refresh(true));
        };
    }
    void Fit(){
        if(!w.IsLoaded)return;
        var area=SystemParameters.WorkArea;
        w.Left=Math.Max(area.Left,Math.Min(w.Left,area.Right-w.ActualWidth));
        w.Top=Math.Max(area.Top,Math.Min(w.Top,area.Bottom-w.ActualHeight));
    }
    void Expand(bool open){
        expanded=open;B("Expand").Content=open?"\uE70E":"\uE70D";
        double from=details.ActualHeight;
        details.BeginAnimation(FrameworkElement.HeightProperty,null);
        details.Height=Double.NaN;details.Measure(new Size(400,details.MaxHeight));
        var anim=new DoubleAnimation(from,open?details.DesiredSize.Height:0,TimeSpan.FromMilliseconds(190)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
        details.Height=open?Double.NaN:0;details.BeginAnimation(FrameworkElement.HeightProperty,anim);
    }
    void PreviewTheme(){
        int value=(int)Find<Slider>("Transparency").Value;
        L("TransparencyValue").Text=value+"%";
        Paint(Check("Light").IsChecked==true,value);
    }
    void Theme(){Paint(s.Light,s.Transparency);}
    void Paint(bool light,int amount){
        string[] colors=light?
            new[]{"#F6F7FA","#99FFFFFF","#161820","#414451","#A13F00","#68FFFFFF","#60FFFFFF","#29202841"}:
            new[]{"#24252C","#20FFFFFF","#FFFFFF","#E1E2EC","#FFAD61","#16FFFFFF","#28FFFFFF","#38FFFFFF"};
        int i=0;
        foreach(var name in new[]{"Base","Surface","Ink","Muted","Accent","Pane","Edge","Track"})
            w.Resources[name]=new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors[i++]));
        var tint=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(.88,1),Opacity=1-Math.Min(50,Math.Max(0,amount))/100.0};
        var stops=light?new[]{"#FFFFFF","#E7EBF5","#F1F1F8","#FFF5EE"}:new[]{"#3B3B47","#1C1D27","#191B24","#342C2B"};
        for(int j=0;j<4;j++)tint.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(stops[j]),j/3.0));
        w.Resources["GlassTint"]=tint;
        w.Topmost=s.Pinned;B("Pin").SetResourceReference(Control.ForegroundProperty,s.Pinned?"Accent":"Muted");
    }
    void Page(string name){
        if(name!="CalendarPanel")ClearCalendar();
        if(name!="ReportPanel")ResetUnderHours();
        foreach(string panel in new[]{"MainPanel","Account","Settings","ReportPanel","CalendarPanel","RecorderPanel"})Show(panel,panel==name);
        Show("Expand",name=="MainPanel");Show("Back",api!=null);Show("Prefs",name!="ReportPanel"&&name!="CalendarPanel");
        B("ZoomDot").IsEnabled=name!="Account"||api!=null;
        B("ZoomDot").ToolTip=name=="MainPanel"?"Toggle compact mode":"Return to QuickTrack";
        if(name!="Settings")Theme();
        Find<PasswordBox>("Token").Clear();Notice(null);
    }
    void Home(){
        Page(preview||api!=null?"MainPanel":"Account");Render();
    }
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    void Settings(){
        Page("Settings");Check("AdvancedWriter").IsChecked=s.AdvancedWriter;Check("Light").IsChecked=s.Light;Check("Alerts").IsChecked=s.Alerts;
        Find<Slider>("Transparency").Value=s.Transparency;PreviewTheme();
        Show("MemberOptions",s.MemberSettings);
        Check("Intervals").IsChecked=s.Stamps;
        var first=Find<ComboBox>("FirstDay");
        first.ItemsSource=new[]{DayOfWeek.Monday,DayOfWeek.Sunday,DayOfWeek.Saturday};first.SelectedItem=s.First;
        Check("Auto").IsEnabled=!preview;
        try{Check("Auto").IsChecked=!preview && Registry.GetValue(@"HKEY_CURRENT_USER\"+RunKey,"Harvest QuickTrack",null)!=null;}
        catch(System.Security.SecurityException){Check("Auto").IsEnabled=false;}
        catch(UnauthorizedAccessException){Check("Auto").IsEnabled=false;}
        Box("Target").Text=s.Goal.ToString(CultureInfo.CurrentCulture);
        Show("Logout",!preview && (api!=null||s.User!=0));Show("Relink",api!=null);
        if(!preview && (!hotH||!hotT))Notice("A shortcut is in use by another application.");
    }
    void Apply(){
        if(s.MemberSettings && s.Stamps!=(Check("Intervals").IsChecked==true) && (s.Queue.Count>0||s.Local!=null)){
            Notice("Finish local tracking and resolve pending changes before switching time formats.");return;
        }
        double goal;
        if(!Double.TryParse(Box("Target").Text,out goal)||!(goal>0 && goal<=24)){Notice("Enter a daily goal above 0 and up to 24 hours.");return;}
        bool startupDenied=false;
        try{if(!preview && Check("Auto").IsEnabled)using(var key=Registry.CurrentUser.CreateSubKey(RunKey)){
            if(Check("Auto").IsChecked==true)key.SetValue("Harvest QuickTrack","\""+Assembly.GetExecutingAssembly().Location+"\"");
            else key.DeleteValue("Harvest QuickTrack",false);
        }}catch(System.Security.SecurityException){startupDenied=true;}
        catch(UnauthorizedAccessException){startupDenied=true;}
        if(s.MemberSettings){s.Stamps=Check("Intervals").IsChecked==true;s.First=(DayOfWeek)Find<ComboBox>("FirstDay").SelectedItem;Cancel();}
        s.Transparency=(int)Find<Slider>("Transparency").Value;
        s.AdvancedWriter=Check("AdvancedWriter").IsChecked==true;s.Light=Check("Light").IsChecked==true;s.Alerts=Check("Alerts").IsChecked==true;s.Goal=goal;Theme();Persist();Home();
        if(startupDenied)Notice("Preferences saved. Windows blocked the startup setting.");
    }
    void Logout(){
        if(RecordingActive){Notice("Stop and save the current recording before disconnecting.");return;}
        if(s.Local!=null||s.Queue.Count>0){Notice("Finish local tracking and resolve pending changes before disconnecting.");return;}
        if(!Confirm("Remove this device’s credential, preferences and cache? Harvest timers will keep running."))return;
        Vault.Clear();if(api!=null)api.Dispose();api=null;verified=online=false;s=new Workspace();Persist();Cancel();Box("Notes").Clear();Theme();Home();
    }
    async Task Connect(){
        var field=Find<PasswordBox>("Token");
        string id=Box("AccountId").Text.Trim(),token=field.Password.Trim();field.Clear();
        long number;
        if(id.Length!=0 && (!long.TryParse(id,NumberStyles.None,CultureInfo.InvariantCulture,out number)||number<=0))
            throw new Problem("Leave Account ID blank or enter a numeric Harvest account ID.");
        if(token.Length==0||token.Any(Char.IsWhiteSpace))throw new Problem("Paste your Harvest personal access token without spaces.");
        var client=new Harvest(id,token);
        try{
            var company=await client.Verify();var assigned=await client.Assigned();
            if((api!=null && api.Account!=client.Account) || (s.User!=0 && client.User!=s.User))throw new Problem("Disconnect before changing users or workspaces.");
            s.Configure(company,client.User);
            Vault.Put(client.Account,token);
            if(api!=null)api.Dispose();api=client;s.Picks=assigned;verified=true;assignments=DateTime.Now.AddMinutes(20);Persist();Home();
        }finally{if(api!=client)client.Dispose();}
        await Refresh(false);
        if(s.MemberSettings)Notice("Connected. Company settings are restricted. Check the week start and time format in Preferences.");
    }
    async void Run(Func<Task> action){
        if(busy||DraftOpen)return;
        busy=true;Notice(null);Find<StackPanel>("ReportPanel").IsEnabled=false;
        Find<StackPanel>("CalendarPanel").IsEnabled=false;
        foreach(var n in new[]{"Play","Go","Save","Refresh","Connect","Back","Manual","Cancel"})B(n).IsEnabled=false;
        quick.IsEnabled=false;L("State").Text="Syncing";
        try{await action();}
        catch(Problem ex){
            Notice(ex.Message);
            if(ex.Status!=0){online=false;Store.Log("HTTP "+ex.Status);if(ex.Status==401)verified=false;}
        }
        catch(System.Net.Http.HttpRequestException){Offline();}
        catch(TaskCanceledException){Offline();}
        catch(Exception ex){online=false;Store.Log(ex.GetType().Name);Notice("Operation incomplete. Check local storage and sync again.");}
        finally{
            busy=false;Find<StackPanel>("ReportPanel").IsEnabled=true;
            Find<StackPanel>("CalendarPanel").IsEnabled=true;
            foreach(var n in new[]{"Play","Go","Save","Refresh","Connect","Back","Manual","Cancel"})B(n).IsEnabled=true;
            quick.IsEnabled=true;Render();next=DateTime.Now.AddSeconds(online?45:30);
        }
    }
    void Offline(){online=false;Store.Log("network unavailable");Notice("Offline or request timed out. Local changes are kept on this PC.");}
    async Task Refresh(bool force){
        if(preview){Notice("Preview only. Sample changes stay in memory.");return;}
        if(!verified||force){
            var company=await api.Verify();s.Configure(company,api.User);verified=true;
        }
        var sync=new Sync(s,api,Persist);
        await sync.Flush();
        await sync.Fetch();
        online=true;
        if(force || DateTime.Now>=assignments){
            s.Picks=await api.Assigned();assignments=DateTime.Now.AddMinutes(20);Persist();
        }
        if(s.Queue.Count>0 && (s.Queue[0].Sent||s.Queue[0].Reason!=null))Notice("Pending change needs review. Open today’s entries below.");
    }
}
