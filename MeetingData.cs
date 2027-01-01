using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

sealed class MeetingSettings {
    public string ModelFolder=Path.Combine(Store.Root,"Models"),WhisperPath,LlamaPath,TesseractPath,TessdataPath;
    public string AsrModel="whisper-small-q5",LlmModel="qwen3-4b-q4",OutputLanguage="French",DocumentType="Technical meeting report";
    public int Threads=Math.Max(1,Math.Min(8,Environment.ProcessorCount-1)),Context=4096,MaxOutputTokens=1400,SegmentSeconds=20,MaxOcrFrames=120,OcrInterval=15;
    public bool LowPriority=true,EnableOcr,DeferDuringRecording=true;
    public double SilenceDb=-50,MinimumTokenScore=.45;
}
sealed class InstalledModel {
    public string ProjectorId,ProjectorPath,ProjectorHash;public long ProjectorBytes;
    public string Id,Role,Name,Backend,Path,Hash,Revision,License,InstalledAt,Validation="Not benchmarked";
    public long Bytes;
    public override string ToString(){return Name+" · "+Validation;}
}
sealed class MeetingJob {
    public string Id,RecordingId,Folder,State="Queued",Stage="Queued",Error,Created=DateTimeOffset.Now.ToString("o"),Finished;
    public string OutputLanguage,DocumentType,AsrModel,LlmModel,InputHash,ModelHash;
    public int CompletedUnits,TotalUnits,TranscriptVersion,ReportVersion;
    public double Seconds,Progress,ElapsedSeconds,EstimatedRemainingSeconds,PeakRamMb;
    public double CpuSeconds,PeakCpuPercent;
    public long PeakProcessBytes;
    public bool EnableOcr;
    public bool AsrOnly;
    public List<PreparedSpeech> Speech=new List<PreparedSpeech>();
    public override string ToString(){return State+" · "+Stage+" · "+Created;}
}
sealed class PreparedSpeech {
    public string Id,Source,Wave,Json,LanguageOverride;
    public double Start,End,Energy;
    public bool HasSpeech,Done;
}
sealed class TranscriptSegment {
    public string Id,Source,OriginalText,Text,Language="unknown",BackendLanguage,DialectEstimate,Speaker,Review="Needs review";
    public double Start,End;
    public double? LanguageConfidence,TokenScore;
    public List<string> Flags=new List<string>();
    public string Label {get{return Time(Start)+"–"+Time(End)+" · "+Source+" · "+Language+" · "+Text;}}
    internal static string Time(double seconds){var t=TimeSpan.FromSeconds(Math.Max(0,seconds));return ((int)t.TotalHours).ToString("00")+":"+t.Minutes.ToString("00")+":"+t.Seconds.ToString("00");}
    public override string ToString(){return Label;}
}
sealed class TranscriptDocument {
    public string JobId,Created=DateTimeOffset.Now.ToString("o"),RawHash;
    public int Version;
    public List<TranscriptSegment> Segments=new List<TranscriptSegment>();
    public List<TranscriptCorrection> Corrections=new List<TranscriptCorrection>();
}
sealed class TranscriptCorrection {
    public string SegmentId,Original,Corrected,When=DateTimeOffset.Now.ToString("o"),EntryId,Reason,Actor;
}
sealed class DictionaryEntry {
    public string Id=Guid.NewGuid().ToString("N"),Term,Alias,Project,Kind="Terminology";
    public bool Authorized;
    public override string ToString(){return Alias+" → "+Term+(Authorized?" · authorized":" · suggestion");}
}
sealed class MeetingEvidence {
    public string SegmentId,Quote,SourceType="Transcript";
    public double Start,End;
    public override string ToString(){return SourceType+" · "+SegmentId+" @"+TranscriptSegment.Time(Start);}
}
sealed class MeetingFact {
    public string Id,Category,Description,Status,Owner,Deadline,Review="Needs review",SemanticCheck;
    public List<MeetingEvidence> Evidence=new List<MeetingEvidence>();
    public List<string> Flags=new List<string>();
    public override string ToString(){return Review+" · "+Category+" · "+Description;}
}
sealed class MeetingReport {
    public string TranscriptHash;
    public string JobId,Language,DocumentType,Title,Created=DateTimeOffset.Now.ToString("o"),State="Draft",Text,ApprovalHash,ApprovedAt;
    public int Version,TranscriptVersion;
    public List<MeetingFact> Facts=new List<MeetingFact>();
}
sealed class OcrEvidence {
    public string Id,Text,Frame,Hash;public double Seconds;
}
sealed class MeetingMetadata {
    public string Title,Client,Project,Task,PickKey,CalendarKey,CalendarStart,CalendarEnd,Organizer,Notes;
    public List<string> Invitees=new List<string>(),ConfirmedParticipants=new List<string>();
}
sealed partial class RecordingItem {
    public string ArtifactsFolder,SystemTrack,MicrophoneTrack;
    public bool Imported;
    public MeetingMetadata Meeting=new MeetingMetadata();
}
static class MeetingFiles {
    internal static void EnableLongPaths(){AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling",false);AppContext.SetSwitch("Switch.System.IO.BlockLongPaths",false);}
    [StructLayout(LayoutKind.Sequential)]struct AttributeTag {public uint Attributes,Tag;}
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern SafeFileHandle CreateFile(string file,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetFileInformationByHandleEx(SafeFileHandle file,int info,out AttributeTag tag,uint size);
    static void CheckFolderLinks(string folder){
        if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0){using(var handle=CreateFile(folder,0x80,7,IntPtr.Zero,3,0x02200000,IntPtr.Zero)){AttributeTag tag;if(handle.IsInvalid||!GetFileInformationByHandleEx(handle,9,out tag,8))throw new IOException("Cannot verify folder ownership.");if((tag.Tag&0x20000000)!=0)throw new Problem("Remove symbolic links/junctions before deleting generated artifacts.");}}
        foreach(var directory in Directory.GetDirectories(folder))CheckFolderLinks(directory);
    }
    internal static void DeleteOwnedFolder(string folder,string expectedName){
        string full=Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);if(Path.GetFileName(full)!=expectedName||Path.GetPathRoot(full).TrimEnd(Path.DirectorySeparatorChar)==full)throw new Problem("The folder does not match its generated artifact ID.");
        if(!Directory.Exists(full))return;CheckFolderLinks(full);Directory.Delete(full,true);
    }
    internal static System.Web.Script.Serialization.JavaScriptSerializer Json {get{return new System.Web.Script.Serialization.JavaScriptSerializer{MaxJsonLength=32000000};}}
    internal static readonly UTF8Encoding Utf8=new UTF8Encoding(false);
    internal static string Folder(RecordingItem item){
        if(!String.IsNullOrEmpty(item.ArtifactsFolder))return item.ArtifactsFolder;
        return Path.Combine(Path.GetDirectoryName(item.File),"Meeting-"+item.Id);
    }
    internal static string Inside(string folder,string name){
        string root=Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        string path=Path.GetFullPath(Path.Combine(root,name));
        if(!path.StartsWith(root,StringComparison.OrdinalIgnoreCase))throw new Problem("The artifact path is outside the meeting folder.");return path;
    }
    internal static void Write<T>(string path,T value,bool immutable=false){
        Directory.CreateDirectory(Path.GetDirectoryName(path));string tmp=Path.Combine(Path.GetDirectoryName(path),".write-"+Guid.NewGuid().ToString("N").Substring(0,12));
        try{
            using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                var bytes=Utf8.GetBytes(MeetingFiles.Json.Serialize(value));stream.Write(bytes,0,bytes.Length);stream.Flush(true);
            }
            if(immutable || !File.Exists(path))File.Move(tmp,path);else File.Replace(tmp,path,null);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal static T Read<T>(string path){return MeetingFiles.Json.Deserialize<T>(File.ReadAllText(path,Utf8));}
    internal static string Hash(string path){using(var sha=SHA256.Create())using(var stream=File.OpenRead(path))return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();}
    internal static string HashText(string text){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Utf8.GetBytes(text??""))).Replace("-","").ToLowerInvariant();}
    internal static TranscriptDocument Raw(MeetingJob job){return Read<TranscriptDocument>(Inside(job.Folder,"transcript_raw.json"));}
    internal static string CorrectedPath(MeetingJob job,int version){return Inside(job.Folder,"transcript_corrected-v"+version.ToString("D4")+".json");}
    internal static string ReportPath(MeetingJob job,int version){return Inside(job.Folder,"report-v"+version.ToString("D4")+".json");}
    internal static TranscriptDocument Corrected(MeetingJob job){return Read<TranscriptDocument>(CorrectedPath(job,job.TranscriptVersion));}
    internal static MeetingReport Report(MeetingJob job){return Read<MeetingReport>(ReportPath(job,job.ReportVersion));}
    internal static TranscriptDocument NewCorrection(MeetingJob job,TranscriptDocument document){
        var copy=MeetingFiles.Json.Deserialize<TranscriptDocument>(MeetingFiles.Json.Serialize(document));copy.Version=job.TranscriptVersion+1;while(File.Exists(CorrectedPath(job,copy.Version)))copy.Version++;copy.Created=DateTimeOffset.Now.ToString("o");
        Write(CorrectedPath(job,copy.Version),copy,true);job.TranscriptVersion=copy.Version;return copy;
    }
    internal static int NextReportVersion(MeetingJob job){int version=job.ReportVersion+1;while(File.Exists(ReportPath(job,version)))version++;return version;}
    internal static string ApprovalDigest(MeetingReport report){return HashText(Json.Serialize(new{report.Text,report.Language,report.DocumentType,report.Title,report.TranscriptHash,report.TranscriptVersion,report.Facts}));}
    internal static bool Approved(MeetingReport report){return report.State=="Approved" && report.ApprovalHash==ApprovalDigest(report);}
}
sealed class LocalHardware {
    public string Cpu="Unknown CPU",Gpu="Unknown",Instructions="Not reported";
    public int Logical=Environment.ProcessorCount,Cores;
    public ulong TotalRam,AvailableRam;public long FreeDisk;
    [StructLayout(LayoutKind.Sequential)] struct MemoryStatus {public uint Length,Load;public ulong TotalPhys,AvailPhys,TotalPageFile,AvailPageFile,TotalVirtual,AvailVirtual,AvailExtended;}
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("kernel32.dll")]static extern bool IsProcessorFeaturePresent(uint feature);
    internal static LocalHardware Read(string folder){
        var result=new LocalHardware();var memory=new MemoryStatus{Length=(uint)Marshal.SizeOf(typeof(MemoryStatus))};
        if(GlobalMemoryStatusEx(ref memory)){result.TotalRam=memory.TotalPhys;result.AvailableRam=memory.AvailPhys;}
        result.Instructions=(IsProcessorFeaturePresent(39)?"AVX ":"")+(IsProcessorFeaturePresent(40)?"AVX2":"");
        try{using(var key=Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))result.Cpu=Convert.ToString(key.GetValue("ProcessorNameString"));}catch{}
        try{using(var q=new ManagementObjectSearcher("SELECT NumberOfCores FROM Win32_Processor"))foreach(ManagementObject row in q.Get())result.Cores+=Convert.ToInt32(row["NumberOfCores"]);}catch{}
        try{using(var q=new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController")){var names=new List<string>();foreach(ManagementObject row in q.Get())names.Add(Convert.ToString(row["Name"]));result.Gpu=String.Join("; ",names);}}catch{}
        try{result.FreeDisk=new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))).AvailableFreeSpace;}catch{}
        return result;
    }
    internal static void GuardMemory(InstalledModel model,int context){
        if(model==null||!File.Exists(model.Path))throw new Problem("Install or import the selected local model first.");
        var current=new LocalHardware();var memory=new MemoryStatus{Length=(uint)Marshal.SizeOf(typeof(MemoryStatus))};if(GlobalMemoryStatusEx(ref memory))current.AvailableRam=memory.AvailPhys;
        long reserve=768L*1024*1024,estimated=checked((model.Bytes+model.ProjectorBytes)*2+Math.Max(1024,context)*98304L);
        if(current.AvailableRam>0 && (long)current.AvailableRam<estimated+reserve)throw new Problem("Not enough available RAM for this model/context. Select a smaller model or context, or close other applications.");
    }
    public override string ToString(){return Cpu+" · "+Cores+" cores / "+Logical+" threads · "+(AvailableRam/1073741824.0).ToString("0.0")+" GB RAM free\n"+Gpu+" · "+Instructions;}
}
sealed class LocalProcessResult {public string Output,Error;public long PeakBytes;public double Seconds,CpuSeconds,PeakCpuPercent;}
static class LocalProcess {
    internal static async Task<LocalProcessResult> Run(string executable,IEnumerable<string> arguments,CancellationToken token,bool lowPriority=true,string workingDirectory=null){
        if(!File.Exists(executable)||!Path.IsPathRooted(executable))throw new Problem("Select an existing local runtime executable.");
        var info=RecordingProfile.ProcessInfo(executable,arguments);if(workingDirectory!=null)info.WorkingDirectory=workingDirectory;
        info.StandardOutputEncoding=Encoding.UTF8;info.StandardErrorEncoding=Encoding.UTF8;
        foreach(var key in info.EnvironmentVariables.Keys.Cast<string>().Where(k=>k.StartsWith("LLAMA_",StringComparison.OrdinalIgnoreCase)||k.StartsWith("GGML_",StringComparison.OrdinalIgnoreCase)).ToList())info.EnvironmentVariables.Remove(key);
        info.EnvironmentVariables["HF_HUB_OFFLINE"]="1";info.EnvironmentVariables["TRANSFORMERS_OFFLINE"]="1";info.EnvironmentVariables["DO_NOT_TRACK"]="1";
        var watch=Stopwatch.StartNew();
        using(var child=Process.Start(info)){
            try{if(lowPriority)child.PriorityClass=ProcessPriorityClass.BelowNormal;}catch{}
            var stdout=child.StandardOutput.ReadToEndAsync();var stderr=child.StandardError.ReadToEndAsync();long peak=0;double cpu=0,peakCpu=0,lastTime=0,lastCpu=0;
            try{using(token.Register(()=>{try{if(!child.HasExited)child.Kill();}catch{}})){
                    await Task.Run(()=>{while(!child.WaitForExit(150)){try{child.Refresh();peak=Math.Max(peak,child.PeakWorkingSet64);cpu=child.TotalProcessorTime.TotalSeconds;double now=watch.Elapsed.TotalSeconds;peakCpu=Math.Max(peakCpu,(cpu-lastCpu)/Math.Max(.001,now-lastTime)/Environment.ProcessorCount*100);lastTime=now;lastCpu=cpu;}catch{}}try{cpu=child.TotalProcessorTime.TotalSeconds;}catch{}});
                    string output=await stdout,error=await stderr;token.ThrowIfCancellationRequested();
                    if(child.ExitCode!=0)throw new Problem("The local runtime failed (exit "+child.ExitCode+"). Check runtime/model compatibility and available RAM. No cloud fallback was used.");
                    return new LocalProcessResult{Output=output,Error=error,PeakBytes=peak,Seconds=watch.Elapsed.TotalSeconds,CpuSeconds=cpu,PeakCpuPercent=peakCpu};
            }}finally{try{if(!child.HasExited)child.Kill();child.WaitForExit();}catch{} }
        }
    }
}
