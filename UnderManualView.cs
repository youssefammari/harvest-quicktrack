using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;

partial class Desktop {
    ComboBox underProjects,underTasks;
    readonly List<DateTime> underManualDates=new List<DateTime>();
    bool underManualOpen;
    bool CanAddUnderTime {get{return preview || !sampleReport && api!=null;}}
    void InitUnderManual(){
        underProjects=Find<ComboBox>("UnderManualProject");underTasks=Find<ComboBox>("UnderManualTask");
        underProjects.SelectionChanged+=(o,e)=>{
            var p=underProjects.SelectedItem as Pick;
            underTasks.ItemsSource=s.Picks.Where(x=>p!=null && x.P.id==p.P.id).ToList();
            underTasks.SelectedIndex=underTasks.Items.Count==1?0:-1;RefreshUnderManual();
        };
        underTasks.SelectionChanged+=(o,e)=>RefreshUnderManual();
        Box("UnderManualAmount").TextChanged+=(o,e)=>RefreshUnderManual();
        Box("UnderManualNotes").TextChanged+=(o,e)=>RefreshUnderManual();
        Find<ListBox>("UnderList").SelectionChanged+=(o,e)=>UpdateUnderSelection();
        Bind("UnderAll",()=>Find<ListBox>("UnderList").SelectAll());
        Bind("UnderClear",()=>Find<ListBox>("UnderList").UnselectAll());
        Bind("UnderAdd",OpenUnderManual);
        Bind("UnderManualSave",()=>Run(SaveUnderManual));
        Find<ScrollViewer>("UnderManualScroll").MaxHeight=Math.Max(90,Math.Min(190,System.Windows.SystemParameters.WorkArea.Height-480));
    }
    void UpdateUnderSelection(){
        var list=Find<ListBox>("UnderList");int n=list.SelectedItems.Count;
        B("UnderAll").IsEnabled=n<list.Items.Count;
        B("UnderClear").IsEnabled=n>0;
        B("UnderAdd").IsEnabled=n>0 && CanAddUnderTime;
        B("UnderAdd").Content=n==0?"Add manual time":"Add to "+n+(n==1?" date":" dates");
        B("UnderAdd").ToolTip=CanAddUnderTime?"Review manual time for the selected dates":"Connect to Harvest to add time. Sample reports are read-only.";
    }
    void OpenUnderManual(){
        if(busy || underManualOpen || underReport==null || !CanAddUnderTime)return;
        var dates=Find<ListBox>("UnderList").SelectedItems.Cast<ShortDay>().Select(d=>d.Date).OrderBy(d=>d).ToList();
        if(dates.Count==0)return;
        Notice(null);Show("UnderFeedback",false);
        underManualDates.AddRange(dates);underManualOpen=true;
        Show("UnderSearch",false);Show("UnderManualPanel",true);B("UnderBack").Content="←  Dates";
        underProjects.ItemsSource=s.Picks.GroupBy(p=>p.P.id).Select(g=>g.First()).OrderBy(p=>p.Label).ToList();
        underProjects.SelectedIndex=-1;underTasks.SelectedIndex=-1;
        L("UnderManualAmountLabel").Text=s.Stamps?"Time each · HH:mm-HH:mm":"Minutes each";
        Box("UnderManualAmount").Text=s.Stamps?"09:00-10:00":"60";Box("UnderManualNotes").Clear();
        RefreshUnderManual();underProjects.Focus();
    }
    void CloseUnderManual(){
        underManualOpen=false;underManualDates.Clear();
        Show("UnderManualPanel",false);Show("UnderSearch",true);B("UnderBack").Content="←  Reports";
        underProjects.ItemsSource=null;underTasks.ItemsSource=null;
        Find<ItemsControl>("UnderManualDates").ItemsSource=null;
        Box("UnderManualAmount").Clear();Box("UnderManualNotes").Clear();
    }
    void RefreshUnderManual(){
        if(!underManualOpen)return;
        int n=underManualDates.Count;
        L("UnderManualTitle").Text="Manual time · "+n+(n==1?" date":" dates");
        B("UnderManualSave").Content=(preview?"Add ":online?"Add ":"Queue ")+n+(n==1?" entry":" entries")+
            (preview?" to sample timesheet":online?" to Harvest":" for Harvest");
        B("UnderManualSave").IsEnabled=false;L("UnderManualTotal").Text="";
        Find<ItemsControl>("UnderManualDates").ItemsSource=underManualDates.Select(d=>d.ToString("ddd, dd MMM yyyy")).ToList();
        try{
            var pick=underTasks.SelectedItem as Pick;
            var plan=ManualDayBatch.Plan(s,underManualDates,pick,Box("UnderManualNotes").Text,Box("UnderManualAmount").Text);
            Find<ItemsControl>("UnderManualDates").ItemsSource=plan.Select(c=>c.Day+"   ·   "+(s.Stamps?c.From+"–"+c.To:Duration(c.Hours))).ToList();
            L("UnderManualTotal").Text=Duration(plan.Sum(c=>c.Hours))+" total";
            L("UnderManualHelp").Text="One separate entry per selected date, using the assignment, notes and time above. Enter only time actually worked.";
            B("UnderManualSave").IsEnabled=CanAddUnderTime;
        }catch(Problem ex){L("UnderManualHelp").Text=ex.Message;}
    }
    async Task SaveUnderManual(){
        if(!underManualOpen || !CanAddUnderTime)return;
        var pick=underTasks.SelectedItem as Pick;
        var plan=ManualDayBatch.Plan(s,underManualDates,pick,Box("UnderManualNotes").Text,Box("UnderManualAmount").Text);
        if(preview){
            long id=DateTime.UtcNow.Ticks;
            foreach(var c in plan)s.Entries.Add(new Entry{id=id++,project=pick.P,task=pick.T,spent_date=c.Day,hours=c.Hours,notes=c.Notes,started_time=c.From,ended_time=c.To});
        }else CalendarBatch.Enqueue(s,plan,Persist);
        // Once journaled, hide the old totals until a complete new search succeeds.
        ResetUnderHours();
        try{
            if(!preview && verified)await Refresh(false);
            if(preview || plan.All(c=>!s.Queue.Contains(c)))await SearchUnderHours();
        }finally{
            int added=preview?plan.Count:plan.Count(c=>!s.Queue.Contains(c));int pending=plan.Count-added;
            L("UnderFeedback").Text=(preview?"Sample timesheet":"Harvest")+" · "+added+" of "+plan.Count+" added"+
                (pending==0?".":" · "+pending+" pending. Return to the tracker to sync and review before retrying.");
            Show("UnderFeedback",true);
            if(underReport==null)L("UnderStatus").Text="Search dates again after syncing to refresh logged and missing time.";
        }
    }
}
