using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

partial class Desktop {
    RecordingSession recording;bool recordOperation,recordLoading,recordSystem,recordMic;
    internal Func<RecordingItem,RecordingSession> recordingFactory;
    ComboBox recordMode,recordOutput,recordInput,recordTarget;
    Forms.ToolStripMenuItem trayAudio,trayScreen,trayRecordStop;
    DateTime nextRecordingSave;
    bool RecordingActive {get{return recording!=null || recordOperation;}}
    void InitRecording(){
        if(s.Recording==null)s.Recording=new RecordingSettings();if(s.Recordings==null)s.Recordings=new System.Collections.Generic.List<RecordingItem>();
        if(!RecordingProfile.Modes.Contains(s.Recording.Mode))s.Recording.Mode=RecordingMode.Audio;
        foreach(var item in s.Recordings.Where(i=>i.State=="Recording"||i.State=="Preparing"||i.State=="Finalizing")){
            bool saved=!String.IsNullOrEmpty(item.File) && File.Exists(item.File) && new FileInfo(item.File).Length>0;
            item.State=saved?"Completed":"Interrupted";item.Error=saved?null:"QuickTrack closed before saving. Intermediate files remain in the recording folder.";
        }
        recordMode=Find<ComboBox>("RecordMode");recordOutput=Find<ComboBox>("RecordOutput");recordInput=Find<ComboBox>("RecordInput");recordTarget=Find<ComboBox>("RecordTarget");
        Find<ScrollViewer>("RecorderScroll").MaxHeight=Math.Max(160,Math.Min(490,SystemParameters.WorkArea.Height-190));
        recordMode.ItemsSource=RecordingProfile.Modes.Select(RecordingProfile.Name).ToList();recordSystem=s.Recording.SystemAudio;recordMic=s.Recording.Microphone;
        recordLoading=true;recordMode.SelectedIndex=(int)s.Recording.Mode;recordLoading=false;
        recordMode.SelectionChanged+=(o,e)=>RecordModeChanged();
        Check("RecordSystem").Click+=(o,e)=>{if(!recordLoading && recordMode.SelectedIndex==0)recordSystem=Check("RecordSystem").IsChecked==true;RecordModeChanged();};
        Check("RecordMic").Click+=(o,e)=>{if(!recordLoading && recordMode.SelectedIndex==0)recordMic=Check("RecordMic").IsChecked==true;RecordModeChanged();};
        Bind("RecorderOpen",OpenRecorder);Bind("RecorderSetup",OpenRecorder);Bind("RecordBack",Home);
        Bind("RecordStart",()=>StartRecording());Bind("RecordStop",()=>StopRecording());Bind("RecordStopGlobal",()=>StopRecording());
        Bind("RecordRefresh",LoadRecordingDevices);Bind("RecordPreferences",()=>{OpenRecorder();Show("RecordSettings",true);});
        Bind("RecordSettingsToggle",()=>Show("RecordSettings",Find<StackPanel>("RecordSettings").Visibility!=Visibility.Visible));
        Bind("RecordEncoderBrowse",()=>{
            var dialog=new OpenFileDialog{Title="Choose FFmpeg encoder",Filter="FFmpeg encoder (ffmpeg.exe)|ffmpeg.exe",CheckFileExists=true};
            if(dialog.ShowDialog(w)==true)Box("RecordEncoderPath").Text=dialog.FileName;
        });
        Bind("RecordFolderBrowse",()=>{using(var dialog=new Forms.FolderBrowserDialog{Description="Choose where recordings are saved",SelectedPath=s.Recording.Folder})if(dialog.ShowDialog()==Forms.DialogResult.OK)Box("RecordFolderPath").Text=dialog.SelectedPath;});
        Bind("RecordSettingsSave",()=>{
            if(RecordingActive){Notice("Stop and save the current recording before changing settings.");return;}
            try{SaveRecordingSettings();Show("RecordSettings",false);Notice("Recording settings saved.");}catch(Problem ex){Notice(ex.Message);}catch(Exception){Notice("Recording settings could not be saved.");}
        });
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};timer.Tick+=(o,e)=>UpdateRecordingStatus();timer.Start();
        RecordModeChanged();DrawRecordingHistory();UpdateRecordingStatus();
    }
    void OpenRecorder(){
        if(busy)return;Page("RecorderPanel");
        Box("RecordEncoderPath").Text=s.Recording.EncoderPath??"";Box("RecordFolderPath").Text=s.Recording.Folder??"";
        if(!RecordingActive)LoadRecordingDevices();RecordModeChanged();DrawRecordingHistory();UpdateRecordingStatus();
    }
    void LoadRecordingDevices(){
        if(RecordingActive)return;
        string output=(recordOutput.SelectedItem as AudioEndpoint)==null?s.Recording.OutputDevice:((AudioEndpoint)recordOutput.SelectedItem).Id;
        string input=(recordInput.SelectedItem as AudioEndpoint)==null?s.Recording.InputDevice:((AudioEndpoint)recordInput.SelectedItem).Id;
        string target=(recordTarget.SelectedItem as ScreenTarget)==null?s.Recording.TargetId:((ScreenTarget)recordTarget.SelectedItem).Id;
        try{
            recordOutput.ItemsSource=AudioNative.Devices(true);recordInput.ItemsSource=AudioNative.Devices(false);recordTarget.ItemsSource=ScreenTarget.Enumerate();
            recordOutput.SelectedItem=recordOutput.Items.Cast<AudioEndpoint>().FirstOrDefault(d=>d.Id==output);
            recordInput.SelectedItem=recordInput.Items.Cast<AudioEndpoint>().FirstOrDefault(d=>d.Id==input);
            recordTarget.SelectedItem=recordTarget.Items.Cast<ScreenTarget>().FirstOrDefault(d=>d.Id==target);
            // First use chooses the default endpoints; a missing saved endpoint requires explicit reselection.
            if(String.IsNullOrEmpty(output))recordOutput.SelectedIndex=recordOutput.Items.Count==0?-1:0;
            if(String.IsNullOrEmpty(input))recordInput.SelectedIndex=recordInput.Items.Count==0?-1:0;
            if(String.IsNullOrEmpty(target))recordTarget.SelectedIndex=recordTarget.Items.Count==0?-1:0;
        }catch(Exception){Notice("Windows could not enumerate recording devices. Check audio services and permissions, then refresh devices.");}
    }
    void RecordModeChanged(){
        if(recordLoading)return;bool screen=recordMode.SelectedIndex==1;
        recordLoading=true;
        Check("RecordSystem").IsChecked=screen||recordSystem;Check("RecordMic").IsChecked=screen||recordMic;
        Check("RecordSystem").IsEnabled=Check("RecordMic").IsEnabled=!screen&&!RecordingActive;
        recordOutput.IsEnabled=!RecordingActive&&(screen||recordSystem);recordInput.IsEnabled=!RecordingActive&&(screen||recordMic);
        Show("RecordTargetGroup",screen);L("RecordFormat").Text=screen?"WebM · VP9 video + Opus audio · system audio and microphone":"Opus audio · no video capture";
        recordLoading=false;
    }
    RecordingSettings ReadRecordingSettings(){
        return new RecordingSettings{Mode=(RecordingMode)Math.Max(0,recordMode.SelectedIndex),SystemAudio=recordSystem,Microphone=recordMic,
            OutputDevice=recordOutput.SelectedItem==null?null:((AudioEndpoint)recordOutput.SelectedItem).Id,
            InputDevice=recordInput.SelectedItem==null?null:((AudioEndpoint)recordInput.SelectedItem).Id,
            TargetId=recordTarget.SelectedItem==null?null:((ScreenTarget)recordTarget.SelectedItem).Id,
            EncoderPath=Box("RecordEncoderPath").Text.Trim(),Folder=Box("RecordFolderPath").Text.Trim()};
    }
    void SaveRecordingSettings(){
        var settings=ReadRecordingSettings();
        if(String.IsNullOrWhiteSpace(settings.Folder)||!Path.IsPathRooted(settings.Folder))throw new Problem("Choose an absolute recording folder.");
        s.Recording=settings;Persist();
    }
    async void StartRecording(){await StartRecordingAsync();}
    async Task StartRecordingAsync(){
        if(RecordingActive)return;
        if(preview){Notice("Demo mode does not capture audio or video. Run QuickTrack without --demo to record.");return;}
        RecordingItem item=null;Exception startError=null;recordOperation=true;Notice(null);UpdateRecordingStatus();
        try{
            var settings=ReadRecordingSettings();RecordingProfile.Validate(settings);string encoder=RecordingProfile.FindEncoder(settings.EncoderPath);
            await RecordingProfile.CheckEncoder(encoder,settings.Mode);
            item=RecordingProfile.Create(settings);Directory.CreateDirectory(settings.Folder);s.Recording=settings;s.Recordings.Insert(0,item);Persist();
            recording=recordingFactory==null?new RecordingSession(item):recordingFactory(item);recording.Failed+=()=>w.Dispatcher.BeginInvoke(new Action(()=>StopRecording()));
            await recording.Start(encoder,recordTarget.SelectedItem as ScreenTarget);nextRecordingSave=DateTime.Now.AddSeconds(10);
            item.State="Recording";Persist();
        }catch(Exception ex){startError=ex;}
        if(startError!=null){
            // A failed metadata save after capture starts must never leave an orphaned live recorder.
            if(recording!=null){try{await recording.Stop();}catch{}}
            if(item!=null){if(item.State!="Completed")item.State="Failed";item.Error=startError is Problem?startError.Message:"Could not initialize or persist recording state. Check device permissions, recording folder and disk space.";try{Persist();}catch{}}
            recording=null;Notice(startError is Problem?startError.Message:"Recording was stopped because setup or history storage failed. Check the recording folder and permissions.");
        }
        recordOperation=false;RecordModeChanged();UpdateRecordingStatus();DrawRecordingHistory();
    }
    async void StopRecording(){await StopRecordingAsync();}
    async Task StopRecordingAsync(){
        if(recording==null||recordOperation)return;
        recordOperation=true;var current=recording;current.Item.State="Finalizing";current.Item.Seconds=current.Seconds;
        try{Persist();}catch{Notice("Recording metadata could not be saved; the recording will still be finalized.");}
        UpdateRecordingStatus();
        try{await current.Stop();Notice("Saved "+Path.GetFileName(current.Item.File)+".");}
        catch(Exception){Notice(current.Item.Error??"The recording could not be saved. Intermediate files remain in its folder.");}
        finally{recording=null;recordOperation=false;try{Persist();}catch{Notice("Recording finished, but its history could not be saved. Check the recording folder.");}RecordModeChanged();UpdateRecordingStatus();DrawRecordingHistory();}
    }
    void UpdateRecordingStatus(){
        if(recording!=null && !recordOperation && recording.CaptureFailed){StopRecording();return;}
        bool active=RecordingActive;Show("RecordingBanner",active);Show("RecordStop",recording!=null);
        string status=recording==null?(recordOperation?"Preparing recording…":"Ready"):recording.Item.State=="Finalizing"?"Saving recording…":RecordingProfile.Name(recording.Item.Mode)+" · "+Duration(recording.Seconds,true);
        L("RecordingBannerText").Text=status;L("RecordStatus").Text=status;
        Find<StackPanel>("RecordConfiguration").IsEnabled=!active;
        Find<StackPanel>("RecordSettings").IsEnabled=!active;
        B("RecordStart").IsEnabled=!active;B("RecordStop").IsEnabled=B("RecordStopGlobal").IsEnabled=recording!=null&&!recordOperation;
        if(trayAudio!=null){trayAudio.Enabled=trayScreen.Enabled=!active;trayRecordStop.Enabled=recording!=null&&!recordOperation;}
        if(tray!=null)tray.Text=active?("QuickTrack · "+(recording==null?"Preparing":recording.Item.State)):preview?"QuickTrack preview":"Harvest QuickTrack";
        if(recording!=null && !recordOperation && DateTime.Now>=nextRecordingSave){recording.Item.Seconds=recording.Seconds;try{Persist();}catch{Notice("Recording history could not be updated. Check disk space.");}nextRecordingSave=DateTime.Now.AddSeconds(10);}
    }
    void DrawRecordingHistory(){
        var panel=Find<StackPanel>("RecordingHistory");panel.Children.Clear();
        foreach(var item in s.Recordings){
            var row=new StackPanel{Margin=new Thickness(2,5,2,9)};
            row.Children.Add(new TextBlock{Text=item.ModeText+" · "+item.State,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
            row.Children.Add(new TextBlock{Text=item.Started+" · "+Duration(item.Seconds,true)+" · "+item.FormatText,FontSize=11,TextWrapping=TextWrapping.Wrap});
            if(item.Error!=null)row.Children.Add(new TextBlock{Text=item.Error,TextWrapping=TextWrapping.Wrap,FontSize=12});
            var buttons=new StackPanel{Orientation=Orientation.Horizontal};
            if(item.State=="Completed"){
                var open=new Button{Content="Open file",IsEnabled=File.Exists(item.File),Margin=new Thickness(0,4,5,0)};
                open.Click+=(o,e)=>OpenRecordingPath(item.File);buttons.Children.Add(open);
            }
            var folder=new Button{Content="Folder",Margin=new Thickness(0,4,5,0)};folder.Click+=(o,e)=>OpenRecordingPath(item.WorkFolder!=null&&Directory.Exists(item.WorkFolder)?item.WorkFolder:Path.GetDirectoryName(item.File));buttons.Children.Add(folder);
            var remove=new Button{Content="Delete",Margin=new Thickness(0,4,0,0),IsEnabled=!RecordingActive};
            remove.Click+=(o,e)=>{
                if(RecordingActive || !Confirm("Delete this recording, its intermediate files, and history entry?\n\n"+item.File))return;
                try{RecordingProfile.Delete(item);s.Recordings.Remove(item);Persist();DrawRecordingHistory();}catch(Exception){Notice("The recording could not be deleted. Close its player and retry.");}
            };buttons.Children.Add(remove);row.Children.Add(buttons);panel.Children.Add(row);
        }
        if(panel.Children.Count==0)panel.Children.Add(new TextBlock{Text="No recordings yet.",Margin=new Thickness(4,8,4,8)});
    }
    void OpenRecordingPath(string path){try{if(File.Exists(path)||Directory.Exists(path))Process.Start(new ProcessStartInfo(path){UseShellExecute=true});else Notice("The recording path no longer exists.");}catch{Notice("Windows could not open the recording path.");}}
    void AddRecordingTray(Forms.ContextMenuStrip menu){
        menu.Items.Add(new Forms.ToolStripSeparator());
        trayAudio=(Forms.ToolStripMenuItem)menu.Items.Add("Audio Recording",null,(o,e)=>{Reveal();OpenRecorder();if(!RecordingActive){recordMode.SelectedIndex=0;StartRecording();}});
        trayScreen=(Forms.ToolStripMenuItem)menu.Items.Add("Screen & Audio Recording",null,(o,e)=>{Reveal();OpenRecorder();if(!RecordingActive){recordMode.SelectedIndex=1;StartRecording();}});
        trayRecordStop=(Forms.ToolStripMenuItem)menu.Items.Add("Stop and save recording",null,(o,e)=>StopRecording());
        menu.Items.Add("Recording history",null,(o,e)=>{Reveal();OpenRecorder();});menu.Items.Add(new Forms.ToolStripSeparator());UpdateRecordingStatus();
    }
}
