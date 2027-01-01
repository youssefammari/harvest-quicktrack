using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

class CalendarRange {
    public DateTime From,Until;
    public static CalendarRange Make(string period,Workspace s,DateTime today,DateTime? from=null,DateTime? through=null){
        var r=new CalendarRange{From=today.Date,Until=today.Date.AddDays(1)};
        if(period=="Week"){r.From=s.WeekStart(today);r.Until=r.From.AddDays(7);}
        else if(period=="Month"){r.From=new DateTime(today.Year,today.Month,1);r.Until=r.From.AddMonths(1);}
        else if(period=="Custom"){
            if(!from.HasValue||!through.HasValue||through.Value.Date<from.Value.Date||through.Value.Date==DateTime.MaxValue.Date)
                throw new Problem("Choose a valid start date and an end date on or after it.");
            r.From=from.Value.Date;r.Until=through.Value.Date.AddDays(1);
        }else if(period!="Today")throw new Problem("Select a calendar range.");
        return r;
    }
    public bool Includes(Appointment e){return e.Begin<Until && e.Finish>From && e.Finish>e.Begin;}
}
class Appointment {
    public List<string> Invitees=new List<string>();
    public string Subject,Start,End,Organizer,Uid,CalendarName;
    public int Minutes;
    public bool AllDay,Cancelled;
    public DateTime Begin {get{return Parse(Start);}}
    public DateTime Finish {get{return Parse(End);}}
    public DateTime LastDay {get{return Finish.AddTicks(-1).Date;}}
    static DateTime Parse(string date){return DateTime.ParseExact(date,"yyyy-MM-ddTHH:mm:ss",CultureInfo.InvariantCulture);}
    public string Title {get{return String.IsNullOrWhiteSpace(Subject)?"Untitled event":Subject;}}
    public string Times {get{return AllDay?"All day":Begin.ToString("HH:mm")+" – "+Finish.ToString("HH:mm");}}
    public string Key(DateTime day){
        string id=String.IsNullOrEmpty(Uid)?Title+"|"+Organizer+"|"+End:Uid;
        using(var hash=SHA256.Create())
            return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(id+"|"+Start+"|"+Workspace.Date(day))));
    }
    public string Prefill(DateTime day,bool timestamps){
        if(AllDay)return "";
        var a=Begin.Date==day.Date?Begin:day.Date;
        var b=Finish.Date==day.Date?Finish:day.Date.AddDays(1);
        if(timestamps)return a.ToString("HH:mm",CultureInfo.InvariantCulture)+"-"+b.ToString("HH:mm",CultureInfo.InvariantCulture);
        int mins=Begin.Date==LastDay && Minutes>0?Minutes:(int)Math.Round((b-a).TotalMinutes);
        return mins.ToString(CultureInfo.InvariantCulture);
    }
    public Change Assign(Workspace s,Pick p,DateTime day,string notes,string value){
        if(p==null || !s.Picks.Any(x=>x.Key==p.Key))throw new Problem("Choose one of your assigned projects and tasks.");
        if(Cancelled)throw new Problem("This meeting was cancelled.");
        day=day.Date;
        if(day<Begin.Date || day>LastDay || day>DateTime.Today)throw new Problem("Choose an event date through today.");
        var c=s.Intent(p,notes);c.Day=Workspace.Date(day);c.CalendarKey=Key(day);
        if(s.Imported.ContainsKey(c.CalendarKey)||s.Queue.Any(q=>q.CalendarKey==c.CalendarKey))
            throw new Problem("This occurrence is already saved or queued for that date.");
        if(s.Stamps){
            var parts=value.Trim().Split('-');TimeSpan a,b;
            if(parts.Length!=2 || !TimeSpan.TryParseExact(parts[0].Trim(),@"hh\:mm",CultureInfo.InvariantCulture,out a)
              || !TimeSpan.TryParseExact(parts[1].Trim(),@"hh\:mm",CultureInfo.InvariantCulture,out b)
              || (b<=a && !(b==TimeSpan.Zero && a>TimeSpan.Zero && Finish>=day.AddDays(1))))
                throw new Problem("Enter a valid interval such as 09:00-10:30.");
            c.From=parts[0].Trim();c.To=parts[1].Trim();c.Hours=((b==TimeSpan.Zero?TimeSpan.FromDays(1):b)-a).TotalHours;
        }else{
            int mins;
            if(!int.TryParse(value.Trim(),out mins)||mins<1||mins>1440)throw new Problem("Enter the actual time worked in minutes (1 to 1440).");
            c.Hours=mins/60.0;
        }
        if(s.Entries.Any(e=>c.Same(e,s.Stamps)) || s.Queue.Any(q=>q.Key==c.Key && q.Day==c.Day && q.Notes==c.Notes && q.From==c.From && Math.Abs(q.Hours-c.Hours)<.0051))
            throw new Problem("A matching entry already exists.");
        return c;
    }
}
class CalendarResult {
    public List<Appointment> Events;
    public int Calendars,Skipped;
    public static bool Matches(string value,string query){
        return CultureInfo.InvariantCulture.CompareInfo.IndexOf(value??"",(query??"").Trim(),
            CompareOptions.IgnoreCase|CompareOptions.IgnoreNonSpace)>=0;
    }
}
static class OutlookReader {
    internal static string Script(){
        using(var file=Assembly.GetExecutingAssembly().GetManifestResourceStream("OutlookCalendar.ps1"))
        using(var reader=new StreamReader(file))return reader.ReadToEnd();
    }
    public static Task<CalendarResult> Load(CalendarRange range,string calendarName){
        return Task.Run(()=>Read(range,Script(),calendarName));
    }
    internal static CalendarResult Read(CalendarRange range,string script,string calendarName=""){
        var psi=new ProcessStartInfo{
            FileName=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),
            Arguments="-NoLogo -NoProfile -NonInteractive -STA -Command \""+script.Replace("\"","\\\"")+"\"",
            CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8
        };
        psi.EnvironmentVariables["QUICKTRACK_FROM"]=Workspace.Date(range.From);
        psi.EnvironmentVariables["QUICKTRACK_UNTIL"]=Workspace.Date(range.Until);
        psi.EnvironmentVariables["QUICKTRACK_CALENDAR"]=calendarName.Trim();
        try{
            using(var proc=Process.Start(psi)){
                var data=proc.StandardOutput.ReadToEndAsync();
                var errors=proc.StandardError.ReadToEndAsync();
                if(!proc.WaitForExit(60000)){
                    try{proc.Kill();}catch{}
                    throw new Problem("Outlook timed out. Open classic Outlook, check for prompts, then retry with a shorter date range.");
                }
                if(proc.ExitCode==12)throw new Problem("Over 5,000 appointments. Choose a shorter custom range.");
                if(proc.ExitCode==13)throw new Problem("Open a classic Outlook window with your calendars visible, then load events again.");
                if(proc.ExitCode!=0 || errors.Result.Length!=0)throw new Problem("Cannot read Outlook calendars. Check your profile and calendar access, then try again.");
                var result=Store.Json.Deserialize<CalendarResult>(data.Result);
                if(result==null || result.Events==null)throw new Problem("Outlook returned no calendar data. Try Refresh.");
                result.Events=result.Events.Where(range.Includes).OrderBy(x=>x.Begin).GroupBy(x=>x.Key(x.Begin)).Select(g=>g.First()).ToList();
                return result;
            }
        }catch(Problem){throw;}
        catch(Exception){throw new Problem("Calendar unavailable. Check classic Outlook and Windows PowerShell on this PC.");}
    }
}
