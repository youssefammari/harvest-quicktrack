using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

partial class Desktop {
    ComboBox aiStyle,aiLanguage;
    CancellationTokenSource aiJob;
    bool fromCalendar,manualMeeting;
    string lastDraft;
    Pick aiPick;
    bool DraftOpen {get{return aiPick!=null;}}
    Func<bool> aiReady=()=>Descriptions.Ready;
    Func<string,CancellationToken,Task<string>> draftEngine=Descriptions.Generate;

    void InitDescriptions(){
        aiStyle=Find<ComboBox>("AiStyle");
        aiLanguage=Find<ComboBox>("AiLanguage");
        aiStyle.ItemsSource=new[]{"Professional","Short","Technical","Client-facing"};
        aiLanguage.ItemsSource=new[]{"English","Français"};
        Bind("AiTask",()=>OpenDescription(false,false));
        Bind("AiMeeting",()=>OpenDescription(false,true));
        Bind("AiCalendar",()=>OpenDescription(true,false));
        Bind("AiGenerate",()=>{if(aiJob!=null)aiJob.Cancel();else GenerateDescription();});
        Bind("AiUse",()=>CloseDescription(true));
        Bind("AiCancel",()=>CloseDescription(false));
        Box("AiSource").TextChanged+=(o,e)=>Suggest();
        Box("AiPoints").TextChanged+=(o,e)=>Suggest();
        aiStyle.SelectionChanged+=(o,e)=>Suggest();
        aiLanguage.SelectionChanged+=(o,e)=>Suggest();
        Box("AiResult").TextChanged+=(o,e)=>EnableUse();
        w.Closed+=(o,e)=>{if(aiJob!=null)aiJob.Cancel();};
    }
    void EnableUse(){
        B("AiUse").IsEnabled=aiJob==null && !String.IsNullOrWhiteSpace(Box("AiResult").Text);
    }
    void DraftControls(bool open){
        var panel=Find<StackPanel>("AiPanel");
        var host=Find<StackPanel>(fromCalendar?"EventDraft":"TaskDraft");
        if(panel.Parent!=host){
            ((StackPanel)panel.Parent).Children.Remove(panel);
            host.Children.Add(panel);
        }
        Show("AiPanel",open);Show("SummaryAndQuick",!open);
        Show(fromCalendar?"CalendarNotes":"RegularNotes",!open);
        Show(fromCalendar?"EventFooter":"TrackerFooter",!open);
        foreach(var n in new[]{"ZoomDot","CalBack","Play","Star"})B(n).IsEnabled=!open;
        foreach(var box in new[]{projects,tasks,quick,calDay,calProjects,calTasks})box.IsEnabled=!open;
        Show("Expand",!open&&!fromCalendar);Show("Prefs",!open&&!fromCalendar);
    }
    void OpenDescription(bool calendar,bool manual){
        if(busy||DraftOpen)return;
        var pick=calendar?calTasks.SelectedItem as Pick:Picked();
        if(pick==null){Notice("Select a project and task first.");return;}
        Notice(null);
        fromCalendar=calendar;manualMeeting=manual;
        L("AiSourceLabel").Text=calendar?"Outlook meeting":manual?"Manual meeting":"Activity notes";
        aiStyle.SelectedIndex=Math.Max(0,Math.Min(3,s.AiStyle));
        aiLanguage.SelectedIndex=s.AiLanguage==1?1:0;
        Box("AiSource").Text=Box(calendar?"CalNotes":"Notes").Text;
        lastDraft="";aiPick=pick;
        B("AiUse").Content=manual && Find<StackPanel>("Editor").Visibility!=Visibility.Visible?"Continue to date & time":"Use description";
        DraftControls(true);DescriptionState(false);Suggest();
        Box(String.IsNullOrWhiteSpace(Box("AiSource").Text)?"AiSource":"AiPoints").Focus();
        Find<StackPanel>("AiPanel").BringIntoView();
    }
    void Suggest(){
        if(!DraftOpen||aiJob!=null)return;
        var result=Box("AiResult");
        if(result.Text!=lastDraft && !String.IsNullOrWhiteSpace(result.Text)){
            L("AiStatus").Text="Keeping your edits. Clear the text, then edit a point to refresh.";
            return;
        }
        string draft=InlineWriter.Write(aiPick,fromCalendar||manualMeeting,Box("AiSource").Text,Box("AiPoints").Text,aiStyle.SelectedIndex,aiLanguage.SelectedIndex);
        lastDraft=draft;
        result.Text=draft;
        L("AiStatus").Text=draft==""?"Enter a title or points for a suggestion (up to 5,000 characters).":
            aiStyle.SelectedIndex==1?"Short uses the title only.":"Review your suggestion before saving.";
        EnableUse();
    }
    void CloseDescription(bool apply){
        var result=Box("AiResult").Text.Trim();
        if(!DraftOpen||apply && (aiJob!=null || result.Length==0))return;
        if(aiJob!=null){aiJob.Cancel();aiJob=null;}
        DraftControls(false);
        aiPick=null;lastDraft=null;
        foreach(var n in new[]{"AiSource","AiPoints","AiResult"})Box(n).Clear();
        if(!apply)return;
        s.AiLanguage=aiLanguage.SelectedIndex;s.AiStyle=aiStyle.SelectedIndex;
        var target=Box(fromCalendar?"CalNotes":"Notes");
        target.Text=result;
        if(manualMeeting && Find<StackPanel>("Editor").Visibility!=Visibility.Visible)Edit(null);
        else target.Focus();
        target.BringIntoView();
        Persist();
    }
    void DescriptionState(bool working){
        Find<StackPanel>("AiInputs").IsEnabled=!working;
        Box("AiResult").IsReadOnly=working;
        Show("AiGenerate",working||aiReady()||s.AdvancedWriter);
        B("AiGenerate").Content=working?"Stop":!aiReady()?"Set up advanced AI  ·  1.15 GB":"✦  Rewrite with local AI";
        EnableUse();
    }
    async void GenerateDescription(){
        if(!DraftOpen||aiJob!=null)return;
        bool setup=!aiReady();
        if(setup && !Confirm("Download the llama.cpp engine and Qwen 2.5 1.5B model (1.15 GB) for this Windows user? Your built-in suggestions work without this download."))return;
        if(!setup && Box("AiResult").Text!=lastDraft && !String.IsNullOrWhiteSpace(Box("AiResult").Text) && !Confirm("Replace your edited draft with a new suggestion?"))return;
        var job=new CancellationTokenSource(TimeSpan.FromMinutes(setup?45:2));
        aiJob=job;DescriptionState(true);
        try{
            if(setup){
                var progress=new Progress<int>(p=>{if(aiJob==job)L("AiStatus").Text="Downloading and checking local AI… "+p+"%";});
                L("AiStatus").Text="Connecting to the download servers…";
                await Task.Run(()=>Descriptions.Setup(progress,job.Token));
                if(aiJob==job)L("AiStatus").Text="Ready. Choose Rewrite with local AI.";
            }else{
                var prompt=Descriptions.Prompt(aiPick,fromCalendar||manualMeeting,Box("AiSource").Text,Box("AiPoints").Text,aiStyle.SelectedIndex,aiLanguage.SelectedIndex);
                L("AiStatus").Text="Writing on this PC…";
                var draft=await draftEngine(prompt,job.Token);
                if(aiJob!=job)return;
                job.Token.ThrowIfCancellationRequested();
                Box("AiResult").Text=lastDraft=draft;
                L("AiStatus").Text="AI draft ready. Review it before using it.";
                Box("AiResult").BringIntoView();
            }
        }catch(Problem e){if(aiJob==job)L("AiStatus").Text=e.Message;}
        catch(Exception){
            if(aiJob==job)L("AiStatus").Text=job.IsCancellationRequested?"Stopped or timed out. Your notes are unchanged.":setup?"Download incomplete. Check the connection and available disk space, then retry.":"Couldn’t run local AI. Check available memory and whether Windows allows the engine to run.";
        }finally{
            if(aiJob==job){aiJob=null;DescriptionState(false);}
            job.Dispose();
        }
    }
}
