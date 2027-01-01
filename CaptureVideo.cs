using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Forms=System.Windows.Forms;

sealed class ScreenTarget {
    public bool DesktopAll;public List<ScreenTarget> Screens;public Rectangle? Crop;public string BaseId,VideoEncoder="libvpx-vp9";public int Fps=15,MaxWidth=1920,MaxHeight=1080,Crf=34,VideoKbps;
    public string Id,Name;public IntPtr Window,Monitor;public uint ProcessId;public Rectangle Bounds;public bool Display;
    public override string ToString(){return Name;}
    delegate bool EnumWindow(IntPtr window,IntPtr parameter);
    [StructLayout(LayoutKind.Sequential)] struct Rect {public int Left,Top,Right,Bottom;}
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindow callback,IntPtr parameter);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr window,StringBuilder text,int length);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out Rect rect);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point point,uint flags);
    [DllImport("user32.dll")] internal static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    public static List<ScreenTarget> Enumerate(){
        var result=Forms.Screen.AllScreens.Select(s=>new ScreenTarget{Id="screen:"+s.DeviceName,Name="Screen · "+s.DeviceName+(s.Primary?" (primary)":""),Bounds=s.Bounds,Display=true,Monitor=MonitorFromPoint(new Point(s.Bounds.Left+s.Bounds.Width/2,s.Bounds.Top+s.Bounds.Height/2),2)}).ToList();
        if(result.Count>1)result.Insert(0,new ScreenTarget{Id="desktop:all",Name="Entire desktop · all screens",Bounds=Forms.SystemInformation.VirtualScreen,Display=true,DesktopAll=true,Screens=result.ToList()});
        int own=Process.GetCurrentProcess().Id;
        EnumWindows((window,p)=>{
            uint pid;GetWindowThreadProcessId(window,out pid);
            if(!IsWindowVisible(window)||IsIconic(window)||pid==own)return true;
            var title=new StringBuilder(512);GetWindowText(window,title,title.Capacity);Rect rect;
            if(title.Length>0 && GetWindowRect(window,out rect) && rect.Right>rect.Left && rect.Bottom>rect.Top)
                result.Add(new ScreenTarget{Id="window:"+window.ToInt64()+":"+pid,Name="Window · "+title,Window=window,ProcessId=pid,Bounds=new Rectangle(rect.Left,rect.Top,rect.Right-rect.Left,rect.Bottom-rect.Top)});
            return true;
        },IntPtr.Zero);
        return result;
    }
    public void Validate(){
        if(DesktopAll){if(Screens==null||Screens.Count!=Forms.Screen.AllScreens.Length)throw new Problem("The desktop monitor layout changed. Reselect the desktop source.");foreach(var screen in Screens)screen.Validate();return;}
        if(Display){
            var screen=Forms.Screen.AllScreens.FirstOrDefault(s=>(BaseId??Id)=="screen:"+s.DeviceName);
            if(screen==null||Monitor==IntPtr.Zero)throw new Problem("The selected screen was disconnected.");
            if(screen.Bounds!=Bounds)throw new Problem("The selected screen layout/resolution changed. Reselect the source.");
            if(Crop.HasValue){var area=Crop.Value;if(area.X<0||area.Y<0||area.Width<32||area.Height<32||area.Right>Bounds.Width||area.Bottom>Bounds.Height)throw new Problem("The capture area no longer fits the selected screen.");}return;
        }
        uint pid;GetWindowThreadProcessId(Window,out pid);Rect rect;
        if(!IsWindow(Window)||!IsWindowVisible(Window)||IsIconic(Window)||pid!=ProcessId || !GetWindowRect(Window,out rect))throw new Problem("The selected window closed, was hidden, or was minimized. The recording was stopped.");
        if(rect.Right<=rect.Left||rect.Bottom<=rect.Top)throw new Problem("The selected window has no capture area.");
    }
}
sealed class VideoCaptureWorker:IRecordingWorker {
    const int Fps=15;readonly ScreenTarget target;readonly RecordingClock clock;readonly CancellationToken stop;
    readonly string encoder,path;readonly ManualResetEventSlim gate;Process process;public Task Work;
    public readonly TaskCompletionSource<bool> Ready=new TaskCompletionSource<bool>();
    public Task Prepared {get{return Ready.Task;}}public Task Completion {get{return Work;}}
    public VideoCaptureWorker(ScreenTarget source,string ffmpeg,string file,RecordingClock timeline,ManualResetEventSlim start,CancellationToken token){target=source;encoder=ffmpeg;path=file;clock=timeline;gate=start;stop=token;}
    internal static List<string> Arguments(int width,int height,string destination){return new List<string>{"-hide_banner","-loglevel","error","-nostdin","-n","-f","rawvideo","-pixel_format","bgr24","-video_size",width+"x"+height,"-framerate",Fps.ToString(),"-i","pipe:0","-an","-c:v","libvpx-vp9","-deadline","realtime","-cpu-used","8","-row-mt","1","-threads","2","-crf","34","-b:v","0","-pix_fmt","yuv420p","-f","webm",destination};}
    internal static List<string> Arguments(int width,int height,string destination,ScreenTarget target){
        var args=Arguments(width,height,destination);args[args.IndexOf("-framerate")+1]=target.Fps.ToString();args[args.IndexOf("-crf")+1]=target.Crf.ToString();args[args.IndexOf("-b:v")+1]=target.VideoKbps>0?target.VideoKbps+"k":"0";
        if(target.VideoEncoder=="vp9_qsv"){
            args[args.IndexOf("-c:v")+1]="vp9_qsv";foreach(string option in new[]{"-deadline","-cpu-used","-row-mt","-threads"}){int at=args.IndexOf(option);args.RemoveRange(at,2);}args[args.IndexOf("-crf")]="-global_quality";args[args.IndexOf("-pix_fmt")+1]="nv12";
        }return args;
    }
    public void Launch(){Work=Task.Factory.StartNew(Run,CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);}
    public void Abort(){var p=process;if(p!=null)try{if(!p.HasExited)p.Kill();}catch(InvalidOperationException){} }
    void Run(){
        IntPtr previous=ScreenTarget.SetThreadDpiAwarenessContext(new IntPtr(-4));
        try{
            // Fixed even-sized canvas; resizing a window never changes the selected source.
            var area=target.Crop??target.Bounds;double scale=Math.Min(1,Math.Min(target.MaxWidth/(double)area.Width,target.MaxHeight/(double)area.Height));
            int width=Math.Max(2,((int)(area.Width*scale)/2)*2),height=Math.Max(2,((int)(area.Height*scale)/2)*2),fps=target.Fps;
            var info=RecordingProfile.ProcessInfo(encoder,Arguments(width,height,path,target));info.RedirectStandardInput=true;
            using(var p=Process.Start(info))using(var source=new GraphicsCaptureSource(target,encoder,width,height,stop)){
                try{p.PriorityClass=ProcessPriorityClass.BelowNormal;}catch{}
                process=p;var errors=p.StandardError.ReadToEndAsync();var stdout=p.StandardOutput.ReadToEndAsync();long frame=0;
                var bytes=new byte[checked(width*height*3)];
                try{
                    if(!source.Prepared.Wait(10000,stop))throw new Problem("Windows did not supply a capture frame. Check graphics-capture support and the selected window.");
                    source.Prepared.GetAwaiter().GetResult();Ready.TrySetResult(true);gate.Wait(stop);
                    while(!stop.IsCancellationRequested || frame<(long)Math.Ceiling(clock.Seconds*fps)){
                        long due=stop.IsCancellationRequested?(long)Math.Ceiling(clock.Seconds*fps):(long)Math.Floor(clock.Seconds*fps)+1;
                        if(frame>=due){stop.WaitHandle.WaitOne(3);continue;}
                        if(p.HasExited)throw new Problem("The VP9 encoder stopped unexpectedly.");
                        if(!stop.IsCancellationRequested)target.Validate();source.CopyLatest(bytes);
                        // Duplicate the current frame when capture/encoding falls behind; timestamps keep the common timeline.
                        while(frame<due){p.StandardInput.BaseStream.Write(bytes,0,bytes.Length);frame++;}
                    }
                }finally{p.StandardInput.Close();}
                if(!p.WaitForExit(30000)){Abort();throw new Problem("The VP9 encoder could not finish in time.");}
                errors.GetAwaiter().GetResult();stdout.GetAwaiter().GetResult();if(p.ExitCode!=0)throw new Problem("The VP9 video encoder failed.");
            }
        }catch(Exception e){Ready.TrySetException(e);throw;}
        finally{process=null;if(previous!=IntPtr.Zero)ScreenTarget.SetThreadDpiAwarenessContext(previous);}
    }
}
