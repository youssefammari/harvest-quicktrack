using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

sealed class FormsHotkeys:IDisposable {
    readonly IntPtr window;internal bool AllRegistered=true;
    internal FormsHotkeys(IntPtr handle,RecordingSettings settings){window=handle;var gestures=new[]{settings.StartHotkey,settings.PauseHotkey,settings.StopHotkey};for(int i=0;i<gestures.Length;i++){var gesture=Parse(gestures[i]);if(gesture!=null&&!RegisterHotKey(handle,3+i,gesture.Item1|0x4000,gesture.Item2))AllRegistered=false;}}
    [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr handle,int id,uint modifiers,uint key);
    [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr handle,int id);
    internal static Tuple<uint,uint> Parse(string text){
        if(String.IsNullOrWhiteSpace(text))return null;string[] parts=text.Split('+');if(parts.Length<2)throw new Problem("Hotkeys need a modifier and key, such as Ctrl+Alt+R. Blank disables a hotkey.");uint modifiers=0;
        foreach(string part in parts.Take(parts.Length-1)){switch(part.Trim().ToLowerInvariant()){case "ctrl":case "control":modifiers|=2;break;case "alt":modifiers|=1;break;case "shift":modifiers|=4;break;case "win":modifiers|=8;break;default:throw new Problem("Use Ctrl, Alt, Shift or Win hotkey modifiers.");}}
        Forms.Keys key;if(!Enum.TryParse(parts.Last().Trim(),true,out key)||(int)key<0x20||(int)key>0xfe)throw new Problem("Choose a letter, number, or function key for this hotkey.");return Tuple.Create(modifiers,(uint)key);
    }
    public void Dispose(){for(int id=3;id<=5;id++)UnregisterHotKey(window,id);}
}
sealed class RegionPicker:Forms.Form {
    System.Drawing.Point origin;System.Drawing.Rectangle selected;bool dragging;
    internal System.Drawing.Rectangle RegionSelected {get{return selected;}}
    internal RegionPicker(System.Drawing.Rectangle bounds){FormBorderStyle=Forms.FormBorderStyle.None;StartPosition=Forms.FormStartPosition.Manual;Bounds=bounds;TopMost=true;ShowInTaskbar=false;BackColor=System.Drawing.Color.Black;Opacity=.45;Cursor=Forms.Cursors.Cross;DoubleBuffered=true;KeyPreview=true;}
    protected override void OnMouseDown(Forms.MouseEventArgs e){if(e.Button!=Forms.MouseButtons.Left){DialogResult=Forms.DialogResult.Cancel;Close();return;}origin=e.Location;dragging=true;}
    protected override void OnMouseMove(Forms.MouseEventArgs e){if(!dragging)return;selected=new System.Drawing.Rectangle(Math.Min(origin.X,e.X),Math.Min(origin.Y,e.Y),Math.Abs(e.X-origin.X),Math.Abs(e.Y-origin.Y));Invalidate();}
    protected override void OnMouseUp(Forms.MouseEventArgs e){dragging=false;if(selected.Width>=32&&selected.Height>=32){DialogResult=Forms.DialogResult.OK;Close();}}
    protected override void OnKeyDown(Forms.KeyEventArgs e){if(e.KeyCode==Forms.Keys.Escape){DialogResult=Forms.DialogResult.Cancel;Close();}}
    protected override void OnPaint(Forms.PaintEventArgs e){using(var pen=new System.Drawing.Pen(System.Drawing.Color.Orange,4))e.Graphics.DrawRectangle(pen,selected);e.Graphics.DrawString("Drag an area to record · Escape cancels",System.Drawing.SystemFonts.MessageBoxFont,System.Drawing.Brushes.White,15,15);}
}
partial class Desktop {
    void ConfigureRecordingHotkeys(){
        if(preview)return;var handle=new WindowInteropHelper(w).Handle;if(handle==IntPtr.Zero)return;if(recordingKeys!=null)recordingKeys.Dispose();recordingKeys=new FormsHotkeys(handle,s.Recording);if(!recordingKeys.AllRegistered)Notice("A recording hotkey is in use by another application. Change it in Quality, levels, devices & area.");
    }
    void ToggleRecordingPause(){
        if(recording==null||recordOperation)return;
        try{if(recording.Paused)recording.Resume();else recording.Pause();Persist();}catch(Problem e){Notice(e.Message);}UpdateRecordingStatus();
    }
    void RecordingFailed(){
        if(recording==null||recordOperation)return;
        if(recording.AudioFailed&&!recording.VideoFailed){recording.Pause();recordFailureShown=true;Notice("An audio device disconnected or stopped. Recording is paused. Use Quality, levels, devices & area to select replacement devices, then resume, or stop and recover the partial capture.");UpdateRecordingStatus();}
        else StopRecording();
    }
    async void PreviewRecordingSource(){
        if(RecordingActive||recordMode.SelectedIndex!=1)return;if(preview){Notice("Demo mode does not capture a source preview.");return;}
        var target=recordTarget.SelectedItem as ScreenTarget;if(target==null){Notice("Choose a screen/window first.");return;}
        var window=LocalWindow("Preview selected source",740,510);var image=new System.Windows.Controls.Image{Stretch=Stretch.Uniform};window.Content=image;window.Show();
        try{
            string encoder=RecordingProfile.FindEncoder(s.Recording.EncoderPath);using(var token=new CancellationTokenSource(TimeSpan.FromSeconds(10))){window.Closed+=(o,e)=>{try{token.Cancel();}catch(ObjectDisposedException){}};
                const int width=640,height=360;using(var source=new GraphicsCaptureSource(target,encoder,width,height,token.Token)){
                    await source.Prepared;var bytes=new byte[width*height*3];source.CopyLatest(bytes);var bitmap=BitmapSource.Create(width,height,96,96,PixelFormats.Bgr24,null,bytes,width*3);bitmap.Freeze();image.Source=bitmap;
                }
            }
        }catch{Notice("Source preview could not start. Check Windows graphics permissions and source visibility.");window.Close();}
    }
    void ShowRecorderTools(){
        var window=LocalWindow("Recording quality, sources and storage",860,760);var page=new StackPanel{Margin=new Thickness(14)};window.Content=Scroll(page);var settings=MeetingFiles.Json.Deserialize<RecordingSettings>(MeetingFiles.Json.Serialize(s.Recording));
        var quality=Choice(page,"Quality profile",new object[]{"Ultra Light","Balanced","High Quality","Custom"},settings.Quality);var fps=Input(page,"Frames per second (5–60)",settings.Fps.ToString());var width=Input(page,"Maximum width",settings.MaxWidth.ToString());var height=Input(page,"Maximum height",settings.MaxHeight.ToString());var audio=Input(page,"Opus bitrate per saved stream (24–256 kbps)",settings.AudioKbps.ToString());var crf=Input(page,"VP9 quality CRF (0–63, lower uses more storage)",settings.VideoCrf.ToString());var video=Input(page,"VP9 bitrate kbps (0 = quality-based variable bitrate)",settings.VideoKbps.ToString());
        var hardware=new CheckBox{Content="Try Intel VP9 QSV after a synthetic capability check; fall back to software",IsChecked=settings.PreferHardwareEncoding,Margin=new Thickness(4,8,4,5)};page.Children.Add(hardware);
        quality.SelectionChanged+=(o,e)=>{RecorderTools.Profile(settings,(string)quality.SelectedItem);fps.Text=settings.Fps.ToString();width.Text=settings.MaxWidth.ToString();height.Text=settings.MaxHeight.ToString();audio.Text=settings.AudioKbps.ToString();crf.Text=settings.VideoCrf.ToString();};
        var output=Choice(page,"System audio endpoint",AudioNative.Devices(true).Cast<object>());output.SelectedItem=output.Items.Cast<AudioEndpoint>().FirstOrDefault(d=>d.Id==s.Recording.OutputDevice)??output.Items.Cast<AudioEndpoint>().FirstOrDefault();var input=Choice(page,"Microphone endpoint",AudioNative.Devices(false).Cast<object>());input.SelectedItem=input.Items.Cast<AudioEndpoint>().FirstOrDefault(d=>d.Id==s.Recording.InputDevice)??input.Items.Cast<AudioEndpoint>().FirstOrDefault();
        Label(page,"Headphones: record the output endpoint your meeting actually uses. Bluetooth hands-free mode may lower quality or change endpoints when the microphone opens. Choose the matching available endpoints explicitly after any profile switch; Windows/driver routing varies.");
        var sourceActions=Row(page);ActionButton(sourceActions,"Choose current Windows defaults",()=>{output.SelectedIndex=output.Items.Count==0?-1:0;input.SelectedIndex=input.Items.Count==0?-1:0;});
        var level=Label(page,"");var systemGain=Input(page,"System gain (0–300%)",(settings.SystemGain*100).ToString("0"));var micGain=Input(page,"Microphone gain (0–300%)",(settings.MicrophoneGain*100).ToString("0"));
        ActionButton(sourceActions,"Test selected sources for 3 seconds",()=>AssistantAsync(async()=>{
            if(RecordingActive)throw new Problem("Stop the recording before a device test.");if(preview)throw new Problem("Demo mode does not capture a device test.");
            if(output.SelectedItem==null||input.SelectedItem==null)throw new Problem("Choose test devices.");
            var folder=Path.Combine(s.Recording.Folder,".device-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
            var clock=new RecordingClock();using(var gate=new ManualResetEventSlim(false))using(var stop=new CancellationTokenSource()){
                var a=new AudioCaptureWorker(((AudioEndpoint)output.SelectedItem).Id,true,Path.Combine(folder,"system.wav"),clock,gate,stop.Token);var b=new AudioCaptureWorker(((AudioEndpoint)input.SelectedItem).Id,false,Path.Combine(folder,"mic.wav"),clock,gate,stop.Token);var workers=new[]{a,b};var pulse=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};pulse.Tick+=(o,e)=>level.Text="Test · system "+(a.Level.Rms*100).ToString("0")+"%, mic "+(b.Level.Rms*100).ToString("0")+"%"+(a.Level.Clipping||b.Level.Clipping?" · CLIPPING":"");
                Exception testError=null;
                try{foreach(var worker in workers)worker.Launch();var ready=Task.WhenAll(workers.Select(worker=>worker.Prepared));if(await Task.WhenAny(ready,Task.Delay(7000))!=ready)throw new Problem("A test device did not initialize.");await ready;clock.Origin=RecordingClock.Now;gate.Set();pulse.Start();await Task.Delay(3000);}catch(Exception e){testError=e;}
                clock.End=clock.Origin>0?clock.Seconds:0;stop.Cancel();gate.Set();pulse.Stop();try{await Task.WhenAll(workers.Select(worker=>worker.Completion));}catch{}if(Directory.Exists(folder))Directory.Delete(folder,true);
                if(testError!=null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(testError).Throw();
            }level.Text+=" · Test finished; temporary audio removed.";
        }));
        ActionButton(page,"Apply selected devices to paused recording",()=>AssistantAsync(async()=>{
            if(recording==null||!recording.Paused)throw new Problem("Pause the current recording first.");recordOperation=true;
            try{if(recording.Item.SystemAudio){if(output.SelectedItem==null)throw new Problem("Choose system audio.");await recording.SwitchAudio(true,((AudioEndpoint)output.SelectedItem).Id);}if(recording.Item.Microphone){if(input.SelectedItem==null)throw new Problem("Choose microphone.");await recording.SwitchAudio(false,((AudioEndpoint)input.SelectedItem).Id);}recordFailureShown=false;Persist();level.Text="Replacement source parts are aligned to the same timeline. Resume when ready.";}finally{recordOperation=false;UpdateRecordingStatus();}
        }));
        var area=Row(page);ActionButton(area,"Choose custom area on selected screen",()=>AssistantAction(()=>{
            if(RecordingActive)throw new Problem("Stop recording before changing its area.");var target=recordTarget.SelectedItem as ScreenTarget;if(target==null||!target.Display||target.DesktopAll)throw new Problem("Select a single screen first.");
            using(var picker=new RegionPicker(target.Bounds)){if(picker.ShowDialog()!=Forms.DialogResult.OK)return;target.Crop=picker.RegionSelected;settings.Crop=String.Join(",",new[]{target.Crop.Value.X,target.Crop.Value.Y,target.Crop.Value.Width,target.Crop.Value.Height});level.Text="Selected area: "+settings.Crop;}
        }));ActionButton(area,"Use full selected source",()=>{var target=recordTarget.SelectedItem as ScreenTarget;if(target!=null)target.Crop=null;settings.Crop=null;});
        var minimum=Input(page,"Stop before free disk falls below MB (minimum 256)",settings.MinimumFreeMb.ToString());var maximum=Input(page,"Maximum active minutes (1–1440)",settings.MaximumMinutes.ToString());var size=Input(page,"Maximum temporary recording size GB",settings.MaximumGb.ToString(CultureInfo.InvariantCulture));
        var startKey=Input(page,"Start current recording mode hotkey (blank disables)",settings.StartHotkey);var pauseKey=Input(page,"Pause/resume hotkey",settings.PauseHotkey);var stopKey=Input(page,"Stop/save hotkey",settings.StopHotkey);var close=new CheckBox{Content="Close widget to tray while keeping recording active",IsChecked=settings.CloseToTray,Margin=new Thickness(4,10,4,5)};page.Children.Add(close);
        ActionButton(page,"Save recorder preferences",()=>AssistantAction(()=>{
            if(RecordingActive)throw new Problem("Stop recording before saving quality/gain preferences.");settings.Quality=(string)quality.SelectedItem;int f,ww,hh,aa,cc,vv,mm,minutes;double sg,mg,gb;
            if(!Int32.TryParse(fps.Text,out f)||!Int32.TryParse(width.Text,out ww)||!Int32.TryParse(height.Text,out hh)||!Int32.TryParse(audio.Text,out aa)||!Int32.TryParse(crf.Text,out cc)||!Int32.TryParse(video.Text,out vv)||!Int32.TryParse(minimum.Text,out mm)||!Int32.TryParse(maximum.Text,out minutes)||!Double.TryParse(systemGain.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out sg)||!Double.TryParse(micGain.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out mg)||!Double.TryParse(size.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out gb))throw new Problem("Enter valid numeric recording preferences.");
            settings.Fps=f;settings.MaxWidth=ww;settings.MaxHeight=hh;settings.AudioKbps=aa;settings.VideoCrf=cc;settings.VideoKbps=vv;settings.SystemGain=sg/100;settings.MicrophoneGain=mg/100;settings.MinimumFreeMb=mm;settings.MaximumMinutes=minutes;settings.MaximumGb=gb;settings.StartHotkey=startKey.Text.Trim();settings.PauseHotkey=pauseKey.Text.Trim();settings.StopHotkey=stopKey.Text.Trim();settings.CloseToTray=close.IsChecked==true;settings.PreferHardwareEncoding=hardware.IsChecked==true;
            var hotkeys=new[]{settings.StartHotkey,settings.PauseHotkey,settings.StopHotkey}.Select(FormsHotkeys.Parse).Where(k=>k!=null).ToList();if(hotkeys.Select(k=>k.Item1+"/"+k.Item2).Distinct().Count()!=hotkeys.Count||hotkeys.Any(k=>k.Item1==3&&(k.Item2==0x48||k.Item2==0x54)))throw new Problem("Choose distinct hotkeys; Ctrl+Alt+H and Ctrl+Alt+T are already used by Harvest.");RecorderTools.Validate(settings);
            settings.OutputDevice=output.SelectedItem==null?null:((AudioEndpoint)output.SelectedItem).Id;settings.InputDevice=input.SelectedItem==null?null:((AudioEndpoint)input.SelectedItem).Id;s.Recording=settings;Persist();ConfigureRecordingHotkeys();LoadRecordingDevices();level.Text="Preferences saved. "+RecorderTools.Storage(settings);
        }));window.Show();
    }
    void ApplySavedCrop(ScreenTarget target){
        if(target==null||!target.Display||target.DesktopAll||String.IsNullOrEmpty(s.Recording.Crop)||target.Id!=s.Recording.TargetId)return;
        int[] parts=s.Recording.Crop.Split(',').Select(p=>Int32.Parse(p,CultureInfo.InvariantCulture)).ToArray();if(parts.Length!=4||parts[0]<0||parts[1]<0||parts[2]<32||parts[3]<32||parts[0]+parts[2]>target.Bounds.Width||parts[1]+parts[3]>target.Bounds.Height)throw new Problem("The saved capture area no longer fits the selected screen. Choose it again.");target.Crop=new System.Drawing.Rectangle(parts[0],parts[1],parts[2],parts[3]);
    }
}
