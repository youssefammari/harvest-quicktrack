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
    ComboBox batchProjects,batchTasks;
    CalendarBatch batch;
    bool batchOpen {get{return batch!=null;}}
    void InitBatch(){
        batchProjects=Find<ComboBox>("BatchProject");
        batchTasks=Find<ComboBox>("BatchTask");
        Find<ScrollViewer>("BatchScroll").MaxHeight=Math.Max(85,Math.Min(294,SystemParameters.WorkArea.Height-462));
        Bind("BatchAll",()=>MarkVisible(true));
        Bind("BatchClear",()=>MarkVisible(false));
        Bind("BatchOpen",OpenBatch);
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
        string reason=CalendarBatch.Block(s,item);
        if(!preview && api==null)reason="Connect to Harvest first.";
        if(reason==null)visibleEligible.Add(item);
        var mark=new CheckBox{Style=(Style)w.Resources["eventCheck"],IsEnabled=reason==null,
            ToolTip=reason??"Select for group assignment",IsChecked=reason==null && checkedEvents.Contains(item)};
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
        Show("BatchBar",visibleEligible.Count>0);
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
        B("BatchOpen").Content=n==0?"Assign selected":"Assign "+n+(n==1?" event":" events");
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
    void OpenBatch(){
        if(busy||batchOpen||checkedEvents.Count==0)return;
        Notice(null);Show("BatchFeedback",false);
        var model=new CalendarBatch(visibleEligible.Where(x=>checkedEvents.Contains(x)));
        if(model.Rows.Count==0)return;
        Show("CalList",false);Show("CalForm",false);Show("BatchPanel",true);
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
            var notes=new TextBox{Text=line.Notes,MaxLength=5000,IsUndoEnabled=false,TextWrapping=TextWrapping.Wrap,
                MaxHeight=66,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,ToolTip=line.Event.Title};
            AutomationProperties.SetName(notes,"Notes for "+title.Text);
            notes.TextChanged+=(o,e)=>{line.Notes=notes.Text;};
            row.Children.Add(notes);rows.Children.Add(row);
        }
        batch=model;RefreshBatch();Find<ScrollViewer>("BatchScroll").ScrollToHome();batchProjects.Focus();
    }
    void RefreshBatch(){
        if(!batchOpen)return;
        Show("BatchHint",Box("BatchMinutes").Text.Length==0);
        int n=batch.Rows.Count;
        B("BatchSave").Content=(online||preview?"Add ":"Queue ")+n+(n==1?" entry":" entries")+(preview?" to sample timesheet":online?" to Harvest":" for Harvest");
        B("BatchSave").IsEnabled=false;
        L("BatchTotal").Text="";foreach(var label in batchAmounts)label.Text="";
        try{
            var minutes=CalendarBatch.ParseMinutes(Box("BatchMinutes").Text);
            int total=0;
            for(int i=0;i<n;i++){
                var line=batch.Rows[i];
                try{
                    int duration=line.Duration(minutes);
                    string value=line.Amount(s.Stamps,minutes);
                    batchAmounts[i].Text=s.Stamps?value:duration+" min";
                    total+=duration;
                }catch(Problem ex){throw new Problem(Workspace.Date(line.Day)+" · "+ex.Message);}
            }
            L("BatchTotal").Text=(total/60)+"h "+(total%60).ToString("00")+"m total";
            L("BatchHelp").Text=(minutes.HasValue?minutes.Value+" minutes per event. ":"Using each event’s own duration. ")+
                "Each entry will use the date shown above.";
            B("BatchSave").IsEnabled=batchTasks.SelectedItem is Pick;
        }catch(Problem ex){L("BatchHelp").Text=ex.Message;}
    }
    async Task SaveBatch(){
        if(!batchOpen)return;
        var p=batchTasks.SelectedItem as Pick;
        var plan=batch.Plan(s,p,Box("BatchMinutes").Text);
        if(preview){
            long id=DateTime.UtcNow.Ticks;
            foreach(var c in plan){
                var entry=new Entry{id=id++,project=p.P,task=p.T,spent_date=c.Day,hours=c.Hours,notes=c.Notes,started_time=c.From,ended_time=c.To};
                s.Entries.Add(entry);s.RecordImport(c,entry);
            }
        }else{
            if(api==null)throw new Problem("Connect to Harvest before adding time.");
            CalendarBatch.Enqueue(s,plan,Persist);
        }
        try{
            if(!preview && verified){
                L("BatchHelp").Text="Saving "+plan.Count+" entries. Keep QuickTrack open.";
                await Refresh(false);
            }
        }finally{
            int saved=plan.Count(c=>s.Imported.ContainsKey(c.CalendarKey));
            int pending=plan.Count-saved;
            checkedEvents.Clear();CloseBatch();ListCalendar();
            L("BatchFeedback").Text=(preview?"Sample timesheet":"Harvest")+" · "+saved+" of "+plan.Count+" added"+
                (pending==0?".":" · "+pending+" pending. Check the tracker before trying again.");
            Show("BatchFeedback",true);
        }
    }
}
