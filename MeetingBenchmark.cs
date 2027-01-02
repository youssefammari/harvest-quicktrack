using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

sealed class LanguageSpan {public double Start,End;public string Language;}
sealed class ExpectedMeetingFact {public string Key,Status,Owner,Deadline;}
sealed class BenchmarkCase {
    public string Id,Audio,Reference,Hypothesis,Report,Language;
    public bool NormalizeDarija;
    public List<string> TechnicalTerms=new List<string>();
    public List<LanguageSpan> Languages=new List<LanguageSpan>();
    public List<ExpectedMeetingFact> ExpectedFacts=new List<ExpectedMeetingFact>();
}
sealed class BenchmarkProfile {public string Name,AsrModel,LlmModel,OutputLanguage="French";public int Threads=4,Context=4096,SegmentSeconds=20;public bool AsrOnly=true;}
sealed class BenchmarkManifest {public List<BenchmarkCase> Cases=new List<BenchmarkCase>();public List<BenchmarkProfile> Runs=new List<BenchmarkProfile>();}
sealed class BenchmarkResult {
    public string Case,Profile,Language,ModelHash,ReportModelHash,Normalization,Error;
    public int ReferenceWords,WordErrors,ReferenceCharacters,CharacterErrors,HallucinatedSegments,MissingSpeechSpans,UnsupportedFacts,IncorrectOwners,IncorrectDeadlines;
    public double? Wer,Cer,TechnicalRecall,CriticalValuePrecision,CriticalValueRecall,LanguageTimeAccuracy,FactAnnotationRecall,FactAnnotationPrecision,OwnerAccuracy,DeadlineAccuracy,WallSeconds,RealTimeFactor,PeakRamMb,CpuSeconds,PeakCpuPercent;
    public double Duration;public long ModelBytes;public string Gpu="Not measured (CPU inference)",UiResponsiveness="Not measured by CLI",Factuality="Reference annotation/key comparison; human semantic review required";
}
static class MeetingBenchmark {
    internal static string Normalize(string text,bool darija){
        text=(text??"").Normalize(NormalizationForm.FormKC).ToLowerInvariant();
        if(darija){text=Regex.Replace(text,@"[\u064b-\u065f\u0670\u0640]","").Replace('أ','ا').Replace('إ','ا').Replace('آ','ا').Replace('ى','ي');}
        return Regex.Replace(Regex.Replace(text,@"[^\p{L}\p{N}]+"," "),@"\s+"," ").Trim();
    }
    internal static int Distance<T>(IList<T> reference,IList<T> hypothesis){
        int[] previous=Enumerable.Range(0,hypothesis.Count+1).ToArray(),current=new int[hypothesis.Count+1];
        for(int i=1;i<=reference.Count;i++){current[0]=i;for(int j=1;j<=hypothesis.Count;j++)current[j]=Math.Min(Math.Min(previous[j]+1,current[j-1]+1),previous[j-1]+(EqualityComparer<T>.Default.Equals(reference[i-1],hypothesis[j-1])?0:1));var swap=previous;previous=current;current=swap;}return previous[hypothesis.Count];
    }
    internal static BenchmarkResult Score(BenchmarkCase sample,string reference,TranscriptDocument hypothesis,MeetingReport report){
        string text=String.Join(" ",hypothesis.Segments.OrderBy(s=>s.Start).Select(s=>s.Text)),normalRef=Normalize(reference,sample.NormalizeDarija),normalHyp=Normalize(text,sample.NormalizeDarija);
        var words=normalRef.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);var hypWords=normalHyp.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
        // Bound pathological input cost; score recordings in bounded utterances, not an entire day of text.
        if(words.Length>30000||hypWords.Length>30000)throw new Problem("Benchmark cases must have at most 30,000 words. Divide longer meetings into reference utterances.");
        int wordErrors=Distance(words,hypWords);string characters=normalRef.Replace(" ",""),hypCharacters=normalHyp.Replace(" ","");
        int characterErrors=CharacterDistance(characters,hypCharacters);
        var result=new BenchmarkResult{Case=sample.Id,Language=sample.Language,Normalization=sample.NormalizeDarija?"NFKC/lower/punctuation + optional Arabic diacritics/alif normalization":"NFKC/lower/punctuation",ReferenceWords=words.Length,WordErrors=wordErrors,ReferenceCharacters=characters.Length,CharacterErrors=characterErrors,Wer=words.Length==0?(double?)null:wordErrors/(double)words.Length,Cer=characters.Length==0?(double?)null:characterErrors/(double)characters.Length};
        if(normalRef.Length==0&&normalHyp.Length>0)result.HallucinatedSegments=hypothesis.Segments.Count(s=>!String.IsNullOrWhiteSpace(s.Text));
        if(sample.TechnicalTerms.Count>0)result.TechnicalRecall=sample.TechnicalTerms.Count(t=>text.IndexOf(t,StringComparison.OrdinalIgnoreCase)>=0)/(double)sample.TechnicalTerms.Count;
        var actual=MeetingIntelligence.CriticalTokens(text);var expected=MeetingIntelligence.CriticalTokens(reference);int matched=actual.Count(v=>expected.Contains(v,StringComparer.OrdinalIgnoreCase));
        result.CriticalValuePrecision=actual.Count==0?(double?)null:matched/(double)actual.Count;result.CriticalValueRecall=expected.Count==0?(double?)null:expected.Count(v=>actual.Contains(v,StringComparer.OrdinalIgnoreCase))/(double)expected.Count;
        double total=0,correct=0;
        foreach(var span in sample.Languages){
            bool speech=false;for(double at=span.Start;at<span.End;at+=.25){double length=Math.Min(.25,span.End-at);total+=length;var segment=hypothesis.Segments.FirstOrDefault(s=>s.Start<=at&&s.End>at);if(segment!=null){speech=true;if(String.Equals(segment.Language,span.Language,StringComparison.OrdinalIgnoreCase))correct+=length;}}
            if(!speech)result.MissingSpeechSpans++;
        }
        result.LanguageTimeAccuracy=total==0?(double?)null:correct/total;
        if(report!=null){
            result.UnsupportedFacts=report.Facts.Count(f=>f.Flags.Any(flag=>flag.Contains("Unsupported")||flag.Contains("does not match")||flag.Contains("unsupported")));
            if(sample.ExpectedFacts.Count>0){
                int found=0,ownerCorrect=0,deadlineCorrect=0,owners=0,deadlines=0;
                foreach(var fact in sample.ExpectedFacts){var match=report.Facts.FirstOrDefault(f=>Normalize(f.Description,false).Contains(Normalize(fact.Key,false))&&(String.IsNullOrEmpty(fact.Status)||f.Status==fact.Status));if(match!=null)found++;
                    if(fact.Owner!=null){owners++;if(match!=null&&String.Equals(match.Owner,fact.Owner,StringComparison.OrdinalIgnoreCase))ownerCorrect++;}
                    if(fact.Deadline!=null){deadlines++;if(match!=null&&String.Equals(match.Deadline,fact.Deadline,StringComparison.OrdinalIgnoreCase))deadlineCorrect++;}
                    if(match!=null){if(!String.Equals(match.Owner,fact.Owner,StringComparison.OrdinalIgnoreCase))result.IncorrectOwners++;if(!String.Equals(match.Deadline,fact.Deadline,StringComparison.OrdinalIgnoreCase))result.IncorrectDeadlines++;}
                }
                result.FactAnnotationRecall=found/(double)sample.ExpectedFacts.Count;result.FactAnnotationPrecision=report.Facts.Count==0?(double?)null:report.Facts.Count(f=>sample.ExpectedFacts.Any(e=>Normalize(f.Description,false).Contains(Normalize(e.Key,false))&&(String.IsNullOrEmpty(e.Status)||e.Status==f.Status)))/(double)report.Facts.Count;
                result.OwnerAccuracy=owners==0?(double?)null:ownerCorrect/(double)owners;result.DeadlineAccuracy=deadlines==0?(double?)null:deadlineCorrect/(double)deadlines;
            }
        }return result;
    }
    // Long character sequences use exact line/utterance blocks when possible; cap a single-case quadratic workload.
    static int CharacterDistance(string reference,string hypothesis){if(reference.Length>80000||hypothesis.Length>80000)throw new Problem("CER input exceeds 80,000 characters. Split the corpus into utterance cases.");return Distance(reference.ToCharArray(),hypothesis.ToCharArray());}
    internal static TranscriptDocument Transcript(string path){
        if(Path.GetExtension(path).Equals(".json",StringComparison.OrdinalIgnoreCase))return MeetingFiles.Read<TranscriptDocument>(path);
        return new TranscriptDocument{Segments=new List<TranscriptSegment>{new TranscriptSegment{Id="text",Text=File.ReadAllText(path,Encoding.UTF8),Language="unknown"}}};
    }
    static string Resolve(string root,string path){return String.IsNullOrWhiteSpace(path)?null:Path.GetFullPath(Path.IsPathRooted(path)?path:Path.Combine(root,path));}
    internal static int Run(string[] args){
        string output=null;
        try{
            if(args.Length!=3)throw new Problem("Usage: HarvestQuickTrack.exe --benchmark manifest.json output-folder");string manifestPath=Path.GetFullPath(args[1]);output=Path.GetFullPath(args[2]);Directory.CreateDirectory(output);var manifest=MeetingFiles.Read<BenchmarkManifest>(manifestPath);string root=Path.GetDirectoryName(manifestPath);
            if(manifest==null||manifest.Cases==null||manifest.Cases.Count==0)throw new Problem("The benchmark manifest needs authorized local cases and references.");
            Workspace workspace=manifest.Runs.Count>0?Store.Load():new Workspace();var results=new List<BenchmarkResult>();
            foreach(var sample in manifest.Cases){
                string reference=File.ReadAllText(Resolve(root,sample.Reference),Encoding.UTF8);var profiles=manifest.Runs.Count>0?manifest.Runs:new List<BenchmarkProfile>{new BenchmarkProfile{Name="Existing hypothesis"}};
                foreach(var profile in profiles){
                    BenchmarkResult result;
                    try{
                        TranscriptDocument transcript;MeetingReport report=null;MeetingJob job=null;InstalledModel asr=null,llm=null;
                        if(manifest.Runs.Count>0){
                            asr=MeetingModels.Selected(workspace,profile.AsrModel,"ASR");llm=profile.AsrOnly?null:MeetingModels.Selected(workspace,profile.LlmModel,"LLM");var settings=MeetingFiles.Json.Deserialize<MeetingSettings>(MeetingFiles.Json.Serialize(workspace.Meeting));settings.AutoTuneThreads=false;settings.Threads=Math.Max(1,Math.Min(Environment.ProcessorCount,profile.Threads));settings.Context=profile.Context;settings.SegmentSeconds=profile.SegmentSeconds;settings.EnableOcr=false;
                            string encoder=RecordingProfile.FindEncoder(workspace.Recording.EncoderPath),file=Resolve(root,sample.Audio),id=Guid.NewGuid().ToString("N"),folder=Path.Combine(output,id.Substring(0,8));
                            double seconds=RecorderTools.Duration(encoder,file,CancellationToken.None).GetAwaiter().GetResult();var recording=new RecordingItem{Id=id,File=file,Imported=true,Seconds=seconds,Mode=RecordingMode.Audio,Meeting=new MeetingMetadata{Title=sample.Id}};
                            job=new MeetingJob{Id=id,RecordingId=id,Folder=folder,Seconds=seconds,AsrModel=asr.Id,LlmModel=llm==null?null:llm.Id,AsrOnly=profile.AsrOnly,OutputLanguage=profile.OutputLanguage,DocumentType="Technical meeting report"};
                            new MeetingPipeline().Run(recording,job,settings,asr,llm,workspace.Dictionary,encoder,CancellationToken.None,()=>{}).GetAwaiter().GetResult();transcript=MeetingFiles.Corrected(job);if(job.ReportVersion>0)report=MeetingFiles.Report(job);
                        }else{transcript=Transcript(Resolve(root,sample.Hypothesis));if(!String.IsNullOrWhiteSpace(sample.Report))report=MeetingFiles.Read<MeetingReport>(Resolve(root,sample.Report));}
                        result=Score(sample,reference,transcript,report);result.Profile=profile.Name;
                        if(job!=null){result.Duration=job.Seconds;result.WallSeconds=job.ElapsedSeconds;result.RealTimeFactor=job.Seconds>0?job.ElapsedSeconds/job.Seconds:(double?)null;result.PeakRamMb=job.PeakRamMb;result.ModelHash=asr.Hash;result.ReportModelHash=llm==null?null:llm.Hash;result.ModelBytes=asr.Bytes+(llm==null?0:llm.Bytes);result.CpuSeconds=job.CpuSeconds;result.PeakCpuPercent=job.PeakCpuPercent;}
                    }catch(Exception e){result=new BenchmarkResult{Case=sample.Id,Profile=profile.Name,Error=e is Problem?e.Message:"Benchmark case failed; verify its local inputs and runtimes."};}
                    results.Add(result);MeetingFiles.Write(Path.Combine(output,"results.json"),new{Created=DateTimeOffset.Now.ToString("o"),AccuracyClaim="Measured only on the supplied corpus; no general accuracy guarantee",Hardware=LocalHardware.Read(output),Results=results});
                }
            }
            var csv=new StringBuilder("Case,Profile,WER,CER,TechnicalRecall,CriticalPrecision,CriticalRecall,LanguageTimeAccuracy,FactRecall,FactPrecision,OwnerAccuracy,DeadlineAccuracy,HallucinatedSegments,MissingSpeechSpans,Seconds,WallSeconds,RTF,PeakRamMB,CPUSeconds,PeakCPUPercent,ModelBytes,Error\r\n");
            foreach(var r in results)csv.AppendLine(String.Join(",",new object[]{r.Case,r.Profile,r.Wer,r.Cer,r.TechnicalRecall,r.CriticalValuePrecision,r.CriticalValueRecall,r.LanguageTimeAccuracy,r.FactAnnotationRecall,r.FactAnnotationPrecision,r.OwnerAccuracy,r.DeadlineAccuracy,r.HallucinatedSegments,r.MissingSpeechSpans,r.Duration,r.WallSeconds,r.RealTimeFactor,r.PeakRamMb,r.CpuSeconds,r.PeakCpuPercent,r.ModelBytes,r.Error}.Select(v=>Csv(Convert.ToString(v,CultureInfo.InvariantCulture)))));
            File.WriteAllText(Path.Combine(output,"results.csv"),csv.ToString(),MeetingFiles.Utf8);return results.Any(r=>r.Error!=null)?1:0;
        }catch(Exception e){if(output!=null)MeetingFiles.Write(Path.Combine(output,"error.json"),new{Error=e is Problem?e.Message:"Benchmark failed. Check the local manifest and reference files."});return 1;}
    }
    static string Csv(string value){return "\""+(value??"").Replace("\"","\"\"")+"\"";}
    internal static List<string[]> ReadCsv(string text){
        var rows=new List<string[]>();var row=new List<string>();var field=new StringBuilder();bool quoted=false;
        for(int i=0;i<text.Length;i++){char c=text[i];if(c=='"'){if(quoted&&i+1<text.Length&&text[i+1]=='"'){field.Append('"');i++;}else quoted=!quoted;}
            else if(!quoted&&(c==','||c=='\n')){row.Add(field.ToString().TrimEnd('\r'));field.Clear();if(c=='\n'){rows.Add(row.ToArray());row.Clear();}}else field.Append(c);}
        if(quoted)throw new Problem("Unclosed CSV quotation.");if(field.Length>0||row.Count>0){row.Add(field.ToString().TrimEnd('\r'));rows.Add(row.ToArray());}return rows;
    }
    internal static List<DictionaryEntry> ImportDictionary(string path){
        if(new FileInfo(path).Length>16000000)throw new Problem("Dictionary imports are limited to 16 MB.");
        if(Path.GetExtension(path).Equals(".json",StringComparison.OrdinalIgnoreCase)){var entries=MeetingFiles.Read<List<DictionaryEntry>>(path);if(entries==null||entries.Any(e=>String.IsNullOrWhiteSpace(e.Term)||String.IsNullOrWhiteSpace(e.Alias)))throw new Problem("Every dictionary entry needs Term and Alias.");return entries;}
        var rows=ReadCsv(File.ReadAllText(path,Encoding.UTF8));if(rows.Count<2)throw new Problem("CSV needs a Term,Alias,Project header and data rows.");var header=rows[0].Select(h=>h.Trim('\ufeff').ToLowerInvariant()).ToList();int term=header.IndexOf("term"),alias=header.IndexOf("alias"),project=header.IndexOf("project");
        if(term<0||alias<0)throw new Problem("CSV header must contain Term and Alias.");var output=new List<DictionaryEntry>();foreach(var row in rows.Skip(1)){if(row.Length<=Math.Max(term,alias)||String.IsNullOrWhiteSpace(row[term])||String.IsNullOrWhiteSpace(row[alias]))continue;output.Add(new DictionaryEntry{Term=row[term],Alias=row[alias],Project=project>=0&&row.Length>project?row[project]:null});}return output;
    }
}
