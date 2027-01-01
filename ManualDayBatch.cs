using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

// One reviewed manual time entry per work date; the missing-hours report never supplies the amount.
static class ManualDayBatch {
    internal static List<Change> Plan(Workspace s,IEnumerable<DateTime> dates,Pick pick,string notes,string amount){
        var days=dates.Select(d=>d.Date).OrderBy(d=>d).ToList();
        if(days.Count==0)throw new Problem("Select at least one work date.");
        if(days.Distinct().Count()!=days.Count)throw new Problem("The same work date was selected twice.");
        if(days.Any(d=>d.Year<1901 || d>DateTime.Today))throw new Problem("Select work dates through today.");
        if(pick==null || !s.Picks.Any(p=>p.Key==pick.Key))throw new Problem("Choose an assigned project and task.");
        notes=(notes??"").Trim();
        if(notes.Length>5000)throw new Problem("Shorten the notes to 5,000 characters.");
        double hours;string from=null,to=null;
        if(s.Stamps){
            var parts=(amount??"").Trim().Split('-');TimeSpan start,end;
            if(parts.Length!=2 || !TimeSpan.TryParseExact(parts[0].Trim(),@"hh\:mm",CultureInfo.InvariantCulture,out start) ||
                !TimeSpan.TryParseExact(parts[1].Trim(),@"hh\:mm",CultureInfo.InvariantCulture,out end) || end<=start)
                throw new Problem("Enter a same-day interval such as 09:00-10:30 for each date.");
            from=start.ToString(@"hh\:mm",CultureInfo.InvariantCulture);to=end.ToString(@"hh\:mm",CultureInfo.InvariantCulture);
            hours=(end-start).TotalHours;
        }else{
            int minutes;
            if(!Int32.TryParse((amount??"").Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out minutes) || minutes<1 || minutes>1440)
                throw new Problem("Enter 1 to 1,440 whole minutes for each date.");
            hours=minutes/60.0;
        }
        var plan=new List<Change>();
        foreach(var day in days){
            var c=s.Intent(pick,notes);c.Day=Workspace.Date(day);c.Hours=hours;c.From=from;c.To=to;
            if(s.Entries.Any(e=>c.Same(e,s.Stamps)) || s.Queue.Any(q=>q.Kind!="delete" && q.Key==c.Key && q.Day==c.Day &&
                (q.Notes??"").Trim()==c.Notes && (s.Stamps?q.From==c.From && q.To==c.To:Math.Abs(q.Hours-c.Hours)<.0051)))
                throw new Problem(c.Day+" already has a matching saved or pending entry. Change the notes or selection.");
            plan.Add(c);
        }
        return plan;
    }
}
