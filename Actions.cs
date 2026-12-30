using System;
using System.Linq;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

partial class Desktop {
    Pick Picked(){return tasks.SelectedItem as Pick;}
    void Choose(Pick p){
        loading=true;
        projects.SelectedItem=s.Picks.FirstOrDefault(x=>p!=null&&x.P.id==p.P.id);
        loading=false;SelectTasks(p);
    }
    void SelectTasks(Pick p){
        var project=projects.SelectedItem as Pick;
        loading=true;
        tasks.ItemsSource=s.Picks.Where(x=>project!=null && x.P.id==project.P.id).ToList();
        tasks.SelectedItem=p;if(p==null)tasks.SelectedIndex=0;
        loading=false;Selected();
    }
    void Selected(){
        var p=Picked();if(p!=null)s.Selected=p.Key;
        Tick();
    }
    void Shortcuts(){
        loading=true;
        shortcuts=s.Stars.Concat(s.Entries.OrderByDescending(e=>e.updated_at).Select(e=>e.Key)).Distinct()
          .Select(k=>s.Picks.FirstOrDefault(p=>p.Key==k)).Where(p=>p!=null).Take(s.Stars.Count+10).ToList(); int recentCount=shortcuts.Count; shortcuts.AddRange(s.Picks.Except(shortcuts).ToList());
        quick.ItemsSource=new[]{"Quick start   ·   Favorites and recent tasks"}.Concat(shortcuts.Select((p,i)=>(s.Stars.Contains(p.Key)?"★   ":i<recentCount?"↗   ":"     ")+p.Label+"  /  "+p.T.name)).ToList();
        quick.SelectedIndex=0;loading=false;
    }
    static string Duration(double hours,bool seconds=false){
        long n=(long)Math.Max(0,Math.Round(hours*3600));
        return (n/3600).ToString("00")+":"+((n/60)%60).ToString("00")+(seconds?":"+(n%60).ToString("00"):"");
    }
    void Tick(){
        var active=s.Running();var pick=Picked();var now=DateTimeOffset.Now;
        if(!busy)L("State").Text=preview?"Preview":api==null?"Setup":s.Queue.Count>0?s.Queue.Count+" pending":s.Local!=null?"Local":online?"Synced":"Offline";
        L("Project").Text=active!=null?active.project.name:pick!=null?pick.P.name:"Choose a project";
        L("Activity").Text=active!=null?active.task.name:pick!=null?pick.T.name:"No assigned task";
        L("Project").ToolTip=L("Project").Text;L("Activity").ToolTip=L("Activity").Text;
        L("Clock").Text=Duration(active==null?0:active.Total(now),true);
        B("Play").Content=active==null?"\uE768":"\uE71A";B("Play").ToolTip=active==null?"Start timer":"Stop timer";
        B("Go").Content=active==null?"Start timer":pick!=null&&pick.Key!=active.Key?"Switch task":"Stop timer";
        bool star=pick!=null && s.Stars.Contains(pick.Key);
        B("Star").Content=star?"★":"☆";B("Star").SetResourceReference(Control.ForegroundProperty,star?"Accent":"Ink");
        string start=Workspace.Date(s.WeekStart(now.Date));
        var visible=s.Entries.Where(e=>!s.Queue.Any(c=>c.Id==e.id && c.Id!=0)).ToList();
        if(s.Local!=null)visible.Add(s.Local);
        var pending=s.Queue.Where(c=>c.Kind!="delete"&&c.Kind!="start").ToList();
        double today=visible.Where(e=>e.spent_date==Workspace.Today).Sum(e=>e.Total(now))+pending.Where(c=>c.Day==Workspace.Today).Sum(c=>c.Hours);
        double week=visible.Where(e=>String.CompareOrdinal(e.spent_date,start)>=0).Sum(e=>e.Total(now))+pending.Where(c=>String.CompareOrdinal(c.Day,start)>=0).Sum(c=>c.Hours);
        L("Today").Text="Today   "+Duration(today)+"  /  "+Duration(s.Goal);
        L("Week").Text="Week   "+Duration(week);Find<ProgressBar>("Progress").Value=Math.Min(100,today*100/s.Goal);
        if(active==null)remind=now.LocalDateTime.AddHours(2);
        if(active!=null && s.Alerts && tray!=null && active.Total(now)>=2 && DateTime.Now>=remind){
            tray.ShowBalloonTip(8000,"QuickTrack","Your timer is still running. Keep tracking?",System.Windows.Forms.ToolTipIcon.Info);remind=DateTime.Now.AddHours(2);
        }
    }
    void Render(){
        if(!projects.IsDropDownOpen && !tasks.IsDropDownOpen){
            loading=true;projects.DisplayMemberPath="Label";projects.ItemsSource=s.Picks.GroupBy(x=>x.P.id).Select(g=>g.First()).ToList();loading=false;
            Choose(s.Picks.FirstOrDefault(p=>p.Key==s.Selected)??s.Picks.FirstOrDefault(p=>s.Running()!=null && p.Key==s.Running().Key)??s.Picks.FirstOrDefault());
        }
        if(!quick.IsDropDownOpen)Shortcuts();
        var rows=Find<StackPanel>("Rows");rows.Children.Clear();
        foreach(var c in s.Queue){
            var p=s.Picks.FirstOrDefault(x=>x.Key==c.Key);
            var btn=new Button{Content="Review   ·   "+c.Kind+"   "+c.Day+"   "+Duration(c.Hours),ToolTip=p==null?c.Key:p.Label+" / "+p.T.name,Margin=new Thickness(0,3,0,3)};
            btn.Click+=(o,e)=>{if(!busy)Review(c);};rows.Children.Add(btn);
        }
        if(s.Local!=null)rows.Children.Add(new TextBlock{Text="Local timer   ·   Stop to save and sync",Margin=new Thickness(0,5,0,5)});
        foreach(var entry in s.Entries.Where(e=>e.spent_date==Workspace.Today && !s.Queue.Any(c=>c.Id==e.id)).OrderByDescending(e=>e.is_running)){
            var row=new DockPanel{Margin=new Thickness(0,5,0,4)};
            if(!entry.is_running && !entry.is_locked){
                var remove=new Button{Style=(Style)w.Resources["flat"],Content="\uE74D",FontFamily=new FontFamily("Segoe MDL2 Assets"),ToolTip="Delete",Margin=new Thickness(4,0,0,0)};
                remove.Click+=(a,b)=>Run(()=>Delete(entry));DockPanel.SetDock(remove,Dock.Right);row.Children.Add(remove);
                var edit=new Button{Style=(Style)w.Resources["flat"],Content="\uE70F",FontFamily=new FontFamily("Segoe MDL2 Assets"),ToolTip="Edit"};
                edit.Click+=(a,b)=>{if(!busy)Edit(entry);};DockPanel.SetDock(edit,Dock.Right);row.Children.Add(edit);
            }
            var duration=new TextBlock{Text=entry.is_running?"●  Live":Duration(entry.hours),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,9,0)};
            if(entry.is_running)duration.SetResourceReference(TextBlock.ForegroundProperty,"Accent");
            DockPanel.SetDock(duration,Dock.Right);row.Children.Add(duration);
            var marker=new Border{CornerRadius=new CornerRadius(2),Width=4,Margin=new Thickness(0,3,10,3),Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(new[]{"#F7A44A","#AC93FA","#4DC5B6","#659FFF"}[(int)(entry.project.id%4)]))};
            DockPanel.SetDock(marker,Dock.Left);row.Children.Add(marker);
            var desc=new StackPanel{ToolTip=entry.notes};
            desc.Children.Add(new TextBlock{Text=entry.project.name,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis});
            var task=new TextBlock{Text=entry.task.name+(entry.is_locked?"  ·  Locked":""),FontSize=12,TextTrimming=TextTrimming.CharacterEllipsis};
            task.SetResourceReference(TextBlock.ForegroundProperty,"Muted");desc.Children.Add(task);
            row.Children.Add(desc);rows.Children.Add(row);
        }
        if(rows.Children.Count==0)rows.Children.Add(new TextBlock{Text="No time logged yet.",Margin=new Thickness(2,9,0,9),Opacity=.75});
        Tick();
    }
    void Review(Change c){
        var p=s.Picks.FirstOrDefault(x=>x.Key==c.Key);
        string why=c.Reason??(c.Sent?"Delivery uncertain. Check synced entries before removing this local action.":"Waiting to sync. A retry will run automatically.");
        if(!Confirm(why+"\n\n"+c.Day+"   "+c.Kind+"   "+Duration(c.Hours)+"\n"+(p==null?c.Key:p.Label+" / "+p.T.name)+"\n"+c.Notes+"\n\nDiscard this pending change on this device? This cannot undo a server change."))return;
        if(c.Kind=="start")s.Local=null;
        s.Queue.Remove(c);Persist();Run(()=>Refresh(false));
    }
    async Task Toggle(bool allowSwitch){
        var p=Picked();var active=s.Running();
        bool start=active==null||allowSwitch && p!=null && p.Key!=active.Key;
        if(start && p==null){Expand(true);throw new Problem("Select a project and task.");}
        if(preview){
            if(active!=null){active.hours=active.Total(DateTimeOffset.Now);active.is_running=false;}
            if(start){s.Start(p,Box("Notes").Text,false);s.Local.id=DateTime.UtcNow.Ticks;s.Entries.Insert(0,s.Local);s.Local=null;}
            return;
        }
        if(active!=null){
            s.Stop();Persist();
            if(start && online)await Refresh(false);
        }
        if(start){
            if(s.Queue.Any(c=>c.Kind=="start"))throw new Problem("Review the pending timer first.");
            s.Start(p,Box("Notes").Text,online);Persist();Box("Notes").Clear();
            remind=DateTime.Now.AddHours(2);
        }
        if(online)await Refresh(false);
        else Notice("Offline. Local timers sync as completed entries after you stop.");
    }
    void Cancel(){
        editing=null;Show("Editor",false);Show("Go",true);Show("Manual",true);Box("Notes").Clear();
    }
    void Edit(Entry e){
        if(e!=null){
            var pick=s.Picks.FirstOrDefault(x=>x.Key==e.Key);
            if(pick==null){Notice("This assignment is no longer available.");return;}
            Choose(pick);Box("Notes").Text=e.notes;
        }
        editing=e;Show("Editor",true);Show("Go",false);Show("Manual",false);
        var picker=Find<DatePicker>("Day");picker.DisplayDateEnd=DateTime.Today;
        picker.SelectedDate=e==null?DateTime.Today:DateTime.ParseExact(e.spent_date,"yyyy-MM-dd",CultureInfo.InvariantCulture);
        L("Hint").Text=s.Stamps?"Date and local interval (HH:mm-HH:mm)":"Date and decimal hours (for example 1.5)";
        Box("Amount").Text=s.Stamps?(e==null?"09:00-10:00":Workspace.Normalize(e.started_time)+"-"+Workspace.Normalize(e.ended_time)):(e==null?"1":e.hours.ToString(CultureInfo.CurrentCulture));
        B("Save").Content=e==null?"Save entry":"Update entry";Box("Amount").Focus();Box("Amount").SelectAll();
    }
    async Task SaveEntry(){
        var p=Picked();var day=Find<DatePicker>("Day").SelectedDate;
        if(p==null||!day.HasValue||day.Value>DateTime.Today)throw new Problem("Choose an assigned task and a date through today.");
        var c=s.Intent(p,Box("Notes").Text);c.Day=Workspace.Date(day.Value);
        if(editing!=null){c.Id=editing.id;c.Version=editing.updated_at;c.Kind="edit";}
        var value=Box("Amount").Text.Trim();
        if(s.Stamps){
            var parts=value.Split('-');TimeSpan from,to;
            if(parts.Length!=2||!TimeSpan.TryParseExact(parts[0],@"hh\:mm",CultureInfo.InvariantCulture,out from)||!TimeSpan.TryParseExact(parts[1],@"hh\:mm",CultureInfo.InvariantCulture,out to)||to<=from)
                throw new Problem("Use a same-day interval such as 09:00-10:30.");
            c.From=parts[0];c.To=parts[1];c.Hours=(to-from).TotalHours;
        }else if(!Double.TryParse(value.Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out c.Hours)||!(c.Hours>=.01&&c.Hours<=24))
            throw new Problem("Enter 0.01 to 24 hours.");
        if(s.Entries.Any(e=>c.Same(e,s.Stamps))||s.Queue.Any(q=>q.Key==c.Key&&q.Day==c.Day&&q.Notes==c.Notes&&q.From==c.From&&q.Hours==c.Hours))
            throw new Problem("A matching entry already exists.");
        if(preview){
            if(editing!=null)s.Entries.Remove(editing);
            s.Entries.Insert(0,new Entry{id=DateTime.UtcNow.Ticks,spent_date=c.Day,project=p.P,task=p.T,notes=c.Notes,hours=c.Hours});Cancel();return;
        }
        s.Queue.Add(c);Persist();Cancel();await Refresh(false);
    }
    async Task Delete(Entry e){
        if(!Confirm("Delete "+Duration(e.hours)+" from "+e.project.name+" / "+e.task.name+" on "+e.spent_date+"?"))return;
        if(editing==e)Cancel();
        if(preview){s.Entries.Remove(e);s.RecordImport(new Change{Id=e.id,Kind="delete"},null);return;}
        s.Queue.Add(new Change{Kind="delete",Day=e.spent_date,Id=e.id,Version=e.updated_at,P=e.project.id,T=e.task.id,Hours=e.hours});
        Persist();await Refresh(false);
    }
    static Workspace Sample(){
        var s=new Workspace();
        var p=new Named{id=1,name="Cloud assurance"};
        s.Picks.Add(new Pick{P=p,T=new Named{id=1,name="Architecture review"},Client="Northwind"});
        s.Picks.Add(new Pick{P=p,T=new Named{id=2,name="Team coordination"},Client="Northwind"});
        s.Picks.Add(new Pick{P=new Named{id=2,name="Security operations"},T=new Named{id=3,name="Incident triage"},Client="Contoso"});
        s.Entries.Add(new Entry{id=2,project=p,task=s.Picks[1].T,hours=1.5,spent_date=Workspace.Today});
        s.Entries.Add(new Entry{id=3,project=s.Picks[2].P,task=s.Picks[2].T,hours=2,spent_date=Workspace.Today});
        s.Stars.Add("1/1");return s;
    }
}



