using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

sealed class ReportRequest<T> where T:class {
    internal string Data,Path;
    internal T Result;
}

static class MeetingReportRequests {
    internal static async Task Run<T>(List<ReportRequest<T>> requests,string instruction,string schema,int groupSize,
        IReportSession session,IMeetingWriter fallback,InstalledModel model,MeetingSettings settings,string folder,
        Func<T,bool> valid,Action<int> progress,Action<LocalProcessResult> resources,CancellationToken token,Func<string,T,bool> belongs=null) where T:class {
        var pending=new List<ReportRequest<T>>();
        foreach(var request in requests){
            token.ThrowIfCancellationRequested();
            if(File.Exists(request.Path)){
                try{request.Result=MeetingFiles.Read<T>(request.Path);}catch(ArgumentException){request.Result=null;}catch(InvalidOperationException){request.Result=null;}
                if(valid(request.Result))continue;
            }
            pending.Add(request);
        }
        int done=requests.Count-pending.Count;
        if(schema==MeetingIntelligence.SemanticSchema)
            instruction+=" Give the decisive detail in at most 12 words per Reason. Omit restatements of the claim.";
        string grouped=instruction+" Each input is a separate group keyed by ID. Apply the instructions independently to each group using only its own data. Return a separate result under every matching ID.";
        for(int i=0;i<pending.Count;){
            token.ThrowIfCancellationRequested();
            progress(done);
            int count=session==null?1:Math.Min(groupSize,pending.Count-i);
            Dictionary<string,T> results=null;
            while(count>1){
                var inputs=new Dictionary<string,string>();var properties=new Dictionary<string,object>();
                for(int n=0;n<count;n++){
                    string key="G"+(n+1);
                    inputs[key]=pending[i+n].Data;properties[key]=MeetingFiles.Json.DeserializeObject(schema);
                }
                string data=MeetingFiles.Json.Serialize(inputs);
                if(await session.Fits(grouped,data,token)){
                    string shape=MeetingFiles.Json.Serialize(new{type="object",properties=properties,required=inputs.Keys.ToArray(),additionalProperties=false});
                    string json=await session.Complete(grouped,data,shape,token);
                    if(json!=null){
                        try{results=MeetingFiles.Json.Deserialize<Dictionary<string,T>>(json);}catch(ArgumentException){}catch(InvalidOperationException){}
                        if(results!=null&&results.Count==count&&inputs.Keys.All(k=>results.ContainsKey(k)&&valid(results[k])&&(belongs==null||belongs(inputs[k],results[k]))))break;
                    }
                }
                results=null;count/=2;
            }
            for(int n=0;n<count;n++){
                var request=pending[i+n];
                if(results!=null)request.Result=results["G"+(n+1)];
                else{
                    string json=session==null?await fallback.Json(instruction,request.Data,schema,model,settings,folder,token,resources):await session.Complete(instruction,request.Data,schema,token);
                    if(String.IsNullOrWhiteSpace(json))throw new Problem("The local report model reached the output limit. Increase the maximum generated tokens and resume.");
                    request.Result=MeetingFiles.Json.Deserialize<T>(json);
                    if(!valid(request.Result))throw new Problem("The local model returned an incomplete evidence result.");
                }
                token.ThrowIfCancellationRequested();MeetingFiles.Write(request.Path,request.Result);done++;
            }
            i+=count;
        }
        progress(done);
    }
    internal static bool ValidCheck(SemanticResult check){
        return check!=null&&new[]{"supported","unsupported","uncertain"}.Contains(check.Verdict)&&!String.IsNullOrWhiteSpace(check.Reason);
    }
}

