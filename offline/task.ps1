param([ValidateSet('review','views','slotmix','slots','stepcontrol','stepload','stepcancel','stepcopy','stepcoords','stepnotes','stepdrain','steppending','steppreview','stepreopen','stepexit','stepped','bores','holes','draftonly','mixed','dense','drawing','baseline','com','test','status','remove')]$Action,[ValidatePattern('^[a-f0-9]{32}$')][string]$RunId=([guid]::NewGuid().ToString('N')))
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
. "$PSScriptRoot\TrialState.ps1"
. "$PSScriptRoot\ExitCheck.ps1"
$name='SWOffline-2021-Probe'
$id='{AE316C42-861B-409F-9284-C16D6321A673}'
$addin="HKLM:\SOFTWARE\SolidWorks\Addins\$id"
$cls="HKLM:\Software\Classes\CLSID\$id"
$dll=(Resolve-Path 'bin\Release\net48\SWOfflineProbe.dll').Path
$startup="HKCU:\Software\SolidWorks\AddInsStartup\$id"
$task=Get-ScheduledTask -TaskName $name -ea 0
if($Action -eq 'status'){
    if($task){$task.State}
    if(Test-Path result.json){Get-Content result.json}
    exit
}
if(($task -and $task.State -ne 'Ready') -or (Get-Process SLDWORKS -ea 0)){throw 'Desktop busy'}
if($Action -eq 'remove'){
    if($task){Unregister-ScheduledTask -TaskName $name -Confirm:$false}
    exit
}
if(@(Get-SwMonitorIds).Count){throw 'Performance monitor already present. Preserve evidence and inspect before testing.'}
if((Get-NetRoute -PolicyStore ActiveStore | Where-Object DestinationPrefix -in '0.0.0.0/0','::/0')){throw 'Default route present'}
if(!(Get-Process explorer -ea 0)){throw 'No interactive session'}
if((Test-Path $startup) -or (Test-Path 'Registry::HKEY_CLASSES_ROOT\SWOffline.Probe') -or (Test-Path "Registry::HKEY_CLASSES_ROOT\CLSID\$id") -or (Test-Path $cls) -or (Test-Path $addin)){throw 'Probe registration collision'}
$exe="$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe"
$a=New-ScheduledTaskAction -Execute $exe -Argument ('-NoProfile -NonInteractive -STA -ExecutionPolicy RemoteSigned -File "'+$PSScriptRoot+'\desktop.ps1" -Mode '+$Action+' -RunId '+$runId) -WorkingDirectory $PSScriptRoot
$p=New-ScheduledTaskPrincipal -UserId ([Security.Principal.WindowsIdentity]::GetCurrent().Name) -LogonType Interactive -RunLevel Limited
$s=New-ScheduledTaskSettingsSet -ExecutionTimeLimit (New-TimeSpan -Minutes 15) -MultipleInstances IgnoreNew
Register-ScheduledTask -TaskName $name -Action $a -Principal $p -Settings $s -Force|Out-Null
Save-PreviousTrial
$submitted=$false
$clean=$false
$r=$null
try {
    if($Action -in 'review','views','slotmix','slots','stepload','stepcancel','stepcopy','stepcoords','stepnotes','stepdrain','steppending','steppreview','stepreopen','stepexit','stepped','bores','holes','draftonly','mixed','dense','drawing','test'){
    $regasm="$env:windir\Microsoft.NET\Framework64\v4.0.30319\RegAsm.exe"
    & $regasm $dll /codebase /silent
    if($LASTEXITCODE -or !(Test-Path $cls)){throw 'RegAsm failed'}
    $key=New-Item $addin -Force
    $key.SetValue('',0,[Microsoft.Win32.RegistryValueKind]::DWord)
    $key.SetValue('Title','SWOffline Probe')
    $key.SetValue('Description','Local integration test only')
    $key.Close()
    }
    $submitted=$true
    Start-ScheduledTask -TaskName $name
    $r=Wait-TrialReady $name $runId
    if((Get-ScheduledTaskInfo -TaskName $name).LastTaskResult -ne 0){throw 'Desktop task failed'}
    if($r.eventCheck -ne 'clear' -or $r.mode -ne $Action -or $r.errorReport -ne $false -or $r.remaining -ne 0 -or $r.status -ne 'passed' -or $r.phase -ne 'done' -or !$r.exitOk -or $null -eq $r.exitCode -or $r.exitCode -ne 0){throw 'Desktop probe incomplete'}
} finally {
    try {
    if($submitted -and (Get-ScheduledTask -TaskName $name -ErrorAction Stop).State -ne 'Ready'){
        throw 'Desktop task not confirmed stopped. Registration retained for inspection.'
    }
    if($Action -in 'review','views','slotmix','slots','stepload','stepcancel','stepcopy','stepcoords','stepnotes','stepdrain','steppending','steppreview','stepreopen','stepexit','stepped','bores','holes','draftonly','mixed','dense','drawing','test'){
    if(Test-Path $cls){& $regasm $dll /unregister /silent}
    if(Test-Path $addin){Remove-Item $addin -Recurse -Force}
    if($submitted -and (Test-Path -LiteralPath $startup)){
        # This exact probe key was absent during preflight. Preserve unfamiliar values.
        $k=Get-Item -LiteralPath $startup
        $ownedFlag=$k.SubKeyCount -eq 0 -and $k.ValueCount -eq 1 -and
            $k.GetValue('') -in 0,1 -and $k.GetValueKind('') -eq 'DWord'
        $k.Close()
        if(!$ownedFlag){throw 'Unexpected probe startup data'}
        Remove-Item -LiteralPath $startup -Force
    }
    }
    if((Test-Path $startup) -or (Test-Path $cls) -or (Test-Path $addin) -or (Test-Path 'Registry::HKEY_CLASSES_ROOT\SWOffline.Probe')){throw 'Incomplete probe cleanup'}
    $clean=$true
    } finally {
        if($r){
            $r | Add-Member -NotePropertyName probeCleanup -NotePropertyValue ([bool]$clean)
            $r | ConvertTo-Json -Depth 6
        }
    }
}
