using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

class Pick {
    public Named P,T;
    public string Client;
    public string Key {get{return P.id+"/"+T.id;}}
    public string Label {get{return Client+"   /   "+P.name;}}
    public override string ToString(){return T.name;}
}
class Change {
    public string RecordingKey;
    public string CalendarKey;
    public string Kind,Day,Notes,From,To,Version,Reason;
    public long P,T,Id;
    public double Hours;
    public bool Sent;
    public string Key {get{return P+"/"+T;}}
    public bool Same(Entry e,bool stamps){
        return e.id!=Id && e.Key==Key && e.spent_date==Day && (e.notes??"").Trim()==(Notes??"").Trim() &&
            (Kind=="start"?e.is_running:!e.is_running && (stamps?
            Workspace.Normalize(e.started_time)==From && Workspace.Normalize(e.ended_time)==To:
            Math.Abs(e.hours-Hours)<0.0051));
    }
}
class Workspace {
    public MeetingSettings Meeting=new MeetingSettings();
    public List<InstalledModel> Models=new List<InstalledModel>();
    public List<MeetingJob> Jobs=new List<MeetingJob>();
    public List<DictionaryEntry> Dictionary=new List<DictionaryEntry>();
    public Dictionary<string,long> RecordingImports=new Dictionary<string,long>();
    public RecordingSettings Recording=new RecordingSettings();
    public List<RecordingItem> Recordings=new List<RecordingItem>();
    public int AiLanguage,AiStyle; public bool AdvancedWriter;
    public Dictionary<string,long> Imported=new Dictionary<string,long>();
    public void RecordImport(Change change,Entry result){
        if(change.RecordingKey!=null && result!=null && result.id>0)RecordingImports[change.RecordingKey]=result.id;
        if(change.Kind=="delete"){
            foreach(var key in Imported.Where(x=>x.Value==change.Id).Select(x=>x.Key).ToList())Imported.Remove(key);
        }else if(change.CalendarKey!=null && result!=null && result.id>0)Imported[change.CalendarKey]=result.id;
    }
    public long User;
    public int Transparency=24;
    public bool Light,Alerts,Stamps;
    public bool Pinned=true;
    public double Goal=8,X=-1,Y=-1;
    public DayOfWeek First=DayOfWeek.Monday;
    public string Selected;
    public List<Pick> Picks=new List<Pick>();
    public List<Entry> Entries=new List<Entry>();
    public List<string> Stars=new List<string>();
    public List<Change> Queue=new List<Change>();
    public Entry Local;
    public ReportCache LastReport;
    public DaySnapshot LastDays;
    public static string Date(DateTime day){return day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);}
    public static string Today {get{return Date(DateTime.Today);}}
    public static string Normalize(string time){
        DateTime d;
        return DateTime.TryParse(time,CultureInfo.InvariantCulture,DateTimeStyles.None,out d)?d.ToString("HH:mm",CultureInfo.InvariantCulture):"";
    }
    public DateTime WeekStart(DateTime day){return day.Date.AddDays(-((7+(int)day.DayOfWeek-(int)First)%7));}
    public Entry Running(){
        return Local??Entries.FirstOrDefault(e=>e.is_running && !Queue.Any(q=>q.Id==e.id && (q.Kind=="stop"||q.Kind=="adjust")));
    }
    public Change Intent(Pick p,string text){
        return new Change{P=p.P.id,T=p.T.id,Day=Today,Notes=text.Trim(),Kind="add"};
    }
    public void Start(Pick p,string notes,bool online){
        if(Running()!=null)throw new Problem("Stop the current timer first.");
        var c=Intent(p,notes);
        Local=new Entry{project=p.P,task=p.T,notes=c.Notes,spent_date=c.Day,is_running=true,timer_started_at=DateTimeOffset.UtcNow.ToString("o"),started_time=Normalize(DateTime.Now.ToString("HH:mm",CultureInfo.InvariantCulture))};
        if(online && Queue.Count==0){c.Kind="start"; Queue.Add(c);}
    }
    public void Stop(){
        var e=Running();
        if(e==null)return;
        var c=new Change{P=e.project.id,T=e.task.id,Id=e.id,Version=e.updated_at,Day=e.spent_date,Notes=e.notes,
            Hours=e.Total(DateTimeOffset.Now),From=Normalize(e.started_time),To=DateTime.Now.ToString("HH:mm",CultureInfo.InvariantCulture),Kind="stop"};
        if(e==Local){
            if(Queue.Any(q=>q.Kind=="start"))throw new Problem("Review the pending start first.");
            c.Kind="add";
            c.Hours=Math.Max(1.0/60,c.Hours);
            if(Stamps && String.CompareOrdinal(c.To,c.From)<=0 && c.Day==Today)
                throw new Problem("Wait until the next minute before stopping this local timer.");
            Local=null;
        }
        Queue.Add(c);
    }
    public bool MemberSettings;
    public void Configure(Company company,long user){
        if(User!=0 && User!=user)throw new Problem("Disconnect before changing users.");
        if(company.memberDefaults){User=user;MemberSettings=true;return;}
        if((Queue.Count!=0||Local!=null) && Stamps!=company.wants_timestamp_timers)
            throw new Problem("Time format changed. Review local records before reconnecting.");
        MemberSettings=false;User=user;
        Stamps=company.wants_timestamp_timers;
        if(!Enum.TryParse(company.week_start_day,true,out First))First=DayOfWeek.Monday;
    }
}
class Sync {
    readonly Workspace s;
    readonly Harvest api;
    readonly Action save;
    public Sync(Workspace data,Harvest client,Action persist){s=data;api=client;save=persist;}
    public async Task Fetch(){
        var since=Workspace.Date(DateTime.Today.AddDays(-14));
        var entries=await api.Entries("from="+since+"&to="+Workspace.Today);
        var running=await api.Entries("is_running=true");
        s.Entries=running.Concat(entries.Where(e=>!e.is_running)).GroupBy(e=>e.id).Select(g=>g.First()).ToList();
        save();
    }
    public async Task Flush(){
        while(s.Queue.Count>0){
            var c=s.Queue[0];
            if(c.Sent || c.Reason!=null)return;
            try {
                if(c.Kind=="start" && (await api.Entries("is_running=true")).Count!=0){
                    c.Reason="Another timer is running in Harvest.";save();return;
                }
                if(c.Id!=0){
                    var before=await api.Get(c.Id);
                    if(c.Version!=before.updated_at || (c.Kind=="stop" && !before.is_running)){
                        c.Reason="The entry changed in Harvest. Check it before discarding this local action.";save();return;
                    }
                    if((c.Kind=="edit"||c.Kind=="delete") && (before.is_locked||before.is_running)){
                        c.Reason="The entry is locked or running in Harvest. Review it before changing time.";save();return;
                    }
                }
                if(c.Kind=="add"||c.Kind=="edit"){
                    var existing=await api.Entries("from="+c.Day+"&to="+c.Day);
                    if(existing.Any(e=>c.Same(e,s.Stamps))){
                        c.Reason="A matching entry already exists. No duplicate was sent.";save();return;
                    }
                }
                c.Sent=true; save();
                var result=await api.Write(c,s.Stamps);
                s.RecordImport(c,result);
                if(c.Kind=="start")s.Local=null;
                s.Entries.RemoveAll(e=>e.id==c.Id);
                if(result!=null)s.Entries.Insert(0,result);
                if(c.Kind=="stop" && (s.Stamps?Workspace.Normalize(result.ended_time)!=c.To:Math.Abs(result.hours-c.Hours)>.018)){
                    c.Kind="adjust";c.Sent=false;c.Version=result.updated_at;
                }else s.Queue.RemoveAt(0);
                save();
            }catch(Problem ex){
                if(ex.Status>=400 && ex.Status<500 && ex.Status!=408){
                    c.Sent=false;
                    if(ex.Status!=401 && ex.Status!=429)c.Reason=ex.Message;
                }
                Fallback(c);throw;
            }catch{Fallback(c);throw;}
        }
    }
    void Fallback(Change c){
        if(c.Kind=="start" && !c.Sent && c.Reason==null)s.Queue.Remove(c);
        save();
    }
}

