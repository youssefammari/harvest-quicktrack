using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

sealed class ModelPackage {
    public string ProjectorId;
    public string Id,Name,Role,Backend,Url,File,Hash,Revision,License,Entry;
    public long Bytes;
    public override string ToString(){return Name+" · "+(Bytes/1048576.0).ToString("0")+" MB · "+License;}
}
static class MeetingModels {
    const string WhisperRevision="5359861c739e955e79d9a303bcbc70fb988958b1";
    internal static readonly ModelPackage[] Catalog={
        Whisper("whisper-base-q5","Whisper Base Q5 (multilingual)","ggml-base-q5_1.bin",59707625,"422f1ae452ade6f30a004d7e5c6a43195e4433bc370bf23fac9cc591f01a8898"),
        Whisper("whisper-small-q5","Whisper Small Q5 (provisional default)","ggml-small-q5_1.bin",190085487,"ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb"),
        Whisper("whisper-large-turbo-q5","Whisper Large v3 Turbo Q5","ggml-large-v3-turbo-q5_0.bin",574041195,"394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2"),
        Qwen("qwen3-1.7b-q4","Qwen3 1.7B Q4","ggml-org/Qwen3-1.7B-GGUF","daeb8e2d528a760970442092f6bf1e55c3b659eb","Qwen3-1.7B-Q4_K_M.gguf",1282439264,"d2387ca2dbfee2ffabce7120d3770dadca0b293052bc2f0e138fdc940d9bc7b5"),
        Qwen("qwen3-4b-q4","Qwen3 4B Q4 (provisional default)","Qwen/Qwen3-4B-GGUF","bc640142c66e1fdd12af0bd68f40445458f3869b1","Qwen3-4B-Q4_K_M.gguf",2497280256,"7485fe6f11af29433bc51cab58009521f205840f5b4ae3a32fa7f92e8534fdf5"),
        Qwen("qwen3-8b-q4","Qwen3 8B Q4","Qwen/Qwen3-8B-GGUF","7c41481f57cb95916b40956ab2f0b139b296d974","Qwen3-8B-Q4_K_M.gguf",5027783488,"d98cdcbd03e17ce47681435b5150e34c1417f50b5c0019dd560e4882c5745785"),
        Fihria("fihria-0.6b","fihrIA Darija 0.6B Q4 (experimental)","0.6b","9214202587e33a5d26772567df96ab529b5e5343","fihria-asr-0.6b-Q4_K_M.gguf",342106720,"1d73087f5eb6089dd232dcd4e5678871ea1344529b462e76b9d206c1f38b2e8d",false),
        Fihria("fihria-0.6b-projector","fihrIA 0.6B audio projector (required)","0.6b","9214202587e33a5d26772567df96ab529b5e5343","mmproj-fihria-asr-0.6b-BF16.gguf",378575520,"2391de296c0ae41d578a3eb9f946e81c245ea52043d9edbb0cb1075e5095ef35",true),
        Fihria("fihria-1.7b","fihrIA Darija 1.7B Q4 (experimental)","1.7b","954aa95cfc17651e02970357950528c01bfc7fb6","fihria-asr-1.7b-Q4_K_M.gguf",999944608,"f7cd488acee8dc3379bf51dedae0e698a7388b44d94e3b327ed22fd839b3850e",false),
        Fihria("fihria-1.7b-projector","fihrIA 1.7B audio projector (required)","1.7b","954aa95cfc17651e02970357950528c01bfc7fb6","mmproj-fihria-asr-1.7b-BF16.gguf",641773952,"63be5803069b43c290e03b78833e81c2343c75cde5969c6370b826a3341fd65a",true),
        new ModelPackage{Id="whisper-runtime",Name="whisper.cpp CPU runtime v1.9.2",Role="Runtime",Backend="whisper.cpp",File="whisper-v1.9.2.zip",Entry="whisper-cli.exe",Bytes=8194445,Hash="49dcc16de826f20bd53d44f947a1ae49dfa81f86cad67a64d80820cb192d674a",Revision="v1.9.2",License="MIT",Url="https://github.com/ggml-org/whisper.cpp/releases/download/v1.9.2/whisper-bin-x64.zip"},
        new ModelPackage{Id="llama-runtime",Name="llama.cpp CPU runtime b13808",Role="Runtime",Backend="llama.cpp",File="llama-b13808.zip",Entry="llama-completion.exe",Bytes=27822331,Hash="65df36799cc76530435caafa40027d8ab3b4a4d165e29102c09846734619701a",Revision="b13808",License="MIT",Url="https://github.com/ggml-org/llama.cpp/releases/download/b13808/llama-b13808-bin-win-cpu-x64.zip"}
    };
    static ModelPackage Whisper(string id,string name,string file,long size,string hash){return new ModelPackage{Id=id,Name=name,Role="ASR",Backend="whisper.cpp",File=file,Bytes=size,Hash=hash,Revision=WhisperRevision,License="MIT",Url="https://huggingface.co/ggerganov/whisper.cpp/resolve/"+WhisperRevision+"/"+file};}
    static ModelPackage Qwen(string id,string name,string repo,string revision,string file,long size,string hash){return new ModelPackage{Id=id,Name=name,Role="LLM",Backend="llama.cpp",File=file,Bytes=size,Hash=hash,Revision=revision,License="Apache-2.0",Url="https://huggingface.co/"+repo+"/resolve/"+revision+"/"+file};}
    static ModelPackage Fihria(string id,string name,string sizeName,string revision,string file,long size,string hash,bool projector){return new ModelPackage{Id=id,Name=name,Role=projector?"ASR projector":"ASR",Backend="fihria-mtmd",ProjectorId=projector?null:id+"-projector",File=file,Bytes=size,Hash=hash,Revision=revision,License="Apache-2.0",Url="https://huggingface.co/fihriaLab/fihrIA-ASR-"+sizeName.ToUpperInvariant()+"-GGUF/resolve/"+revision+"/"+file};}
    internal static string Runtime(MeetingSettings settings,bool whisper){
        string configured=whisper?settings.WhisperPath:settings.LlamaPath;
        if(!String.IsNullOrWhiteSpace(configured))return Path.GetFullPath(configured);
        string folder=Path.Combine(settings.ModelFolder,whisper?"whisper-runtime":"llama-runtime");
        return Path.Combine(folder,whisper?"whisper-cli.exe":"llama-completion.exe");
    }
    internal static string ReportHelper(MeetingSettings settings,string name,CancellationToken token){
        string directory=Path.GetDirectoryName(Runtime(settings,false));
        string path=Path.Combine(directory,name);
        if(File.Exists(path))return path;
        if(!String.IsNullOrWhiteSpace(settings.LlamaPath)||!Directory.Exists(directory))return null;
        var package=Catalog.First(p=>p.Id=="llama-runtime");
        string archivePath=Path.Combine(settings.ModelFolder,package.File);
        if(!File.Exists(archivePath))return null;
        try{
            using(var stream=File.OpenRead(archivePath)){
                if(stream.Length!=package.Bytes)return null;
                using(var sha=System.Security.Cryptography.SHA256.Create())
                    if(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant()!=package.Hash)return null;
                stream.Position=0;
                using(var archive=new ZipArchive(stream,ZipArchiveMode.Read)){
                    foreach(var entry in archive.Entries.Where(e=>e.Name=="llama-server.exe"||e.Name=="llama-bench.exe")){
                        token.ThrowIfCancellationRequested();
                        string dest=Path.Combine(directory,entry.Name);
                        if(File.Exists(dest))continue;
                        string temp=dest+"."+Guid.NewGuid().ToString("N")+".tmp";
                        try{
                            using(var input=entry.Open())using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write))input.CopyTo(output);
                            File.Move(temp,dest);
                        }finally{if(File.Exists(temp))File.Delete(temp);}
                    }
                }
            }
        }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
        return File.Exists(path)?path:null;
    }
    internal static InstalledModel Selected(Workspace s,string id,string role){
        var model=s.Models.FirstOrDefault(m=>m.Id==id && m.Role==role);
        if(model==null||!File.Exists(model.Path))throw new Problem("Install or import the selected "+role+" model in Model manager.");
        if(model.Backend=="fihria-mtmd"&&model.Role=="ASR"){
            var projector=s.Models.FirstOrDefault(m=>m.Id==model.ProjectorId&&m.Role=="ASR projector");if(projector==null||!File.Exists(projector.Path))throw new Problem("Install the matching fihrIA audio projector for this model size first.");
            model.ProjectorPath=projector.Path;model.ProjectorHash=projector.Hash;model.ProjectorBytes=projector.Bytes;
        }return model;
    }
    internal static async Task Verify(InstalledModel model,CancellationToken token){
        if(model==null||!File.Exists(model.Path))throw new Problem("Install or import the selected local model first.");
        string hash=await Task.Run(()=>{token.ThrowIfCancellationRequested();return MeetingFiles.Hash(model.Path);},token);
        if(hash!=model.Hash)throw new Problem("The local model changed or failed its checksum. Reimport it before processing.");
        if(model.ProjectorPath!=null&&await Task.Run(()=>MeetingFiles.Hash(model.ProjectorPath),token)!=model.ProjectorHash)throw new Problem("The local audio projector failed its checksum. Reimport the matching package.");
    }
    internal static async Task<InstalledModel> Import(ModelPackage package,string file,bool copy,MeetingSettings settings,CancellationToken token){
        if(!File.Exists(file))throw new Problem("Choose an existing local model or runtime archive.");
        if(new FileInfo(file).Length!=package.Bytes)throw new Problem("This file does not match the selected pinned package size.");
        string hash=await Task.Run(()=>MeetingFiles.Hash(file),token);
        if(hash!=package.Hash)throw new Problem("This file does not match the selected package checksum. Select the correct package.");
        string destination=file;
        Directory.CreateDirectory(settings.ModelFolder);
        if(copy){destination=Path.Combine(settings.ModelFolder,package.File);if(!String.Equals(Path.GetFullPath(file),Path.GetFullPath(destination),StringComparison.OrdinalIgnoreCase)){if(File.Exists(destination))throw new Problem("The destination already exists. Remove the installed package before replacing it.");File.Copy(file,destination,false);}}
        if(package.Role=="Runtime")destination=await Task.Run(()=>Extract(package,destination,settings,token),token);
        return new InstalledModel{Id=package.Id,Name=package.Name,Role=package.Role,Backend=package.Backend,ProjectorId=package.ProjectorId,Path=destination,Hash=package.Role=="Runtime"?MeetingFiles.Hash(destination):hash,Bytes=package.Role=="Runtime"?new FileInfo(destination).Length:package.Bytes,Revision=package.Revision,License=package.License,InstalledAt=DateTimeOffset.Now.ToString("o")};
    }
    internal static async Task<InstalledModel> Download(ModelPackage package,MeetingSettings settings,IProgress<int> progress,CancellationToken token){
        if(!Path.IsPathRooted(settings.ModelFolder))throw new Problem("Choose an absolute model folder.");
        Directory.CreateDirectory(settings.ModelFolder);
        var disk=new DriveInfo(Path.GetPathRoot(Path.GetFullPath(settings.ModelFolder)));
        if(disk.AvailableFreeSpace<package.Bytes+512L*1024*1024)throw new Problem("Not enough free space for this download and its temporary files.");
        string destination=Path.Combine(settings.ModelFolder,package.File),part=destination+"."+Guid.NewGuid().ToString("N")+".part";
        try{
            using(var http=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false}){Timeout=Timeout.InfiniteTimeSpan}){
                http.DefaultRequestHeaders.UserAgent.ParseAdd("HarvestQuickTrack/2.2.0");
                Uri uri=new Uri(package.Url);HttpResponseMessage response=null;
                for(int i=0;i<12;i++){
                    if(uri.Scheme!="https")throw new Problem("A package download redirected away from HTTPS.");
                    response=await http.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,token);
                    if(response.IsSuccessStatusCode)break;
                    if((int)response.StatusCode<300 || (int)response.StatusCode>=400 || response.Headers.Location==null){response.Dispose();throw new Problem("The package download is unavailable. Import an existing verified file instead.");}
                    uri=new Uri(uri,response.Headers.Location);response.Dispose();response=null;
                }
                if(response==null)throw new Problem("Too many package redirects.");
                using(response)using(var input=await response.Content.ReadAsStreamAsync())using(var output=new FileStream(part,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    byte[] block=new byte[131072];long count=0;int n,last=-1;
                    while((n=await input.ReadAsync(block,0,block.Length,token))>0){count+=n;if(count>package.Bytes)throw new Problem("Unexpected package size.");await output.WriteAsync(block,0,n,token);int current=(int)(count*100/package.Bytes);if(current!=last){progress.Report(current);last=current;}}
                    if(count!=package.Bytes)throw new Problem("The package download was incomplete.");
                }
            }
            if(await Task.Run(()=>MeetingFiles.Hash(part),token)!=package.Hash)throw new Problem("Package verification failed. The downloaded file was rejected.");
            token.ThrowIfCancellationRequested();if(File.Exists(destination))File.Replace(part,destination,null);else File.Move(part,destination);
            return await Import(package,destination,false,settings,token);
        }finally{if(File.Exists(part))File.Delete(part);}
    }
    static string Extract(ModelPackage package,string zip,MeetingSettings settings,CancellationToken token){
        string destination=Path.Combine(settings.ModelFolder,package.Id),temporary=destination+"-"+Guid.NewGuid().ToString("N");Directory.CreateDirectory(temporary);
        try{
            using(var stream=File.OpenRead(zip))using(var archive=new ZipArchive(stream,ZipArchiveMode.Read)){
                var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);long total=0;
                foreach(var entry in archive.Entries){
                    token.ThrowIfCancellationRequested();string name=entry.Name;
                    if(name!=package.Entry && !(package.Id=="llama-runtime"&&(name=="llama-mtmd-cli.exe"||name=="llama-server.exe"||name=="llama-bench.exe")) && !name.EndsWith(".dll",StringComparison.OrdinalIgnoreCase) && !name.StartsWith("LICENSE",StringComparison.OrdinalIgnoreCase))continue;
                    if(!names.Add(name)||entry.Length>300000000||total+entry.Length>700000000)throw new Problem("Unexpected runtime archive contents.");total+=entry.Length;
                    using(var input=entry.Open())using(var output=new FileStream(MeetingFiles.Inside(temporary,name),FileMode.CreateNew,FileAccess.Write))input.CopyTo(output);
                }
            }
            if(!File.Exists(Path.Combine(temporary,package.Entry)))throw new Problem("The archive does not contain the expected runtime.");
            if(Directory.Exists(destination))throw new Problem("The runtime is already installed. Remove it before reinstalling.");
            Directory.Move(temporary,destination);return Path.Combine(destination,package.Entry);
        }finally{if(Directory.Exists(temporary))Directory.Delete(temporary,true);}
    }
}
