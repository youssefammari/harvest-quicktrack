param([string]$Out="$PSScriptRoot\dist")
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$csc="$fx\csc.exe"
$refs=@("/r:$fx\WPF\PresentationFramework.dll","/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\WindowsBase.dll","/r:System.Xaml.dll","/r:System.Net.Http.dll","/r:System.Web.Extensions.dll","/r:System.Security.dll","/r:System.Windows.Forms.dll","/r:System.Drawing.dll","/r:System.IO.Compression.dll")
$files=@("Desktop.cs","Actions.cs","Shell.cs","Windows.cs","Harvest.cs","Sync.cs","Reports.cs","UnderHours.cs","UnderHoursView.cs","ManualDayBatch.cs","UnderManualView.cs","ExcelExport.cs","Calendar.cs","CalendarView.cs","CalendarBatch.cs","BatchView.cs","Descriptions.cs","DescriptionView.cs","InlineWriter.cs")
& $csc /nologo /nowarn:0649 /target:winexe /optimize+ /win32icon:QuickTrack.ico /resource:Widget.xaml /resource:OutlookCalendar.ps1 "/out:$Out\HarvestQuickTrack.exe" @refs @files
if($LASTEXITCODE){throw 'Application build failed'}
if(Test-Path Tests.cs){
 & $csc /nologo /nowarn:0649 /main:Tests /resource:Widget.xaml /resource:OutlookCalendar.ps1 /out:Tests.exe @refs @files Tests.cs BatchTests.cs UnderHoursTests.cs
 if($LASTEXITCODE){throw 'Test build failed'}
 & .\Tests.exe
 if($LASTEXITCODE){throw 'Test failed'}
}
.\package.ps1 -Out $Out


