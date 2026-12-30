using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

// A batch contains one normal Harvest change per Outlook occurrence. No network calls during review.
sealed class CalendarBatch {
    internal sealed class Row {
        public Appointment Event;
        public string Notes;
        public DateTime Day {get{return Event.Begin.Date;}}
        public int Duration(int? minutes){
            if(!minutes.HasValue && Event.AllDay)throw new Problem("Enter minutes for the all-day event.");
            int n=minutes??Event.Minutes;
            if(n<1||n>1440)throw new Problem("Use 1 to 1,440 whole minutes per event.");
            return n;
        }
        public string Amount(bool stamps,int? minutes){
            int n=Duration(minutes);
            if(!stamps)return n.ToString(CultureInfo.InvariantCulture);
            int start=Event.Begin.Hour*60+Event.Begin.Minute;
            if(Event.AllDay || start+n>=1440)
                throw new Problem("Use a shorter time or enter this meeting separately. Its end must be before midnight.");
            return Day.AddMinutes(start).ToString("HH:mm",CultureInfo.InvariantCulture)+"-"+Day.AddMinutes(start+n).ToString("HH:mm",CultureInfo.InvariantCulture);
        }
    }
    internal readonly List<Row> Rows;
    internal static string Block(Workspace s,Appointment item){
        if(item.Cancelled)return "Cancelled meeting";
        if(item.Begin.Date>DateTime.Today)return "Future event";
        if(item.Begin.Date!=item.LastDay)return "Open this multi-day event individually to select the work date.";
        if(item.AllDay && s.Stamps)return "Open this all-day event individually to choose start and end times.";
        string key=item.Key(item.Begin.Date);
        if(s.Imported.ContainsKey(key))return "Already added";
        if(s.Queue.Any(c=>c.CalendarKey==key))return "Already queued";
        return null;
    }
    public CalendarBatch(IEnumerable<Appointment> items){
        Rows=items.Select(e=>new Row{Event=e,Notes=e.Title.Replace('\r',' ').Replace('\n',' ').Trim()}).ToList();
        // Disambiguate same-title meetings on the same date without changing their occurrence IDs.
        foreach(var group in Rows.GroupBy(r=>new{r.Day,r.Notes}).Where(g=>g.Count()>1))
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
        if(pick==null || !s.Picks.Any(x=>x.Key==pick.Key))throw new Problem("Select an assigned project and task.");
        var minutes=ParseMinutes(input);
        var plan=new List<Change>();
        var occurrences=new HashSet<string>();
        var entries=new HashSet<Tuple<string,string,string>>();
        foreach(var row in Rows){
            try{
                var reason=Block(s,row.Event);
                if(reason!=null)throw new Problem(reason);
                var amount=row.Amount(s.Stamps,minutes);
                if(row.Notes.Length>5000)throw new Problem("Shorten the notes to 5,000 characters.");
                var c=row.Event.Assign(s,pick,row.Day,row.Notes,amount);
                if(!occurrences.Add(c.CalendarKey))throw new Problem("The same event was selected twice.");
                if(!entries.Add(Tuple.Create(c.Day,c.Notes,amount)))throw new Problem("Two entries are identical. Give each one distinct notes.");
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
