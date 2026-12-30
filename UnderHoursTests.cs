using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

static class UnderHoursTests {
    internal static Entry Item(long id,int day,double hours){
        return new Entry{id=id,spent_date=Workspace.Date(new DateTime(2024,4,day)),hours=hours,project=new Named{id=id,name="Demo"},task=new Named{id=100,name="Planning"}};
    }
    static void Reject(Action fn,string message){
        try{fn();}catch(Problem){Tests.Assert(true,message);return;}
        throw new Exception("Expected failure: "+message);
    }
    public static async Task Check(){
        var first=new DateTime(2024,4,1);var last=first.AddDays(6);
        var instant=new DateTimeOffset(2024,4,7,16,0,0,TimeSpan.Zero);
        var items=new[]{Item(1,1,5),Item(2,1,2.5),Item(2,1,2.5),Item(3,2,3.1),Item(4,2,4.9),Item(5,3,9),Item(6,5,7+3599.0/3600),Item(7,6,4),Item(8,8,1)};
        var data=DaySnapshot.Build(first,last,items,instant);
        var days=new UnderHoursReport(data,first,last,false,true,"Demo");
        Tests.Assert(days.Days.Select(d=>d.Date.Day).SequenceEqual(new[]{5,4,1}),"strict eight-hour cutoff, weekdays and zero days");
        Tests.Assert(days.TotalMissing==30601 && days.Days.Last().LoggedText=="7:30" && days.Days[0].GapText=="0:00:01","multi-project sum, duplicate IDs and shortfall to the second");
        Tests.Assert(new UnderHoursReport(data,first,last,true,true,"Demo").Days.Count==5,"Saturday and Sunday can be included");
        Tests.Assert(new UnderHoursReport(data,first,last,true,false,"Demo").Days.Count==3,"zero-day filter independent of weekends");
        var empty=new UnderHoursReport(data,first.AddDays(1),first.AddDays(1),false,true,"Demo");
        Tests.Assert(empty.Days.Count==0 && empty.TotalMissing==0,"exactly eight hours excluded in a single-day search");
        ExcelExport.SaveDays(empty,"under-empty.xlsx");
        Reject(()=>DaySnapshot.Validate(last,first,last),"reversed search dates rejected");
        Reject(()=>DaySnapshot.Validate(first,last,first),"future end date rejected");
        Reject(()=>DaySnapshot.Validate(null,last,last),"missing start rejected");
        Reject(()=>new UnderHoursReport(data,first.AddDays(-1),last,false,true,"Demo"),"partial cache never implies a missing day");
        var running=Item(9,7,2);running.is_running=true;running.hours_without_timer=2;running.timer_started_at=instant.AddHours(-3).ToString("o");
        var live=DaySnapshot.Build(last,last,new[]{running},instant);
        Tests.Assert(live.Hours["2024-04-07"]==5m && live.Running.Count==1,"running timer counted once at snapshot time");
        var stored=new Workspace{LastDays=data};Store.Save(stored);
        Tests.Assert(Store.Load().LastDays.Hours["2024-04-01"]==7.5m,"daily snapshot survives protected cache round trip");
        var fake=new Fake();int requests=0;
        using(var client=new Harvest("42",Guid.NewGuid().ToString(),fake)){
            client.User=123;
            fake.Respond=(req,body)=>{
                requests++;string query=req.RequestUri.Query;
                if(req.Method!=HttpMethod.Get || req.RequestUri.AbsolutePath!="/v2/time_entries" || !query.Contains("user_id=123"))throw new Exception("unexpected write or scope");
                if(requests<3){
                    Tests.Assert(query.Contains("from=2024-04-01&to=2025-03-31&page="+requests),"personal hours page "+requests);
                    return Store.Json.Serialize(new Page{time_entries=new List<Entry>{Item(requests,1,3)},next_page=requests==1?(int?)2:null});
                }
                Tests.Assert(query.Contains("from=2025-04-01&to=2025-04-01&page=1"),"long search covers the final day exactly once");
                return @"{""time_entries"":[]}";
            };
            var result=await DaySnapshot.Read(client,first,first.AddDays(365));
            Tests.Assert(requests==3 && result.Hours["2024-04-01"]==6m,"merge paginated results across time windows using GET only");
        }
    }
}

partial class Desktop {
    public void CheckUnderHoursUi(){
        OpenReport(true);
        B("UnderHours").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Tests.Assert(underFrom.SelectedDate.Value.Day==1 && underTo.SelectedDate==DateTime.Today && Check("UnderWeekend").IsChecked==false,"custom search opens on this month through today");
        var first=new DateTime(2024,4,1);
        underFrom.SelectedDate=first;underTo.SelectedDate=first.AddDays(6);
        s.Entries=new List<Entry>{UnderHoursTests.Item(1,1,6.5),UnderHoursTests.Item(2,2,7.75),UnderHoursTests.Item(3,3,8),UnderHoursTests.Item(4,5,5.25)};
        B("UnderFind").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Tests.Assert(underReport.Days.Count==4 && L("UnderMissing").Text=="12:30 missing","custom search counts gaps across dates");
        Snapshot("under-hours.png");ExcelExport.SaveDays(underReport,"under-hours.xlsx");
        Check("UnderZero").IsChecked=false;DrawUnderHours();
        Tests.Assert(underReport.Days.Count==3 && underReport.TotalMissing==16200,"change filters without reloading entries");
        Check("UnderZero").IsChecked=true;Check("UnderWeekend").IsChecked=true;DrawUnderHours();
        Tests.Assert(underReport.Days.Count==6 && underReport.TotalMissing==102600,"weekend filter recomputes missing time above 24 hours");
        ExcelExport.SaveDays(underReport,"under-weekends.xlsx");
        Check("UnderWeekend").IsChecked=false;
        underFrom.SelectedDate=first.AddDays(1);
        Tests.Assert(underReport==null && B("UnderExport").Visibility==Visibility.Collapsed,"date changes invalidate stale exports");
        underTo.SelectedDate=first.AddDays(1);
        underFrom.SelectedDate=first.AddDays(2);underTo.SelectedDate=first.AddDays(2);
        Check("UnderZero").IsChecked=false;SearchUnderHours().GetAwaiter().GetResult();
        Tests.Assert(underReport.Days.Count==0 && L("UnderEmpty").Visibility==Visibility.Visible,"empty date window gives clear feedback");
        underFrom.SelectedDate=first.AddDays(1);underTo.SelectedDate=first.AddDays(1);
        sampleReport=false;verified=true;
        s.LastDays=DaySnapshot.Build(first,first.AddDays(6),s.Entries,DateTimeOffset.Now);
        using(api=new Harvest("42",Guid.NewGuid().ToString(),new Fake{Respond=(r,b)=>{throw new HttpRequestException();}})){
            api.User=123;
            SearchUnderHours().GetAwaiter().GetResult();
            Tests.Assert(underReport.Days.Single().LoggedText=="7:45" && underReport.Source.Contains("Offline"),"offline search uses a covering snapshot");
            underTo.SelectedDate=first.AddDays(8);
            try{SearchUnderHours().GetAwaiter().GetResult();throw new Exception("partial cache");}
            catch(Problem){Tests.Assert(underReport==null,"incomplete search remains unavailable offline");}
        }
        api=null;sampleReport=true;
        B("UnderBack").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Tests.Assert(Find<StackPanel>("ProjectReportView").Visibility==Visibility.Visible && report!=null,"return to original project report");
    }
}
