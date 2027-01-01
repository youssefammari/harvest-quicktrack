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
        Box("CalTitle").Text="review";MarkVisible(true);OpenBatch().GetAwaiter().GetResult();
        Tests.Assert(batch.Rows.Count==3 && L("BatchTotal").Text=="3h 00m total" && !B("BatchSave").IsEnabled,"review original durations requires project and task");
        B("CalBack").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Tests.Assert(!batchOpen && checkedEvents.Count==3 && TitleFilter=="review","back keeps filter and selected meetings");
        OpenBatch().GetAwaiter().GetResult();batchProjects.SelectedItem=batchProjects.Items.Cast<Pick>().First(x=>x.P.name=="Cloud assurance");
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
        batchAction.SelectedIndex=1;
        Tests.Assert(checkedEvents.Count==0 && visibleEligible.Count==3,"modify selects only Added events and clears add selections");
        MarkVisible(true);Snapshot("batch-manage-select.png");
        MarkVisible(true);OpenBatch().GetAwaiter().GetResult();
        Tests.Assert(batch.Kind=="edit" && batch.Rows.Select(r=>r.Notes).SequenceEqual(added.Select(e=>e.notes)) &&
            L("BatchTotal").Text=="6h 00m total" && B("BatchSave").IsEnabled,"modify loads saved notes and durations without requiring reassignment");
        var ids=added.Select(e=>e.id).ToArray();
        var modifyRow=(StackPanel)Find<StackPanel>("BatchRows").Children[0];
        ((TextBox)modifyRow.Children[2]).Text="Revised review notes";
        batchProjects.SelectedItem=batchProjects.Items.Cast<Pick>().First(x=>x.P.name=="Security operations");
        Box("BatchMinutes").Text="90";
        Tests.Assert(B("BatchSave").IsEnabled && L("BatchTotal").Text=="4h 30m total","bulk modify previews changed assignment and duration");
        Snapshot("batch-modify.png");
        SaveBatch().GetAwaiter().GetResult();
        var modified=s.Entries.Where(e=>ids.Contains(e.id)).ToList();
        Tests.Assert(s.Entries.Count==oldCount+3 && modified.Count==3 && modified.All(e=>e.hours==1.5 && e.project.name=="Security operations") &&
            modified[0].notes=="Revised review notes" && s.Imported.Count==3,"modify updates original IDs without creating new entries or losing receipts");
        MarkVisible(true);Box("CalTitle").Text="stand-up";
        Tests.Assert(checkedEvents.Count==0 && visibleEligible.Count==0,"modify filter removes hidden saved selections");
        Box("CalTitle").Text="review";batchAction.SelectedIndex=2;MarkVisible(true);OpenBatch().GetAwaiter().GetResult();
        Tests.Assert(batch.Kind=="delete" && Find<Border>("BatchFields").Visibility==Visibility.Collapsed &&
            ((TextBox)((StackPanel)Find<StackPanel>("BatchRows").Children[0]).Children[2]).IsReadOnly,"remove review hides assignment fields and protects notes");
        Snapshot("batch-remove.png");
        B("CalBack").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Tests.Assert(s.Imported.Count==3 && s.Entries.Count==oldCount+3 && checkedEvents.Count==3,"back from remove leaves saved entries intact");
        OpenBatch().GetAwaiter().GetResult();
        // Exercise the submission after confirmation without opening a modal dialog in the test runner.
        SubmitBatch(batch.Plan(s,null,"")).GetAwaiter().GetResult();
        Tests.Assert(s.Imported.Count==0 && s.Entries.Count==oldCount && visibleEligible.Count==0 &&
            L("BatchFeedback").Text.Contains("3 of 3 removed"),"remove deletes linked entries and clears receipts only after submission");
        batchAction.SelectedIndex=0;
        Tests.Assert(visibleEligible.Count==3,"removed events can be added again");
        SwitchRange("Today");Tests.Assert(checkedEvents.Count==0,"range change clears selection");
        Home();
    }
    void WaitForCalendarUi(Func<Task> action){
        var previous=System.Threading.SynchronizationContext.Current;
        System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(w.Dispatcher));
        try{
            var task=action();
            if(!task.IsCompleted){
                var frame=new System.Windows.Threading.DispatcherFrame();
                task.ContinueWith(done=>w.Dispatcher.BeginInvoke(new Action(()=>frame.Continue=false)));
                System.Windows.Threading.Dispatcher.PushFrame(frame);
            }
            task.GetAwaiter().GetResult();
        }finally{System.Threading.SynchronizationContext.SetSynchronizationContext(previous);}
    }
    public void CheckManageRemoteUi(){
        OpenCalendar();
        var day=DateTime.Today.AddDays(-45);
        var item=new Appointment{Start=day.AddHours(9).ToString("s"),End=day.AddHours(10).ToString("s"),Minutes=60,Subject="Older review",Uid="older"};
        meetings.Clear();meetings.Add(item);loadedRange=CalendarRange.Make("Custom",s,DateTime.Today,day,day);
        string key=item.Key(day);s.Imported[key]=990;
        var entry=new Entry{id=990,project=s.Picks[0].P,task=s.Picks[0].T,spent_date=Workspace.Date(day),hours=2.5,notes="Current Harvest notes",updated_at="remote-v1"};
        var f=new Fake();int gets=0;
        using(var client=new Harvest("42",Guid.NewGuid().ToString(),f)){
            f.Respond=(req,body)=>{
                Tests.Assert(req.Method==HttpMethod.Get && req.RequestUri.AbsolutePath=="/v2/time_entries/990","older-entry review fetches linked ID without writes");
                gets++;return Store.Json.Serialize(entry);
            };
            preview=false;online=true;verified=false;api=client;
            ListCalendar();batchAction.SelectedIndex=1;MarkVisible(true);WaitForCalendarUi(OpenBatch);
            Tests.Assert(gets==1 && batch.Rows[0].Notes==entry.notes && L("BatchTotal").Text=="2h 30m total" && s.Queue.Count==0,
                "online review loads current older Harvest values outside tracker cache");
            B("CalBack").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            online=false;
            try{WaitForCalendarUi(OpenBatch);throw new Exception("missing cache accepted");}catch(Problem){Tests.Assert(!batchOpen,"offline older review requires cached entry");}
            s.Entries.Add(entry);WaitForCalendarUi(OpenBatch);
            batch.Rows[0].Notes="Offline correction";
            WaitForCalendarUi(SaveBatch);
            Tests.Assert(gets==1 && s.Queue.Count==1 && s.Queue[0].Kind=="edit" && s.Imported[key]==990 &&
                L("BatchFeedback").Text.Contains("0 of 1 updated") && L("BatchFeedback").Text.Contains("1 pending") && visibleEligible.Count==0,
                "offline modify retains receipt, blocks reselection and reports pending rather than success");
            Tests.Assert(calendarRows[item].Children.OfType<Button>().Single().Content is StackPanel &&
                ((DockPanel)((StackPanel)((Button)calendarRows[item].Children[1]).Content).Children[0]).Children.OfType<TextBlock>().First().Text=="Pending",
                "pending modification replaces Added badge");
            s.Queue.Clear();ListCalendar();MarkVisible(true);online=true;entry.is_locked=true;
            s.Entries.Remove(entry);
            try{WaitForCalendarUi(OpenBatch);throw new Exception("remote lock accepted");}catch(Problem){Tests.Assert(!batchOpen && s.Queue.Count==0,"online review rejects a freshly locked entry");}
            preview=true;api=null;Home();
        }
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
        await CheckManage(events,p);
    }
    static async Task CheckManage(Appointment[] events,Pick p){
        var s=new Workspace{User=123};s.Picks.Add(p);
        var other=new Pick{P=new Named{id=7,name="Other project"},T=new Named{id=8,name="Other task"}};s.Picks.Add(other);
        var originals=new System.Collections.Generic.Dictionary<string,Entry>();
        for(int i=0;i<events.Length;i++){
            var pick=i==1?other:p;
            var entry=new Entry{id=900+i,project=pick.P,task=pick.T,spent_date=Workspace.Date(events[i].Begin),hours=1.1234+i,
                notes="Saved Harvest notes "+i,started_time="10:15",ended_time="11:45",updated_at="version1"};
            string key=events[i].Key(events[i].Begin);
            s.Entries.Add(entry);s.Imported[key]=entry.id;originals[key]=entry;
        }
        var edit=new CalendarBatch(events,"edit",originals);
        var plan=edit.Plan(s,null,"");
        Tests.Assert(plan.Zip(s.Entries,(c,e)=>c.Kind=="edit" && c.Id==e.id && c.Version==e.updated_at && c.Key==e.Key &&
            c.Hours==e.hours && c.Notes==e.notes && c.Day==e.spent_date).All(x=>x),"blank modify fields preserve exact saved values and versioned IDs");
        Tests.Assert(plan.All(c=>c.Id!=0) && s.Queue.Count==0,"review makes no queued changes");
        s.Stamps=true;
        Tests.Assert(edit.Plan(s,null,"").All(c=>c.From=="10:15" && c.To=="11:45"),"blank timestamp modification preserves saved intervals");
        events[0].AllDay=true;
        Tests.Assert(edit.Plan(s,null,"")[0].Hours==originals[events[0].Key(events[0].Begin)].hours,"saved all-day event can be modified without reentering duration");
        events[0].AllDay=false;
        Tests.Assert(edit.Plan(s,other,"120").All(c=>c.From=="10:15" && c.To=="12:15" && c.Key==other.Key && c.Hours==2),"timestamp override starts at saved Harvest time rather than Outlook time");
        Reject(()=>edit.Plan(s,null,"1440"),"timestamp modify overflow blocked");
        s.Stamps=false;
        var remove=new CalendarBatch(events,"delete",originals);
        Tests.Assert(remove.Plan(s,null,"").All(c=>c.Kind=="delete" && c.Id>0 && c.Version=="version1"),"remove uses saved IDs and optimistic versions");
        s.Queue.Add(new Change{Kind="edit",Id=900});
        Reject(()=>edit.Plan(s,null,""),"pending ID blocks modify even without calendar fingerprint");
        Reject(()=>remove.Plan(s,null,""),"pending ID blocks removal");s.Queue.Clear();
        s.Entries[0].is_locked=true;
        Reject(()=>remove.Plan(s,null,""),"locked entry blocks batch removal");s.Entries[0].is_locked=false;
        s.Entries[1].is_running=true;
        Reject(()=>edit.Plan(s,null,""),"running entry blocks batch modification");s.Entries[1].is_running=false;
        string firstKey=events[0].Key(events[0].Begin);
        s.Imported[firstKey]=12345;
        Reject(()=>edit.Plan(s,null,""),"receipt changed during review blocks write");s.Imported[firstKey]=900;
        try{CalendarBatch.Enqueue(s,plan,()=>{throw new IOException();});}catch(IOException){}
        Tests.Assert(s.Queue.Count==0 && s.Imported.Count==3,"failed persistence rolls back modify queue and retains receipts");
        // Remote snapshots can be older than the normal 14-day tracker cache.
        s.Entries.Clear();
        Tests.Assert(edit.Plan(s,null,"").Count==3,"manage older entries from fetched snapshots without tracker cache");
        edit.Rows[0].Notes="Revised notes";
        plan=edit.Plan(s,other,"90");
        var server=originals.Values.ToDictionary(e=>e.id,e=>e);
        int writes=0;bool outage=true;
        var f=new Fake();
        using(var api=new Harvest("42",Guid.NewGuid().ToString(),f)){
            api.User=123;
            f.Respond=(req,body)=>{
                string path=req.RequestUri.AbsolutePath;
                if(req.Method==HttpMethod.Get && path.EndsWith("/time_entries"))return "{\"time_entries\":[]}";
                long id=Int64.Parse(path.Substring(path.LastIndexOf('/')+1));
                if(req.Method==HttpMethod.Get){
                    if(writes==1 && outage)throw new HttpRequestException();
                    return Store.Json.Serialize(server[id]);
                }
                Tests.Assert(req.Method==new HttpMethod("PATCH"),"bulk modification uses PATCH on saved entry IDs");
                var c=plan.Single(x=>x.Id==id);
                Tests.Assert(body.Contains("\"hours\":1.5") && body.Contains("\"project_id\":7") && body.Contains("\"task_id\":8") &&
                    body.Contains(c.Day) && !body.Contains(c.CalendarKey) && !body.Contains("Private organizer"),"modify sends only reviewed time entry fields");
                server[id]=new Entry{id=id,project=other.P,task=other.T,spent_date=c.Day,hours=c.Hours,notes=c.Notes,updated_at="version2"};
                writes++;return Store.Json.Serialize(server[id]);
            };
            CalendarBatch.Enqueue(s,plan,()=>Store.Save(s));
            try{await new Sync(s,api,()=>Store.Save(s)).Flush();}catch(HttpRequestException){}
            s=Store.Load();
            Tests.Assert(writes==1 && s.Queue.Count==2 && s.Imported.Count==3,"interrupted modification keeps unmodified items pending and all receipts");
            outage=false;await new Sync(s,api,()=>Store.Save(s)).Flush();
            Tests.Assert(writes==3 && s.Queue.Count==0 && s.Imported.Values.OrderBy(x=>x).SequenceEqual(new long[]{900,901,902}),"modify reconnect updates each original entry once");
            originals=events.ToDictionary(e=>e.Key(e.Begin),e=>server[s.Imported[e.Key(e.Begin)]]);
            remove=new CalendarBatch(events,"delete",originals);
            var deletes=remove.Plan(s,null,"");
            int removed=0;outage=true;
            f.Respond=(req,body)=>{
                long id=Int64.Parse(req.RequestUri.AbsolutePath.Substring(req.RequestUri.AbsolutePath.LastIndexOf('/')+1));
                if(req.Method==HttpMethod.Get){
                    if(removed==1 && outage)throw new HttpRequestException();
                    return Store.Json.Serialize(server[id]);
                }
                Tests.Assert(req.Method==HttpMethod.Delete && body=="" && deletes.Any(c=>c.Id==id),"bulk removal sends DELETE only to linked entry IDs");
                server.Remove(id);removed++;return "";
            };
            CalendarBatch.Enqueue(s,deletes,()=>Store.Save(s));
            Tests.Assert(s.Imported.Count==3,"queued deletion keeps receipts until server acknowledgement");
            try{await new Sync(s,api,()=>Store.Save(s)).Flush();}catch(HttpRequestException){}
            s=Store.Load();
            Tests.Assert(removed==1 && s.Queue.Count==2 && s.Imported.Count==2 && !s.Imported.ContainsKey(firstKey),"interrupted removal clears only acknowledged receipt");
            outage=false;await new Sync(s,api,()=>Store.Save(s)).Flush();
            Tests.Assert(removed==3 && s.Queue.Count==0 && s.Imported.Count==0 && server.Count==0,"remove reconnect finishes remaining IDs without repeated deletion");
            Tests.Assert(CalendarBatch.Block(s,events[0])==null,"confirmed removal allows reimport");
            // A change or lock after review must pause the queue before a destructive request.
            foreach(string kind in new[]{"edit","delete"})foreach(string state in new[]{"changed","locked","running"}){
                var original=originals[firstKey];
                s.Imported[firstKey]=original.id;
                s.Queue.Add(new Change{Kind=kind,Id=original.id,Version="version2",CalendarKey=firstKey,Day=original.spent_date,P=other.P.id,T=other.T.id});
                f.Respond=(req,body)=>{
                    Tests.Assert(req.Method==HttpMethod.Get,"concurrent "+state+" preflight makes no "+kind+" write");
                    return Store.Json.Serialize(new Entry{id=original.id,project=other.P,task=other.T,updated_at=state=="changed"?"version3":"version2",is_locked=state=="locked",is_running=state=="running"});
                };
                await new Sync(s,api,()=>{}).Flush();
                Tests.Assert(s.Queue.Count==1 && s.Queue[0].Reason!=null && s.Imported.ContainsKey(firstKey),state+" saved entry blocks "+kind+" and retains receipt");
                s.Queue.Clear();
            }
            foreach(string kind in new[]{"edit","delete"}){
                var original=originals[firstKey];int attempted=0;
                s.Queue.Add(new Change{Kind=kind,Id=original.id,Version="version2",CalendarKey=firstKey,Day=original.spent_date,P=other.P.id,T=other.T.id,Hours=1.5,Notes="Uncertain edit"});
                f.Respond=(req,body)=>{
                    if(req.Method==HttpMethod.Get)return req.RequestUri.AbsolutePath.EndsWith("/time_entries")?"{\"time_entries\":[]}":Store.Json.Serialize(original);
                    attempted++;throw new HttpRequestException();
                };
                try{await new Sync(s,api,()=>Store.Save(s)).Flush();}catch(HttpRequestException){}
                s=Store.Load();await new Sync(s,api,()=>Store.Save(s)).Flush();
                Tests.Assert(attempted==1 && s.Queue[0].Sent && s.Imported.ContainsKey(firstKey),"uncertain "+kind+" keeps receipt and cannot be replayed automatically");
                s.Queue.Clear();
            }
        }
    }
}
