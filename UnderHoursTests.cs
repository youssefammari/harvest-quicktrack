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
        ExcelExport.SaveDays(empty,System.IO.Path.Combine(Store.Root,"under-empty.xlsx"));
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
        await CheckManualDays();
    }
    static async Task CheckManualDays(){
        var s=new Workspace{User=123};
        var pick=new Pick{P=new Named{id=4,name="Project"},T=new Named{id=6,name="Task"}};s.Picks.Add(pick);
        var dates=new[]{new DateTime(2024,4,5),new DateTime(2024,4,1)};
        var plan=ManualDayBatch.Plan(s,dates,pick," Manual review ","90");
        Tests.Assert(plan.Count==2 && plan.Select(c=>c.Day).SequenceEqual(new[]{"2024-04-01","2024-04-05"}) &&
            plan.All(c=>c.Kind=="add" && c.Id==0 && c.CalendarKey==null && c.Hours==1.5 && c.Notes=="Manual review" && c.Key==pick.Key),
            "selected work dates create separate manual entries with the requested amount and assignment");
        Tests.Assert(s.Queue.Count==0 && s.Entries.Count==0,"manual date review makes no writes or inferred gap fills");
        Reject(()=>ManualDayBatch.Plan(s,new DateTime[0],pick,"","60"),"manual batch requires selected dates");
        Reject(()=>ManualDayBatch.Plan(s,new[]{dates[0],dates[0]},pick,"","60"),"duplicate manual dates rejected");
        Reject(()=>ManualDayBatch.Plan(s,new[]{DateTime.Today.AddDays(1)},pick,"","60"),"future manual dates rejected");
        Reject(()=>ManualDayBatch.Plan(s,dates,null,"","60"),"manual batch requires assigned task");
        Reject(()=>ManualDayBatch.Plan(s,dates,pick,new String('x',5001),"60"),"manual notes length validated");
        foreach(var amount in new[]{"","0","-1","1.5","1441","2h"})Reject(()=>ManualDayBatch.Plan(s,dates,pick,"",amount),"invalid manual minutes "+amount);
        Tests.Assert(ManualDayBatch.Plan(s,dates,pick,"","1")[0].Hours==1.0/60 && ManualDayBatch.Plan(s,dates,pick,"","1440")[0].Hours==24,"manual minutes accept supported boundaries");
        s.Entries.Add(new Entry{id=700,project=pick.P,task=pick.T,spent_date=plan[0].Day,hours=1.5,notes="Manual review"});
        Reject(()=>ManualDayBatch.Plan(s,dates,pick,"Manual review","90"),"saved duplicate blocks entire manual date batch");s.Entries.Clear();
        s.Queue.Add(plan[1]);
        Reject(()=>ManualDayBatch.Plan(s,dates,pick,"Manual review","90"),"pending duplicate blocks entire manual date batch");s.Queue.Clear();
        s.Stamps=true;
        var times=ManualDayBatch.Plan(s,dates,pick,"Manual review"," 09:15 - 10:45 ");
        Tests.Assert(times.All(c=>c.From=="09:15" && c.To=="10:45" && c.Hours==1.5),"manual timestamp interval applies independently to every selected date");
        foreach(var interval in new[]{"","9:00-10:00","10:00-09:00","09:00-09:00","23:00-00:00","09:00-25:00"})
            Reject(()=>ManualDayBatch.Plan(s,dates,pick,"",interval),"invalid manual interval "+interval);
        s.Stamps=false;
        try{CalendarBatch.Enqueue(s,plan,()=>{throw new System.IO.IOException();});}catch(System.IO.IOException){}
        Tests.Assert(s.Queue.Count==0,"failed journal save rolls back all manual dates");
        CalendarBatch.Enqueue(s,plan,()=>Store.Save(s));s=Store.Load();
        int posts=0;bool offline=true;
        var fake=new Fake();
        using(var api=new Harvest("42",Guid.NewGuid().ToString(),fake)){
            api.User=123;
            fake.Respond=(req,body)=>{
                if(req.Method==HttpMethod.Get){if(posts==1 && offline)throw new HttpRequestException();return "{\"time_entries\":[]}";}
                var expected=plan[posts];
                Tests.Assert(req.Method==HttpMethod.Post && req.RequestUri.AbsolutePath=="/v2/time_entries" && body.Contains(expected.Day) &&
                    body.Contains("\"hours\":1.5") && body.Contains("\"notes\":\"Manual review\"") && body.Contains("\"project_id\":4") && body.Contains("\"task_id\":6"),
                    "manual batch posts one ordinary reviewed Harvest entry per date");
                posts++;return Store.Json.Serialize(new Entry{id=800+posts,project=pick.P,task=pick.T,spent_date=expected.Day,hours=expected.Hours,notes=expected.Notes});
            };
            try{await new Sync(s,api,()=>Store.Save(s)).Flush();}catch(HttpRequestException){}
            s=Store.Load();
            Tests.Assert(posts==1 && s.Queue.Count==1 && s.Queue[0].Day=="2024-04-05" && s.Imported.Count==0,"partial manual submission retains only unfinished dates without calendar receipts");
            offline=false;await new Sync(s,api,()=>Store.Save(s)).Flush();
            Tests.Assert(posts==2 && s.Queue.Count==0 && s.Entries.Count==2,"manual batch resumes without reposting completed dates");
        }
    }
}

partial class Desktop {
    public void CheckUnderManualUi(){
        OpenReport(true);OpenUnderHours();
        var first=new DateTime(2024,4,1);underFrom.SelectedDate=first;underTo.SelectedDate=first.AddDays(4);
        s.Entries=new List<Entry>{UnderHoursTests.Item(1,1,6.5),UnderHoursTests.Item(2,2,7.75),UnderHoursTests.Item(3,3,8),UnderHoursTests.Item(4,5,5.25)};
        SearchUnderHours().GetAwaiter().GetResult();
        var list=Find<ListBox>("UnderList");
        Tests.Assert(list.SelectionMode==SelectionMode.Multiple && !B("UnderAdd").IsEnabled,"short-day results allow multiple selection and require dates before adding");
        B("UnderAll").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Tests.Assert(list.SelectedItems.Count==4 && B("UnderAdd").IsEnabled,"select all chooses only visible short dates");
        Snapshot("under-select.png");
        B("UnderClear").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Tests.Assert(list.SelectedItems.Count==0 && !B("UnderAdd").IsEnabled,"clear removes every selected date");
        list.SelectedItems.Add(underReport.Days.Single(d=>d.Date==first));list.SelectedItems.Add(underReport.Days.Single(d=>d.Date==first.AddDays(3)));
        Check("UnderZero").IsChecked=false;DrawUnderHours();
        Tests.Assert(list.SelectedItems.Count==1 && ((ShortDay)list.SelectedItems[0]).Date==first,"filtering removes hidden dates and keeps visible selection");
        list.SelectedItems.Add(underReport.Days.Single(d=>d.Date==first.AddDays(1)));
        OpenUnderManual();
        Tests.Assert(underManualOpen && underManualDates.Count==2 && Find<StackPanel>("UnderSearch").Visibility==Visibility.Collapsed,"selected dates open direct manual review");
        underProjects.SelectedIndex=0;underTasks.SelectedIndex=0;Box("UnderManualNotes").Text="Manual security review";Box("UnderManualAmount").Text="90";
        Tests.Assert(B("UnderManualSave").IsEnabled && L("UnderManualTotal").Text=="03:00 total","manual review shows total across selected dates");
        Box("UnderManualAmount").Text="0";
        Tests.Assert(!B("UnderManualSave").IsEnabled,"invalid manual amount disables submission");
        Box("UnderManualAmount").Text="90";Snapshot("under-manual.png");
        B("UnderBack").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Tests.Assert(!underManualOpen && list.SelectedItems.Count==2 && s.Entries.Count==4,"back preserves dates without adding entries");
        OpenUnderManual();Tests.Assert(Box("UnderManualNotes").Text=="","back discards manual draft");
        underProjects.SelectedIndex=0;underTasks.SelectedIndex=0;Box("UnderManualNotes").Text="Manual security review";Box("UnderManualAmount").Text="90";
        var pick=underTasks.SelectedItem as Pick;
        SaveUnderManual().GetAwaiter().GetResult();
        var added=s.Entries.Where(e=>e.notes=="Manual security review").ToList();
        Tests.Assert(added.Count==2 && added.All(e=>e.Key==pick.Key && e.hours==1.5) && added.Select(e=>e.spent_date).SequenceEqual(new[]{"2024-04-01","2024-04-02"}),
            "manual save creates one entry on each selected date");
        Tests.Assert(!underManualOpen && underReport.Days.Count==1 && underReport.Days[0].Date==first.AddDays(4) && list.SelectedItems.Count==0 &&
            L("UnderFeedback").Text.Contains("2 of 2 added"),"successful manual save refreshes gaps and removes dates reaching eight hours");
        list.SelectAll();s.Stamps=true;OpenUnderManual();underProjects.SelectedIndex=0;underTasks.SelectedIndex=0;
        Tests.Assert(Box("UnderManualAmount").Text=="09:00-10:00" && L("UnderManualAmountLabel").Text.Contains("HH:mm") && B("UnderManualSave").IsEnabled,"timestamp accounts get interval input in direct manual form");
        underFrom.SelectedDate=first.AddDays(1);
        Tests.Assert(!underManualOpen && underManualDates.Count==0 && list.SelectedItems.Count==0,"date changes discard stale manual draft and selections");
        Home();
    }
    public void CheckUnderManualOfflineUi(){
        OpenReport(true);OpenUnderHours();
        var first=new DateTime(2024,4,1);underFrom.SelectedDate=first;underTo.SelectedDate=first.AddDays(1);
        s.Entries.Clear();SearchUnderHours().GetAwaiter().GetResult();
        var list=Find<ListBox>("UnderList");list.SelectAll();
        preview=false;UpdateUnderSelection();
        Tests.Assert(!B("UnderAdd").IsEnabled,"sample reports cannot add to a real Harvest account");
        using(var client=new Harvest("42",Guid.NewGuid().ToString(),new Fake{Respond=(r,b)=>{throw new Exception("unexpected network request");}})){
            api=client;sampleReport=false;online=false;verified=false;UpdateUnderSelection();OpenUnderManual();
            underProjects.SelectedIndex=0;underTasks.SelectedIndex=0;Box("UnderManualNotes").Text="Offline manual review";
            string root=Store.Root;string blocked=System.IO.Path.Combine(root,"manual-blocked.tmp");
            System.IO.File.WriteAllText(blocked,"block directory creation");Store.Root=blocked;
            try{
                try{SaveUnderManual().GetAwaiter().GetResult();throw new Exception("failed save accepted");}catch(System.IO.IOException){}
                Tests.Assert(s.Queue.Count==0 && underManualOpen && underManualDates.Count==2 && underReport!=null,"failed manual persistence preserves review and adds no pending entries");
            }finally{Store.Root=root;System.IO.File.Delete(blocked);}
            SaveUnderManual().GetAwaiter().GetResult();
            Tests.Assert(s.Queue.Count==2 && s.Queue.All(c=>c.Kind=="add" && c.Hours==1 && c.CalendarKey==null) && s.Entries.Count==0 &&
                !underManualOpen && underReport==null && B("UnderExport").Visibility==Visibility.Collapsed && L("UnderFeedback").Text.Contains("0 of 2 added") &&
                L("UnderFeedback").Text.Contains("2 pending"),"offline manual submission queues all dates and invalidates stale report totals");
            Tests.Assert(Store.Load().Queue.Count==2,"manual date queue survives restart");
            preview=true;api=null;Home();
        }
    }
    public void CheckUnderHoursUi(){
        OpenReport(true);
        B("UnderHours").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Tests.Assert(underFrom.SelectedDate.Value.Day==1 && underTo.SelectedDate==DateTime.Today && Check("UnderWeekend").IsChecked==false,"custom search opens on this month through today");
        var first=new DateTime(2024,4,1);
        underFrom.SelectedDate=first;underTo.SelectedDate=first.AddDays(6);
        s.Entries=new List<Entry>{UnderHoursTests.Item(1,1,6.5),UnderHoursTests.Item(2,2,7.75),UnderHoursTests.Item(3,3,8),UnderHoursTests.Item(4,5,5.25)};
        B("UnderFind").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Tests.Assert(underReport.Days.Count==4 && L("UnderMissing").Text=="12:30 missing","custom search counts gaps across dates");
        Snapshot("under-hours.png");ExcelExport.SaveDays(underReport,System.IO.Path.Combine(Store.Root,"under-hours.xlsx"));
        Check("UnderZero").IsChecked=false;DrawUnderHours();
        Tests.Assert(underReport.Days.Count==3 && underReport.TotalMissing==16200,"change filters without reloading entries");
        Check("UnderZero").IsChecked=true;Check("UnderWeekend").IsChecked=true;DrawUnderHours();
        Tests.Assert(underReport.Days.Count==6 && underReport.TotalMissing==102600,"weekend filter recomputes missing time above 24 hours");
        ExcelExport.SaveDays(underReport,System.IO.Path.Combine(Store.Root,"under-weekends.xlsx"));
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
