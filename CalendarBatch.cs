using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

// A batch contains one normal Harvest change per Outlook occurrence. No network calls during review.
sealed class CalendarBatch {
    internal sealed class Row {
        public Appointment Event;
        public Entry Original;
        public string Notes;
        public DateTime Day {get{return Original==null?Event.Begin.Date:DateTime.ParseExact(Original.spent_date,"yyyy-MM-dd",CultureInfo.InvariantCulture);}}
        public double Hours(int? minutes){return Original!=null && !minutes.HasValue?Original.hours:Duration(minutes)/60.0;}
        public int Duration(int? minutes){
            if(!minutes.HasValue && Event.AllDay)throw new Problem("Enter minutes for the all-day event.");
            int n=minutes??Event.Minutes;
            if(n<1||n>1440)throw new Problem("Use 1 to 1,440 whole minutes per event.");
            return n;
        }
        public string Amount(bool stamps,int? minutes){
            if(Original!=null && !minutes.HasValue)return stamps?Workspace.Normalize(Original.started_time)+"-"+Workspace.Normalize(Original.ended_time):(Original.hours*60).ToString(CultureInfo.InvariantCulture);
            int n=Duration(minutes);
            if(!stamps)return n.ToString(CultureInfo.InvariantCulture);
            TimeSpan from=TimeSpan.Zero;
            if(Original!=null && !TimeSpan.TryParseExact(Workspace.Normalize(Original.started_time),@"hh\:mm",CultureInfo.InvariantCulture,out from))
                throw new Problem("The saved entry has no start time. Review it in Harvest.");
            int start=Original==null?Event.Begin.Hour*60+Event.Begin.Minute:(int)from.TotalMinutes;
            if(Original==null && Event.AllDay || start+n>=1440)
                throw new Problem("Use a shorter time or enter this meeting separately. Its end must be before midnight.");
            return Day.AddMinutes(start).ToString("HH:mm",CultureInfo.InvariantCulture)+"-"+Day.AddMinutes(start+n).ToString("HH:mm",CultureInfo.InvariantCulture);
        }
    }
    internal readonly List<Row> Rows;
    internal readonly string Kind;
    internal static string EntryBlock(Entry entry){
        return entry.is_locked?"This Harvest entry is locked.":entry.is_running?"Stop this Harvest timer before modifying or removing it.":null;
    }
    internal static string Block(Workspace s,Appointment item,string kind="add"){
        string key=item.Key(item.Begin.Date);
        long id;
        if(kind!="add"){
            if(!s.Imported.TryGetValue(key,out id))return "Select an event marked Added.";
            if(s.Queue.Any(c=>c.CalendarKey==key || c.Id==id))return "This entry has a pending change. Review it in the tracker.";
            var entry=s.Entries.FirstOrDefault(e=>e.id==id);
            return entry==null?null:EntryBlock(entry);
        }
        if(item.Cancelled)return "Cancelled meeting";
        if(item.Begin.Date>DateTime.Today)return "Future event";
        if(item.Begin.Date!=item.LastDay)return "Open this multi-day event individually to select the work date.";
        if(item.AllDay && s.Stamps)return "Open this all-day event individually to choose start and end times.";
        if(s.Imported.ContainsKey(key))return "Already added";
        if(s.Queue.Any(c=>c.CalendarKey==key))return "Already queued";
        return null;
    }
    public CalendarBatch(IEnumerable<Appointment> items,string kind="add",IDictionary<string,Entry> originals=null){
        if(kind!="add" && kind!="edit" && kind!="delete")throw new ArgumentException("Unknown batch action.");
        Kind=kind;
        Rows=items.Select(e=>{
            Entry original=null;
            if(kind!="add" && (originals==null || !originals.TryGetValue(e.Key(e.Begin.Date),out original)))
                throw new Problem("Load the saved Harvest entries before reviewing changes.");
            return new Row{Event=e,Original=original,Notes=original==null?e.Title.Replace('\r',' ').Replace('\n',' ').Trim():original.notes??""};
        }).ToList();
        // Disambiguate same-title meetings on the same date without changing their occurrence IDs.
        foreach(var group in Rows.Where(r=>r.Original==null).GroupBy(r=>new{r.Day,r.Notes}).Where(g=>g.Count()>1))
            foreach(var row in group)row.Notes+=" ("+row.Event.Begin.ToString("HH:mm",CultureInfo.InvariantCulture)+")";
    }
    internal static int? ParseMinutes(string input){
        if(String.IsNullOrWhiteSpace(input))return null;
        int n;
        if(!Int32.TryParse(input.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out n) || n<1 || n>1440)
            throw new Problem("Enter 1 to 1,440 whole minutes, or leave the field empty for event durations.");
        return n;
    }
    public List<Change> Plan(Workspace s,Pick pick,string input){
        if(Rows.Count==0)throw new Problem("Select at least one event.");
        if(Kind=="add" && pick==null || pick!=null && !s.Picks.Any(x=>x.Key==pick.Key))throw new Problem("Select an assigned project and task.");
        var minutes=Kind=="delete"?null:ParseMinutes(input);
        var plan=new List<Change>();
        var occurrences=new HashSet<string>();
        var ids=new HashSet<long>();
        foreach(var row in Rows){
            try{
                var reason=Block(s,row.Event,Kind);
                if(reason!=null)throw new Problem(reason);
                if(Kind!="delete" && row.Notes.Length>5000)throw new Problem("Shorten the notes to 5,000 characters.");
                Change c;
                if(Kind=="add")c=row.Event.Assign(s,pick,row.Day,row.Notes,row.Amount(s.Stamps,minutes));
                else{
                    var original=row.Original;
                    string key=row.Event.Key(row.Event.Begin.Date);
                    if(original==null || original.id<=0 || s.Imported[key]!=original.id)throw new Problem("The saved entry link changed. Reload the selection.");
                    reason=EntryBlock(original);
                    if(reason!=null)throw new Problem(reason);
                    if(!ids.Add(original.id))throw new Problem("The same Harvest entry was selected twice.");
                    c=new Change{Kind=Kind,Id=original.id,Version=original.updated_at,CalendarKey=key,Day=original.spent_date,
                        P=pick==null?original.project.id:pick.P.id,T=pick==null?original.task.id:pick.T.id,
                        Notes=row.Notes.Trim(),Hours=Kind=="delete"?original.hours:row.Hours(minutes),
                        From=Workspace.Normalize(original.started_time),To=Workspace.Normalize(original.ended_time)};
                    if(Kind=="edit" && s.Stamps){var times=row.Amount(true,minutes).Split('-');c.From=times[0];c.To=times[1];}
                    if(Kind=="edit" && s.Entries.Any(e=>c.Same(e,s.Stamps)))throw new Problem("A matching entry already exists.");
                }
                if(!occurrences.Add(c.CalendarKey))throw new Problem("The same event was selected twice.");
                if(Kind!="delete" && plan.Any(q=>q.Key==c.Key && q.Day==c.Day && q.Notes==c.Notes &&
                    (s.Stamps?q.From==c.From && q.To==c.To:Math.Abs(q.Hours-c.Hours)<.0051)))throw new Problem("Two entries are identical. Give each one distinct notes.");
                plan.Add(c);
            }catch(Problem e){throw new Problem(Workspace.Date(row.Day)+" "+row.Event.Begin.ToString("HH:mm")+" · "+e.Message);}
        }
        return plan;
    }
    internal static void Enqueue(Workspace s,List<Change> plan,Action persist){
        int first=s.Queue.Count;
        s.Queue.AddRange(plan);
        try{persist();}
        catch{s.Queue.RemoveRange(first,plan.Count);throw;}
    }
}
