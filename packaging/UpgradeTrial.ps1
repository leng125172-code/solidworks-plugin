# Isolated Win10 test only. Run beside fresh, locally verified current.zip and previous.zip.
param(
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-fA-F0-9]{64}$')][string]$CurrentHash,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-fA-F0-9]{64}$')][string]$PreviousHash,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-f0-9]{32}$')][string]$StepRun,
    [ValidatePattern('^[a-fA-F0-9]{64}$')][string]$PinnedH13Hash
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$base="$env:LOCALAPPDATA\SWOffline"
$install="$env:ProgramW6432\SWPlateAssistant"
$settings="$env:LOCALAPPDATA\SWPlateAssistant\profiles.json"
$startup='HKCU:\Software\SolidWorks\AddInsStartup\{25C8141D-AD69-41CC-B29D-480806C6CB36}'
function Assert-Quiet {
    if((Get-Process SLDWORKS,sldProcMon -ea 0) -or (Get-ScheduledTask -TaskName SWOffline-2021-Probe -ea 0)){
        throw 'Active desktop test or CAD'
    }
    if(@(Get-NetRoute -ErrorAction Stop | Where-Object DestinationPrefix -in '0.0.0.0/0','::/0').Count){
        throw 'Unexpected default route'
    }
}
function Assert-Plain([string]$Path) {
    if((Get-Item -LiteralPath $Path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unexpected link'}
}
function Digest([string]$Path) {
    Assert-Plain $Path
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
}
function Invoke-Package([string]$Version,[string]$Action) {
    Assert-Quiet
    $receipt=@(& "$PSScriptRoot\$Version\Setup.ps1" $Action)
    if($receipt -notcontains "PASS $Action"){throw 'Missing setup receipt'}
    "PASS $Version $Action"
}
Assert-Quiet
$r=Get-Content "$base\result.json" -Raw | ConvertFrom-Json
if($r.runId -ne $StepRun -or $r.phase -ne 'done' -or $r.exitCode -ne 0 -or
   $r.eventCheck -ne 'clear'){throw 'Previous desktop session not complete'}
if($PinnedH13Hash){
    # Only the clean exit of the last session matters for upgrade safety.
    # A retired menu run is never evidence of a successful H13 delivery.
    # task.ps1 attaches probeCleanup to stdout after result.json is finalized.
    # Verify the actual probe registrations again at the time of upgrade.
    $probeId='{AE316C42-861B-409F-9284-C16D6321A673}'
    foreach($key in @("HKLM:\SOFTWARE\SolidWorks\Addins\$probeId","HKLM:\Software\Classes\CLSID\$probeId",
                      "HKCU:\Software\SolidWorks\AddInsStartup\$probeId",'Registry::HKEY_CLASSES_ROOT\SWOffline.Probe')){
        if(Test-Path -LiteralPath $key){throw 'Unexpected probe registration'}
    }
    if($r.mode -eq 'engh13change' -and (
       $r.status -ne 'passed' -or $r.trial.stage -ne 'passed' -or $r.h13FilesVerified -ne $true -or
       $r.trial.h13Source -ne 'unchanged' -or $r.trial.h13Stale -ne 'review-H20' -or
       $r.beforeUnload -ne 0 -or $r.unloadCode -ne 0)){
        throw 'Unverified H13 model-change trial'
    }
    if($r.mode -notin 'h13part','engh13part','engh13drawing','engh13change' -or $r.revision -ne '29.5.1' -or
       $r.closed -ne $true -or $r.exitOk -ne $true -or $r.errorReport -ne $false -or
       $r.remaining -ne 0 -or @($r.monitorPids).Count -or @($r.remainingPids).Count -or
       $r.beforeClose -ne 0 -or $r.trial.partHash -ne $PinnedH13Hash){throw 'Unverified H13 desktop exit'}
    $pin=Get-Content -LiteralPath "$base\fixtures\H13.source"
    if($pin.Count -ne 2 -or $pin[0] -cnotmatch '^[a-f0-9]{32}$' -or $pin[1] -ne $PinnedH13Hash){
        throw 'Unexpected H13 fixture'
    }
    $fixture=Join-Path "$base\fixtures" $pin[0]
    Assert-Plain $fixture
    if((Digest "$fixture\demo.SLDPRT") -ne $PinnedH13Hash){throw 'Source changed'}
}else{
    if($r.mode -ne 'bores' -or $r.status -ne 'passed' -or $r.trial.fixtureId -notmatch '^[a-f0-9]{32}$'){
        throw 'Expected a completed seven-hole trial'
    }
    Assert-Plain (Join-Path "$base\fixtures" $r.trial.fixtureId)
}
Assert-Plain (Split-Path $settings)
foreach($item in @($settings,"$settings.bak","$settings.lock")){
    if(Test-Path -LiteralPath $item){throw 'Personal settings present'}
}
function Read-Startup {
    if(!(Test-Path -LiteralPath $startup)){return -1}
    $key=Get-Item -LiteralPath $startup
    try {
        if($key.ValueCount -ne 1 -or $key.SubKeyCount -ne 0 -or
           $key.GetValueNames() -notcontains '' -or $key.GetValueKind('') -ne 'DWord' -or
           $key.GetValue('') -notin 0,1){throw 'Unexpected startup preference'}
        return $key.GetValue('')
    } finally { $key.Close() }
}
function Restore-Startup {
    if($saved -ne -1 -and !(Test-Path -LiteralPath $startup)){
        $key=New-Item -Path $startup
        $key.Close()
        $write=[Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($startup.Substring(6),$true)
        try { $write.SetValue('',[int]$saved,[Microsoft.Win32.RegistryValueKind]::DWord) }
        finally { $write.Close() }
    }
    if((Read-Startup) -ne $saved){throw 'Startup preference changed'}
    "PASS startup preserved $saved"
}
$saved=Read-Startup
"Startup before upgrade $saved"
if(@(Get-ChildItem -LiteralPath $install -Force).Count -ne 5){throw 'Unexpected installation content'}
foreach($version in 'current','previous'){
    $zip="$PSScriptRoot\$version.zip"
    $hash=if($version -eq 'current'){$CurrentHash}else{$PreviousHash}
    if((Digest $zip) -ne $hash -or (Test-Path "$PSScriptRoot\$version")){throw 'Archive mismatch or reused folder'}
    Expand-Archive -LiteralPath $zip -DestinationPath "$PSScriptRoot\$version"
}
Invoke-Package previous Verify
if((Read-Startup) -ne $saved){throw 'Startup changed before uninstall'}
try {
    Invoke-Package previous Uninstall
    Invoke-Package current Check
    Invoke-Package current Install
    Invoke-Package current Verify
} catch {
    if(!(Test-Path -LiteralPath $install)){
        Invoke-Package previous Install
        Invoke-Package previous Verify
    }
    throw
} finally {
    Restore-Startup
}
