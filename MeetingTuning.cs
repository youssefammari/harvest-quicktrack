using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

static class MeetingCpu {
    internal static int[] Candidates(int ceiling){
        int maximum=Math.Max(1,Math.Min(ceiling,Environment.ProcessorCount));
        return new[]{4,6,8,maximum}.Where(t=>t<=maximum).Distinct().OrderBy(t=>t).ToArray();
    }
    internal sealed class Choice {public int Threads,Batch;}
    internal static async Task<Choice> Select(string runtime,InstalledModel model,MeetingSettings settings,bool longJob,
        Func<int[],Task<Choice>> measure,Action<string> stage,CancellationToken token){
        var fallback=new Choice{Threads=settings.Threads,Batch=settings.Threads};
        var candidates=Candidates(settings.Threads);
        if(!settings.AutoTuneThreads||candidates.Length<2||!File.Exists(runtime))return fallback;
        string key=String.Join("|",Environment.MachineName,Environment.ProcessorCount,model.Hash,runtime,File.GetLastWriteTimeUtc(runtime).Ticks,settings.Threads);
        string path=Path.Combine(Store.Root,"CpuTuning","v1-"+MeetingFiles.HashText(key)+".json");
        if(File.Exists(path)){
            try{var saved=MeetingFiles.Read<Choice>(path);if(saved!=null&&candidates.Contains(saved.Threads)&&candidates.Contains(saved.Batch))return saved;}
            catch(IOException){}catch(ArgumentException){}catch(InvalidOperationException){}
        }
        if(!longJob)return fallback;
        stage("Measuring CPU threads for "+model.Id+" (once on this laptop)");
        Choice winner;
        try{winner=await measure(candidates);}catch(Problem){return fallback;}
        token.ThrowIfCancellationRequested();
        if(winner==null)return fallback;
        try{MeetingFiles.Write(path,winner);}catch(IOException){}catch(UnauthorizedAccessException){}
        return winner;
    }
    internal sealed class BenchRow {public int n_threads,n_prompt,n_gen;public double avg_ts;}
    internal static async Task<Choice> Benchmark(string exe,string model,int[] candidates,bool lowPriority,CancellationToken token){
        var args=new[]{"-m",model,"-ngl","0","-t",String.Join(",",candidates),"-p","64","-n","12","-r","2","-o","json"};
        var run=await LocalProcess.Run(exe,args,token,lowPriority,Path.GetDirectoryName(exe));
        List<BenchRow> rows;
        try{rows=MeetingFiles.Json.Deserialize<List<BenchRow>>(run.Output);}catch(ArgumentException){return null;}catch(InvalidOperationException){return null;}
        if(rows==null)return null;
        var valid=rows.Where(r=>r!=null&&candidates.Contains(r.n_threads)&&r.avg_ts>0).ToList();
        var prompt=valid.Where(r=>r.n_prompt>0&&r.n_gen==0).OrderByDescending(r=>r.avg_ts).FirstOrDefault();
        var generation=valid.Where(r=>r.n_gen>0&&r.n_prompt==0).OrderByDescending(r=>r.avg_ts).FirstOrDefault();
        return prompt==null||generation==null?null:new Choice{Threads=generation.n_threads,Batch=prompt.n_threads};
    }
}

interface IReportSession {
    Task<bool> Fits(string instructions,string data,CancellationToken token);
    Task<string> Complete(string instructions,string data,string schema,CancellationToken token);
}

// A persistent model must also exit if the desktop process is closed forcibly.
static class ReportProcessLifetime {
    [StructLayout(LayoutKind.Sequential)]struct Limits {
        public long ProcessTime,JobTime;
        public uint Flags;
        public UIntPtr MinWorkingSet,MaxWorkingSet;
        public uint ActiveProcesses;
        public UIntPtr Affinity;
        public uint Priority,Scheduling;
    }
    [StructLayout(LayoutKind.Sequential)]struct ExtendedLimits {
        public Limits Basic;
        public ulong ReadOps,WriteOps,OtherOps,ReadBytes,WriteBytes,OtherBytes;
        public UIntPtr ProcessMemory,JobMemory,PeakProcessMemory,PeakJobMemory;
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern SafeFileHandle CreateJobObject(IntPtr attributes,string name);
    [DllImport("kernel32.dll")]static extern bool SetInformationJobObject(SafeFileHandle job,int type,ref ExtendedLimits info,int size);
    [DllImport("kernel32.dll")]static extern bool AssignProcessToJobObject(SafeFileHandle job,IntPtr process);
    internal static SafeFileHandle Attach(Process process){
        var job=CreateJobObject(IntPtr.Zero,null);
        var limits=new ExtendedLimits{Basic=new Limits{Flags=0x2000}};
        if(!job.IsInvalid&&SetInformationJobObject(job,9,ref limits,Marshal.SizeOf(typeof(ExtendedLimits)))&&AssignProcessToJobObject(job,process.Handle))return job;
        job.Dispose();throw new Problem("Windows could not attach the report worker to QuickTrack.");
    }
}

sealed class ReportSession:IDisposable,IReportSession {
    readonly HttpClient http=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false,UseCookies=false}){Timeout=Timeout.InfiniteTimeSpan};
    readonly Process process=new Process();
    readonly Action<LocalProcessResult> resources;
    readonly TaskCompletionSource<int> listening=new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly Stopwatch watch=Stopwatch.StartNew();
    double previousCpu,previousWall,peakCpu;
    readonly int context,output;
    bool started;
    SafeFileHandle lifetime;
    ReportSession(MeetingSettings settings,Action<LocalProcessResult> resources){
        this.resources=resources;context=Math.Max(2048,Math.Min(16384,settings.Context));output=Math.Max(256,Math.Min(settings.MaxOutputTokens,context/2));
    }
    internal static async Task<ReportSession> Open(InstalledModel model,MeetingSettings settings,bool longJob,Action<string> stage,Action<LocalProcessResult> resources,CancellationToken token){
        string exe=MeetingModels.ReportHelper(settings,"llama-server.exe",token);
        if(exe==null)return null;
        string bench=Path.Combine(Path.GetDirectoryName(exe),"llama-bench.exe");
        var threads=await MeetingCpu.Select(bench,model,settings,longJob,c=>MeetingCpu.Benchmark(bench,model.Path,c,settings.LowPriority,token),stage,token);
        stage("Loading local report model");
        var session=new ReportSession(settings,resources);
        try{await session.Start(exe,model.Path,settings.LowPriority,threads,token);return session;}
        catch(OperationCanceledException){session.Dispose();throw;}
        catch(Exception e){session.Dispose();if(!(e is Problem||e is HttpRequestException||e is System.ComponentModel.Win32Exception||e is IOException))throw;
            stage("Using local report command-line runtime");return null;}
    }
    async Task Start(string exe,string model,bool low,MeetingCpu.Choice threads,CancellationToken token){
        string key=Guid.NewGuid().ToString("N");
        var args=new[]{"-m",model,"--offline","--host","127.0.0.1","--port","0","--api-key",key,"--no-webui","--no-slots","--no-warmup","-np","1","-cram","0","-ngl","0","-c",context.ToString(),"-t",threads.Threads.ToString(),"-tb",threads.Batch.ToString()};
        process.StartInfo=LocalProcess.StartInfo(exe,args,Path.GetDirectoryName(exe));
        DataReceivedEventHandler inspect=(sender,line)=>{
            if(line.Data==null||listening.Task.IsCompleted)return;
            var m=Regex.Match(line.Data,@"listening on http://(?:localhost|127\.0\.0\.1):(\d+)");
            if(m.Success)listening.TrySetResult(Int32.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture));
        };
        process.OutputDataReceived+=inspect;process.ErrorDataReceived+=inspect;
        token.ThrowIfCancellationRequested();started=process.Start();
        lifetime=ReportProcessLifetime.Attach(process);
        try{if(low)process.PriorityClass=ProcessPriorityClass.BelowNormal;}catch(System.ComponentModel.Win32Exception){}
        process.BeginErrorReadLine();process.BeginOutputReadLine();
        while(!listening.Task.IsCompleted){
            if(process.HasExited||watch.Elapsed.TotalMinutes>5)throw new Problem("Local report runtime could not start.");
            await Task.Delay(100,token);
        }
        http.BaseAddress=new Uri("http://127.0.0.1:"+await listening.Task+"/");
        http.DefaultRequestHeaders.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",key);
        while(true){
            token.ThrowIfCancellationRequested();
            if(process.HasExited||watch.Elapsed.TotalMinutes>5)throw new Problem("Local report model could not load.");
            using(var response=await http.GetAsync("health",token)){
                if(response.IsSuccessStatusCode)return;
                if((int)response.StatusCode!=503)throw new Problem("Local report runtime failed its readiness check.");
            }
            await Task.Delay(200,token);
        }
    }
    async Task<Dictionary<string,object>> Post(string endpoint,object payload,CancellationToken token){
        if(process.HasExited)throw new Problem("The local report runtime exited. Resume to reuse completed work.");
        using(var body=new StringContent(MeetingFiles.Json.Serialize(payload),Encoding.UTF8,"application/json"))
        using(var response=await http.PostAsync(endpoint,body,token)){
            double cpu=process.TotalProcessorTime.TotalSeconds,wall=watch.Elapsed.TotalSeconds;
            peakCpu=Math.Max(peakCpu,(cpu-previousCpu)/Math.Max(.001,wall-previousWall)/Environment.ProcessorCount*100);
            previousCpu=cpu;previousWall=wall;
            if(!response.IsSuccessStatusCode)throw new Problem("Local report runtime returned HTTP "+(int)response.StatusCode+". Resume to reuse completed work.");
            return MeetingFiles.Json.Deserialize<Dictionary<string,object>>(await response.Content.ReadAsStringAsync());
        }
    }
    public async Task<bool> Fits(string instructions,string data,CancellationToken token){
        var result=await Post("tokenize",new{content=LlamaMeetingWriter.Prompt(instructions,data),add_special=true,parse_special=true},token);
        var tokens=result["tokens"] as System.Collections.ICollection;
        return tokens!=null&&tokens.Count+output+16<=context;
    }
    public async Task<string> Complete(string instructions,string data,string schema,CancellationToken token){
        var result=await Post("completion",new{prompt=LlamaMeetingWriter.Prompt(instructions,data),json_schema=MeetingFiles.Json.DeserializeObject(schema),
            n_predict=output,temperature=0,seed=0,cache_prompt=true,id_slot=0},token);
        if(Convert.ToBoolean(result["truncated"])||Convert.ToString(result["stop_type"])=="limit")return null;
        return Convert.ToString(result["content"]);
    }
    public void Dispose(){
        http.Dispose();
        if(started){
            var stats=new LocalProcessResult();
            try{process.Refresh();stats.PeakBytes=process.PeakWorkingSet64;stats.CpuSeconds=process.TotalProcessorTime.TotalSeconds;}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
            try{if(!process.HasExited)process.Kill();process.WaitForExit();}catch(InvalidOperationException){}
            stats.Seconds=watch.Elapsed.TotalSeconds;stats.PeakCpuPercent=peakCpu;resources(stats);
        }
        if(lifetime!=null)lifetime.Dispose();
        process.Dispose();
    }
}

