using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

static class MeetingSpeechBatch {
    internal static async Task Run(List<PreparedSpeech> pending,InstalledModel model,MeetingSettings settings,Action<string> stage,
        Action<PreparedSpeech,List<TranscriptSegment>> save,Action<LocalProcessResult> resources,CancellationToken token){
        var voiced=pending.Where(c=>c.HasSpeech).ToList();
        foreach(var silent in pending.Where(c=>!c.HasSpeech)){token.ThrowIfCancellationRequested();save(silent,new List<TranscriptSegment>());}
        if(voiced.Count==0)return;
        var choice=await MeetingCpu.Select(MeetingModels.Runtime(settings,true),model,settings,voiced.Count>=24,async candidates=>{
            var sample=voiced[0];
            int fastest=candidates[0];double best=Double.MaxValue;
            foreach(int count in candidates){
                var watch=Stopwatch.StartNew();
                // Use the same audio at each setting. The last complete result is already usable.
                await Batch(new List<PreparedSpeech>{sample},model,settings,count,(c,rows)=>{},resources,token);
                if(watch.Elapsed.TotalSeconds<best){best=watch.Elapsed.TotalSeconds;fastest=count;}
            }
            save(sample,WhisperAsr.Parse(File.ReadAllText(sample.Json),sample,settings));voiced.RemoveAt(0);
            return new MeetingCpu.Choice{Threads=fastest,Batch=fastest};
        },stage,token);
        int index=0;
        bool singleClipOnly=false;
        while(index<voiced.Count){
            var group=new List<PreparedSpeech>();int length=0;
            string language=voiced[index].LanguageOverride;
            while(index<voiced.Count&&voiced[index].LanguageOverride==language&&group.Count<48){
                var next=voiced[index];int size=next.Wave.Length+next.Json.Length+100;
                if(group.Count>0&&length+size>23000)break;
                group.Add(next);length+=size;index++;
            }
            stage("Transcribing speech clips with "+choice.Threads+" CPU threads");
            if(!singleClipOnly){
                try{await Batch(group,model,settings,choice.Threads,save,resources,token);continue;}
                catch(Problem){if(group.Count==1)throw;singleClipOnly=true;}
            }
            foreach(var clip in group.Where(c=>!c.Done)){
                token.ThrowIfCancellationRequested();
                await Batch(new List<PreparedSpeech>{clip},model,settings,choice.Threads,save,resources,token);
            }
        }
    }
    internal static async Task Batch(List<PreparedSpeech> clips,InstalledModel model,MeetingSettings settings,int threads,
        Action<PreparedSpeech,List<TranscriptSegment>> save,Action<LocalProcessResult> resources,CancellationToken token){
        string suffix=".batch-"+Guid.NewGuid().ToString("N").Substring(0,10);
        var args=new List<string>{"-m",model.Path,"-l",String.IsNullOrEmpty(clips[0].LanguageOverride)?"auto":clips[0].LanguageOverride,
            "-t",threads.ToString(),"-ng","-ojf","-np","-bs","1","-bo","1","-mc","128"};
        var prefixes=clips.Select(c=>Path.ChangeExtension(c.Json,null)+suffix).ToArray();
        for(int i=0;i<clips.Count;i++)args.AddRange(new[]{"-f",clips[i].Wave,"-of",prefixes[i]});
        int next=0;
        Action<bool> collect=final=>{
            while(next<clips.Count){
                string path=prefixes[next]+".json";
                if(!File.Exists(path))break;
                List<TranscriptSegment> rows;
                try{
                    string json;
                    using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.None))
                    using(var reader=new StreamReader(stream))json=reader.ReadToEnd();
                    rows=WhisperAsr.Parse(json,clips[next],settings);
                }catch(IOException){if(final)throw;break;}catch(ArgumentException){if(final)throw;break;}catch(Problem){if(final)throw;break;}
                if(File.Exists(clips[next].Json))File.Replace(path,clips[next].Json,null);else File.Move(path,clips[next].Json);
                save(clips[next],rows);next++;
            }
        };
        using(var cancel=CancellationTokenSource.CreateLinkedTokenSource(token)){
            var run=LocalProcess.Run(MeetingModels.Runtime(settings,true),args,cancel.Token,settings.LowPriority);
            try{
                while(!run.IsCompleted){await Task.WhenAny(run,Task.Delay(250));collect(false);}
                resources(await run);collect(true);
                if(next!=clips.Count)throw new Problem("Whisper did not finish every speech clip. Resume to continue from the last saved clip.");
            }finally{
                cancel.Cancel();try{run.GetAwaiter().GetResult();}catch(OperationCanceledException){}catch(Problem){}
                foreach(string prefix in prefixes){string path=prefix+".json";if(File.Exists(path))File.Delete(path);}
            }
        }
    }
}

