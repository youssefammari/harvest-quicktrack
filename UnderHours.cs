using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

// This cache has complete date coverage even if no entries were returned.
// Never infer empty dates from the tracker's rolling cache or a partial response.
class DaySnapshot {
    public string From,Through,When;
    public Dictionary<string,decimal> Hours=new Dictionary<string,decimal>();
    public List<string> Running=new List<string>();
    internal static void Validate(DateTime? from,DateTime? through,DateTime today){
        if(!from.HasValue||!through.HasValue||from.Value.Year<1901||through.Value.Date>today.Date)
            throw new Problem("Choose both dates through today.");
        if(from.Value.Date>through.Value.Date)throw new Problem("The end date must be on or after the start date.");
    }
    internal bool Covers(DateTime from,DateTime through){
        return Hours!=null && Running!=null && !String.IsNullOrEmpty(From) && !String.IsNullOrEmpty(Through) &&
            String.CompareOrdinal(From,Workspace.Date(from))<=0 && String.CompareOrdinal(Through,Workspace.Date(through))>=0;
    }
    internal static DaySnapshot Build(DateTime from,DateTime through,IEnumerable<Entry> items,DateTimeOffset at){
        var result=new DaySnapshot{From=Workspace.Date(from),Through=Workspace.Date(through),When=at.ToString("o")};
        var seen=new HashSet<long>();
        foreach(var item in items){
            if(item==null || String.IsNullOrEmpty(item.spent_date))throw new Problem("Incomplete time entry. Refresh the search.");
            string date=item.spent_date;
            if(String.CompareOrdinal(date,result.From)<0 || String.CompareOrdinal(date,result.Through)>0)continue;
            if(item.id!=0 && !seen.Add(item.id))continue;
            decimal hours;result.Hours.TryGetValue(date,out hours);
            result.Hours[date]=hours+(decimal)item.Total(at);
            if(item.is_running&&!result.Running.Contains(date))result.Running.Add(date);
        }
        return result;
    }
    internal static async Task<DaySnapshot> Read(Harvest api,DateTime from,DateTime through){
        Validate(from,through,DateTime.Today);
        var all=new List<Entry>();
        for(var first=from.Date;first<=through.Date;){
            var last=first.AddDays(364);
            if(last>through.Date)last=through.Date;
            all.AddRange(await api.Entries("from="+Workspace.Date(first)+"&to="+Workspace.Date(last)));
            first=last.AddDays(1);
        }
        return Build(from,through,all,DateTimeOffset.Now);
    }
}
sealed class ShortDay {
    public DateTime Date;
    public long Seconds;
    public bool Live;
    public long Missing {get{return 8*3600-Seconds;}}
    public string DateText {get{return Date.ToString("ddd, dd MMM yyyy")+(Live?" •":"");}}
    public string LoggedText {get{return Format(Seconds);}}
    public string GapText {get{return Format(Missing);}}
    public static string Format(long seconds){
        return (seconds/3600)+":"+((seconds/60)%60).ToString("00")+(seconds%60==0?"":":"+(seconds%60).ToString("00"));
    }
}
sealed class UnderHoursReport {
    public readonly List<ShortDay> Days=new List<ShortDay>();
    public readonly DateTime From,Through;
    public readonly bool Weekends,IncludeZero;
    public readonly string Source;
    public long TotalMissing {get{return Days.Sum(row=>row.Missing);}}
    public UnderHoursReport(DaySnapshot data,DateTime from,DateTime through,bool weekends,bool zero,string source){
        DaySnapshot.Validate(from,through,DateTime.Today);
        if(data==null || !data.Covers(from,through))throw new Problem("Reconnect to search this entire date range.");
        From=from.Date;Through=through.Date;Weekends=weekends;IncludeZero=zero;Source=source;
        for(var day=Through;day>=From;day=day.AddDays(-1)){
            if(!weekends && (day.DayOfWeek==DayOfWeek.Saturday || day.DayOfWeek==DayOfWeek.Sunday))continue;
            string key=Workspace.Date(day);
            decimal logged;data.Hours.TryGetValue(key,out logged);
            if(logged>=8m || (!zero && logged==0m))continue;
            // Compare the sum before display rounding. A fractional second must not hide a short day.
            long seconds=(long)Math.Round(logged*3600m,MidpointRounding.AwayFromZero);
            Days.Add(new ShortDay{Date=day,Seconds=Math.Min(28799,Math.Max(0,seconds)),Live=data.Running.Contains(key)});
        }
    }
}
static partial class ExcelExport {
    public static void SaveDays(UnderHoursReport report,string path){
        WriteSheets(path,new[]{"Under 8 hours"},i=>DaySheet(report));
    }
    static string DaySheet(UnderHoursReport report){
        var xml=new StringBuilder("<worksheet xmlns='"+Schema+"'><sheetViews><sheetView workbookViewId='0' showGridLines='0'><pane ySplit='4' topLeftCell='A5' activePane='bottomLeft' state='frozen'/></sheetView></sheetViews><cols>");
        xml.Append("<col min='1' max='1' width='19' customWidth='1'/><col min='2' max='5' width='20' customWidth='1'/><col min='6' max='6' width='22' customWidth='1'/></cols><sheetData>");
        xml.Append(Row(1,Text("A1","Days under 8 hours  ·  "+Workspace.Date(report.From)+" to "+Workspace.Date(report.Through),1),32));
        xml.Append(Row(2,Text("A2",report.Source,2),24));
        xml.Append(Row(3,Text("A3",(report.Weekends?"All days":"Monday to Friday")+"  ·  "+(report.IncludeZero?"Including zero hours":"Excluding zero hours")+"  ·  Times in hours, minutes and seconds",2)));
        string[] headers={"Date","Day","Logged","Threshold","Missing","Status"};
        xml.Append(Row(4,String.Concat(headers.Select((h,i)=>Text(((char)('A'+i))+"4",h,3))),24));
        int r=5;
        foreach(var d in report.Days){
            xml.Append(Row(r,Num("A"+r,d.Date.ToOADate(),4)+Text("B"+r,d.Date.ToString("dddd"))+
                Num("C"+r,d.Seconds/86400.0,6)+Num("D"+r,8.0/24,6)+Num("E"+r,d.Missing/86400.0,6,"MAX(0,D"+r+"-C"+r+")")+
                Text("F"+r,d.Live?"Running at capture":d.Seconds==0?"No time":"Recorded")));
            r++;
        }
        xml.Append(Row(r,Text("A"+r,"Total",7)+Num("B"+r,report.Days.Count,7)+
            Num("C"+r,report.Days.Sum(x=>x.Seconds)/86400.0,9,r==5?"0":"SUM(C5:C"+(r-1)+")")+
            Num("D"+r,report.Days.Count*8.0/24,9,r==5?"0":"SUM(D5:D"+(r-1)+")")+
            Num("E"+r,report.TotalMissing/86400.0,9,r==5?"0":"SUM(E5:E"+(r-1)+")")+Text("F"+r,"",7),25));
        xml.Append("</sheetData>");
        if(r>5)xml.Append("<autoFilter ref='A4:F"+(r-1)+"'/>");
        xml.Append("<mergeCells count='3'><mergeCell ref='A1:F1'/><mergeCell ref='A2:F2'/><mergeCell ref='A3:F3'/></mergeCells>");
        return xml.Append("</worksheet>").ToString();
    }
}
