param([string]$Out="$PSScriptRoot\dist")
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$csc="$fx\csc.exe"
$refs=@("/r:$fx\WPF\PresentationFramework.dll","/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\WindowsBase.dll","/r:System.Xaml.dll","/r:System.Net.Http.dll","/r:System.Web.Extensions.dll","/r:System.Security.dll","/r:System.Windows.Forms.dll","/r:System.Drawing.dll","/r:System.IO.Compression.dll","/r:System.Management.dll")
$files=@("Desktop.cs","Actions.cs","Shell.cs","Windows.cs","Harvest.cs","Sync.cs","Reports.cs","UnderHours.cs","UnderHoursView.cs","ManualDayBatch.cs","UnderManualView.cs","ExcelExport.cs","Calendar.cs","CalendarView.cs","CalendarBatch.cs","BatchView.cs","Descriptions.cs","DescriptionView.cs","InlineWriter.cs","Recording.cs","CaptureAudio.cs","CaptureVideo.cs","GraphicsCaptureSource.cs","RecordingSession.cs","RecordingView.cs","MeetingData.cs","MeetingModels.cs","MeetingSpeech.cs","MeetingIntelligence.cs","MeetingPipeline.cs","MeetingExport.cs","MeetingView.cs","RecorderTools.cs","RecorderViewTools.cs","MeetingBenchmark.cs","SimpleMeetingView.cs","MeetingTuning.cs","MeetingReportRequests.cs","MeetingSpeechBatch.cs")
& $csc /nologo /nowarn:0649 /platform:x64 /target:winexe /optimize+ /win32icon:QuickTrack.ico /resource:Widget.xaml /resource:OutlookCalendar.ps1 "/out:$Out\HarvestQuickTrack.exe" @refs @files
if($LASTEXITCODE){throw 'Application build failed'}
if(Test-Path Tests.cs){
 & $csc /nologo /nowarn:0649 /platform:x64 /main:Tests /resource:Widget.xaml /resource:OutlookCalendar.ps1 /out:Tests.exe @refs @files Tests.cs BatchTests.cs UnderHoursTests.cs RecordingTests.cs MeetingTests.cs
 if($LASTEXITCODE){throw 'Test build failed'}
 & .\Tests.exe
 if($LASTEXITCODE){throw 'Test failed'}
}
if(Test-Path tools\ffmpeg\ffmpeg.exe){
 Copy-Item tools\ffmpeg\ffmpeg.exe $Out -Force
 Copy-Item tools\ffmpeg\ffprobe.exe $Out -Force
 Copy-Item tools\ffmpeg\LICENSE "$Out\FFMPEG-LICENSE.txt" -Force
 Copy-Item RECORDING.md,THIRD-PARTY.md $Out -Force
 Copy-Item MEETING-ASSISTANT.md,MEETING-VALIDATION.md,START-HERE.txt,Launch-QuickTrack.cmd $Out -Force
 Copy-Item benchmarks $Out -Recurse -Force
}
.\package.ps1 -Out $Out


