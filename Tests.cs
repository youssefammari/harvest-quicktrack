using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

class Fake:HttpMessageHandler {
    public Func<HttpRequestMessage,string,string> Respond;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r,CancellationToken ct){
        if(r.Headers.Authorization.Scheme!="Bearer")throw new Exception("authorization");
        if(r.RequestUri.AbsoluteUri=="https://id.getharvest.com/api/v2/accounts"){
            if(r.Headers.Contains("Harvest-Account-Id"))throw new Exception("directory headers");
        }else if(r.RequestUri.Host!="api.harvestapp.com" || r.Headers.GetValues("Harvest-Account-Id").Single()!="42")throw new Exception("headers");
        var text=Respond(r,r.Content==null?"":await r.Content.ReadAsStringAsync());
        return new HttpResponseMessage(text=="missing"?HttpStatusCode.NotFound:text=="restricted"?HttpStatusCode.Forbidden:text=="denied"?HttpStatusCode.Unauthorized:HttpStatusCode.OK){Content=new StringContent(text)};
    }
}
partial class Desktop {
    public void Snapshot(string path){
        var root=(FrameworkElement)w.Content;
        root.UpdateLayout();root.InvalidateMeasure();root.Measure(new Size(432,1000));root.Arrange(new Rect(0,0,432,root.DesiredSize.Height));
        var image=new RenderTargetBitmap(432,(int)Math.Ceiling(root.ActualHeight),96,96,PixelFormats.Pbgra32);
        image.Render(root);
        if(path=="preview.png"){
            var pixel=new byte[4];image.CopyPixels(new Int32Rect(7,75,1,1),pixel,4,0);
            Tests.Assert(pixel[3]>=193 && pixel[3]<=195,"translucent window pixels");
        }
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
        using(var file=File.Create(path))png.Save(file);
    }
    public void CheckShell(){
        w.Opacity=0; w.ShowActivated=false; w.ShowInTaskbar=false; Attach(); w.Show();
        AssertShell(); w.Close();
    }
    void AssertShell(){
        Tests.Assert(tray!=null && tray.Visible,"tray initialized");
        quick.IsDropDownOpen=true; w.UpdateLayout();quick.IsDropDownOpen=false;
        Expand(false);
        var frame=new System.Windows.Threading.DispatcherFrame();
        var delay=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(430)};
        delay.Tick+=(a,b)=>{delay.Stop();frame.Continue=false;};
        delay.Start();System.Windows.Threading.Dispatcher.PushFrame(frame);
        w.UpdateLayout();Tests.Assert(w.ActualHeight<160 && w.ActualHeight>100,"compact window after animation");
        Expand(true);Settings();Home();Tests.Assert(w.IsLoaded,"window, picker, preferences and animations");
    }
    public void CheckUi(){
        Snapshot("preview.png");
        Settings();Snapshot("settings.png");Find<System.Windows.Controls.Slider>("Transparency").Value=36;
        Tests.Assert(Math.Abs(((Brush)w.Resources["GlassTint"]).Opacity-.64)<.001,"live background transparency");
        Check("Light").IsChecked=true; Apply();Tests.Assert(s.Light && s.Transparency==36,"appearance preferences");
        Snapshot("light.png"); s.Light=false;s.Transparency=24;Theme();
        OpenReport(true);
        Tests.Assert(report!=null && report.Totals(0).Sum(x=>x.Hours)==3.5,"report screen");
        Snapshot("report.png");
        Period(2);SaveSample();Home();
        var expected=shortcuts[2].Key;quick.SelectedIndex=3; Tests.Assert(s.Running()!=null && s.Running().Key==expected,"start from full assignment list");Toggle(false).GetAwaiter().GetResult();
        Choose(s.Picks.First());
        B("Play").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Tests.Assert(s.Running()!=null,"widget starts selected task");
        s.Running().timer_started_at=DateTimeOffset.UtcNow.AddMinutes(-42).AddSeconds(-18).ToString("o");Tick();
        details.Height=0; Snapshot("compact.png");details.Height=Double.NaN;
        B("Play").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Tests.Assert(s.Running()==null,"widget stops timer");
        Edit(null);Box("Amount").Text="1.25";SaveEntry().GetAwaiter().GetResult();
        Tests.Assert(s.Entries.First().hours==1.25,"manual form");
        s.Light=true;Theme();Page("Account");Snapshot("wizard.png");
    }
    void SaveSample(){ExcelExport.Save(report,"sample.xlsx");}
    public void CheckCalendarUi(){
        OpenCalendar();
        Tests.Assert(meetings.Count==3,"today event list");
        Snapshot("calendar.png");
        SwitchRange("Custom");
        calFrom.SelectedDate=DateTime.Today.AddDays(-2);
        calThrough.SelectedDate=DateTime.Today.AddDays(-1);
        LoadCalendar().GetAwaiter().GetResult();
        Tests.Assert(meetings.Count==6,"inclusive custom range");
        SelectAppointment(meetings[1]);
        calProjects.SelectedIndex=1;calTasks.SelectedIndex=0;
        Tests.Assert(calTasks.SelectedItem!=null && Box("CalAmount").Text=="60","select project, task and duration");
        Snapshot("assign.png");
        SaveAppointment().GetAwaiter().GetResult();
        Tests.Assert(s.Entries.Last().spent_date==Workspace.Date(DateTime.Today.AddDays(-2)) && s.Entries.Last().hours==1,"event submitted on occurrence date");
        SelectAppointment(meetings[1]);Tests.Assert(!B("CalSave").IsEnabled,"already added event disabled");
        Home();Tests.Assert(meetings.Count==0 && L("CalBy").Text=="","clear calendar on return");
    }
}
class Tests {
    public static void Assert(bool pass,string title){if(!pass)throw new Exception(title);Console.WriteLine("PASS "+title);}
    [STAThread] static int Main(string[] args){
        try{
            Store.Root=Path.GetFullPath("test-cache");
            CheckReport();
            CheckCalendar().GetAwaiter().GetResult();
            Integration().GetAwaiter().GetResult();
            new Application();new Desktop(true).CheckUi();new Desktop(true).CheckCalendarUi(); if(args.Contains("--shell"))new Desktop(true).CheckShell();
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
    static async Task CheckCalendar(){
        var s=new Workspace{First=DayOfWeek.Sunday};
        var date=new DateTime(2024,2,29);
        var range=CalendarRange.Make("Month",s,date);
        Assert(range.From.Day==1 && range.Until==new DateTime(2024,3,1),"calendar leap month");
        Assert(CalendarRange.Make("Week",s,date).From==new DateTime(2024,2,25),"calendar week preference");
        try{CalendarRange.Make("Custom",s,date,date,date.AddDays(-1));throw new Exception("reversed range");}catch(Problem){Assert(true,"invalid dates rejected");}
        // Keep the actual filter, sorting, expansion and JSON conversion. Substitute only the Outlook COM source.
        var script=OutlookReader.Script();
        var start=script.IndexOf("$Outlook = New-Object",StringComparison.Ordinal);
        var end=script.IndexOf("$Items.Sort",StringComparison.Ordinal);
        if(start<0||end<start)throw new Exception("No mock seam");
        script=script.Substring(0,start)+@"
        $Items = [pscustomobject]@{IncludeRecurrences=$false;Sorted=$false}
        $Items|Add-Member ScriptMethod Sort {param($key) $this.Sorted=($key -eq '[Start]')}
        $Items|Add-Member ScriptMethod Restrict {
            param($query)
            if(!$this.Sorted -or !$this.IncludeRecurrences -or !$query.StartsWith('[Start] < ') -or !$query.Contains('AND [End] > ')){throw 'filter'}
            foreach($a in @($Start.AddMinutes(-45),$Start.AddHours(9),$Start.AddDays(7).AddHours(9),$End)){
                [pscustomobject]@{Subject='Café & test';Organizer='Private organizer';Start=$a;End=$a.AddMinutes(45);Duration=45;EntryID='series';AllDayEvent=$false;MeetingStatus=0}
            }
        }
        "+script.Substring(end);
        var items=OutlookReader.Read(range,script);
        Assert(items.Count==2 && items[0].Subject=="Café & test" && items[1].Organizer=="Private organizer","PowerShell JSON, recurrence and exclusive boundaries");
        var p=new Pick{P=new Named{id=7,name="Example"},T=new Named{id=8,name="Example task"}};s.Picks.Add(p);
        var ev=items.First();
        var c=ev.Assign(s,p,ev.Begin.Date,"Reviewed note",ev.Prefill(ev.Begin.Date,false));
        Assert(c.Day=="2024-02-01" && c.Hours==.75 && c.CalendarKey!=items.Last().Key(items.Last().Begin),"recurrence identity and minutes");
        var multi=new Appointment{Start="2024-01-31T23:30:00",End="2024-02-01T02:00:00",Minutes=150};
        Assert(multi.Prefill(multi.Begin.Date,false)=="30" && multi.Prefill(multi.LastDay,false)=="120","overnight day split");
        multi.AllDay=true;Assert(multi.Prefill(multi.Begin.Date,false)=="","all-day work requires explicit hours");
        s.Queue.Add(c);
        try{ev.Assign(s,p,ev.Begin.Date,"Other","12");throw new Exception("duplicate");}catch(Problem){Assert(true,"queued occurrence protected");}
        var f=new Fake();using(var api=new Harvest("42",Guid.NewGuid().ToString(),f)){
            api.User=123;
            f.Respond=(req,b)=>{
                if(req.Method==HttpMethod.Get){
                    Assert(req.RequestUri.Query.Contains("from=2024-02-01&to=2024-02-01"),"check event date before POST");
                    return @"{""time_entries"":[]}";
                }
                Assert(req.Method==HttpMethod.Post && b.Contains("2024-02-01") && b.Contains("0.75") && b.Contains("Reviewed note") && !b.Contains("organizer") && !b.Contains("Café") && !b.Contains(c.CalendarKey),"event POST contains only reviewed data");
                return Store.Json.Serialize(new Entry{id=701,project=p.P,task=p.T,spent_date=c.Day,hours=c.Hours});
            };
            await new Sync(s,api,()=>Store.Save(s)).Flush();
            Assert(Store.Load().Imported[c.CalendarKey]==701,"import receipt persisted");
            s.RecordImport(new Change{Kind="delete",Id=701},null);
            Assert(s.Imported.Count==0,"confirmed deletion permits reimport");
            s.Stamps=true;
            var stamp=ev.Assign(s,p,ev.Begin.Date,"Meeting",ev.Prefill(ev.Begin.Date,true));
            f.Respond=(req,b)=>{Assert(b.Contains("09:00") && b.Contains("09:45") && !b.Contains("hours"),"calendar timestamp account");return "{}";};
            await api.Write(stamp,true);
        }
    }
    static void CheckReport(){
        var s=new Workspace();var d=new DateTime(2026,1,1);
        var r=new ProjectReport(s,d,d.AddMonths(2));
        Assert(r.From=="2025-12-29" && r.To=="2026-01-31","full month plus cross-year week");
        int id=0;
        Action<int,int,double> add=(offset,p,h)=>s.Entries.Add(new Entry{spent_date=Workspace.Date(d.AddDays(offset)),id=++id,
            project=new Named{id=p,name="A & B"},task=new Named{name="=1+1"},hours=h});
        add(-4,1,100);add(-3,1,2);add(0,1,3);add(0,1,1.5);add(0,2,1);add(3,2,4);add(30,1,32);add(31,2,100);
        s.Entries.Add(s.Entries[3]);
        r.Fill(s,s.Entries,DateTimeOffset.Now,"Boundary test");
        Assert(r.Totals(0).Count==2 && r.Totals(0)[0].Hours==4.5,"same-name projects, repeated entries and duplicate IDs");
        Assert(r.Totals(1).Sum(x=>x.Hours)==11.5 && r.Totals(2).Sum(x=>x.Hours)==41.5,"week and month totals");
        Assert(!new ReportCache{From="2026-01-01",To=r.To,Items=s.Entries}.Covers(r),"incomplete offline month blocked");
        ExcelExport.Save(r,"boundary.xlsx");
        var leap=new ProjectReport(s,new DateTime(2024,2,1),d);
        Assert(leap.To=="2024-02-29" && leap.Totals(0).Count==0,"leap month and empty periods");
        ExcelExport.Save(leap,"empty.xlsx");
    }
    static async Task Integration(){
        var s=new Workspace();
        using(var client=new Harvest("42",Guid.NewGuid().ToString(),new Fake{Respond=(r,b)=>r.RequestUri.Host=="id.getharvest.com"?@"{""accounts"":[{""id"":77,""product"":""harvest"",""name"":""Sample Studio""}]}":"missing"})){
            try{await client.Verify();throw new Exception("bad id");}catch(Problem e){Assert(e.Message.Contains("not a Harvest account"),"unlinked ID detected after profile 404");}
        }
        Assert(s.WeekStart(new DateTime(2026,1,1))==new DateTime(2025,12,29),"week boundary");
        Assert(Workspace.Normalize("3:05pm")=="15:05","timestamp format");
        var f=new Fake();var api=new Harvest("42",Guid.NewGuid().ToString(),f);
        foreach(var error in new[]{"missing","restricted"}){
            using(var member=new Harvest(error=="missing"?"":"42",Guid.NewGuid().ToString(),f)){
                f.Respond=(r,b)=>r.RequestUri.Host=="id.getharvest.com"?@"{""accounts"":[{""id"":11,""product"":""forecast"",""name"":""Sample Studio""},{""id"":42,""product"":""harvest"",""name"":""Sample Studio""}]}":r.RequestUri.AbsolutePath.EndsWith("company")?error:@"{""id"":123}";
                var settings=new Workspace{Stamps=true,First=DayOfWeek.Sunday};
                settings.Configure(await member.Verify(),member.User);
                Assert(member.Account=="42" && settings.MemberSettings && settings.Stamps && settings.First==DayOfWeek.Sunday && settings.User==123,"member setup with company "+error);
            }
        }
        f.Respond=(r,b)=>r.RequestUri.Host=="id.getharvest.com"?@"{""accounts"":[{""id"":42,""product"":""harvest"",""name"":""Other company""}]}":"missing";
        try{await api.Verify();throw new Exception("profile");}catch(Problem e){Assert(e.Status==404 && e.Message.Contains("users/me"),"specific profile failure");}
        f.Respond=(r,b)=>r.RequestUri.Host=="id.getharvest.com"?@"{""accounts"":[{""id"":87,""product"":""harvest"",""name"":""Other company""}]}":r.RequestUri.AbsolutePath.EndsWith("company")?"missing":@"{""id"":123}";
        try{await api.Verify();throw new Exception("wrong account");}catch(Problem e){Assert(e.Status==403,"foreign account blocked without company access");}
        f.Respond=(r,b)=>r.RequestUri.AbsolutePath.EndsWith("company")?@"{""full_domain"":""""}":@"{""id"":123}";
        try{await api.Verify();throw new Exception("domain");}catch(Problem e){Assert(e.Status==403,"incomplete company profile blocked");}
        f.Respond=(r,b)=>"denied";
        try{await api.Verify();throw new Exception("auth");}catch(Problem e){Assert(e.Status==401,"invalid credentials");}
        f.Respond=(r,b)=>r.RequestUri.AbsolutePath.EndsWith("company")?@"{""full_domain"":""sample-studio.harvestapp.com"",""week_start_day"":""Sunday""}":@"{""id"":123}";
        s.Configure(await api.Verify(),api.User);
        Assert(s.User==123&&s.First==DayOfWeek.Sunday,"user and week configuration");
        var rpt=new ProjectReport(s,new DateTime(2026,1,1),new DateTime(2026,2,2));
        int readPages=0;
        f.Respond=(req,body)=>{
            if(req.Method!=HttpMethod.Get || req.RequestUri.AbsolutePath!="/v2/time_entries" ||
               req.RequestUri.Query!="?user_id=123&from=2025-12-28&to=2026-01-31&page="+(++readPages))throw new Exception("report query");
            var item=new Entry{id=readPages,spent_date="2026-01-01",project=new Named{id=45,name="P"},
                task=new Named{id=46,name="Task"},client=new Named{name="Archived client"},hours=readPages};
            return Store.Json.Serialize(new Page{time_entries=new List<Entry>{item},next_page=readPages==1?(int?)2:null});
        };
        rpt.Fill(s,await api.Entries("from="+rpt.From+"&to="+rpt.To),DateTimeOffset.Now,"Mock");
        Assert(readPages==2 && rpt.Totals(0).Single().Hours==3 && rpt.Lines.First().Client=="Archived client","user-scoped report pagination with Sunday week start");
        f.Respond=(r,b)=>r.RequestUri.AbsolutePath!="/v2/users/me/project_assignments"?"missing":r.RequestUri.Query=="?page=1"?@"{""project_assignments"":[{""client"":{""name"":""Client""},""project"":{""id"":7,""name"":""Project""},""task_assignments"":[{""is_active"":true,""task"":{""id"":8,""name"":""Task""}}]}],""next_page"":2}":@"{""project_assignments"":[]}";
        s.Picks=await api.Assigned();var p=s.Picks.Single();Assert(p.Key=="7/8","assignment pages");
        s.Start(p,"secret test description",false);s.Local.timer_started_at=DateTimeOffset.UtcNow.AddHours(-1).ToString("o");
        Store.Save(s);s=Store.Load();
        Assert(Math.Abs(s.Running().Total(DateTimeOffset.Now)-1)<.001&&!File.ReadAllText(Store.FileName).Contains("secret test description"),"protected timer recovery");
        s.Stop();Assert(s.Queue.Single().Kind=="add","offline stop creates completed duration");
        var sync=new Sync(s,api,()=>Store.Save(s));
        f.Respond=(r,b)=>{throw new HttpRequestException();};
        try{await sync.Flush();}catch(HttpRequestException){}
        Assert(!s.Queue.Single().Sent,"failed preflight stays retryable");
        var entry=new Entry{id=99,project=p.P,task=p.T,notes="secret test description",spent_date=Workspace.Today,hours=1,updated_at="v1"};
        string empty=@"{""time_entries"":[]}";
        f.Respond=(r,b)=>{
            if(r.Method==HttpMethod.Get){Assert(r.RequestUri.Query.Contains("user_id=123"),"own entries only");return empty;}
            Assert(r.Method==HttpMethod.Post&&b.Contains("hours"),"manual create");return Store.Json.Serialize(entry);
        };
        await sync.Flush();Assert(s.Queue.Count==0,"reconnect drains queue");
        var change=s.Intent(p,entry.notes);change.Hours=1;s.Queue.Add(change);
        f.Respond=(r,b)=>Store.Json.Serialize(new Page{time_entries=new List<Entry>{entry}});
        await sync.Flush();Assert(change.Reason!=null&&!change.Sent,"match blocks duplicate");s.Queue.Clear();
        s.Entries.Clear();s.Start(p,"",true);
        f.Respond=(r,b)=>{
            if(r.Method==HttpMethod.Get)return empty;
            Assert(!b.Contains("hours"),"timer create omits duration");entry.is_running=true;return Store.Json.Serialize(entry);
        };
        await sync.Flush();s.Stop();
        f.Respond=(r,b)=>{
            if(r.Method!=HttpMethod.Get){Assert(r.Method.Method=="PATCH"&&r.RequestUri.AbsolutePath.EndsWith("/99/stop"),"stop endpoint");entry.is_running=false;}
            return Store.Json.Serialize(entry);
        };
        await sync.Flush();
        var edit=s.Intent(p,"edit");edit.Kind="edit";edit.Id=99;edit.Version="v1";edit.From="08:00";edit.To="09:00";
        f.Respond=(r,b)=>{Assert(r.Method.Method=="PATCH"&&b.Contains("started_time")&&b.Contains("ended_time"),"timestamp edit");return Store.Json.Serialize(entry);};
        await api.Write(edit,true);
        edit.Kind="delete";f.Respond=(r,b)=>{Assert(r.Method==HttpMethod.Delete,"delete endpoint");return "";};await api.Write(edit,false);
        s.Queue.Add(s.Intent(p,"timeout"));int posts=0;
        f.Respond=(r,b)=>{if(r.Method==HttpMethod.Get)return empty;posts++;throw new HttpRequestException();};
        try{await sync.Flush();}catch(HttpRequestException){}
        await sync.Flush();Assert(Store.Load().Queue.Single().Sent&&posts==1,"uncertain write never replayed");
    }
}
