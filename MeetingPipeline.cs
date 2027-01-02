using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

sealed class MeetingPipeline {
    readonly IMeetingAsr asr;readonly IMeetingWriter writer;
    internal static readonly SemaphoreSlim OneJob=new SemaphoreSlim(1,1);
    internal MeetingPipeline(IMeetingAsr speech=null,IMeetingWriter reports=null){asr=speech??new MeetingAsr();writer=reports??new LlamaMeetingWriter();}
    internal static string InputHash(RecordingItem item){return MeetingFiles.HashText(String.Join("|",new[]{item.File,item.SystemTrack,item.MicrophoneTrack}.Where(p=>!String.IsNullOrEmpty(p)&&File.Exists(p)).Select(p=>MeetingFiles.Hash(p))));}
    internal static void Checkpoint(MeetingJob job){MeetingFiles.Write(MeetingFiles.Inside(job.Folder,"checkpoint.json"),job);}
    internal async Task Run(RecordingItem item,MeetingJob job,MeetingSettings settings,InstalledModel speechModel,InstalledModel reportModel,List<DictionaryEntry> dictionary,string encoder,CancellationToken token,Action changed){
        await OneJob.WaitAsync(token);var watch=Stopwatch.StartNew();double prior=job.ElapsedSeconds;
        Action save=()=>{job.ElapsedSeconds=prior+watch.Elapsed.TotalSeconds;Checkpoint(job);changed();};
        Action<string> stage=text=>{job.Stage=text;save();};
        Action<LocalProcessResult> resources=result=>{job.PeakProcessBytes=Math.Max(job.PeakProcessBytes,result.PeakBytes);job.PeakRamMb=job.PeakProcessBytes/1048576.0;job.CpuSeconds+=result.CpuSeconds;job.PeakCpuPercent=Math.Max(job.PeakCpuPercent,result.PeakCpuPercent);};
        ReportSession session=null;
        try{
            job.State="Processing";job.Error=null;Directory.CreateDirectory(job.Folder);stage("Validating local inputs and resources");
            string inputHash=await Task.Run(()=>InputHash(item),token);
            if(job.InputHash!=null&&job.InputHash!=inputHash)throw new Problem("The recording or a source sidecar changed. Create a new processing job instead of resuming this one.");job.InputHash=inputHash;
            bool transcriptReady=job.TranscriptVersion>0&&File.Exists(MeetingFiles.Inside(job.Folder,"transcript_raw.json"))&&File.Exists(MeetingFiles.CorrectedPath(job,job.TranscriptVersion));
            if(!transcriptReady){
            string modelHash=speechModel.Hash+(speechModel.ProjectorHash??"");if(job.ModelHash!=null&&job.ModelHash!=modelHash)throw new Problem("The ASR model/projector changed. Create a new job to keep transcript provenance consistent.");job.ModelHash=modelHash;
            await MeetingModels.Verify(speechModel,token);
            string provenance=MeetingFiles.Inside(job.Folder,"provenance.json");if(!File.Exists(provenance))MeetingFiles.Write(provenance,new{InputHash=job.InputHash,AsrModel=speechModel.Id,speechModel.Hash,speechModel.Revision,speechModel.License,speechModel.ProjectorHash,Settings=settings,Created=DateTimeOffset.Now.ToString("o")},true);
            long needed=(long)Math.Max(1,item.Seconds)*SpeechPreparation.Rate*4+256L*1024*1024;
            if(new DriveInfo(Path.GetPathRoot(job.Folder)).AvailableFreeSpace<needed)throw new Problem("Not enough free disk space for local audio preparation.");
            if(job.Speech.Count==0){job.Speech=await SpeechPreparation.Prepare(item,job,settings,encoder,token,stage);save();}
            job.TotalUnits=Math.Max(1,job.Speech.Count);
            foreach(var chunk in job.Speech)
                if(chunk.Done&&!File.Exists(MeetingFiles.Inside(job.Folder,"work/"+chunk.Id+"-segments.json")))chunk.Done=false;
            var pendingSpeech=job.Speech.Where(c=>!c.Done).ToList();
            Action<PreparedSpeech,List<TranscriptSegment>> saveChunk=(chunk,segments)=>{
                MeetingFiles.Write(MeetingFiles.Inside(job.Folder,"work/"+chunk.Id+"-segments.json"),segments);
                chunk.Done=true;job.CompletedUnits=job.Speech.Count(c=>c.Done);job.Progress=.1+.5*job.CompletedUnits/job.TotalUnits;
                job.EstimatedRemainingSeconds=watch.Elapsed.TotalSeconds/Math.Max(1,job.CompletedUnits)*(job.TotalUnits-job.CompletedUnits);
                stage("Transcribed "+job.CompletedUnits+" / "+job.Speech.Count);
            };
            if(asr is MeetingAsr&&speechModel.Backend=="whisper.cpp"&&pendingSpeech.Count>1)
                await MeetingSpeechBatch.Run(pendingSpeech,speechModel,settings,stage,saveChunk,resources,token);
            else foreach(var chunk in pendingSpeech){
                token.ThrowIfCancellationRequested();stage("Transcribing "+TranscriptSegment.Time(chunk.Start));
                saveChunk(chunk,chunk.HasSpeech?await asr.Transcribe(chunk,speechModel,settings,"",token,resources):new List<TranscriptSegment>());
            }
            if(!File.Exists(MeetingFiles.Inside(job.Folder,"audio_regions.json")))MeetingFiles.Write(MeetingFiles.Inside(job.Folder,"audio_regions.json"),job.Speech.Select(c=>new{c.Id,c.Source,c.Start,c.End,c.Energy,c.HasSpeech}).ToArray(),true);
            // Each ASR invocation has exited and been disposed before any LLM invocation is started.
            stage("Assembling immutable raw transcript");
            string rawPath=MeetingFiles.Inside(job.Folder,"transcript_raw.json");TranscriptDocument raw;
            if(File.Exists(rawPath))raw=MeetingFiles.Raw(job);else{
                raw=new TranscriptDocument{JobId=job.Id,Version=0};raw.Segments=job.Speech.SelectMany(c=>MeetingFiles.Read<List<TranscriptSegment>>(MeetingFiles.Inside(job.Folder,"work/"+c.Id+"-segments.json"))).OrderBy(s=>s.Start).ThenBy(s=>s.Source).ToList();
                MeetingFiles.Write(rawPath,raw,true);
            }
            if(job.TranscriptVersion==0){
                var corrected=MeetingFiles.Read<TranscriptDocument>(rawPath);corrected.RawHash=MeetingFiles.Hash(rawPath);
                var merged=TranscriptChecks.Merge(corrected.Segments);foreach(var duplicate in corrected.Segments.Where(s=>!merged.Contains(s)))corrected.Corrections.Add(new TranscriptCorrection{SegmentId=duplicate.Id,Original=duplicate.Text,Corrected="",Reason="Exact duplicate on overlapping timestamps; original retained in raw transcript",Actor="Overlap rule"});corrected.Segments=merged;
                MeetingDictionary.Correct(corrected,dictionary,item.Meeting==null?null:item.Meeting.Project);MeetingFiles.NewCorrection(job,corrected);save();
            }
            }
            var transcript=MeetingFiles.Corrected(job);
            if(transcript.RawHash!=MeetingFiles.Hash(MeetingFiles.Inside(job.Folder,"transcript_raw.json")))throw new Problem("The raw transcript changed outside the app. Restore the immutable original or create a new job.");
            if(job.AsrOnly){job.State="Completed";job.Stage="Transcript ready for review";job.Progress=1;job.Finished=DateTimeOffset.Now.ToString("o");save();return;}
            var ocr=new List<OcrEvidence>();
            if(job.EnableOcr&&item.Mode==RecordingMode.ScreenAndAudio){
                stage("Reading optional local OCR");string ocrPath=MeetingFiles.Inside(job.Folder,"ocr.json");
                ocr=File.Exists(ocrPath)?MeetingFiles.Read<List<OcrEvidence>>(ocrPath):await LocalOcr.Read(item,job,settings,encoder,token);
                if(!File.Exists(ocrPath))MeetingFiles.Write(ocrPath,ocr,true);
            }
            if(reportModel==null)throw new Problem("Install the selected local report model, or choose Transcribe only.");
            await MeetingModels.Verify(reportModel,token);
            string instructions=MeetingIntelligence.ExtractionInstruction(job.OutputLanguage);var chunks=MeetingIntelligence.Chunks(transcript,ocr,MeetingIntelligence.DataBudget(settings,instructions)).ToList();
            var facts=new List<MeetingFact>();int part=0;
            string analysisFolder=MeetingFiles.Inside(job.Folder,"analysis-t"+job.TranscriptVersion+"-"+reportModel.Hash.Substring(0,12)+"-"+job.OutputLanguage);Directory.CreateDirectory(analysisFolder);
            bool attemptedSession=false;
            Func<Task<ReportSession>> open=async ()=>{
                if(!attemptedSession&&writer is LlamaMeetingWriter&&reportModel.Backend=="llama.cpp"){
                    attemptedSession=true;
                    session=await ReportSession.Open(reportModel,settings,chunks.Count>=6,stage,resources,token);
                }
                return session;
            };
            var maps=chunks.Select(data=>new ReportRequest<FactExtraction>{Data=data,Path=Path.Combine(analysisFolder,"map-"+(++part).ToString("D4")+"-"+MeetingFiles.HashText(instructions+data).Substring(0,16)+".json")}).ToList();
            if(maps.Any(r=>!File.Exists(r.Path)))await open();
            await MeetingReportRequests.Run(maps,instructions,MeetingIntelligence.FactSchema,2,session,writer,reportModel,settings,analysisFolder,
                r=>r!=null&&r.Facts!=null&&r.Facts.All(f=>f!=null&&f.Evidence!=null),done=>{
                    job.Progress=.6+.22*done/Math.Max(1,maps.Count);stage("Extracting evidence "+done+" / "+maps.Count);
                },resources,token,(data,result)=>result.Facts.All(f=>f.Evidence.Count>0&&f.Evidence.All(e=>e!=null&&
                    !String.IsNullOrEmpty(e.SegmentId)&&("\n"+data).Contains("\n"+e.SegmentId+" ["))));
            foreach(var map in maps)foreach(var fact in map.Result.Facts){
                fact.Id="F"+(facts.Count+1).ToString("D4");MeetingIntelligence.Validate(fact,transcript,ocr);facts.Add(fact);
            }
            // Bounded reduction preserves every fact's source IDs and status; no free-form summary can discard provenance.
            facts=facts.GroupBy(f=>f.Category+"|"+f.Status+"|"+f.Description+"|"+String.Join("|",f.Evidence.Select(e=>e.SegmentId))).Select(g=>g.First()).ToList();MeetingIntelligence.Conflicts(facts);
            string instruction="Check whether the claim is fully supported by the quoted evidence, including negation, proposal versus completion, owner, deadline and technical values. OCR cannot prove an action was performed. Translations are allowed; assumptions are not. Return supported, unsupported or uncertain and a short reason. This check is fallible.";
            var checks=new List<ReportRequest<SemanticResult>>();
            var checkedFacts=new List<MeetingFact>();
            foreach(var fact in facts){
                token.ThrowIfCancellationRequested();
                string data=MeetingFiles.Json.Serialize(new{fact.Description,fact.Status,fact.Owner,fact.Deadline,fact.Evidence});
                string path=Path.Combine(analysisFolder,"check-"+fact.Id+"-"+MeetingFiles.HashText(instruction+data).Substring(0,16)+".json");
                if(!File.Exists(path)){
                    await open();
                    if(Encoding.UTF8.GetByteCount(data)>MeetingIntelligence.DataBudget(settings,instruction)&&(session==null||!await session.Fits(instruction,data,token))){
                        fact.SemanticCheck="Uncertain: evidence exceeds context budget";fact.Flags.Add(fact.SemanticCheck);continue;
                    }
                }
                checks.Add(new ReportRequest<SemanticResult>{Data=data,Path=path});checkedFacts.Add(fact);
            }
            await MeetingReportRequests.Run(checks,instruction,MeetingIntelligence.SemanticSchema,4,session,writer,reportModel,settings,analysisFolder,
                MeetingReportRequests.ValidCheck,done=>{job.Progress=.82+.15*done/Math.Max(1,checks.Count);stage("Checking evidence "+done+" / "+checks.Count);},resources,token);
            for(int i=0;i<checks.Count;i++){
                var check=checks[i].Result;var fact=checkedFacts[i];fact.SemanticCheck=check.Verdict+": "+check.Reason;
                if(check.Verdict!="supported")fact.Flags.Add("Local semantic check: "+fact.SemanticCheck);
            }
            var report=new MeetingReport{JobId=job.Id,Language=job.OutputLanguage,DocumentType=job.DocumentType,Title=item.Meeting==null?null:item.Meeting.Title,Version=MeetingFiles.NextReportVersion(job),TranscriptVersion=job.TranscriptVersion,TranscriptHash=MeetingFiles.Hash(MeetingFiles.CorrectedPath(job,job.TranscriptVersion)),Facts=facts};
            report.Text=MeetingIntelligence.RenderSimple(report,item.Meeting??new MeetingMetadata());MeetingFiles.Write(MeetingFiles.ReportPath(job,report.Version),report,true);job.ReportVersion=report.Version;
            MeetingFiles.Write(MeetingFiles.Inside(job.Folder,"facts-v"+report.Version.ToString("D4")+".json"),facts,true);
            job.State="Completed";job.Stage="Draft ready for human review";job.Progress=1;job.Finished=DateTimeOffset.Now.ToString("o");job.EstimatedRemainingSeconds=0;save();
        }finally{try{if(session!=null)session.Dispose();}finally{job.ElapsedSeconds=prior+watch.Elapsed.TotalSeconds;OneJob.Release();}}
    }
}
static class LocalOcr {
    internal static async Task<List<OcrEvidence>> Read(RecordingItem item,MeetingJob job,MeetingSettings settings,string encoder,CancellationToken token){
        if(!File.Exists(settings.TesseractPath))throw new Problem("Choose a local Tesseract executable before enabling OCR.");
        if(!Directory.Exists(settings.TessdataPath))throw new Problem("Choose a local tessdata folder with eng/fra/ara language files.");
        var languages=new[]{"eng","fra","ara"}.Where(l=>File.Exists(Path.Combine(settings.TessdataPath,l+".traineddata"))).ToArray();if(languages.Length==0)throw new Problem("No supported OCR language files are installed.");
        var result=new List<OcrEvidence>();string frames=MeetingFiles.Inside(job.Folder,"frames");Directory.CreateDirectory(frames);byte[] prior=null;
        int interval=Math.Max(5,settings.OcrInterval),maximum=Math.Max(1,Math.Min(600,settings.MaxOcrFrames)),count=0,attempted=0;
        for(double at=0;at<item.Seconds&&attempted++<maximum;at+=interval){
            token.ThrowIfCancellationRequested();string frame=Path.Combine(frames,"frame-"+(int)at+".png");
            await LocalProcess.Run(encoder,new[]{"-hide_banner","-loglevel","error","-nostdin","-y","-ss",at.ToString("0.000",CultureInfo.InvariantCulture),"-i",item.File,"-frames:v","1","-vf","scale=1280:-2",frame},token);
            if(!File.Exists(frame))break;byte[] fingerprint;
            using(var image=new Bitmap(frame))using(var small=new Bitmap(image,16,16)){fingerprint=new byte[256];for(int y=0;y<16;y++)for(int x=0;x<16;x++){var p=small.GetPixel(x,y);fingerprint[y*16+x]=(byte)((p.R+p.G+p.B)/3);}}
            if(prior!=null&&fingerprint.Zip(prior,(a,b)=>Math.Abs(a-b)).Average()<4){File.Delete(frame);continue;}prior=fingerprint;count++;
            var text=await LocalProcess.Run(settings.TesseractPath,new[]{frame,"stdout","--tessdata-dir",settings.TessdataPath,"-l",String.Join("+",languages),"--psm","11"},token);
            string cleaned=text.Output.Trim();if(cleaned.Length==0){File.Delete(frame);continue;}
            result.Add(new OcrEvidence{Id="O"+count.ToString("D5"),Text=cleaned,Frame=frame,Hash=MeetingFiles.Hash(frame),Seconds=at});
        }
        return result;
    }
}
