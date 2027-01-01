# Read-only replay on the dedicated desktop. Do not invoke the installer.
param(
    [Parameter(Mandatory=$true)][string]$UpgradeScript,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-f0-9]{32}\z')][string]$StepRun,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-fA-F0-9]{64}\z')][string]$PinnedBM02Hash,
    [ValidateNotNullOrEmpty()][string]$PinnedCompoundReceipt,
    [ValidateNotNullOrEmpty()][string]$PinnedCompoundFacts,
    [ValidatePattern('^[a-fA-F0-9]{64}\z')][string]$PreviousHash
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if(($PinnedCompoundReceipt -or $PinnedCompoundFacts) -and !$PinnedBM02Hash){
    throw 'Compound exit requires a BM02 source hash'
}
$base="$env:LOCALAPPDATA\SWOffline"
$install="$env:ProgramW6432\SWPlateAssistant"

# Load only the named function definitions. The top-level package commands,
# startup settings and registration checks are never executed by this test.
$tokens=$null
$parseErrors=$null
$path=(Resolve-Path -LiteralPath $UpgradeScript).ProviderPath
$evidenceRoot=Split-Path -Parent $path
$ast=[System.Management.Automation.Language.Parser]::ParseFile($path,[ref]$tokens,[ref]$parseErrors)
if($parseErrors.Count){throw 'Upgrade script parse failure'}
foreach($name in 'Assert-Plain','Digest','Assert-Retained139','Get-BM02CompoundFailurePins','Resolve-BM02CompoundFailurePin','Assert-BM02Session','Assert-BM02Failure','Assert-BM02Delivery'){
    $definitions=@($ast.EndBlock.Statements | Where-Object {
        $_ -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $_.Name -ceq $name
    })
    if($definitions.Count -ne 1){throw "Expected one function $name"}
    . ([scriptblock]::Create($definitions[0].Extent.Text))
}
Assert-Plain $base
Assert-Plain "$base\result.json"
$json=Get-Content -LiteralPath "$base\result.json" -Raw -Encoding UTF8
$original=$json | ConvertFrom-Json
function Verify($Report) {
    if($StepRun -eq 'a0fc0c0b3f9c43bd9b2249f5cb194a61'){Assert-Retained139 $Report;return}
    if($Report.status -ceq 'passed'){Assert-BM02Delivery $Report}else{Assert-BM02Failure $Report}
}
Verify $original
function Reject-CompoundPin([string]$PinnedCompoundReceipt,[string]$PinnedCompoundFacts,[string]$StepRun){
    try{Verify $original}catch{return}
    throw 'BM02 upgrade accepted the wrong audit pin'
}
function Reject([string]$Key,$Value,[switch]$Trial) {
    $copy=$json | ConvertFrom-Json
    $target=if($Trial){$copy.trial}else{$copy}
    if($target.PSObject.Properties.Name -ccontains $Key){$target.$Key=$Value}
    else{$target | Add-Member -NotePropertyName $Key -NotePropertyValue $Value}
    try{Verify $copy}
    catch{return}
    throw "BM02 upgrade accepted bad $Key"
}
Reject mode 'engbm02conflictdrawing'
Reject inputPolicy 'shared'
if($StepRun -eq 'a0fc0c0b3f9c43bd9b2249f5cb194a61'){
    Reject status 'passed'
    Reject failedAt 'unknown'
    Reject closed $true
    Reject exitCode 0
    Reject remaining 0
    Reject beforeUnload 0
    Reject beforeClose 0
    Reject bm02SaveIssue 'unknown' -Trial
    Reject bm02Retained 'closed' -Trial
    Reject bm02Delivery 'SLDDRW+PDF' -Trial
    Reject bm02Source 'changed' -Trial
    Reject bm02Input 'changed' -Trial
    Reject-CompoundPin ('0'*64) 'override' $StepRun
    Reject-CompoundPin '' '' ('0'*32)
    & {
        $PinnedBM02Hash='0'*64
        try{Verify $original}catch{return}
        throw 'Round 139 accepted changed source pin'
    }
    & {
        $PreviousHash='0'*64
        try{Verify $original}catch{return}
        throw 'Round 139 accepted changed package pin'
    }
    # Inject one digest mismatch at a time, without writing to the fixture.
    $realDigest=${function:Digest}
    foreach($leaf in 'result.json','output.log','observed2.json','post.json','demo.SLDPRT','demo.SLDDRW',
            'SWDraft-88fb43946a394c07b754ff3008669fff.SLDDRW','SWPlateAssistant.dll','templates.json'){
        & {
            function Digest([string]$Path){
                if((Split-Path -Leaf $Path) -ceq $leaf){return '0'*64}
                & $realDigest $Path
            }
            try{Verify $original}catch{
                if($_.Exception.Message -cne "Round 139 evidence changed: $leaf"){throw}
                return
            }
            throw "Round 139 accepted changed $leaf"
        }
    }
    'PASS read-only upgrade preflight and mutation checks for retained failure 139'
    return
}
Reject remaining 1
Reject beforeClose 1
Reject exitCode 1
Reject eventCheck 'failed'
Reject bm02Source 'changed' -Trial
Reject partHash ('0'*64) -Trial
if($original.status -ceq 'failed'){
    Reject status 'passed'
    Reject failedAt 'unknown'
    Reject line 0
    Reject hresult 0
    Reject runId ('0'*32)
    Reject bm02FilesVerified $true
    Reject bm02DrawingSha256 ('0'*64) -Trial
    Reject bm02DatumPrompt 'absent' -Trial
    Reject bm02Blockers 'unknown' -Trial
    Reject hr '0' -Trial
    Reject fixtureId ('0'*32) -Trial
    if($original.mode -ceq 'engbm02lhpart'){
        Reject mode 'engbm02part'
        Reject line 328
        Reject probeHash ('0'*64)
        Reject process 1117
        Reject bm02Bound 'plain-through-2' -Trial
        Reject bm02Blockers 'H10' -Trial
    }elseif($original.mode -ceq 'engbm02compoundpart'){
        Reject mode 'engbm02part'
        Reject line 328
        if($original.line -eq 329){Reject line 327}else{Reject line 329}
        Reject engineerHash ('0'*64)
        Reject templateHash ('0'*64)
        Reject probeHash ('0'*64)
        Reject process ($original.process + 1)
        Reject monitorCorePercent ($original.monitorCorePercent + 0.001)
        Reject commandIds '41771,41770,41773'
        Reject probeCleanup $true
        Reject bm02Bound 'plain-through-2' -Trial
        Reject bm02Blockers 'H10' -Trial
        $matchFailure=$original.trial.bm02Blockers -ceq 'B14'
        $otherSite=if(!$matchFailure -and $original.trial.bm02RejectedSite -ceq 'T01'){'T02'}else{'T01'}
        Reject bm02RejectedSite $otherSite -Trial
        if($matchFailure){
            foreach($key in 'bm02RejectedSite','bm02Rejection'){
                Reject $key $null -Trial
                Reject $key '' -Trial
                Reject $key 'absent' -Trial
            }
        }else{
            Reject bm02Rejection ($original.trial.bm02Rejection+'-changed') -Trial
        }
        Reject bm02Delivery 'saved' -Trial
        Reject bm02PdfSha256 ('0'*64) -Trial
        if($PinnedCompoundReceipt){
            Reject-CompoundPin '' '' $StepRun
            Reject-CompoundPin '' $PinnedCompoundFacts $StepRun
            Reject-CompoundPin $PinnedCompoundReceipt '' $StepRun
            Reject-CompoundPin ('0'*64) $PinnedCompoundFacts $StepRun
            Reject-CompoundPin $PinnedCompoundReceipt ($PinnedCompoundFacts+':extra') $StepRun
            foreach($i in 0..5){
                $bad=$PinnedCompoundFacts.Split(':')
                $bad[$i]=@(('0'*32),('0'*64),('0'*64),'H10',$otherSite,'pair-check-0')[$i]
                Reject-CompoundPin $PinnedCompoundReceipt ($bad -join ':') $StepRun
            }
            $swapped=$PinnedCompoundFacts.Split(':')
            $swapped[3]=if($swapped[3] -ceq 'H53'){'B18'}else{'H53'}
            Reject-CompoundPin $PinnedCompoundReceipt ($swapped -join ':') $StepRun
            # Exercise the resolver directly so receipt mismatch cannot mask
            # malformed diagnostics or an attempted override of a fixed run.
            function Reject-CompoundShape([string]$StepRun,[string]$PinnedCompoundFacts){
                try{$null=Resolve-BM02CompoundFailurePin}catch{return}
                throw 'BM02 accepted a malformed or historical compound pin'
            }
            foreach($id in @((Get-BM02CompoundFailurePins).Keys)+@('9bb97e2a34b8487abc65fca49afd3f06')){
                Reject-CompoundShape $id $PinnedCompoundFacts
            }
            $prefix=($PinnedCompoundFacts.Split(':')[0..2] -join ':')+':'
            foreach($badDetail in 'H53:T01:pair-check-40/rows-1,2','H53:T01:pair-check-39/rows-1,2,3,4,5,6,7,8,9','H53:T01:pair-check-0','H53:T01:pair-check-55','H53:T03:pair-check-24',
                'B14:T01:absent','B14:absent:pair-check-24','B14::','B14:absent','B14:Absent:absent',
                'B18:absent:absent','H53:absent:absent',
                'H53:T01:Rim-1/neighbor-0/below-0/aim-0','B18:T02:pair-check-24',
                'B18:T01:Rim-2/Rim-3/neighbor-1/below-0/aim-0','B18:T01:View-1/Rim-2/neighbor-0/below-1/aim-0'){
                Reject-CompoundShape $StepRun ($prefix+$badDetail)
            }
        }
        Reject bm02Blockers 'B18/H53' -Trial
        # Another authorized clean exit cannot supply this run's identity.
        $pins=Get-BM02CompoundFailurePins
        foreach($otherRun in $pins.Keys){
            if($otherRun -ceq $StepRun){continue}
            $other=$pins[$otherRun]
            foreach($key in 'probeHash','engineerHash'){
                if($other[$key] -cne $original.$key){Reject $key $other[$key]}
            }
            foreach($key in 'fixtureId','partHash','bm02Blockers','bm02RejectedSite','bm02Rejection'){
                if($original.trial.PSObject.Properties.Name -cnotcontains $key -or
                   $other[$key] -cne $original.trial.$key){Reject $key $other[$key] -Trial}
            }
            if($other.bm02Blockers -cne $original.trial.bm02Blockers){
                $mixed=$json | ConvertFrom-Json
                $mixed.trial.bm02Blockers=$other.bm02Blockers
                foreach($key in 'bm02RejectedSite','bm02Rejection'){
                    $mixed.trial | Add-Member -NotePropertyName $key -NotePropertyValue $other[$key] -Force
                }
                $rejected=$false
                try{Verify $mixed}catch{$rejected=$true}
                if(!$rejected){throw 'BM02 upgrade accepted a different failure type'}
            }
            & {
                $StepRun=$otherRun
                Reject runId $StepRun
            }
        }
        # Matching the caller's run ID cannot authorize another failure.
        & {
            $StepRun='0'*32
            Reject runId $StepRun
        }
        & {
            $PinnedBM02Hash='0'*64
            try{Verify $original}catch{return}
            throw 'BM02 upgrade ignored the caller fixture pin'
        }
    }
    "PASS BM02 read-only upgrade preflight and mutation checks $($original.mode) prior failure $($original.trial.bm02Blockers)"
    return
}
Reject bm02FilesVerified $false
Reject bm02SavedPrinted0 'M10' -Trial
Reject bm02WorkMarks 'M10,M8' -Trial
foreach($key in 'bm02PdfSha256','bm02DrawingSha256'){
    Reject $key ('0'*64) -Trial
}
if($original.trial.entryPoint -ceq 'SLDDRW'){
    Reject bm02InputSha256 ('0'*64) -Trial
    Reject bm02Input 'changed' -Trial
    Reject bm02Repeat 'changed' -Trial
    Reject bm02KeptX '0,35' -Trial
    Reject bm02OpenLock 'unknown' -Trial
}
if($original.mode -ceq 'engbm02tapdrawing'){
    Reject mode 'engbm02tappart'
    Reject mode 'engbm02thindrawing'
    Reject entryPoint 'SLDPRT' -Trial
    Reject bm02Bound 'plain-through-2' -Trial
    Reject bm02TapDesign 'M6x1-6H:15/M8x1-6H:15' -Trial
    Reject bm02WorkThreads '0' -Trial
    Reject bm02SavedPrinted1 'M6' -Trial
}
if($original.mode -ceq 'engbm02suppresseddrawing'){
    Reject bm02Suppressed '170/90/10' -Trial
}
if($original.mode -cin 'engbm02finepart','engbm02finedrawing'){
    Reject bm02TapDesign 'M10x1.5-6H:15/M12x1.5-6H:15' -Trial
    Reject bm02WorkPrinted1 'M12' -Trial
    Reject bm02SavedPrinted0 'M10X1a25' -Trial
    Reject bm02Rim '35,30,8.5/90,30,10.5' -Trial
}
if($original.mode -cin 'engbm02lhpart','engbm02lhdrawing'){
    Reject bm02TapDesign 'M10x1.5-6H-RH:15/M8x1.25-6H-RH:15' -Trial
}
if($original.mode -cin 'engbm02compoundpart','engbm02compounddrawing'){
    Reject mode 'engbm02tappart'
    Reject bm02Rim '35,30,5/90,30,5' -Trial
    Reject bm02TapDesign 'M6x1-6H:15/M6x1-6H:15' -Trial
    Reject bm02WorkSegments '1/1' -Trial
    Reject bm02WorkXRefs 'E/E+S/E+S' -Trial
    Reject bm02SavedXRefs 'E/E+S/E+S' -Trial
    Reject bm02WorkYRefs 'E/E+S/E+E' -Trial
    Reject bm02SavedYRefs 'E/E+S/E+E' -Trial
    Reject bm02SavedPrinted0 'M6' -Trial
    Reject bm02SavedPrinted1 'M6:CB10Z4' -Trial
    Reject bm02SavedFace 'both' -Trial
}
if($original.mode -cin 'engbm02thinpart','engbm02thindrawing'){
    Reject mode 'engbm02tappart'
    Reject bm02ThinInput 'M8:blind:10/15' -Trial
    Reject bm02ThinThreadMm '9.99999999' -Trial
    Reject bm02ThinThreadMm '15' -Trial
    Reject bm02ThinThreadMm '10,0' -Trial
    Reject bm02ThinThreadMm 10 -Trial
    Reject bm02ThinThreadMm $null -Trial
    Reject bm02ExtraField '10' -Trial
    Reject bm02ThinWizard 'M8:blind:8/15' -Trial
    Reject bm02ThinWizard 'M8:through:10/10' -Trial
    Reject bm02TapDesign 'M6x1-6H:10/M8x1.25-6H:15' -Trial
    Reject bm02WorkThickness '15' -Trial
    Reject bm02SavedPrinted1 'M8:Z15' -Trial
    Reject bm02WorkRemaining '0/1' -Trial
    Reject bm02SavedFace 'both/front' -Trial
}
if($original.mode -cin 'engbm02depthpart','engbm02depthdrawing'){
    Reject bm02Bound 'tap-through-2' -Trial
    Reject bm02TapDesign 'M8x1.25-6H:25/M8x1.25-6H:20' -Trial
    Reject bm02WorkPrinted0 'M8:Z25' -Trial
    Reject bm02SavedPrinted1 'M8:Z20/D6.8:Z16/TIP118' -Trial
    Reject bm02Reopened '3' -Trial
    Reject bm02SavedSections '0' -Trial
    Reject bm02WorkRemaining '0/5' -Trial
    Reject bm02SavedFace 'both/back' -Trial
}
"PASS BM02 read-only upgrade preflight and mutation checks $($original.mode)"
