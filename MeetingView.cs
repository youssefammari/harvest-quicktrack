using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

sealed partial class RecordingItem {
    public string HistoryText {get{return (Meeting==null||String.IsNullOrWhiteSpace(Meeting.Title)?Path.GetFileName(File):Meeting.Title)+" · "+Started+" · "+State;}}
    public override string ToString(){return HistoryText;}
}
partial class Desktop {
    Window assistantWindow;TabControl assistantTabs;ComboBox assistantRecord,assistantLanguage,assistantType,assistantAsr,assistantLlm;
    CheckBox assistantOcr,assistantAsrOnly,assistantAppendix;ListBox assistantJobs,assistantSegments,assistantFacts;
    TextBlock assistantStatus,assistantSegmentInfo,assistantFactInfo;TextBox assistantText,assistantSpeaker,assistantSegmentLanguage,assistantReportText,assistantFactText,assistantOwner,assistantDeadline,assistantEvidenceId,assistantEvidenceQuote;
    ComboBox assistantFactStatus,assistantEvidencePick,assistantEvidenceType;MeetingJob assistantJob;TranscriptDocument assistantTranscript;MeetingReport assistantReport;List<OcrEvidence> assistantFrames=new List<OcrEvidence>();
    CancellationTokenSource assistantCancellation;bool assistantRunning,assistantPause,assistantLoading;
    TextBox assistantSearch;MediaElement assistantPlayer;
    string assistantNotice;DateTime assistantNoticeUntil;
    bool AssistantBusy {get{return assistantRunning;}}
    void InitMeeting(){
        if(s.Meeting==null)s.Meeting=new MeetingSettings();if(s.Models==null)s.Models=new List<InstalledModel>();if(s.Jobs==null)s.Jobs=new List<MeetingJob>();if(s.Dictionary==null)s.Dictionary=new List<DictionaryEntry>();if(s.RecordingImports==null)s.RecordingImports=new Dictionary<string,long>();
        foreach(var job in s.Jobs){
            try{string path=MeetingFiles.Inside(job.Folder,"checkpoint.json");if(File.Exists(path)){var checkpoint=MeetingFiles.Read<MeetingJob>(path);if(checkpoint.Id==job.Id){job.Speech=checkpoint.Speech;job.TranscriptVersion=Math.Max(job.TranscriptVersion,checkpoint.TranscriptVersion);job.ReportVersion=Math.Max(job.ReportVersion,checkpoint.ReportVersion);}}}catch{}
            if(job.State=="Processing"){job.State="Paused";job.Stage="Interrupted; resume from the last saved segment";}
        }
        if(s.Dictionary.Count==0)foreach(string term in MeetingDictionary.Defaults)s.Dictionary.Add(new DictionaryEntry{Term=term,Alias=term});
        Bind("AssistantOpen",()=>{SaveSimpleDraft();OpenAssistant();});Bind("AssistantSetup",OpenRecorder);InitSimpleMeeting();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};timer.Tick+=(o,e)=>{if(assistantJobs!=null)assistantJobs.Items.Refresh();UpdateAssistantStatus();RefreshSimpleReport();ProcessAssistantQueue();};timer.Start();
    }
    Window LocalWindow(string title,double width=1000,double height=720){return new Window{Title=title,Owner=w,Width=Math.Min(width,SystemParameters.WorkArea.Width-30),Height=Math.Min(height,SystemParameters.WorkArea.Height-30),WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Brushes.WhiteSmoke,Foreground=Brushes.Black,FontFamily=new FontFamily("Segoe UI"),FontSize=13,ResizeMode=ResizeMode.CanResize};}
    static Button ActionButton(Panel panel,string title,Action action){var button=new Button{Content=title,Margin=new Thickness(3),Padding=new Thickness(9,5,9,5),MinHeight=30};button.Click+=(o,e)=>action();panel.Children.Add(button);return button;}
    static TextBlock Label(Panel panel,string title){var label=new TextBlock{Text=title,Margin=new Thickness(3,8,3,3),TextWrapping=TextWrapping.Wrap};panel.Children.Add(label);return label;}
    static TextBox Input(Panel panel,string label,string value="",bool multiline=false){Label(panel,label);var box=new TextBox{Text=value??"",Margin=new Thickness(3),Padding=new Thickness(4),TextWrapping=multiline?TextWrapping.Wrap:TextWrapping.NoWrap,AcceptsReturn=multiline,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MinHeight=multiline?100:29};panel.Children.Add(box);return box;}
    static ComboBox Choice(Panel panel,string label,IEnumerable<object> items,object selected=null){Label(panel,label);var box=new ComboBox{ItemsSource=items.ToList(),Margin=new Thickness(3),MinHeight=29};panel.Children.Add(box);box.SelectedItem=selected;if(box.SelectedIndex<0&&box.Items.Count>0)box.SelectedIndex=0;return box;}
    static StackPanel Row(Panel panel){var row=new StackPanel{Orientation=Orientation.Horizontal};panel.Children.Add(row);return row;}
    static ScrollViewer Scroll(UIElement child){return new ScrollViewer{Content=child,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};}
    void AssistantMessage(string message){assistantNotice=message;assistantNoticeUntil=DateTime.Now.AddSeconds(30);if(assistantStatus!=null)UpdateAssistantStatus();else Notice(message);}
    void AssistantAction(Action action){try{action();}catch(Problem e){AssistantMessage(e.Message);}catch(Exception){AssistantMessage("Could not complete the local operation. Check file access, inputs and available disk space.");}}
    async void AssistantAsync(Func<Task> action){try{await action();}catch(OperationCanceledException){AssistantMessage("Local operation canceled.");}catch(Problem e){AssistantMessage(e.Message);}catch(Exception){AssistantMessage("Could not complete the local operation. Check file access, runtime compatibility and available disk space.");}}
    void OpenAssistant(){
        if(assistantWindow!=null){assistantWindow.Show();assistantWindow.Activate();RefreshAssistantRecords();return;}
        assistantWindow=LocalWindow("Harvest QuickTrack "+System.Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString(3)+" · Local meeting assistant");var root=new DockPanel{Margin=new Thickness(12)};assistantWindow.Content=root;
        var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);Label(top,"Local meeting assistant · CPU inference · drafts require human review");
        var toolbar=Row(top);ActionButton(toolbar,"Import local recording",()=>AssistantAsync(ImportMeeting));ActionButton(toolbar,"Model manager",ShowModelManager);ActionButton(toolbar,"Dictionary",()=>assistantTabs.SelectedIndex=3);ActionButton(toolbar,"Recording controls",()=>{Reveal();OpenRecorder();});
        assistantRecord=Choice(top,"Recording",s.Recordings.Cast<object>());assistantRecord.SelectionChanged+=(o,e)=>RefreshAssistantJobs();
        var options=Row(top);var c1=new StackPanel{Width=150};var c2=new StackPanel{Width=250};var c3=new StackPanel{Width=380};options.Children.Add(c1);options.Children.Add(c2);options.Children.Add(c3);
        assistantLanguage=Choice(c1,"Report language",new object[]{"French","English"},s.Meeting.OutputLanguage);assistantType=Choice(c2,"Document type",MeetingIntelligence.DocumentTypes.Cast<object>(),s.Meeting.DocumentType);
        assistantAsr=Choice(c3,"Local ASR model",s.Models.Where(m=>m.Role=="ASR").Cast<object>());assistantAsr.SelectedItem=s.Models.FirstOrDefault(m=>m.Id==s.Meeting.AsrModel);
        assistantLlm=Choice(c3,"Local report model",s.Models.Where(m=>m.Role=="LLM").Cast<object>());assistantLlm.SelectedItem=s.Models.FirstOrDefault(m=>m.Id==s.Meeting.LlmModel);
        var aiProfile=Choice(c2,"CPU model profile",new object[]{"Custom","Light CPU","Balanced CPU","Accuracy candidate","Darija experimental"});aiProfile.SelectionChanged+=(o,e)=>{
            string profile=(string)aiProfile.SelectedItem;if(profile=="Custom")return;string asr=profile=="Light CPU"?"whisper-base-q5":profile=="Accuracy candidate"?"whisper-large-turbo-q5":profile=="Darija experimental"?"fihria-0.6b":"whisper-small-q5",llm=profile=="Light CPU"?"qwen3-1.7b-q4":profile=="Accuracy candidate"?"qwen3-8b-q4":"qwen3-4b-q4";
            assistantAsr.SelectedItem=s.Models.FirstOrDefault(m=>m.Id==asr);assistantLlm.SelectedItem=s.Models.FirstOrDefault(m=>m.Id==llm);s.Meeting.Threads=Math.Max(1,Math.Min(profile=="Light CPU"?4:8,Environment.ProcessorCount-1));s.Meeting.Context=profile=="Accuracy candidate"?6144:4096;
            if(assistantAsr.SelectedItem==null||assistantLlm.SelectedItem==null)AssistantMessage("Install this profile's local models in Model manager. No download was started.");
        };
        var toggles=Row(top);assistantOcr=new CheckBox{Content="Optional local OCR (video only)",IsChecked=s.Meeting.EnableOcr,Margin=new Thickness(4,9,16,4)};assistantAsrOnly=new CheckBox{Content="Transcribe only",Margin=new Thickness(4,9,16,4)};toggles.Children.Add(assistantOcr);toggles.Children.Add(assistantAsrOnly);ActionButton(toggles,"Queue processing",()=>AssistantAction(QueueMeeting));
        assistantStatus=Label(top,"");assistantStatus.Foreground=(Brush)w.FindResource("Accent");assistantTabs=new TabControl{Margin=new Thickness(0,8,0,0)};root.Children.Add(assistantTabs);
        BuildQueueTab();BuildTranscriptTab();BuildReportTab();BuildDictionaryTab();RefreshAssistantRecords();UpdateAssistantStatus();
        assistantWindow.Closed+=(o,e)=>{assistantWindow=null;assistantJobs=null;assistantPlayer.Stop();assistantPlayer.Source=null;};assistantWindow.Show();
    }
    void RefreshAssistantRecords(){
        if(assistantWindow==null)return;string id=(assistantRecord.SelectedItem as RecordingItem)==null?null:((RecordingItem)assistantRecord.SelectedItem).Id;
        assistantRecord.ItemsSource=s.Recordings.ToList();assistantRecord.SelectedItem=s.Recordings.FirstOrDefault(i=>i.Id==id)??s.Recordings.FirstOrDefault();
    }
    void BuildQueueTab(){
        var page=new StackPanel{Margin=new Thickness(8)};assistantTabs.Items.Add(new TabItem{Header="Queue & history",Content=Scroll(page)});
        var toolbar=Row(page);ActionButton(toolbar,"Resume / generate report",()=>AssistantAction(()=>{if(assistantJob==null)throw new Problem("Select a processing job.");if(assistantJob.State=="Processing")return;if(assistantJob.ReportVersion>0&&!Confirm("Generate a new report draft for the current corrected transcript? Existing versions are retained."))return;SetJobOptions(assistantJob);assistantJob.State="Queued";assistantJob.Error=null;Persist();ProcessAssistantQueue();}));
        ActionButton(toolbar,"Pause",()=>{if(assistantCancellation!=null){assistantPause=true;assistantCancellation.Cancel();}});ActionButton(toolbar,"Cancel",()=>{if(assistantJob==null)return;if(assistantJob.State=="Processing"&&assistantCancellation!=null){assistantPause=false;assistantCancellation.Cancel();}else{assistantJob.State="Canceled";Persist();assistantJobs.Items.Refresh();}});
        ActionButton(toolbar,"Artifacts folder",()=>{if(assistantJob!=null)OpenRecordingPath(assistantJob.Folder);});ActionButton(toolbar,"Edit meeting / Add time",()=>{var item=assistantRecord.SelectedItem as RecordingItem;if(item!=null)EditMeetingMetadata(item);});
        ActionButton(toolbar,"Clean prepared audio",()=>AssistantAction(()=>{RequireIdleJob();if(assistantRunning)throw new Problem("Pause the active AI job first.");if(!Confirm("Delete prepared PCM/chunk audio for this job? Raw/corrected transcripts and report versions stay local. Single-chunk reprocessing will require a new job from the original recording."))return;string work=MeetingFiles.Inside(assistantJob.Folder,"work");MeetingFiles.DeleteOwnedFolder(work,"work");AssistantMessage("Prepared audio removed. Existing transcript/report review and report regeneration remain available.");}));
        assistantJobs=new ListBox{MinHeight=130,MaxHeight=300,Margin=new Thickness(3)};page.Children.Add(assistantJobs);assistantJobs.SelectionChanged+=(o,e)=>LoadAssistantJob(assistantJobs.SelectedItem as MeetingJob);
        Label(page,"Pause/cancel stops the current local runtime and keeps completed segment checkpoints. Resume continues from them. Jobs wait during recording when that setting is enabled. No accuracy benchmark has been run on your meetings.");
        ActionButton(page,"Open benchmark guide",()=>ShowBenchmarkGuide());
    }
    void RefreshAssistantJobs(){
        if(assistantJobs==null)return;var item=assistantRecord.SelectedItem as RecordingItem;var prior=assistantJobs.SelectedItem as MeetingJob;
        assistantJobs.ItemsSource=s.Jobs.Where(j=>item!=null&&j.RecordingId==item.Id).ToList();assistantJobs.SelectedItem=prior!=null&&prior.RecordingId==(item==null?null:item.Id)?prior:assistantJobs.Items.Cast<MeetingJob>().FirstOrDefault();
    }
    async Task ImportMeeting(){
        var dialog=new OpenFileDialog{Title="Import an authorized local recording",Filter="Local recordings|*.opus;*.ogg;*.wav;*.flac;*.mp3;*.m4a;*.webm;*.mp4;*.mkv;*.avi|All files|*.*",CheckFileExists=true};if(dialog.ShowDialog(assistantWindow)!=true)return;
        string encoder=RecordingProfile.FindEncoder(s.Recording.EncoderPath),extension=Path.GetExtension(dialog.FileName).ToLowerInvariant();double seconds=await RecorderTools.Duration(encoder,dialog.FileName,CancellationToken.None);
        var item=new RecordingItem{Id=Guid.NewGuid().ToString("N"),File=dialog.FileName,Imported=true,State="Completed",Seconds=seconds,Started=DateTimeOffset.Now.ToString("o"),Mode=new[]{".webm",".mp4",".mkv",".avi"}.Contains(extension)?RecordingMode.ScreenAndAudio:RecordingMode.Audio,Meeting=new MeetingMetadata{Title=Path.GetFileNameWithoutExtension(dialog.FileName)}};
        item.ArtifactsFolder=Path.Combine(s.Recording.Folder,"Meeting-"+item.Id);s.Recordings.Insert(0,item);Persist();RefreshAssistantRecords();assistantRecord.SelectedItem=item;AssistantMessage("Imported a local file reference. The original file stays in its current folder.");
    }
    void SetJobOptions(MeetingJob job){
        var speech=assistantAsr.SelectedItem as InstalledModel;var model=assistantLlm.SelectedItem as InstalledModel;
        if(speech==null&&job.TranscriptVersion==0)throw new Problem("Install/select a local multilingual ASR model first.");if(assistantAsrOnly.IsChecked!=true&&model==null)throw new Problem("Install/select a local report model, or choose Transcribe only.");
        if(job.ModelHash!=null&&speech!=null&&job.AsrModel!=speech.Id)throw new Problem("Use a new job when changing the ASR model.");
        if(speech!=null)job.AsrModel=speech.Id;job.LlmModel=model==null?null:model.Id;job.OutputLanguage=(string)assistantLanguage.SelectedItem;job.DocumentType=(string)assistantType.SelectedItem;job.EnableOcr=assistantOcr.IsChecked==true;job.AsrOnly=assistantAsrOnly.IsChecked==true;
        s.Meeting.AsrModel=job.AsrModel;s.Meeting.LlmModel=job.LlmModel;s.Meeting.OutputLanguage=job.OutputLanguage;s.Meeting.DocumentType=job.DocumentType;s.Meeting.EnableOcr=job.EnableOcr;
    }
    void QueueMeeting(){
        if(preview)throw new Problem("Demo mode does not process personal recordings. Run QuickTrack normally to use local AI.");var item=assistantRecord.SelectedItem as RecordingItem;
        if(item==null||item.State!="Completed"||!File.Exists(item.File))throw new Problem("Select a completed or imported recording.");
        if(s.Jobs.Any(j=>j.RecordingId==item.Id&&(j.State=="Queued"||j.State=="Processing")))throw new Problem("This recording already has an active job.");
        string id=Guid.NewGuid().ToString("N");var job=new MeetingJob{Id=id,RecordingId=item.Id,Folder=Path.Combine(MeetingFiles.Folder(item),"Job-"+id.Substring(0,8)),Seconds=item.Seconds};SetJobOptions(job);s.Jobs.Insert(0,job);Persist();RefreshAssistantJobs();assistantJobs.SelectedItem=job;ProcessAssistantQueue();
    }
    async void ProcessAssistantQueue(){
        if(assistantRunning||preview||exiting||s.Meeting.DeferDuringRecording&&RecordingActive)return;var job=s.Jobs.LastOrDefault(j=>j.State=="Queued");if(job==null)return;
        assistantRunning=true;assistantPause=false;assistantCancellation=new CancellationTokenSource();
        try{
            var item=s.Recordings.FirstOrDefault(i=>i.Id==job.RecordingId);if(item==null)throw new Problem("The recording was removed.");
            var speech=job.TranscriptVersion>0?s.Models.FirstOrDefault(m=>m.Id==job.AsrModel):MeetingModels.Selected(s,job.AsrModel,"ASR");var reports=job.AsrOnly?null:MeetingModels.Selected(s,job.LlmModel,"LLM");
            var settings=MeetingFiles.Json.Deserialize<MeetingSettings>(MeetingFiles.Json.Serialize(s.Meeting));var dictionary=MeetingFiles.Json.Deserialize<List<DictionaryEntry>>(MeetingFiles.Json.Serialize(s.Dictionary));string encoder=RecordingProfile.FindEncoder(s.Recording.EncoderPath);
            await Task.Run(()=>new MeetingPipeline().Run(item,job,settings,speech,reports,dictionary,encoder,assistantCancellation.Token,()=>w.Dispatcher.Invoke(new Action(()=>{Persist();UpdateAssistantStatus();}))));
        }catch(OperationCanceledException){job.State=assistantPause?"Paused":"Canceled";job.Stage="Saved checkpoint; local runtime unloaded";}
        catch(Problem e){job.State="Failed";job.Error=e.Message;job.Stage="Stopped";}
        catch(Exception){job.State="Failed";job.Error="Local processing failed. Check runtime/model compatibility, input files, RAM and disk space.";job.Stage="Stopped";}
        finally{
            assistantCancellation.Dispose();assistantCancellation=null;assistantRunning=false;try{if(Directory.Exists(job.Folder))MeetingPipeline.Checkpoint(job);Persist();}catch{Notice("The processing checkpoint could not be saved. Check local storage.");}
            if(assistantJobs!=null){assistantJobs.Items.Refresh();if(assistantJob==job)LoadAssistantJob(job);}UpdateAssistantStatus();
        }
    }
    void UpdateAssistantStatus(){
        if(assistantStatus==null)return;var current=s.Jobs.FirstOrDefault(j=>j.State=="Processing");
        assistantStatus.Text=current==null?(s.Jobs.Count(j=>j.State=="Queued")+" queued · "+(RecordingActive&&s.Meeting.DeferDuringRecording?"Waiting for recording to finish":"Local processing ready")):
            current.Stage+" · "+(current.Progress*100).ToString("0")+"% · runtime peak "+current.PeakRamMb.ToString("0")+" MB · ETA "+TranscriptSegment.Time(current.EstimatedRemainingSeconds);
        if(assistantJob!=null&&assistantJob.Error!=null)assistantStatus.Text+="\n"+assistantJob.Error;
        if(DateTime.Now<assistantNoticeUntil)assistantStatus.Text+="\n"+assistantNotice;
    }
    async Task StopAssistant(){if(assistantCancellation!=null){assistantPause=true;assistantCancellation.Cancel();while(assistantRunning)await Task.Delay(75);}}
    void LoadAssistantJob(MeetingJob job){
        assistantJob=job;assistantTranscript=null;assistantReport=null;assistantFrames=new List<OcrEvidence>();
        if(assistantSegments==null)return;assistantLoading=true;
        try{
            if(job!=null&&job.TranscriptVersion>0)assistantTranscript=MeetingFiles.Corrected(job);
            if(job!=null&&job.ReportVersion>0)assistantReport=MeetingFiles.Report(job);
            if(job!=null&&File.Exists(MeetingFiles.Inside(job.Folder,"ocr.json")))assistantFrames=MeetingFiles.Read<List<OcrEvidence>>(MeetingFiles.Inside(job.Folder,"ocr.json"));
            assistantSegments.ItemsSource=assistantTranscript==null?null:assistantTranscript.Segments;assistantFacts.ItemsSource=assistantReport==null?null:assistantReport.Facts;assistantReportText.Text=assistantReport==null?"":assistantReport.Text;
            assistantSegmentInfo.Text=assistantTranscript==null?"Select a completed transcript.":"Corrected version "+assistantTranscript.Version+" · raw transcript retained unchanged · language scores are uncalibrated";
            assistantSegments.SelectedIndex=assistantSegments.Items.Count>0?0:-1;assistantFacts.SelectedIndex=assistantFacts.Items.Count>0?0:-1;
        }catch{AssistantMessage("Could not load this meeting's artifacts. Check file access.");}finally{assistantLoading=false;}UpdateAssistantStatus();
    }
    void BuildTranscriptTab(){
        var grid=new Grid{Margin=new Thickness(8)};grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});assistantTabs.Items.Add(new TabItem{Header="Transcript & evidence",Content=grid});
        var left=new DockPanel{Margin=new Thickness(4)};grid.Children.Add(left);var search=new StackPanel();DockPanel.SetDock(search,Dock.Top);left.Children.Add(search);assistantSearch=Input(search,"Search transcript");assistantSearch.TextChanged+=(o,e)=>{if(assistantTranscript!=null)assistantSegments.ItemsSource=assistantTranscript.Segments.Where(segment=>CalendarResult.Matches(segment.Text,assistantSearch.Text)).ToList();};
        assistantSegments=new ListBox{HorizontalContentAlignment=HorizontalAlignment.Stretch};left.Children.Add(assistantSegments);assistantSegments.SelectionChanged+=(o,e)=>SelectTranscriptSegment();
        var right=new StackPanel{Margin=new Thickness(8)};var scroll=Scroll(right);Grid.SetColumn(scroll,1);grid.Children.Add(scroll);assistantSegmentInfo=Label(right,"");assistantText=Input(right,"Corrected transcript (original stays immutable)","",true);assistantText.MinHeight=170;
        assistantSegmentLanguage=Input(right,"Language / dialect label (manual review)");assistantSpeaker=Input(right,"Confirmed speaker (optional; system audio may contain several people)");
        var actions=Row(right);ActionButton(actions,"Save edit / reviewed",()=>AssistantAction(SaveTranscriptEdit));ActionButton(actions,"Play at timestamp",()=>AssistantAction(PlayTranscript));
        ActionButton(right,"Reprocess selected chunk (language override optional)",()=>AssistantAsync(ReprocessTranscript));
        assistantPlayer=new MediaElement{LoadedBehavior=MediaState.Manual,UnloadedBehavior=MediaState.Close,Height=100,Stretch=Stretch.Uniform,Margin=new Thickness(3)};right.Children.Add(assistantPlayer);assistantPlayer.MediaFailed+=(o,e)=>AssistantMessage("The Windows player cannot decode this file. Use Open file to choose another player.");
        ActionButton(right,"Pause playback",()=>assistantPlayer.Pause());
    }
    void SelectTranscriptSegment(){
        var segment=assistantSegments.SelectedItem as TranscriptSegment;if(segment==null)return;
        assistantText.Text=segment.Text;assistantSegmentLanguage.Text=segment.Language;assistantSpeaker.Text=segment.Speaker??"";
        assistantSegmentInfo.Text=segment.Id+" · "+TranscriptSegment.Time(segment.Start)+"–"+TranscriptSegment.Time(segment.End)+" · "+segment.Source+"\nRaw: "+segment.OriginalText+"\nBackend language: "+segment.BackendLanguage+"; dialect: "+(segment.DialectEstimate??"unassigned")+"; token score: "+(segment.TokenScore.HasValue?segment.TokenScore.Value.ToString("0.00")+" (uncalibrated)":"unavailable")+"\n"+String.Join("\n",segment.Flags);
    }
    void RequireIdleJob(){if(assistantJob==null||assistantTranscript==null)throw new Problem("Select a completed transcript.");if(assistantJob.State=="Processing"||assistantJob.State=="Queued")throw new Problem("Pause the job before editing its artifacts.");}
    void SaveTranscriptEdit(){
        RequireIdleJob();var segment=assistantSegments.SelectedItem as TranscriptSegment;if(segment==null)return;string before=segment.Text;segment.Text=assistantText.Text;segment.Language=assistantSegmentLanguage.Text.Trim();segment.Speaker=assistantSpeaker.Text.Trim();segment.Review="Reviewed";
        assistantTranscript.Corrections.Add(new TranscriptCorrection{SegmentId=segment.Id,Original=before,Corrected=segment.Text,Reason="Human transcript/language/speaker review",Actor="User"});assistantTranscript=MeetingFiles.NewCorrection(assistantJob,assistantTranscript);MeetingPipeline.Checkpoint(assistantJob);Persist();assistantSegments.ItemsSource=assistantTranscript.Segments;AssistantMessage("Saved corrected transcript version "+assistantJob.TranscriptVersion+". Generate a new report draft before exporting.");
    }
    void PlayTranscript(){
        if(assistantJob==null)return;var segment=assistantSegments.SelectedItem as TranscriptSegment;if(segment==null)return;var item=s.Recordings.First(i=>i.Id==assistantJob.RecordingId);
        string path=segment.Source=="Microphone"?item.MicrophoneTrack:segment.Source.StartsWith("System")?item.SystemTrack:item.File;if(String.IsNullOrEmpty(path)||!File.Exists(path))path=item.File;
        assistantPlayer.Stop();assistantPlayer.Source=new Uri(path);assistantPlayer.Position=TimeSpan.FromSeconds(segment.Start);assistantPlayer.Play();
    }
    async Task ReprocessTranscript(){
        RequireIdleJob();if(assistantRunning)throw new Problem("Pause the active AI job first.");var segment=assistantSegments.SelectedItem as TranscriptSegment;if(segment==null)return;
        var chunk=assistantJob.Speech.FirstOrDefault(c=>segment.Id.StartsWith(c.Id+"-",StringComparison.Ordinal));if(chunk==null||!File.Exists(chunk.Wave))throw new Problem("This segment has no retained audio chunk. Create a new job from the original recording.");
        string language=assistantSegmentLanguage.Text.Trim();if(!new[]{"auto","fr","en","ar",""}.Contains(language))throw new Problem("For ASR reprocessing, use auto, fr, en, or ar. Darija labels remain a manual assessment.");
        chunk.LanguageOverride=language==""?"auto":language;assistantRunning=true;assistantCancellation=new CancellationTokenSource();assistantPause=true;
        await MeetingPipeline.OneJob.WaitAsync();
        try{
            var model=MeetingModels.Selected(s,assistantJob.AsrModel,"ASR");await MeetingModels.Verify(model,assistantCancellation.Token);
            var replacements=await new MeetingAsr().Transcribe(chunk,model,s.Meeting,"",assistantCancellation.Token,result=>{});
            string before=String.Join("\n",assistantTranscript.Segments.Where(x=>x.Id.StartsWith(chunk.Id+"-")).Select(x=>x.Text));assistantTranscript.Segments.RemoveAll(x=>x.Id.StartsWith(chunk.Id+"-"));assistantTranscript.Segments.AddRange(replacements);assistantTranscript.Segments=TranscriptChecks.Merge(assistantTranscript.Segments);
            assistantTranscript.Corrections.Add(new TranscriptCorrection{SegmentId=chunk.Id,Original=before,Corrected=String.Join("\n",replacements.Select(x=>x.Text)),Reason="Local ASR reprocessing; override "+chunk.LanguageOverride,Actor="User requested ASR"});assistantTranscript=MeetingFiles.NewCorrection(assistantJob,assistantTranscript);MeetingPipeline.Checkpoint(assistantJob);Persist();LoadAssistantJob(assistantJob);
        }finally{MeetingPipeline.OneJob.Release();assistantCancellation.Dispose();assistantCancellation=null;assistantRunning=false;}
    }
    void BuildReportTab(){
        var root=new Grid{Margin=new Thickness(8)};root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});assistantTabs.Items.Add(new TabItem{Header="Review & export",Content=root});
        var facts=new StackPanel{Margin=new Thickness(4)};root.Children.Add(Scroll(facts));assistantFacts=new ListBox{Height=140};facts.Children.Add(assistantFacts);assistantFacts.SelectionChanged+=(o,e)=>SelectMeetingFact();assistantFactInfo=Label(facts,"");assistantFactText=Input(facts,"Fact / translated description","",true);assistantFactStatus=Choice(facts,"Status",MeetingIntelligence.Statuses.Cast<object>());assistantOwner=Input(facts,"Explicit owner (blank if unstated)");assistantDeadline=Input(facts,"Explicit deadline (blank if unstated)");assistantEvidencePick=Choice(facts,"Evidence reference to inspect/edit",new object[0]);assistantEvidenceType=Choice(facts,"Evidence source",new object[]{"Transcript","OCR"});assistantEvidenceId=Input(facts,"Selected evidence ID");assistantEvidenceQuote=Input(facts,"Selected exact quotation (original language)","",true);assistantEvidencePick.SelectionChanged+=(o,e)=>SelectMeetingEvidence();
        var evidenceActions=Row(facts);ActionButton(evidenceActions,"Save evidence draft",()=>AssistantAction(()=>SaveEvidenceDraft(false)));ActionButton(evidenceActions,"Remove evidence",()=>AssistantAction(()=>SaveEvidenceDraft(true)));
        var actions=Row(facts);ActionButton(actions,"Accept fact",()=>AssistantAction(()=>ReviewMeetingFact(true)));ActionButton(actions,"Reject fact",()=>AssistantAction(()=>ReviewMeetingFact(false)));ActionButton(actions,"Open evidence",()=>AssistantAction(OpenFactEvidence));
        var right=new StackPanel{Margin=new Thickness(7)};var scroll=Scroll(right);Grid.SetColumn(scroll,1);root.Children.Add(scroll);Label(right,"Report draft — edit, review every fact, then approve. Evidence checks and translation can be wrong.");assistantReportText=Input(right,"French / English report","",true);assistantReportText.MinHeight=320;
        assistantReportText.TextChanged+=(o,e)=>{if(!assistantLoading&&assistantReport!=null&&assistantReport.Text!=assistantReportText.Text){assistantReport.State="Draft";assistantReport.ApprovalHash=null;}};
        var controls=Row(right);ActionButton(controls,"Save draft",()=>AssistantAction(()=>SaveReportDraft(false)));ActionButton(controls,"Rebuild from reviewed facts",()=>AssistantAction(()=>{if(assistantReport==null)return;assistantReport.State="Draft";assistantReport.Text=MeetingIntelligence.Render(assistantReport,SelectedMeetingMetadata());assistantReportText.Text=assistantReport.Text;SaveReportVersion();}));ActionButton(controls,"Approve report",()=>AssistantAction(()=>SaveReportDraft(true)));
        assistantAppendix=new CheckBox{Content="Include original-language evidence appendix",Margin=new Thickness(4,10,4,5)};right.Children.Add(assistantAppendix);
        var exports=Row(right);ActionButton(exports,"Export file",()=>AssistantAction(ExportMeetingReport));ActionButton(exports,"Copy",()=>AssistantAction(()=>{EnsureApprovedReport();Clipboard.SetText(assistantReport.Text+(assistantAppendix.IsChecked==true?MeetingIntelligence.EvidenceAppendix(assistantReport):""));AssistantMessage("Approved report copied.");}));ActionButton(exports,"Outlook draft",()=>AssistantAction(()=>{EnsureApprovedReport();MeetingExport.OutlookDraft(assistantReport,assistantJob,assistantAppendix.IsChecked==true);}));
    }
    MeetingMetadata SelectedMeetingMetadata(){return assistantJob==null?new MeetingMetadata():s.Recordings.First(i=>i.Id==assistantJob.RecordingId).Meeting??new MeetingMetadata();}
    void SelectMeetingFact(){var fact=assistantFacts.SelectedItem as MeetingFact;if(fact==null)return;assistantFactText.Text=fact.Description;assistantFactStatus.SelectedItem=fact.Status;assistantOwner.Text=fact.Owner??"";assistantDeadline.Text=fact.Deadline??"";assistantEvidencePick.ItemsSource=fact.Evidence;assistantEvidencePick.SelectedIndex=fact.Evidence.Count>0?0:-1;SelectMeetingEvidence();assistantFactInfo.Text=fact.Id+" · "+fact.Review+"\n"+String.Join("\n",fact.Flags)+"\nSemantic check (fallible): "+fact.SemanticCheck+"\n"+String.Join("\n",fact.Evidence.Select(e=>e.SourceType+" "+e.SegmentId+" @"+TranscriptSegment.Time(e.Start)+": "+e.Quote));}
    void SelectMeetingEvidence(){var evidence=assistantEvidencePick.SelectedItem as MeetingEvidence;assistantEvidenceType.SelectedItem=evidence==null?"Transcript":evidence.SourceType;assistantEvidenceId.Text=evidence==null?"":evidence.SegmentId;assistantEvidenceQuote.Text=evidence==null?"":evidence.Quote;}
    void EditSelectedEvidence(MeetingFact fact){int at=Math.Max(0,assistantEvidencePick.SelectedIndex);if(fact.Evidence.Count==0)fact.Evidence.Add(new MeetingEvidence());if(at>=fact.Evidence.Count)at=0;fact.Evidence[at].SegmentId=assistantEvidenceId.Text.Trim();fact.Evidence[at].Quote=assistantEvidenceQuote.Text;fact.Evidence[at].SourceType=(string)assistantEvidenceType.SelectedItem;}
    void SaveEvidenceDraft(bool remove){
        RequireIdleJob();var original=assistantFacts.SelectedItem as MeetingFact;if(original==null)return;var fact=MeetingFiles.Json.Deserialize<MeetingFact>(MeetingFiles.Json.Serialize(original));
        if(remove){if(assistantEvidencePick.SelectedIndex<0)return;fact.Evidence.RemoveAt(assistantEvidencePick.SelectedIndex);}else EditSelectedEvidence(fact);
        fact.Review="Needs review";assistantReport.Facts[assistantReport.Facts.IndexOf(original)]=fact;assistantReport.State="Draft";assistantReport.ApprovalHash=null;SaveReportVersion();assistantFacts.Items.Refresh();assistantFacts.SelectedItem=fact;AssistantMessage("Evidence draft saved. Review and accept/reject the complete fact before approving the report.");
    }
    void ReviewMeetingFact(bool accept){
        RequireIdleJob();if(assistantReport==null)return;var original=assistantFacts.SelectedItem as MeetingFact;if(original==null)return;
        if(assistantReportText.Text!=assistantReport.Text&&!Confirm("Reviewing this fact rebuilds the report draft. Discard the unsaved report text edits?"))return;
        var fact=MeetingFiles.Json.Deserialize<MeetingFact>(MeetingFiles.Json.Serialize(original));
        if(accept){
            fact.Description=assistantFactText.Text.Trim();fact.Status=(string)assistantFactStatus.SelectedItem;fact.Owner=String.IsNullOrWhiteSpace(assistantOwner.Text)?null:assistantOwner.Text.Trim();fact.Deadline=String.IsNullOrWhiteSpace(assistantDeadline.Text)?null:assistantDeadline.Text.Trim();
            EditSelectedEvidence(fact);
            MeetingIntelligence.Validate(fact,assistantTranscript,assistantFrames);
            if(fact.Flags.Any(f=>f.Contains("does not match")||f=="No supporting evidence."))throw new Problem("Fix the evidence ID and exact quotation before accepting this fact.");
            if(fact.Flags.Count>0&&!Confirm("Accept this fact after checking its evidence and these warnings?\n\n"+String.Join("\n",fact.Flags)))return;
        }
        fact.Review=accept?"Accepted":"Rejected";assistantReport.Facts[assistantReport.Facts.IndexOf(original)]=fact;assistantReport.State="Draft";assistantReport.ApprovalHash=null;
        assistantReport.Text=MeetingIntelligence.Render(assistantReport,SelectedMeetingMetadata());assistantLoading=true;assistantReportText.Text=assistantReport.Text;assistantLoading=false;SaveReportVersion();assistantFacts.Items.Refresh();assistantFacts.SelectedItem=fact;SelectMeetingFact();
    }
    void OpenFactEvidence(){var fact=assistantFacts.SelectedItem as MeetingFact;if(fact==null||fact.Evidence.Count==0)return;var evidence=assistantEvidencePick.SelectedItem as MeetingEvidence??fact.Evidence[0];if(evidence.SourceType=="OCR"){var frame=assistantFrames.FirstOrDefault(f=>f.Id==evidence.SegmentId);if(frame!=null)OpenRecordingPath(frame.Frame);return;}assistantTabs.SelectedIndex=1;assistantSearch.Clear();assistantSegments.SelectedItem=assistantTranscript.Segments.FirstOrDefault(sg=>sg.Id==evidence.SegmentId);PlayTranscript();}
    void SaveReportVersion(){assistantReport.Version=MeetingFiles.NextReportVersion(assistantJob);assistantReport.Created=DateTimeOffset.Now.ToString("o");MeetingFiles.Write(MeetingFiles.ReportPath(assistantJob,assistantReport.Version),assistantReport,true);assistantJob.ReportVersion=assistantReport.Version;MeetingPipeline.Checkpoint(assistantJob);Persist();}
    void SaveReportDraft(bool approve){
        RequireIdleJob();if(assistantReport==null)throw new Problem("Generate a report draft first.");if(assistantReport.TranscriptVersion!=assistantJob.TranscriptVersion)throw new Problem("The transcript changed. Generate a new draft before approving.");
        assistantReport.Text=assistantReportText.Text;if(String.IsNullOrWhiteSpace(assistantReport.Text))throw new Problem("The report is empty.");
        if(approve){if(assistantReport.Facts.Any(f=>f.Review!="Accepted"&&f.Review!="Rejected"))throw new Problem("Accept or reject every fact first.");if(!Confirm("Approve this report after reviewing its language, facts, owners, deadlines and technical values? Export will use the text currently shown."))return;assistantReport.State="Approved";assistantReport.ApprovalHash=MeetingFiles.ApprovalDigest(assistantReport);assistantReport.ApprovedAt=DateTimeOffset.Now.ToString("o");}
        else{assistantReport.State="Draft";assistantReport.ApprovalHash=null;}SaveReportVersion();AssistantMessage(approve?"Report approved. Export is enabled.":"Draft version saved.");
    }
    void EnsureApprovedReport(){if(assistantReport==null||assistantJob==null)throw new Problem("Select a reviewed report.");if(assistantReportText.Text!=assistantReport.Text)throw new Problem("Save and approve the current text before exporting.");MeetingExport.RequireApproval(assistantReport,assistantJob);}
    void ExportMeetingReport(){EnsureApprovedReport();var dialog=new SaveFileDialog{Title="Export approved report",Filter="Word document|*.docx|PDF (image pages)|*.pdf|Markdown|*.md|Text|*.txt|Structured JSON|*.json",FileName="Meeting-report"};if(dialog.ShowDialog(assistantWindow)==true){MeetingExport.Save(dialog.FileName,assistantReport,assistantJob,assistantAppendix.IsChecked==true);AssistantMessage("Exported "+dialog.FileName);}}

    void BuildDictionaryTab(){
        var page=new StackPanel{Margin=new Thickness(9)};assistantTabs.Items.Add(new TabItem{Header="Dictionary",Content=Scroll(page)});Label(page,"Only explicitly authorized terminology aliases are applied automatically. Numbers, IP addresses, commands and other critical values always require manual review. Project filters match the meeting's project name exactly.");
        var list=new ListBox{ItemsSource=s.Dictionary,Height=170};page.Children.Add(list);var term=Input(page,"Canonical term");var alias=Input(page,"Alias / common transcription");var project=Input(page,"Project (blank applies everywhere)");var authorized=new CheckBox{Content="Authorize this terminology alias for automatic correction",Margin=new Thickness(4,10,4,5)};page.Children.Add(authorized);
        list.SelectionChanged+=(o,e)=>{var entry=list.SelectedItem as DictionaryEntry;if(entry==null)return;term.Text=entry.Term;alias.Text=entry.Alias;project.Text=entry.Project??"";authorized.IsChecked=entry.Authorized;};var actions=Row(page);
        ActionButton(actions,"Add / update",()=>AssistantAction(()=>{if(String.IsNullOrWhiteSpace(term.Text)||String.IsNullOrWhiteSpace(alias.Text))throw new Problem("Enter a term and alias.");var entry=list.SelectedItem as DictionaryEntry;if(entry==null){entry=new DictionaryEntry();s.Dictionary.Add(entry);}entry.Term=term.Text.Trim();entry.Alias=alias.Text.Trim();entry.Project=project.Text.Trim();entry.Authorized=authorized.IsChecked==true;Persist();list.Items.Refresh();}));
        ActionButton(actions,"New",()=>{list.SelectedIndex=-1;term.Clear();alias.Clear();project.Clear();authorized.IsChecked=false;});ActionButton(actions,"Remove",()=>{var entry=list.SelectedItem as DictionaryEntry;if(entry!=null){s.Dictionary.Remove(entry);Persist();list.Items.Refresh();}});
        ActionButton(actions,"Import JSON / CSV",()=>AssistantAction(()=>{var dialog=new OpenFileDialog{Filter="Dictionary JSON / CSV|*.json;*.csv"};if(dialog.ShowDialog(assistantWindow)!=true)return;var entries=MeetingBenchmark.ImportDictionary(dialog.FileName);foreach(var entry in entries){entry.Authorized=false;s.Dictionary.Add(entry);}Persist();list.Items.Refresh();AssistantMessage("Imported aliases as suggestions. Authorize each correction after review.");}));
        ActionButton(actions,"Export JSON",()=>AssistantAction(()=>{var dialog=new SaveFileDialog{Filter="JSON dictionary|*.json",FileName="Terminology"};if(dialog.ShowDialog(assistantWindow)==true)MeetingFiles.Write(dialog.FileName,s.Dictionary);}));
    }
    void ShowModelManager(){
        var window=LocalWindow("Local model manager",900,760);var page=new StackPanel{Margin=new Thickness(14)};window.Content=Scroll(page);Label(page,"Downloads happen only when you press Download. All inference uses local files. Base/Small/Large and Qwen sizes are candidates; defaults have not been selected by a local accuracy benchmark. CPU use requires sufficient RAM and compatible instructions.");
        var catalog=Choice(page,"Pinned package (size, version and license)",MeetingModels.Catalog.Cast<object>());var detail=Label(page,"");catalog.SelectionChanged+=(o,e)=>{var package=catalog.SelectedItem as ModelPackage;if(package!=null)detail.Text=package.Revision+"\nSHA-256: "+package.Hash+"\n"+package.Url;};
        var installed=new ListBox{ItemsSource=s.Models,Height=110,Margin=new Thickness(3)};page.Children.Add(installed);var progress=new ProgressBar{Minimum=0,Maximum=100,Height=8,Margin=new Thickness(4,10,4,5)};page.Children.Add(progress);var status=Label(page,"");CancellationTokenSource download=null;var actions=Row(page);
        Action<InstalledModel> add=model=>{s.Models.RemoveAll(m=>m.Id==model.Id);s.Models.Add(model);Persist();installed.Items.Refresh();if(assistantWindow!=null){assistantAsr.ItemsSource=s.Models.Where(m=>m.Role=="ASR").ToList();assistantLlm.ItemsSource=s.Models.Where(m=>m.Role=="LLM").ToList();assistantAsr.SelectedItem=s.Models.FirstOrDefault(m=>m.Id==s.Meeting.AsrModel);assistantLlm.SelectedItem=s.Models.FirstOrDefault(m=>m.Id==s.Meeting.LlmModel);}status.Text="Installed and checksum verified. Accuracy: not benchmarked.";};
        ActionButton(actions,"Download selected package",()=>AssistantAsync(async()=>{if(download!=null||assistantRunning)throw new Problem("Wait for the active local operation to finish.");var package=(ModelPackage)catalog.SelectedItem;if(!Confirm("Download "+package.Name+" ("+(package.Bytes/1048576.0).ToString("0")+" MB) from its displayed source?\nLicense: "+package.License))return;download=new CancellationTokenSource();try{status.Text="Downloading and verifying…";add(await MeetingModels.Download(package,s.Meeting,new Progress<int>(p=>progress.Value=p),download.Token));}finally{download.Dispose();download=null;}}));
        ActionButton(actions,"Import verified local package",()=>AssistantAsync(async()=>{if(download!=null||assistantRunning)throw new Problem("Wait for the active local operation to finish.");var package=(ModelPackage)catalog.SelectedItem;var dialog=new OpenFileDialog{Title="Import "+package.File,Filter="Package file|*.*"};if(dialog.ShowDialog(window)!=true)return;status.Text="Verifying local package…";add(await MeetingModels.Import(package,dialog.FileName,false,s.Meeting,CancellationToken.None));}));
        ActionButton(actions,"Cancel download",()=>{if(download!=null)download.Cancel();});ActionButton(actions,"Remove selected installation",()=>AssistantAction(()=>{if(assistantRunning||download!=null)throw new Problem("Finish the active operation first.");var model=installed.SelectedItem as InstalledModel;if(model==null)return;if(!Confirm("Remove "+model.Name+"? Managed model files will be deleted; externally imported files remain in place."))return;
            string root=Path.GetFullPath(s.Meeting.ModelFolder).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,path=Path.GetFullPath(model.Path);if(path.StartsWith(root,StringComparison.OrdinalIgnoreCase)){if(model.Role=="Runtime"){string directory=Path.GetDirectoryName(path);MeetingFiles.DeleteOwnedFolder(directory,model.Id);}else if(File.Exists(path))File.Delete(path);}s.Models.Remove(model);Persist();installed.Items.Refresh();}));
        var folder=Input(page,"Local models folder",s.Meeting.ModelFolder);var whisper=Input(page,"whisper-cli.exe override (blank uses installed runtime)",s.Meeting.WhisperPath);var llama=Input(page,"llama-completion.exe override (blank uses installed runtime)",s.Meeting.LlamaPath);var threads=Input(page,"CPU threads (1–logical CPUs)",s.Meeting.Threads.ToString());var context=Input(page,"LLM context (2048–16384; larger uses more RAM)",s.Meeting.Context.ToString());var output=Input(page,"Maximum generated tokens (256–4096)",s.Meeting.MaxOutputTokens.ToString());var segmentSeconds=Input(page,"Adaptive ASR segment upper bound (5–28 seconds)",s.Meeting.SegmentSeconds.ToString());var silence=Input(page,"Energy gate dBFS (-80 to -20; lower includes quieter speech)",s.Meeting.SilenceDb.ToString(CultureInfo.InvariantCulture));
        var tesseract=Input(page,"Optional local tesseract.exe",s.Meeting.TesseractPath);var tessdata=Input(page,"Optional local tessdata folder",s.Meeting.TessdataPath);var defer=new CheckBox{Content="Defer new AI jobs while recording",IsChecked=s.Meeting.DeferDuringRecording,Margin=new Thickness(4,9,4,5)};page.Children.Add(defer);var low=new CheckBox{Content="Run AI below normal process priority",IsChecked=s.Meeting.LowPriority,Margin=new Thickness(4)};page.Children.Add(low);
        var tune=new CheckBox{Content="Measure faster CPU thread settings on long meetings",IsChecked=s.Meeting.AutoTuneThreads,Margin=new Thickness(4)};page.Children.Add(tune);
        ActionButton(page,"Save local settings",()=>AssistantAction(()=>{if(assistantRunning||download!=null)throw new Problem("Finish the active operation first.");int t,c,o,seconds;double db;if(!Int32.TryParse(threads.Text,out t)||t<1||t>Environment.ProcessorCount||!Int32.TryParse(context.Text,out c)||c<2048||c>16384||!Int32.TryParse(output.Text,out o)||o<256||o>4096||o>c/2||!Int32.TryParse(segmentSeconds.Text,out seconds)||seconds<5||seconds>28||!Double.TryParse(silence.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out db)||db< -80||db> -20)throw new Problem("Enter valid thread, context, output and speech-segmentation limits.");if(!Path.IsPathRooted(folder.Text))throw new Problem("Choose an absolute model folder.");s.Meeting.ModelFolder=folder.Text.Trim();s.Meeting.WhisperPath=whisper.Text.Trim();s.Meeting.LlamaPath=llama.Text.Trim();s.Meeting.AutoTuneThreads=tune.IsChecked==true;s.Meeting.Threads=t;s.Meeting.Context=c;s.Meeting.MaxOutputTokens=o;s.Meeting.SegmentSeconds=seconds;s.Meeting.SilenceDb=db;s.Meeting.TesseractPath=tesseract.Text.Trim();s.Meeting.TessdataPath=tessdata.Text.Trim();s.Meeting.DeferDuringRecording=defer.IsChecked==true;s.Meeting.LowPriority=low.IsChecked==true;Persist();status.Text="Local settings saved.";}));
        ActionButton(page,"Inspect hardware / memory",()=>AssistantAsync(async()=>status.Text=(await Task.Run(()=>LocalHardware.Read(s.Meeting.ModelFolder))).ToString()));
        Label(page,"Experimental Darija: fihrIA 0.6B/1.7B each require their matching audio projector and the pinned llama.cpp runtime. They use a separate audio-only Qwen3-ASR adapter, not Whisper. Chunk timestamps are approximate; no token confidence is available. MoulSot remains an evaluation candidate without an enabled Windows adapter. No Darija or multilingual accuracy measurements have been made on your corpus.");
        window.Closing+=(o,e)=>{if(download!=null){e.Cancel=true;status.Text="Cancel the download and wait before closing.";}};window.Show();
    }
    void ShowBenchmarkGuide(){var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"MEETING-ASSISTANT.md");if(File.Exists(path))OpenRecordingPath(path);else AssistantMessage("Benchmark: HarvestQuickTrack.exe --benchmark manifest.json output-folder. The guide documents local references and metrics. No corpus was provided for accuracy validation.");}
}
