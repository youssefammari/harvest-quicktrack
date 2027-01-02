using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Xml;

sealed class TestMeetingAsr:IMeetingAsr {
    public int Calls,Active,Peak,CancelOn;
    public async Task<List<TranscriptSegment>> Transcribe(PreparedSpeech speech,InstalledModel model,MeetingSettings settings,string context,CancellationToken token,Action<LocalProcessResult> resources){
        Calls++;Active++;Peak=Math.Max(Peak,Active);
        try{if(Calls==CancelOn)throw new OperationCanceledException();await Task.Delay(10,token);resources(new LocalProcessResult{PeakBytes=1048576,Seconds=.01,CpuSeconds=.005});return new List<TranscriptSegment>{new TranscriptSegment{Id=speech.Id+"-1",Start=speech.Start,End=speech.End,Text="Nous proposons un test beyond trust sur 10.0.0.1 demain.",OriginalText="Nous proposons un test beyond trust sur 10.0.0.1 demain.",Language="fr",BackendLanguage="fr",Source=speech.Source}};}
        finally{Active--;}
    }
}
sealed class TestMeetingWriter:IMeetingWriter {
    public int Calls;public TestMeetingAsr Speech;
    public Task<string> Json(string instructions,string data,string schema,InstalledModel model,MeetingSettings settings,string folder,CancellationToken token,Action<LocalProcessResult> resources){
        Calls++;Tests.Assert(Speech.Active==0,"ASR fully completes before local report stage");
        if(schema==MeetingIntelligence.SemanticSchema)return Task.FromResult("{\"Verdict\":\"supported\",\"Reason\":\"Synthetic test evidence\"}");
        string id=data.Split(' ')[0];return Task.FromResult(MeetingFiles.Json.Serialize(new FactExtraction{Facts=new List<MeetingFact>{new MeetingFact{Category="Proposal",Description="A BeyondTrust test on 10.0.0.1 is proposed.",Status="Proposed",Deadline="demain",Evidence=new List<MeetingEvidence>{new MeetingEvidence{SegmentId=id,Quote="Nous proposons un test BeyondTrust sur 10.0.0.1 demain."}}}}}));
    }
}
static class MeetingTests {
    internal static int FakeRuntime(string[] args){
        if(args.Contains("--meeting-wait")){File.WriteAllText(args.Last(),Process.GetCurrentProcess().Id.ToString());Thread.Sleep(30000);return 0;}
        if(args.Contains("-ojf")){
            if(!args.Contains("-ng")||args[Array.IndexOf(args,"-l")+1]!="auto")return 9;
            foreach(int n in Enumerable.Range(0,args.Length-1).Where(n=>args[n]=="-of"))File.WriteAllText(args[n+1]+".json","{\"result\":{\"language\":\"fr\"},\"transcription\":[{\"text\":\"Réunion synthétique SSH\",\"offsets\":{\"from\":0,\"to\":800},\"tokens\":[{\"text\":\"SSH\",\"p\":0.42}]}]}",MeetingFiles.Utf8);return 0;
        }
        if(args.Contains("--json-schema-file")){
            string prompt=File.ReadAllText(args[Array.IndexOf(args,"--file")+1],Encoding.UTF8);
            if(!prompt.Contains("<think>\n\n</think>")||args[Array.IndexOf(args,"-ngl")+1]!="0"||!args.Contains("--no-conversation")||!args.Contains("--no-escape"))return 10;
            Console.WriteLine("{\"Verdict\":\"supported\",\"Reason\":\"Synthetic local protocol test\"}");return 0;
        }return 11;
    }
    static void Reject(Action action,string name){try{action();}catch(Problem){Tests.Assert(true,name);return;}throw new Exception("Expected rejection: "+name);}
    static async Task RejectAsync(Func<Task> action,string name){try{await action();}catch(Problem){Tests.Assert(true,name);return;}throw new Exception("Expected rejection: "+name);}
    internal static async Task Check(){
        string root=Path.Combine(Store.Root,"meeting");Directory.CreateDirectory(root);
        var clock=new RecordingClock{Origin=10000000};clock.PauseAt(20000000);long at;
        Tests.Assert(!clock.Map(25000000,out at)&&at==20000000,"paused audio timestamps are excluded from the recording timeline");clock.ResumeAt(40000000);clock.PauseAt(50000000);clock.ResumeAt(60000000);
        Tests.Assert(clock.Map(70000000,out at)&&at==40000000,"multiple pauses are removed identically from audio/video duration");
        var settings=new RecordingSettings();RecorderTools.Profile(settings,"Ultra Light");Tests.Assert(settings.Fps==10&&settings.MaxWidth==1280&&settings.MaxHeight==720&&settings.AudioKbps==48,"Ultra Light uses 720p 10fps and 48kbps Opus");RecorderTools.Profile(settings,"Balanced");Tests.Assert(settings.Fps==15&&settings.MaxHeight==1080&&settings.AudioKbps==64,"Balanced uses 1080p 15fps and 64kbps Opus");RecorderTools.Profile(settings,"High Quality");Tests.Assert(settings.Fps==30&&settings.AudioKbps==96,"High Quality uses 1080p 30fps and 96kbps Opus");
        settings.SystemGain=Double.NaN;Reject(()=>RecorderTools.Validate(settings),"non-finite audio gain rejected");settings.SystemGain=1;settings.MinimumFreeMb=0;Reject(()=>RecorderTools.Validate(settings),"recording must reserve free disk space");
        Tests.Assert(FormsHotkeys.Parse("Ctrl+Alt+R").Item2==0x52&&FormsHotkeys.Parse("")==null,"recording hotkeys parse modifiers and allow independent disabling");Reject(()=>FormsHotkeys.Parse("R"),"unmodified global recording hotkey rejected");
        Reject(()=>MeetingFiles.Inside(root,"../outside.json"),"artifact paths cannot escape their meeting folder");
        string immutable=Path.Combine(root,"immutable.json");MeetingFiles.Write(immutable,new{Text="private"},true);try{MeetingFiles.Write(immutable,new{Text="changed"},true);throw new Exception("Immutable overwritten");}catch(IOException){Tests.Assert(File.ReadAllText(immutable).Contains("private"),"immutable artifacts cannot be overwritten");}
        var speech=new PreparedSpeech{Id="s1c00001",Source="System audio (may contain several speakers)",Start=10,End=11,HasSpeech=true};var aiSettings=new MeetingSettings{MinimumTokenScore=.5,Threads=1};
        string json="{\"result\":{\"language\":\"ar\"},\"transcription\":[{\"text\":\"غادي test SSH demain\",\"offsets\":{\"from\":100,\"to\":900},\"tokens\":[{\"p\":0.3}]}]}";
        var parsed=WhisperAsr.Parse(json,speech,aiSettings).Single();Tests.Assert(parsed.Start==10.1&&parsed.End==10.9&&parsed.Language=="ar"&&parsed.LanguageConfidence==null&&parsed.TokenScore==.3,"Whisper preserves source timing and per-chunk language without invented confidence");Tests.Assert(parsed.Flags.Any(f=>f.Contains("uncalibrated"))&&parsed.Flags.Any(f=>f.Contains("code switching")),"low token scores and possible Arabic/Latin code switching are flagged");
        var darija=FihriaAsr.Parse("language Darija<asr_text>غادي نجربو SSH[end of text]",speech,aiSettings).Single();Tests.Assert(darija.Language=="ary"&&darija.Start==10&&darija.TokenScore==null&&darija.Flags.Any(f=>f.Contains("Experimental")),"separate fihrIA adapter parses Darija with approximate chunk timing and explicit experimental flags");
        Tests.Assert(FihriaAsr.Parse("language FrenchBonjour test",speech,aiSettings).Single().Text=="Bonjour test","ASR language prefix parsing does not consume an adjoining French word");
        var doc=new TranscriptDocument{Segments=new List<TranscriptSegment>{new TranscriptSegment{Id="a",Text="beyond trust port quatre",OriginalText="beyond trust port quatre",Start=1,End=4}}};
        MeetingDictionary.Correct(doc,new[]{new DictionaryEntry{Alias="beyond trust",Term="BeyondTrust",Authorized=true},new DictionaryEntry{Alias="port quatre",Term="port 4",Authorized=true}},null);
        Tests.Assert(doc.Segments[0].Text=="BeyondTrust port quatre"&&doc.Segments[0].OriginalText=="beyond trust port quatre"&&doc.Corrections.Count==1&&doc.Segments[0].Flags.Count>0,"authorized terminology is audited while critical numeric changes remain manual");
        var reference=new TranscriptDocument{Segments=new List<TranscriptSegment>{new TranscriptSegment{Id="r1",Text="We should configure 10.0.0.1 tomorrow.",Start=1,End=3,Review="Reviewed"}}};
        var fact=new MeetingFact{Category="Configuration",Description="Configured 10.0.0.2.",Status="Completed",Owner="Alice",Deadline="Friday",Evidence=new List<MeetingEvidence>{new MeetingEvidence{SegmentId="r1",Quote=reference.Segments[0].Text}}};
        MeetingIntelligence.Validate(fact,reference,new List<OcrEvidence>());Tests.Assert(fact.Flags.Any(f=>f.Contains("10.0.0.2"))&&fact.Flags.Any(f=>f.Contains("Completion"))&&fact.Flags.Any(f=>f.Contains("Owner"))&&fact.Flags.Any(f=>f.Contains("Deadline")),"evidence checks catch unsupported IP, proposed/completed confusion, owner and deadline inventions");
        fact.Evidence[0].Quote="invented quote";MeetingIntelligence.Validate(fact,reference,new List<OcrEvidence>());Tests.Assert(fact.Flags.Any(f=>f.Contains("does not match")),"fabricated evidence quotations fail deterministic validation");
        var frame=new OcrEvidence{Id="O1",Text="10.0.0.1",Seconds=3};fact.Evidence=new List<MeetingEvidence>{new MeetingEvidence{SegmentId="O1",Quote="10.0.0.1",SourceType="OCR"}};MeetingIntelligence.Validate(fact,reference,new List<OcrEvidence>{frame});Tests.Assert(fact.Flags.Any(f=>f.Contains("unsupported by OCR alone")),"screen text cannot prove a configuration was executed");
        var benchmark=MeetingBenchmark.Score(new BenchmarkCase{Id="test",TechnicalTerms=new List<string>{"SSH"}},"one two three SSH",new TranscriptDocument{Segments=new List<TranscriptSegment>{new TranscriptSegment{Text="one four three SSH"}}},null);
        Tests.Assert(benchmark.Wer==.25&&benchmark.Cer>0&&benchmark.TechnicalRecall==1,"benchmark computes WER/CER and technical-term recall against references");Tests.Assert(MeetingBenchmark.Normalize("ألسَّلامـ",true)==MeetingBenchmark.Normalize("السلام",true),"optional Darija normalization is explicit and deterministic");
        var silent=MeetingBenchmark.Score(new BenchmarkCase{Id="silence"},"",new TranscriptDocument{Segments=new List<TranscriptSegment>{new TranscriptSegment{Text="invented speech"}}},null);Tests.Assert(silent.Wer==null&&silent.HallucinatedSegments==1,"empty-reference hallucinations are counted without fabricated WER denominator");
        var csv=MeetingBenchmark.ReadCsv("Term,Alias,Project\r\n\"Beyond,Trust\",\"beyond \"\"trust\"\"\",\"A\nB\"\r\n");Tests.Assert(csv.Count==2&&csv[1][0]=="Beyond,Trust"&&csv[1][1]=="beyond \"trust\""&&csv[1][2]=="A\nB","dictionary CSV handles quoted commas, quotes and multiline fields");
        var pick=new Pick{P=new Named{id=4,name="P"},T=new Named{id=7,name="T"}};var workspace=new Workspace{Picks=new List<Pick>{pick}};var recording=new RecordingItem{Id="meeting-id",Seconds=60};var change=RecorderTools.AddTime(workspace,recording,pick,DateTime.Today,"1","reviewed notes");workspace.Queue.Add(change);Reject(()=>RecorderTools.AddTime(workspace,recording,pick,DateTime.Today,"2","different notes"),"recording receipt blocks repeated pending time despite changed notes or duration");workspace.Queue.Clear();workspace.RecordImport(change,new Entry{id=77});Reject(()=>RecorderTools.AddTime(workspace,recording,pick,DateTime.Today,"2","different notes"),"acknowledged recording receipt prevents duplicate Harvest additions");Tests.Assert(workspace.Local==null,"adding reviewed recording time never starts a Harvest timer");
        await Adapters(root,aiSettings);await TunedRequests(root);await Pipeline(root);await ResumeCheckpoint(root);await RecoveryAndSwitch(root);await ModelImports(root);Exports(root);SimpleExports(root);BenchmarkFiles(root);
    }
    static async Task Adapters(string root,MeetingSettings settings){
        string exe=System.Reflection.Assembly.GetExecutingAssembly().Location;settings.WhisperPath=exe;settings.LlamaPath=exe;string modelPath=Path.Combine(root,"fake.gguf");File.WriteAllText(modelPath,"synthetic model");var model=new InstalledModel{Path=modelPath,Bytes=new FileInfo(modelPath).Length,Hash=MeetingFiles.Hash(modelPath),Backend="whisper.cpp"};
        var speech=new PreparedSpeech{Id="protocol",Source="Synthetic",Start=0,End=1,HasSpeech=true,Wave=Path.Combine(root,"unused.wav"),Json=Path.Combine(root,"adapter.json")};
        var transcript=await new WhisperAsr().Transcribe(speech,model,settings,"",CancellationToken.None,r=>{});Tests.Assert(transcript.Single().Text=="Réunion synthétique SSH"&&transcript.Single().Language=="fr","Whisper CLI adapter reads actual UTF-8 JSON from a local test process using CPU and auto language flags");
        var other=new PreparedSpeech{Id="other",Source="Microphone",Start=4,End=5,Wave=speech.Wave,Json=Path.Combine(root,"other.json")};
        var batchRows=new List<TranscriptSegment>();int starts=0;
        await MeetingSpeechBatch.Batch(new List<PreparedSpeech>{speech,other},model,settings,1,(c,rows)=>batchRows.AddRange(rows),r=>starts++,CancellationToken.None);
        Tests.Assert(starts==1&&batchRows.Count==2&&batchRows[1].Id=="other-1"&&batchRows[1].Start==4&&batchRows[1].Source=="Microphone","one Whisper invocation saves independent clip timing, source and output files");
        model.Backend="llama.cpp";var json=await new LlamaMeetingWriter().Json("Return a supported verdict.","private synthetic evidence",MeetingIntelligence.SemanticSchema,model,settings,root,CancellationToken.None,r=>{});Tests.Assert(json.Contains("supported")&&!Directory.GetFiles(root,"llm-*").Any(),"llama CLI adapter uses bounded CPU non-thinking JSON completion and removes temporary prompt/schema files");
        string pidPath=Path.Combine(root,"pid.txt");using(var cancel=new CancellationTokenSource()){
            var run=LocalProcess.Run(exe,new[]{"--meeting-wait",pidPath},cancel.Token);for(int n=0;n<200&&!File.Exists(pidPath);n++)await Task.Delay(20);if(!File.Exists(pidPath))throw new Exception("Test child did not start");int pid=Int32.Parse(File.ReadAllText(pidPath));cancel.Cancel();try{await run;throw new Exception("Cancellation ignored");}catch(OperationCanceledException){}
            bool gone=false;try{using(var process=Process.GetProcessById(pid))gone=process.HasExited;}catch(ArgumentException){gone=true;}Tests.Assert(gone,"cancel waits for the local child process to exit before freeing the AI slot");
        }
    }
    sealed class TestSession:IReportSession {
        public int Calls;public bool Incomplete;
        public Task<bool> Fits(string instructions,string data,CancellationToken token){return Task.FromResult(true);}
        public Task<string> Complete(string instruction,string data,string schema,CancellationToken token){
            Calls++;var result=new SemanticResult{Verdict="supported",Reason=data};
            if(!data.StartsWith("{"))return Task.FromResult(MeetingFiles.Json.Serialize(result));
            var groups=MeetingFiles.Json.Deserialize<Dictionary<string,string>>(data);
            var output=groups.ToDictionary(g=>g.Key,g=>new SemanticResult{Verdict="supported",Reason=g.Value});
            if(Incomplete)output.Remove("G2");return Task.FromResult(MeetingFiles.Json.Serialize(output));
        }
    }
    static async Task TunedRequests(string root){
        var settings=new MeetingSettings{Threads=1};var ct=CancellationToken.None;
        foreach(bool incomplete in new[]{false,true}){
            var session=new TestSession{Incomplete=incomplete};
            var rows=Enumerable.Range(1,3).Select(i=>new ReportRequest<SemanticResult>{Data="claim "+i,Path=Path.Combine(root,"group-"+incomplete+i+".json")}).ToList();
            Func<Task> run=()=>MeetingReportRequests.Run(rows,"Test",MeetingIntelligence.SemanticSchema,4,session,null,null,settings,root,MeetingReportRequests.ValidCheck,n=>{},r=>{},ct);
            await run();int calls=session.Calls;
            Tests.Assert(rows.All(r=>r.Result.Reason==r.Data)&& (incomplete?calls>1:calls==1),incomplete?"missing grouped verdict retries smaller requests without mixing claims":"three evidence checks share one request and retain separate verdicts");
            await run();Tests.Assert(session.Calls==calls,"cached grouped results resume without new inference");
        }
        var limits=MeetingCpu.Candidates(6);Tests.Assert(limits.Max()<=6&&limits.Distinct().Count()==limits.Length,"CPU tuning honors the configured thread ceiling");
        Tests.Assert(!MeetingReportRequests.ValidCheck(new SemanticResult{Verdict="invented",Reason="x"}),"unrecognized verification verdicts cannot pass a grouped check");
    }
    internal static short[] Noise(int seconds){var random=new Random(14);return Enumerable.Range(0,SpeechPreparation.Rate*seconds).Select(i=>(short)random.Next(-5000,5000)).ToArray();}
    static async Task Pipeline(string root){
        string folder=Path.Combine(root,"pipeline");Directory.CreateDirectory(folder);string media=Path.Combine(folder,"synthetic.wav");var noise=Noise(2);SpeechPreparation.Write(media,noise,noise.Length);
        string modelFile=Path.Combine(folder,"model.bin");File.WriteAllText(modelFile,"synthetic test model");var model=new InstalledModel{Id="test-model",Backend="whisper.cpp",Path=modelFile,Hash=MeetingFiles.Hash(modelFile),Bytes=1L<<40};
        var item=new RecordingItem{Id="pipeline",File=media,Seconds=2,Mode=RecordingMode.Audio,Meeting=new MeetingMetadata{Title="Synthetic meeting"}};var job=new MeetingJob{Id="job",RecordingId=item.Id,Folder=Path.Combine(folder,"job"),AsrModel=model.Id,LlmModel=model.Id,OutputLanguage="English",DocumentType="Technical meeting report"};
        var settings=new MeetingSettings{Threads=1};var speech=new TestMeetingAsr();var writer=new TestMeetingWriter{Speech=speech};var pipeline=new MeetingPipeline(speech,writer);string encoder=RecordingProfile.FindEncoder(null);
        await pipeline.Run(item,job,settings,model,model,new List<DictionaryEntry>{new DictionaryEntry{Alias="beyond trust",Term="BeyondTrust",Authorized=true}},encoder,CancellationToken.None,()=>{});
        Tests.Assert(speech.Calls>0&&writer.Calls>0&&job.State=="Completed","ASR and report generation start without a RAM threshold even with oversized model-size metadata");
        var raw=MeetingFiles.Raw(job);var corrected=MeetingFiles.Corrected(job);var report=MeetingFiles.Report(job);string rawHash=MeetingFiles.Hash(Path.Combine(job.Folder,"transcript_raw.json"));
        Tests.Assert(job.State=="Completed"&&job.Progress==1&&raw.Segments.Count>0&&raw.Segments[0].Text.Contains("beyond trust")&&corrected.Segments[0].Text.Contains("BeyondTrust"),"real FFmpeg preparation feeds local VAD/ASR, immutable raw and separately corrected transcripts");
        Tests.Assert(report.State=="Draft"&&report.Facts.Count==1&&report.Facts[0].Status=="Proposed"&&report.Facts[0].Evidence[0].Start>=0&&report.Facts[0].SemanticCheck.StartsWith("supported"),"full local pipeline preserves proposed status, source evidence and fallible semantic check in a draft");
        Reject(()=>MeetingExport.RequireApproval(report,job),"unreviewed model output cannot be exported");int calls=speech.Calls;corrected.Segments[0].Text+=" Correction humaine.";MeetingFiles.NewCorrection(job,corrected);await pipeline.Run(item,job,settings,model,model,new List<DictionaryEntry>(),encoder,CancellationToken.None,()=>{});
        Tests.Assert(speech.Calls==calls&&job.ReportVersion==2&&job.TranscriptVersion==2&&MeetingFiles.Hash(Path.Combine(job.Folder,"transcript_raw.json"))==rawHash,"resume reuses ASR checkpoints, regenerates from edited transcript and preserves previous report/raw versions");
        File.AppendAllText(media,"changed");await RejectAsync(()=>pipeline.Run(item,job,settings,model,model,new List<DictionaryEntry>(),encoder,CancellationToken.None,()=>{}),"changed media cannot silently reuse old transcription checkpoints");
        string silencePath=Path.Combine(folder,"silence.wav");SpeechPreparation.Write(silencePath,new short[16000],16000);var quiet=SpeechPreparation.Chunk(silencePath,"Mixed","silence",folder,settings,CancellationToken.None);Tests.Assert(quiet.Count==1&&!quiet[0].HasSpeech,"silence is preserved as an audio-region checkpoint and skipped by ASR");
    }
    static async Task RecoveryAndSwitch(string root){
        string encoder=RecordingProfile.FindEncoder(null);var item=RecordingProfile.Create(new RecordingSettings{Folder=root,OutputDevice="one",SystemAudio=true,Microphone=false});
        var session=new RecordingSession(item,(id,output,path,clock,gate,token)=>{double born=clock.Origin==0?0:clock.Seconds;return new SyntheticCaptureWorker(()=>{gate.Wait(token);token.WaitHandle.WaitOne();var samples=Noise(1);int count=Math.Min(samples.Length,(int)((clock.Seconds-born)*16000));var bytes=new byte[count*2];Buffer.BlockCopy(samples,0,bytes,0,bytes.Length);using(var wave=new AlignedWave(path,new byte[]{1,0,1,0,128,62,0,0,0,125,0,0,2,0,16,0,0,0})){wave.Packet(bytes,(uint)count,clock.Origin+(long)(born*10000000),clock.Origin);wave.Seal(clock.Seconds);}});},null);
        await session.Start(encoder,null);await Task.Delay(150);session.Pause();double paused=session.Seconds;await Task.Delay(100);Tests.Assert(Math.Abs(session.Seconds-paused)<.005,"paused session duration remains stable while wall clock advances");await session.SwitchAudio(true,"two");session.Resume();await Task.Delay(120);await session.Stop();Tests.Assert(item.SystemParts.Count==2&&File.Exists(item.SystemTrack)&&File.Exists(item.File),"paused device switching retains separate aligned parts and saves source plus mixed Opus files");
        Tests.Assert(await RecorderTools.Duration(encoder,item.SystemTrack,CancellationToken.None)>0,"saved source sidecar is independently decodable");
        var imported=new RecordingItem{Id=Guid.NewGuid().ToString("N"),File=item.File,Imported=true,ArtifactsFolder=Path.Combine(root,"Meeting-import-"+Guid.NewGuid().ToString("N"))};RecordingProfile.Delete(imported);Tests.Assert(File.Exists(item.File),"removing an imported history reference never deletes its original media");
        RecordingProfile.Delete(item);Tests.Assert(!File.Exists(item.File)&&!Directory.Exists(item.ArtifactsFolder),"deleting an owned recording removes its generated source tracks/artifacts");
        var partial=RecordingProfile.Create(new RecordingSettings{Folder=root,OutputDevice="synthetic",SystemAudio=true,Microphone=false});Directory.CreateDirectory(partial.WorkFolder);partial.State="Interrupted";var partialSamples=Noise(1);var raw=new byte[partialSamples.Length*2];Buffer.BlockCopy(partialSamples,0,raw,0,raw.Length);
        using(var wave=new AlignedWave(Path.Combine(partial.WorkFolder,"system.wav"),new byte[]{1,0,1,0,128,62,0,0,0,125,0,0,2,0,16,0,0,0}))wave.Packet(raw,(uint)partialSamples.Length,0,0);
        await RecorderTools.Recover(partial,encoder);Tests.Assert(partial.State=="Completed"&&partial.IsPartial&&partial.Error.Contains("incomplete")&&Math.Abs(partial.Seconds-1)<.01&&File.Exists(partial.SystemTrack),"interrupted RF64 payload recovery repairs headers and explicitly marks the recovered recording incomplete");
    }
    static async Task ResumeCheckpoint(string root){
        string folder=Path.Combine(root,"resume");Directory.CreateDirectory(folder);string media=Path.Combine(folder,"input.wav");var noise=Noise(7);SpeechPreparation.Write(media,noise,noise.Length);string modelFile=Path.Combine(folder,"model.bin");File.WriteAllText(modelFile,"fake");var model=new InstalledModel{Id="test",Path=modelFile,Hash=MeetingFiles.Hash(modelFile),Bytes=4,Backend="whisper.cpp"};
        var item=new RecordingItem{File=media,Id="resume",Seconds=7};var job=new MeetingJob{Id="resume",Folder=Path.Combine(folder,"job"),AsrOnly=true,AsrModel="test"};var speech=new TestMeetingAsr{CancelOn=2};var settings=new MeetingSettings{SegmentSeconds=5,Threads=1};var pipeline=new MeetingPipeline(speech,null);string encoder=RecordingProfile.FindEncoder(null);
        try{await pipeline.Run(item,job,settings,model,null,new List<DictionaryEntry>(),encoder,CancellationToken.None,()=>{});throw new Exception("Cancellation expected");}catch(OperationCanceledException){}
        var saved=MeetingFiles.Read<MeetingJob>(Path.Combine(job.Folder,"checkpoint.json"));Tests.Assert(saved.Speech.Count(c=>c.Done)==1&&saved.TranscriptVersion==0,"canceled ASR retains completed chunk checkpoint without declaring a completed transcript");speech.CancelOn=0;
        await pipeline.Run(item,saved,settings,model,null,new List<DictionaryEntry>(),encoder,CancellationToken.None,()=>{});Tests.Assert(saved.State=="Completed"&&speech.Calls==saved.Speech.Count+1&&saved.ReportVersion==0,"resumed ASR skips the completed chunk and finishes without loading an LLM in Transcribe only");
        MeetingFiles.DeleteOwnedFolder(Path.Combine(saved.Folder,"work"),"work");var writer=new TestMeetingWriter{Speech=speech};saved.AsrOnly=false;saved.OutputLanguage="English";saved.DocumentType="Technical meeting report";
        await new MeetingPipeline(speech,writer).Run(item,saved,settings,null,model,new List<DictionaryEntry>(),encoder,CancellationToken.None,()=>{});Tests.Assert(saved.ReportVersion==1&&speech.Calls==saved.Speech.Count+1,"report regeneration works after cleaning prepared audio and without reloading an ASR model");
    }
    static async Task ModelImports(string root){
        string source=Path.Combine(root,"import.bin");File.WriteAllText(source,"synthetic");var package=new ModelPackage{Id="test",Name="Test",Role="ASR",Backend="whisper.cpp",Bytes=new FileInfo(source).Length,Hash=MeetingFiles.Hash(source),File="test.bin",License="Test"};
        var installed=await MeetingModels.Import(package,source,false,new MeetingSettings{ModelFolder=Path.Combine(root,"models")},CancellationToken.None);Tests.Assert(installed.Path==source&&installed.Hash==package.Hash&&installed.Validation=="Not benchmarked","offline model import verifies integrity and makes no accuracy claim");File.AppendAllText(source,"tampered");await RejectAsync(()=>MeetingModels.Verify(installed,CancellationToken.None),"changed model files fail verification before inference");
        await RejectAsync(()=>MeetingModels.Verify(new InstalledModel{Path=Path.Combine(root,"missing-model.bin")},CancellationToken.None),"missing local model files still produce a clear setup error without a RAM guard");
        Tests.Assert(MeetingModels.Catalog.Where(p=>p.Role!="Runtime").All(p=>p.Url.StartsWith("https://huggingface.co/")&&p.Hash.Length==64&&p.Bytes>0)&&MeetingModels.Catalog.Count(p=>p.Role=="ASR")==5,"model catalog pins multilingual Whisper and separate Darija candidates with hashes, sizes and HTTPS sources");
    }
    static void Exports(string root){
        var job=new MeetingJob{TranscriptVersion=1,Folder=root};MeetingFiles.Write(MeetingFiles.CorrectedPath(job,1),new TranscriptDocument{Version=1});var report=new MeetingReport{Language="French",Text="Réunion approuvée\nConfiguration et échéance à confirmer.",TranscriptVersion=1,TranscriptHash=MeetingFiles.Hash(MeetingFiles.CorrectedPath(job,1)),Facts=new List<MeetingFact>{new MeetingFact{Id="F1",Review="Accepted",Evidence=new List<MeetingEvidence>{new MeetingEvidence{SegmentId="s1",Quote="citation originale"}}}}};
        Reject(()=>MeetingExport.Save(Path.Combine(root,"draft.docx"),report,job,true),"draft DOCX export is blocked");report.State="Approved";report.ApprovalHash=MeetingFiles.ApprovalDigest(report);
        foreach(string extension in new[]{".docx",".pdf",".md",".txt",".json"}){string path=Path.Combine(root,"approved"+extension);MeetingExport.Save(path,report,job,false);Tests.Assert(File.Exists(path)&&new FileInfo(path).Length>0,"approved "+extension+" export produces a local file");}
        using(var file=File.OpenRead(Path.Combine(root,"approved.docx")))using(var zip=new ZipArchive(file,ZipArchiveMode.Read)){var xml=new XmlDocument();using(var stream=zip.GetEntry("word/document.xml").Open())xml.Load(stream);Tests.Assert(xml.InnerText.Contains("Réunion approuvée"),"DOCX contains well-formed Unicode OpenXML text");}
        string pdf=Encoding.ASCII.GetString(File.ReadAllBytes(Path.Combine(root,"approved.pdf")));Tests.Assert(pdf.StartsWith("%PDF-1.4")&&pdf.EndsWith("%%EOF\n")&&pdf.Contains("/DCTDecode"),"PDF contains paginated rendered image pages and a complete file trailer");Tests.Assert(!File.ReadAllText(Path.Combine(root,"approved.json")).Contains("citation originale"),"JSON export omits original quotations unless appendix is explicitly selected");report.Text+=" edited";Reject(()=>MeetingExport.RequireApproval(report,job),"editing report text invalidates its approval hash");report.Text=report.Text.Replace(" edited","");report.Facts[0].Description="Changed fact";Reject(()=>MeetingExport.RequireApproval(report,job),"changing approved facts invalidates approval even when report text is unchanged");
    }
    static void BenchmarkFiles(string root){
        string folder=Path.Combine(root,"benchmark");Directory.CreateDirectory(folder);File.WriteAllText(Path.Combine(folder,"reference.txt"),"one two three");File.WriteAllText(Path.Combine(folder,"hypothesis.txt"),"one four three");MeetingFiles.Write(Path.Combine(folder,"manifest.json"),new BenchmarkManifest{Cases=new List<BenchmarkCase>{new BenchmarkCase{Id="synthetic",Reference="reference.txt",Hypothesis="hypothesis.txt",Language="en"}}});int code=MeetingBenchmark.Run(new[]{"--benchmark",Path.Combine(folder,"manifest.json"),Path.Combine(folder,"results")});Tests.Assert(code==0&&File.ReadAllText(Path.Combine(folder,"results","results.csv")).Contains("synthetic")&&File.ReadAllText(Path.Combine(folder,"results","results.json")).Contains("Measured only on the supplied corpus"),"benchmark manifest produces JSON/CSV metrics with explicit corpus scope");
    }
    static void SimpleExports(string root){
        string folder=Path.Combine(root,"simple");Directory.CreateDirectory(folder);var job=new MeetingJob{Folder=folder,TranscriptVersion=1};MeetingFiles.Write(MeetingFiles.CorrectedPath(job,1),new TranscriptDocument{Version=1});
        var report=new MeetingReport{Language="French",TranscriptVersion=1,TranscriptHash=MeetingFiles.Hash(MeetingFiles.CorrectedPath(job,1)),Facts=new List<MeetingFact>{new MeetingFact{Id="F1",Category="Proposal",Status="Proposed",Description="Tester la connexion SSH.",Evidence=new List<MeetingEvidence>{new MeetingEvidence{SegmentId="s1",Quote="test SSH"}}},new MeetingFact{Id="F2",Category="Fact",Description="Rejected text",Review="Rejected"}}};
        report.Text=MeetingIntelligence.RenderSimple(report,new MeetingMetadata{Title="Réunion"});Tests.Assert(report.Text.Contains("Proposé")&&!report.Text.Contains("F1")&&!report.Text.Contains("Needs review")&&!report.Text.Contains("Rejected text"),"simple report keeps proposal status and essential text without internal review rows or rejected facts");
        Reject(()=>SimpleReportReview.Approve(job,report,report.Text,false),"simple export requires explicit whole-report review");SimpleReportReview.Approve(job,report,report.Text,true);MeetingExport.RequireApproval(report,job);
        Tests.Assert(MeetingFiles.Approved(report)&&report.ReviewMethod=="Whole report"&&report.Facts[0].Review=="Needs review","whole-report approval enables export without falsely accepting individual evidence");
        string json=Path.Combine(folder,"report.json");MeetingExport.Save(json,report,job,false);Tests.Assert(File.ReadAllText(json).Contains("Tester la connexion SSH")&&!File.ReadAllText(json).Contains("Rejected text"),"whole-report JSON retains included facts while excluding rejected items");
        string mode=report.ReviewMethod;report.ReviewMethod="Individual";Reject(()=>MeetingExport.RequireApproval(report,job),"review method is bound to report approval");report.ReviewMethod=mode;
        job.TranscriptVersion=2;Reject(()=>SimpleReportReview.Approve(job,report,report.Text,true),"simple view refuses a stale report and directs regeneration");
    }
    internal static void RuntimeImport(string id,string archive){
        string folder=Path.Combine(Store.Root,"runtime-import");var package=MeetingModels.Catalog.Single(p=>p.Id==id);var settings=new MeetingSettings{ModelFolder=folder};var result=MeetingModels.Import(package,Path.GetFullPath(archive),false,settings,CancellationToken.None).GetAwaiter().GetResult();Tests.Assert(File.Exists(result.Path),"pinned runtime archive passes hash verification and extracts expected CLI");if(id=="llama-runtime")Tests.Assert(File.Exists(Path.Combine(Path.GetDirectoryName(result.Path),"llama-mtmd-cli.exe")),"llama runtime installation includes its separate Darija audio CLI");Console.WriteLine(LocalProcess.Run(result.Path,new[]{"--version"},CancellationToken.None).GetAwaiter().GetResult().Output.Trim());
    }
}
partial class Desktop {
    public void CheckMeetingUi(){
        w.Opacity=0;w.ShowActivated=false;w.ShowInTaskbar=false;w.Show();
        try{
            OpenAssistant();Tests.Assert(assistantTabs.Items.Count==4&&assistantLanguage.Items.Cast<string>().SequenceEqual(new[]{"French","English"}),"assistant exposes queue, transcript, review/export and dictionary with exactly French/English report languages");
            assistantWindow.UpdateLayout();var image=new System.Windows.Media.Imaging.RenderTargetBitmap((int)assistantWindow.ActualWidth,(int)assistantWindow.ActualHeight,96,96,System.Windows.Media.PixelFormats.Pbgra32);image.Render(assistantWindow);var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));using(var output=File.Create("meeting-assistant.png"))png.Save(output);
            Tests.Assert(s.Jobs.Count==0&&recording==null,"opening the assistant does not start capture, download models or queue inference");assistantWindow.Close();
            OpenCalendar();var item=new Appointment{Subject="Synthetic calendar meeting",Start=DateTime.Today.AddHours(9).ToString("s"),End=DateTime.Today.AddHours(10).ToString("s"),Organizer="Organizer",Invitees=new List<string>{"Invitee"}};selectedMeeting=item;RecordCalendarMeeting();Tests.Assert(nextMeeting.Title==item.Title&&nextMeeting.Invitees.Count==1&&nextMeeting.ConfirmedParticipants.Count==0&&recording==null,"calendar Record Meeting prefills metadata without assuming attendance or starting capture");
        }finally{if(assistantWindow!=null)assistantWindow.Close();w.Close();}
    }
    public void CheckSimpleMeetingUi(){
        OpenRecorder();Tests.Assert(simpleRecording!=null&&Find<ComboBox>("RecordMode").Items.Count==2&&B("SimpleGenerate").Content.ToString()=="Generate report","recording page exposes selection and generation while retaining exactly two recording modes");
        string folder=Path.Combine(Store.Root,"simple-ui");Directory.CreateDirectory(folder);var job=new MeetingJob{Id="simple-ui",RecordingId="simple-record",Folder=folder,State="Completed",TranscriptVersion=1,ReportVersion=1};MeetingFiles.Write(MeetingFiles.CorrectedPath(job,1),new TranscriptDocument{Version=1});
        var report=new MeetingReport{JobId=job.Id,Version=1,TranscriptVersion=1,TranscriptHash=MeetingFiles.Hash(MeetingFiles.CorrectedPath(job,1)),Language="French",Text="# Rapport\nTexte à vérifier.",Facts=new List<MeetingFact>()};MeetingFiles.Write(MeetingFiles.ReportPath(job,1),report);
        s.Recordings.Insert(0,new RecordingItem{Id=job.RecordingId,File=Path.Combine(folder,"example.webm"),State="Completed",Meeting=new MeetingMetadata{Title="Exemple de réunion"}});s.Jobs.Insert(0,job);RefreshSimpleRecordings(job.RecordingId);
        Tests.Assert(Find<StackPanel>("SimpleReportPanel").Visibility==Visibility.Visible&&Box("SimpleReportText").Text.Contains("Texte à vérifier")&&!B("SimpleWord").IsEnabled,"completed report loads directly on the recording page and waits for one review checkbox");
        Check("SimpleChecked").IsChecked=true;Check("SimpleChecked").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));Tests.Assert(B("SimpleWord").IsEnabled&&B("SimplePdf").IsEnabled,"one report-review checkbox enables Word and PDF without per-fact acceptance");
        Box("SimpleReportText").Text+="\nCorrection.";Tests.Assert(Check("SimpleChecked").IsChecked==false,"editing a simple report requires renewed review");SaveSimpleDraft();Tests.Assert(job.ReportVersion==2&&MeetingFiles.Report(job).Text.Contains("Correction"),"simple report edits are saved as a separate draft version");
        Snapshot("record-report-simple.png");var page=(System.Windows.FrameworkElement)w.Content;var bottom=B("SimplePdf").TranslatePoint(new System.Windows.Point(0,B("SimplePdf").ActualHeight),page);Tests.Assert(Find<StackPanel>("SimpleExportBar").Parent==Find<StackPanel>("RecorderPanel")&&bottom.Y<=page.ActualHeight,"Word/PDF actions stay outside the scrolling area and inside the visible page");job.TranscriptVersion=2;RefreshSimpleReport();Check("SimpleChecked").IsChecked=true;UpdateSimpleButtons();Tests.Assert(!B("SimpleWord").IsEnabled&&L("SimpleStatus").Text.Contains("updated"),"stale report gets a single Generate report instruction and cannot export old content");
    }
}
