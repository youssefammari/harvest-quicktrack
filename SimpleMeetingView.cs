using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

sealed partial class RecordingItem {
    public string SimpleLabel {get{return Meeting!=null&&!String.IsNullOrWhiteSpace(Meeting.Title)?Meeting.Title:Path.GetFileName(File);}}
}
static class SimpleReportReview {
    internal static string DisplayText(MeetingReport report){return String.Join("\n",(report.Text??"").Replace("\r","").Split('\n').Where(line=>line!="BROUILLON — À relire et approuver"&&line!="DRAFT — Review and approval required"));}
    internal static void Approve(MeetingJob job,MeetingReport report,string text,bool reviewed){
        if(!reviewed)throw new Problem("Read the report and tick 'I have checked this report' before saving it.");
        if(String.IsNullOrWhiteSpace(text))throw new Problem("The report is empty. Generate a report first.");
        if(report.TranscriptVersion!=job.TranscriptVersion||report.TranscriptHash!=MeetingFiles.Hash(MeetingFiles.CorrectedPath(job,job.TranscriptVersion)))throw new Problem("The transcript changed. Click Generate report to update the report first.");
        report.Text=text;report.State="Approved";report.ReviewMethod="Whole report";report.ApprovedAt=DateTimeOffset.Now.ToString("o");report.ApprovalHash=MeetingFiles.ApprovalDigest(report);
    }
}
partial class Desktop {
    ComboBox simpleRecording,simpleLanguage;MeetingJob simpleJob;MeetingReport simpleReport;bool simpleLoading,simpleDirty;
    int simpleLoadedVersion;string simpleLoadedJob,simpleSavedFile;
    void InitSimpleMeeting(){
        simpleRecording=Find<ComboBox>("SimpleRecording");simpleLanguage=Find<ComboBox>("SimpleLanguage");simpleLanguage.ItemsSource=new[]{"French","English"};simpleLanguage.SelectedItem=s.Meeting.OutputLanguage=="English"?"English":"French";
        simpleRecording.SelectionChanged+=(o,e)=>{if(!simpleLoading)SimpleAction(()=>{SaveSimpleDraft();Find<Expander>("SimpleCapture").IsExpanded=simpleRecording.SelectedItem==null;simpleLoadedJob=null;RefreshSimpleReport();});};
        simpleLanguage.SelectionChanged+=(o,e)=>{if(!simpleLoading){s.Meeting.OutputLanguage=(string)simpleLanguage.SelectedItem;Check("SimpleChecked").IsChecked=false;RefreshSimpleReport();}};
        Box("SimpleReportText").TextChanged+=(o,e)=>{if(!simpleLoading&&simpleReport!=null){simpleDirty=true;simpleSavedFile=null;Check("SimpleChecked").IsChecked=false;simpleReport.State="Draft";simpleReport.ApprovalHash=null;UpdateSimpleButtons();}};
        Check("SimpleChecked").Click+=(o,e)=>UpdateSimpleButtons();
        Bind("SimpleGenerate",()=>SimpleAction(GenerateSimpleReport));Bind("SimpleImport",()=>ImportSimpleRecording());Bind("SimpleModels",()=>SimpleAction(ShowModelManager));
        Bind("SimpleRecordTop",()=>{Find<Expander>("SimpleCapture").IsExpanded=true;Find<ScrollViewer>("RecorderScroll").ScrollToTop();});
        Bind("SimpleCancel",()=>{if(simpleJob!=null&&simpleJob.State=="Processing"&&assistantCancellation!=null){assistantPause=true;assistantCancellation.Cancel();}else if(simpleJob!=null&&simpleJob.State=="Queued"){simpleJob.State="Paused";Persist();RefreshSimpleReport();}});
        Bind("SimpleWord",()=>SimpleAction(()=>ExportSimpleReport("docx")));Bind("SimplePdf",()=>SimpleAction(()=>ExportSimpleReport("pdf")));
        Bind("SimpleFolder",()=>{if(simpleSavedFile!=null)OpenRecordingPath(Path.GetDirectoryName(simpleSavedFile));else if(simpleJob!=null)OpenRecordingPath(simpleJob.Folder);});
        RefreshSimpleRecordings();
    }
    string simpleNotice;DateTime simpleNoticeUntil;
    void SimpleError(string message){simpleNotice=message;simpleNoticeUntil=DateTime.Now.AddSeconds(30);L("SimpleStatus").Text=message;}
    void SimpleAction(Action action){try{simpleNoticeUntil=DateTime.MinValue;action();}catch(Problem e){SimpleError(e.Message);}catch(Exception){SimpleError("Could not complete this step. Check access to the recording and save folder.");}}
    void RefreshSimpleRecordings(string selectId=null){
        if(simpleRecording==null)return;SaveSimpleDraft();string selected=selectId??(simpleRecording.SelectedItem as RecordingItem==null?null:((RecordingItem)simpleRecording.SelectedItem).Id);
        simpleLoading=true;simpleRecording.ItemsSource=s.Recordings.Where(i=>i.State=="Completed").ToList();simpleRecording.SelectedItem=simpleRecording.Items.Cast<RecordingItem>().FirstOrDefault(i=>i.Id==selected)??simpleRecording.Items.Cast<RecordingItem>().FirstOrDefault();simpleLoading=false;Find<Expander>("SimpleCapture").IsExpanded=simpleRecording.SelectedItem==null||RecordingActive;RefreshSimpleReport();
    }
    void RefreshSimpleReport(){
        if(simpleRecording==null)return;var item=simpleRecording.SelectedItem as RecordingItem;
        var job=item==null?null:s.Jobs.FirstOrDefault(j=>j.RecordingId==item.Id&&(j.State=="Queued"||j.State=="Processing"))??s.Jobs.FirstOrDefault(j=>j.RecordingId==item.Id);
        bool changed=(job==null?null:job.Id)!=simpleLoadedJob||(job==null?0:job.ReportVersion)!=simpleLoadedVersion;
        if(changed){
            try{SaveSimpleDraft();}catch(Exception){L("SimpleStatus").Text="Your report edits could not be saved. Check local storage.";return;}
            simpleJob=job;simpleReport=null;simpleLoadedJob=job==null?null:job.Id;simpleLoadedVersion=job==null?0:job.ReportVersion;simpleLoading=true;simpleSavedFile=null;
            try{if(job!=null&&job.ReportVersion>0)simpleReport=MeetingFiles.Report(job);Box("SimpleReportText").Text=simpleReport==null?"":SimpleReportReview.DisplayText(simpleReport);Check("SimpleChecked").IsChecked=false;simpleDirty=false;}
            catch(Exception){L("SimpleStatus").Text="The saved report could not be opened. Try Generate report again.";}
            finally{simpleLoading=false;}
        }else simpleJob=job;
        bool working=job!=null&&(job.State=="Processing"||job.State=="Queued");Show("SimpleReportPanel",simpleReport!=null);Show("SimpleExportBar",simpleReport!=null);Show("SimpleCancel",working);
        Find<ScrollViewer>("RecorderScroll").MaxHeight=Math.Max(160,Math.Min(800,SystemParameters.WorkArea.Height-(simpleReport==null?160:270)));
        Box("SimpleReportText").IsEnabled=Check("SimpleChecked").IsEnabled=!working;
        if(item==null)L("SimpleStatus").Text="Record a meeting, or click Import video.";
        else if(working)L("SimpleStatus").Text=job.State=="Queued"?(RecordingActive?"Report will start after recording finishes.":"Waiting to start…"):(job.Stage.StartsWith("Transcrib")?"Transcribing your recording… ":job.Stage.StartsWith("Extract")||job.Stage.StartsWith("Checking")?"Writing your report… ":"Preparing your recording… ")+(job.Progress*100).ToString("0")+"%";
        else if(job!=null&&job.State=="Failed")L("SimpleStatus").Text="Could not finish: "+job.Error+" Click Generate report to retry.";
        else if(simpleReport!=null&&simpleReport.TranscriptVersion!=job.TranscriptVersion)L("SimpleStatus").Text="Your transcript was updated. Click Generate report to refresh this report.";
        else if(simpleReport!=null&&simpleReport.Language!=(string)simpleLanguage.SelectedItem)L("SimpleStatus").Text="Click Generate report to use the selected language.";
        else L("SimpleStatus").Text=simpleSavedFile!=null?"Saved: "+simpleSavedFile:simpleReport==null?"Ready. Click Generate report.":"Report ready. Read or edit it, tick the box, then save Word or PDF.";
        if(DateTime.Now<simpleNoticeUntil)L("SimpleStatus").Text=simpleNotice;
        B("SimpleGenerate").IsEnabled=item!=null&&!working&&!RecordingActive;UpdateSimpleButtons();
        if(changed&&simpleReport!=null&&!working)w.Dispatcher.BeginInvoke(new Action(()=>{if(Find<StackPanel>("RecorderPanel").IsVisible)Find<StackPanel>("SimpleReportPanel").BringIntoView();}));
    }
    void UpdateSimpleButtons(){bool current=simpleReport!=null&&simpleJob!=null&&simpleReport.TranscriptVersion==simpleJob.TranscriptVersion&&simpleReport.Language==(string)simpleLanguage.SelectedItem&&simpleJob.State!="Processing"&&simpleJob.State!="Queued";B("SimpleWord").IsEnabled=B("SimplePdf").IsEnabled=current&&Check("SimpleChecked").IsChecked==true;}
    void SaveSimpleDraft(){
        if(!simpleDirty||simpleReport==null||simpleJob==null)return;
        simpleReport.Text=Box("SimpleReportText").Text;simpleReport.State="Draft";simpleReport.ApprovalHash=null;simpleReport.Version=MeetingFiles.NextReportVersion(simpleJob);MeetingFiles.Write(MeetingFiles.ReportPath(simpleJob,simpleReport.Version),simpleReport,true);simpleJob.ReportVersion=simpleReport.Version;simpleLoadedVersion=simpleReport.Version;MeetingPipeline.Checkpoint(simpleJob);Persist();simpleDirty=false;
    }
    void GenerateSimpleReport(){
        if(preview)throw new Problem("Demo mode does not process recordings.");var item=simpleRecording.SelectedItem as RecordingItem;if(item==null||!File.Exists(item.File))throw new Problem("Select an existing recording first.");
        if(RecordingActive)throw new Problem("Stop and save the recording first.");if(s.Jobs.Any(j=>j.RecordingId==item.Id&&(j.State=="Queued"||j.State=="Processing")))return;SaveSimpleDraft();
        var job=s.Jobs.FirstOrDefault(j=>j.RecordingId==item.Id&&j.TranscriptVersion>0)??s.Jobs.FirstOrDefault(j=>j.RecordingId==item.Id&&j.State!="Completed");
        var speech=s.Models.FirstOrDefault(m=>m.Id==s.Meeting.AsrModel&&m.Role=="ASR"&&File.Exists(m.Path))??s.Models.FirstOrDefault(m=>m.Role=="ASR"&&File.Exists(m.Path));
        var model=s.Models.FirstOrDefault(m=>m.Id==s.Meeting.LlmModel&&m.Role=="LLM"&&File.Exists(m.Path))??s.Models.FirstOrDefault(m=>m.Role=="LLM"&&File.Exists(m.Path));
        if(model==null||(speech==null&&(job==null||job.TranscriptVersion==0))){ShowModelManager();throw new Problem("First-time setup: install a transcription model/runtime and a report model/runtime in AI setup, then click Generate report.");}
        bool fresh=job==null;if(fresh){string id=Guid.NewGuid().ToString("N");job=new MeetingJob{Id=id,RecordingId=item.Id,Folder=Path.Combine(MeetingFiles.Folder(item),"Job-"+id.Substring(0,8)),Seconds=item.Seconds};}
        string backup=MeetingFiles.Json.Serialize(job);job.AsrModel=job.TranscriptVersion>0?job.AsrModel:speech.Id;job.LlmModel=model.Id;job.OutputLanguage=(string)simpleLanguage.SelectedItem;job.DocumentType="Technical meeting report";job.EnableOcr=false;job.AsrOnly=false;job.State="Queued";job.Error=null;
        int previous=fresh?-1:s.Jobs.IndexOf(job);if(!fresh)s.Jobs.Remove(job);s.Jobs.Insert(0,job);try{Persist();}catch{s.Jobs.Remove(job);if(!fresh)s.Jobs.Insert(previous,MeetingFiles.Json.Deserialize<MeetingJob>(backup));throw;}
        simpleLoadedJob=null;RefreshSimpleReport();ProcessAssistantQueue();
    }
    async void ImportSimpleRecording(){
        try{var dialog=new OpenFileDialog{Title="Select a recording",Filter="Audio and video|*.webm;*.mp4;*.mkv;*.opus;*.ogg;*.wav;*.mp3;*.m4a;*.flac;*.avi|All files|*.*"};if(dialog.ShowDialog(w)!=true)return;
            var existing=s.Recordings.FirstOrDefault(i=>String.Equals(i.File,dialog.FileName,StringComparison.OrdinalIgnoreCase));if(existing!=null){RefreshSimpleRecordings(existing.Id);return;}
            L("SimpleStatus").Text="Reading your file…";double seconds=await RecorderTools.Duration(RecordingProfile.FindEncoder(s.Recording.EncoderPath),dialog.FileName,CancellationToken.None);var item=new RecordingItem{Id=Guid.NewGuid().ToString("N"),File=dialog.FileName,Imported=true,State="Completed",Seconds=seconds,Started=DateTimeOffset.Now.ToString("o"),Mode=new[]{".webm",".mp4",".mkv",".avi"}.Contains(Path.GetExtension(dialog.FileName).ToLowerInvariant())?RecordingMode.ScreenAndAudio:RecordingMode.Audio,Meeting=new MeetingMetadata{Title=Path.GetFileNameWithoutExtension(dialog.FileName)}};item.ArtifactsFolder=Path.Combine(s.Recording.Folder,"Meeting-"+item.Id);s.Recordings.Insert(0,item);Persist();RefreshSimpleRecordings(item.Id);
        }catch(Problem e){L("SimpleStatus").Text=e.Message;}catch(Exception){L("SimpleStatus").Text="Could not import this recording. Check the file and encoder settings.";}
    }
    void ExportSimpleReport(string format){
        if(simpleReport==null||simpleJob==null)throw new Problem("Generate a report first.");
        var dialog=new SaveFileDialog{Title=format=="pdf"?"Save PDF report":"Save Word report",Filter=format=="pdf"?"PDF report|*.pdf":"Word report|*.docx",FileName="Meeting-report"};if(dialog.ShowDialog(w)!=true)return;
        SimpleReportReview.Approve(simpleJob,simpleReport,Box("SimpleReportText").Text,Check("SimpleChecked").IsChecked==true);simpleReport.Version=MeetingFiles.NextReportVersion(simpleJob);MeetingFiles.Write(MeetingFiles.ReportPath(simpleJob,simpleReport.Version),simpleReport,true);simpleJob.ReportVersion=simpleReport.Version;simpleLoadedVersion=simpleReport.Version;MeetingPipeline.Checkpoint(simpleJob);Persist();simpleDirty=false;
        MeetingExport.Save(dialog.FileName,simpleReport,simpleJob,false);simpleSavedFile=dialog.FileName;L("SimpleStatus").Text="Saved: "+dialog.FileName;
    }
}
