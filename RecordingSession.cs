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
    readonly RecordingClock clock=new RecordingClock();readonly CancellationTokenSource stop=new CancellationTokenSource();
    readonly ManualResetEventSlim gate=new ManualResetEventSlim(false);readonly List<IRecordingWorker> audio=new List<IRecordingWorker>();
    readonly List<Task> observers=new List<Task>();
    readonly Func<string,bool,string,RecordingClock,ManualResetEventSlim,CancellationToken,IRecordingWorker> audioFactory;
    readonly Func<ScreenTarget,string,string,RecordingClock,ManualResetEventSlim,CancellationToken,IRecordingWorker> videoFactory;
    IRecordingWorker video;string encoder;Task finish;volatile bool stopping;
    public readonly RecordingItem Item;public event Action Failed;
    public double Seconds {get{return clock.Origin==0?0:clock.Seconds;}}
    public bool CaptureFailed {get{return Workers().Any(t=>t.IsFaulted);}}
    public RecordingSession(RecordingItem item,
        Func<string,bool,string,RecordingClock,ManualResetEventSlim,CancellationToken,IRecordingWorker> makeAudio=null,
        Func<ScreenTarget,string,string,RecordingClock,ManualResetEventSlim,CancellationToken,IRecordingWorker> makeVideo=null){
        Item=item;audioFactory=makeAudio??((id,output,file,timeline,start,token)=>new AudioCaptureWorker(id,output,file,timeline,start,token));
        videoFactory=makeVideo??((source,ffmpeg,file,timeline,start,token)=>new VideoCaptureWorker(source,ffmpeg,file,timeline,start,token));
    }
    public async Task Start(string ffmpeg,ScreenTarget target){
        encoder=ffmpeg;Directory.CreateDirectory(Item.WorkFolder);Exception startError=null;
        try{
            if(Item.SystemAudio)audio.Add(audioFactory(Item.OutputDevice,true,Path.Combine(Item.WorkFolder,"system.wav"),clock,gate,stop.Token));
            if(Item.Microphone)audio.Add(audioFactory(Item.InputDevice,false,Path.Combine(Item.WorkFolder,"microphone.wav"),clock,gate,stop.Token));
            foreach(var worker in audio)worker.Launch();
            if(Item.Mode==RecordingMode.ScreenAndAudio){if(target==null)throw new Problem("Select a screen or window.");video=videoFactory(target,encoder,Path.Combine(Item.WorkFolder,"video.webm"),clock,gate,stop.Token);video.Launch();}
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
    IEnumerable<Task> Workers(){return audio.Select(a=>a.Completion).Concat(video==null?Enumerable.Empty<Task>():new[]{video.Completion});}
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
        finally{stop.Dispose();gate.Dispose();}
    }
}
