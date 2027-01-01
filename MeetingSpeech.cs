using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

interface IMeetingAsr {
    Task<List<TranscriptSegment>> Transcribe(PreparedSpeech speech,InstalledModel model,MeetingSettings settings,string context,CancellationToken token,Action<LocalProcessResult> resources);
}
sealed class MeetingAsr:IMeetingAsr {
    public Task<List<TranscriptSegment>> Transcribe(PreparedSpeech speech,InstalledModel model,MeetingSettings settings,string context,CancellationToken token,Action<LocalProcessResult> resources){
        IMeetingAsr backend=model.Backend=="whisper.cpp"?(IMeetingAsr)new WhisperAsr():model.Backend=="fihria-mtmd"?new FihriaAsr():null;
        if(backend==null)throw new Problem("This ASR architecture is not supported by an installed local adapter.");return backend.Transcribe(speech,model,settings,context,token,resources);
    }
}
sealed class FihriaAsr:IMeetingAsr {
    public async Task<List<TranscriptSegment>> Transcribe(PreparedSpeech speech,InstalledModel model,MeetingSettings settings,string context,CancellationToken token,Action<LocalProcessResult> resources){
        if(!String.IsNullOrEmpty(speech.LanguageOverride)&&speech.LanguageOverride!="auto")throw new Problem("fihrIA uses automatic language detection. Use auto; forced-language reprocessing is available with Whisper.");
        if(String.IsNullOrEmpty(model.ProjectorPath)||!File.Exists(model.ProjectorPath))throw new Problem("Install/select the matching fihrIA projector before processing.");
        string runtime=Path.Combine(Path.GetDirectoryName(MeetingModels.Runtime(settings,false)),"llama-mtmd-cli.exe");
        // Qwen3-ASR needs an audio-only turn, a single-space prompt, its matching BF16 projector and the model chat template.
        var result=await LocalProcess.Run(runtime,new[]{"-m",model.Path,"--mmproj",model.ProjectorPath,"--audio",speech.Wave,"-p"," ","--jinja","-c","8192","-n","512","--temp","0","-t",Math.Max(1,settings.Threads).ToString(),"-ngl","0","--no-mmproj-offload","--no-warmup"},token,settings.LowPriority);resources(result);
        File.WriteAllText(speech.Json,MeetingFiles.Json.Serialize(new{Backend="fihria-mtmd",Output=result.Output}),MeetingFiles.Utf8);return Parse(result.Output,speech,settings);
    }
    internal static List<TranscriptSegment> Parse(string output,PreparedSpeech speech,MeetingSettings settings){
        var match=Regex.Match(output,@"language\s+(Darija|Arabic|French|English|[A-Za-z]+)\s*(?:<asr_text>)?\s*(.*)",RegexOptions.Singleline|RegexOptions.IgnoreCase);if(!match.Success)throw new Problem("Unsupported fihrIA output. Use the pinned llama.cpp runtime and matching projector.");
        string language=match.Groups[1].Value.ToLowerInvariant(),text=match.Groups[2].Value;int end=text.IndexOf("[end of text]",StringComparison.Ordinal);if(end>=0)text=text.Substring(0,end);text=Regex.Replace(text,@"<\|[^>]+\|>|<asr_text>","").Trim();
        if(text.Length==0)return new List<TranscriptSegment>();string code=language=="darija"?"ary":language=="arabic"?"ar":language=="french"?"fr":language=="english"?"en":"unknown";
        var segment=new TranscriptSegment{Id=speech.Id+"-1",Start=speech.Start,End=speech.End,Source=speech.Source,OriginalText=text,Text=text,Language=code,BackendLanguage=language,DialectEstimate=language=="darija"?"Darija (model estimate, unverified)":null};TranscriptChecks.Flag(segment,speech,settings);segment.Flags.Add("Experimental fihrIA adapter; chunk timestamps only, no token/language confidence. Accuracy not benchmarked.");return new List<TranscriptSegment>{segment};
    }
}
sealed class WhisperAsr:IMeetingAsr {
    public async Task<List<TranscriptSegment>> Transcribe(PreparedSpeech speech,InstalledModel model,MeetingSettings settings,string context,CancellationToken token,Action<LocalProcessResult> resources){
        if(model.Backend!="whisper.cpp")throw new Problem("This model requires its own ASR backend. GGUF ASR models cannot be loaded as Whisper models.");
        string prefix=Path.ChangeExtension(speech.Json,null);
        var args=new List<string>{"-m",model.Path,"-f",speech.Wave,"-l",String.IsNullOrEmpty(speech.LanguageOverride)?"auto":speech.LanguageOverride,"-t",Math.Max(1,settings.Threads).ToString(),"-ng","-ojf","-of",prefix,"-np","-bs","1","-bo","1","-mc","128"};
        if(!String.IsNullOrWhiteSpace(context))args.AddRange(new[]{"--prompt",context.Substring(Math.Max(0,context.Length-400))});
        var result=await LocalProcess.Run(MeetingModels.Runtime(settings,true),args,token,settings.LowPriority);resources(result);
        if(!File.Exists(speech.Json))throw new Problem("Whisper did not produce its JSON transcript. Check the selected runtime version.");
        return Parse(File.ReadAllText(speech.Json,Encoding.UTF8),speech,settings);
    }
    internal static List<TranscriptSegment> Parse(string json,PreparedSpeech speech,MeetingSettings settings){
        var root=MeetingFiles.Json.DeserializeObject(json) as Dictionary<string,object>;
        if(root==null||!root.ContainsKey("transcription"))throw new Problem("Unsupported Whisper JSON output.");
        string language="unknown";object value;
        var result=root.ContainsKey("result")?root["result"] as Dictionary<string,object>:null;
        if(result!=null && result.TryGetValue("language",out value))language=Convert.ToString(value);
        var segments=new List<TranscriptSegment>();var rows=root["transcription"] as object[];
        if(rows==null)throw new Problem("Unsupported Whisper transcript segments.");int index=0;
        foreach(var row in rows.OfType<Dictionary<string,object>>()){
            string text=Convert.ToString(row.ContainsKey("text")?row["text"]:null).Trim();if(text.Length==0)continue;
            var offsets=row.ContainsKey("offsets")?row["offsets"] as Dictionary<string,object>:null;
            double start=speech.Start,end=speech.End;
            if(offsets!=null){start+=Convert.ToDouble(offsets["from"],CultureInfo.InvariantCulture)/1000;end=speech.Start+Convert.ToDouble(offsets["to"],CultureInfo.InvariantCulture)/1000;}
            var segment=new TranscriptSegment{Id=speech.Id+"-"+(++index),Source=speech.Source,Start=Math.Max(speech.Start,start),End=Math.Min(speech.End,Math.Max(start,end)),OriginalText=text,Text=text,Language=language,BackendLanguage=language};
            var tokens=row.ContainsKey("tokens")?row["tokens"] as object[]:null;
            if(tokens!=null){var scores=tokens.OfType<Dictionary<string,object>>().Where(t=>t.ContainsKey("p")&&(!t.ContainsKey("text")||!Convert.ToString(t["text"]).StartsWith("[_"))).Select(t=>Convert.ToDouble(t["p"],CultureInfo.InvariantCulture)).ToList();if(scores.Count>0)segment.TokenScore=scores.Average();}
            TranscriptChecks.Flag(segment,speech,settings);segments.Add(segment);
        }
        return segments;
    }
}
static class SpeechPreparation {
    internal const int Rate=16000;
    internal static async Task<List<PreparedSpeech>> Prepare(RecordingItem recording,MeetingJob job,MeetingSettings settings,string encoder,CancellationToken token,Action<string> stage){
        var sources=new List<KeyValuePair<string,string>>();
        if(!String.IsNullOrEmpty(recording.SystemTrack)&&File.Exists(recording.SystemTrack))sources.Add(new KeyValuePair<string,string>("System audio (may contain several speakers)",recording.SystemTrack));
        if(!String.IsNullOrEmpty(recording.MicrophoneTrack)&&File.Exists(recording.MicrophoneTrack))sources.Add(new KeyValuePair<string,string>("Microphone",recording.MicrophoneTrack));
        if(sources.Count==0)sources.Add(new KeyValuePair<string,string>("Mixed or imported audio (speakers unassigned)",recording.File));
        string folder=MeetingFiles.Inside(job.Folder,"work");Directory.CreateDirectory(folder);var all=new List<PreparedSpeech>();int number=0;
        foreach(var source in sources){
            token.ThrowIfCancellationRequested();stage("Preparing "+source.Key);
            string pcm=Path.Combine(folder,"source-"+(++number)+".wav");
            await LocalProcess.Run(encoder,new[]{"-hide_banner","-loglevel","error","-nostdin","-y","-i",source.Value,"-vn","-ac","1","-ar","16000","-c:a","pcm_s16le","-rf64","auto",pcm},token);
            all.AddRange(await Task.Run(()=>Chunk(pcm,source.Key,"s"+number,folder,settings,token),token));
        }
        return all;
    }
    internal static List<PreparedSpeech> Chunk(string pcm,string source,string id,string folder,MeetingSettings settings,CancellationToken token){
        var chunks=new List<PreparedSpeech>();
        using(var wave=new Pcm16Reader(pcm)){
            if(wave.Rate!=Rate)throw new Problem("Speech preparation requires 16 kHz mono PCM.");
            int maximum=Rate*Math.Max(5,Math.Min(28,settings.SegmentSeconds)),overlap=(int)(Rate*.4);long offset=0;int number=0;
            while(offset<wave.Samples){
                token.ThrowIfCancellationRequested();short[] data=wave.Read(offset,(int)Math.Min(maximum,wave.Samples-offset));
                int cut=data.Length;
                if(offset+data.Length<wave.Samples){
                    // Prefer a quiet boundary near the end; fixed upper bound prevents runaway RAM/context use.
                    double quiet=Double.MaxValue;for(int at=Math.Max(Rate*3,data.Length-Rate*4);at+Rate/10<=data.Length;at+=Rate/10){double e=Energy(data,at,Rate/10);if(e<quiet){quiet=e;cut=at+Rate/20;}}
                }
                double db=Db(Energy(data,0,cut));int voiced=0,total=0;
                for(int at=0;at+Rate/10<=cut;at+=Rate/10){total++;if(Db(Energy(data,at,Rate/10))>=settings.SilenceDb)voiced++;}
                bool speech=voiced>=2;string chunkId=id+"c"+(++number).ToString("D5"),path=Path.Combine(folder,chunkId+".wav");Write(path,data,cut);
                chunks.Add(new PreparedSpeech{Id=chunkId,Source=source,Wave=path,Json=Path.Combine(folder,chunkId+".json"),Start=offset/(double)Rate,End=(offset+cut)/(double)Rate,Energy=db,HasSpeech=speech});
                if(offset+cut>=wave.Samples)break;offset+=Math.Max(Rate,cut-overlap);
            }
        }
        return chunks;
    }
    internal static double Energy(short[] data,int offset,int count){double sum=0;for(int i=offset;i<offset+count;i++){double sample=data[i]/32768.0;sum+=sample*sample;}return count==0?0:Math.Sqrt(sum/count);}
    internal static double Db(double rms){return rms<=0?-120:20*Math.Log10(rms);}
    internal static void Write(string path,short[] data,int count){
        using(var stream=new FileStream(path,FileMode.Create,FileAccess.Write))using(var writer=new BinaryWriter(stream)){
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));writer.Write(36+count*2);writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));writer.Write(16);writer.Write((short)1);writer.Write((short)1);writer.Write(Rate);writer.Write(Rate*2);writer.Write((short)2);writer.Write((short)16);writer.Write(Encoding.ASCII.GetBytes("data"));writer.Write(count*2);foreach(short sample in data.Take(count))writer.Write(sample);
        }
    }
}
sealed class Pcm16Reader:IDisposable {
    readonly FileStream stream;readonly BinaryReader reader;readonly long start;public readonly long Samples;public readonly int Rate;
    public Pcm16Reader(string path){
        stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);reader=new BinaryReader(stream);
        try{
            string type=Encoding.ASCII.GetString(reader.ReadBytes(4));reader.ReadUInt32();if((type!="RIFF"&&type!="RF64")||Encoding.ASCII.GetString(reader.ReadBytes(4))!="WAVE")throw new Problem("Expected a PCM WAV file.");
            long rfSize=0;bool format=false;
            while(stream.Position+8<=stream.Length){string chunk=Encoding.ASCII.GetString(reader.ReadBytes(4));long size=reader.ReadUInt32(),next=stream.Position+size+(size%2);
                if(chunk=="ds64"&&size>=28){reader.ReadInt64();rfSize=reader.ReadInt64();}
                if(chunk=="fmt "){int tag=reader.ReadUInt16(),channels=reader.ReadUInt16();Rate=reader.ReadInt32();reader.ReadInt32();reader.ReadUInt16();int bits=reader.ReadUInt16();if(tag!=1||channels!=1||bits!=16)throw new Problem("Expected mono 16-bit PCM.");format=true;}
                if(chunk=="data"){if(!format)throw new Problem("Missing PCM format.");start=stream.Position;long bytes=size==UInt32.MaxValue?rfSize:size;Samples=Math.Max(0,Math.Min(bytes,stream.Length-start)/2);return;}
                if(next<stream.Position||next>stream.Length)throw new Problem("Invalid WAV chunk.");stream.Position=next;
            }
            throw new Problem("Missing WAV samples.");
        }catch{reader.Dispose();throw;}
    }
    public short[] Read(long at,int count){stream.Position=start+at*2;byte[] bytes=reader.ReadBytes(count*2);var samples=new short[bytes.Length/2];Buffer.BlockCopy(bytes,0,samples,0,samples.Length*2);return samples;}
    public void Dispose(){reader.Dispose();}
}
static class TranscriptChecks {
    internal static void Flag(TranscriptSegment segment,PreparedSpeech speech,MeetingSettings settings){
        string text=segment.Text??"";double duration=Math.Max(.1,segment.End-segment.Start);
        if(!speech.HasSpeech)segment.Flags.Add("Text on low-energy audio: possible hallucination or quiet speech; listen.");
        if(segment.TokenScore.HasValue&&segment.TokenScore<settings.MinimumTokenScore)segment.Flags.Add("Low decoder token score (uncalibrated).");
        if(text.Length/duration>32)segment.Flags.Add("Abnormally dense text for segment duration.");
        if(Regex.IsMatch(text,@"(?i)\b(.{8,80}?)\s*\1\s*\1"))segment.Flags.Add("Repeated phrase: possible decoding loop.");
        if(Regex.IsMatch(text,@"(?i)\[.*(?:inaudible|unrecognized|silence).*\]|thank you for watching|merci d'avoir regardé|sous.titrage"))segment.Flags.Add("Possible non-speech or hallucinated stock phrase.");
        if(Regex.IsMatch(text,@"[\u0600-\u06ff]")){
            segment.Flags.Add("Arabic script: Arabic/Darija distinction requires review.");if(segment.DialectEstimate==null)segment.DialectEstimate="Unverified; may be Arabic or Moroccan Darija";
            if(languageLatin(text))segment.Flags.Add("Possible code switching within segment; language detection is approximate.");
        }
        if(!new[]{"fr","en","ar","ary"}.Contains(segment.Language))segment.Flags.Add("Language outside French/English/Arabic/Darija or unknown; verify.");
        if(text.Contains("�")||text.Contains("[UNK]"))segment.Flags.Add("Unrecognized characters or tokens.");
        segment.Review=segment.Flags.Count==0?"Unreviewed":"Needs review";
    }
    static bool languageLatin(string text){return Regex.Matches(text,@"\b[A-Za-z]{3,}\b").Count>=2;}
    internal static List<TranscriptSegment> Merge(IEnumerable<TranscriptSegment> segments){
        var output=new List<TranscriptSegment>();
        foreach(var segment in segments.OrderBy(s=>s.Start).ThenBy(s=>s.Source)){
            var last=output.LastOrDefault(s=>s.Source==segment.Source);
            if(last!=null && segment.Start<last.End && Math.Abs(segment.Start-last.Start)<=.4&&Math.Abs(segment.End-last.End)<=.4&&Normalize(last.Text)==Normalize(segment.Text))continue;
            if(last!=null && segment.Start<last.End && segment.End>last.End)segment.Flags.Add("Overlap boundary: check for repeated words.");
            output.Add(segment);
        }return output;
    }
    static string Normalize(string text){return Regex.Replace((text??"").ToLowerInvariant(),@"\W+","");}
}
static class MeetingDictionary {
    internal static readonly string[] Defaults={"BeyondTrust","Password Safe","Active Directory","Entra ID","Microsoft 365","Azure","AWS","VMware","Citrix","Fortinet","Palo Alto","Check Point","CyberArk","SailPoint","ServiceNow","ClickUp","Harvest","Kerberos","LDAP","LDAPS","SAML","OAuth","OIDC","MFA","RDP","SSH","TLS","DNS","DHCP","TCP","UDP","HTTP","HTTPS","VPN","VLAN","SIEM","EDR","PAM","PKI","RADIUS","NTP","SQL","PowerShell","Kubernetes","Docker","Ansible","Terraform"};
    internal static bool Critical(string value){return Regex.IsMatch(value??"",@"\d|[/\\:=<>@]|\b(?:port|version|password|secret|token|sudo|cmd|powershell|ipv4|ipv6)\b",RegexOptions.IgnoreCase);}
    internal static void Correct(TranscriptDocument doc,IEnumerable<DictionaryEntry> entries,string project){
        foreach(var segment in doc.Segments)foreach(var entry in entries.Where(e=>!String.IsNullOrWhiteSpace(e.Alias)&&!String.IsNullOrWhiteSpace(e.Term)&&(String.IsNullOrEmpty(e.Project)||e.Project==project))){
            if(String.Equals(entry.Alias,entry.Term,StringComparison.OrdinalIgnoreCase))continue;
            string pattern=@"(?<![\p{L}\p{N}])"+Regex.Escape(entry.Alias)+@"(?![\p{L}\p{N}])";
            if(!Regex.IsMatch(segment.Text,pattern,RegexOptions.IgnoreCase))continue;
            if(!entry.Authorized||Critical(entry.Alias)||Critical(entry.Term)){segment.Flags.Add("Dictionary suggestion: "+entry.Alias+" → "+entry.Term+" (manual confirmation required).");continue;}
            string before=segment.Text;segment.Text=Regex.Replace(before,pattern,m=>entry.Term,RegexOptions.IgnoreCase);
            if(before!=segment.Text)doc.Corrections.Add(new TranscriptCorrection{SegmentId=segment.Id,Original=before,Corrected=segment.Text,EntryId=entry.Id,Actor="Authorized dictionary",Reason="Project terminology"});
        }
    }
}
