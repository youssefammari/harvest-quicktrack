using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

class ReportCache {
    public string From,To,When;
    public List<Entry> Items;
    public bool Covers(ProjectReport report){
        return Items!=null && String.CompareOrdinal(From,report.From)<=0 && String.CompareOrdinal(To,report.To)>=0;
    }
}
class ReportLine {
    public long Id;
    public string Client,Project,Task;
    public DateTime Day;
    public double Hours;
    public int Count;
    public bool Live;
}
class ProjectReport {
    public DateTime[] Starts,Ends;
    public List<ReportLine> Lines=new List<ReportLine>();
    public string Source;
    public string From {get{return Workspace.Date(Starts.Min());}}
    public string To {get{return Workspace.Date(Ends.Max());}}
    public string[] Names={"Daily","Weekly","Monthly"};
    public ProjectReport(Workspace s,DateTime date,DateTime today){
        var day=date.Date;
        if(day>today.Date || day.Year<1901)throw new Problem("Choose a date through today.");
        var week=s.WeekStart(day);
        var month=new DateTime(day.Year,day.Month,1);
        Starts=new[]{day,week,month};
        Ends=new[]{day,week.AddDays(6),month.AddMonths(1).AddDays(-1)}.Select(x=>x>today.Date?today.Date:x).ToArray();
    }
    public void Fill(Workspace s,IEnumerable<Entry> items,DateTimeOffset at,string source){
        Source=source;Lines.Clear();
        var seen=new HashSet<long>();
        foreach(var e in items){
            if(String.CompareOrdinal(e.spent_date,From)<0 || String.CompareOrdinal(e.spent_date,To)>0 || (e.id!=0 && !seen.Add(e.id)))continue;
            var client=e.client==null?null:e.client.name;
            if(String.IsNullOrEmpty(client)){
                var assigned=s.Picks.FirstOrDefault(x=>x.P.id==e.project.id);
                client=assigned==null?"Unspecified":assigned.Client;
            }
            Lines.Add(new ReportLine{Id=e.project.id,Project=e.project.name,Client=client,Task=e.task.name,
                Day=DateTime.ParseExact(e.spent_date,"yyyy-MM-dd",CultureInfo.InvariantCulture),
                Hours=e.Total(at),Count=1,Live=e.is_running});
        }
        Lines=Lines.OrderBy(x=>x.Day).ThenBy(x=>x.Project).ToList();
    }
    public List<ReportLine> Totals(int period){
        return Lines.Where(x=>x.Day>=Starts[period] && x.Day<=Ends[period]).GroupBy(x=>x.Id)
            .Select(g=>new ReportLine{Id=g.Key,Client=g.First().Client,Project=g.First().Project,Count=g.Count(),Hours=g.Sum(x=>x.Hours)})
            .OrderByDescending(x=>x.Hours).ThenBy(x=>x.Project).ToList();
    }
}
partial class Desktop {
    ProjectReport report;
    bool sampleReport;
    int period;
    DatePicker reportDate;
    void InitReports(){
        InitUnderHours();
        reportDate=Find<DatePicker>("ReportDate");
        reportDate.DisplayDateStart=new DateTime(1901,1,1);
        Bind("Reports",()=>OpenReport(preview));
        Bind("DemoReports",()=>OpenReport(true));
        Bind("ReportBack",()=>{report=null;Home();});
        Bind("ReportToday",()=>{reportDate.SelectedDate=DateTime.Today;Run(LoadReport);});
        Bind("ReportLoad",()=>Run(LoadReport));
        Bind("Export",SaveReport);
        reportDate.SelectedDateChanged+=(a,b)=>{
            report=null;DrawReport();
        };
        reportDate.CalendarClosed+=(a,b)=>{if(report==null && !busy)Run(LoadReport);};
        Bind("Daily",()=>Period(0));Bind("Weekly",()=>Period(1));Bind("Monthly",()=>Period(2));
    }
    void Period(int index){
        period=index;
        if(report==null)Run(LoadReport);else DrawReport();
    }
    void OpenReport(bool sample){
        if(busy)return;
        CloseUnderHours();
        sampleReport=sample;period=0;report=null;
        Page("ReportPanel");
        reportDate.DisplayDateEnd=DateTime.Today;
        reportDate.SelectedDate=DateTime.Today;
        Find<ScrollViewer>("ReportScroll").MaxHeight=Math.Max(85,Math.Min(250,SystemParameters.WorkArea.Height-425));
        Run(LoadReport);
    }
    async Task LoadReport(){
        report=null;DrawReport();
        if(reportDate.SelectedDate==null)throw new Problem("Select a report date.");
        var data=sampleReport&&!preview?Sample():s;
        var result=new ProjectReport(data,reportDate.SelectedDate.Value,DateTime.Today);
        L("ReportStatus").Text="Reading entries…";
        if(sampleReport){
            result.Fill(data,data.Entries,DateTimeOffset.Now,"Sample data");
        }else{
            try{
                if(!verified){var company=await api.Verify();s.Configure(company,api.User);verified=true;
                    result=new ProjectReport(s,reportDate.SelectedDate.Value,DateTime.Today);}
                var entries=await api.Entries("from="+result.From+"&to="+result.To);
                var now=DateTimeOffset.Now;
                result.Fill(s,entries,now,"Harvest · "+now.ToString("yyyy-MM-dd HH:mm"));
                s.LastReport=new ReportCache{From=result.From,To=result.To,When=now.ToString("o"),Items=entries};
                Persist();online=true;
            }catch(Exception ex){
                if(!(ex is System.Net.Http.HttpRequestException || ex is TaskCanceledException)){DrawReport();throw;}
                online=false;
                if(s.LastReport==null||!s.LastReport.Covers(result)){
                    DrawReport();throw new Problem("Offline. Reconnect to load the complete report for this date.");
                }
                var at=DateTimeOffset.Parse(s.LastReport.When,CultureInfo.InvariantCulture);
                result.Fill(s,s.LastReport.Items,at,"Offline snapshot · "+at.ToString("yyyy-MM-dd HH:mm"));
            }
            if(s.Queue.Count>0||s.Local!=null)result.Source+=" · Local changes excluded";
        }
        if(result.Lines.Any(x=>x.Live))result.Source+=" · Includes running time at capture";
        report=result;DrawReport();
    }
    void DrawReport(){
        var panel=Find<StackPanel>("ProjectRows");panel.Children.Clear();
        Find<ScrollViewer>("ReportScroll").ScrollToTop();
        B("Export").IsEnabled=report!=null;
        if(report==null){
            L("RangeTitle").Text="Select a date";L("ProjectCount").Text="Press Refresh to load";
            L("GrandTime").Text="—";L("ReportStatus").Text="";return;
        }
        for(int i=0;i<3;i++){
            var button=B(report.Names[i]);
            button.SetResourceReference(Control.BackgroundProperty,i==period?"Accent":"Surface");
            if(i==period)button.Foreground=Brushes.White;
            if(i==period&&!s.Light)button.Foreground=Brushes.Black;
            if(i!=period)button.SetResourceReference(Control.ForegroundProperty,"Ink");
        }
        var rows=report.Totals(period);double total=rows.Sum(x=>x.Hours);
        var from=report.Starts[period];var to=report.Ends[period];
        L("RangeTitle").Text=(from==to?"":from.ToString("dd MMM") +" – ")+to.ToString("dd MMM yyyy");
        L("GrandTime").Text=Duration(total,true);
        L("ProjectCount").Text=rows.Count+" projects   ·   "+rows.Sum(x=>x.Count)+" entries";
        L("ReportStatus").Text=report.Source;
        if(rows.Count==0)panel.Children.Add(new TextBlock{Text="No recorded hours for this period.",Margin=new Thickness(3,12,0,12)});
        foreach(var row in rows){
            var box=new StackPanel{Margin=new Thickness(2,7,6,9),ToolTip=row.Client+" / "+row.Project+"  ·  #"+row.Id};
            var line=new DockPanel();
            var time=new TextBlock{Text=Duration(row.Hours,true),FontFamily=new FontFamily("Consolas"),FontSize=16,Margin=new Thickness(8,0,0,0)};
            DockPanel.SetDock(time,Dock.Right);line.Children.Add(time);
            line.Children.Add(new TextBlock{Text=row.Project,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis});
            box.Children.Add(line);
            var client=new TextBlock{Text=row.Client,FontSize=12,Margin=new Thickness(0,1,0,7),TextTrimming=TextTrimming.CharacterEllipsis};
            client.SetResourceReference(TextBlock.ForegroundProperty,"Muted");box.Children.Add(client);
            var bar=new ProgressBar{Height=4,BorderThickness=new Thickness(0),Value=total>0?row.Hours/total*100:0};
            bar.SetResourceReference(Control.BackgroundProperty,"Surface");bar.SetResourceReference(Control.ForegroundProperty,"Accent");
            box.Children.Add(bar);panel.Children.Add(box);
        }
    }
    void SaveReport(){
        if(report==null||busy)return;
        var dialog=new SaveFileDialog{Title="Save project hours",Filter="Excel workbook (*.xlsx)|*.xlsx",DefaultExt=".xlsx",AddExtension=true,OverwritePrompt=true,
            FileName=(sampleReport?"Sample-":"")+"QuickTrack-"+Workspace.Date(report.Starts[0])+".xlsx"};
        if(dialog.ShowDialog(w)!=true)return;
        try{ExcelExport.Save(report,dialog.FileName);Notice("Saved "+System.IO.Path.GetFileName(dialog.FileName));}
        catch(Exception ex){Store.Log(ex.GetType().Name);Notice("Could not save the report. Close the file or choose another folder.");}
    }
}
