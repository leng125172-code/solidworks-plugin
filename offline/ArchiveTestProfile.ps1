# Only after the dedicated VM completed both installed restart trials.
param(
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-f0-9]{32}$')][string]$SaveRun,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-f0-9]{32}$')][string]$LoadRun,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-f0-9]{64}$')][string]$ExpectedHash
)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
if((Get-Process SLDWORKS,sldProcMon -ea 0) -or (Get-ScheduledTask -TaskName SWOffline-2021-Probe -ea 0)){
    throw 'Desktop is not idle'
}
$r=Get-Content result.json -Raw|ConvertFrom-Json
if($r.mode -ne 'engload' -or $r.runId -ne $LoadRun -or $r.saveRun -ne $SaveRun -or
   $r.status -ne 'passed' -or $r.phase -ne 'done' -or !$r.hostUnload -or $r.exitCode -ne 0 -or
   $r.profileHash -ne $ExpectedHash -or $r.trial.savedDefault -ne 'GB-A4'){
    throw 'Not the matching restart trial'
}
$source="$env:LOCALAPPDATA\SWPlateAssistant\profiles.json"
$dest=Join-Path $PSScriptRoot "$SaveRun.profiles.json"
foreach($path in @($source,(Split-Path $source))){
    if((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unexpected link'}
}
if((Test-Path -LiteralPath "$source.bak") -or (Test-Path -LiteralPath "$source.lock") -or
    (Get-FileHash -LiteralPath $source).Hash -ne $ExpectedHash){throw 'Profile was changed or is in use'}
[IO.File]::Move($source,$dest)
if((Get-FileHash -LiteralPath $dest).Hash -ne $ExpectedHash){throw 'Unexpected archive hash'}
'PASS archived test-created profile'
