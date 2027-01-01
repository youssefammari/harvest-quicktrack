using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

sealed partial class RecordingSettings {
    public string Quality="Balanced",StartHotkey="Ctrl+Alt+R",PauseHotkey="Ctrl+Alt+P",StopHotkey="Ctrl+Alt+S";
    public int Fps=15,MaxWidth=1920,MaxHeight=1080,AudioKbps=64,VideoKbps,VideoCrf=34,MinimumFreeMb=1024,MaximumMinutes=480;
    public double SystemGain=1,MicrophoneGain=1,MaximumGb=20;
    public bool CloseToTray=true;
    public bool PreferHardwareEncoding;
    public string Crop;
}
sealed partial class RecordingItem {
    public int Fps=15,MaxWidth=1920,MaxHeight=1080,AudioKbps=64,VideoKbps,VideoCrf=34,MinimumFreeMb=1024,MaximumMinutes=480;
    public double SystemGain=1,MicrophoneGain=1,MaximumGb=20;
    public bool IsPartial;
    public string VideoEncoder="libvpx-vp9";
    public List<string> SystemParts=new List<string>(),MicrophoneParts=new List<string>();
}
static class RecorderTools {
    internal static void Profile(RecordingSettings settings,string profile){
        settings.Quality=profile;
        if(profile=="Ultra Light"){settings.Fps=10;settings.MaxWidth=1280;settings.MaxHeight=720;settings.AudioKbps=48;settings.VideoCrf=40;}
        else if(profile=="Balanced"){settings.Fps=15;settings.MaxWidth=1920;settings.MaxHeight=1080;settings.AudioKbps=64;settings.VideoCrf=34;}
        else if(profile=="High Quality"){settings.Fps=30;settings.MaxWidth=1920;settings.MaxHeight=1080;settings.AudioKbps=96;settings.VideoCrf=27;}
        else if(profile!="Custom")throw new Problem("Choose a supported recording quality profile.");
    }
    internal static void Validate(RecordingSettings settings){
        if(settings.Fps<5||settings.Fps>60||settings.MaxWidth<320||settings.MaxWidth>7680||settings.MaxHeight<240||settings.MaxHeight>4320||settings.AudioKbps<24||settings.AudioKbps>256||settings.VideoCrf<0||settings.VideoCrf>63||settings.VideoKbps<0||settings.VideoKbps>40000)throw new Problem("Check the recording frame rate, dimensions and bitrates.");
        if(Double.IsNaN(settings.SystemGain)||Double.IsNaN(settings.MicrophoneGain)||settings.SystemGain<0||settings.SystemGain>3||settings.MicrophoneGain<0||settings.MicrophoneGain>3)throw new Problem("Audio gain must be between 0 and 300%.");
        if(settings.MinimumFreeMb<256||settings.MaximumMinutes<1||settings.MaximumMinutes>1440||Double.IsNaN(settings.MaximumGb)||settings.MaximumGb<.1||settings.MaximumGb>1000)throw new Problem("Check free-space and recording limits.");
    }
    internal static void Copy(RecordingSettings from,RecordingItem to){
        to.Fps=from.Fps;to.MaxWidth=from.MaxWidth;to.MaxHeight=from.MaxHeight;to.AudioKbps=from.AudioKbps;to.VideoKbps=from.VideoKbps;to.VideoCrf=from.VideoCrf;to.SystemGain=from.SystemGain;to.MicrophoneGain=from.MicrophoneGain;to.MinimumFreeMb=from.MinimumFreeMb;to.MaximumGb=from.MaximumGb;to.MaximumMinutes=from.MaximumMinutes;to.ArtifactsFolder=Path.Combine(from.Folder,"Meeting-"+to.Id);
    }
    internal static long Free(string folder){return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))).AvailableFreeSpace;}
    internal static async Task<string> VideoEncoder(string encoder,bool preferHardware){
        if(!preferHardware)return "libvpx-vp9";
        try{string codecs=await RecordingProfile.Run(encoder,new[]{"-hide_banner","-encoders"},15000);if(codecs.Contains("vp9_qsv")){
            await RecordingProfile.Run(encoder,new[]{"-hide_banner","-loglevel","error","-nostdin","-f","lavfi","-i","color=black:size=320x180:rate=1","-frames:v","1","-pix_fmt","nv12","-c:v","vp9_qsv","-global_quality","34","-f","null","-"},12000);return "vp9_qsv";
        }}catch(Problem){}return "libvpx-vp9";
    }
    internal static long Size(RecordingItem item){
        long size=0;try{if(File.Exists(item.File))size+=new FileInfo(item.File).Length;if(Directory.Exists(item.WorkFolder))size+=Directory.GetFiles(item.WorkFolder).Sum(p=>new FileInfo(p).Length);}catch(IOException){}return size;
    }
    internal static string Storage(RecordingSettings settings){
        // Raw lossless capture buffers dominate temporary storage; native device mix formats vary.
        double compressed=(settings.AudioKbps*(settings.SystemAudio&&settings.Microphone?3:2)+(settings.Mode==RecordingMode.ScreenAndAudio?(settings.VideoKbps>0?settings.VideoKbps:1500):0))*3600.0/8/1000000;
        return "Estimated final files: ~"+compressed.ToString("0")+" MB/hour (variable VP9 estimate). Temporary PCM can use 1–6 GB/hour. Free: "+(Free(settings.Folder)/1073741824.0).ToString("0.0")+" GB.";
    }
    internal static async Task<double> Duration(string encoder,string file,CancellationToken token){
        string probe=Path.Combine(Path.GetDirectoryName(encoder),"ffprobe.exe");
        if(File.Exists(probe)){
            var result=await LocalProcess.Run(probe,new[]{"-v","error","-show_entries","format=duration","-of","default=noprint_wrappers=1:nokey=1",file},token);double duration;
            if(Double.TryParse(result.Output.Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out duration)&&duration>0)return duration;
        }
        var parsed=await LocalProcess.Run(encoder,new[]{"-hide_banner","-nostdin","-i",file,"-t","0.01","-f","null","-"},token);var match=Regex.Match(parsed.Error,@"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)");
        if(!match.Success)throw new Problem("Could not read a positive media duration. Choose a valid local audio/video file.");return Double.Parse(match.Groups[1].Value)*3600+Double.Parse(match.Groups[2].Value)*60+Double.Parse(match.Groups[3].Value,CultureInfo.InvariantCulture);
    }
    internal static List<string> Parts(RecordingItem item,bool output){var list=output?item.SystemParts:item.MicrophoneParts;return list!=null&&list.Count>0?list:new List<string>{output?"system.wav":"microphone.wav"};}
    internal static void AddInputs(List<string> args,RecordingItem item,bool output){foreach(string part in Parts(item,output))args.AddRange(new[]{"-i",MeetingFiles.Inside(item.WorkFolder,part)});}
    internal static string SourceFilter(RecordingItem item,bool output,IEnumerable<int> indexes,string label){
        var ids=indexes.ToList();var parts=new List<string>();int n=0;foreach(int index in ids)parts.Add("["+index+":a]aresample=48000,aformat=sample_fmts=fltp:channel_layouts=stereo["+label+(n++)+"]");
        parts.Add(String.Concat(Enumerable.Range(0,ids.Count).Select(i=>"["+label+i+"]"))+(ids.Count>1?"amix=inputs="+ids.Count+":duration=longest:normalize=0,":"anull,")+"volume="+(output?item.SystemGain:item.MicrophoneGain).ToString("0.000",CultureInfo.InvariantCulture)+",alimiter=limit=0.95:level=false:latency=true["+label+"]");return String.Join(";",parts);
    }
    internal static async Task SaveSource(RecordingItem item,bool output,string encoder){
        string folder=MeetingFiles.Folder(item);Directory.CreateDirectory(folder);string name=output?"system.opus":"microphone.opus",destination=Path.Combine(folder,name),temporary=Path.Combine(folder,"saving-"+name);
        if(File.Exists(destination)){if(output)item.SystemTrack=destination;else item.MicrophoneTrack=destination;return;}if(File.Exists(temporary))File.Delete(temporary);
        var args=new List<string>{"-hide_banner","-loglevel","error","-nostdin","-n"};AddInputs(args,item,output);
        args.AddRange(new[]{"-filter_complex",SourceFilter(item,output,Enumerable.Range(0,Parts(item,output).Count),"source"),"-map","[source]","-vn","-c:a","libopus","-b:a",item.AudioKbps+"k","-t",item.Seconds.ToString("0.000000",CultureInfo.InvariantCulture),"-f","opus",temporary});
        await RecordingProfile.Run(encoder,args,600000);File.Move(temporary,destination);if(output)item.SystemTrack=destination;else item.MicrophoneTrack=destination;
    }
    internal static async Task Recover(RecordingItem item,string encoder){
        if(item.State=="Recording"||item.State=="Preparing"||item.State=="Finalizing")throw new Problem("Stop active capture before recovery.");
        if(!Directory.Exists(item.WorkFolder))throw new Problem("No retained intermediate folder is available.");
        Guid id;string expected=Path.Combine(Path.GetDirectoryName(item.File),".recording-"+item.Id);if(item.Imported||!Guid.TryParseExact(item.Id,"N",out id)||!String.Equals(Path.GetFullPath(item.WorkFolder),Path.GetFullPath(expected),StringComparison.OrdinalIgnoreCase))throw new Problem("The intermediate folder does not match this recording's generated ID.");
        // Repair RF64 sizes after an interrupted process; sample payloads remain unchanged.
        double duration=0;
        foreach(string path in Directory.GetFiles(item.WorkFolder,"*.wav")){
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None))using(var reader=new BinaryReader(stream)){
                if(System.Text.Encoding.ASCII.GetString(reader.ReadBytes(4))!="RF64")continue;stream.Position=48;string tag=System.Text.Encoding.ASCII.GetString(reader.ReadBytes(4));int length=reader.ReadInt32();if(tag!="fmt "||length<16||length>256)continue;
                reader.ReadUInt16();reader.ReadUInt16();int rate=reader.ReadInt32();reader.ReadInt32();int block=reader.ReadUInt16();stream.Position=56+length+(length%2);if(System.Text.Encoding.ASCII.GetString(reader.ReadBytes(4))!="data")continue;reader.ReadUInt32();long bytes=stream.Length-stream.Position,frames=bytes/block;
                stream.Position=20;using(var writer=new BinaryWriter(stream,System.Text.Encoding.UTF8,true)){writer.Write(stream.Length-8);writer.Write(frames*block);writer.Write(frames);writer.Flush();stream.Flush(true);}duration=Math.Max(duration,frames/(double)rate);
            }
        }
        if(duration<=0)throw new Problem("No recoverable audio samples were found.");item.Seconds=duration;item.IsPartial=true;
        if(item.Mode==RecordingMode.ScreenAndAudio){if(!File.Exists(Path.Combine(item.WorkFolder,"video.webm")))throw new Problem("The video intermediate is missing. Retained audio can be imported separately.");try{item.Seconds=Math.Min(duration,await Duration(encoder,Path.Combine(item.WorkFolder,"video.webm"),CancellationToken.None));}catch(Problem){if(item.Seconds>0&&item.Seconds<duration)duration=item.Seconds;}}
        await RecordingProfile.Save(item,encoder);item.Error="Recovered an interrupted/incomplete recording. Review audio, video and duration before using it.";
    }
    internal static Change AddTime(Workspace s,RecordingItem item,Pick pick,DateTime day,string amount,string notes){
        if(s.RecordingImports.ContainsKey(item.Id)||s.Queue.Any(c=>c.RecordingKey==item.Id))throw new Problem("Time from this recording was already added or is queued. Review its existing Harvest entry.");
        if(item.Meeting!=null&&item.Meeting.CalendarKey!=null&&(s.Imported.ContainsKey(item.Meeting.CalendarKey)||s.Queue.Any(c=>c.CalendarKey==item.Meeting.CalendarKey)))throw new Problem("The associated calendar occurrence already has saved or queued Harvest time. Review that entry before adding more time.");
        var change=ManualDayBatch.Plan(s,new[]{day},pick,notes,amount).Single();change.RecordingKey=item.Id;return change;
    }
}
partial class Desktop {
    MeetingMetadata nextMeeting;bool recordFailureShown;FormsHotkeys recordingKeys;
    void EditMeetingMetadata(RecordingItem item){
        var window=LocalWindow("Meeting details and reviewed Harvest time",700,720);var page=new StackPanel{Margin=new Thickness(14)};window.Content=Scroll(page);if(item.Meeting==null)item.Meeting=new MeetingMetadata();var metadata=item.Meeting;
        var title=Input(page,"Meeting title",metadata.Title);var project=Choice(page,"Assigned Harvest project / task",s.Picks.Cast<object>(),s.Picks.FirstOrDefault(p=>p.Key==metadata.PickKey));var notes=Input(page,"Local meeting notes",metadata.Notes,true);var participants=Input(page,"Confirmed participants (one per line)",String.Join("\n",metadata.ConfirmedParticipants),true);
        Label(page,"Organizer: "+(metadata.Organizer??"—")+"\nInvitees (not proof of attendance): "+String.Join(", ",metadata.Invitees));
        Action save=()=>{metadata.Title=title.Text.Trim();metadata.Notes=notes.Text;metadata.ConfirmedParticipants=participants.Text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Select(p=>p.Trim()).Distinct().ToList();var pick=project.SelectedItem as Pick;if(pick!=null){metadata.Client=pick.Client;metadata.Project=pick.P.name;metadata.Task=pick.T.name;metadata.PickKey=pick.Key;}Persist();if(assistantRecord!=null)assistantRecord.Items.Refresh();DrawRecordingHistory();};ActionButton(page,"Save local details",()=>AssistantAction(save));
        Label(page,"Recorded active duration (pauses excluded): "+TranscriptSegment.Time(item.Seconds)+". Review actual work before adding time. This uses the normal Harvest review queue; no recording or transcript is uploaded.");
        var date=new DatePicker{SelectedDate=DateTimeOffset.Parse(item.Started).LocalDateTime.Date,DisplayDateEnd=DateTime.Today,Margin=new Thickness(3)};page.Children.Add(date);var amount=Input(page,s.Stamps?"Actual work interval (HH:mm-HH:mm)":"Actual work minutes",s.Stamps?"":Math.Max(1,(int)Math.Round(item.Seconds/60)).ToString());var harvestNotes=Input(page,"Notes sent to Harvest (review explicitly)",metadata.Title,true);
        ActionButton(page,"Review and queue Harvest entry",()=>AssistantAction(()=>{
            if(preview)throw new Problem("Demo mode does not queue Harvest entries.");if(api==null)throw new Problem("Connect to Harvest first.");if(!date.SelectedDate.HasValue)throw new Problem("Choose a work date.");var change=RecorderTools.AddTime(s,item,project.SelectedItem as Pick,date.SelectedDate.Value,amount.Text,harvestNotes.Text);
            if(!Confirm("Queue this Harvest entry?\n\n"+change.Day+" · "+change.Hours.ToString("0.00")+" hours\n"+((Pick)project.SelectedItem).Label+" / "+((Pick)project.SelectedItem).T.name+"\n"+change.Notes))return;
            save();s.Queue.Add(change);try{Persist();}catch{s.Queue.Remove(change);throw;}AssistantMessage("Queued reviewed time. Return to the Harvest tracker to sync.");window.Close();
        }));window.Show();
    }
    void RecordCalendarMeeting(){
        if(selectedMeeting==null||RecordingActive)return;var appointment=selectedMeeting;var pick=calTasks.SelectedItem as Pick;
        nextMeeting=new MeetingMetadata{Title=appointment.Title,CalendarKey=appointment.Key(appointment.Begin.Date),CalendarStart=appointment.Start,CalendarEnd=appointment.End,Organizer=appointment.Organizer,Invitees=(appointment.Invitees??new List<string>()).ToList(),PickKey=pick==null?null:pick.Key,Client=pick==null?null:pick.Client,Project=pick==null?null:pick.P.name,Task=pick==null?null:pick.T.name};
        OpenRecorder();Notice("Meeting details prepared. Select devices and press Start recording when ready.");
    }
}
