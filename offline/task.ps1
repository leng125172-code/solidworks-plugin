param([ValidateSet('engmenu','engcoordgap','engrepeat','engtitlesave','engtitleload','engbundle','engholes','engassembly','engbm02conflict','engbm02conflictdrawing','engbm02part','engbm02suppressedpart','engbm02suppresseddrawing','engbm02lhpart','engbm02lhdrawing','engbm02finepart','engbm02finedrawing','engbm02depthpart','engbm02depthdrawing','engbm02thinpart','engbm02thindrawing','engbm02compoundpart','engbm02compounddrawing','engbm02pdferrordrawing','engbm02tappart','engbm02drawing','engbm02tapdrawing','engarcslotpart','engarcslotdrawing','engnotchpart','engnotchdrawing','engr3frontpart','engr3frontdrawing','engr3rearpart','engr3reardrawing','engeqbevelpart','engeqbeveldrawing','engdifbevelpart','engdifbeveldrawing','engouterroundpart','engouterrounddrawing','enginnerroundpart','enginnerrounddrawing','engangleypart','engangleydrawing','enganglezpart','enganglezdrawing','engraisedsteppart','engraisedstepdrawing','engraisedribpart','engraisedribdrawing','engraisedbosspart','engraisedbossdrawing','engdeepchannelpart','engdeepchanneldrawing','engcrosschannelpart','engcrosschanneldrawing','engh07part','engh07drawing','engh08part','engh08drawing','engh12part','engh12drawing','engh13part','engh13drawing','engh13change','engtemplate','engclose','engxspace','engspace','engmissingdim','engblock','engreview','engstepped','engpanel','engpartpanel','engslots','engsave','engload','review','titleblock','titlesave','titleload','fontprobe','a4auto','a4part','profilesave','profileload','precision','largepart','frompart','views','panel','window','partpanel','partwindow','partslots','missingdim','slotguard','closeslot','tripleslot','parallelslot','offsetslot','dualslot','slotmix','slots','stepcontrol','stepload','stepcancel','stepcopy','stepcoords','stepnotes','stepdrain','steppending','steppreview','stepreopen','stepexit','stepped','bores','h13','holes','coordgap','teeslot','partteeslot','dovetail','partdovetail','deepchannel','partdeepchannel','crosschannel','partcrosschannel','layered','partlayered','layeredpair','partlayeredpair','draftonly','mixed','dense','drawing','baseline','sysclose','syscom','systest','com','test','status','remove')]$Action,[ValidatePattern('^[a-f0-9]{32}$')][string]$RunId=([guid]::NewGuid().ToString('N')),[switch]$DedicatedDesktop,[ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$H13ProfileHash)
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
$installedArcSlot=$Action -in 'engarcslotpart','engarcslotdrawing'
$installedNotch=$Action -in 'engnotchpart','engnotchdrawing'
$r3Front=$Action -in 'engr3frontpart','engr3frontdrawing'
$r3Rear=$Action -in 'engr3rearpart','engr3reardrawing'
$installedR3=$r3Front -or $r3Rear
$installedFinish=$Action -cmatch '^eng(eqbevel|difbevel|outerround|innerround|angley|anglez|raisedstep|raisedrib|raisedboss|deepchannel|crosschannel)(part|drawing)\z'
if($installedFinish){$singleId=$Matches[1]}
$installedSingle=$Action -in 'engh07part','engh07drawing','engh08part','engh08drawing','engh12part','engh12drawing'
$installedBM02=$Action -in 'engbm02part','engbm02suppressedpart','engbm02suppresseddrawing','engbm02lhpart','engbm02lhdrawing','engbm02finepart','engbm02finedrawing','engbm02depthpart','engbm02depthdrawing','engbm02thinpart','engbm02thindrawing','engbm02compoundpart','engbm02compounddrawing','engbm02pdferrordrawing','engbm02tappart','engbm02drawing','engbm02tapdrawing'
$bm02Conflict=$Action -in 'engbm02conflict','engbm02conflictdrawing'
$defaultPlate=$installedSingle -or $installedBM02 -or $installedArcSlot -or $installedNotch -or $installedR3 -or $installedFinish
if($installedArcSlot){$singleId='arcslot'}
if($installedNotch){$singleId='notch'}
if($r3Front){$singleId='r3front'}
if($r3Rear){$singleId='r3rear'}
if($installedBM02){$singleId='bm02'}
if($installedSingle){$singleId=$Action.Substring(3,3)}
$installedH13=$Action -in 'engh13part','engh13drawing','engh13change'
$engineer=$Action -in 'engmenu','engcoordgap','engrepeat','engtitlesave','engtitleload','engbundle','engholes','engassembly','engbm02conflict','engbm02conflictdrawing','engbm02part','engbm02suppressedpart','engbm02suppresseddrawing','engbm02lhpart','engbm02lhdrawing','engbm02finepart','engbm02finedrawing','engbm02depthpart','engbm02depthdrawing','engbm02thinpart','engbm02thindrawing','engbm02compoundpart','engbm02compounddrawing','engbm02pdferrordrawing','engbm02tappart','engbm02drawing','engbm02tapdrawing','engarcslotpart','engarcslotdrawing','engnotchpart','engnotchdrawing','engr3frontpart','engr3frontdrawing','engr3rearpart','engr3reardrawing','engeqbevelpart','engeqbeveldrawing','engdifbevelpart','engdifbeveldrawing','engouterroundpart','engouterrounddrawing','enginnerroundpart','enginnerrounddrawing','engangleypart','engangleydrawing','enganglezpart','enganglezdrawing','engraisedsteppart','engraisedstepdrawing','engraisedribpart','engraisedribdrawing','engraisedbosspart','engraisedbossdrawing','engdeepchannelpart','engdeepchanneldrawing','engcrosschannelpart','engcrosschanneldrawing','engh07part','engh07drawing','engh08part','engh08drawing','engh12part','engh12drawing','engh13part','engh13drawing','engh13change','engtemplate','engclose','engxspace','engspace','engmissingdim','engblock','engreview','engstepped','engpanel','engpartpanel','engslots','engsave','engload'
$productExit=$Action -in 'engsave','engload'
$productSettings="$env:LOCALAPPDATA\SWPlateAssistant\profiles.json"
if($Action -eq 'engh13change' -and !$DedicatedDesktop){throw 'H13 model change requires the dedicated desktop'}
if(($defaultPlate -or $bm02Conflict -or $Action -eq 'engassembly') -and !$DedicatedDesktop){throw 'Installed plate tests require the dedicated desktop'}
if($H13ProfileHash -and !$installedH13){throw 'Invalid profile pin mode'}
if($installedH13){
    . "$PSScriptRoot\Templates.ps1"
    $seed=Join-Path $env:ProgramW6432 'SWPlateAssistant\templates.json'
    $selection=Get-H13TemplateIdentity $seed $H13ProfileHash
}
if($engineer){
    $productRoot=Join-Path $env:ProgramW6432 'SWPlateAssistant'
    $productHash=(Get-FileHash (Join-Path $productRoot 'SWPlateAssistant.dll')).Hash
    $templateHash=(Get-FileHash (Join-Path $productRoot 'templates.json')).Hash
    if($productHash -ne (Get-FileHash 'bin\Engineer\net48\SWPlateAssistant.dll').Hash -or
        $templateHash -ne (Get-FileHash 'engineer-defaults.json').Hash -or
        (!$H13ProfileHash -and $Action -ne 'engload' -and (Test-Path -LiteralPath $productSettings))){throw 'Require clean installed candidate and no user profiles'}
}
$exe="$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe"
$extra=''
if($Action -eq 'engload'){
    $prev=Get-Content -LiteralPath result.json -Raw|ConvertFrom-Json
    if($prev.mode -ne 'engsave' -or $prev.runId -notmatch '^[a-f0-9]{32}$' -or
       $prev.phase -ne 'done' -or $prev.status -ne 'passed' -or !$prev.hostUnload -or
       $prev.trial.settings -ne 'saved' -or $prev.trial.savedDefault -ne 'GB-A4' -or
       $prev.probeHash -ne (Get-FileHash $dll).Hash -or $prev.engineerHash -ne $productHash -or
       $prev.profileHash -ne (Get-FileHash -LiteralPath $productSettings).Hash -or
       !$prev.exitOk -or $prev.remaining -ne 0 -or $prev.exitCode -ne 0 -or $prev.eventCheck -ne 'clear'){
        throw 'Require matching installed save session'
    }
    $extra=' -SavedId '+$prev.runId+' -SavedHash '+$prev.profileHash
}
if($Action -in 'engtitleload','titleload','profileload'){
    $expected=if($Action -eq 'engtitleload'){'engtitlesave'}elseif($Action -eq 'titleload'){'titlesave'}else{'profilesave'}
    $prev=Get-Content -LiteralPath result.json -Raw|ConvertFrom-Json
    if(($engineer -and ($prev.engineerHash -ne $productHash -or $prev.trial.persisted -ne 'testPartOnly')) -or $prev.mode -ne $expected -or $prev.status -ne 'passed' -or $prev.phase -ne 'done' -or
       $prev.profileId -notmatch '^[a-f0-9]{32}$' -or $prev.profileHash -notmatch '^[a-f0-9]{64}$' -or
       $prev.probeHash -ne (Get-FileHash -LiteralPath $dll).Hash -or !$prev.exitOk -or !$prev.unloaded -or
       $prev.remaining -ne 0 -or $prev.exitCode -ne 0 -or $prev.eventCheck -ne 'clear'){
        throw 'Require matching successful save session immediately before load'
    }
    $extra=' -SavedId '+$prev.profileId+' -SavedHash '+$prev.profileHash
}
if($H13ProfileHash){$extra+=' -H13ProfileHash '+$H13ProfileHash}
if($DedicatedDesktop){$extra+=" -DedicatedDesktop"}
$a=New-ScheduledTaskAction -Execute $exe -Argument ('-NoProfile -NonInteractive -STA -ExecutionPolicy RemoteSigned -File "'+$PSScriptRoot+'\desktop.ps1" -Mode '+$Action+' -RunId '+$runId+$extra) -WorkingDirectory $PSScriptRoot
$p=New-ScheduledTaskPrincipal -UserId ([Security.Principal.WindowsIdentity]::GetCurrent().Name) -LogonType Interactive -RunLevel Limited
# The supplement repeats the installed command and reopens the saved pair.
# R178 used almost 15 minutes before draining the application. Leave room for
# that work and for the normal exit observer. Never extend CAD exit timeouts.
$minutes=if($installedFinish -or $Action -in 'engnotchdrawing','engr3frontdrawing','engr3reardrawing'){25}else{15}
$s=New-ScheduledTaskSettingsSet -ExecutionTimeLimit (New-TimeSpan -Minutes $minutes) -MultipleInstances IgnoreNew
Register-ScheduledTask -TaskName $name -Action $a -Principal $p -Settings $s -Force|Out-Null
Save-PreviousTrial
$submitted=$false
$attempted=$false
$request=$null
$ack=$null
$clean=$false
$r=$null
try {
    $submitted=$true
    Start-ScheduledTask -TaskName $name
    if($Action -in 'review','titleblock','titlesave','titleload','fontprobe','a4auto','a4part','profilesave','profileload','precision','largepart','frompart','views','panel','window','partpanel','partwindow','partslots','missingdim','slotguard','closeslot','tripleslot','parallelslot','offsetslot','dualslot','slotmix','slots','stepload','stepcancel','stepcopy','stepcoords','stepnotes','stepdrain','steppending','steppreview','stepreopen','stepexit','stepped','bores','h13','holes','coordgap','teeslot','partteeslot','dovetail','partdovetail','deepchannel','partdeepchannel','crosschannel','partcrosschannel','layered','partlayered','layeredpair','partlayeredpair','draftonly','mixed','dense','drawing','test','systest'){
        # Do not expose the probe to the SOLIDWORKS startup scanner.
        $request=Join-Path $PSScriptRoot "$runId.request"
        $ack=Join-Path $PSScriptRoot "$runId.ready"
        $deadline=[datetime]::UtcNow.AddMinutes(5)
        do {
            if(Test-Path -LiteralPath $request){
                $state=Get-Content -LiteralPath result.json -Raw | ConvertFrom-Json
                if($state.runId -ne $runId -or $state.mode -ne $Action -or $state.phase -ne 'register' -or
                   !$state.frameReady -or $state.beforeRegister -ne 0 -or $state.revision -ne '29.5.1' -or
                   (Get-Process -Id $state.process).Name -ne 'SLDWORKS'){throw 'Registration request mismatch'}
                if((Get-FileHash $dll).Hash -ne $state.probeHash -or (Test-Path $cls) -or (Test-Path $addin) -or (Test-Path $startup)){throw 'Registration preflight changed'}
                $attempted=$true
                $regasm="$env:windir\Microsoft.NET\Framework64\v4.0.30319\RegAsm.exe"
                & $regasm $dll /codebase /silent
                if($LASTEXITCODE -or !(Test-Path $cls)){throw 'RegAsm failed'}
                $key=New-Item $addin -Force
                $key.SetValue('',0,[Microsoft.Win32.RegistryValueKind]::DWord)
                $key.SetValue('Title','SWOffline Probe')
                $key.SetValue('Description','Local integration test only')
                $key.Close()
                [IO.File]::WriteAllText($ack,$runId)
                break
            }
            if((Get-ScheduledTask -TaskName $name -ErrorAction Stop).State -eq 'Ready'){break}
            Start-Sleep 1
        } while([datetime]::UtcNow -lt $deadline)
    }
    $r=Wait-TrialReady $name $runId -TimeoutSeconds ($minutes*60+30)
    if($Action -eq 'engbm02pdferrordrawing'){
        if($r.trial.bm02FailureClosed -ceq '3'){throw 'Negative fixture: PDF export failed. Validate the exit receipt separately.'}
        throw 'Negative fixture: missing confirmed PDF failure cleanup. Inspect retained receipt.'
    }
    if($engineer -and ($r.engineerHash -ne $productHash -or !$r.loaded -or (!$productExit -and !$r.unloaded) -or
        $r.trial.commandIds -ne $r.commandIds -or $r.trial.stage -ne 'passed' -or
        (!$productExit -and !$H13ProfileHash -and (Test-Path -LiteralPath $productSettings)))){throw 'Installed candidate checks failed'}
    if($installedH13){
        $after=Get-H13TemplateIdentity $seed $H13ProfileHash
        foreach($key in 'source','config','drawing','format'){
            if($selection.$key -cne $after.$key -or $selection.$key -cne $r.h13Template.$key){
                throw 'H13 active template mismatch'
            }
        }
    }
    if($bm02Conflict -and ($r.bm02ConflictVerified -ne $true -or $r.moduleBeforeLoad -ne $false -or
        $r.inputPolicy -cne 'dedicated-win10')){throw 'Installed BM-02 conflict checks failed'}
    if($defaultPlate -and ($r.($singleId+'FilesVerified') -ne $true -or $r.moduleBeforeLoad -ne $false -or
        $r.inputPolicy -cne 'dedicated-win10')){throw 'Installed H07 checks failed'}
    if(($installedH13 -or $defaultPlate -or $bm02Conflict -or $Action -eq 'engassembly') -and ($attempted -or ($installedH13 -and $r.h13FilesVerified -ne $true) -or
        $r.templateHash -ne $templateHash -or $templateHash -ne (Get-FileHash (Join-Path $productRoot 'templates.json')).Hash -or
        $r.preloaded -ne $false -or $r.loadCode -ne 0 -or !$r.installModule -or !$r.commandIds -or
        $r.closeMethod -ne 'WM_CLOSE' -or $r.unloadCode -ne 0 -or $r.probeHash -eq $productHash)){
        throw 'Installed delivery checks failed'
    }
    if($productExit -and (!$r.hostUnload -or $r.commandsAtClose -ne $r.commandIds -or
        $r.profileHash -ne (Get-FileHash -LiteralPath $productSettings).Hash)){throw 'Host exit or saved profile mismatch'}
    if((Get-ScheduledTaskInfo -TaskName $name).LastTaskResult -ne 0){throw 'Desktop task failed'}
    if($r.eventCheck -ne 'clear' -or $r.mode -ne $Action -or $r.errorReport -ne $false -or $r.remaining -ne 0 -or $r.status -ne 'passed' -or $r.phase -ne 'done' -or !$r.exitOk -or $null -eq $r.exitCode -or $r.exitCode -ne 0){throw 'Desktop probe incomplete'}
} finally {
    try {
    if($submitted -and (Get-ScheduledTask -TaskName $name -ErrorAction Stop).State -ne 'Ready'){
        throw 'Desktop task not confirmed stopped. Registration retained for inspection.'
    }
    foreach($marker in @($request,$ack)){
        if($marker -and (Test-Path -LiteralPath $marker)){Remove-Item -LiteralPath $marker}
    }
    if($attempted){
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
            ConvertTo-TrialWireJson ($r | ConvertTo-Json -Depth 6)
        }
    }
}
