param([ValidateSet('engmenu','engcoordgap','engrepeat','engtitlesave','engtitleload','engbundle','engholes','engassembly','engbm02conflict','engbm02conflictdrawing','engbm02part','engbm02suppressedpart','engbm02suppresseddrawing','engbm02lhpart','engbm02lhdrawing','engbm02finepart','engbm02finedrawing','engbm02depthpart','engbm02depthdrawing','engbm02thinpart','engbm02thindrawing','engbm02compoundpart','engbm02compounddrawing','engbm02pdferrordrawing','engbm02tappart','engbm02drawing','engbm02tapdrawing','engarcslotpart','engarcslotdrawing','engnotchpart','engnotchdrawing','engr3frontpart','engr3frontdrawing','engr3rearpart','engr3reardrawing','engeqbevelpart','engeqbeveldrawing','engdifbevelpart','engdifbeveldrawing','engouterroundpart','engouterrounddrawing','enginnerroundpart','enginnerrounddrawing','engangleypart','engangleydrawing','enganglezpart','enganglezdrawing','engraisedsteppart','engraisedstepdrawing','engraisedribpart','engraisedribdrawing','engraisedbosspart','engraisedbossdrawing','engdeepchannelpart','engdeepchanneldrawing','engcrosschannelpart','engcrosschanneldrawing','engh07part','engh07drawing','engh08part','engh08drawing','engh12part','engh12drawing','engh13part','engh13drawing','engh13change','engtemplate','engclose','engxspace','engspace','engmissingdim','engblock','engreview','engstepped','engpanel','engpartpanel','engslots','engsave','engload','review','titleblock','titlesave','titleload','fontprobe','a4auto','a4part','profilesave','profileload','precision','largepart','frompart','views','panel','window','partpanel','partwindow','partslots','missingdim','slotguard','closeslot','tripleslot','parallelslot','offsetslot','dualslot','slotmix','slots','stepcontrol','stepload','stepcancel','stepcopy','stepcoords','stepnotes','stepdrain','steppending','steppreview','stepreopen','stepexit','stepped','bores','h13','holes','coordgap','teeslot','partteeslot','dovetail','partdovetail','deepchannel','partdeepchannel','crosschannel','partcrosschannel','layered','partlayered','layeredpair','partlayeredpair','draftonly','mixed','dense','drawing','baseline','sysclose','syscom','systest','com','test')]$Mode='test',[ValidatePattern('^[a-f0-9]{32}$')][string]$RunId=([guid]::NewGuid().ToString('N')),[ValidatePattern('^[a-f0-9]{32}$')][string]$SavedId,[ValidatePattern('^[a-f0-9]{64}$')][string]$SavedHash,[switch]$DedicatedDesktop,[ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$H13ProfileHash)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
. "$PSScriptRoot\ExitCheck.ps1"
. "$PSScriptRoot\TrialState.ps1"
$dll=(Resolve-Path 'bin\Release\net48\SWOfflineProbe.dll').Path
$session=(Get-Process -Id $PID).SessionId
$r=[ordered]@{runId=$RunId;status='running';session=$session;phase='preflight';loaded=$false;unloaded=$false;closed=$false}
function Save-State($phase){
    $r.phase=$phase
    Publish-TrialState ($r|ConvertTo-Json -Depth 6)
}
$owned=$false
$r.mode=$Mode
$control=$Mode -in 'baseline','sysclose'
$systemClose=$Mode -in 'sysclose','syscom','systest','a4auto','bores','h13'
$guardClose=$control -or $systemClose
$watchInput=$guardClose -and !$DedicatedDesktop
if($guardClose -and $DedicatedDesktop){$r.inputPolicy='dedicated-win10'}
function Assert-QuietTrial {
    if($watchInput -and [ExitMonitor]::LastInput() -ne $inputAtLaunch){
        $r.inputChanged=$true
        $r.exitRequested=$false
        if(!$r.failedAt){$r.failedAt='desktopInput'}
        throw 'Interaction during diagnostic run'
    }
}
function Read-H13ChangePin {
    $root=Get-Item -LiteralPath "$PSScriptRoot\fixtures"
    if(!$root.PSIsContainer -or ($root.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Invalid fixtures folder'}
    $pin=Get-Item -LiteralPath (Join-Path $root.FullName 'H13.change')
    if($pin.PSIsContainer -or ($pin.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $pin.Length -gt 300){
        throw 'Invalid H13 model change pin'
    }
    $values=[IO.File]::ReadAllLines($pin.FullName,[Text.Encoding]::ASCII)
    if($values.Length -ne 5 -or $values[0] -cnotmatch '^[a-f0-9]{32}\z' -or ($values[1..4] -cnotmatch '^[a-f0-9]{64}\z')){
        throw 'Malformed H13 model change pin'
    }
    return ($values -join "`n")
}
$installedArcSlot=$Mode -in 'engarcslotpart','engarcslotdrawing'
$installedNotch=$Mode -in 'engnotchpart','engnotchdrawing'
$r3Front=$Mode -in 'engr3frontpart','engr3frontdrawing'
$r3Rear=$Mode -in 'engr3rearpart','engr3reardrawing'
$installedR3=$r3Front -or $r3Rear
$installedFinish=$Mode -cmatch '^eng(eqbevel|difbevel|outerround|innerround|angley|anglez|raisedstep|raisedrib|raisedboss|deepchannel|crosschannel)(part|drawing)\z'
if($installedFinish){$singleId=$Matches[1]}
$installedSingle=$Mode -in 'engh07part','engh07drawing','engh08part','engh08drawing','engh12part','engh12drawing'
$installedBM02=$Mode -in 'engbm02part','engbm02suppressedpart','engbm02suppresseddrawing','engbm02lhpart','engbm02lhdrawing','engbm02finepart','engbm02finedrawing','engbm02depthpart','engbm02depthdrawing','engbm02thinpart','engbm02thindrawing','engbm02compoundpart','engbm02compounddrawing','engbm02pdferrordrawing','engbm02tappart','engbm02drawing','engbm02tapdrawing'
$bm02Conflict=$Mode -in 'engbm02conflict','engbm02conflictdrawing'
$defaultPlate=$installedSingle -or $installedBM02 -or $installedArcSlot -or $installedNotch -or $installedR3 -or $installedFinish
if($installedArcSlot){$singleId='arcslot'}
if($installedNotch){$singleId='notch'}
if($r3Front){$singleId='r3front'}
if($r3Rear){$singleId='r3rear'}
if($installedBM02){$singleId='bm02'}
if($installedSingle){$singleId=$Mode.Substring(3,3)}
$installedH13=$Mode -in 'engh13part','engh13drawing','engh13change'
$engineer=$Mode -in 'engmenu','engcoordgap','engrepeat','engtitlesave','engtitleload','engbundle','engholes','engassembly','engbm02conflict','engbm02conflictdrawing','engbm02part','engbm02suppressedpart','engbm02suppresseddrawing','engbm02lhpart','engbm02lhdrawing','engbm02finepart','engbm02finedrawing','engbm02depthpart','engbm02depthdrawing','engbm02thinpart','engbm02thindrawing','engbm02compoundpart','engbm02compounddrawing','engbm02pdferrordrawing','engbm02tappart','engbm02drawing','engbm02tapdrawing','engarcslotpart','engarcslotdrawing','engnotchpart','engnotchdrawing','engr3frontpart','engr3frontdrawing','engr3rearpart','engr3reardrawing','engeqbevelpart','engeqbeveldrawing','engdifbevelpart','engdifbeveldrawing','engouterroundpart','engouterrounddrawing','enginnerroundpart','enginnerrounddrawing','engangleypart','engangleydrawing','enganglezpart','enganglezdrawing','engraisedsteppart','engraisedstepdrawing','engraisedribpart','engraisedribdrawing','engraisedbosspart','engraisedbossdrawing','engdeepchannelpart','engdeepchanneldrawing','engcrosschannelpart','engcrosschanneldrawing','engh07part','engh07drawing','engh08part','engh08drawing','engh12part','engh12drawing','engh13part','engh13drawing','engh13change','engtemplate','engclose','engxspace','engspace','engmissingdim','engblock','engreview','engstepped','engpanel','engpartpanel','engslots','engsave','engload'
$r.probeHash=(Get-FileHash -Algorithm SHA256 -LiteralPath $dll).Hash
$r.startedAt=[DateTimeOffset]::Now.ToString('o')
. "$PSScriptRoot\ExitMonitor.ps1"
[ExitMonitor]::Start()
function Assert-H07Defaults {
    $dir=Join-Path $env:LOCALAPPDATA 'SWPlateAssistant'
    if((Test-Path -LiteralPath $dir) -and
       ((Get-Item -Force -LiteralPath $dir).Attributes -band [IO.FileAttributes]::ReparsePoint)){
        throw 'Redirected profile directory'
    }
    $file=Join-Path $dir 'profiles.json'
    if((Test-Path -LiteralPath $file) -or (Test-Path -LiteralPath "$file.bak") -or
       (Test-Path -LiteralPath "$file.lock")){throw 'H07 requires factory defaults'}
}
try {
    if($defaultPlate -or $bm02Conflict -or $Mode -eq 'engassembly'){
        if(!$DedicatedDesktop -or $H13ProfileHash){throw 'H07 requires the dedicated desktop without a profile pin'}
        $r.inputPolicy='dedicated-win10'
        Assert-H07Defaults
    }
    if($Mode -eq 'engh13change'){
        if(!$DedicatedDesktop){throw 'H13 model change requires the dedicated desktop'}
        $r.inputPolicy='dedicated-win10'
        $changePin=Read-H13ChangePin
    }
    Save-State 'preflight'
    $r.monitorsBefore=@(Get-SwMonitorIds).Count
    if($r.monitorsBefore){throw 'Existing CAD performance monitor'}
    if([ExitMonitor]::Seen -or !$session -or (Get-Process SLDWORKS,LogonUI -ea 0)){throw 'Session busy'}
    if($env:__COMPAT_LAYER){throw 'Expected native desktop'}
    Remove-Item entry.txt,connected.txt,disconnected.txt,draft-detached.txt -ea 0
    if($Mode -in 'engmenu','engcoordgap','engrepeat','engtitlesave','engtitleload','engbundle','engholes','engassembly','engbm02conflict','engbm02conflictdrawing','engbm02part','engbm02suppressedpart','engbm02suppresseddrawing','engbm02lhpart','engbm02lhdrawing','engbm02finepart','engbm02finedrawing','engbm02depthpart','engbm02depthdrawing','engbm02thinpart','engbm02thindrawing','engbm02compoundpart','engbm02compounddrawing','engbm02pdferrordrawing','engbm02tappart','engbm02drawing','engbm02tapdrawing','engarcslotpart','engarcslotdrawing','engnotchpart','engnotchdrawing','engr3frontpart','engr3frontdrawing','engr3rearpart','engr3reardrawing','engeqbevelpart','engeqbeveldrawing','engdifbevelpart','engdifbeveldrawing','engouterroundpart','engouterrounddrawing','enginnerroundpart','enginnerrounddrawing','engangleypart','engangleydrawing','enganglezpart','enganglezdrawing','engraisedsteppart','engraisedstepdrawing','engraisedribpart','engraisedribdrawing','engraisedbosspart','engraisedbossdrawing','engdeepchannelpart','engdeepchanneldrawing','engcrosschannelpart','engcrosschanneldrawing','engh07part','engh07drawing','engh08part','engh08drawing','engh12part','engh12drawing','engh13part','engh13drawing','engh13change','engtemplate','engclose','engxspace','engspace','engmissingdim','engblock','engreview','engstepped','engpanel','engpartpanel','engslots','engsave','engload','review','titleblock','titlesave','titleload','fontprobe','a4auto','a4part','profilesave','profileload','precision','largepart','frompart','views','panel','window','partpanel','partwindow','partslots','missingdim','slotguard','closeslot','tripleslot','parallelslot','offsetslot','dualslot','slotmix','slots','stepcontrol','stepload','stepcancel','stepcopy','stepcoords','stepnotes','stepdrain','steppending','steppreview','stepreopen','stepexit','stepped','bores','h13','holes','coordgap','teeslot','partteeslot','dovetail','partdovetail','deepchannel','partdeepchannel','crosschannel','partcrosschannel','layered','partlayered','layeredpair','partlayeredpair','draftonly','mixed','dense','drawing'){
        . "$PSScriptRoot\Templates.ps1"
        $templates="$PSScriptRoot\templates.json"
        if($installedH13 -or $defaultPlate -or $bm02Conflict -or $Mode -eq 'engassembly'){
            # Always verify distribution defaults separately from actual profile selection.
            if($env:SWPLATE_TEST_PROFILE -or $env:SWPLATE_H13_TRACE){throw 'Unexpected test environment'}
            $templates=Join-Path $env:ProgramW6432 'SWPlateAssistant\templates.json'
            $r.templateHash=(Get-FileHash -LiteralPath $templates).Hash
            if($r.templateHash -ne (Get-FileHash 'engineer-defaults.json').Hash){throw 'Template mismatch'}
            $seed=$templates
            if($installedH13){$r.h13Template=Get-H13TemplateIdentity $seed $H13ProfileHash}
            if($H13ProfileHash){$templates="$env:LOCALAPPDATA\SWPlateAssistant\profiles.json"}
        }
        $profile=Resolve-DrawingProfile $templates ''
    }
    $productExit=$Mode -in 'engsave','engload'
    if($productExit -or $Mode -eq 'engtemplate'){
        $productSettings="$env:LOCALAPPDATA\SWPlateAssistant\profiles.json"
        if($Mode -in 'engsave','engtemplate'){
            if(Test-Path -LiteralPath $productSettings){throw 'Existing profile'}
        }else{
            $r.saveRun=$SavedId
            if((Get-FileHash -LiteralPath $productSettings).Hash -ne $SavedHash){throw 'Profile changed before restart'}
        }
    }
    if($Mode -eq 'engbundle'){
        $zip=Join-Path $PSScriptRoot 'package-ed6756d6c241.zip'
        $r.bundleHash=(Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
        if($r.bundleHash -ne 'ED6756D6C2411A2409F324389F8C04E56538A07FA944C9A1C2DB8700715873DE'){throw 'Unexpected package'}
        $dest=Join-Path $PSScriptRoot ("fixtures\"+$RunId)
        if(Test-Path -LiteralPath $dest){throw 'Fixture already exists'}
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        [IO.Compression.ZipFile]::ExtractToDirectory($zip,$dest)
        $env:SWPLATE_BUNDLE_TEST=$RunId
    }
    Save-State 'start'
    $exe='C:\Program Files\SOLIDWORKS Corp\SOLIDWORKS\SLDWORKS.exe'
    if((Get-Item $exe).VersionInfo.ProductVersion -ne '29.5.1.0001'){throw 'Wrong executable'}
    if(!$control){[void][Reflection.Assembly]::LoadFrom($dll)}
    if($Mode -in 'engmenu','engcoordgap','engrepeat','engtitlesave','engtitleload','engbundle','engholes','engtemplate','engclose','engxspace','engspace','engmissingdim','engblock','engreview','engstepped','engpanel','engpartpanel','engslots','engsave','engload','review','titleblock','titlesave','titleload','fontprobe','a4auto','a4part','profilesave','profileload','precision','largepart','frompart','views','panel','window','partpanel','partwindow','partslots','missingdim','slotguard','closeslot','tripleslot','parallelslot','offsetslot','dualslot','slotmix','slots','stepcontrol','stepload','stepcancel','stepcopy','stepcoords','stepnotes','stepdrain','steppending','steppreview','stepreopen','stepexit','stepped','bores','h13','holes','coordgap','teeslot','partteeslot','dovetail','partdovetail','deepchannel','partdeepchannel','crosschannel','partcrosschannel','layered','partlayered','layeredpair','partlayeredpair','draftonly','mixed'){$env:SWPLATE_TEST_PROFILE=[guid]::NewGuid().ToString('N')}
    if($Mode -in 'engtitlesave','engtitleload','titlesave','titleload','profilesave','profileload'){
        if($Mode -in 'engtitleload','titleload','profileload'){
            if(!$SavedId -or !$SavedHash){throw 'Missing profile identity'}
            $env:SWPLATE_TEST_PROFILE=$SavedId
        }
        $r.profileId=$env:SWPLATE_TEST_PROFILE
        $settings=Join-Path $PSScriptRoot ("fixtures\"+$r.profileId+"\profiles.json")
        if($Mode -in 'engtitleload','titleload','profileload' -and (Get-FileHash -LiteralPath $settings).Hash -ne $SavedHash){throw 'Changed settings'}
    }
    if($Mode -eq 'engtitlesave'){
        Save-State 'editor'
        $r.editorProcesses=@()
        foreach($stage in 'TitleEdit','TitleReopen'){
            $result=& "$PSHOME\powershell.exe" -NoProfile -NonInteractive -STA -ExecutionPolicy RemoteSigned -File "$PSScriptRoot\TestProfileEditor.ps1" -Stage $stage -Id $r.profileId
            if($LASTEXITCODE -or [string]$result -notmatch "^PASS: $stage PID=([0-9]+)$"){throw 'Editor checks failed'}
            $r.editorProcesses+=[int]$Matches[1]
        }
        $r.editorHash=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot ("fixtures\"+$r.profileId+".editor\profiles.json"))).Hash
        if((Get-Process SLDWORKS,sldProcMon -ea 0) -or (Test-Path "$env:LOCALAPPDATA\SWPlateAssistant\profiles.json")){throw 'Desktop changed during editor test'}
    }
    if($watchInput){$inputAtLaunch=[ExitMonitor]::LastInput()}
    $started=Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) -PassThru
    $null=$started.Handle
    $r.process=$started.Id
    Save-State 'idle'
        # Do not use COM or register the probe in the control group.
        $ready=0
        $r.monitorSamples=@()
        for($i=0;$i -lt 100;$i++){
            if($started.HasExited -or [ExitMonitor]::Seen){throw 'Startup failed'}
            if($i%5 -eq 0){
                $monitors=@(Get-Process sldProcMon -ea 0)
                if($monitors.Count -eq 1 -and $monitors[0].SessionId -eq $session){
                    $r.monitorSamples+=@{pid=$monitors[0].Id;started=$monitors[0].StartTime.ToString('o');at=[DateTimeOffset]::Now.ToString('o');cpu=$monitors[0].CPU}
                }
            }
            $started.Refresh()
            if([ExitMonitor]::Frame($started.Id) -ne [IntPtr]::Zero){
                $ready++
                if($ready -ge 12 -and ((Get-Date)-$started.StartTime).TotalSeconds -ge 35){break}
            }else{$ready=0}
            Start-Sleep 1
        }
        if($i -eq 100 -or $started.SessionId -ne $session){throw 'No ready desktop'}
        $owned=$true
    $r.frameReady=$true
    if(!$control){
    $owned=$false
    Save-State 'attach'
    for($i=0;$i -lt 45;$i++){
        if($started.HasExited -or [ExitMonitor]::Seen){throw 'CAD exited'}
        try {
            $sw=[SWOffline.CadSession]::new($started.Id)
            if($sw.GetProcessID() -eq $started.Id){break}
        } catch { $lastAttachError=$_.Exception.GetBaseException().HResult }
        $sw=$null
        Start-Sleep -Seconds 2
    }
    if(!$sw){
        $r.attachError=$lastAttachError
        & "$PSScriptRoot\CheckProbeWindow.ps1"
        $r.windowCounts=Get-Content check.json -Raw|ConvertFrom-Json
        throw 'COM timeout'
    }
    $r.process=$sw.GetProcessID()
    $p=Get-Process -Id $r.process
    if($p.SessionId -ne $session -or $p.Name -ne 'SLDWORKS' -or $p.StartTime -lt (Get-Process -Id $PID).StartTime){throw 'Foreign process'}
    $owned=$true
    Assert-QuietTrial
    $r.revision=$sw.RevisionNumber()
    if($r.revision -notmatch '^29\.5\.1(\.|$)' -or $sw.GetDocumentCount() -ne 0){throw 'Wrong revision or busy'}
    }
    if($r.monitorSamples.Count -lt 3){throw 'Missing CPU samples'}
    $first=$r.monitorSamples[0]
    $last=$r.monitorSamples[-1]
    $span=([DateTimeOffset]$last.at-[DateTimeOffset]$first.at).TotalSeconds
    if($span -lt 9 -or @($r.monitorSamples|Where-Object {$_.pid -ne $first.pid -or $_.started -ne $first.started -or $null -eq $_.cpu}).Count){throw 'Invalid monitor interval'}
    $r.monitorCorePercent=[math]::Round(100*($last.cpu-$first.cpu)/$span,3)
    if($r.monitorCorePercent -lt 0 -or $r.monitorCorePercent -ge 50){throw 'Sustained monitor CPU usage'}
    if($engineer){
        $installed=Join-Path $env:ProgramW6432 'SWPlateAssistant\SWPlateAssistant.dll'
        $r.engineerHash=(Get-FileHash $installed).Hash
        Save-State 'productLoad'
        function Test-ProductModule {
            $started.Refresh()
            $modules=@((Get-Process -Id $started.Id).Modules | Where-Object ModuleName -eq 'SWPlateAssistant.dll')
            if(!$modules.Count){return $false}
            if($modules.Count -ne 1 -or $modules[0].FileName -ne $installed -or
               (Get-FileHash -LiteralPath $modules[0].FileName).Hash -ne $r.engineerHash){
                throw 'Unexpected product module'
            }
            return $true
        }
        $r.moduleBeforeLoad=Test-ProductModule
        $r.loadCode=$sw.LoadAddIn($installed)
        $r.installModule=Test-ProductModule
        # Module enumeration cannot identify whether a loaded assembly has an active add-in.
        $r.preloaded=$r.loadCode -eq 2
        if(!$r.installModule -or $r.loadCode -notin 0,2){throw 'Inconsistent installed product state'}
        $r.loaded=$true
    }elseif($Mode -notin 'baseline','sysclose','syscom','com','stepcontrol'){
    Assert-QuietTrial
    $r.beforeRegister=$sw.GetDocumentCount()
    if($r.beforeRegister -ne 0){throw 'Document opened before registration'}
    $request=Join-Path $PSScriptRoot "$RunId.request"
    $ack=Join-Path $PSScriptRoot "$RunId.ready"
    if((Test-Path $request) -or (Test-Path $ack)){throw 'Stale registration state'}
    $r.registerRequestedAt=[DateTimeOffset]::Now.ToString('o')
    Save-State 'register'
    [IO.File]::WriteAllText($request,$RunId)
    for($attempt=0;$attempt -lt 180;$attempt++){
        if($started.HasExited -or [ExitMonitor]::Seen){throw 'CAD exited during registration'}
        if((Test-Path $ack) -and (Get-Content $ack -Raw) -eq $RunId){break}
        Start-Sleep -Milliseconds 500
    }
    if($attempt -eq 180 -or $sw.GetDocumentCount() -ne 0 -or $sw.GetProcessID() -ne $started.Id){throw 'Registration not confirmed'}
    $r.registeredAt=[DateTimeOffset]::Now.ToString('o')
    function Wait-Marker($file,$value) {
        for($i=0;$i -lt 20;$i++){
            if((Test-Path $file) -and ((Get-Content $file -Raw) -eq $value)){return $true}
            Start-Sleep -Milliseconds 250
        }
        return $false
    }
    Assert-QuietTrial
    Save-State 'load'
    $r.loadCode=$sw.LoadAddIn($dll)
    if($r.loadCode -eq 2){
        # A startup callback cannot prove that the explicit load worked.
        $r.preloaded=$true
        $r.resetCode=$sw.UnloadAddIn($dll)
        if($r.resetCode -ne 0 -or !(Wait-Marker disconnected.txt "$($r.process) OK")){throw 'Initial unload failed'}
        foreach($file in 'entry.txt','connected.txt','disconnected.txt'){
            if(Test-Path $file){Remove-Item $file -Force}
        }
        Save-State 'reload'
        $r.loadCode=$sw.LoadAddIn($dll)
    }
    $r.loaded=($r.loadCode -eq 0) -and (Wait-Marker connected.txt "$($r.process) $($r.revision)")
    if(Test-Path entry.txt){$r.entry=[string](Get-Content entry.txt -Raw)}
    if(!$r.loaded -or (Test-Path disconnected.txt)){throw 'Load callback check failed'}
    }
    if($Mode -notin 'baseline','sysclose','syscom','com'){
    if($Mode -in 'engmenu','engcoordgap','engrepeat','engtitlesave','engtitleload','engbundle','engholes','engassembly','engbm02conflict','engbm02conflictdrawing','engbm02part','engbm02suppressedpart','engbm02suppresseddrawing','engbm02lhpart','engbm02lhdrawing','engbm02finepart','engbm02finedrawing','engbm02depthpart','engbm02depthdrawing','engbm02thinpart','engbm02thindrawing','engbm02compoundpart','engbm02compounddrawing','engbm02pdferrordrawing','engbm02tappart','engbm02drawing','engbm02tapdrawing','engarcslotpart','engarcslotdrawing','engnotchpart','engnotchdrawing','engr3frontpart','engr3frontdrawing','engr3rearpart','engr3reardrawing','engeqbevelpart','engeqbeveldrawing','engdifbevelpart','engdifbeveldrawing','engouterroundpart','engouterrounddrawing','enginnerroundpart','enginnerrounddrawing','engangleypart','engangleydrawing','enganglezpart','enganglezdrawing','engraisedsteppart','engraisedstepdrawing','engraisedribpart','engraisedribdrawing','engraisedbosspart','engraisedbossdrawing','engdeepchannelpart','engdeepchanneldrawing','engcrosschannelpart','engcrosschanneldrawing','engh07part','engh07drawing','engh08part','engh08drawing','engh12part','engh12drawing','engh13part','engh13drawing','engh13change','engtemplate','engclose','engxspace','engspace','engmissingdim','engblock','engreview','engstepped','engpanel','engpartpanel','engslots','engsave','engload','review','titleblock','titlesave','titleload','fontprobe','a4auto','a4part','profilesave','profileload','precision','largepart','frompart','views','panel','window','partpanel','partwindow','partslots','missingdim','slotguard','closeslot','tripleslot','parallelslot','offsetslot','dualslot','slotmix','slots','stepcontrol','stepload','stepcancel','stepcopy','stepcoords','stepnotes','stepdrain','steppending','steppreview','stepreopen','stepexit','stepped','bores','h13','holes','coordgap','teeslot','partteeslot','dovetail','partdovetail','deepchannel','partdeepchannel','crosschannel','partcrosschannel','layered','partlayered','layeredpair','partlayeredpair','draftonly','mixed','dense','drawing'){
        Assert-QuietTrial
        Save-State 'drawing'
        $trialMode=if($Mode -eq 'stepexit'){'stepped'}else{$Mode}
        if($engineer){
            try{$r.commandIds=$sw.ProductCommands()}
            catch{$r.discoveryError=$_.Exception.GetBaseException().HResult}
        }
        if($engineer -and !$r.commandIds){$r.trial=@{stage='noProductCommands'}}
        else{$r.trial=$sw.Trial($profile.drawing,$profile.format,$profile.widthMm,$profile.heightMm,$trialMode)}
    }
    if($Mode -in 'engtitlesave','engtitleload','titlesave','titleload','profilesave','profileload' -and $r.trial.stage -eq 'passed'){
        $r.profileHash=(Get-FileHash -LiteralPath $settings).Hash
        if($Mode -eq 'engtitlesave' -and $r.profileHash -ne $r.editorHash){$r.trial['stage']='editorMismatch'}
        if($Mode -in 'engtitleload','titleload','profileload' -and $r.profileHash -ne $SavedHash){$r.trial['stage']='profileChanged'}
    }
    $r.trialEnded=[DateTimeOffset]::Now.ToString('o');Save-State 'drain'
    if($Mode -in 'engbm02compoundpart','engbm02compounddrawing','engbm02pdferrordrawing' -and $r.trial['bm02Retained']){$owned=$false;throw 'Unconfirmed compound fixture or window'}
    if($installedNotch -and $r.trial['notchRetained']){$owned=$false;throw 'Unconfirmed notch fixture or dialog'}
    if($installedFinish -and $r.trial[$singleId+'Retained']){
        $owned=$false
        throw 'Unconfirmed edge finish fixture or dialog'
    }
    if($installedR3 -and $r.trial.Keys -match '^r3(front|rear)?Retained$'){
        $owned=$false
        throw 'Unconfirmed R3 fixture or dialog'
    }
    $sw.DrainClient()
    $r.beforeUnload=$sw.GetDocumentCount()
    if($productExit){
        if($r.beforeUnload -ne 0 -or !(Test-ProductModule)){throw 'Unexpected installed state'}
        $r.profileHash=(Get-FileHash -LiteralPath $productSettings).Hash
        if($Mode -eq 'engload' -and $r.profileHash -ne $SavedHash){throw 'Changed profile'}
        $r.commandsAtClose=$sw.ProductCommands()
        if(!$r.commandsAtClose -or $r.commandsAtClose -ne $r.commandIds){throw 'Product detached'}
        $r.hostUnload=$true
    }elseif($engineer){
        if($r.beforeUnload -ne 0){throw 'Document still open'}
        Save-State 'productUnload'
        $r.unloadCode=$sw.UnloadAddIn($installed)
        $r.unloadedAt=[DateTimeOffset]::Now.ToString('o')
        $r.unloaded=$r.unloadCode -eq 0
        if(!$r.unloaded){throw 'Product unload failed'}
    }elseif($Mode -eq 'stepcontrol'){
        if((Test-Path entry.txt) -or (Test-Path connected.txt) -or (Test-Path disconnected.txt)){
            throw 'Unexpected probe callback in unregistered control'
        }
        $r.controlNoCallbacks=$true
    }elseif($Mode -eq 'stepexit'){
        if($r.beforeUnload -ne 0 -or (Test-Path disconnected.txt)){throw 'Unexpected pre-close state'}
        $r.hostUnload=$true
    }else{
    if($Mode -eq 'steppending' -and $r.trial['stage'] -eq 'passed'){
        $folder=Join-Path "$PSScriptRoot\fixtures" $r.trial['fixtureId']
        $copies=@(Get-ChildItem -LiteralPath $folder -Filter 'SWDraft-*.SLDDRW' -File)
        if($copies.Count -ne 1 -or $r.beforeUnload -ne 0){throw 'Unexpected preview state'}
        $saved=(Get-FileHash -LiteralPath $copies[0].FullName).Hash
    }
    Save-State 'unload'
    $r.unloadCode=$sw.UnloadAddIn($dll)
    $r.unloadedAt=[DateTimeOffset]::Now.ToString('o')
    $r.unloaded=($r.unloadCode -eq 0) -and (Wait-Marker disconnected.txt "$($r.process) OK")
    if(!$r.unloaded){throw 'Unload callback check failed'}
    if($Mode -eq 'steppending' -and $saved){
        if(!(Wait-Marker draft-detached.txt "$($r.process) OK") -or
           (Get-FileHash -LiteralPath $copies[0].FullName).Hash -ne $saved -or
           @(Get-ChildItem -LiteralPath $folder -Recurse -File -Filter '*.pdf').Count){
            throw 'Pending draft not preserved'
        }
        $r.pendingPreserved=$true
    }
    }
    }
    if($Mode -in 'engmenu','engcoordgap','engrepeat','engtitlesave','engtitleload','engbundle','engholes','engassembly','engbm02conflict','engbm02conflictdrawing','engbm02part','engbm02suppressedpart','engbm02suppresseddrawing','engbm02lhpart','engbm02lhdrawing','engbm02finepart','engbm02finedrawing','engbm02depthpart','engbm02depthdrawing','engbm02thinpart','engbm02thindrawing','engbm02compoundpart','engbm02compounddrawing','engbm02pdferrordrawing','engbm02tappart','engbm02drawing','engbm02tapdrawing','engarcslotpart','engarcslotdrawing','engnotchpart','engnotchdrawing','engr3frontpart','engr3frontdrawing','engr3rearpart','engr3reardrawing','engeqbevelpart','engeqbeveldrawing','engdifbevelpart','engdifbeveldrawing','engouterroundpart','engouterrounddrawing','enginnerroundpart','enginnerrounddrawing','engangleypart','engangleydrawing','enganglezpart','enganglezdrawing','engraisedsteppart','engraisedstepdrawing','engraisedribpart','engraisedribdrawing','engraisedbosspart','engraisedbossdrawing','engdeepchannelpart','engdeepchanneldrawing','engcrosschannelpart','engcrosschanneldrawing','engh07part','engh07drawing','engh08part','engh08drawing','engh12part','engh12drawing','engh13part','engh13drawing','engh13change','engtemplate','engclose','engxspace','engspace','engmissingdim','engblock','engreview','engstepped','engpanel','engpartpanel','engslots','engsave','engload','review','titleblock','titlesave','titleload','fontprobe','a4auto','a4part','profilesave','profileload','precision','largepart','frompart','views','panel','window','partpanel','partwindow','partslots','missingdim','slotguard','closeslot','tripleslot','parallelslot','offsetslot','dualslot','slotmix','slots','stepcontrol','stepload','stepcancel','stepcopy','stepcoords','stepnotes','stepdrain','steppending','steppreview','stepreopen','stepexit','stepped','bores','h13','holes','coordgap','teeslot','partteeslot','dovetail','partdovetail','deepchannel','partdeepchannel','crosschannel','partcrosschannel','layered','partlayered','layeredpair','partlayeredpair','draftonly','mixed','dense','drawing' -and $r.trial['stage'] -ne 'passed'){$r.phase=$Mode;throw 'Drawing trial failed'}
    if($Mode -eq 'engbm02pdferrordrawing'){$r.phase='negativeNotReproduced';throw 'Negative fixture did not reproduce PDF failure'}
    if($Mode -in 'h13','engh13part','engh13drawing' -and $r.trial['h13Bound'] -cne '12'){$r.phase=$Mode;throw 'Incomplete H13 binding'}
    if($installedH13 -or $defaultPlate -or $bm02Conflict){
        $required=@{stage='passed';entryPoint='SLDPRT';h13Views='3';h13Bound='12';draftPair='saved';h13ReviewButton='available'
                    h13ThreadFirst='H10/H11';h13ReopenedThreadFirst='H10/H11'
                    h13Delivery='SLDDRW+PDF';h13Reopened='3';h13Source='unchanged';commandIds=$r.commandIds}
        $digests=@('h13PdfSha256','h13DrawingSha256','partHash')
        if($bm02Conflict){
            $required=@{stage='passed';entryPoint='SLDPRT';commandIds=$r.commandIds;bm02ConflictInput='35/30/20/M12'
                        bm02DatumPrompt='verified';bm02ConflictCode='H20';bm02ConflictSite='35/30'
                        bm02ConflictDelivery='none';bm02ConflictDocuments='1';bm02Source='unchanged'}
            $digests=@('partHash')
            if($Mode -eq 'engbm02conflictdrawing'){
                $required.Remove('bm02DatumPrompt')
                $required.entryPoint='SLDDRW'
                $required.bm02ConflictDocuments='2'
                $required.bm02Initial='3/0/0'
                $required.bm02Input='unchanged'
                $required.bm02KeptX='0,35'
                $digests+='bm02InputSha256'
            }
            if($r.moduleBeforeLoad -ne $false -or @($r.trial.Keys | Where-Object {
                $_ -match '^(bm|h)\d|^draft|^delivery' -and !$required.ContainsKey($_) -and $_ -notin $digests
            }).Count){throw 'Unexpected BM-02 conflict evidence'}
        }elseif($installedArcSlot){
            $required=@{stage='passed';entryPoint='SLDPRT';draftPair='saved';commandIds=$r.commandIds
                arcslotDatumPrompt='verified';arcslotSavePrompt='verified';arcslotReopened='3';arcslotSource='unchanged'
                arcslotReviewButton='available';arcslotFormats='default';arcslotDelivery='SLDDRW+PDF'}
            $digests=@('partHash','arcslotPdfSha256','arcslotDrawingSha256')
            foreach($prefix in 'arcslotWork','arcslotSaved'){
                $required[$prefix+'Views']='3'
                $required[$prefix+'X']='0,75'
                $required[$prefix+'Y']='0,40,60'
                $required[$prefix+'Marks']='R40/8/110/330/Through'
                $required[$prefix+'References']='verified'
            }
            if($Mode -eq 'engarcslotdrawing'){
                $required.entryPoint='SLDDRW'
                $required.arcslotInput='unchanged'
                $required.arcslotInitial='3/0/0'
                $required.arcslotKeptX='0,75'
                $required.arcslotRepeat='unchanged'
                $digests+='arcslotInputSha256'
            }elseif($r.trial.Keys -match '^arcslot(Input|Initial|KeptX|Repeat|OpenLock)'){
                throw 'Unexpected arc slot drawing receipt'
            }
            if($r.moduleBeforeLoad -ne $false -or $r.trial.arcslotSheetMm -notin '210x297','420x297' -or
                $r.trial.Keys -match '^(h[0-9]|bm[0-9]|arcslot(Check|Blockers|Discard|Retained|Preview|Auxiliary)|draftDiscard)'){
                throw 'Unexpected arc slot evidence'
            }
        }elseif($installedNotch){
            $required=@{stage='passed';entryPoint='SLDPRT';draftPair='saved';commandIds=$r.commandIds
                notchGeometry='verified';notchDatumPrompt='verified';notchSavePrompt='verified';notchReopened='3';notchSource='unchanged'
                notchReviewButton='available';notchFormats='default';notchDelivery='SLDDRW+PDF'}
            $digests=@('partHash','notchPdfSha256','notchDrawingSha256')
            if($r.trial.notchWorkScale -cnotmatch '^[1-9][0-9]*:[1-9][0-9]*\z' -or
                $r.trial.notchSavedScale -cne $r.trial.notchWorkScale){throw 'Inconsistent notch drawing scales'}
            foreach($prefix in 'notchWork','notchSaved'){
                $required[$prefix+'Scale']=$r.trial.notchWorkScale
                $required[$prefix+'Views']='3'
                $required[$prefix+'X']='0,48,67'
                $required[$prefix+'Y']='0,125,130'
                $required[$prefix+'Marks']='10/33/Through,10/33/Through,10/33/Through,10/33/Through'
                $required[$prefix+'References']='verified'
            }
            if($Mode -eq 'engnotchdrawing'){
                $required.entryPoint='SLDDRW'
                $required.notchInput='unchanged'
                $required.notchInitial='4/0/0'
                $required.notchKeptX='0,48,67'
                $required.notchRepeat='unchanged'
                $digests+='notchInputSha256'
            }elseif($r.trial.Keys -match '^notch(Input|Initial|KeptX|Repeat|OpenLock)'){
                throw 'Unexpected edge notch drawing receipt'
            }
            if($r.moduleBeforeLoad -ne $false -or $r.trial.notchSheetMm -notin '210x297','420x297' -or
                $r.trial.Keys -match '^(h[0-9]|bm[0-9]|notch(Check|Blockers|Discard|Retained|Preview|Auxiliary)|draftDiscard)'){
                throw 'Unexpected edge notch evidence'
            }
        }elseif($installedR3 -or $installedFinish){
            $required=@{stage='passed';entryPoint='SLDPRT';draftPair='saved';commandIds=$r.commandIds}
            $digests=@('partHash',($singleId+'PdfSha256'),($singleId+'DrawingSha256'))
            $channel=$singleId -in 'deepchannel','crosschannel'
            $cross=$singleId -eq 'crosschannel'
            $views=if($r3Rear -or $cross){'5'}else{'4'}
            $required[$singleId+'Geometry']='verified'
            if($channel){
                $required.channelModel=if($cross){'P06'}else{'P05'}
                $required[$singleId+'Design']='plain-through'
            }elseif($installedFinish){
                $spec=@{
                    raisedstep=@('STEP','12/20')
                    raisedrib=@('RIB','14/4/18')
                    raisedboss=@('BOSS',('12/33/20/'+[char]216+'24'))
                    eqbevel=@('LEGS','3/3')
                    difbevel=@('LEGS','6/3')
                    outerround=@('OUTER','R6')
                    innerround=@('INNER','20/12/R5')
                    angley=@('ANGLE_Y',('6/26.5651'+[char]176))
                    anglez=@('ANGLE_Z',('3/63.4349'+[char]176))
                }[$singleId]
                $required[$singleId+'Design']=$spec[0]
            }else{
                $required[$singleId+'Side']=if($r3Rear){'Rear'}else{'Front'}
            }
            $required[$singleId+'DatumPrompt']='verified'
            $required[$singleId+'SavePrompt']='verified'
            $required[$singleId+'ReviewButton']='available'
            $required[$singleId+'Reopened']=$views
            $required[$singleId+'Source']='unchanged'
            $required[$singleId+'Formats']='default'
            $required[$singleId+'Delivery']='SLDDRW+PDF'
            $scale=$r.trial[$singleId+'WorkScale']
            $sheetMm=$r.trial[$singleId+'SheetMm']
            if($scale -isnot [string] -or $scale -cnotmatch '^[1-9][0-9]*:[1-9][0-9]*\z' -or
               $sheetMm -isnot [string] -or $sheetMm -cnotin '210x297','420x297'){throw 'Invalid section sheet or scale'}
            $required[$singleId+'SheetMm']=$sheetMm
            foreach($phase in 'Work','Saved'){
                $prefix=$singleId+$phase
                $required[$prefix+'Scale']=$scale
                $required[$prefix+'Views']=$views
                if($channel){
                    $required[$prefix+'Marks']='66/40/16/'+[char]216+'4/8/20'
                    if($cross){$required[$prefix+'Marks']+='/'+[char]216+'6/33/8'}
                    $required[$prefix+'Section']=if($cross){'A/4'}else{'A/2'}
                    $required[$prefix+'SectionPlane']=if($cross){'XY'}else{'XZ'}
                    $required[$prefix+'AreasMm2']=if($cross){'540,540,540,540'}else{'396,396'}
                    $required[$prefix+'Cut']='axis'
                    $required[$prefix+'Entry']=if($cross){'X+/Y+'}else{'X+'}
                }elseif($installedFinish){
                    $required[$prefix+'Marks']='66/40/16/'+$spec[1]
                    $required[$prefix+'Section']='A/1'
                }else{
                    $required[$prefix+'X']='0,17'
                    $required[$prefix+'Y']='0,26'
                    $required[$prefix+'Marks']='36/22/4-R3'
                    $required[$prefix+'Depth']='6/(10)'
                    $required[$prefix+'Section']='A/1/988'
                    $web=$r.trial[$prefix+'WebDisplay']
                    if($web -isnot [string] -or $web -cnotin 'text','native'){throw 'Unverified R3 reference text'}
                    $required[$prefix+'WebDisplay']=$web
                }
                $required[$prefix+'References']='verified'
            }
            if($Mode.EndsWith('drawing')){
                $required.entryPoint='SLDDRW'
                $required[$singleId+'Input']='unchanged'
                $required[$singleId+'Initial']='1/0/0'
                $required[$singleId+'KeptWidth']=if($installedFinish){'66'}else{'90'}
                $required[$singleId+'Repeat']='unchanged'
                $openLock=$r.trial[$singleId+'OpenLock']
                if($openLock -cnotin 'present','absent'){throw 'Missing section drawing reopen check'}
                $required[$singleId+'OpenLock']=$openLock
                $digests+=($singleId+'InputSha256')
            }
            $allowed=@($required.Keys)+$digests+@('fixtureId')
            if($r.moduleBeforeLoad -ne $false -or @($r.trial.Keys | Where-Object {$_ -cnotin $allowed}).Count){
                throw 'Unexpected section evidence'
            }
        }elseif($defaultPlate){
            $spec=switch($singleId){
                'bm02' {@('0,35,90','0,30,150','35,30,5/90,30,6.8','D5:THRU,D6.8:THRU','0/0','1/1')}
                'h07' {@('0,75','0,45,90','75,45,15','D6:THRU,D10:Z10,D15:Z4','0','3')}
                'h08' {@('0,105','0,45,90','105,45,10','D10/D8:THRU,TAPER1:10','0','1')}
                'h12' {@('0,105','0,15,90','105,15,14','D8:Z14,D14:Z4,SHOULDER90,TIP118','3.596558','4')}
            }
            $required=@{stage='passed';entryPoint='SLDPRT';draftPair='saved';commandIds=$r.commandIds}
            $required[$singleId+'Bound']=if($installedBM02){'plain-through-2'}else{$singleId.ToUpperInvariant()}
            $depthPair=$Mode -in 'engbm02depthpart','engbm02depthdrawing'
            $compoundPair=$Mode -in 'engbm02compoundpart','engbm02compounddrawing','engbm02pdferrordrawing'
            $thinPair=$Mode -in 'engbm02thinpart','engbm02thindrawing'
            if($installedBM02){
                if(!$thinPair -and ($r.trial.Keys -contains 'bm02ThinWizard' -or $r.trial.Keys -contains 'bm02ThinInput' -or $r.trial.Keys -contains 'bm02ThinThreadMm')){throw 'Unexpected thin plate feature'}
                if($Mode -in 'engbm02suppressedpart','engbm02suppresseddrawing'){
                    $required.bm02Suppressed='170/90/12'
                }elseif($r.trial.Keys -contains 'bm02Suppressed'){throw 'Unexpected suppressed feature'}
                $required.bm02DatumPrompt='verified'
                $required.bm02SavePrompt='verified'
                $leftHand=$Mode -in 'engbm02lhpart','engbm02lhdrawing'
                $fine=$Mode -in 'engbm02finepart','engbm02finedrawing'
                if($depthPair){
                    $required.bm02Bound='tap-depth-2'
                    $required.bm02TapDesign='M8x1.25-6H:25/M8x1.25-6H:16'
                    $required.bm02SheetMm='420x297'
                    $spec[2]='35,30,6.8/90,30,6.8'
                    $spec[3]='M8,M8:Z16/D6.8:Z20/TIP118'
                    $spec[4]='0/2.957074'
                    $spec[5]='1/2'
                }elseif($fine){
                    $required.bm02Bound='tap-fine-through-2'
                    $required.bm02TapDesign='M10x1.25-6H:15/M12x1.5-6H:15'
                    $spec[2]='35,30,8.8/90,30,10.5'
                    $spec[3]='M10X1.25,M12X1.5'
                }elseif($leftHand){
                    $required.bm02Bound='tap-lh-through-2'
                    $required.bm02TapDesign='M10x1.5-6H-LH:15/M8x1.25-6H-RH:15'
                    $spec[2]='35,30,8.5/90,30,6.8'
                    $spec[3]='M10-LH,M8'
                }elseif($compoundPair){
                    $required.bm02Bound='tap-compound-2'
                    $required.bm02TapDesign='M6x1-6H:14/M6x1-6H:10'
                    $spec[2]='35,30,7/90,30,10'
                    $spec[3]='M6:C1X45,M6:CB10Z5'
                    $spec[5]='2/2'
                }elseif($thinPair){
                    $required.bm02Bound='tap-through-2'
                    $required.bm02TapDesign='M6x1-6H:10/M8x1.25-6H:10'
                    $required.bm02ThinInput='M8:blind:15/15'
                    $required.bm02ThinWizard='M8:blind:10/15'
                    if($r.trial.bm02ThinThreadMm -isnot [string] -or
                       $r.trial.bm02ThinThreadMm -cnotin '10','9.999999999999998','10.000000000000002'){
                        throw 'Unexpected raw thin-plate thread depth'
                    }
                    $spec[3]='M6,M8'
                }elseif($Mode -in 'engbm02tappart','engbm02tapdrawing'){
                    $required.bm02Bound='tap-through-2'
                    $required.bm02TapDesign='M6x1-6H:15/M8x1.25-6H:15'
                    $spec[3]='M6,M8'
                }elseif($r.trial.Keys -contains 'bm02TapDesign'){throw 'Unexpected tap design on plain part'}
            }
            $required[$singleId+'Reopened']=if($depthPair){'4'}else{'3'}
            $required[$singleId+'Source']='unchanged'
            $required[$singleId+'ReviewButton']='available'
            $required[$singleId+'Formats']='default'
            $required[$singleId+'Delivery']='SLDDRW+PDF'
            $required[$singleId+'Rim']=$spec[2]
            $digests=@(($singleId+'PdfSha256'),($singleId+'DrawingSha256'),'partHash')
            if($r.trial[$singleId+'SheetMm'] -isnot [string] -or $r.trial[$singleId+'SheetMm'] -notin '210x297','420x297'){throw 'Single bore sheet size mismatch'}
            foreach($phase in 'Work','Saved'){
                $prefix=$singleId+$phase
                $required[$prefix+'X']=$spec[0]
                $required[$prefix+'Y']=$spec[1]
                $required[$prefix+'Widths']=if($installedBM02){'250'}else{'120'}
                if($installedBM02){
                    $tapped=$compoundPair -or $leftHand -or $fine -or $depthPair -or $thinPair -or $Mode -in 'engbm02tappart','engbm02tapdrawing'
                    $required[$prefix+'Threads']=if($tapped){'2'}else{'0'}
                    if($tapped){
                        $labels=$spec[3].Split(',')
                        $required[$prefix+'Printed0']=$labels[0]
                        $required[$prefix+'Printed1']=$labels[1]
                    }
                    $required[$prefix+'Thickness']=if($depthPair){'25'}elseif($thinPair){'10'}else{'15'}
                }
                $required[$prefix+'XOverrides']='0'
                $required[$prefix+'YOverrides']='0'
                $required[$prefix+'Views']=if($depthPair){'4'}else{'3'}
                $required[$prefix+'Sections']=if($depthPair){'1'}else{'0'}
                $required[$prefix+'Face']=if($compoundPair){'front/front'}elseif($depthPair){'both/front'}elseif($installedBM02){'both'}else{'front'}
                $required[$prefix+'Marks']=$spec[3]
                $required[$prefix+'Remaining']=$spec[4]
                $required[$prefix+'Segments']=$spec[5]
                $required[$prefix+'References']='verified'
                foreach($axis in 'X','Y'){
                    $count=if($axis -eq 'X' -and !$installedBM02){2}else{3}
                    $refs=$r.trial[$prefix+$axis+'Refs']
                    if($refs -isnot [string] -or $refs.Split('/').Length -ne $count -or
                        @($refs.Split('/') -cnotmatch '^(?=.*E)[ES](?:\+[ES])*\z').Count -ne 0){
                        throw 'Invalid H07 ordinate references'
                    }
                }
            }
            if($Mode.EndsWith('drawing')){
                $required.entryPoint='SLDDRW'
                $required[$singleId+'Input']='unchanged'
                $required[$singleId+'Initial']=if($installedBM02){'4/0/0'}else{'3/0/0'}
                $required[$singleId+'KeptX']=$spec[0]
                $required[$singleId+'Repeat']='unchanged'
                $digests+=($singleId+'InputSha256')
                if($Mode -eq 'engh07drawing'){
                    $required.h07Delivery='SLDDRW+PDF+DWG+DXF'
                    $required.h07Formats='default/none/DWG/all'
                    $digests+=@('h07DwgSha256','h07DxfSha256')
                }
            }elseif($r.trial.Keys -match ('^'+$singleId+'(Input|Initial|KeptX|Repeat|OpenLock|Dwg|Dxf)')){
                throw 'Unexpected existing drawing evidence'
            }
            if($r.moduleBeforeLoad -ne $false -or $r.trial.Keys -match ('^(h(?!'+$singleId.Substring(1)+')\d\d|'+$singleId+'(Preview|Auxiliary|Discard|Pilot|Blockers|Mismatch|Check|Cut|Section)|draftDiscard)')){
                throw 'Unexpected single bore evidence'
            }
        }elseif($Mode -eq 'engh13change'){
            $required=@{stage='passed';entryPoint='SLDDRW';h13Before='5/5';h13After='6/5';h13Callouts='6/5'
                        h13Stale='review-H20';h13ReviewReturned='idle';h13Source='unchanged';h13Dimensions='23/1/0';commandIds=$r.commandIds}
            $digests+='h13ChangedSha256'
            if($r.trial['h13Origin'] -isnot [string] -or $r.trial['h13Origin'] -cnotmatch '^[a-f0-9]{32}\z' -or
                $r.trial['h13Origin'] -eq $r.trial['fixtureId'] -or $r.trial.Keys -match '^(draftPair|h13Delivery)$'){
                throw 'Invalid H13 change source'
            }
        }elseif($Mode -eq 'engh13drawing'){
            $required.entryPoint='SLDDRW'
            $required.h13Input='unchanged'
            $required.h13Initial='6/0/0'
            $required.h13KeptX='0,15,45,75,105,120'
            $required.h13Repeat='unchanged'
            $digests+='h13InputSha256'
        }elseif($r.trial.Keys -match '^h13(Input|Initial|KeptX|Repeat)'){
            throw 'Unexpected existing drawing evidence'
        }
        foreach($key in $required.Keys){
            if($r.trial[$key] -isnot [string] -or $r.trial[$key] -cne $required[$key]){throw 'Incomplete installed delivery'}
        }
        if($r.trial.Keys -match '^(h13(Preview|Auxiliary|Discard|Pilot|Section|Check|Blockers)|deliveryBlocked)'){
            throw 'Diagnostic or blocked delivery'
        }
        $seenHashes=@{}
        foreach($key in $digests){
            $digest=$r.trial[$key]
            if($digest -isnot [string] -or $digest -cnotmatch '^[a-f0-9]{64}$' -or $seenHashes.ContainsKey($digest)){
                throw 'Missing or repeated digest'
            }
            $seenHashes[$digest]=$true
        }
        if($r.trial['fixtureId'] -cnotmatch '^[a-f0-9]{32}$' -or !$r.commandIds -or !$r.installModule -or
            $r.preloaded -or $r.loadCode -ne 0 -or !$r.unloaded -or $r.unloadCode -ne 0){throw 'Invalid session'}
    }
    $r.status='checksComplete'
} catch {
    $r.status='failed';if(!$r.failedAt){$r.failedAt=$r.phase};$r.line=$_.InvocationInfo.ScriptLineNumber;$r.hresult=$_.Exception.HResult
} finally {
    Save-State 'close'
    try {
        if($owned -and !$started.HasExited -and ![ExitMonitor]::Seen){
          if(!$control){
            $r.beforeClose=$sw.GetDocumentCount()
            if($r.beforeClose -ne 0 -or $sw.GetProcessID() -ne $started.Id){throw 'Busy or wrong process'}
            $sw.Dispose()
            $sw=$null
            $r.detachedAt=[DateTimeOffset]::Now.ToString('o')
          }
          if(!$started.HasExited -and ![ExitMonitor]::Seen){
            Assert-QuietTrial
            if($watchInput){$r.inputChanged=$false}
            if($r.monitorSamples.Count){$monitorBeforeClose=Get-MonitorExitSample $r.monitorSamples[-1]}
            $r.closeRequestedAt=[DateTimeOffset]::Now.ToString('o')
            if($systemClose){
                $r.closeMethod='SC_CLOSE'
                if($DedicatedDesktop){
                    $r.exitRequested=[ExitMonitor]::CloseDedicatedFrame($started.Id)
                }else{
                    $r.exitRequested=[ExitMonitor]::CloseSystemMenu($started.Id,$inputAtLaunch)
                }
            }else{
                $r.closeMethod='WM_CLOSE'
                $r.exitRequested=[ExitMonitor]::CloseFrame($started.Id)
            }
          }
        }
    } catch {
        $r.closeError=$_.Exception.GetBaseException().HResult
    } finally {
        if($sw){try{$sw.Dispose()}catch{$r.releaseError=$_.Exception.GetBaseException().HResult}}
        if($guardClose -and !$r.exitRequested){
            if(!$r.failedAt){$r.failedAt='closeNotSent'}
            $r.status='failed'
        }elseif($started){
            $observed=Get-ExitEvidence $started
            $r.observedAt=[DateTimeOffset]::Now.ToString('o')
            $r.closed=$observed.closed
            $r.exitCode=$observed.exitCode
            $r.exitOk=$observed.exitOk
            if(!$observed.closed){$r.timeout=$observed}
        }
    }
    if($started -and $r.closed){
        $r.observationSeconds=10
        Start-Sleep -Seconds $r.observationSeconds
    }
    # Includes the post-exit observation if only the child survives.
    if($monitorBeforeClose -and $r.exitRequested){
        $after=Get-MonitorExitSample $monitorBeforeClose
        $r.monitorDuringClose=Measure-MonitorExit $monitorBeforeClose $after
    }
    if($Mode -eq 'stepexit' -and $r.hostUnload){
        if(Test-Path disconnected.txt){
            $r.unloadedAt=([DateTimeOffset](Get-Item disconnected.txt).LastWriteTime).ToString('o')
            $r.unloaded=((Get-Content disconnected.txt -Raw) -eq "$($r.process) OK") -and
                ([DateTimeOffset]$r.unloadedAt -ge [DateTimeOffset]$r.closeRequestedAt) -and
                ([DateTimeOffset]$r.unloadedAt -le [DateTimeOffset]$r.observedAt)
        }
        if(!$r.unloaded){$r.status='failed';$r.failedAt='hostUnload'}
    }
    [ExitMonitor]::Stop()
    $r.errorReport=[ExitMonitor]::Seen
    $r.remainingPids=@(Get-Process SLDWORKS -ea 0 | ForEach-Object {$_.Id})
    $r.remaining=$r.remainingPids.Count
    try { $r.monitorPids=@(Get-SwMonitorIds) } catch {
        $r.status="failed";$r.failedAt="monitorInventory"
    }
    if($r.monitorPids.Count){
        $r.status='failed'
        if(!$r.failedAt){$r.failedAt='performanceMonitor'}
    }
    if($bm02Conflict -and $r.status -eq 'checksComplete'){
        try {
            Assert-H07Defaults
            $dir=Get-Item -LiteralPath (Join-Path "$PSScriptRoot\fixtures" $r.trial['fixtureId'])
            if(!$dir.PSIsContainer -or ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)){
                throw 'Unexpected BM-02 source directory'
            }
            $files=@(Get-ChildItem -LiteralPath $dir.FullName -Force)
            $expected=@{'demo.SLDPRT'='partHash'}
            if($Mode -eq 'engbm02conflictdrawing'){$expected['demo.SLDDRW']='bm02InputSha256'}
            if($files.Count -ne $expected.Count -or (Get-FileHash -LiteralPath $seed).Hash -ne $r.templateHash){
                throw 'BM-02 conflict source or output changed'
            }
            foreach($file in $files){
                if($file.PSIsContainer -or $file.Name -cnotin $expected.Keys -or
                   ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $file.Length -le 0 -or
                   (Get-FileHash -LiteralPath $file.FullName).Hash -ne $r.trial[$expected[$file.Name]]){
                    throw 'BM-02 conflict original changed'
                }
            }
            $r.bm02ConflictVerified=$true
        }catch{
            $r.status='failed'
            $r.failedAt='bm02ConflictOutput'
        }
    }
    if(($installedH13 -or $defaultPlate) -and $r.status -eq 'checksComplete'){
        try {
            # Check the actual published pair again after SOLIDWORKS exits.
            # Match the product's Unicode output name in Windows PowerShell 5.
            $dir=Join-Path "$PSScriptRoot\fixtures" $r.trial['fixtureId']
            $leaf='demo-'+[char]0x590D+[char]0x6838
            $source=$dir
            if($Mode -eq 'engh13change'){
                $expectedPin=@($r.trial['h13Origin'],$r.trial['partHash'],$r.trial['h13DrawingSha256'],
                    $r.trial['h13PdfSha256'],$r.engineerHash.ToLowerInvariant()) -join "`n"
                if($changePin -cne $expectedPin -or (Read-H13ChangePin) -cne $expectedPin){
                    throw 'H13 model change source mismatch'
                }
                $source=Join-Path "$PSScriptRoot\fixtures" $r.trial['h13Origin']
            }
            $output=Join-Path $source $leaf
            foreach($folder in $dir,$source,$output){
                if((Get-Item -LiteralPath $folder).Attributes -band [IO.FileAttributes]::ReparsePoint){
                    throw 'Redirected delivery'
                }
            }
            $deliveryCount=if($Mode -eq 'engh07drawing'){4}else{2}
            $fixtureCount=if($Mode.EndsWith('drawing')){3}else{2}
            if(@(Get-ChildItem -LiteralPath $dir -Force).Count -ne $fixtureCount -or
               @(Get-ChildItem -LiteralPath $output -Force).Count -ne $deliveryCount){throw 'Unexpected output'}
            $files=@{partHash=(Join-Path $source 'demo.SLDPRT')}
            if($defaultPlate){
                $files[$singleId+'DrawingSha256']=Join-Path $output "$leaf.SLDDRW"
                $files[$singleId+'PdfSha256']=Join-Path $output "$leaf.pdf"
            }else{
                $files.h13DrawingSha256=Join-Path $output "$leaf.SLDDRW"
                $files.h13PdfSha256=Join-Path $output "$leaf.pdf"
            }
            if($Mode -eq 'engh07drawing'){
                $files.h07DwgSha256=Join-Path $output "$leaf.dwg"
                $files.h07DxfSha256=Join-Path $output "$leaf.dxf"
            }
            if($defaultPlate -and $Mode.EndsWith('drawing')){$files[$singleId+'InputSha256']=Join-Path $dir 'demo.SLDDRW'}
            if($Mode -eq 'engh13drawing'){$files.h13InputSha256=Join-Path $dir 'demo.SLDDRW'}
            if($Mode -eq 'engh13change'){
                # Only the two copies are allowed here. The drawing must match
                # the delivery byte-for-byte even after reopening the new model.
                $files.h13ChangedSha256=Join-Path $dir 'demo.SLDPRT'
                $files.h13DrawingSha256=@($files.h13DrawingSha256,(Join-Path $dir "$leaf.SLDDRW"))
            }
            foreach($key in $files.Keys){
                foreach($path in $files[$key]){
                    $file=Get-Item -LiteralPath $path
                    if($file.PSIsContainer -or $file.Length -le 0 -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                       (Get-FileHash -LiteralPath $file.FullName).Hash -ne $r.trial[$key]){throw 'Installed delivery changed'}
                }
            }
            if($defaultPlate){
                Assert-H07Defaults
                if((Get-FileHash -LiteralPath $seed).Hash -ne $r.templateHash){throw 'H07 default settings changed'}
                $r[$singleId+'FilesVerified']=$true
            }else{
                $after=Get-H13TemplateIdentity $seed $H13ProfileHash
                foreach($key in 'source','config','drawing','format'){
                    if($after.$key -cne $r.h13Template.$key -or $after.$key -cne $r.trial["h13Template_$key"]){
                        throw 'H13 reopened template mismatch'
                    }
                }
                $r.h13FilesVerified=$true
            }
        } catch {
            $r.status='failed'
            $r.failedAt=if($defaultPlate){$singleId+'Output'}else{'h13Output'}
        }
    }
    if($Mode -in 'coordgap','engcoordgap' -and $r.status -eq 'checksComplete'){
        try {
            $fixture=$r.trial['fixtureId']
            if($fixture -notmatch '^[a-f0-9]{32}$'){throw 'Coordinate fixture identity'}
            $dir=Join-Path "$PSScriptRoot\fixtures" $fixture
            $files=@(Get-ChildItem -LiteralPath $dir -File -Force -Recurse)
            $expected=@('demo.SLDPRT','complete.SLDDRW','gapX\demo.SLDDRW','gapY\demo.SLDDRW','gapPair\demo.SLDDRW','gapDuplicate\demo.SLDDRW')
            if($files.Count -ne $expected.Count){throw 'Coordinate fixture file count'}
            foreach($item in $expected){
                if(!(Test-Path -LiteralPath (Join-Path $dir $item) -PathType Leaf)){throw 'Missing coordinate input'}
            }
            $r.gapInputsOnly=$true
        } catch {$r.status='failed';$r.failedAt='coordinateOutput'}
    }
    if($Mode -eq 'engtemplate' -and $r.status -eq 'checksComplete'){
        try {
            $fixture=$r.trial['fixtureId']
            if($fixture -notmatch '^[a-f0-9]{32}$'){throw 'Template fixture identity'}
            $dir=Join-Path "$PSScriptRoot\fixtures" $fixture
            if(!(Test-Path -LiteralPath (Join-Path $dir 'demo.SLDPRT')) -or
                @(Get-ChildItem -LiteralPath $dir -File -Force -Recurse | Where-Object Extension -in '.SLDDRW','.pdf').Count -or
                (Test-Path -LiteralPath $productSettings)){throw 'Unexpected output'}
            $r.templateSourceOnly=$true
        } catch {$r.status='failed';$r.failedAt='templateOutput'}
    }
    if(($Mode -in 'missingdim','engxspace','engspace','engmissingdim','engblock','engreview') -and $r.status -eq 'checksComplete'){
        try {
            $fixture=$r.trial['fixtureId']
            if($fixture -notmatch '^[a-f0-9]{32}$'){throw 'Review fixture identity'}
            $dir=Join-Path "$PSScriptRoot\fixtures" $fixture
            $files=@(Get-ChildItem -LiteralPath $dir -File -Force -Recurse | Where-Object Extension -in '.SLDDRW','.pdf')
            $expectedDrawing=if($Mode -in 'missingdim','engxspace','engspace','engmissingdim','engblock'){'demo.SLDDRW'}else{'review.SLDDRW'}
            if($files.Count -ne 1 -or $files[0].FullName -ne (Join-Path $dir $expectedDrawing)){throw 'Unexpected delivery'}
            $r.reviewSourceOnly=$true
        } catch {$r.status='failed';$r.failedAt='reviewOutput'}
    }
    $r.finishedAt=[DateTimeOffset]::Now.ToString('o')
    $r.eventCheck='unverified'
    if($started){
        try {
            $faults=@(Get-CadFaultEvidence $started.Id ([datetimeoffset]$r.startedAt))
            $r.eventCheck='clear'
            if($faults.Count){
                $r.eventCheck='fault'
                $r.faults=$faults
                $r.failedAt='applicationEvent'
            }
        } catch {$r.eventCheck='unavailable'}
    }
    if(!$r.beforeUnload -and !$r.beforeClose -and $r.eventCheck -eq 'clear' -and !$r.errorReport -and !$r.remaining -and $r.status -eq 'checksComplete' -and $r.exitRequested -and $r.exitOk -and !$r.closeError -and !$r.releaseError){
        $r.status='passed'
    } else {
        if(!$r.failedAt){$r.failedAt='close'}
        $r.status='failed'
    }
    Save-State 'done'
}
if($r.status -ne 'passed'){exit 1}
