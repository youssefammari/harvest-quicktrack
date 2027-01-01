using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

class ProbeStream {public string codec_name,codec_type,sample_rate;public double? start_time,duration;}
class ProbeFormat {public string format_name;public double duration;}
class ProbeResult {public List<ProbeStream> streams;public ProbeFormat format;}
sealed class SyntheticCaptureWorker:IRecordingWorker {
    readonly Action body;readonly TaskCompletionSource<bool> ready=new TaskCompletionSource<bool>();Task completion;
    public SyntheticCaptureWorker(Action work){body=work;}
    public Task Prepared {get{return ready.Task;}}public Task Completion {get{return completion;}}
    public void Launch(){completion=Task.Run(()=>{ready.SetResult(true);body();});}
    public void Abort(){}
}
sealed class SyntheticCaptureForm:System.Windows.Forms.Form {
    protected override bool ShowWithoutActivation {get{return true;}}
}
static class RecordingTests {
    [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
    static void Reject(Action action,string name){try{action();}catch(Problem){Tests.Assert(true,name);return;}throw new Exception("Expected rejection: "+name);}
    static byte[] Format(){
        using(var ms=new MemoryStream())using(var w=new BinaryWriter(ms)){w.Write((ushort)1);w.Write((ushort)2);w.Write(48000);w.Write(192000);w.Write((ushort)4);w.Write((ushort)16);w.Write((ushort)0);return ms.ToArray();}
    }
    static byte[] Noise(int frames,int seed){
        var random=new Random(seed);var data=new byte[frames*4];
        for(int i=0;i<frames;i++){short value=(short)random.Next(-6000,6000);var b=BitConverter.GetBytes(value);data[i*4]=data[i*4+2]=b[0];data[i*4+1]=data[i*4+3]=b[1];}
        return data;
    }
    static void Wave(string path,int seed,double offset){using(var wave=new AlignedWave(path,Format())){wave.Packet(Noise((int)((1-offset)*48000),seed),(uint)((1-offset)*48000),(long)(offset*10000000),0);wave.Seal(1);}}
    static async Task<ProbeResult> Probe(string probe,string path){return Store.Json.Deserialize<ProbeResult>(await RecordingProfile.Run(probe,new[]{"-v","error","-show_entries","stream=codec_name,codec_type,sample_rate,start_time,duration:format=format_name,duration","-of","json",path},15000));}
    public static async Task Check(){
        Tests.Assert(Enum.GetValues(typeof(RecordingMode)).Length==2 && RecordingProfile.Modes.Select(RecordingProfile.Name).SequenceEqual(new[]{"Audio Recording","Screen & Audio Recording"}),"exactly two recording modes and labels");
        Reject(()=>RecordingProfile.Extension((RecordingMode)3),"unknown recording modes rejected");
        var root=Path.GetFullPath(Path.Combine(Store.Root,"recording-tests"));Directory.CreateDirectory(root);
        var settings=new RecordingSettings{Folder=root,OutputDevice="headphones",InputDevice="microphone",SystemAudio=true,Microphone=true};
        var audio=RecordingProfile.Create(settings);
        Tests.Assert(audio.Mode==RecordingMode.Audio && audio.File.EndsWith(".opus") && audio.SystemAudio && audio.Microphone,"audio mode records both independently selected sources to Opus");
        settings.SystemAudio=false;Tests.Assert(!RecordingProfile.Create(settings).SystemAudio && RecordingProfile.Create(settings).Microphone,"microphone-only source selection stays in Audio Recording mode");
        settings.SystemAudio=true;settings.Microphone=false;Tests.Assert(RecordingProfile.Create(settings).SystemAudio && !RecordingProfile.Create(settings).Microphone,"system-only source selection stays in Audio Recording mode");
        settings.SystemAudio=false;Reject(()=>RecordingProfile.Create(settings),"audio recording requires at least one enabled source");
        settings.Mode=RecordingMode.ScreenAndAudio;settings.TargetId="screen:test";
        var screen=RecordingProfile.Create(settings);
        Tests.Assert(screen.File.EndsWith(".webm") && screen.SystemAudio && screen.Microphone,"screen mode always includes system audio and microphone despite audio-only toggles");
        settings.InputDevice=null;Reject(()=>RecordingProfile.Create(settings),"screen mode requires a microphone");settings.InputDevice="mic";
        settings.OutputDevice=null;Reject(()=>RecordingProfile.Create(settings),"screen mode requires selected output endpoint");settings.OutputDevice="output";
        settings.TargetId=null;Reject(()=>RecordingProfile.Create(settings),"screen mode requires a selected screen or window");settings.TargetId="window:123:456";
        settings.Folder="relative";Reject(()=>RecordingProfile.Create(settings),"recording folder must be absolute");settings.Folder=root;
        var state=new Workspace{Recording=settings};state.Recordings.Add(screen);Store.Save(state);var restored=Store.Load();
        Tests.Assert(restored.Recording.Mode==RecordingMode.ScreenAndAudio && restored.Recording.TargetId=="window:123:456" && restored.Recordings.Single().ModeText=="Screen & Audio Recording","mode, independent devices and history survive protected cache round trip");
        var args=RecordingProfile.FinalArguments(audio,Path.Combine(root,"test.opus"));
        Tests.Assert(args.Contains("-vn") && !args.Any(a=>a.Contains("video.webm")) && args.Contains("libopus") && !args.Contains("libvpx-vp9"),"audio-only encoder arguments never open or encode a video source");
        var videoArgs=VideoCaptureWorker.Arguments(32,24,Path.Combine(root,"video.webm"));
        Tests.Assert(videoArgs.Contains("libvpx-vp9") && videoArgs.Contains("webm") && videoArgs.Contains("-an"),"screen intermediate uses VP9 without a separate audio clock");
        var windowArgs=GraphicsCaptureSource.Arguments(new ScreenTarget{Window=new IntPtr(12345),Name="A title: with 'quotes'"},64,48);
        var monitorArgs=GraphicsCaptureSource.Arguments(new ScreenTarget{Monitor=new IntPtr(54321),Display=true},64,48);
        Tests.Assert(windowArgs.Any(arg=>arg.Contains("gfxcapture=hwnd=12345")) && monitorArgs.Any(arg=>arg.Contains("gfxcapture=hmonitor=54321")) &&
            !windowArgs.Any(arg=>arg.Contains("A title")),"graphics capture uses explicit window/monitor handles without unsafe title matching or desktop fallback");
        Tests.Assert(RecordingProfile.Quote("C:\\folder with spaces\\") == "\"C:\\folder with spaces\\\\\"" && RecordingProfile.Quote("a\"b")=="\"a\\\"b\"","encoder arguments quote spaces, trailing backslashes and embedded quotes without a shell");
        string aligned=Path.Combine(root,"aligned-"+Guid.NewGuid().ToString("N")+".wav");
        using(var wave=new AlignedWave(aligned,Format())){
            wave.Packet(new byte[480*4],480,100000,0);Tests.Assert(wave.Frames==960,"QPC-aligned audio inserts initial silence for source startup delay");
            wave.Packet(new byte[480*4],480,100000,0);Tests.Assert(wave.Frames==960,"overlapping source packets do not duplicate time");
            wave.Packet(null,480,200000,0);wave.Seal(.05);Tests.Assert(wave.Frames==2400,"silent packets and trailing silence retain the shared duration");
        }
        var header=File.ReadAllBytes(aligned);Tests.Assert(Encoding.ASCII.GetString(header,0,4)=="RF64" && BitConverter.ToInt64(header,28)==2400*4,"RF64 headers contain actual data length for long-recording support");
        string encoder=Path.GetFullPath(Path.Combine("tools","ffmpeg","ffmpeg.exe")),probe=Path.GetFullPath(Path.Combine("tools","ffmpeg","ffprobe.exe"));
        if(!File.Exists(encoder)||!File.Exists(probe))throw new Exception("Recording codec tests require tools/ffmpeg/ffmpeg.exe and ffprobe.exe. See RECORDING.md.");
        await RecordingProfile.CheckEncoder(encoder,RecordingMode.ScreenAndAudio);
        // Synthetic noise and flat colors only. These tests never instantiate live capture workers.
        audio.WorkFolder=Path.Combine(root,"audio-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(audio.WorkFolder);audio.Seconds=1;
        Wave(Path.Combine(audio.WorkFolder,"system.wav"),42,0);Wave(Path.Combine(audio.WorkFolder,"microphone.wav"),73,.25);
        await RecordingProfile.Save(audio,encoder);var audioProbe=await Probe(probe,audio.File);
        Tests.Assert(audioProbe.streams.Count==1 && audioProbe.streams[0].codec_type=="audio" && audioProbe.streams[0].codec_name=="opus" && audioProbe.format.format_name=="ogg","actual audio output is an Opus-only Ogg/Opus file with no video stream");
        Tests.Assert(Math.Abs(audioProbe.format.duration-1)<.04 && audio.State=="Completed" && !Directory.Exists(audio.WorkFolder),"successful audio save preserves duration and removes intermediate source files");
        string pcm=Path.Combine(root,"mixed-"+Guid.NewGuid().ToString("N")+".raw");
        await RecordingProfile.Run(encoder,new[]{"-hide_banner","-loglevel","error","-nostdin","-n","-i",audio.File,"-f","f32le","-acodec","pcm_f32le",pcm},15000);
        var decoded=File.ReadAllBytes(pcm);
        Func<double,double,double> rms=(from,to)=>{double total=0;int count=0;for(int i=(int)(from*48000)*8;i<(int)(to*48000)*8 && i+4<=decoded.Length;i+=4){double value=BitConverter.ToSingle(decoded,i);total+=value*value;count++;}return Math.Sqrt(total/Math.Max(1,count));};
        Tests.Assert(rms(.4,.6)>rms(.05,.2)*1.15,"encoded mix contains both independent synthetic audio sources at their aligned offsets");
        screen.WorkFolder=Path.Combine(root,"screen-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(screen.WorkFolder);screen.Seconds=1;
        Wave(Path.Combine(screen.WorkFolder,"system.wav"),11,0);Wave(Path.Combine(screen.WorkFolder,"microphone.wav"),12,.1);
        var info=RecordingProfile.ProcessInfo(encoder,VideoCaptureWorker.Arguments(32,24,Path.Combine(screen.WorkFolder,"video.webm")));info.RedirectStandardInput=true;
        using(var p=Process.Start(info)){
            var error=p.StandardError.ReadToEndAsync();var output=p.StandardOutput.ReadToEndAsync();var frame=new byte[32*24*3];
            for(int i=0;i<15;i++){for(int j=0;j<frame.Length;j+=3){frame[j]=(byte)(i*8);frame[j+1]=80;frame[j+2]=180;}await p.StandardInput.BaseStream.WriteAsync(frame,0,frame.Length);}
            p.StandardInput.Close();if(!p.WaitForExit(15000)){p.Kill();throw new Exception("Synthetic VP9 test timed out");}await Task.WhenAll(error,output);Tests.Assert(p.ExitCode==0,"VP9 encoder accepts synthetic raw frames");
        }
        await RecordingProfile.Save(screen,encoder);var v=await Probe(probe,screen.File);
        Tests.Assert(v.streams.Count==2 && v.streams.Single(s=>s.codec_type=="video").codec_name=="vp9" && v.streams.Single(s=>s.codec_type=="audio").codec_name=="opus" && v.format.format_name.Contains("webm"),"actual screen output is WebM with VP9 video and Opus audio");
        Tests.Assert(Math.Abs(v.format.duration-1)<.08 && Math.Abs((v.streams.First(s=>s.codec_type=="video").start_time??0)-(v.streams.First(s=>s.codec_type=="audio").start_time??0))<.03,"video and mixed audio start together within codec priming tolerance");
        Tests.Assert(!Directory.Exists(screen.WorkFolder),"successful WebM save removes intermediate video and audio");
        var failures=RecordingProfile.Create(new RecordingSettings{Folder=root,OutputDevice="o",InputDevice="i"});failures.Seconds=1;Directory.CreateDirectory(failures.WorkFolder);
        try{await RecordingProfile.Save(failures,encoder);throw new Exception("Missing sources accepted");}catch(Problem){Tests.Assert(Directory.Exists(failures.WorkFolder)&&!File.Exists(failures.File),"failed encoding retains intermediate folder and never creates a false completed file");}
        await Sessions(root,encoder,probe);
    }
    static async Task Sessions(string root,string encoder,string probe){
        foreach(var mode in RecordingProfile.Modes){
            int audioSources=0,videoSources=0;var clocks=new List<RecordingClock>();
            var item=RecordingProfile.Create(new RecordingSettings{Mode=mode,Folder=root,OutputDevice="synthetic-output",InputDevice="synthetic-mic",TargetId="synthetic-screen"});
            var session=new RecordingSession(item,(id,output,file,clock,gate,token)=>{
                audioSources++;clocks.Add(clock);
                return new SyntheticCaptureWorker(()=>{
                    gate.Wait(token);token.WaitHandle.WaitOne();
                    using(var wave=new AlignedWave(file,Format())){int frames=(int)(clock.Seconds*48000);wave.Packet(Noise(frames,output?1:2),(uint)frames,clock.Origin,clock.Origin);wave.Seal(clock.Seconds);}
                });
            },(target,ffmpeg,file,clock,gate,token)=>{
                videoSources++;clocks.Add(clock);
                return new SyntheticCaptureWorker(()=>{
                    gate.Wait(token);token.WaitHandle.WaitOne();
                    var info=RecordingProfile.ProcessInfo(ffmpeg,VideoCaptureWorker.Arguments(32,24,file));info.RedirectStandardInput=true;
                    using(var p=Process.Start(info)){
                        var error=p.StandardError.ReadToEndAsync();var text=p.StandardOutput.ReadToEndAsync();
                        for(int i=0;i<(int)Math.Ceiling(clock.Seconds*15);i++)p.StandardInput.BaseStream.Write(new byte[32*24*3],0,32*24*3);
                        p.StandardInput.Close();if(!p.WaitForExit(15000)){p.Kill();throw new Exception("Synthetic session encoder timed out");}
                        Task.WhenAll(error,text).GetAwaiter().GetResult();if(p.ExitCode!=0)throw new Exception("Synthetic video capture failed");
                    }
                });
            });
            await session.Start(encoder,new ScreenTarget{Id="synthetic-screen"});await Task.Delay(220);
            Tests.Assert(item.State=="Recording" && audioSources==2 && videoSources==(mode==RecordingMode.Audio?0:1),"session opens the exact requested sources for "+RecordingProfile.Name(mode));
            Tests.Assert(clocks.All(c=>Object.ReferenceEquals(c,clocks[0])) && clocks[0].Origin>0,"all capture workers share one prepared start gate and QPC timeline");
            var firstStop=session.Stop();var secondStop=session.Stop();Tests.Assert(Object.ReferenceEquals(firstStop,secondStop),"repeated stop actions reuse a single finalization task");
            await firstStop;var result=await Probe(probe,item.File);
            Tests.Assert(item.State=="Completed" && result.streams.Count==(mode==RecordingMode.Audio?1:2) && Math.Abs(result.format.duration-item.Seconds)<.08,"complete session saves only the intended streams on the shared duration");
        }
        var failed=RecordingProfile.Create(new RecordingSettings{Folder=root,OutputDevice="synthetic",SystemAudio=true,Microphone=false});
        var failedEvent=new TaskCompletionSource<bool>();
        var broken=new RecordingSession(failed,(id,output,file,clock,gate,token)=>new SyntheticCaptureWorker(()=>{gate.Wait(token);throw new IOException("simulated device disconnection");}),null);
        broken.Failed+=()=>failedEvent.TrySetResult(true);await broken.Start(encoder,null);
        if(await Task.WhenAny(failedEvent.Task,Task.Delay(2000))!=failedEvent.Task)throw new Exception("Source failure was not reported");
        Tests.Assert(broken.CaptureFailed,"device failure is exposed for automatic stop even if it races startup UI");
        try{await broken.Stop();throw new Exception("Failed capture accepted");}catch(IOException){Tests.Assert(failed.State=="Failed" && Directory.Exists(failed.WorkFolder) && !File.Exists(failed.File),"capture errors produce failed history and retain intermediates instead of fake completed output");}
        var disposable=RecordingProfile.Create(new RecordingSettings{Folder=root,OutputDevice="test",Microphone=false});Directory.CreateDirectory(disposable.WorkFolder);
        File.WriteAllText(disposable.File,"test");File.WriteAllText(Path.Combine(disposable.WorkFolder,"system.wav"),"test");RecordingProfile.Delete(disposable);
        Tests.Assert(!File.Exists(disposable.File)&&!Directory.Exists(disposable.WorkFolder),"recording deletion removes the file and only its owned intermediate directory");
        var cleanup=RecordingProfile.Create(new RecordingSettings{Folder=root,OutputDevice="test",Microphone=false});cleanup.Seconds=1;Directory.CreateDirectory(cleanup.WorkFolder);
        string readOnly=Path.Combine(cleanup.WorkFolder,"system.wav");Wave(readOnly,55,0);File.SetAttributes(readOnly,FileAttributes.ReadOnly);
        try{await RecordingProfile.Save(cleanup,encoder);Tests.Assert(cleanup.State=="Completed"&&File.Exists(cleanup.File),"temporary-file cleanup failure cannot relabel a valid saved recording as failed");}
        finally{if(File.Exists(readOnly)){File.SetAttributes(readOnly,FileAttributes.Normal);File.Delete(readOnly);}if(Directory.Exists(cleanup.WorkFolder))Directory.Delete(cleanup.WorkFolder,false);}
    }
    public static void GraphicsSmoke(){
        // Only this generated, nonactivating test window is captured. Never a user desktop/window or microphone.
        var root=Path.GetFullPath(Path.Combine("test-cache","graphics-smoke"));Directory.CreateDirectory(root);
        string encoder=Path.GetFullPath(Path.Combine("tools","ffmpeg","ffmpeg.exe"));
        using(var form=new SyntheticCaptureForm()){
            form.FormBorderStyle=System.Windows.Forms.FormBorderStyle.None;form.ShowInTaskbar=false;
            form.StartPosition=System.Windows.Forms.FormStartPosition.Manual;
            var area=System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;form.Location=new System.Drawing.Point(area.Left+20,area.Top+20);
            form.ClientSize=new System.Drawing.Size(320,240);form.BackColor=System.Drawing.Color.FromArgb(180,80,40);form.Text="QuickTrack synthetic graphics test";form.Show();form.Refresh();
            SetWindowPos(form.Handle,new IntPtr(1),0,0,0,0,0x13);System.Windows.Forms.Application.DoEvents();
            var target=new ScreenTarget{Id="synthetic-window",Window=form.Handle,ProcessId=(uint)Process.GetCurrentProcess().Id,Bounds=form.Bounds};
            var item=RecordingProfile.Create(new RecordingSettings{Mode=RecordingMode.ScreenAndAudio,Folder=root,TargetId=target.Id,OutputDevice="synthetic",InputDevice="synthetic"});
            var session=new RecordingSession(item,(id,output,file,clock,gate,token)=>new SyntheticCaptureWorker(()=>{
                gate.Wait(token);token.WaitHandle.WaitOne();using(var wave=new AlignedWave(file,Format())){int count=(int)(clock.Seconds*48000);wave.Packet(Noise(count,output?11:12),(uint)count,clock.Origin,clock.Origin);wave.Seal(clock.Seconds);}
            }),null);
            Action<Task> pump=task=>{var until=DateTime.UtcNow.AddSeconds(45);while(!task.IsCompleted && DateTime.UtcNow<until){System.Windows.Forms.Application.DoEvents();Thread.Sleep(10);}if(!task.IsCompleted)throw new Exception("Synthetic graphics smoke test timed out");task.GetAwaiter().GetResult();};
            try{
                pump(session.Start(encoder,target));var until=DateTime.UtcNow.AddMilliseconds(700);while(DateTime.UtcNow<until){System.Windows.Forms.Application.DoEvents();Thread.Sleep(10);}
                pump(session.Stop());Tests.Assert(item.State=="Completed" && File.Exists(item.File),"real Windows.Graphics.Capture records only the generated test window into VP9/Opus WebM");
                string raw=Path.Combine(root,Guid.NewGuid().ToString("N")+".raw");
                pump(RecordingProfile.Run(encoder,new[]{"-hide_banner","-loglevel","error","-nostdin","-n","-ss","0.2","-i",item.File,"-frames:v","1","-vf","scale=64:48","-pix_fmt","bgr24","-f","rawvideo",raw},15000));
                var bytes=File.ReadAllBytes(raw);int center=(24*64+32)*3;
                Tests.Assert(bytes.Length==64*48*3 && bytes[center+2]>bytes[center+1]+40 && bytes[center+1]>bytes[center]+15,"captured test-window pixels contain its expected colors rather than a black desktop fallback");
            }catch{Console.WriteLine("Synthetic graphics diagnostic: "+GraphicsCaptureSource.LastDiagnostic);throw;}
            finally{try{pump(session.Stop());}catch{}form.Close();}
        }
    }
}
partial class Desktop {
    public void CheckRecordingUi(){
        // Populate fake device labels directly: UI tests must not capture user audio or screens.
        Page("RecorderPanel");Box("RecordFolderPath").Text=Path.GetFullPath(Store.Root);Box("RecordEncoderPath").Clear();
        recordOutput.ItemsSource=new[]{new AudioEndpoint{Id="headphones",Name="Sample headphones",Output=true}};recordOutput.SelectedIndex=0;
        recordInput.ItemsSource=new[]{new AudioEndpoint{Id="mic",Name="Sample microphone"}};recordInput.SelectedIndex=0;
        recordTarget.ItemsSource=new[]{new ScreenTarget{Id="screen:sample",Name="Screen · sample",Display=true}};recordTarget.SelectedIndex=0;
        Tests.Assert(recordMode.Items.Cast<string>().SequenceEqual(new[]{"Audio Recording","Screen & Audio Recording"}),"recording interface displays only the two requested modes");
        recordMode.SelectedIndex=0;recordSystem=true;recordMic=false;RecordModeChanged();
        Tests.Assert(Check("RecordSystem").IsChecked==true && Check("RecordMic").IsChecked==false && Find<StackPanel>("RecordTargetGroup").Visibility==Visibility.Collapsed && !recordInput.IsEnabled,"Audio Recording hides video target and allows independently disabled microphone");
        Snapshot("recording-audio.png");
        recordMode.SelectedIndex=1;
        Tests.Assert(Check("RecordSystem").IsChecked==true && Check("RecordMic").IsChecked==true && !Check("RecordSystem").IsEnabled && !Check("RecordMic").IsEnabled && recordInput.IsEnabled && Find<StackPanel>("RecordTargetGroup").Visibility==Visibility.Visible,"Screen & Audio Recording requires both audio sources and exposes screen/window target");
        Snapshot("recording-screen.png");
        recordMode.SelectedIndex=0;Tests.Assert(Check("RecordMic").IsChecked==false,"returning to audio mode restores independent source preference");
        SaveRecordingSettings();Tests.Assert(s.Recording.OutputDevice=="headphones" && s.Recording.InputDevice=="mic" && s.Recording.SystemAudio && !s.Recording.Microphone,"recording settings retain independent device selections and source switches");
        int history=s.Recordings.Count;StartRecordingAsync().GetAwaiter().GetResult();Tests.Assert(recording==null && s.Recordings.Count==history,"demo start never captures live devices or invents a completed recording");
        using(var menu=new System.Windows.Forms.ContextMenuStrip()){
            AddRecordingTray(menu);var names=menu.Items.Cast<System.Windows.Forms.ToolStripItem>().Select(i=>i.Text).ToList();
            Tests.Assert(names.Count(n=>n=="Audio Recording")==1 && names.Count(n=>n=="Screen & Audio Recording")==1 && names.Contains("Stop and save recording") && names.Contains("Recording history"),"tray exposes exactly the two recording starts plus stop and history");
        }
        trayAudio=trayScreen=trayRecordStop=null;
        var item=RecordingProfile.Create(s.Recording);item.State="Failed";item.Error="Sample capture source disconnected";s.Recordings.Add(item);DrawRecordingHistory();
        Tests.Assert(Find<StackPanel>("RecordingHistory").Children.Count==1,"history displays recordings with their requested mode, format and failure status");
        Home();Tests.Assert(Find<StackPanel>("RecorderPanel").Visibility==Visibility.Collapsed,"recorder navigation returns to the existing Harvest tracker");
    }
    public void CheckRecordingPersistenceFailureUi(){
        string root=Store.Root,blocked=Path.Combine(root,"recording-state-blocked.tmp");File.WriteAllText(blocked,"block state directory creation");
        var workers=new List<IRecordingWorker>();RecordingItem captured=null;
        Page("RecorderPanel");Box("RecordFolderPath").Text=Path.GetFullPath(Path.Combine(root,"storage-failure"));
        Box("RecordEncoderPath").Text=Path.GetFullPath(Path.Combine("tools","ffmpeg","ffmpeg.exe"));
        recordOutput.ItemsSource=new[]{new AudioEndpoint{Id="synthetic",Name="Synthetic output"}};recordOutput.SelectedIndex=0;
        recordMode.SelectedIndex=0;recordSystem=true;recordMic=false;RecordModeChanged();preview=false;
        recordingFactory=item=>{
            captured=item;Store.Root=blocked;
            return new RecordingSession(item,(id,output,file,clock,gate,token)=>{
                var worker=new SyntheticCaptureWorker(()=>{gate.Wait(token);token.WaitHandle.WaitOne();using(var wave=new AlignedWave(file,new byte[]{1,0,2,0,128,187,0,0,0,238,2,0,4,0,16,0,0,0}))wave.Seal(clock.Seconds);});
                workers.Add(worker);return worker;
            },null);
        };
        try{
            WaitForCalendarUi(StartRecordingAsync);
            Tests.Assert(recording==null && !recordOperation && captured!=null && captured.State!="Recording" && workers.All(worker=>worker.Completion.IsCompleted),"history persistence failure after startup stops every worker and leaves no hidden active recorder");
        }finally{recordingFactory=null;Store.Root=root;File.Delete(blocked);preview=true;Home();}
    }
}
