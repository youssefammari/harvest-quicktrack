param(
 [string]$Out="$PSScriptRoot\dist",
 [string]$Original,
 [string]$OtherEdition,
 [switch]$CheckWindow
)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$Out=(Resolve-Path $Out).Path
$csc="$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$exe=Join-Path $Out 'HarvestQuickTrack.exe'
$msi=Join-Path $Out 'QuickTrackSetup.msi'
if((Get-Item $exe).VersionInfo.FileVersion -ne '1.4.2.0'){throw 'Build QuickTrack 1.4.2 before packaging the updater.'}
$flags=@('/nologo','/optimize+','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/win32icon:QuickTrack.ico',"/resource:$exe,QuickTrack14","/resource:$msi,Setup14")
& $csc @flags /target:winexe "/out:$Out\QuickTrack-Update-1.4.2.exe" Updater.cs
if($LASTEXITCODE){throw 'Updater build failed'}
& $csc @flags /target:exe /main:UpgradeTests /out:UpgradeTests.exe Updater.cs UpgradeTests.cs
if($LASTEXITCODE){throw 'Updater test build failed'}
$testArgs=@($Out)
if($Original){$testArgs+=(Resolve-Path $Original).Path}
if($OtherEdition -and !$Original){throw "OtherEdition requires Original"}
if($OtherEdition){$testArgs+=(Resolve-Path $OtherEdition).Path}
if($CheckWindow){$testArgs+='--window'}
& .\UpgradeTests.exe @testArgs
if($LASTEXITCODE){throw 'Updater tests failed'}

