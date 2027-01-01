using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

enum RecordingMode { Audio, ScreenAndAudio }
sealed partial class RecordingSettings {
    public RecordingMode Mode;
    public bool SystemAudio=true,Microphone=true;
    public string OutputDevice,InputDevice,TargetId,EncoderPath;
    public string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),"Harvest QuickTrack Recordings");
}
sealed partial class RecordingItem {
    public string Id,Started,Finished,File,WorkFolder,State,Error,OutputDevice,InputDevice,Target;
    public RecordingMode Mode;
    public bool SystemAudio,Microphone;
    public double Seconds;
    public string ModeText {get{return RecordingProfile.Name(Mode);}}
    public string FormatText {get{return Imported?"Imported local media":Mode==RecordingMode.Audio?"Opus audio":"WebM · VP9 + Opus";}}
}
static class RecordingProfile {
    public static readonly RecordingMode[] Modes={RecordingMode.Audio,RecordingMode.ScreenAndAudio};
    public static string Name(RecordingMode mode){
        if(mode==RecordingMode.Audio)return "Audio Recording";
        if(mode==RecordingMode.ScreenAndAudio)return "Screen & Audio Recording";
        throw new Problem("Select one of the two recording modes.");
    }
    public static string Extension(RecordingMode mode){Name(mode);return mode==RecordingMode.Audio?".opus":".webm";}
    public static void Validate(RecordingSettings settings){
        Name(settings.Mode);
        RecorderTools.Validate(settings);
        if(settings.Mode==RecordingMode.Audio && !settings.SystemAudio && !settings.Microphone)throw new Problem("Enable system audio, microphone, or both.");
        if((settings.Mode==RecordingMode.ScreenAndAudio || settings.SystemAudio) && String.IsNullOrEmpty(settings.OutputDevice))throw new Problem("Select the audio output device used by your meeting, including headphones.");
        if((settings.Mode==RecordingMode.ScreenAndAudio || settings.Microphone) && String.IsNullOrEmpty(settings.InputDevice))throw new Problem("Select a microphone.");
        if(settings.Mode==RecordingMode.ScreenAndAudio && String.IsNullOrEmpty(settings.TargetId))throw new Problem("Select a screen or application window.");
        if(String.IsNullOrWhiteSpace(settings.Folder) || !Path.IsPathRooted(settings.Folder))throw new Problem("Choose an absolute recording folder.");
    }
    public static RecordingItem Create(RecordingSettings settings){
        Validate(settings);string id=Guid.NewGuid().ToString("N");
        var item=new RecordingItem{Id=id,Mode=settings.Mode,State="Preparing",Started=DateTimeOffset.Now.ToString("o"),
            SystemAudio=settings.Mode==RecordingMode.ScreenAndAudio || settings.SystemAudio,Microphone=settings.Mode==RecordingMode.ScreenAndAudio || settings.Microphone,
            OutputDevice=settings.OutputDevice,InputDevice=settings.InputDevice,Target=settings.TargetId,
            WorkFolder=Path.Combine(settings.Folder,".recording-"+id),File=Path.Combine(settings.Folder,"Harvest-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+id.Substring(0,8)+Extension(settings.Mode))};
        RecorderTools.Copy(settings,item);return item;
    }
    // CommandLineToArgvW quoting; no shell ever receives recording paths or device names.
    internal static string Quote(string value){
        var b=new StringBuilder("\"");int slashes=0;
        foreach(char c in value){if(c=='\\'){slashes++;continue;}if(c=='\"'){b.Append('\\',slashes*2+1);b.Append(c);}else{b.Append('\\',slashes);b.Append(c);}slashes=0;}
        b.Append('\\',slashes*2);return b.Append('"').ToString();
    }
    internal static string Join(IEnumerable<string> args){return String.Join(" ",args.Select(Quote));}
    internal static string FindEncoder(string configured){
        if(!String.IsNullOrWhiteSpace(configured)){
            if(!File.Exists(configured)||!Path.IsPathRooted(configured))throw new Problem("Choose an existing ffmpeg.exe in Recording settings.");
            return Path.GetFullPath(configured);
        }
        var root=AppDomain.CurrentDomain.BaseDirectory;
        foreach(var candidate in new[]{Path.Combine(root,"ffmpeg.exe"),Path.Combine(root,"tools","ffmpeg","ffmpeg.exe")})if(File.Exists(candidate))return candidate;
        foreach(var folder in (Environment.GetEnvironmentVariable("PATH")??"").Split(';')){
            try{var file=Path.Combine(folder.Trim().Trim('"'),"ffmpeg.exe");if(Path.IsPathRooted(file)&&File.Exists(file))return file;}catch(ArgumentException){}
        }
        throw new Problem("FFmpeg is required. Use the recording bundle or select ffmpeg.exe in Recording settings.");
    }
    internal static ProcessStartInfo ProcessInfo(string executable,IEnumerable<string> args){return new ProcessStartInfo{
        FileName=executable,Arguments=Join(args),UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true};}
    internal static async Task<string> Run(string executable,IEnumerable<string> args,int timeoutMilliseconds){
        using(var p=Process.Start(ProcessInfo(executable,args))){
            var output=p.StandardOutput.ReadToEndAsync();var error=p.StandardError.ReadToEndAsync();
            var exited=Task.Run(()=>p.WaitForExit(timeoutMilliseconds));
            if(!await exited){try{p.Kill();}catch(InvalidOperationException){}await Task.WhenAll(output,error);throw new Problem("The encoder timed out. Intermediate files were retained for recovery.");}
            string stdout=await output;await error;
            if(p.ExitCode!=0)throw new Problem("The encoder could not save this recording. Check disk space and the selected FFmpeg build. Intermediate files were retained.");
            return stdout;
        }
    }
    internal static async Task CheckEncoder(string path,RecordingMode mode){
        string text=await Run(path,new[]{"-hide_banner","-encoders"},15000);
        if(!text.Contains("libopus") || mode==RecordingMode.ScreenAndAudio && !text.Contains("libvpx-vp9"))throw new Problem("This FFmpeg build needs libopus and, for screen recording, libvpx-vp9.");
        if(mode==RecordingMode.ScreenAndAudio){string filters=await Run(path,new[]{"-hide_banner","-filters"},15000);if(!filters.Contains("gfxcapture"))throw new Problem("Application-window and screen capture require an FFmpeg build with gfxcapture. Use the recording bundle.");}
    }
    internal static List<string> FinalArguments(RecordingItem item,string destination){
        var args=new List<string>{"-hide_banner","-loglevel","error","-nostdin","-n"};int index=0;
        if(item.Mode==RecordingMode.ScreenAndAudio){args.AddRange(new[]{"-i",Path.Combine(item.WorkFolder,"video.webm")});index++;}
        var audio=new List<string>();var filters=new List<string>();
        if(item.SystemAudio){int count=RecorderTools.Parts(item,true).Count;RecorderTools.AddInputs(args,item,true);filters.Add(RecorderTools.SourceFilter(item,true,Enumerable.Range(index,count),"system"));index+=count;audio.Add("[system]");}
        if(item.Microphone){int count=RecorderTools.Parts(item,false).Count;RecorderTools.AddInputs(args,item,false);filters.Add(RecorderTools.SourceFilter(item,false,Enumerable.Range(index,count),"mic"));index+=count;audio.Add("[mic]");}
        if(audio.Count==0)throw new Problem("No audio source was recorded.");
        filters.Add(String.Concat(audio)+"amix=inputs="+audio.Count+":duration=longest:normalize=0,alimiter=limit=0.95:level=false:latency=true[mix]");
        args.AddRange(new[]{"-filter_complex",String.Join(";",filters),"-map","[mix]"});
        if(item.Mode==RecordingMode.ScreenAndAudio)args.AddRange(new[]{"-map","0:v:0","-c:v","copy"});else args.Add("-vn");
        args.AddRange(new[]{"-c:a","libopus","-b:a",item.AudioKbps+"k","-ar","48000","-t",item.Seconds.ToString("0.000000",CultureInfo.InvariantCulture),"-f",item.Mode==RecordingMode.Audio?"opus":"webm",destination});
        return args;
    }
    internal static async Task Save(RecordingItem item,string encoder){
        if(item.Seconds<=0)throw new Problem("No recording duration is available.");
        string temp=Path.Combine(item.WorkFolder,"saving"+Extension(item.Mode));
        if(File.Exists(temp))File.Delete(temp);
        await Run(encoder,FinalArguments(item,temp),600000);
        if(!File.Exists(temp)||new FileInfo(temp).Length==0)throw new Problem("The encoder produced no recording.");
        if(item.SystemAudio)await RecorderTools.SaveSource(item,true,encoder);
        if(item.Microphone)await RecorderTools.SaveSource(item,false,encoder);
        File.Move(temp,item.File);
        item.State="Completed";item.Error=null;
        try{MeetingFiles.Write(Path.Combine(MeetingFiles.Folder(item),"meeting.json"),item);}catch(IOException){}catch(UnauthorizedAccessException){}
        foreach(var name in RecorderTools.Parts(item,true).Concat(RecorderTools.Parts(item,false)).Concat(new[]{"video.webm"}).Distinct()){string path=MeetingFiles.Inside(item.WorkFolder,name);try{if(File.Exists(path))File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}}
        try{Directory.Delete(item.WorkFolder,false);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal static void Delete(RecordingItem item){
        if(!item.Imported&&File.Exists(item.File))File.Delete(item.File);
        string artifacts=MeetingFiles.Folder(item);
        if(Directory.Exists(artifacts)){
            if(Path.GetFileName(Path.GetFullPath(artifacts).TrimEnd(Path.DirectorySeparatorChar))!="Meeting-"+item.Id)throw new Problem("The artifacts folder does not match this meeting ID.");
            MeetingFiles.DeleteOwnedFolder(artifacts,"Meeting-"+item.Id);
        }
        Guid id;
        if(!Guid.TryParseExact(item.Id,"N",out id) || String.IsNullOrEmpty(item.WorkFolder))return;
        string expected=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(item.File),".recording-"+item.Id));
        if(!String.Equals(expected,Path.GetFullPath(item.WorkFolder),StringComparison.OrdinalIgnoreCase))return;
        foreach(var name in RecorderTools.Parts(item,true).Concat(RecorderTools.Parts(item,false)).Concat(new[]{"video.webm","saving.opus","saving.webm"}).Distinct()){
            string path=MeetingFiles.Inside(expected,name);if(File.Exists(path))File.Delete(path);
        }
        if(Directory.Exists(expected))Directory.Delete(expected,false);
    }
}
