# Collect a terminal installed-product trial after losing the SSH controller.
# Never submit, resume, stop or unregister a desktop task from this reader.
param(
    [Parameter(Mandatory=$true)][ValidateSet('engmenu','engcoordgap','engrepeat','engtitlesave','engtitleload','engbundle','engholes','engtemplate','engclose','engxspace','engspace','engmissingdim','engblock','engreview','engstepped','engpanel','engpartpanel','engslots')][string]$Mode,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-f0-9]{32}$')][string]$RunId
)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
. "$PSScriptRoot\TrialState.ps1"
$name='SWOffline-2021-Probe'
$prior=Get-Content result.json -Raw|ConvertFrom-Json
if($prior.runId -ne $RunId -or $prior.mode -ne $Mode){throw 'Run identity changed'}
$r=Wait-TrialReady $name $RunId
if((Get-ScheduledTaskInfo -TaskName $name).LastTaskResult -ne 0 -or $r.mode -ne $Mode -or
   $r.status -ne 'passed' -or $r.trial.stage -ne 'passed' -or $r.commandIds -ne $r.trial.commandIds -or
   $r.eventCheck -ne 'clear' -or $r.errorReport -ne $false -or !$r.exitOk -or $r.exitCode -ne 0 -or
   $r.remaining -ne 0 -or !$r.loaded -or !$r.unloaded -or (Get-Process SLDWORKS,sldProcMon -ea 0)){
    throw 'Desktop checks incomplete'
}
$root=Join-Path $env:ProgramW6432 'SWPlateAssistant'
if($r.engineerHash -ne (Get-FileHash (Join-Path $root 'SWPlateAssistant.dll')).Hash -or
   $r.engineerHash -ne (Get-FileHash 'bin\Engineer\net48\SWPlateAssistant.dll').Hash -or
   $r.probeHash -ne (Get-FileHash 'bin\Release\net48\SWOfflineProbe.dll').Hash -or
   (Get-FileHash (Join-Path $root 'templates.json')).Hash -ne (Get-FileHash 'engineer-defaults.json').Hash -or
   (Test-Path "$env:LOCALAPPDATA\SWPlateAssistant\profiles.json")){throw 'Installation or profile changed'}
$id='{AE316C42-861B-409F-9284-C16D6321A673}'
foreach($path in @("HKCU:\Software\SolidWorks\AddInsStartup\$id","HKLM:\Software\Classes\CLSID\$id",
        "HKLM:\SOFTWARE\SolidWorks\Addins\$id",'Registry::HKEY_CLASSES_ROOT\SWOffline.Probe',
        "Registry::HKEY_CLASSES_ROOT\CLSID\$id")){
    if(Test-Path -LiteralPath $path){throw 'Test add-in registration present'}
}
$r | Add-Member -NotePropertyName probeCleanup -NotePropertyValue $true
$r | Add-Member -NotePropertyName recoveredController -NotePropertyValue $true
$r | ConvertTo-Json -Depth 6
