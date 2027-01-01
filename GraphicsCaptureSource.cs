using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

// Windows.Graphics.Capture through FFmpeg; no title matching, desktop fallback, or hidden capture mode.
sealed class GraphicsCaptureSource:IDisposable {
    internal static string LastDiagnostic;
    readonly Process process;readonly Task reader;readonly Task<string> errors;readonly CancellationToken stop;
    readonly CancellationTokenRegistration cancellation;readonly object sync=new object();
    readonly TaskCompletionSource<bool> ready=new TaskCompletionSource<bool>();byte[] latest;volatile Exception failure;
    public Task Prepared {get{return ready.Task;}}
    internal static List<string> Arguments(ScreenTarget target,int width,int height){
        ulong handle=unchecked((ulong)(target.Display?target.Monitor:target.Window).ToInt64());
        string filter;
        if(target.DesktopAll){
            var parts=target.Screens.Select((screen,i)=>"gfxcapture=hmonitor="+unchecked((ulong)screen.Monitor.ToInt64())+":max_framerate="+target.Fps+":display_border=1:capture_cursor=1:capture_border=1:output_fmt=8bit,hwdownload,format=bgra[s"+i+"]").ToList();
            parts.Add(String.Concat(Enumerable.Range(0,target.Screens.Count).Select(i=>"[s"+i+"]"))+"xstack=inputs="+target.Screens.Count+":layout="+String.Join("|",target.Screens.Select(s=>(s.Bounds.Left-target.Bounds.Left)+"_"+(s.Bounds.Top-target.Bounds.Top)))+":fill=black,scale="+width+":"+height+",format=bgr24");filter=String.Join(";",parts);
        }else if(target.Crop.HasValue){var area=target.Crop.Value;filter="gfxcapture="+(target.Display?"hmonitor=":"hwnd=")+handle+":max_framerate="+target.Fps+":display_border=1:capture_cursor=1:capture_border=1:output_fmt=8bit,hwdownload,format=bgra,crop="+area.Width+":"+area.Height+":"+area.X+":"+area.Y+",scale="+width+":"+height+",format=bgr24";}
        else filter="gfxcapture="+(target.Display?"hmonitor=":"hwnd=")+handle+
            ":max_framerate="+target.Fps+":width="+width+":height="+height+":resize_mode=scale_aspect:display_border=1:capture_cursor=1:capture_border=1:output_fmt=8bit,hwdownload,format=bgra,format=bgr24";
        return new List<string>{"-hide_banner","-loglevel","error","-nostdin","-probesize","32","-analyzeduration","0","-fpsprobesize","0","-f","lavfi","-i",filter,"-an","-c:v","rawvideo","-threads:v","1","-fps_mode","passthrough","-pix_fmt","bgr24","-flush_packets","1","-f","rawvideo","pipe:1"};
    }
    public GraphicsCaptureSource(ScreenTarget target,string encoder,int width,int height,CancellationToken token){
        target.Validate();stop=token;process=Process.Start(RecordingProfile.ProcessInfo(encoder,Arguments(target,width,height)));
        errors=process.StandardError.ReadToEndAsync();int length=checked(width*height*3);
        reader=Task.Factory.StartNew(()=>{
            try{
                var buffer=new byte[length];
                while(!stop.IsCancellationRequested){
                    int filled=0;
                    while(filled<buffer.Length){int n=process.StandardOutput.BaseStream.Read(buffer,filled,buffer.Length-filled);if(n==0){if(errors.Wait(1000))LastDiagnostic=errors.Result;throw new Problem("Windows graphics capture stopped. Check the selected screen or application window.");}filled+=n;}
                    lock(sync){var previous=latest;latest=buffer;buffer=previous??new byte[length];}
                    ready.TrySetResult(true);
                }
            }catch(Exception e){if(!stop.IsCancellationRequested)failure=e;ready.TrySetException(e);}
        },CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
        cancellation=stop.Register(Abort);
    }
    public void CopyLatest(byte[] destination){
        if(failure!=null && !stop.IsCancellationRequested)throw new Problem("Windows graphics capture stopped. Check the selected source and Windows graphics permissions.");
        lock(sync){if(latest==null)throw new Problem("Windows has not supplied a capture frame.");Buffer.BlockCopy(latest,0,destination,0,destination.Length);}
    }
    void Abort(){try{if(!process.HasExited)process.Kill();}catch(InvalidOperationException){} }
    public void Dispose(){
        cancellation.Dispose();Abort();
        try{reader.Wait(5000);errors.Wait(5000);}catch(AggregateException){}
        process.Dispose();
    }
}
