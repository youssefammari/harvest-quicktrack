using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

partial class Desktop {
    public void CheckBatchUi(){
        OpenCalendar();SwitchRange("Custom");
        calFrom.SelectedDate=DateTime.Today.AddDays(-2);calThrough.SelectedDate=DateTime.Today;
        LoadCalendar().GetAwaiter().GetResult();
        Box("CalTitle").Text="review";
        Tests.Assert(visibleEligible.Count==3 && checkedEvents.Count==0,"three matching meetings on different dates");
        var mark=(CheckBox)calendarRows[visibleEligible.First()].Children[0];
        mark.IsChecked=true;mark.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        Tests.Assert(checkedEvents.Count==1 && selectedMeeting==null,"checking one event does not open single form");
        B("BatchAll").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Tests.Assert(checkedEvents.Count==3 && checkedEvents.All(x=>x.Title.Contains("review")),"select all limited to title matches");
        Snapshot("batch-select.png");
        Box("CalTitle").Text="stand-up";
        Tests.Assert(checkedEvents.Count==0 && !B("BatchOpen").IsEnabled,"hidden selections removed");
        Box("CalTitle").Text="review";MarkVisible(true);OpenBatch();
        Tests.Assert(batch.Rows.Count==3 && L("BatchTotal").Text=="3h 00m total" && !B("BatchSave").IsEnabled,"review original durations requires project and task");
        B("CalBack").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Tests.Assert(!batchOpen && checkedEvents.Count==3 && TitleFilter=="review","back keeps filter and selected meetings");
        OpenBatch();batchProjects.SelectedItem=batchProjects.Items.Cast<Pick>().First(x=>x.P.name=="Cloud assurance");
        batchTasks.SelectedItem=batchTasks.Items.Cast<Pick>().First(x=>x.T.name=="Architecture review");
        var pick=batchTasks.SelectedItem as Pick;
        Box("BatchMinutes").Text="0";
        Tests.Assert(!B("BatchSave").IsEnabled && L("BatchTotal").Text=="","zero duration blocked");
        Box("BatchMinutes").Text="120";
        Tests.Assert(B("BatchSave").IsEnabled && L("BatchTotal").Text=="6h 00m total" && batchAmounts.All(t=>t.Text=="120 min"),"120 minutes each produces six hours across three events");
        var first=(StackPanel)Find<StackPanel>("BatchRows").Children[0];
        ((TextBox)first.Children[1]).Text="Cloud architecture review · Access controls";
        Snapshot("batch-review.png");
        int oldCount=s.Entries.Count;
        SaveBatch().GetAwaiter().GetResult();
        var added=s.Entries.Skip(oldCount).ToList();
        Tests.Assert(added.Count==3 && added.All(e=>e.Key==pick.Key && e.hours==2) &&
            added.Select(e=>e.spent_date).SequenceEqual(new[]{Workspace.Date(DateTime.Today.AddDays(-2)),Workspace.Date(DateTime.Today.AddDays(-1)),Workspace.Today}),
            "three individual two-hour entries on their original dates");
        Tests.Assert(added[0].notes.EndsWith("Access controls") && added[1].notes=="Cloud architecture review","per-event note edits");
        Tests.Assert(TitleFilter=="review" && checkedEvents.Count==0 && visibleEligible.Count==0 && !batchOpen,"saved events cannot be checked again");
        Box("CalTitle").Clear();MarkVisible(true);
        Tests.Assert(checkedEvents.Count==6,"select all skips already imported occurrences");
        SwitchRange("Today");Tests.Assert(checkedEvents.Count==0,"range change clears selection");
        Home();
    }
}
static class BatchTests {
    static Appointment Meeting(int day,int hour,int minutes){
        var d=new DateTime(2024,2,day,hour,0,0);
        return new Appointment{Start=d.ToString("s"),End=d.AddMinutes(minutes).ToString("s"),Minutes=minutes,Subject="Team sync",Uid="recurring",Organizer="Private organizer"};
    }
    static void Reject(Action act,string name){
        try{act();}catch(Problem){Tests.Assert(true,name);return;}
        throw new Exception("Expected rejection: "+name);
    }
    public static async Task Check(){
        var p=new Pick{P=new Named{id=4,name="Sample"},T=new Named{id=6,name="Planning"}};
        var s=new Workspace{User=123};s.Picks.Add(p);
        var events=new[]{Meeting(1,9,30),Meeting(2,11,45),Meeting(3,14,60)};
        var batch=new CalendarBatch(events);
        Tests.Assert(batch.Plan(s,p,"").Select(x=>x.Hours).SequenceEqual(new[]{.5,.75,1.0}),"blank override preserves individual durations");
        foreach(var input in new[]{"-1","1.5","1441","2h"})Reject(()=>batch.Plan(s,p,input),"invalid batch minutes "+input);
        Reject(()=>new CalendarBatch(new[]{events[0],events[0]}).Plan(s,p,"120"),"duplicate occurrence blocked within plan");
        var same=new CalendarBatch(new[]{Meeting(1,9,30),Meeting(1,12,30)});
        Tests.Assert(same.Plan(s,p,"120").Select(x=>x.Notes).Distinct().Count()==2,"same-day repeated titles show distinct start times");
        same.Rows[0].Notes=same.Rows[1].Notes;
        Reject(()=>same.Plan(s,p,"120"),"ambiguous equal entries require distinct notes");
        events[1].Cancelled=true;
        Reject(()=>batch.Plan(s,p,"120"),"cancelled meeting blocked before writing");
        events[1].Cancelled=false;
        var tomorrow=new Appointment{Start=DateTime.Today.AddDays(1).ToString("s"),End=DateTime.Today.AddDays(1).AddHours(1).ToString("s")};
        Tests.Assert(CalendarBatch.Block(s,tomorrow)!=null && CalendarBatch.Block(s,Meeting(1,23,120))!=null,"future and multi-day events excluded");
        s.Stamps=true;
        var times=batch.Plan(s,p,"120");
        Tests.Assert(times[0].From=="09:00" && times[0].To=="11:00" && times[1].From=="11:00" && times[1].To=="13:00","timestamp batch uses each meeting start");
        Reject(()=>new CalendarBatch(new[]{Meeting(1,23,20)}).Plan(s,p,"120"),"timestamp overflow blocked");
        s.Stamps=false;
        var plan=batch.Plan(s,p,"120");
        try{CalendarBatch.Enqueue(s,plan,()=>{throw new IOException();});}catch(IOException){}
        Tests.Assert(s.Queue.Count==0,"local save failure rolls back entire group");
        CalendarBatch.Enqueue(s,plan,()=>Store.Save(s));
        s=Store.Load();
        Tests.Assert(s.Queue.Count==3 && s.Queue.All(c=>c.Hours==2) && s.Queue.Select(c=>c.CalendarKey).Distinct().Count()==3,"offline group recovers with distinct receipts");
        Reject(()=>batch.Plan(s,p,"120"),"pending imports protected");
        var f=new Fake();int posts=0;bool outage=true;
        using(var api=new Harvest("42",Guid.NewGuid().ToString(),f)){
            api.User=123;
            f.Respond=(req,b)=>{
                var expected=plan[posts];
                if(req.Method==HttpMethod.Get){
                    if(posts==1 && outage)throw new HttpRequestException();
                    Tests.Assert(req.RequestUri.Query.Contains("from="+expected.Day+"&to="+expected.Day),"duplicate preflight uses occurrence day");
                    return @"{""time_entries"":[]}";
                }
                Tests.Assert(req.Method==HttpMethod.Post && b.Contains(expected.Day) && b.Contains("\"hours\":2") &&
                    b.Contains("\"project_id\":4") && b.Contains("\"task_id\":6") && !b.Contains("Private organizer"),"separate dated Harvest POST with shared assignment");
                posts++;
                return Store.Json.Serialize(new Entry{id=800+posts,project=p.P,task=p.T,spent_date=expected.Day,hours=2,notes=expected.Notes});
            };
            try{await new Sync(s,api,()=>Store.Save(s)).Flush();}catch(HttpRequestException){}
            s=Store.Load();
            Tests.Assert(posts==1 && s.Queue.Count==2 && s.Imported.Count==1,"interruption keeps only unfinished batch items queued");
            outage=false;await new Sync(s,api,()=>Store.Save(s)).Flush();
            Tests.Assert(posts==3 && s.Queue.Count==0 && s.Imported.Count==3,"reconnect finishes remaining entries without duplicates");
        }
    }
}
