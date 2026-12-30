using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;

class Problem:Exception {
    public int Status;
    public Problem(string safe,int status=0):base(safe){Status=status;}
}
class Named {
    public long id {get;set;}
    public string name {get;set;}
    public bool is_active {get;set;}
    public override string ToString(){return name;}
}
class DirectoryAccount:Named { public string product; }
class DirectoryResult { public List<DirectoryAccount> accounts; }
class Company {
    public bool memberDefaults;
    public string full_domain {get;set;}
    public bool wants_timestamp_timers {get;set;}
    public string week_start_day {get;set;}
}
class Assignment {
    public Named client,project;
    public List<TaskLink> task_assignments;
}
class TaskLink { public bool is_active; public Named task; }
class Page {
    public List<Assignment> project_assignments;
    public List<Entry> time_entries;
    public int? next_page;
}
class Entry {
    public long id;
    public Named client,project,task;
    public string spent_date,notes,timer_started_at,updated_at,started_time,ended_time;
    public bool is_running,is_locked;
    public double hours;
    public double? hours_without_timer;
    public string Key {get{return project.id+"/"+task.id;}}
    public double Total(DateTimeOffset now){
        DateTimeOffset start;
        if(is_running && DateTimeOffset.TryParse(timer_started_at,out start))
            return (hours_without_timer??0)+Math.Max(0,(now-start).TotalHours);
        if(is_running && !String.IsNullOrEmpty(started_time) && DateTimeOffset.TryParse(spent_date+" "+started_time,CultureInfo.InvariantCulture,DateTimeStyles.AssumeLocal,out start))
            return Math.Max(0,(now-start).TotalHours);
        return hours;
    }
}
class Harvest:IDisposable {
    readonly HttpClient http;
    const string DirectoryUrl="https://id.getharvest.com/api/v2/accounts";
    public string Account {get;private set;}
    List<DirectoryAccount> directory;
    public long User;
    public DateTime Retry=DateTime.MinValue;
    public Harvest(string account,string token,HttpMessageHandler test=null){
        Account=account;
        http=new HttpClient(test??new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false});
        http.BaseAddress=new Uri("https://api.harvestapp.com/v2/");
        http.Timeout=TimeSpan.FromSeconds(15);
        http.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",token);
        http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        http.DefaultRequestHeaders.UserAgent.ParseAdd("HarvestQuickTrack/1.6.0 (Windows desktop client)");
    }
    public void Dispose(){http.Dispose();}
    async Task<T> Call<T>(string path,string method="GET",object body=null) where T:class {
        if(Retry>DateTime.UtcNow)throw new Problem("Harvest rate limit. Waiting to retry.",429);
        using(var request=new HttpRequestMessage(new HttpMethod(method),path)){
            if(path!=DirectoryUrl)request.Headers.Add("Harvest-Account-Id",Account);
            if(body!=null)request.Content=new StringContent(Store.Json.Serialize(body),Encoding.UTF8,"application/json");
            using(var response=await http.SendAsync(request)){
                int code=(int)response.StatusCode;
                if(code==429)Retry=DateTime.UtcNow.Add(response.Headers.RetryAfter==null?TimeSpan.FromMinutes(2):response.Headers.RetryAfter.Delta??TimeSpan.FromMinutes(2));
                if(!response.IsSuccessStatusCode){
                    string msg=code==401?"Token rejected. Replace it in Preferences.":code==403?"Harvest denied access. Check your permissions and account ID.":code==429?"Harvest rate limit. Waiting to retry.":code==422?"Harvest rejected this entry. Check the date, task, notes and hours.":code==404?"Harvest record not found.":"Harvest returned HTTP "+code+".";
                    var step=path==DirectoryUrl?"Account discovery":path=="users/me"?"Harvest profile":path=="company"?"Company settings":path.Contains("project_assignments")?"Project assignments":"Time entries";
                    if(code==404 && path=="users/me")msg="Harvest could not load the current user.";
                    if(code==404 && path.Contains("project_assignments"))msg="Your profile loaded, but Harvest could not return your assigned projects.";
                    if(code==404 && path==DirectoryUrl)msg="Harvest ID lookup unavailable. Enter your numeric Harvest account ID.";
                    if(code==401)msg="Token rejected. Check that it is a current Harvest personal access token.";
                    Store.Log(step+" HTTP "+code);
                    throw new Problem(step+" (HTTP "+code+"). "+msg,code);
                }
                if(method=="DELETE")return null;
                return Store.Json.Deserialize<T>(await response.Content.ReadAsStringAsync());
            }
        }
    }
    async Task<List<DirectoryAccount>> Accounts(){
        if(directory==null){
            var result=await Call<DirectoryResult>(DirectoryUrl);
            if(result==null || result.accounts==null)throw new Problem("Harvest ID returned no account list. Enter the Harvest account ID manually.");
            directory=result.accounts.Where(a=>a.product=="harvest" && a.id>0).ToList();
        }
        return directory;
    }
    public async Task<Company> Verify(){
        directory=null;
        if(String.IsNullOrEmpty(Account)){
            var accounts=await Accounts();

            var choice=accounts.Count==1?accounts[0]:null;
            if(choice==null)throw new Problem("Enter the numeric account ID for your Harvest workspace from developer settings.");
            Account=choice.id.ToString(CultureInfo.InvariantCulture);
        }
        Problem profileError=null;
        try{User=(await Call<Named>("users/me")).id;}
        catch(Problem ex){
            if(ex.Status!=404)throw;
            profileError=ex;
        }
        if(profileError!=null){
            var accounts=await Accounts();
            if(!accounts.Any(a=>a.id.ToString(CultureInfo.InvariantCulture)==Account))
                throw new Problem("This ID is not a Harvest account linked to your token. Clear Account ID and try again.",404);
            throw new Problem("Harvest ID confirmed the account, but GET /v2/users/me returned 404. Ask your Harvest administrator to check API access for this profile.",404);
        }
        if(User<=0)throw new Problem("Could not verify your Harvest profile.");
        Company c;
        try{c=await Call<Company>("company");}
        catch(Problem ex){
            if(ex.Status!=403 && ex.Status!=404)throw;
            c=null;
        }
        if(c==null){
            var accounts=await Accounts();
            if(!accounts.Any(a=>a.id.ToString(CultureInfo.InvariantCulture)==Account))
                throw new Problem("Company settings unavailable. Harvest ID could not verify the selected account.",403);
            return new Company{memberDefaults=true};
        }
        if(String.IsNullOrWhiteSpace(c.full_domain))
            throw new Problem("Harvest returned an incomplete company profile.",403);
        return c;
    }
    async Task<List<T>> Pages<T>(string query,Func<Page,List<T>> items){
        var list=new List<T>();
        int page=1;
        do {
            var data=await Call<Page>(query+(query.Contains("?")?"&":"?")+"page="+page);
            list.AddRange(items(data));
            if(!data.next_page.HasValue)break;
            if(data.next_page.Value<=page)throw new Problem("Invalid page from Harvest.");
            page=data.next_page.Value;
        }while(true);
        return list;
    }
    public async Task<List<Pick>> Assigned(){
        var list=await Pages("users/me/project_assignments",p=>p.project_assignments);
        return (from a in list from t in a.task_assignments where t.is_active
                select new Pick{P=a.project,T=t.task,Client=a.client.name}).OrderBy(x=>x.Label).ToList();
    }
    public Task<List<Entry>> Entries(string filters){
        return Pages("time_entries?user_id="+User+"&"+filters,p=>p.time_entries);
    }
    public Task<Entry> Get(long id){return Call<Entry>("time_entries/"+id);}
    public Task<Entry> Write(Change c,bool stamps){
        string path="time_entries"+(c.Id==0?"":"/"+c.Id);
        if(c.Kind=="delete")return Call<Entry>(path,"DELETE");
        if(c.Kind=="stop")return Call<Entry>(path+"/stop","PATCH");
        var body=new Dictionary<string,object>();
        if(c.Kind!="adjust"){
            body["project_id"]=c.P;body["task_id"]=c.T;body["spent_date"]=c.Day;body["notes"]=c.Notes;
        }
        if(c.Kind!="start"){
            if(stamps){
                if(c.Kind!="adjust")body["started_time"]=c.From;
                body["ended_time"]=c.To;
            }else body["hours"]=Math.Round(c.Hours,4);
        }
        return Call<Entry>(path,c.Id==0?"POST":"PATCH",body);
    }
}
