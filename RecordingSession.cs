using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

interface IRecordingWorker {
    Task Prepared {get;} Task Completion {get;}
    void Launch();void Abort();
}
sealed class RecordingSession {
    sealed class SourceSlot {public bool Output,Retired;public string Device;public IRecordingWorker Worker;public CancellationTokenSource Cancel;}
    readonly List<SourceSlot> sources=new List<SourceSlot>();
    readonly RecordingClock clock=new RecordingClock();readonly CancellationTokenSource stop=new CancellationTokenSource();
    readonly ManualResetEventSlim gate=new ManualResetEventSlim(false);readonly List<IRecordingWorker> audio=new List<IRecordingWorker>();
    readonly List<Task> observers=new List<Task>();
    readonly Func<string,bool,string,RecordingClock,ManualResetEventSlim,CancellationToken,IRecordingWorker> audioFactory;
    readonly Func<ScreenTarget,string,string,RecordingClock,ManualResetEventSlim,CancellationToken,IRecordingWorker> videoFactory;
    IRecordingWorker video;string encoder;Task finish;volatile bool stopping;
    public readonly RecordingItem Item;public event Action Failed;
    public double Seconds {get{return clock.Origin==0?0:clock.Seconds;}}
    public bool CaptureFailed {get{return Workers().Any(t=>t.IsFaulted);}}
    public bool AudioFailed {get{return sources.Any(s=>!s.Retired&&s.Worker.Completion.IsFaulted);}}
    public bool VideoFailed {get{return video!=null&&video.Completion.IsFaulted;}}
    public bool Paused {get{return clock.Paused;}}
    public string Levels {get{return Level(true)+" · "+Level(false);}}
    string Level(bool output){var source=sources.LastOrDefault(s=>!s.Retired&&s.Output==output);var worker=source==null?null:source.Worker as AudioCaptureWorker;if(worker==null)return output?"System: —":"Mic: —";double gain=output?Item.SystemGain:Item.MicrophoneGain;return (output?"System ":"Mic ")+(worker.Level.Rms*gain*100).ToString("0")+"%"+(worker.Level.Clipping||worker.Level.Peak*gain>=.995?" · clipping risk":"");}
    public void Pause(){if(stopping)return;clock.Pause();Item.State="Paused";}
    public void Resume(){if(stopping)return;if(CaptureFailed)throw new Problem("Replace the failed/disconnected source before resuming.");clock.Resume();Item.State="Recording";}
    public RecordingSession(RecordingItem item,
        Func<string,bool,string,RecordingClock,ManualResetEventSlim,CancellationToken,IRecordingWorker> makeAudio=null,
        Func<ScreenTarget,string,string,RecordingClock,ManualResetEventSlim,CancellationToken,IRecordingWorker> makeVideo=null){
        Item=item;audioFactory=makeAudio??((id,output,file,timeline,start,token)=>new AudioCaptureWorker(id,output,file,timeline,start,token));
        videoFactory=makeVideo??((source,ffmpeg,file,timeline,start,token)=>new VideoCaptureWorker(source,ffmpeg,file,timeline,start,token));
    }
    public async Task Start(string ffmpeg,ScreenTarget target){
        encoder=ffmpeg;Directory.CreateDirectory(Item.WorkFolder);Exception startError=null;
        try{
            if(Item.SystemAudio)CreateAudio(true,Item.OutputDevice);
            if(Item.Microphone)CreateAudio(false,Item.InputDevice);
            if(Item.Mode==RecordingMode.ScreenAndAudio){if(target==null)throw new Problem("Select a screen or window.");target.Fps=Item.Fps;target.MaxWidth=Item.MaxWidth;target.MaxHeight=Item.MaxHeight;target.Crf=Item.VideoCrf;target.VideoKbps=Item.VideoKbps;target.VideoEncoder=Item.VideoEncoder;video=videoFactory(target,encoder,Path.Combine(Item.WorkFolder,"video.webm"),clock,gate,stop.Token);video.Launch();}
            var ready=Task.WhenAll(audio.Select(a=>a.Prepared).Concat(video==null?Enumerable.Empty<Task>():new[]{video.Prepared}));
            if(await Task.WhenAny(ready,Task.Delay(10000))!=ready)throw new Problem("An audio device did not initialize. Check Windows microphone permissions and the selected devices.");
            await ready;clock.Origin=RecordingClock.Now;gate.Set();
            Item.State="Recording";
            foreach(var task in Workers())observers.Add(task.ContinueWith(t=>{if(t.IsFaulted){var observed=t.Exception;if(!stopping){Item.Error="A capture source stopped. Check the selected devices or window.";var notify=Failed;if(notify!=null)notify();}}},TaskScheduler.Default));
        }catch(Exception e){startError=e;}
        if(startError!=null){
            stopping=true;clock.End=Seconds;stop.Cancel();gate.Set();if(video!=null)video.Abort();
            var cleanup=Task.WhenAll(Workers());
            if(await Task.WhenAny(cleanup,Task.Delay(5000))==cleanup){try{await cleanup;}catch{}}
            else observers.Add(cleanup.ContinueWith(t=>{if(t.IsFaulted){var observed=t.Exception;}},TaskScheduler.Default));
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(startError).Throw();
        }
    }
    SourceSlot CreateAudio(bool output,string device){
        var parts=output?Item.SystemParts:Item.MicrophoneParts;string role=output?"system":"microphone",name=parts.Count==0?role+".wav":role+"-"+(parts.Count+1).ToString("D3")+".wav";
        var source=new SourceSlot{Output=output,Device=device,Cancel=CancellationTokenSource.CreateLinkedTokenSource(stop.Token)};source.Worker=audioFactory(device,output,Path.Combine(Item.WorkFolder,name),clock,gate,source.Cancel.Token);sources.Add(source);audio.Add(source.Worker);parts.Add(name);source.Worker.Launch();return source;
    }
    public async Task SwitchAudio(bool output,string device){
        if(stopping)throw new Problem("The recording is saving.");if(!Paused)throw new Problem("Pause recording before switching an audio device.");if(String.IsNullOrEmpty(device))throw new Problem("Choose an available audio device.");
        var previous=sources.LastOrDefault(s=>!s.Retired&&s.Output==output);if(previous==null)throw new Problem("This audio source is disabled for the current recording.");
        if(previous.Device==device&&!previous.Worker.Completion.IsCompleted)return;
        previous.Cancel.Cancel();var completion=previous.Worker.Completion;if(await Task.WhenAny(completion,Task.Delay(6000))!=completion)throw new Problem("The old audio device did not release. Stop the recording before switching.");try{await completion;}catch{}previous.Retired=true;
        var next=CreateAudio(output,device);var ready=next.Worker.Prepared;
        if(await Task.WhenAny(ready,Task.Delay(6000))!=ready){next.Cancel.Cancel();throw new Problem("The new audio device did not initialize.");}await ready;
        observers.Add(next.Worker.Completion.ContinueWith(t=>{if(t.IsFaulted&&!stopping){var observed=t.Exception;var notify=Failed;if(notify!=null)notify();}},TaskScheduler.Default));
        if(output)Item.OutputDevice=device;else Item.InputDevice=device;Item.Error=null;
    }
    IEnumerable<Task> Workers(){return sources.Where(s=>!s.Retired).Select(s=>s.Worker.Completion).Concat(video==null?Enumerable.Empty<Task>():new[]{video.Completion});}
    public Task Stop(){if(finish==null)finish=Finish();return finish;}
    async Task Finish(){
        stopping=true;clock.End=Seconds;Item.Seconds=clock.End;Item.Finished=DateTimeOffset.Now.ToString("o");Item.State="Finalizing";stop.Cancel();gate.Set();
        try{
            var work=Task.WhenAll(Workers());
            if(await Task.WhenAny(work,Task.Delay(35000))!=work){if(video!=null)video.Abort();throw new Problem("A capture source could not stop. Intermediate files were retained.");}
            await work;
            if(Item.Seconds<0.05)throw new Problem("The recording was too short to save.");
            await RecordingProfile.Save(Item,encoder);
        }catch(Exception e){Item.State="Failed";Item.Error=e is Problem?e.Message:"Recording failed. Check devices, disk space and FFmpeg. Intermediate files were retained.";throw;}
        finally{foreach(var source in sources)source.Cancel.Dispose();stop.Dispose();gate.Dispose();}
    }
}
