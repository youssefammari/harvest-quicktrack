using System;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

partial class Desktop {
    readonly string[] ranges={"Today","Week","Month","Custom"};
    string calendarPeriod="Today";
    CalendarRange loadedRange;
    int loadedCalendars, skippedCalendars;
    bool clearingFilters;
    string CalendarName {get{return Box("CalName").Text.Trim();}}
    string TitleFilter {get{return Box("CalTitle").Text.Trim();}}
    List<Appointment> meetings=new List<Appointment>();
    readonly Dictionary<Appointment,DockPanel> calendarRows=new Dictionary<Appointment,DockPanel>();
    Appointment selectedMeeting;
    ComboBox calProjects,calTasks,calDay;
    DatePicker calFrom,calThrough;
    void InitCalendar(){
        calProjects=Find<ComboBox>("CalProject");calTasks=Find<ComboBox>("CalTask");calDay=Find<ComboBox>("CalDay");
        calFrom=Find<DatePicker>("CalFrom");calThrough=Find<DatePicker>("CalThrough");
        calFrom.SelectedDate=calThrough.SelectedDate=DateTime.Today;
        calFrom.SelectedDateChanged+=(o,e)=>ResetCustom();
        calThrough.SelectedDateChanged+=(o,e)=>ResetCustom();
        Bind("Calendar",OpenCalendar);Bind("CalendarSetup",OpenCalendar);
        Bind("CalRecordMeeting",RecordCalendarMeeting);
        foreach(var item in ranges){string period=item;Bind("Cal"+item,()=>SwitchRange(period));}
        Bind("CalLoad",()=>Run(LoadCalendar));
        Bind("CalClearName",()=>{Box("CalName").Clear();Run(LoadCalendar);});
        Bind("CalClearTitle",()=>{Box("CalTitle").Clear();Box("CalTitle").Focus();});
        Box("CalName").KeyDown+=(o,e)=>{
            if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;Run(LoadCalendar);}
        };
        Box("CalName").TextChanged+=(o,e)=>{
            Show("CalNameHint",Box("CalName").Text.Length==0);
            Show("CalClearName",Box("CalName").Text.Length>0);
            if(clearingFilters)return;
            ClearCalendar(true);Notice(null);
            B("CalLoad").Content="Load events";
            L("CalStatus").Text="Press Enter or Load events to apply the calendar name.";
        };
        Box("CalTitle").TextChanged+=(o,e)=>{
            Show("CalTitleHint",Box("CalTitle").Text.Length==0);
            Show("CalClearTitle",Box("CalTitle").Text.Length>0);
            if(clearingFilters||loadedRange==null||selectedMeeting!=null)return;
            ListCalendar(true);Find<ScrollViewer>("CalScroll").ScrollToTop();
        };
        InitBatch();
        Bind("CalBack",()=>{
            if(batchOpen){CloseBatch();Notice(null);ListCalendar();}
            else if(selectedMeeting==null)Home();
            else {Notice(null);ListCalendar();}
        });
        Bind("CalSave",()=>Run(SaveAppointment));
        calProjects.SelectionChanged+=(o,e)=>{
            var p=calProjects.SelectedItem as Pick;
            calTasks.ItemsSource=s.Picks.Where(x=>p!=null && x.P.id==p.P.id).ToList();
            calTasks.SelectedIndex=calTasks.Items.Count==1?0:-1;
        };
        calDay.SelectionChanged+=(o,e)=>SetEventDay();
        Find<ScrollViewer>("CalForm").MaxHeight=Math.Max(210,Math.Min(550,SystemParameters.WorkArea.Height-180));
        Find<ScrollViewer>("CalScroll").MaxHeight=Math.Max(140,Math.Min(260,SystemParameters.WorkArea.Height-560));
    }
    void ClearCalendar(bool keepFilters=false){
        ResetBatch();
        meetings.Clear();calendarRows.Clear();selectedMeeting=null;loadedRange=null;
        loadedCalendars=skippedCalendars=0;
        if(!keepFilters){
            clearingFilters=true;
            try{Box("CalName").Clear();Box("CalTitle").Clear();}
            finally{clearingFilters=false;}
        }
        Find<StackPanel>("CalEvents").Children.Clear();
        foreach(var name in new[]{"CalSubject","CalBy","CalWhen","CalRange","CalStatus","CalHelp"})L(name).Text="";
        Box("CalNotes").Clear();Box("CalAmount").Clear();
        calDay.ItemsSource=null;calProjects.ItemsSource=null;
    }
    void OpenCalendar(){
        if(busy)return;
        Page("CalendarPanel");
        SwitchRange("Today");
    }
    void ResetCustom(){
        if(calendarPeriod!="Custom")return;
        ClearCalendar(true);L("CalRange").Text="Choose both dates";L("CalStatus").Text="Both dates are included. Click Load events.";
    }
    void SwitchRange(string period){
        if(busy)return;
        calendarPeriod=period;Notice(null);ClearCalendar(true);
        Show("CalList",true);Show("CalForm",false);Show("CalDates",period=="Custom");
        foreach(var name in ranges){
            var b=B("Cal"+name);
            b.SetResourceReference(Control.BackgroundProperty,period==name?"Accent":"Surface");
            if(period==name)b.Foreground=s.Light?System.Windows.Media.Brushes.White:System.Windows.Media.Brushes.Black;
            else b.SetResourceReference(Control.ForegroundProperty,"Ink");
        }
        B("CalLoad").Content=period=="Custom"?"Load events":"Refresh";
        if(period=="Custom")ResetCustom();else Run(LoadCalendar);
    }
    static CalendarResult SampleEvents(CalendarRange range,string query){
        var day=DateTime.Today;
        var items=new List<Appointment>();
        string[] labels={"Morning stand-up","Cloud architecture review","Incident follow-up"};
        var names=new[]{"Calendar","Cloud team","Security team"}.Where(n=>query==""?n=="Calendar":CalendarResult.Matches(n,query)).ToList();
        foreach(var name in names)for(int i=-3;i<=3;i++)for(int j=0;j<labels.Length;j++){
            if(name=="Cloud team" && j!=1 || name=="Security team" && j!=2)continue;
            var start=day.AddDays(i).AddHours(9+j*3);int mins=new[]{15,60,45}[j];
            items.Add(new Appointment{CalendarName=name,Uid="demo"+name+j,Subject=labels[j],Start=start.ToString("s"),End=start.AddMinutes(mins).ToString("s"),Minutes=mins,Organizer=new[]{"Alex Morgan","Taylor Chen","Sam Rivera"}[j]});
        }
        return new CalendarResult{Calendars=names.Count,Events=items.Where(range.Includes).OrderBy(x=>x.Begin).ToList()};
    }
    async Task LoadCalendar(){
        ClearCalendar(true);
        var range=CalendarRange.Make(calendarPeriod,s,DateTime.Today,calFrom.SelectedDate,calThrough.SelectedDate);
        L("CalRange").Text=range.From.ToString("dd MMM yyyy")+(range.From.AddDays(1)==range.Until?"":" – "+range.Until.AddDays(-1).ToString("dd MMM yyyy"));
        L("CalStatus").Text=CalendarName==""?"Reading your default Outlook calendar…":"Reading matching Outlook calendars…";L("State").Text=preview?"Preview":"Outlook";
        try{
            var result=preview?SampleEvents(range,CalendarName):await OutlookReader.Load(range,CalendarName);
            loadedCalendars=result.Calendars;skippedCalendars=result.Skipped;meetings=result.Events;
            B("CalLoad").Content=calendarPeriod=="Custom"?"Load events":"Refresh";
            loadedRange=range;ListCalendar();
            Find<ScrollViewer>("CalScroll").ScrollToTop();
        }catch{L("CalStatus").Text="No events loaded. Check Outlook and try again.";throw;}
    }
    void ListCalendar(bool titleOnly=false){
        if(!titleOnly)calendarRows.Clear();
        visibleEligible.Clear();
        selectedMeeting=null;
        Box("CalNotes").Clear();Box("CalAmount").Clear();
        Show("CalList",true);Show("CalForm",false);
        var rows=Find<StackPanel>("CalEvents");rows.Children.Clear();
        DateTime prev=DateTime.MinValue;
        int shown=0;
        string query=TitleFilter;
        foreach(var item in meetings){
            if(!CalendarResult.Matches(item.Title,query))continue;
            shown++;
            if(item.Begin.Date!=prev){
                prev=item.Begin.Date;
                rows.Children.Add(new TextBlock{Text=prev.ToString("ddd, dd MMM yyyy"),FontWeight=FontWeights.SemiBold,Margin=new Thickness(4,9,0,5)});
            }
            DockPanel existing;
            if(calendarRows.TryGetValue(item,out existing)){
                if(((CheckBox)existing.Children[0]).IsEnabled)visibleEligible.Add(item);
                rows.Children.Add(existing);continue;
            }
            var day=item.Begin.Date<loadedRange.From?loadedRange.From:item.Begin.Date;
            var key=item.Key(day);
            string badge=item.Cancelled?"Cancelled":item.Begin.Date>DateTime.Today?"Upcoming":item.Begin.Date!=item.LastDay?"Multi-day":
                s.Queue.Any(c=>c.CalendarKey==key || s.Imported.ContainsKey(key) && c.Id==s.Imported[key])?"Pending":s.Imported.ContainsKey(key)?"Added":item.Minutes+" min";
            var row=new StackPanel{Width=298};
            var heading=new DockPanel();
            var tag=new TextBlock{Text=badge,FontSize=12,Margin=new Thickness(8,0,0,0)};
            tag.SetResourceReference(TextBlock.ForegroundProperty,"Accent");
            DockPanel.SetDock(tag,Dock.Right);heading.Children.Add(tag);
            heading.Children.Add(new TextBlock{Text=item.Title,TextTrimming=TextTrimming.CharacterEllipsis,FontSize=14});
            row.Children.Add(heading);
            var info=new TextBlock{Text=item.Times+(String.IsNullOrEmpty(item.Organizer)?"":"  ·  "+item.Organizer),TextTrimming=TextTrimming.CharacterEllipsis,FontSize=12,FontWeight=FontWeights.Normal,Margin=new Thickness(0,4,0,0)};
            info.SetResourceReference(TextBlock.ForegroundProperty,"Muted");row.Children.Add(info);
            if(CalendarName!=""){
                var source=new TextBlock{Text=item.CalendarName,ToolTip=item.CalendarName,FontSize=12,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,3,0,0)};
                source.SetResourceReference(TextBlock.ForegroundProperty,"Accent");row.Children.Add(source);
            }
            var button=new Button{Content=row,Margin=new Thickness(0,2,0,3),Padding=new Thickness(8,10,8,10)};
            button.Click+=(a,b)=>SelectAppointment(item);
            var holder=BatchRow(item,button);
            calendarRows[item]=holder;rows.Children.Add(holder);
        }
        UpdateBatchSelection();
        string status=loadedCalendars==0?"No matching calendar. Check the name shown in Outlook.":
            meetings.Count==0?"No events in this range.":shown==0?"No matching event titles. Clear or change the search.":
            (query==""?shown.ToString():shown+" of "+meetings.Count)+(meetings.Count==1?" event":" events")+
            (CalendarName==""?"":"  ·  "+loadedCalendars+(loadedCalendars==1?" calendar":" calendars"));
        L("CalStatus").Text=(preview?"Sample  ·  ":"")+status+
            (skippedCalendars==0?"":"  ·  Some calendars were unavailable.")+
            (shown>0&&api==null&&!preview?" Connect to Harvest to assign time.":"");
    }
    void SelectAppointment(Appointment item){
        Show("BatchFeedback",false);
        Notice(null);selectedMeeting=item;
        Show("CalList",false);Show("CalForm",true);
        L("CalSubject").Text=item.Title;
        L("CalWhen").Text=item.Begin.ToString("dd MMM yyyy HH:mm")+" – "+item.Finish.ToString(item.Begin.Date==item.Finish.Date?"HH:mm":"dd MMM yyyy HH:mm")+"  ·  "+item.Minutes+" min";
        L("CalBy").Text=(CalendarName==""?"":item.CalendarName+"  ·  ")+(String.IsNullOrEmpty(item.Organizer)?"Organizer unavailable":"Organized by "+item.Organizer);
        calProjects.ItemsSource=s.Picks.GroupBy(x=>x.P.id).Select(g=>g.First()).OrderBy(x=>x.Label).ToList();
        calProjects.SelectedIndex=-1;calTasks.SelectedIndex=-1;
        Box("CalNotes").Text=(item.Subject??"").Replace('\r',' ').Replace('\n',' ');
        L("CalAmountLabel").Text=s.Stamps?"Time worked  ·  HH:mm-HH:mm":"Time worked  ·  minutes";
        var first=item.Begin.Date<loadedRange.From?loadedRange.From:item.Begin.Date;
        var last=item.LastDay>=loadedRange.Until?loadedRange.Until.AddDays(-1):item.LastDay;
        calDay.ItemsSource=Enumerable.Range(0,(last-first).Days+1).Select(i=>Workspace.Date(first.AddDays(i))).ToList();
        calDay.SelectedIndex=0;calDay.IsEnabled=calDay.Items.Count>1;
        SetEventDay();Find<ScrollViewer>("CalForm").ScrollToTop();
    }
    DateTime CalendarDate(){return DateTime.ParseExact((string)calDay.SelectedItem,"yyyy-MM-dd",CultureInfo.InvariantCulture);}
    void SetEventDay(){
        if(selectedMeeting==null || calDay.SelectedItem==null)return;
        var day=CalendarDate();string key=selectedMeeting.Key(day);
        Box("CalAmount").Text=selectedMeeting.Prefill(day,s.Stamps);
        string block=selectedMeeting.Cancelled?"This meeting was cancelled.":day>DateTime.Today?"Future dates are view-only.":s.Imported.ContainsKey(key)?"Already added. Go back and choose Modify added or Remove added to manage its Harvest entry.":s.Queue.Any(x=>x.CalendarKey==key)?"This occurrence is waiting to sync.":
            !preview && api==null?"Connect to Harvest before adding time.":s.Picks.Count==0?"No assigned tasks. Refresh assignments in the tracker.":null;
        B("CalSave").IsEnabled=block==null;
        B("CalSave").Content=preview?"Add to sample timesheet":online?"Add to Harvest":"Queue for Harvest";
        L("CalHelp").Text=block??(selectedMeeting.AllDay?"All-day event. Enter the time actually worked.":selectedMeeting.Begin.Date!=selectedMeeting.LastDay?"Only the selected day will be saved. Review each day separately.":"Check the time and notes before saving. The organizer stays on this PC.");
    }
    async Task SaveAppointment(){
        var p=calTasks.SelectedItem as Pick;
        var c=selectedMeeting.Assign(s,p,CalendarDate(),Box("CalNotes").Text,Box("CalAmount").Text);
        if(preview){
            var e=new Entry{id=DateTime.UtcNow.Ticks,project=p.P,task=p.T,spent_date=c.Day,hours=c.Hours,notes=c.Notes,started_time=c.From,ended_time=c.To};
            s.Entries.Add(e);s.RecordImport(c,e);ListCalendar();Notice("Added to the sample timesheet for "+c.Day+".");return;
        }
        if(api==null)throw new Problem("Connect to Harvest first.");
        s.Queue.Add(c);
        try{Persist();}catch{s.Queue.Remove(c);throw;}
        try{
            if(verified)await Refresh(false);
            if(s.Imported.ContainsKey(c.CalendarKey))Notice("Added to Harvest for "+c.Day+" · "+Duration(c.Hours)+".");
            else if(c.Sent||c.Reason!=null)Notice(c.Reason??"Delivery uncertain. Review the pending entry in the tracker.");
            else Notice("Queued for "+c.Day+". Return to the tracker to sync.");
        }finally{ListCalendar();}
    }
}

