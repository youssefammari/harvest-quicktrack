using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;

partial class Desktop {
    readonly HashSet<Appointment> checkedEvents=new HashSet<Appointment>();
    readonly List<Appointment> visibleEligible=new List<Appointment>();
    readonly List<TextBlock> batchAmounts=new List<TextBlock>();
    ComboBox batchProjects,batchTasks,batchAction;
    string BatchKind {get{return batchAction.SelectedIndex==1?"edit":batchAction.SelectedIndex==2?"delete":"add";}}
    CalendarBatch batch;
    bool batchOpen {get{return batch!=null;}}
    void InitBatch(){
        batchProjects=Find<ComboBox>("BatchProject");
        batchTasks=Find<ComboBox>("BatchTask");
        batchAction=Find<ComboBox>("BatchAction");batchAction.SelectedIndex=0;
        batchAction.SelectionChanged+=(o,e)=>{
            if(loadedRange==null)return;
            checkedEvents.Clear();Show("BatchFeedback",false);ListCalendar();
        };
        Find<ScrollViewer>("BatchScroll").MaxHeight=Math.Max(85,Math.Min(260,SystemParameters.WorkArea.Height-500));
        Bind("BatchAll",()=>MarkVisible(true));
        Bind("BatchClear",()=>MarkVisible(false));
        Bind("BatchOpen",()=>Run(OpenBatch));
        Bind("BatchSave",()=>Run(SaveBatch));
        batchProjects.SelectionChanged+=(o,e)=>{
            var p=batchProjects.SelectedItem as Pick;
            batchTasks.ItemsSource=s.Picks.Where(x=>p!=null && x.P.id==p.P.id).ToList();
            batchTasks.SelectedIndex=batchTasks.Items.Count==1?0:-1;
            RefreshBatch();
        };
        batchTasks.SelectionChanged+=(o,e)=>RefreshBatch();
        Box("BatchMinutes").TextChanged+=(o,e)=>RefreshBatch();
    }
    DockPanel BatchRow(Appointment item,Button button){
        string reason=CalendarBatch.Block(s,item,BatchKind);
        if(!preview && api==null)reason="Connect to Harvest first.";
        if(reason==null)visibleEligible.Add(item);
        var mark=new CheckBox{Style=(Style)w.Resources["eventCheck"],IsEnabled=reason==null,
            ToolTip=reason??(BatchKind=="add"?"Select for group assignment":"Select saved Harvest entry"),IsChecked=reason==null && checkedEvents.Contains(item)};
        AutomationProperties.SetName(mark,"Select "+item.Title+" on "+Workspace.Date(item.Begin));
        ToolTipService.SetShowOnDisabled(mark,true);
        mark.Click+=(o,e)=>{
            if(mark.IsChecked==true)checkedEvents.Add(item);else checkedEvents.Remove(item);
            UpdateBatchButtons();
        };
        var holder=new DockPanel();
        holder.Children.Add(mark);holder.Children.Add(button);
        return holder;
    }
    void UpdateBatchSelection(){
        // A filtered-out meeting must never be submitted invisibly.
        var visible=new HashSet<Appointment>(visibleEligible);
        foreach(var ev in checkedEvents.Where(x=>!visible.Contains(x)).ToArray()){
            checkedEvents.Remove(ev);
            DockPanel row;
            if(calendarRows.TryGetValue(ev,out row))((CheckBox)row.Children[0]).IsChecked=false;
        }
        Show("BatchBar",meetings.Count>0);
        UpdateBatchButtons();
    }
    void MarkVisible(bool value){
        checkedEvents.Clear();
        foreach(var ev in visibleEligible){
            ((CheckBox)calendarRows[ev].Children[0]).IsChecked=value;
            if(value)checkedEvents.Add(ev);
        }
        UpdateBatchButtons();
    }
    void UpdateBatchButtons(){
        int n=checkedEvents.Count;
        B("BatchAll").IsEnabled=n<visibleEligible.Count;
        Show("BatchClear",n!=0);
        B("BatchOpen").IsEnabled=n!=0;
        string verb=BatchKind=="edit"?"Modify":BatchKind=="delete"?"Remove":"Assign";
        B("BatchOpen").Content=verb+(n==0?" selected":" "+n+(n==1?" event":" events"));
        L("BatchSelectionHint").Text=BatchKind=="add"?"Use Action to add events or manage Added entries.":
            "Select Added events to "+(BatchKind=="edit"?"modify":"remove")+" Harvest time.";
    }
    void ResetBatch(){
        CloseBatch();checkedEvents.Clear();visibleEligible.Clear();
        Show("BatchBar",false);Show("BatchFeedback",false);L("BatchFeedback").Text="";
    }
    void CloseBatch(){
        batch=null;batchAmounts.Clear();
        Show("BatchPanel",false);
        Find<StackPanel>("BatchRows").Children.Clear();
        batchProjects.ItemsSource=null;batchTasks.ItemsSource=null;
        Box("BatchMinutes").Clear();
        L("BatchHelp").Text="";L("BatchTotal").Text="";
    }
    async Task OpenBatch(){
        if(batchOpen||checkedEvents.Count==0)return;
        Notice(null);Show("BatchFeedback",false);
        var items=visibleEligible.Where(x=>checkedEvents.Contains(x)).ToList();
        var originals=new Dictionary<string,Entry>();
        string kind=BatchKind;
        if(kind!="add")foreach(var item in items){
            string reason=CalendarBatch.Block(s,item,kind);
            if(reason!=null)throw new Problem(reason);
            string key=item.Key(item.Begin.Date);long id=s.Imported[key];
            var entry=!preview && online?await api.Get(id):s.Entries.FirstOrDefault(e=>e.id==id);
            if(entry==null)throw new Problem("Connect to Harvest to load this older entry before modifying or removing it.");
            if(entry.id!=id)throw new Problem("Harvest returned a different entry. Reload and try again.");
            reason=CalendarBatch.EntryBlock(entry);
            if(reason!=null)throw new Problem(reason);
            originals.Add(key,entry);
        }
        var model=new CalendarBatch(items,kind,originals);
        if(model.Rows.Count==0)return;
        Show("CalList",false);Show("CalForm",false);Show("BatchPanel",true);
        Show("BatchFields",kind!="delete");
        L("BatchReviewLabel").Text=kind=="delete"?"Review Harvest entries to remove":"Review dates and edit notes";
        L("BatchHint").Text=kind=="edit"?"Keep saved durations":"Use each event’s duration";
        L("BatchTitle").Text=model.Rows.Count+(model.Rows.Count==1?" event":" events");
        batchProjects.ItemsSource=s.Picks.GroupBy(x=>x.P.id).Select(g=>g.First()).OrderBy(x=>x.Label).ToList();
        batchProjects.SelectedIndex=-1;batchTasks.SelectedIndex=-1;
        var rows=Find<StackPanel>("BatchRows");
        foreach(var line in model.Rows){
            var row=new StackPanel{Margin=new Thickness(2,3,2,8)};
            var heading=new DockPanel{Margin=new Thickness(2,0,2,4)};
            var amount=new TextBlock{FontWeight=FontWeights.SemiBold,FontSize=12};
            amount.SetResourceReference(TextBlock.ForegroundProperty,"Accent");
            DockPanel.SetDock(amount,Dock.Right);heading.Children.Add(amount);batchAmounts.Add(amount);
            var title=new TextBlock{Text=line.Day.ToString("ddd, dd MMM yyyy")+"  ·  "+(line.Event.AllDay?"All day":line.Event.Begin.ToString("HH:mm")),FontSize=12};
            heading.Children.Add(title);row.Children.Add(heading);
            if(line.Original!=null)row.Children.Add(new TextBlock{Text=line.Original.project.name+" / "+line.Original.task.name,TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(2,0,2,4)});
            var notes=new TextBox{Text=line.Notes,MaxLength=5000,IsUndoEnabled=false,TextWrapping=TextWrapping.Wrap,
                MaxHeight=66,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,ToolTip=line.Event.Title,IsReadOnly=kind=="delete"};
            AutomationProperties.SetName(notes,"Notes for "+title.Text);
            notes.TextChanged+=(o,e)=>{line.Notes=notes.Text;};
            row.Children.Add(notes);rows.Children.Add(row);
        }
        batch=model;RefreshBatch();Find<ScrollViewer>("BatchScroll").ScrollToHome();
        if(kind=="delete")B("BatchSave").Focus();else batchProjects.Focus();
    }
    void RefreshBatch(){
        if(!batchOpen)return;
        Show("BatchHint",Box("BatchMinutes").Text.Length==0);
        int n=batch.Rows.Count;
        string verb=batch.Kind=="edit"?"Update":batch.Kind=="delete"?"Remove":"Add";
        B("BatchSave").Content=(online||preview?verb:"Queue "+(batch.Kind=="edit"?"updates for":batch.Kind=="delete"?"removal of":""))+" "+n+(n==1?" entry":" entries")+
            (preview?(batch.Kind=="delete"?" from":" in")+" sample timesheet":online?(batch.Kind=="delete"?" from":" in")+" Harvest":" for Harvest");
        B("BatchSave").IsEnabled=false;
        L("BatchTotal").Text="";foreach(var label in batchAmounts)label.Text="";
        try{
            var minutes=batch.Kind=="delete"?null:CalendarBatch.ParseMinutes(Box("BatchMinutes").Text);
            double total=0;
            for(int i=0;i<n;i++){
                var line=batch.Rows[i];
                try{
                    double hours=line.Hours(minutes);
                    string value=line.Amount(s.Stamps,minutes);
                    batchAmounts[i].Text=s.Stamps?value:(hours*60).ToString("0.##")+" min";
                    total+=hours;
                }catch(Problem ex){throw new Problem(Workspace.Date(line.Day)+" · "+ex.Message);}
            }
            int totalMinutes=(int)Math.Round(total*60);
            L("BatchTotal").Text=(totalMinutes/60)+"h "+(totalMinutes%60).ToString("00")+"m total";
            L("BatchHelp").Text=batch.Kind=="delete"?"Removes these time entries from Harvest after confirmation. Outlook events stay in your calendar.":
                (minutes.HasValue?minutes.Value+" minutes per entry. ":batch.Kind=="edit"?"Keeping saved durations. ":"Using each event’s own duration. ")+
                (batch.Kind=="edit"?"Leave project and task blank to keep each saved assignment. ":"")+"Each entry keeps the date shown above.";
            B("BatchSave").IsEnabled=batch.Kind=="delete" || batch.Kind=="edit" && batchProjects.SelectedItem==null || batchTasks.SelectedItem is Pick;
        }catch(Problem ex){L("BatchHelp").Text=ex.Message;}
    }
    async Task SaveBatch(){
        if(!batchOpen)return;
        var p=batchTasks.SelectedItem as Pick;
        var plan=batch.Plan(s,p,Box("BatchMinutes").Text);
        if(batch.Kind=="delete" && !Confirm("Remove "+plan.Count+(plan.Count==1?" time entry":" time entries")+" ("+Duration(plan.Sum(c=>c.Hours))+") from "+(preview?"the sample timesheet":"Harvest")+"?\n\nThe Outlook calendar events will remain. This cannot be undone."))return;
        await SubmitBatch(plan);
    }
    async Task SubmitBatch(List<Change> plan){
        string kind=batch.Kind;
        if(preview){
            long id=DateTime.UtcNow.Ticks;
            foreach(var c in plan){
                var original=batch.Rows.First(r=>r.Event.Key(r.Event.Begin.Date)==c.CalendarKey).Original;
                if(c.Id!=0)s.Entries.RemoveAll(e=>e.id==c.Id);
                Entry entry=null;
                if(kind!="delete"){
                    var pick=s.Picks.FirstOrDefault(x=>x.Key==c.Key);
                    entry=new Entry{id=c.Id==0?id++:c.Id,project=pick==null?original.project:pick.P,task=pick==null?original.task:pick.T,
                        spent_date=c.Day,hours=c.Hours,notes=c.Notes,started_time=c.From,ended_time=c.To};
                    s.Entries.Add(entry);
                }
                s.RecordImport(c,entry);
            }
        }else{
            if(api==null)throw new Problem("Connect to Harvest before changing time.");
            CalendarBatch.Enqueue(s,plan,Persist);
        }
        try{
            if(!preview && verified){
                L("BatchHelp").Text="Saving "+plan.Count+" entries. Keep QuickTrack open.";
                await Refresh(false);
            }
        }finally{
            int saved=preview?plan.Count:plan.Count(c=>!s.Queue.Contains(c));
            int pending=plan.Count-saved;
            checkedEvents.Clear();CloseBatch();ListCalendar();
            L("BatchFeedback").Text=(preview?"Sample timesheet":"Harvest")+" · "+saved+" of "+plan.Count+" "+(kind=="edit"?"updated":kind=="delete"?"removed":"added")+
                (pending==0?".":" · "+pending+" pending. Check the tracker before trying again.");
            Show("BatchFeedback",true);
        }
    }
}
