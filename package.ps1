param([string]$Out="$PSScriptRoot\dist")
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$Out=(Resolve-Path $Out).Path
$temp=New-Item -ItemType Directory -Force "$PSScriptRoot\package"
$exe=Get-Item "$Out\HarvestQuickTrack.exe"
Copy-Item $exe.FullName "$temp\QuickApp" -Force
Push-Location $temp
try {
 & makecab.exe /D CompressionType=MSZIP QuickApp payload.cab
 if($LASTEXITCODE){throw 'CAB failed'}
 function Invoke-InstallerMethod($object,$method,[object[]]$values=@()){
    $object.GetType().InvokeMember($method,'InvokeMethod',$null,$object,$values)
 }
 function Set-InstallerProperty($object,$name,[object[]]$values){
    $object.GetType().InvokeMember($name,'SetProperty',$null,$object,$values)
 }
 function Get-InstallerProperty($object,$name,[object[]]$values=@()){
    $object.GetType().InvokeMember($name,'GetProperty',$null,$object,$values)
 }
 $installer=New-Object -ComObject WindowsInstaller.Installer
 $msi="$Out\QuickTrackSetup.msi"
 $db=Invoke-InstallerMethod $installer OpenDatabase @($msi,[int]3)
 foreach($table in ((Get-Content "$PSScriptRoot\tables.txt" -Raw).Trim() -split '\r?\n\r?\n')){
    $lines=$table -split '\r?\n'
    $name=$lines[2].Split('|')[0]
    $body=($lines -join "`r`n").Replace('|',"`t").Replace(':','|').Replace('SIZE',"$($exe.Length)")
    [IO.File]::WriteAllText("$temp\$name.idt",$body+"`r`n",[Text.Encoding]::ASCII)
    Invoke-InstallerMethod $db Import @($temp.FullName,"$name.idt")
 }
 $record=Invoke-InstallerMethod $installer CreateRecord @(2)
 Set-InstallerProperty $record StringData @(1,'payload.cab')
 Invoke-InstallerMethod $record SetStream @(2,"$temp\payload.cab")
 $view=Invoke-InstallerMethod $db OpenView @('INSERT INTO _Streams (Name, Data) VALUES (?, ?)')
 Invoke-InstallerMethod $view Execute @($record)
 Invoke-InstallerMethod $view Close
 $summary=Get-InstallerProperty $db SummaryInformation @(15)
 foreach($pair in @(@(2,'Installation Database'),@(3,'Harvest QuickTrack'),@(4,'QuickTrack'),@(7,'Intel;1033'),@(9,[guid]::NewGuid().ToString('B').ToUpper()),@(14,500),@(15,10),@(18,'QuickTrack build'),@(19,2))){
    Set-InstallerProperty $summary Property $pair
 }
 Invoke-InstallerMethod $summary Persist
 Invoke-InstallerMethod $db Commit
 Write-Output "Built $msi"
} finally {Pop-Location}

