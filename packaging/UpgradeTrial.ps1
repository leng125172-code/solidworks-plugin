# Isolated Win10 test only. Run beside fresh, locally verified current.zip and previous.zip.
param(
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-fA-F0-9]{64}$')][string]$CurrentHash,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-fA-F0-9]{64}$')][string]$PreviousHash,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-f0-9]{32}$')][string]$StepRun,
    [ValidatePattern('^[a-fA-F0-9]{64}$')][string]$PinnedH13Hash,
    [ValidatePattern('^[a-fA-F0-9]{64}\z')][string]$PinnedH07Hash,
    [ValidatePattern('^[a-fA-F0-9]{64}\z')][string]$PinnedBM02Hash,
    [ValidateNotNullOrEmpty()][string]$PinnedCompoundReceipt,
    [ValidateNotNullOrEmpty()][string]$PinnedCompoundFacts,
    [ValidatePattern('^[a-fA-F0-9]{64}\z')][string]$PinnedArcReceipt,
    [ValidatePattern('^[a-fA-F0-9]{64}\z')][string]$PinnedPdfFailure,
    [ValidatePattern('^[a-fA-F0-9]{64}\z')][string]$PinnedNotchFailure,
    [ValidatePattern('^[a-fA-F0-9]{64}\z')][string]$PinnedNotchDrawing,
    [ValidatePattern('^[a-fA-F0-9]{64}\z')][string]$PinnedR3Recovery,
    [ValidatePattern('^[a-fA-F0-9]{64}\z')][string]$PinnedChannelReceipt,
    [ValidatePattern('^[a-fA-F0-9]{64}\z')][string]$PinnedFinishFixture
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if(($PinnedCompoundReceipt -or $PinnedCompoundFacts) -and !$PinnedBM02Hash){
    throw 'Compound exit requires a BM02 source hash'
}
if($PinnedFinishFixture -and @($PSBoundParameters.Keys | Where-Object {$_ -like 'Pinned*' -and $_ -ne 'PinnedFinishFixture'}).Count){throw 'Mixed finish fixture handoff'}
if($PinnedChannelReceipt -and ($PinnedR3Recovery -or $PinnedNotchDrawing -or $PinnedNotchFailure -or $PinnedPdfFailure -or $PinnedArcReceipt -or $PinnedBM02Hash -or $PinnedH13Hash -or $PinnedH07Hash -or $PinnedCompoundReceipt -or $PinnedCompoundFacts)){throw 'Mixed channel handoff'}
if($PinnedR3Recovery -and ($PinnedNotchDrawing -or $PinnedNotchFailure -or $PinnedPdfFailure -or $PinnedArcReceipt -or $PinnedBM02Hash -or $PinnedH13Hash -or $PinnedH07Hash)){throw 'Mixed R3 recovery handoff'}
if($PinnedNotchDrawing -and ($PinnedNotchFailure -or $PinnedPdfFailure -or $PinnedArcReceipt -or $PinnedBM02Hash -or $PinnedH13Hash -or $PinnedH07Hash)){throw 'Mixed notch drawing handoff'}
if($PinnedNotchFailure -and ($PinnedPdfFailure -or $PinnedArcReceipt -or $PinnedBM02Hash -or $PinnedH13Hash -or $PinnedH07Hash)){throw 'Mixed notch failure handoff'}
if($PinnedPdfFailure -and ($PinnedArcReceipt -or $PinnedBM02Hash -or $PinnedH13Hash -or $PinnedH07Hash)){throw 'Mixed PDF failure handoff'}
if($PinnedArcReceipt -and ($PinnedH13Hash -or $PinnedH07Hash -or $PinnedBM02Hash)){
    throw 'Arc slot exit requires its own evidence'
}
if(($PinnedH07Hash -and $PinnedH13Hash) -or ($PinnedBM02Hash -and ($PinnedH07Hash -or $PinnedH13Hash))){
    throw 'Only one previous fixture can be pinned'
}
$evidenceRoot=$PSScriptRoot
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
function Assert-H07Delivery($Report) {
    $t=$Report.trial
    if($Report.mode -cnotin 'engh07part','engh07drawing' -or $Report.status -cne 'passed' -or
       $Report.revision -ne '29.5.1' -or $Report.inputPolicy -ne 'dedicated-win10' -or
       $Report.PSObject.Properties.Name -match '^(h13|inputChanged|beforeRegister|registerRequestedAt|registeredAt|failedAt)' -or
       $Report.closeMethod -ne 'WM_CLOSE' -or !$Report.detachedAt -or
       $Report.monitorsBefore -ne 0 -or $Report.monitorCorePercent -lt 0 -or $Report.monitorCorePercent -ge 50 -or
       $Report.observationSeconds -lt 10 -or @($Report.monitorPids).Count -or @($Report.remainingPids).Count){
        throw 'Unverified H07 desktop exit'
    }
    foreach($key in 'loaded','unloaded','installModule','closed','exitOk','exitRequested','h07FilesVerified'){
        if($Report.$key -isnot [bool] -or !$Report.$key){throw "Missing H07 confirmation: $key"}
    }
    foreach($key in 'errorReport','preloaded','moduleBeforeLoad'){
        if($Report.$key -isnot [bool] -or $Report.$key){throw "Unexpected H07 session flag: $key"}
    }
    foreach($key in 'beforeClose','beforeUnload','loadCode','unloadCode','exitCode','remaining'){
        if($Report.$key -ne 0){throw "Unclean H07 session: $key"}
    }
    $expanded=$Report.mode -eq 'engh07drawing' -and $t.h07Formats -ceq 'default/none/DWG/all'
    $formats=if($expanded){'SLDDRW+PDF+DWG+DXF'}else{'SLDDRW+PDF'}
    $deliveryCount=if($expanded){4}else{2}
    if($t.stage -ne 'passed' -or $t.h07Source -ne 'unchanged' -or $t.partHash -ne $PinnedH07Hash -or
       $t.fixtureId -cnotmatch '^[a-f0-9]{32}\z' -or $t.h07Bound -ne 'H07' -or $t.h07Reopened -ne '3' -or
       $t.draftPair -ne 'saved' -or $t.h07Delivery -ne $formats -or $t.h07ReviewButton -ne 'available' -or
       $t.h07Rim -ne '75,45,15' -or
       $t.h07SheetMm -notin '210x297','420x297' -or
       $t.PSObject.Properties.Name -match '^(h13|h07(Cut|Section|Preview|Auxiliary|Discard|Pilot|Blockers|Check)|draftDiscard|deliveryBlocked)'){
        throw 'Unverified installed H07 delivery'
    }
    foreach($prefix in 'h07Work','h07Saved'){
        $expected=@{X='0,75';Y='0,45,90';Widths='120';XOverrides='0';YOverrides='0'
                    Views='3';Sections='0';Face='front';Marks='D6:THRU,D10:Z10,D15:Z4';References='verified'}
        foreach($axis in 'X','Y'){
            $count=if($axis -eq 'X'){2}else{3}
            $name=$prefix+$axis+'Refs'
            $refs=$t.$name
            if($refs -isnot [string] -or $refs.Split('/').Length -ne $count -or
               @($refs.Split('/') -cnotmatch '^(?=.*E)[ES](?:\+[ES])*\z').Count -ne 0){
                throw "Unverified H07 coordinate references: $name"
            }
        }
        foreach($suffix in $expected.Keys){
            $name=$prefix+$suffix
            if($t.$name -cne $expected[$suffix]){throw "Unexpected H07 result: $name"}
        }
    }
    $fixture=Join-Path "$base\fixtures" $t.fixtureId
    $leaf='demo-'+[char]0x590D+[char]0x6838
    $output=Join-Path $fixture $leaf
    foreach($dir in @("$base\fixtures",$fixture,$output,$install)){Assert-Plain $dir}
    $files=@{partHash="$fixture\demo.SLDPRT";h07DrawingSha256="$output\$leaf.SLDDRW";h07PdfSha256="$output\$leaf.pdf"}
    if($Report.mode -eq 'engh07drawing'){
        if($t.entryPoint -ne 'SLDDRW' -or $t.h07Input -ne 'unchanged' -or $t.h07Initial -ne '3/0/0' -or
           $t.h07KeptX -ne '0,75' -or $t.h07Repeat -ne 'unchanged'){throw 'Unexpected H07 source drawing'}
        if($expanded){
            $files.h07DwgSha256="$output\$leaf.dwg"
            $files.h07DxfSha256="$output\$leaf.dxf"
        }
        $files.h07InputSha256="$fixture\demo.SLDDRW"
    }elseif($t.entryPoint -ne 'SLDPRT' -or $t.PSObject.Properties.Name -match '^h07(Input|Initial|KeptX|Repeat|OpenLock)'){
        throw 'Unexpected H07 source part'
    }
    if(@(Get-ChildItem -LiteralPath $fixture -Force).Count -ne ($files.Count-$deliveryCount+1) -or
       @(Get-ChildItem -LiteralPath $output -Force).Count -ne $deliveryCount){throw 'Unexpected H07 fixture content'}
    $seen=@{}
    foreach($key in $files.Keys){
        $sha=$t.$key
        if($sha -cnotmatch '^[a-f0-9]{64}\z' -or $seen.ContainsKey($sha) -or
           (Digest $files[$key]) -ne $sha){throw "H07 file changed: $key"}
        $seen[$sha]=$true
    }
    if((Digest "$install\SWPlateAssistant.dll") -ne $Report.engineerHash -or
       (Digest "$install\templates.json") -ne $Report.templateHash -or
       $Report.probeHash -eq $Report.engineerHash){throw 'Installed H07 candidate changed'}
}
function Get-BM02CompoundFailurePins {
    # Each run binds one installed build, fixture, blocker detail and complete
    # guest result. The host output.log also contains probeCleanup, which is
    # appended only after the guest snapshot and is not part of guestReceipt.
    return @{
        'e8511f187d454ba89d0dcc04851acac9'=@{ # 117
            guestReceipt='A8AF7A3260E069367DB5C7C69D15E5D898FBA4E0E2F56F3B6DEDF9F2AA2793D1'
            probeHash='4AFD5E4C59C7579356142ED9641C9BD8976C278FFE10B63CD3F4934C9862F6AD'
            engineerHash='881C7213CF3A80DA5AF0EBA45B9F9EEE6DDC6D3421D7E214589A1742167C3A06'
            fixtureId='53938d5689d9477eacb177b08af06e62'
            partHash='b85762999aed710ff289fb87c6ab304f66930686cf461b52c5e1dc6e6e3cb622'
            bm02Blockers='B18'
            bm02RejectedSite='T01'
            bm02Rejection='Rim-39/neighbor-0/below-39/aim-0'
        }
        'fe78b31a3864410baa928bc195b4ac78'=@{ # 118
            guestReceipt='A87D5C9B695299A323F74EF517EF877AB920B2F3C8ABFEF2BE31712825B6F7C6'
            probeHash='EDE8E91C7947F6008ED4CB7DC986FD8074406DD156BC36194D11BF6352A945DF'
            engineerHash='46FAEAABBCEB47E0E8ABDF390B0D62A39781BA6B0E82803882E640847A6C62E3'
            fixtureId='cc85620deb2a4c288b80a41b44780f6e'
            partHash='98b0fe4a352d46c9751e04854983a102ece040b9b641fb93b15bcfaaedd17b38'
            bm02Blockers='B18'
            bm02RejectedSite='T01'
            bm02Rejection='Rim-39/neighbor-0/below-39/aim-0/tip-4/4/39/-4673,543,-95,-147/-6402,-1237/-147'
        }
        '20a5e33ba9eb4b7cbd331629d5cac469'=@{ # 119
            guestReceipt='D1CBBD589D0371BDC23F4E8909D97DF1927BD53F30F00D0BAA2C6E7414CF9498'
            probeHash='60E4CC8985B6D4BEAD9273591638172BE43EB5010A46435D3E3C9D6D0BCF70A5'
            engineerHash='9AEDB1C70AF7DCFC3CA95D34100BDF64B092ED2E7690A204CCC1F60B2DAB959D'
            fixtureId='0ccd88a24c2e4bb9ac6a734964e0d64d'
            partHash='8036258f5f039f64c663c0cdf7f4e421304381d139ae5b7ca2916b692c27516e'
            bm02Blockers='B18'
            bm02RejectedSite='T01'
            bm02Rejection='Rim-39/neighbor-0/below-39/aim-0/tip-4/4/39/-95,-147,-4673,543/-95,-147/-147'
        }
        '64dd834006864894befdbdae4b78e166'=@{ # 120
            guestReceipt='899E6437C9ADD59C450E4D73F6FB57158511ECCB1B92F94F58D7940718ED5897'
            probeHash='47FADD0A1D39E0206D7FD0ADDE56E1AE4EB85B967A3525B78AA56F9446D2B665'
            engineerHash='F4E35BFE0595AB7A0090568172F44F88D5BD107D7AE9EA845E8426DCEEEE31E3'
            fixtureId='b254d8c3612444f5a9194ecbc177e85f'
            partHash='6832374bdcfae1f15eb9eec3efabbbe41583d65f2cc1db2ab9b46a60bcb9833c'
            bm02Blockers='H53'
            bm02RejectedSite='T01'
            bm02Rejection='pair-check-24'
        }
        'b8dcf707540247fb800fdf11d6b67b61'=@{ # 121
            guestReceipt='E1151132C2B6D0EA4F2B71E99E4CB95D82EA8F4191F38CFDF0549B27570CCFD2'
            probeHash='EE4D273F5E90D642A7FCD90E3B9598FF4225761FE53A7BF4BE0B866CE22BDBA8'
            engineerHash='E6918DBC47B7A480A0FF943FDC686DFC37EE73A50DD0226AB8EF15A4094740D5'
            fixtureId='e542647c6e104797a7edcaba68f7dd1d'
            partHash='67788708456a1b06a4f67c21b742f9e13196fe082bf049a9b078a63b84a0c464'
            bm02Blockers='B18'
            bm02RejectedSite='T01'
            bm02Rejection='Rim-39/neighbor-0/below-39/aim-0/tip-4/8/4/39/-95,-147,-4673,543/-95,-147/-147'
        }
        '2b5b9d5befca42e39d0ae453811edb21'=@{ # 122
            guestReceipt='DF2C0DC85F5421FED1D64D1C20331731F999F95EB3392098BB218F943F81F19B'
            probeHash='4DACA8E6EEE967D3F761E925D9CF1EE0E602233ACF90AE1D93D7D5FB52922CAE'
            engineerHash='D79C45FF88870E5980F47AC839078090F200BFAC3428DC63F8000A3ACE25DE78'
            fixtureId='7598ba3b1a0c4f52a0d2c9ceed630a83'
            partHash='e67b6944fd5425b9cb8f427a2557a443570f45f1a8d18d19e79057fa060250db'
            bm02Blockers='B18'
            bm02RejectedSite='T01'
            bm02Rejection='Rim-39/neighbor-0/below-39/aim-0/tip-4/8/4/39/-95,-147,-4673,543/-95,-147/-147/refresh-2/-174,20/-95,-147'
        }
        '29bc0e76f6e84d7eaab0b9a3da1de55e'=@{ # 123
            guestReceipt='00210AA98221404ECEB8E038A103A9592B325B10BFE0C54FA081D8758E9C87FC'
            probeHash='61E36731EBFF1342FA0F7796A048C9FA9B0C0F3C64A9DADB5BB29F5393849892'
            engineerHash='7CB343FF559C25A23F95966F06998936922E30825FE500F50B8693CE86FD5E48'
            fixtureId='a235ea3dd61943dd822ad8dbfca5a152'
            partHash='b98395ade0227d758a087c2b466222cae24451288272615cbd99e1503b2b57f8'
            bm02Blockers='H53'
            bm02RejectedSite='T01'
            bm02Rejection='pair-check-13'
        }
    }
}
function Resolve-BM02CompoundFailurePin {
    # Both values must be supplied independently of the guest snapshot. The
    # caller audits output.log, package and controller results on the host.
    $pins=Get-BM02CompoundFailurePins
    if(!$PinnedCompoundReceipt -and !$PinnedCompoundFacts){return $pins[$StepRun]}
    if(!$PinnedBM02Hash -or $StepRun -cnotmatch '^[a-f0-9]{32}\z' -or
       $StepRun -ceq '9bb97e2a34b8487abc65fca49afd3f06' -or $pins.ContainsKey($StepRun)){
        throw 'Invalid compound run or attempt to override a historical pin'
    }
    if($PinnedCompoundReceipt -notmatch '^[a-fA-F0-9]{64}\z' -or !$PinnedCompoundFacts -or
       $PinnedCompoundFacts.Length -gt 640){throw 'Missing or invalid TC-TAP-04 audit parameters'}
    # fixture:probe DLL:installed DLL:blocker:site:diagnostic
    $fields=$PinnedCompoundFacts.Split(':')
    # R133 added two desktop controller lines. The host pins that layout
    # explicitly. Keep exact failure locations for prior controllers.
    $newLayout=$fields.Count -eq 7 -and $fields[6] -ceq '329'
    if((!$newLayout -and $fields.Count -ne 6) -or $fields[0] -cnotmatch '^[a-f0-9]{32}\z' -or
       $fields[0] -ceq $StepRun -or $fields[1] -cnotmatch '^[A-Fa-f0-9]{64}\z' -or
       $fields[2] -cnotmatch '^[A-Fa-f0-9]{64}\z' -or $fields[1] -eq $fields[2] -or
       $fields[3] -cnotin 'B14','B18','H53' -or
       ($fields[3] -cne 'B14' -and $fields[4] -cnotin 'T01','T02')){
        throw 'Invalid TC-TAP-04 fixture, module or failure identity'
    }
    foreach($old in $pins.Values){
        if($old.guestReceipt -eq $PinnedCompoundReceipt -or $old.fixtureId -eq $fields[0]){
            throw 'Historical TC-TAP-04 receipt or fixture reused'
        }
    }
    if($fields[3] -ceq 'B14'){
        if($fields[4] -cne 'absent' -or $fields[5] -cne 'absent'){
            throw 'B14 requires explicit absence of site and diagnostic'
        }
    }elseif($fields[3] -ceq 'H53'){
        # CapturePlateIssue has 54 known pair checks. Never accept 0 (unknown).
        if($fields[5] -cnotmatch '^pair-check-(?:[1-9]|[1-4][0-9]|5[0-4]|40/rows--?[0-9]{1,6}(?:,-?[0-9]{1,6}){8})\z'){
            throw 'Unknown H53 diagnostic'
        }
    }else{
        $names='Reference','Display','Anchor','Rim','View','Zone','Paper','Outline','Rows',
               'Text','Dimension','Leader','Cross','Move','Extent','Line'
        $count='(?:'+($names -join '|')+')-[1-9][0-9]?'
        $pattern='^('+$count+'(?:/'+$count+'){0,15})/neighbor-[0-9]{1,2}/below-[0-9]{1,2}/aim-[01]'+
                 '(?:/tip-[0-4]/[0-9](?:/[0-9])?/[0-9]{1,2}/-?[0-9]{1,6}(?:,-?[0-9]{1,6}){0,3}'+
                 '/-?[0-9]{1,6}(?:,-?[0-9]{1,6})?/-?[0-9]{1,6})?'+
                 '(?:/refresh-[0-2](?:/-?[0-9]{1,6}(?:,-?[0-9]{1,6})?){2})?\z'
        $layout=[regex]::Match($fields[5],$pattern)
        if(!$layout.Success){throw 'Unknown B18 diagnostic'}
        $last=-1
        foreach($item in $layout.Groups[1].Value.Split('/')){
            $index=[Array]::IndexOf($names,$item.Split('-')[0])
            if($index -le $last){throw 'Repeated or unordered B18 diagnostic'}
            $last=$index
        }
    }
    $pin=@{guestReceipt=$PinnedCompoundReceipt.ToUpperInvariant()
           probeHash=$fields[1].ToUpperInvariant();engineerHash=$fields[2].ToUpperInvariant()
           fixtureId=$fields[0];partHash=$PinnedBM02Hash.ToLowerInvariant();bm02Blockers=$fields[3]}
    if($newLayout){$pin.desktopLine=329}
    if($fields[3] -cne 'B14'){
        $pin.bm02RejectedSite=$fields[4]
        $pin.bm02Rejection=$fields[5]
    }
    return $pin
}
# Round 139 failed both delivery and automatic shutdown. Only this exact
# snapshot plus the independently recorded close and post-check permit an
# upgrade. Neither exit code was observed. Never synthesize a clean session.
function Assert-Retained139($Report) {
    $run='a0fc0c0b3f9c43bd9b2249f5cb194a61'
    $part='9618b5347c034e8d691e316bbe4e3e889ba440bb078f89e0dafa7a28763a2c39'
    if($StepRun -cne $run -or $PinnedBM02Hash -ne $part -or $PinnedCompoundReceipt -or $PinnedCompoundFacts -or
       $PreviousHash -ne '4299d7944b43db141189995fd9dd8952b5f00e9c9e8a1e5a5b329f850f545907'){
        throw 'Expected the pinned round 139 failure and package'
    }
    $fixture="$base\fixtures\c51ae6460f96445db136e6607bb54e28"
    foreach($dir in @($base,"$base\fixtures",$fixture,$install,$evidenceRoot)){Assert-Plain $dir}
    if(@(Get-ChildItem -LiteralPath $fixture -Force).Count -ne 3){throw 'Unexpected round 139 fixture content'}
    # Copy output.log, observed2.json and post.json byte-for-byte from the
    # host archive beside UpgradeTrial.ps1. Recheck all three CAD files in place.
    $files=@{
        "$base\result.json"='9506f2ed6dbfd544a38cf29ee92d00f2f58b63952d15c20418e4408e88244d61'
        "$evidenceRoot\output.log"='12a382e5fe7dd4573e15e1efc1311b8060e6363759da68027bc1331f7b6ee4f5'
        "$evidenceRoot\observed2.json"='a797909e2a0a726ccbaa342a066cc96c5f1b9b5491e0896cd391793270d5bc58'
        "$evidenceRoot\post.json"='dd9258e3ada98aabc836c17a30700e1e5261efb420f7fba24f8b0ecfad6e489b'
        "$fixture\demo.SLDPRT"=$part
        "$fixture\demo.SLDDRW"='4c7612fa7859d24cba99d71370052830fc22ce745aac0fe9f756667c65c7d1ec'
        "$fixture\SWDraft-88fb43946a394c07b754ff3008669fff.SLDDRW"='821aad827f9240a8b97a3ffc24c3450c02f003427a283d902a102bb5c47fba8e'
        "$install\SWPlateAssistant.dll"='aaa6d77713e317a09dfe50226ba3a7c2c3a4f6aff4266f668e7835e3834e46b4'
        "$install\templates.json"='d9a98e78c5c3eb0a2b9e158db307437973f5270391da3b5808b99a1332234572'
    }
    foreach($path in $files.Keys){
        $file=Get-Item -LiteralPath $path -Force
        if($file.PSIsContainer -or $file.Name -cne (Split-Path -Leaf $path) -or (Digest $path) -ne $files[$path]){
            throw "Round 139 evidence changed: $($file.Name)"
        }
    }
    $snapshot=Get-Content -LiteralPath "$base\result.json" -Raw | ConvertFrom-Json
    if((ConvertTo-Json -InputObject $Report -Depth 6 -Compress) -cne
       (ConvertTo-Json -InputObject $snapshot -Depth 6 -Compress)){
        throw 'Round 139 session changed'
    }
}
function Assert-BM02Session($Report,[bool]$Delivered) {
    $expected=@{runId=$StepRun;phase='done';eventCheck='clear';mode='engbm02part'
                inputPolicy='dedicated-win10';revision='29.5.1';closeMethod='WM_CLOSE'}
    $yes='frameReady','loaded','unloaded','installModule','closed','exitOk','exitRequested'
    $no='errorReport','preloaded','moduleBeforeLoad'
    $zero='monitorsBefore','beforeClose','beforeUnload','loadCode','unloadCode','exitCode','remaining'
    $times='startedAt','trialEnded','unloadedAt','detachedAt','closeRequestedAt','observedAt','finishedAt'
    $hashes='engineerHash','templateHash','probeHash'
    $other='session','process','monitorSamples','monitorCorePercent','commandIds','trial',
           'observationSeconds','monitorDuringClose','remainingPids','monitorPids'
    # B14, B18 and H53 are eligible only for individually pinned clean exits.
    $round84=$StepRun -ceq '9bb97e2a34b8487abc65fca49afd3f06'
    $compoundFailure=Resolve-BM02CompoundFailurePin
    if($Delivered){
        if($round84){throw 'Round 84 did not deliver'}
        if($compoundFailure){throw 'Pinned TC-TAP-04 run did not deliver'}
        $expected.status='passed'
        if($Report.mode -isnot [string] -or $Report.mode -cnotin 'engbm02part','engbm02tappart','engbm02tapdrawing',
           'engbm02suppresseddrawing','engbm02lhpart','engbm02lhdrawing','engbm02finepart','engbm02finedrawing','engbm02depthpart','engbm02depthdrawing','engbm02thinpart','engbm02thindrawing','engbm02compoundpart','engbm02compounddrawing'){
            throw 'Unexpected BM02 delivery mode'
        }
        $expected.mode=$Report.mode
        $yes+='bm02FilesVerified'
    }else{
        $expected.status='failed'
        if($round84){
            $expected.mode='engbm02lhpart'
            $expected.commandIds='41771,41770,41772'
            $expected.probeHash='C92E531A99B0B01BCE7584C34D99FE376F8A1BC874CA2F08B5CDE8AB3841CBB5'
            $expected.engineerHash='F53CA38190FA5A800AD5E311215C7DB7BFEF402FDE8E55FACF7A5403D46CC6CA'
            $expected.templateHash='D9A98E78C5C3EB0A2B9E158DB307437973F5270391DA3B5808B99A1332234572'
            if($Report.line -isnot [int] -and $Report.line -isnot [long]){throw 'Invalid B18 failure line'}
            if($Report.hresult -isnot [int] -and $Report.hresult -isnot [long]){throw 'Invalid B18 error'}
            if($Report.line -ne 327 -or $Report.session -ne 1 -or $Report.process -ne 1116 -or
               $Report.monitorSamples.Count -ne 7 -or $Report.monitorCorePercent -ne 1.126 -or
               $Report.observationSeconds -ne 10){throw 'Unexpected B18 session'}
        }elseif($compoundFailure){
            $failureLine=if($compoundFailure.ContainsKey('desktopLine')){$compoundFailure.desktopLine}else{327}
            if(($Report.line -isnot [int] -and $Report.line -isnot [long]) -or $Report.line -ne $failureLine -or
               ($Report.hresult -isnot [int] -and $Report.hresult -isnot [long]) -or
               $Report.session -ne 1 -or $Report.observationSeconds -ne 10){
                throw 'Unexpected TC-TAP-04 desktop failure'
            }
            $expected.mode='engbm02compoundpart'
            $expected.commandIds='41771,41770,41772'
            $expected.probeHash=$compoundFailure.probeHash
            $expected.engineerHash=$compoundFailure.engineerHash
            $expected.templateHash='D9A98E78C5C3EB0A2B9E158DB307437973F5270391DA3B5808B99A1332234572'
            # Pin the entire ordered guest receipt including timestamps and CPU samples.
            $bytes=[Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject $Report -Depth 6 -Compress))
            $sha=[Security.Cryptography.SHA256]::Create()
            try{$receipt=[BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','')}
            finally{$sha.Dispose()}
            if($receipt -cne $compoundFailure.guestReceipt){
                throw 'TC-TAP-04 failure receipt changed'
            }
        }
        $expected.failedAt=$expected.mode
        $other+=@('line','hresult')
        if($Report.line -lt 1 -or $Report.hresult -ne -2146233087){throw 'Unexpected BM02 desktop failure'}
    }
    # result.json is written before task.ps1 emits probeCleanup on stdout.
    # Reject extra error fields, registration attempts and unrelated evidence.
    $keys=@($expected.Keys)+$yes+$no+$zero+$times+$hashes+$other
    if(@($Report.PSObject.Properties.Name | Where-Object {$_ -cnotin $keys}).Count -or
       $StepRun -cnotmatch '^[a-f0-9]{32}\z'){
        throw 'Unexpected BM02 session data'
    }
    foreach($key in $expected.Keys){
        if($Report.$key -isnot [string] -or $Report.$key -cne $expected[$key]){throw "Unexpected BM02 session: $key"}
    }
    foreach($key in ($yes+$no)){
        if($Report.$key -isnot [bool] -or $Report.$key -ne ($key -in $yes)){throw "Invalid BM02 flag: $key"}
    }
    foreach($key in $zero){
        if(($Report.$key -isnot [int] -and $Report.$key -isnot [long]) -or $Report.$key -ne 0){
            throw "Unclean BM02 session: $key"
        }
    }
    $last=[datetimeoffset]::MinValue
    foreach($key in $times){
        if(!$Report.$key -or [datetimeoffset]$Report.$key -lt $last){throw "Invalid BM02 timestamp: $key"}
        $last=[datetimeoffset]$Report.$key
    }
    foreach($key in $hashes){
        if($Report.$key -isnot [string] -or $Report.$key -notmatch '^[a-f0-9]{64}\z'){throw "Invalid BM02 hash: $key"}
    }
    if($Report.session -lt 1 -or $Report.process -lt 1 -or
       $Report.monitorSamples.Count -lt 3 -or $Report.monitorCorePercent -lt 0 -or $Report.monitorCorePercent -ge 50 -or
       $Report.observationSeconds -lt 10 -or $null -ne $Report.monitorDuringClose -or
       $Report.monitorPids -isnot [array] -or $Report.monitorPids.Count -or
       $Report.remainingPids -isnot [array] -or $Report.remainingPids.Count -or
       $Report.commandIds -isnot [string] -or $Report.commandIds -cnotmatch '^[1-9][0-9]*(,[1-9][0-9]*){2}\z'){
        throw 'Unverified BM02 desktop exit'
    }
    Assert-Plain $install
    if((Digest "$install\SWPlateAssistant.dll") -ne $Report.engineerHash -or
       (Digest "$install\templates.json") -ne $Report.templateHash -or
       $Report.probeHash -eq $Report.engineerHash){throw 'Installed BM02 candidate changed'}
}
function Assert-BM02Failure($Report) {
    # H10 on plain parts, or explicitly pinned B14/B18/H53 sessions.
    # This permits a package upgrade only. No output or trial pass is expected.
    Assert-BM02Session $Report $false
    $t=$Report.trial
    $facts=@{stage='bm02CommandError';commandIds=$Report.commandIds;entryPoint='SLDPRT'
             bm02Bound='plain-through-2';bm02DatumPrompt='verified';bm02Blockers='H10'
             bm02Source='unchanged';error='InvalidOperationException';hr='-2146233079'}
    if($Report.mode -ceq 'engbm02lhpart'){
        $facts.bm02Bound='tap-lh-through-2'
        $facts.bm02Blockers='B18'
        $facts.fixtureId='9c1475a6bf54482ba2d50262e53f7486'
        $facts.partHash='4a2c58098b756b06315bf6bcde164c2d4b1cdedc0f0057262eb6a45f63d1deb5'
    }elseif($Report.mode -ceq 'engbm02compoundpart'){
        $pin=Resolve-BM02CompoundFailurePin
        if(!$pin){throw 'Unknown TC-TAP-04 failure run'}
        $facts.bm02Bound='tap-compound-2'
        $facts.bm02Blockers=$pin.bm02Blockers
        # For B14 the trial key allowlist below excludes both properties,
        # including null values and the CLI acknowledgement "absent".
        if($pin.bm02Blockers -cne 'B14'){
            $facts.bm02RejectedSite=$pin.bm02RejectedSite
            $facts.bm02Rejection=$pin.bm02Rejection
        }
        $facts.fixtureId=$pin.fixtureId
        $facts.partHash=$pin.partHash
    }
    foreach($key in $facts.Keys){
        if($t.$key -isnot [string] -or $t.$key -cne $facts[$key]){throw "Unexpected BM02 failure: $key"}
    }
    $trialKeys=@($facts.Keys)+@('fixtureId','partHash')
    if(@($t.PSObject.Properties.Name | Where-Object {$_ -cnotin $trialKeys}).Count -or
       $t.fixtureId -isnot [string] -or $t.fixtureId -cnotmatch '^[a-f0-9]{32}\z' -or
       $t.partHash -isnot [string] -or $t.partHash -cnotmatch '^[a-f0-9]{64}\z' -or $t.partHash -ne $PinnedBM02Hash){
        throw 'Unverified BM02 fixture identity'
    }
    $fixture=Join-Path "$base\fixtures" $t.fixtureId
    foreach($dir in @("$base\fixtures",$fixture)){Assert-Plain $dir}
    $files=@(Get-ChildItem -LiteralPath $fixture -Force)
    if($files.Count -ne 1 -or $files[0].PSIsContainer -or $files[0].Name -cne 'demo.SLDPRT' -or
       (Digest "$fixture\demo.SLDPRT") -ne $PinnedBM02Hash){throw 'BM02 source or fixture content changed'}
}
function Assert-BM02Delivery($Report) {
    # CAD delivery and clean exit permit an upgrade. PDF layout is evaluated
    # independently on the host and is not certified by this preflight.
    Assert-BM02Session $Report $true
    $t=$Report.trial
    $facts=@{stage='passed';commandIds=$Report.commandIds;entryPoint='SLDPRT'
             bm02Bound='plain-through-2';bm02DatumPrompt='verified';bm02Source='unchanged'
             bm02SheetMm='420x297';bm02Rim='35,30,5/90,30,6.8';bm02ReviewButton='available'
             bm02Formats='default';bm02SavePrompt='verified';draftPair='saved'
             bm02Delivery='SLDDRW+PDF';bm02Reopened='3'}
    $through=[string][char]0x8D2F+[char]0x7A7F
    $view=@{Views='3';Sections='0';Face='both';Remaining='0/0';Segments='1/1';Threads='0'
            Thickness='15';Widths='250';X='0,35,90';XOverrides='0';XRefs='E/E+S/E+S'
            Y='0,30,150';YOverrides='0';YRefs='E/E+S/E+E';Marks='D5:THRU,D6.8:THRU'
            Printed0="<MOD-DIAM>5$through";Printed1="<MOD-DIAM>6.80$through";References='verified'}
    $drawing=$Report.mode -cin 'engbm02tapdrawing','engbm02suppresseddrawing','engbm02lhdrawing','engbm02finedrawing','engbm02depthdrawing','engbm02thindrawing','engbm02compounddrawing'
    if($drawing){
        $facts.entryPoint='SLDDRW'
        $facts.bm02Input='unchanged'
        $facts.bm02Initial='4/0/0'
        $facts.bm02KeptX='0,35,90'
        $facts.bm02Repeat='unchanged'
        # A transient lock may exist during reopen. No lock may remain on disk.
        if($t.bm02OpenLock -isnot [string] -or $t.bm02OpenLock -cnotin 'present','absent'){
            throw 'Invalid BM02 open lock observation'
        }
        $facts.bm02OpenLock=$t.bm02OpenLock
    }
    if($Report.mode -ceq 'engbm02suppresseddrawing'){
        $facts.bm02Suppressed='170/90/12'
    }elseif($Report.mode -cin 'engbm02lhpart','engbm02lhdrawing'){
        $facts.bm02Bound='tap-lh-through-2'
        $facts.bm02TapDesign='M10x1.5-6H-LH:15/M8x1.25-6H-RH:15'
        $facts.bm02Rim='35,30,8.5/90,30,6.8'
        $view.Threads='2'
        $view.Marks='M10-LH,M8'
        $view.Printed0='M10-LH'
        $view.Printed1='M8'
    }elseif($Report.mode -cin 'engbm02finepart','engbm02finedrawing'){
        $facts.bm02Bound='tap-fine-through-2'
        $facts.bm02TapDesign='M10x1.25-6H:15/M12x1.5-6H:15'
        $facts.bm02Rim='35,30,8.8/90,30,10.5'
        $view.Threads='2'
        $view.Marks='M10X1.25,M12X1.5'
        $view.Printed0='M10X1.25'
        $view.Printed1='M12X1.5'
    }elseif($Report.mode -cin 'engbm02depthpart','engbm02depthdrawing'){
        $facts.bm02Bound='tap-depth-2'
        $facts.bm02TapDesign='M8x1.25-6H:25/M8x1.25-6H:16'
        $facts.bm02Rim='35,30,6.8/90,30,6.8'
        $facts.bm02Reopened='4'
        $view.Views='4'
        $view.Sections='1'
        $view.Face='both/front'
        $view.Remaining='0/2.957074'
        $view.Segments='1/2'
        $view.Thickness='25'
        $view.Threads='2'
        $view.Marks='M8,M8:Z16/D6.8:Z20/TIP118'
        $view.Printed0='M8'
        $view.Printed1='M8:Z16/D6.8:Z20/TIP118'
    }elseif($Report.mode -cin 'engbm02compoundpart','engbm02compounddrawing'){
        $facts.bm02Bound='tap-compound-2'
        $facts.bm02TapDesign='M6x1-6H:14/M6x1-6H:10'
        $facts.bm02Rim='35,30,7/90,30,10'
        # The compound fixture references model edges on both ordinate axes.
        $view.XRefs='E/E+E/E+E'
        $view.YRefs='E/E+E/E+E'
        $view.Face='front/front'
        $view.Segments='2/2'
        $view.Threads='2'
        $view.Marks='M6:C1X45,M6:CB10Z5'
        $view.Printed0='M6:C1X45'
        $view.Printed1='M6:CB10Z5'
    }elseif($Report.mode -cin 'engbm02thinpart','engbm02thindrawing'){
        $facts.bm02Bound='tap-through-2'
        $facts.bm02ThinInput='M8:blind:15/15'
        $facts.bm02ThinWizard='M8:blind:10/15'
        # Invariant round-trip mm at 10 mm, including the adjacent doubles.
        # Do not accept rounded display text as the raw Wizard measurement.
        if($t.bm02ThinThreadMm -isnot [string] -or
           $t.bm02ThinThreadMm -cnotin '10','9.999999999999998','10.000000000000002'){
            throw 'Unverified BM02 thin plate thread depth'
        }
        $facts.bm02ThinThreadMm=$t.bm02ThinThreadMm
        $facts.bm02TapDesign='M6x1-6H:10/M8x1.25-6H:10'
        $view.Thickness='10'
        $view.Threads='2'
        $view.Marks='M6,M8'
        $view.Printed0='M6'
        $view.Printed1='M8'
    }elseif($Report.mode -cin 'engbm02tappart','engbm02tapdrawing'){
        $facts.bm02Bound='tap-through-2'
        $facts.bm02TapDesign='M6x1-6H:15/M8x1.25-6H:15'
        $view.Threads='2'
        $view.Marks='M6,M8'
        $view.Printed0='M6'
        $view.Printed1='M8'
    }
    foreach($prefix in 'bm02Work','bm02Saved'){
        foreach($key in $view.Keys){$facts[$prefix+$key]=$view[$key]}
    }
    foreach($key in $facts.Keys){
        if($t.$key -isnot [string] -or $t.$key -cne $facts[$key]){throw "Unexpected BM02 delivery: $key"}
    }
    $trialKeys=@($facts.Keys)+@('fixtureId','partHash','bm02DrawingSha256','bm02PdfSha256')
    if($drawing){$trialKeys+='bm02InputSha256'}
    if(@($t.PSObject.Properties.Name | Where-Object {$_ -cnotin $trialKeys}).Count -or
       $t.fixtureId -isnot [string] -or $t.fixtureId -cnotmatch '^[a-f0-9]{32}\z' -or
       $t.partHash -ne $PinnedBM02Hash){throw 'Unverified BM02 delivery identity'}
    $fixture=Join-Path "$base\fixtures" $t.fixtureId
    $leaf='demo-'+[char]0x590D+[char]0x6838
    $output=Join-Path $fixture $leaf
    foreach($dir in @("$base\fixtures",$fixture,$output)){Assert-Plain $dir}
    $files=@{partHash="$fixture\demo.SLDPRT";bm02DrawingSha256="$output\$leaf.SLDDRW";bm02PdfSha256="$output\$leaf.pdf"}
    if($drawing){$files.bm02InputSha256="$fixture\demo.SLDDRW"}
    if(@(Get-ChildItem -LiteralPath $fixture -Force).Count -ne ($files.Count-1) -or
       @(Get-ChildItem -LiteralPath $output -Force).Count -ne 2){throw 'Unexpected BM02 fixture content'}
    $seen=@{}
    foreach($key in $files.Keys){
        $sha=$t.$key
        $file=Get-Item -LiteralPath $files[$key] -Force
        if($sha -isnot [string] -or $sha -cnotmatch '^[a-f0-9]{64}\z' -or $seen.ContainsKey($sha) -or
           $file.PSIsContainer -or $file.Length -le 0 -or $file.Name -cne (Split-Path -Leaf $files[$key]) -or
           (Digest $files[$key]) -ne $sha){throw "BM02 file changed: $key"}
        $seen[$sha]=$true
    }
}
# A failed installed arc-slot run permits upgrade only after a separately
# audited, byte-pinned clean exit. It is never a successful drawing receipt.
# R166/R168: authenticated rejection, never a successful delivery.
function Assert-NotchFailureExit($Report) {
    Assert-Quiet
    foreach($dir in @($base,"$base\fixtures",$install)){Assert-Plain $dir}
    $file="$base\result.json"
    $datum=$StepRun -ceq 'dcd4c764088a4f6da3464cf0e7e24527' -and
        $PreviousHash -eq '28655e3fe763eb133765c94fafd20bd465ea992f3d2d052f0ec6cb7410246b1c' -and
        $PinnedNotchFailure -eq '56704038c444aa6ec32c37371c2633e7da3083adeaf212e3b65329b277de8dbc'
    $review=$StepRun -ceq '640349ca1fcd45d4bc7364f40e1dddd0' -and
        $PreviousHash -eq '13d23ba85a79b30f28bd3f1a973f2bcf0d22578a0b43c639d08ee7a3e83f35d9' -and
        $PinnedNotchFailure -eq '49c005d3cb9b52b5777665d74f80621e9da88dbb0295f89d800b6f36fccf33bc'
    # Guest completed the native session. Independent host PDF inspection
    # rejected this exact pair. Pin both files, not just the source.
    $rejectedPdf=$StepRun -ceq 'c5d60fab976c4dca8c81db927605faa3' -and
        $PreviousHash -eq 'b6cf15ead190c1c5ff6c94ee058f2b0e1f12944221e7407d751fca3f90f53073' -and
        $PinnedNotchFailure -eq '8f0072c3e19905b8233ddc72f3652bfe792732ea865c8d671e28dd16272cc034'
    $rejectedPdf=$rejectedPdf -or ($StepRun -ceq '81e7b786e3d44d82b31810aee6e65113' -and
        $PreviousHash -eq '6d9ff7a729569ed24464500884b071a87449244d619e61675c58e8a77c37354b' -and
        $PinnedNotchFailure -eq '46d4078efbff64a570c7dfb7d55dbfad722359a4bb82f223f0d8b06b83f883a2')
    $expectedStatus=if($rejectedPdf){'passed'}else{'failed'}
    $recovered=$StepRun -ceq 'ab9ed5c276454b549196fa1a427c3571' -and
        $PreviousHash -eq '4539c3d3b09ecd74ed1d92f3a08ae5cf2ca7ef000c7e5225383ae4ab1f9fbc7e' -and
        $PinnedNotchFailure -eq '8e0bf0ac70c821c11a72932965df85797f8b98943ee33370ddd18a63cd45999e'
    $traced=$StepRun -ceq '047ac9f3480d4c3a8c5ef1f2484e2856' -and
        $PinnedNotchFailure -eq '0bb18926021960ae349811b27fc4e44290c1283fee47a4e7caa74d9caf500733'
    $blocked=$PreviousHash -eq '4e7ed7f62c766788ee00491a2bcbf6772bfb2e191c66855127b8ad1c42edbf6f' -and
        ($traced -or ($StepRun -ceq 'f3db0f128e49410a99365e1321a81fe9' -and
        $PinnedNotchFailure -eq '38c62a43de8ffb4fe897f340a3fa01cfb36b12c8849d715827e2cc31bf25f78b'))
    $blocked=$blocked -or ($StepRun -ceq 'edd34d5b600c47f588c2c1344235061d' -and
        $PreviousHash -eq '1d66648cb28b3c77d91234ae272543e93ce5b034ffb6ea5409436a5e9fa7b671' -and
        $PinnedNotchFailure -eq '73660e44fbdca6e575a5ddb6dacc8f512b5fcf591e0c173bc2e4417a141f78b3')
    $blocked=$blocked -or ($StepRun -ceq 'cb2d6d268df04fe8bcca6c1e8213ee60' -and
        $PreviousHash -eq '90233ad628c4b559a703356fe5754e0b55e682ce1a227f9529f45eea8e22f0a0' -and
        $PinnedNotchFailure -eq 'df0e0e2e42186dad1732b25e48d50a46eb15caf7957f51d032affc88f696e73c')
    $blocked=$blocked -or ($StepRun -ceq 'ea4c44ff4ada400c88389a6074dfbc98' -and
        $PreviousHash -eq '8ea81c67e6c3a14561b0bfd50a3bd30e5a4be4e031a9569d9a5c06e3199f5bd7' -and
        $PinnedNotchFailure -eq 'a4ad87d4d03651b6319b95eae2911dd6f75e513476125a76d11a701694ad2db5')
    if((!$datum -and !$review -and !$rejectedPdf -and !$recovered -and !$blocked) -or
       (Digest $file) -ne $PinnedNotchFailure -or
       (ConvertTo-Json -InputObject $Report -Compress -Depth 12) -cne
       (ConvertTo-Json -InputObject (Get-Content -LiteralPath $file -Raw -Encoding UTF8 | ConvertFrom-Json) -Compress -Depth 12)){
        throw 'Unverified notch failure handoff'
    }
    $t=$Report.trial
    if($recovered){
        # The original controller never observed an exit code. Only authorize
        # the next upgrade after independently checking the later recovery.
        $fixture="$base\fixtures\f522a307899242c796f4ca91b60ac0be"
        Assert-Plain $fixture
        Assert-Plain $evidenceRoot
        $receipts=@{
            "$evidenceRoot\output.log"='21f9e5cded4abf675398e042ab6b2de9b3886109c0fa7031b1e781083893ed32'
            "$evidenceRoot\return.json"='8f2e40063644bf1dd60fdfc691192843cb5f0a566cd08efaf809b94be5672cf6'
            "$evidenceRoot\checkdocs.json"='c52d17b06740e2666cc12d312cdf18f58b83a3636792a1b17a383d013c3ef7fd'
            "$evidenceRoot\close.json"='829f7ffd54e39053c13d80c9f0661b22d12467b7c9b15cbaa2b997aa7996b973'
            "$evidenceRoot\post.json"='2a28f0bb98001a5be08d22fd97a31198387112c1d086de2a90d8e1d06872be79'
            "$fixture\demo.SLDPRT"=$t.partHash
            "$install\SWPlateAssistant.dll"=$Report.engineerHash
            "$install\templates.json"=$Report.templateHash
        }
        foreach($path in $receipts.Keys){
            if((Digest $path) -ne $receipts[$path]){throw 'Changed R170 recovery evidence'}
        }
        $close=Get-Content -Raw -LiteralPath "$evidenceRoot\close.json"|ConvertFrom-Json
        $post=Get-Content -Raw -LiteralPath "$evidenceRoot\post.json"|ConvertFrom-Json
        if($Report.runId -cne $StepRun -or $Report.status -cne 'failed' -or $Report.failedAt -cne 'drain' -or
           $Report.eventCheck -cne 'clear' -or $Report.revision -cne '29.5.1' -or $Report.mode -cne 'engnotchpart' -or
           $t.notchBlockers -cne 'G56' -or $close.run -cne $StepRun -or $close.after -cne 'total=0' -or
           $close.unload -ne 0 -or !$close.request -or $post.runId -cne $StepRun -or $post.files -ne 1 -or
           $post.part -ne $t.partHash -or $post.installed -ne $Report.engineerHash -or
           $post.processes -ne 0 -or $post.faults -ne 0 -or $post.routes -ne 0 -or $post.tasks -ne 0 -or
           @(Get-ChildItem -LiteralPath $fixture -Force).Count -ne 1 -or
           @(Get-ScheduledTask -ErrorAction Stop | Where-Object TaskName -like 'swpa-r170-*').Count){
            throw 'Unsafe R170 recovery'
        }
        return
    }
    if($Report.runId -cne $StepRun -or $Report.mode -cne 'engnotchpart' -or
       $Report.phase -cne 'done' -or $Report.status -cne $expectedStatus -or $Report.revision -cne '29.5.1' -or
       $Report.eventCheck -cne 'clear' -or $Report.inputPolicy -cne 'dedicated-win10' -or
       !$Report.unloaded -or !$Report.closed -or !$Report.exitOk -or $Report.errorReport -or
       $Report.remainingPids.Count -or $Report.monitorPids.Count -or
       !$Report.exitRequested -or $Report.closeMethod -cne 'WM_CLOSE' -or
       $Report.observationSeconds -lt 10 -or $Report.moduleBeforeLoad -or
       $t.entryPoint -cne 'SLDPRT' -or $t.notchGeometry -cne 'verified' -or
       ($blocked -and ($t.stage -cne 'notchDeliveryBlocked' -or $t.notchReviewButton -cne 'blocked' -or
           $t.notchDiscard -cne 'clean' -or $t.notchWorkScale -cne '1:1' -or $t.notchBlockers -cne 'G56' -or
           $t.notchCheck -cne 'G56' -or $t.notchDatumPrompt -cne 'verified')) -or
       ($datum -and ($t.stage -cne 'notchS01' -or $t.notchIssue -cne 'S01' -or $t.notchIssueReturned -cne 'verified')) -or
       ($review -and ($t.stage -cne 'notchDeliveryBlocked' -or $t.notchReviewButton -cne 'blocked' -or
           $t.notchDiscard -cne 'clean' -or $t.notchWorkReviewCount -cne '17/2' -or
           $t.notchCheck -cne 'notchWorkReview' -or $t.notchDatumPrompt -cne 'verified')) -or
       $t.notchSource -cne 'unchanged' -or $t.PSObject.Properties['notchRetained'] -or
       $t.fixtureId -cnotmatch '^[0-9a-f]{32}\z'){
        throw 'Unconfirmed notch failure state'
    }
    foreach($k in 'remaining','exitCode','beforeUnload','beforeClose','unloadCode','loadCode'){
        if(($Report.$k -isnot [int] -and $Report.$k -isnot [long]) -or $Report.$k -ne 0){throw "Unsafe notch failure $k"}
    }
    $fixture="$base\fixtures\$($t.fixtureId)"
    Assert-Plain $fixture
    $expectedCount=1
    if($rejectedPdf){
        $expectedCount=2
        $name='demo-'+[char]0x590D+[char]0x6838
        $out=Join-Path $fixture $name
        Assert-Plain $out
        if(!$Report.notchFilesVerified -or $t.stage -cne 'passed' -or $t.notchSavedReferences -cne 'verified' -or
           $t.notchDelivery -cne 'SLDDRW+PDF' -or $t.notchReopened -cne '3' -or
           @(Get-ChildItem -LiteralPath $out -Force).Count -ne 2 -or
           (Digest "$out\$name.pdf") -ne $t.notchPdfSha256 -or
           (Digest "$out\$name.SLDDRW") -ne $t.notchDrawingSha256){throw 'Changed notch PDF rejection evidence'}
    }
    if(@(Get-ChildItem -LiteralPath $fixture -Force).Count -ne $expectedCount -or
       (Digest "$fixture\demo.SLDPRT") -ne $t.partHash -or
       (Digest "$install\SWPlateAssistant.dll") -ne $Report.engineerHash -or
       (Digest "$install\templates.json") -ne $Report.templateHash){
        throw 'Notch source or installed files changed'
    }
}

# This pin authorizes an upgrade only after an independently archived
# failed delivery. The current result.json must still be that exact session.
function Assert-PdfFailureExit($Report) {
    Assert-Quiet
    foreach($dir in @($base,"$base\fixtures",$install)){Assert-Plain $dir}
    $file="$base\result.json"
    if($PreviousHash -ne '07e12b89c959cc44079e05785afdff0c2a0ba5ee0be82eee53ee3a84c16e225c' -or
       $StepRun -cne 'a65639741e6642a18722b79faf77e8bf' -or $PinnedPdfFailure -ne '391d0b0756c76366b3aa83f98fcd4c06cb27dc77359bb5695542cc725deec777' -or
       (Digest $file) -ne $PinnedPdfFailure -or
       (ConvertTo-Json -InputObject $Report -Compress -Depth 12) -cne
       (ConvertTo-Json -InputObject (Get-Content -LiteralPath $file -Raw -Encoding UTF8 | ConvertFrom-Json) -Compress -Depth 12)){
        throw 'Unverified PDF failure handoff'
    }
    $t=$Report.trial
    if($Report.runId -cne $StepRun -or $Report.mode -cne 'engbm02pdferrordrawing' -or
       $Report.phase -cne 'done' -or $Report.status -cne 'failed' -or $Report.revision -cne '29.5.1' -or
       $Report.eventCheck -cne 'clear' -or $Report.inputPolicy -cne 'dedicated-win10' -or
       !$Report.unloaded -or !$Report.closed -or !$Report.exitOk -or $Report.errorReport -or
       $Report.remainingPids.Count -or $Report.monitorPids.Count -or
       $t.stage -cne 'bm02CommandError' -or $t.bm02FailureFixture -cne 'exclusive-pdf-released' -or
       $t.bm02FailureClosed -cne '3' -or $t.bm02Source -cne 'unchanged' -or $t.bm02Input -cne 'unchanged' -or
       $t.bm02SaveIssue -cnotmatch '^PDF-export/-?[0-9]+/-?[0-9]+\z' -or
       $t.fixtureId -cnotmatch '^[0-9a-f]{32}\z'){
        throw 'Unconfirmed PDF failure state'
    }
    foreach($k in 'remaining','exitCode','beforeUnload','beforeClose','unloadCode','loadCode'){
        if(($Report.$k -isnot [int] -and $Report.$k -isnot [long]) -or $Report.$k -ne 0){throw "Unsafe PDF failure $k"}
    }
    $fixture="$base\fixtures\$($t.fixtureId)"
    Assert-Plain $fixture
    $entries=@(Get-ChildItem -LiteralPath $fixture -Force)
    $work=@($entries | Where-Object Name -cmatch '^SWDraft-[a-f0-9]{32}\.SLDDRW\z')
    if($entries.Count -ne 3 -or $work.Count -ne 1 -or
       (Digest $work[0].FullName) -ne $t.bm02FailureWorkSha256 -or
       (Digest "$fixture\demo.SLDPRT") -ne $t.partHash -or
       (Digest "$fixture\demo.SLDDRW") -ne $t.bm02InputSha256 -or
       (Digest "$install\SWPlateAssistant.dll") -ne $Report.engineerHash -or
       (Digest "$install\templates.json") -ne $Report.templateHash){
        throw 'PDF failure evidence or installed files changed'
    }
}
# Pin the verified drawing supplement. This only permits upgrading an idle
# installation. The other entry point, printing and the V1 matrix are separate.
function Assert-NotchDrawingExit($Report) {
    Assert-Quiet
    foreach($dir in @($base,"$base\fixtures",$install)){Assert-Plain $dir}
    $file="$base\result.json"
    if($StepRun -cne '7301d546e6284c978ef8a5d133143183' -or
       $PreviousHash -ne '5bcda6b489b3b8b2ba3a7c501034edb090f9929a84036ddb6e8d16e89c3ea1f1' -or
       $PinnedNotchDrawing -ne 'b76f2cff2f47b97f04231e1a65d6631795afb164de7e19f1a4864b2d02289a79' -or (Digest $file) -ne $PinnedNotchDrawing -or
       (ConvertTo-Json $Report -Depth 12 -Compress) -cne
       (ConvertTo-Json (Get-Content -LiteralPath $file -Raw -Encoding UTF8|ConvertFrom-Json) -Depth 12 -Compress)){
        throw 'Changed notch drawing handoff'
    }
    $t=$Report.trial
    if($Report.runId -cne $StepRun -or $Report.mode -cne 'engnotchdrawing' -or
       $Report.status -cne 'passed' -or $Report.phase -cne 'done' -or $Report.eventCheck -cne 'clear' -or
       $Report.revision -cne '29.5.1' -or $Report.inputPolicy -cne 'dedicated-win10' -or
       !$Report.notchFilesVerified -or !$Report.loaded -or !$Report.unloaded -or !$Report.closed -or
       !$Report.exitRequested -or !$Report.exitOk -or $Report.errorReport -or $Report.moduleBeforeLoad -or
       $Report.closeMethod -cne 'WM_CLOSE' -or $Report.observationSeconds -lt 10 -or
       $Report.remainingPids.Count -or $Report.monitorPids.Count -or
       $t.entryPoint -cne 'SLDDRW' -or $t.stage -cne 'passed' -or $t.draftPair -cne 'saved' -or
       $t.notchDelivery -cne 'SLDDRW+PDF' -or $t.notchReopened -cne '3' -or
       $t.notchSource -cne 'unchanged' -or $t.notchInput -cne 'unchanged' -or
       $t.notchRepeat -cne 'unchanged' -or $t.notchKeptX -cne '0,48,67' -or
       $t.notchWorkReferences -cne 'verified' -or $t.notchSavedReferences -cne 'verified' -or
       $t.fixtureId -cne '01bc642ba08e45bb8d7573cd7366fcbf'){
        throw 'Unsafe notch drawing session'
    }
    foreach($k in 'remaining','exitCode','beforeUnload','beforeClose','unloadCode','loadCode'){
        if(($Report.$k -isnot [int] -and $Report.$k -isnot [long]) -or $Report.$k -ne 0){throw "Unsafe notch drawing $k"}
    }
    $fixture="$base\fixtures\$($t.fixtureId)"
    $name='demo-'+[char]0x590D+[char]0x6838
    $out=Join-Path $fixture $name
    Assert-Plain $fixture
    Assert-Plain $out
    if(@(Get-ChildItem -LiteralPath $fixture -Force).Count -ne 3 -or
       @(Get-ChildItem -LiteralPath $out -Force).Count -ne 2 -or
       (Digest "$fixture\demo.SLDPRT") -ne $t.partHash -or
       (Digest "$fixture\demo.SLDDRW") -ne $t.notchInputSha256 -or
       (Digest "$out\$name.pdf") -ne $t.notchPdfSha256 -or
       (Digest "$out\$name.SLDDRW") -ne $t.notchDrawingSha256 -or
       (Digest "$install\SWPlateAssistant.dll") -ne $Report.engineerHash -or
       (Digest "$install\templates.json") -ne $Report.templateHash){
        throw 'Changed notch drawing files'
    }
}
# R180, R181, R191, R193 and R200 needed manual recovery. R182 must have a clean native
# exit. These pins permit replacing a failed installation, never acceptance.
function Get-R3RecoveryPins([string]$Run) {
    if($Run -ceq 'dc36966b464445d5a05fbe6410e903e2'){
        return @{
            Round=205
            Blocker='C31'
            Fixture='8333e4322eb141268e68afc15c628df8'
            Archive='3e3996f321800f98136e5ebae4aa1962b755d80b28b491f70772a80c411957f5'
            Receipt='bd7c51a0ad1baec5c20f92c33fca75d0347ae407fd1149a67fbf3783dfde61dd'
            Output='fbb3e19abe1d03f6f330081b0850a5166c2fe010786ba1bd665997f630ba716c'
            Part='68ab65b4ac8d2980adacd0c262c170116ae2a1a593b1041560a10085c20f60cc'
            Measure='9ba65436ad408f582501dcaffc5782711993550c499e680d0cf6115742a3d8dc'
            Second='207fbf99514b75f650b4ba5aeb286585fc22239ae9b562206ea092b9061a1dfb'
            Saved='bfb5a978c21379cea92e868c4a77691f1b1e7df356b8af08475ac7a9891050a5'
            Close='966da6a7cfb9c75bfb90c8c3a2372c1f5b64a55e6b3575cd4f3ea025a904a721'
            Post='d280496e9bb37f21cd72a4e3d87fa609487d7daff8c43ac2f3036d1f04453338'
        }
    }
    if($Run -ceq 'e528a4bb49964ec492d069fc2c9e1cf4'){
        return @{
            Round=203
            Blocker='InvalidOperationException'
            Fixture='bbe4eccecb224713bdda964ddf5e1453'
            Archive='b61193465c01d384f5f5e9d0a806388d89cd3fd2c3abc7c667544d5306a2c89e'
            Receipt='1900de24aa774b509c470e1c62c4257b58f1913a174b0d8a8c8df5ad73492074'
            Output='10f494bd721be1aeb1ecf85a49275087f9ab9545e775934b63c9eeb7d17b8278'
            Response='95f11f96be255a3d42aeb9e80b224ffe5d8888c323fc9b9591e98ee38d57a698'
            Documents='23aa1a3b9d05e2f4f52c0039795dc382111992076723d535bece1a517f50851a'
            Close='71f82282fedecd9e34d0c418b9f12c2be10aa8a5aeccba89752b29be93b3b3ab'
            Post='a8e34fa0df23894ef6995eb3c5f3ca8bbebaff8d147384016955f123b1313d5f'
            Snapshot='c4f141515d5433a107b638332d00fcdc0e3bff62b5ecab2d4f9926c05e6ff7b6'
            Work='ac8b0898527f456a89b267ebc04b3e761b39921b96205ae8ce0b81d817781f34'
            Retained='055f4eacd35e309020b1f94d2199588c6dfe20a587b922282519073d6e19d5ee'
        }
    }
    if($Run -ceq 'a17d4eb4c2d84c5c8e41404828a867c8'){
        return @{
            Round=200
            Blocker='J15'
            Fixture='7022c7b05e114f96a1fcbaf694ac7036'
            Archive='3a168174fdcfb36118d362d663dea785ffd426e61c59d10d2e768573cb3188fd'
            Receipt='c6f45e13ff4a1ff955c7c93f2d334ec393d62df9c7686fe00f1b45fbd61cd3f7'
            Output='d992b7e5b0d4d7fc36f8acb633525b5165d2455bafa26d66acc6786bd40b4db4'
            Response='12bc95f564c5213ca118d6d17366344592e8b4c13422ad1ac290a767543d1314'
            Documents='d942fbbd86c70652044234ce08206b52ced6c602891113ed5677da6bd5b186ba'
            Close='87e0b1baae5f9c76cb35dc3172a54d7d9cbcc366de152796dff42f080bfd859a'
            Post='dd4d18e97ff244e5ae3067d9f4a8ccc5d7c64a7c92b5f062317f9545bdf02e91'
        }
    }
    if($Run -ceq '44202b7568664f698804f2e80649f95a'){
        return @{
            Round=193
            Blocker='J61'
            Fixture='a698430e2c9240cfabe1d6633ac7ffdb'
            Archive='1007ea4ef9fb6cd56f0faf60768f946898fd23785277cfa8798a9f623af1804b'
            Receipt='66ef8d267ceee8f062b40b4a1aa12495fc9d55e4ccd918d2e7668c879d632d14'
            Output='545a57ab7bd46e9ade8250a5dea3128118c932d0749c2e239e9f5c2b9d73faa6'
            Response='a377c6ad88b54f0d530511dcaea2783f54ac3b4fb450a7ce25295c11af6473f9'
            Documents='142d2126a5808dc736af4020cfd4a522a420b8632b9ccbd1cf5e0f68f6e2f66a'
            Close='1ab166cf0c798c088b51bc6bed54066594c970afd816c3aa3ab922aa8e6baa6e'
            Post='6dd5ac2692f56cceba3a5100af1d6fa869fd04e63f3e38767d018ba855578cb8'
        }
    }
    if($Run -ceq '3304e66d611b42ec844a69dfe320a6aa'){
        return @{
            Round=192
            Blocker='J14'
            Fixture='383267eb26f441ca8e82a2da59495641'
            Archive='22a6940dd520234c6c3d06cf2d926f1c466ff25fec5761db4fc80b26599b615e'
            Receipt='19d139c447842bcc5540506f1be911dc632203f6c529b456c4a4498f56d37255'
            Output='afaaeb3f39f5c60ca5e83d588fb182f676a71ad416785147f2b9581b31421bb8'
        }
    }
    if($Run -ceq 'dc4fa209f04f42f4b3864dbbbf8a9ad2'){
        return @{
            Round=191
            Blocker='J14'
            Fixture='5352234df0b341d8ad24d2c2e75fb56e'
            Archive='fc07db260c7c2ea047d7effdb812d665a8e24c6d169571ebd80789530b0a1b4c'
            Receipt='5026fdc3537b4cefc63c6865c16dd585bf5d9b6167127b5be6e5ec881f318a84'
            Output='88628f34421cdfd6f8eadf98151cfda3d156130876a536cd01ba54e85ce5bdf7'
            Response='bd4cba00ad29995352e3d959b234aef6f3146c0c3e8f8d6451609a831b4811d6'
            Documents='9a67bf895bcbba98ea4d3d31d1501282723b427e6c47344454147db6fed4675e'
            Close='53c4fe80d8e63608d987be2745a6d3c1c4151b18a8b79938199f747d75190580'
            Post='00b1f0a5e7d12d0c7cdd91fdc9254933187284ef389afce9c39554b322b5954e'
        }
    }
    if($Run -ceq '6e1f01f4e48d4f1995d297a7f69620f1'){
        return @{
            Round=180
            Blocker='G64'
            Fixture='9f59926bbceb41438a8a38659044d3c8'
            Archive='963bd77a4cf56179f8433ff7e57a186e0047dedf78afdece97c916e7752ab9a8'
            Receipt='681dc055eadbccd839567d050e1369d1966d3bc8d7abc150d6af2602c4469e5a'
            Output='0cdff9f425a7acf4634456f686e56d80aa15e143c60fadfd4a1edf300ece6f42'
            Response='2ee187a5d5637c14b0a25722903cf6040daf43e594415d356d5ba2e50b5a3893'
            Documents='7d0b9af936d6bcb93391ca3a87f52e7e3f4440aad0b65327fa8c8cc04b2fb949'
            Close='79a66c8c96aee909e0e34aefe4d40647eaf9323f5ef3e67b26166933f69a9a73'
            Post='367c5c4ec5945782b6f96a33ab6ad4b1ba392b8c3600ef091e152107df4b29d2'
        }
    }
    if($Run -ceq 'ba595dff009d4ee1bc9ed409f5677863'){
        return @{
            Round=181
            Blocker='G67'
            Fixture='673d0e1b807b46dfadca54990aa68a03'
            Archive='76a19b9bf9ea1d2c8cc8103744a50bf1e07fa77453ecf7af936d1ed8d29a7d3d'
            Receipt='c7fbfcd6d0ed9e31854791297844c9949daa178faa61081cb87ccc056dd6948a'
            Output='97b87e89b638d4b306149f5a345990a6cf1a64b9621cb993d15e31a06e0bd82d'
            Response='3b4e006d74cb7c1e8f7d6018a8124d6e0d2ad8587b129d82d26a0bcc943a8ca0'
            Documents='8d8c6b83474ba0220a614ea1baba560f1e533095b87c0aa35257950539fb0e9d'
            Close='1d4358e221a1c69f9a1c908ac1e3ddb9fdb2a6a8cc106760bea559335bdd28ba'
            Post='1fb631aef514c9c841471caf1444f68b508a892733c19605edcf5d1be6729ae5'
        }
    }
    if($Run -ceq 'c247640781ae419e80ea997373b3bd23'){
        return @{
            Round=182
            Blocker='P03'
            Fixture='d95d27b00ac24601976b9f45ed74bf40'
            Archive='fc268dc2b6ca8d202a7caf1905601163197552d410b764f92f8e379590ce3554'
            Receipt='3fede8dea32a894a1b12230851d313f51869ab037a721657aa8b9e056b4738b8'
            Output='28976aed09abb004ed16c9380c8f5e36911b0ca704df6ecffaf549c1fd7c9634'
        }
    }
    if($Run -ceq 'e91c00e117504266bd32a128c4084238'){
        return @{
            Round=184
            Fixture='78f059d6af6643ddb30d634021ed7948'
            Archive='67d4d9c1e83263dc18accbf6d16cfac38c1e7f74061bea1788727d29a577c132'
            Receipt='032daa63fcb98b781b3cf8abe83bf418b510d0b23107fe0aee80137b07cabddf'
            Output='c32c40fa8b6e4ef977515282f28a2580e99f23965f8d99427d5202bd1d2f9ace'
        }
    }
    throw 'Unknown R3 recovery run'
}
function Assert-R3BlockedExit($Report,$Controller,$Pins) {
    $t=$Report.trial
    $mode='engr3frontpart'
    if($Pins.Round -eq 192){
        $mode='engeqbevelpart'
        if($t.stage -cne 'eqbevelCutError' -or $t.entryPoint -cne 'SLDPRT' -or $t.fixtureId -cne $Pins.Fixture -or
           $t.eqbevelGeometry -cne 'verified' -or $t.eqbevelDesign -cne 'LEGS' -or $t.eqbevelDatumPrompt -cne 'verified' -or
           $t.eqbevelBlockers -cne $Pins.Blocker -or $t.eqbevelIssueReturned -cne 'verified' -or
           $t.eqbevelSource -cne 'unchanged' -or $t.PSObject.Properties['eqbevelRetained'] -or
           $t.eqbevelCutReadback -cne '119.1000/141.9000/261.9000/0.0000/-21.6667/0.0000/21.6667/0.0000/-21.6667/0.0000/21.6667/35'){throw 'Missing P01 cut failure evidence'}
    }elseif($Pins.Round -eq 184){
        if($t.PSObject.Properties['r3frontBlockers'] -or $t.r3frontWorkWebDisplay -cne 'native' -or
           !$t.r3frontWorkIssues -or $t.r3frontWorkIssues -ceq 'unavailable' -or
           $t.r3frontWorkReviewCount -cnotmatch '^12/4/[1-9][0-9]*\z'){throw 'Missing R3 review evidence'}
    }elseif($Pins.Round -ne 182 -or $t.r3frontBlockers -cne $Pins.Blocker){throw 'Unknown blocked R3 delivery'}
    if($Controller.runId -cne $StepRun -or $Controller.probeCleanup -isnot [bool] -or !$Controller.probeCleanup -or
       $Report.runId -cne $StepRun -or $Report.status -cne 'failed' -or $Report.failedAt -cne $mode -or
       $Report.eventCheck -cne 'clear' -or $Report.revision -cne '29.5.1' -or $Report.mode -cne $mode -or
       $Report.phase -cne 'done' -or $Report.inputPolicy -cne 'dedicated-win10' -or
       $Report.closeMethod -cne 'WM_CLOSE' -or !$Report.unloadedAt -or !$Report.detachedAt -or !$Report.closeRequestedAt -or
       $Report.observationSeconds -lt 10 -or $Report.monitorCorePercent -lt 0 -or $Report.monitorCorePercent -ge 50 -or
       $Report.remainingPids -isnot [array] -or $Report.remainingPids.Count -or
       $Report.monitorPids -isnot [array] -or $Report.monitorPids.Count){throw 'Unconfirmed blocked delivery or exit'}
    if($Pins.Round -ne 192 -and (
       $t.stage -cne 'r3frontDeliveryBlocked' -or $t.entryPoint -cne 'SLDPRT' -or $t.fixtureId -cne $Pins.Fixture -or
       $t.r3frontGeometry -cne 'verified' -or $t.r3frontSide -cne 'Front' -or $t.r3frontDatumPrompt -cne 'verified' -or
       $t.r3frontCheck -cne 'r3frontWorkReview' -or $t.r3frontReviewButton -cne 'blocked' -or
       $t.r3frontDiscard -cne 'clean' -or
       $t.r3frontSource -cne 'unchanged' -or $t.PSObject.Properties['r3frontRetained'])){
        throw 'Unconfirmed R3 blocked delivery or exit'
    }
    foreach($k in 'monitorsBefore','loadCode','beforeUnload','unloadCode','beforeClose','exitCode','remaining'){
        if(($Report.$k -isnot [int] -and $Report.$k -isnot [long]) -or $Report.$k -ne 0){throw "Unsafe R3 $k"}
    }
    foreach($k in 'frameReady','loaded','installModule','unloaded','closed','exitRequested','exitOk'){
        if($Report.$k -isnot [bool] -or !$Report.$k){throw "Missing R3 $k"}
    }
    foreach($k in 'errorReport','moduleBeforeLoad','preloaded'){
        if($Report.$k -isnot [bool] -or $Report.$k){throw "Unexpected R3 $k"}
    }
}
function Test-R3AssistedExit($pins,[string]$archive,[string]$receipt) {
    return ($pins.Round -in 180,181,191,193,200,203,205) -and $archive -eq $pins.Archive -and $receipt -eq $pins.Receipt
}
function Assert-R3Recovery($Report) {
    $pins=Get-R3RecoveryPins $StepRun
    Assert-Quiet
    foreach($dir in @($base,"$base\fixtures",$install,$evidenceRoot)){Assert-Plain $dir}
    $file="$base\result.json"
    if($PreviousHash -ne $pins.Archive -or $PinnedR3Recovery -ne $pins.Receipt -or
       (Digest $file) -ne $PinnedR3Recovery -or
       (ConvertTo-Json $Report -Depth 12 -Compress) -cne
       (ConvertTo-Json (Get-Content -LiteralPath $file -Raw -Encoding UTF8|ConvertFrom-Json) -Depth 12 -Compress)){
        throw 'Changed R3 handoff'
    }
    $t=$Report.trial
    $fixture="$base\fixtures\$($pins.Fixture)"
    Assert-Plain $fixture
    # R205 stopped during specimen validation, before the first save.
    # Its part is bound solely by the independently pinned rescue archive.
    $partDigest=if($pins.Round -eq 205){$pins.Part}else{$t.partHash}
    $digests=@{
        "$evidenceRoot\output.log"=$pins.Output
        "$fixture\demo.SLDPRT"=$partDigest
        "$install\SWPlateAssistant.dll"=$Report.engineerHash
        "$install\templates.json"=$Report.templateHash
    }
    if($pins.Round -eq 205){
        $digests["$evidenceRoot\measure.json"]=$pins.Measure
        $digests["$evidenceRoot\second.json"]=$pins.Second
        $digests["$evidenceRoot\archive.json"]=$pins.Saved
        $digests["$evidenceRoot\close.json"]=$pins.Close
        $digests["$evidenceRoot\post.json"]=$pins.Post
    }elseif($pins.Round -in 180,181,191,193,200,203){
        $digests["$evidenceRoot\return.json"]=$pins.Response
        $digests["$evidenceRoot\checkdocs.json"]=$pins.Documents
        $digests["$evidenceRoot\close.json"]=$pins.Close
        $digests["$evidenceRoot\post.json"]=$pins.Post
    }
    $count=1
    $documents='total=1 part dirty=False active=True'
    if($pins.Round -eq 203){
        $count=2
        $documents='total=2 part dirty=False active=False work dirty=True active=True'
        $digests["$evidenceRoot\snapshot.json"]=$pins.Snapshot
        $digests["$fixture\SWDraft-2f6b83087fe74e50a7a464fa57f62ab7.SLDDRW"]=$pins.Work
        $digests["$base\r203-snapshot-626db433b3ac4e1086077f6e00a97803\R203-retained.SLDDRW"]=$pins.Retained
    }
    foreach($path in $digests.Keys){
        if((Digest $path) -ne $digests[$path]){throw 'Changed R3 recovery evidence'}
    }
    if(@(Get-ChildItem -LiteralPath $fixture -Force).Count -ne $count -or
       @(Get-ScheduledTask -ErrorAction Stop | Where-Object TaskName -like "swpa-r$($pins.Round)-*").Count){
        throw 'Unexpected R3 files or tasks'
    }
    if($pins.Round -in 182,184,192){
        $controller=Get-Content -Raw -LiteralPath "$evidenceRoot\output.log" -Encoding UTF8|ConvertFrom-Json
        Assert-R3BlockedExit $Report $controller $pins
        return
    }
    $close=Get-Content -Raw -LiteralPath "$evidenceRoot\close.json"|ConvertFrom-Json
    $post=Get-Content -Raw -LiteralPath "$evidenceRoot\post.json"|ConvertFrom-Json
    $mode='engr3frontpart'; $stage='r3frontCommandError'; $expectedState='unconfirmed-command'
    $retainedKey='r3frontRetained'; $blockerKey='r3frontBlockers'
    if($pins.Round -eq 205){
        $mode='engcrosschannelpart'; $stage='channelSingleBody'; $expectedState='unconfirmed-document-state'
        $retainedKey='crosschannelRetained'; $blockerKey='detail'
        $saved=Get-Content -Raw -LiteralPath "$evidenceRoot\archive.json"|ConvertFrom-Json
        if($Report.process -ne 5668 -or $Report.monitorPids.Count -ne 1 -or $Report.monitorPids[0] -ne 2220 -or
           $Report.remainingPids.Count -ne 1 -or $Report.remainingPids[0] -ne 5668 -or
           $Report.errorReport -or !$Report.loaded -or $Report.unloaded -or $Report.closed -or
           $t.entryPoint -cne 'SLDPRT' -or $t.error -cne 'InvalidDataException' -or
           $t.PSObject.Properties['fixtureId'] -or $t.PSObject.Properties['partHash'] -or
           $saved.run -cne $StepRun -or $saved.docs -cne 'saved clean' -or $saved.hash -ne $partDigest -or
           $close.exitCode -isnot [int] -or $close.exitCode -ne 0){
            throw 'Unexpected P06 specimen failure or recovery'
        }
    }elseif($pins.Round -eq 203){
        $mode='engraisedbosspart'; $stage='raisedbossCommandError'
        $retainedKey='raisedbossRetained'; $blockerKey='error'
        $copy=Get-Content -Raw -LiteralPath "$evidenceRoot\snapshot.json"|ConvertFrom-Json
        if($Report.process -ne 7620 -or $Report.monitorPids.Count -ne 1 -or $Report.monitorPids[0] -ne 3188 -or
           $Report.remainingPids.Count -ne 1 -or $Report.remainingPids[0] -ne 7620 -or
           $Report.errorReport -or $Report.unloaded -or $Report.closed -or $t.entryPoint -cne 'SLDPRT' -or
           $t.raisedbossDatumPrompt -cne 'verified' -or $t.raisedbossGeometry -cne 'verified' -or
           $t.raisedbossDesign -cne 'BOSS' -or $t.raisedbossSource -cne 'unverified' -or
           $t.raisedbossWorkReferences -cne 'verified' -or $t.raisedbossSavePrompt -cne 'verified' -or
           $copy.run -cne $StepRun -or $copy.docs -cne $documents -or $copy.after -cne $documents -or
           $copy.copy -cne 'copy=True error=0 warning=0' -or $copy.retained -ne $pins.Retained -or
           $copy.work -ne $pins.Work -or $copy.part -ne $t.partHash -or $close.afterWork -ne 1 -or
           $close.partOnly -cne 'total=1 part dirty=False active=True' -or
           $close.exitCode -isnot [int] -or $close.exitCode -ne 0){
            throw 'Unexpected P08 save failure or recovery'
        }
    }elseif($pins.Round -eq 200){
        $mode='engraisedbosspart'; $stage='raisedbossPreviewMessage'; $expectedState='unconfirmed-datum'
        $retainedKey='raisedbossRetained'; $blockerKey='raisedbossBlockers'
        if($Report.process -ne 7080 -or $Report.monitorPids.Count -ne 1 -or $Report.monitorPids[0] -ne 3572 -or
           $Report.remainingPids.Count -ne 1 -or $Report.remainingPids[0] -ne 7080 -or
           $Report.errorReport -or $Report.unloaded -or $Report.closed -or $t.entryPoint -cne 'SLDPRT' -or
           $t.raisedbossDatumPrompt -cne 'verified' -or $t.raisedbossGeometry -cne 'verified' -or
           $t.raisedbossDesign -cne 'BOSS' -or $t.raisedbossSource -cne 'unverified' -or
           $close.exitCode -isnot [int] -or $close.exitCode -ne 0){
            throw 'Unexpected P08 failure or recovery'
        }
    }elseif($pins.Round -in 191,193){
        $cadPid=if($pins.Round -eq 191){5504}else{4724}
        $monitorPid=if($pins.Round -eq 191){7016}else{8092}
        $mode='engeqbevelpart'; $stage='eqbevelPreviewMessage'; $expectedState='unconfirmed-datum'
        $retainedKey='eqbevelRetained'; $blockerKey='eqbevelBlockers'
        if($Report.process -ne $cadPid -or $Report.monitorPids.Count -ne 1 -or $Report.monitorPids[0] -ne $monitorPid -or
           $Report.remainingPids.Count -ne 1 -or $Report.remainingPids[0] -ne $cadPid -or
           $Report.errorReport -or $t.eqbevelDatumPrompt -cne 'verified' -or $t.eqbevelGeometry -cne 'verified' -or
           $t.eqbevelSource -cne 'unverified' -or $null -ne $close.exitCode){
            throw 'Unexpected P01 failure or recovery'
        }
    }
    if($Report.runId -cne $StepRun -or $Report.status -cne 'failed' -or $Report.failedAt -cne 'drain' -or
       $Report.eventCheck -cne 'clear' -or $Report.revision -cne '29.5.1' -or $Report.mode -cne $mode -or
       $Report.phase -cne 'done' -or $Report.inputPolicy -cne 'dedicated-win10' -or
       $t.stage -cne $stage -or $t.$retainedKey -cne $expectedState -or
       ($pins.Round -ne 205 -and $t.fixtureId -cne $pins.Fixture) -or $t.$blockerKey -cne $pins.Blocker -or
       $close.docs -cne $documents -or $close.closedCount -ne 0 -or
       $close.run -cne $StepRun -or $close.after -cne 'total=0' -or
       $close.unload -ne 0 -or !$close.request -or $post.runId -cne $StepRun -or $post.files -ne $count -or
       $post.part -ne $partDigest -or $post.installed -ne $Report.engineerHash -or
       $post.processes -ne 0 -or $post.faults -ne 0 -or $post.routes -ne 0 -or $post.tasks -ne 0){
        throw 'Unsafe R3 recovery'
    }
}
# Verify the native handoff only. A failed host PDF check remains a failure.
function Assert-ChannelFacts($Report) {
    if($Report.mode -isnot [string] -or $Report.mode -cnotmatch '^eng(deepchannel|crosschannel)(part|drawing)\z'){
        throw 'Unexpected channel mode'
    }
    $id=$Matches[1]; $drawing=$Matches[2] -ceq 'drawing'; $cross=$id -ceq 'crosschannel'
    $flag=$id+'FilesVerified'
    $strings=@{runId=$StepRun;status='passed';phase='done';revision='29.5.1'
        inputPolicy='dedicated-win10';closeMethod='WM_CLOSE';eventCheck='clear'}
    foreach($k in $strings.Keys){
        if($Report.$k -isnot [string] -or $Report.$k -cne $strings[$k]){throw "Unexpected channel $k"}
    }
    $yes='loaded','unloaded','closed','installModule','frameReady','exitRequested','exitOk',$flag
    foreach($k in ($yes+@('preloaded','moduleBeforeLoad','errorReport'))){
        if($Report.$k -isnot [bool] -or $Report.$k -ne ($k -cin $yes)){throw "Unexpected channel $k"}
    }
    foreach($k in 'monitorsBefore','loadCode','beforeUnload','unloadCode','beforeClose','exitCode','remaining'){
        if(($Report.$k -isnot [int] -and $Report.$k -isnot [long]) -or $Report.$k -ne 0){throw "Unsafe channel $k"}
    }
    foreach($k in 'probeHash','engineerHash','templateHash'){
        if($Report.$k -isnot [string] -or $Report.$k -cnotmatch '^(?!0{64})[0-9A-F]{64}\z'){throw "Invalid channel $k"}
    }
    if($StepRun -cnotmatch '^(?!0{32})[a-f0-9]{32}\z' -or !$Report.detachedAt -or $Report.probeHash -eq $Report.engineerHash -or
       $Report.process -lt 1 -or $Report.session -lt 1 -or $Report.monitorSamples.Count -lt 3 -or
       $Report.monitorCorePercent -lt 0 -or $Report.monitorCorePercent -ge 50 -or
       $Report.observationSeconds -lt 10 -or $null -ne $Report.monitorDuringClose -or
       $Report.monitorPids -isnot [array] -or $Report.monitorPids.Count -or
       $Report.remainingPids -isnot [array] -or $Report.remainingPids.Count -or
       $Report.commandIds -isnot [string] -or $Report.commandIds -cnotmatch '^[1-9][0-9]*(,[1-9][0-9]*){2}\z' -or
       @($Report.PSObject.Properties.Name | Where-Object {$_ -cne $flag -and
           $_ -match '(FilesVerified$|^(failedAt|line|hresult|inputChanged|beforeRegister|registerRequestedAt|registeredAt|closeError|timeout|draftDiscard|deliveryBlocked|deepchannel|crosschannel))'}).Count){
        throw 'Unsafe channel session'
    }
    $t=$Report.trial
    $scale=$t.($id+'WorkScale')
    $paper=$t.($id+'SheetMm')
    if($t.fixtureId -isnot [string] -or $t.fixtureId -cnotmatch '^(?!0{32})[a-f0-9]{32}\z' -or $t.fixtureId -ceq $StepRun -or
       $scale -isnot [string] -or $scale -cnotmatch '^[1-9][0-9]*:[1-9][0-9]*\z' -or $paper -cnotin '210x297','420x297'){
        throw 'Unexpected channel specimen'
    }
    $views=if($cross){'5'}else{'4'}
    $facts=@{stage='passed';entryPoint='SLDPRT';draftPair='saved';commandIds=$Report.commandIds;fixtureId=$t.fixtureId}
    $facts.channelModel=if($cross){'P06'}else{'P05'}
    $shared=@{Geometry='verified';Design='plain-through';SheetMm=$paper;DatumPrompt='verified';SavePrompt='verified'
        ReviewButton='available';Reopened=$views;Source='unchanged';Formats='default';Delivery='SLDDRW+PDF'}
    $hashKeys=@('partHash',($id+'PdfSha256'),($id+'DrawingSha256'))
    if($drawing){
        $facts.entryPoint='SLDDRW'
        $shared.Input='unchanged';$shared.Initial='1/0/0';$shared.KeptWidth='66';$shared.Repeat='unchanged'
        $shared.OpenLock=$t.($id+'OpenLock')
        if($shared.OpenLock -cnotin 'present','absent'){throw 'Channel reopen check absent'}
        $hashKeys+=($id+'InputSha256')
    }
    foreach($suffix in $shared.Keys){$facts[$id+$suffix]=$shared[$suffix]}
    foreach($phase in 'Work','Saved'){
        $prefix=$id+$phase
        $facts[$prefix+'Views']=$views
        $facts[$prefix+'Scale']=$scale
        $facts[$prefix+'Marks']='66/40/16/'+[char]216+'4/8/20'
        if($cross){$facts[$prefix+'Marks']+='/'+[char]216+'6/33/8'}
        $facts[$prefix+'Section']=if($cross){'A/4'}else{'A/2'}
        $facts[$prefix+'SectionPlane']=if($cross){'XY'}else{'XZ'}
        $facts[$prefix+'AreasMm2']=if($cross){'540,540,540,540'}else{'396,396'}
        $facts[$prefix+'Cut']='axis'
        $facts[$prefix+'Entry']=if($cross){'X+/Y+'}else{'X+'}
        $facts[$prefix+'References']='verified'
    }
    $seen=@{}
    foreach($k in $hashKeys){
        $v=$t.$k
        if($v -isnot [string] -or $v -cnotmatch '^(?!0{64})[0-9a-f]{64}\z' -or $seen.ContainsKey($v)){throw 'Invalid channel file digest'}
        $seen[$v]=$true
        $facts[$k]=$v
    }
    if(@($t.PSObject.Properties.Name).Count -ne $facts.Count){throw 'Unexpected channel evidence'}
    foreach($k in $facts.Keys){
        if($k -cnotin $t.PSObject.Properties.Name -or $t.$k -isnot [string] -or $t.$k -cne $facts[$k]){throw "Unexpected channel fact $k"}
    }
}
function Assert-ChannelExit($Report) {
    Assert-Quiet
    foreach($dir in @($base,"$base\fixtures",$install,$evidenceRoot)){Assert-Plain $dir}
    $file="$base\result.json"
    $controller="$evidenceRoot\output.log"
    Assert-Plain $controller
    $out=Get-Content -Raw -LiteralPath $controller -Encoding UTF8 | ConvertFrom-Json
    if($out.probeCleanup -isnot [bool] -or !$out.probeCleanup){throw 'Channel probe cleanup missing'}
    $out.PSObject.Properties.Remove('probeCleanup')
    $json=ConvertTo-Json -InputObject $Report -Compress -Depth 12
    if((Digest $file) -ne $PinnedChannelReceipt -or
       (ConvertTo-Json -InputObject (Get-Content -LiteralPath $file -Raw -Encoding UTF8 | ConvertFrom-Json) -Compress -Depth 12) -cne $json -or
       (ConvertTo-Json -InputObject $out -Compress -Depth 12) -cne $json){throw 'Changed channel receipt'}
    Assert-ChannelFacts $Report
    $t=$Report.trial
    $id=if($Report.mode.StartsWith('engcross')){'crosschannel'}else{'deepchannel'}
    $drawing=$Report.mode.EndsWith('drawing')
    $fixture="$base\fixtures\$($t.fixtureId)"
    $leaf='demo-'+[char]0x590D+[char]0x6838
    $folder="$fixture\$leaf"
    Assert-Plain $fixture
    Assert-Plain $folder
    $files=@{"$fixture\demo.SLDPRT"=$t.partHash}
    if($drawing){$files["$fixture\demo.SLDDRW"]=$t.($id+'InputSha256')}
    if(@(Get-ChildItem -LiteralPath $fixture -Force).Count -ne ($files.Count+1) -or
       @(Get-ChildItem -LiteralPath $folder -Force).Count -ne 2){throw 'Unexpected channel outputs'}
    $files["$folder\$leaf.pdf"]=$t.($id+'PdfSha256')
    $files["$folder\$leaf.SLDDRW"]=$t.($id+'DrawingSha256')
    $files["$install\SWPlateAssistant.dll"]=$Report.engineerHash
    $files["$install\templates.json"]=$Report.templateHash
    foreach($path in $files.Keys){
        if((Digest $path) -ne $files[$path] -or (Get-Item -LiteralPath $path).Length -le 0){throw 'Changed channel file'}
    }
    # Inspect the pinned archive without extracting or running its contents.
    $zip="$evidenceRoot\previous.zip"
    if((Digest $zip) -ne $PreviousHash){throw 'Channel previous archive mismatch'}
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive=[IO.Compression.ZipFile]::OpenRead($zip)
    try{
        foreach($name in 'SWPlateAssistant.dll','templates.json'){
            $entries=@($archive.Entries | Where-Object FullName -eq $name)
            if($entries.Count -ne 1 -or $entries[0].FullName -cne $name){throw 'Unexpected channel archive entries'}
            $stream=$entries[0].Open()
            try{
                if((Get-FileHash -InputStream $stream -Algorithm SHA256).Hash -ne $files["$install\$name"]){throw 'Channel archive payload mismatch'}
            }finally{$stream.Dispose()}
        }
    }finally{$archive.Dispose()}
}
# R214/R215: the native probe stopped before any menu command. These
# receipts authorize a clean test upgrade only, never a feature pass.
function Assert-FinishFacts($Report) {
    if($Report.mode -isnot [string] -or $Report.mode -cnotin 'engouterroundpart','enginnerroundpart'){
        throw 'Unexpected finish mode'
    }
    $strings=@{runId=$StepRun;status='failed';phase='done';revision='29.5.1';failedAt=$Report.mode
        inputPolicy='dedicated-win10';closeMethod='WM_CLOSE';eventCheck='clear';commandIds='41771,41770,41772'}
    foreach($k in $strings.Keys){
        if($Report.$k -isnot [string] -or $Report.$k -cne $strings[$k]){throw "Unexpected finish $k"}
    }
    $yes='loaded','unloaded','closed','installModule','frameReady','exitRequested','exitOk'
    $flags=$yes+@('preloaded','moduleBeforeLoad','errorReport')
    foreach($k in $flags){
        if($Report.$k -isnot [bool] -or $Report.$k -ne ($k -cin $yes)){throw "Unexpected finish $k"}
    }
    $zero='monitorsBefore','loadCode','beforeUnload','unloadCode','beforeClose','exitCode','remaining'
    foreach($k in ($zero+@('process','session','observationSeconds','hresult','line'))){
        if(($Report.$k -isnot [int] -and $Report.$k -isnot [long]) -or ($k -cin $zero -and $Report.$k -ne 0)){
            throw "Unsafe finish $k"
        }
    }
    foreach($k in 'probeHash','engineerHash','templateHash'){
        if($Report.$k -isnot [string] -or $Report.$k -cnotmatch '^(?!0{64})[0-9A-F]{64}\z'){throw "Invalid finish $k"}
    }
    $times='startedAt','trialEnded','unloadedAt','detachedAt','closeRequestedAt','observedAt','finishedAt'
    $last=[DateTimeOffset]::MinValue
    foreach($k in $times){
        if(!$Report.$k -or [DateTimeOffset]$Report.$k -lt $last){throw "Unsafe finish clock $k"}
        $last=[DateTimeOffset]$Report.$k
    }
    $other='mode','probeHash','templateHash','engineerHash','trial','process','session','observationSeconds','line','hresult',
        'monitorSamples','monitorCorePercent','monitorDuringClose','monitorPids','remainingPids'
    $expected=$other+$times+$zero+$flags+@($strings.Keys)
    if(@($Report.PSObject.Properties.Name).Count -ne $expected.Count -or
       @($Report.PSObject.Properties.Name | Where-Object {$_ -cnotin $expected}).Count -or
       $StepRun -cnotmatch '^(?!0{32})[a-f0-9]{32}\z' -or $Report.probeHash -eq $Report.engineerHash -or
       $Report.process -lt 1 -or $Report.session -lt 1 -or $Report.hresult -ne -2146233087 -or $Report.line -ne 347 -or
       $Report.monitorSamples -isnot [array] -or $Report.monitorSamples.Count -lt 3 -or
       ($Report.monitorCorePercent -isnot [decimal] -and $Report.monitorCorePercent -isnot [double] -and $Report.monitorCorePercent -isnot [int] -and $Report.monitorCorePercent -isnot [long]) -or
       !($Report.monitorCorePercent -ge 0 -and $Report.monitorCorePercent -lt 50) -or
       $Report.observationSeconds -lt 10 -or $null -ne $Report.monitorDuringClose -or
       $Report.monitorPids -isnot [array] -or $Report.monitorPids.Count -or
       $Report.remainingPids -isnot [array] -or $Report.remainingPids.Count){
        throw 'Unsafe finish session'
    }
    foreach($sample in $Report.monitorSamples){
        if($sample.pid -lt 1 -or $sample.pid -eq $Report.process -or $null -eq $sample.cpu -or $sample.cpu -lt 0 -or
           !$sample.at -or !$sample.started -or [DateTimeOffset]$sample.at -lt [DateTimeOffset]$sample.started){
            throw 'Invalid finish monitor sample'
        }
    }
    $t=$Report.trial
    if($t.fixtureId -isnot [string] -or $t.fixtureId -cnotmatch '^(?!0{32})[a-f0-9]{32}\z' -or $t.fixtureId -ceq $StepRun -or
       $t.partHash -isnot [string] -or $t.partHash -cnotmatch '^(?!0{64})[a-f0-9]{64}\z'){throw 'Invalid finish fixture'}
    $facts=@{stage='finishProfile';entryPoint='SLDPRT';commandIds=$Report.commandIds;fixtureId=$t.fixtureId
        partHash=$t.partHash;error='InvalidOperationException';hr='-2146233079'}
    if('finishProfileIssue' -cin $t.PSObject.Properties.Name){
        # EdgeFinishReader.Reject stores only a reason and invariant G15 witnesses.
        $issue=$t.finishProfileIssue
        if($issue -isnot [string] -or $issue.Length -gt 216){throw 'Invalid finish diagnostic'}
        $fields=$issue.Split(':')
        $sizes=@{wallPair=4;circleRadius=3;wallArea=3;volumeProfile=8;capMatch=6}
        $plain='body','loops','vertex','axialEnd','rail','circleAxis','midpointPlane','curve','capNormal','capEdges',
            'wallTopology','wallNormal','cylinder','cylinderAxis','caps','slopes','innerLine','volume','wallMatch'
        if($fields[0] -cin $plain){
            if($fields.Count -ne 1){throw 'Unexpected finish diagnostic suffix'}
        }elseif($fields[0] -cin $sizes.Keys -and $fields.Count -eq (1+$sizes[$fields[0]])){
            foreach($value in $fields[1..($fields.Count-1)]){
                if($value -cnotmatch '^-?[0-9]{1,15}(?:\.[0-9]{1,18})?(?:E[+-][0-9]{2,3})?\z'){throw 'Malformed finish witness'}
            }
        }else{throw 'Unknown finish diagnostic'}
        $facts.finishProfileIssue=$issue
    }
    if(@($t.PSObject.Properties.Name).Count -ne $facts.Count){throw 'Unexpected finish evidence'}
    foreach($k in $facts.Keys){
        if($k -cnotin $t.PSObject.Properties.Name -or $t.$k -isnot [string] -or $t.$k -cne $facts[$k]){throw "Unexpected finish fact $k"}
    }
}
function Assert-FinishExit($Report) {
    Assert-Quiet
    foreach($dir in @($base,"$base\fixtures",$install,$evidenceRoot)){Assert-Plain $dir}
    $file="$base\result.json"
    $controller="$evidenceRoot\output.log"
    Assert-Plain $controller
    $out=Get-Content -Raw -LiteralPath $controller -Encoding UTF8 | ConvertFrom-Json
    if($out.probeCleanup -isnot [bool] -or !$out.probeCleanup){throw 'Finish probe cleanup missing'}
    $out.PSObject.Properties.Remove('probeCleanup')
    $json=ConvertTo-Json -InputObject $Report -Compress -Depth 12
    if((Digest $file) -ne $PinnedFinishFixture -or
       (ConvertTo-Json -InputObject (Get-Content -LiteralPath $file -Raw -Encoding UTF8 | ConvertFrom-Json) -Compress -Depth 12) -cne $json -or
       (ConvertTo-Json -InputObject $out -Compress -Depth 12) -cne $json){throw 'Changed finish receipt'}
    Assert-FinishFacts $Report
    $t=$Report.trial
    $fixture="$base\fixtures\$($t.fixtureId)"
    Assert-Plain $fixture
    $contents=@(Get-ChildItem -LiteralPath $fixture -Force)
    if($contents.Count -ne 1 -or $contents[0].Name -cne 'demo.SLDPRT' -or $contents[0].PSIsContainer){
        throw 'Unexpected finish fixture contents'
    }
    $files=@{"$fixture\demo.SLDPRT"=$t.partHash}
    $files["$install\SWPlateAssistant.dll"]=$Report.engineerHash
    $files["$install\templates.json"]=$Report.templateHash
    foreach($path in $files.Keys){
        if((Digest $path) -ne $files[$path] -or (Get-Item -LiteralPath $path).Length -le 0){throw 'Changed finish file'}
    }
    # Inspect the pinned archive without extracting or running its contents.
    $zip="$evidenceRoot\previous.zip"
    if((Digest $zip) -ne $PreviousHash){throw 'Finish previous archive mismatch'}
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive=[IO.Compression.ZipFile]::OpenRead($zip)
    try{
        foreach($name in 'SWPlateAssistant.dll','templates.json'){
            $entries=@($archive.Entries | Where-Object FullName -eq $name)
            if($entries.Count -ne 1 -or $entries[0].FullName -cne $name){throw 'Unexpected finish archive entries'}
            $stream=$entries[0].Open()
            try{
                if((Get-FileHash -InputStream $stream -Algorithm SHA256).Hash -ne $files["$install\$name"]){throw 'Finish archive payload mismatch'}
            }finally{$stream.Dispose()}
        }
    }finally{$archive.Dispose()}
}
function Assert-ArcExit($Report) {
    $t=$Report.trial
    Assert-Quiet
    foreach($dir in @($base,"$base\fixtures",$install)){Assert-Plain $dir}
    $file="$base\result.json"
    if((Digest $file) -ne $PinnedArcReceipt -or
       (ConvertTo-Json -InputObject $Report -Compress -Depth 12) -cne
       (ConvertTo-Json -InputObject (Get-Content -LiteralPath $file -Raw -Encoding UTF8 | ConvertFrom-Json) -Compress -Depth 12)){
        throw 'Arc slot exit receipt changed'
    }
    # This is an exit/ownership gate. Host PDF and visual failures remain failures.
    $saved=$Report.status -ceq 'passed'
    $strings=@{runId=$StepRun;mode='engarcslotpart';phase='done'
        inputPolicy='dedicated-win10';revision='29.5.1';eventCheck='clear';closeMethod='WM_CLOSE'}
    if($saved){
        if($Report.arcslotFilesVerified -isnot [bool] -or !$Report.arcslotFilesVerified -or
           @($Report.PSObject.Properties.Name | Where-Object {$_ -in 'failedAt','line','hresult','closeError','timeout'}).Count){
            throw 'Arc saved session error'
        }
    }else{
        $strings.status='failed'
        $strings.failedAt='engarcslotpart'
    }
    foreach($k in $strings.Keys){
        if($Report.$k -isnot [string] -or $Report.$k -cne $strings[$k]){throw "Unexpected arc slot $k"}
    }
    $yes='loaded','unloaded','closed','frameReady','installModule','exitRequested','exitOk'
    foreach($k in ($yes+@('errorReport','preloaded','moduleBeforeLoad'))){
        if($Report.$k -isnot [bool] -or $Report.$k -ne ($k -in $yes)){throw "Unexpected arc slot $k"}
    }
    foreach($k in 'monitorsBefore','beforeClose','beforeUnload','loadCode','unloadCode','exitCode','remaining'){
        if(($Report.$k -isnot [int] -and $Report.$k -isnot [long]) -or $Report.$k -ne 0){throw "Unsafe arc slot $k"}
    }
    if($Report.remainingPids -isnot [array] -or $Report.remainingPids.Count -or
       $Report.monitorPids -isnot [array] -or $Report.monitorPids.Count -or
       $Report.process -lt 1 -or $Report.session -lt 1 -or $Report.monitorSamples.Count -lt 3 -or
       $Report.monitorCorePercent -lt 0 -or $Report.monitorCorePercent -ge 50 -or
       $Report.observationSeconds -lt 10 -or $null -ne $Report.monitorDuringClose -or
       (!$saved -and ($Report.hresult -ne -2146233087 -or $Report.line -lt 1)) -or
       $Report.commandIds -cnotmatch '^[1-9][0-9]*(,[1-9][0-9]*){2}\z' -or
       $Report.probeHash -notmatch '^[a-f0-9]{64}\z' -or $Report.probeHash -eq $Report.engineerHash){
        throw 'Unsafe arc slot session'
    }
    $facts=@{stage='arcslotCommandError';entryPoint='SLDPRT';arcslotSource='unchanged';arcslotBlockers='S25'
        commandIds=$Report.commandIds;arcslotDatumPrompt='verified';error='InvalidOperationException';hr='-2146233079'}
    if($saved){
        $facts=@{stage='passed';entryPoint='SLDPRT';arcslotSource='unchanged';draftPair='saved'
            commandIds=$Report.commandIds;arcslotDatumPrompt='verified';arcslotReviewButton='available'
            arcslotFormats='default';arcslotSavePrompt='verified';arcslotDelivery='SLDDRW+PDF';arcslotReopened='3'}
        foreach($prefix in 'arcslotWork','arcslotSaved'){
            $facts[$prefix+'Views']='3'
            $facts[$prefix+'X']='0,75'
            $facts[$prefix+'Y']='0,40,60'
            $facts[$prefix+'Marks']='R40/8/110/330/Through'
            $facts[$prefix+'References']='verified'
        }
    }
    foreach($k in $facts.Keys){
        if($t.$k -isnot [string] -or $t.$k -cne $facts[$k]){throw "Unexpected arc slot $k"}
    }
    if($saved){
        if(@($t.PSObject.Properties.Name).Count -ne ($facts.Count+5) -or
           $t.arcslotSheetMm -cnotin '210x297','420x297' -or
           $t.arcslotPdfSha256 -cnotmatch '^[a-f0-9]{64}\z' -or
           $t.arcslotDrawingSha256 -cnotmatch '^[a-f0-9]{64}\z'){
            throw 'Unclassified arc delivery'
        }
    }elseif(@($t.PSObject.Properties.Name).Count -ne ($facts.Count+3) -or
       $t.arcslotRejection -cnotmatch '^(center-(missing|empty|other|local|offset|position|group|link|cross)|x-ordinate|y-ordinate|width-rebuild|width-suffix)\z'){throw 'Unclassified arc rejection'}
    if(
       $t.fixtureId -cnotmatch '^[a-f0-9]{32}\z' -or $t.partHash -cnotmatch '^[a-f0-9]{64}\z'){
        throw 'Unclassified arc slot failure'
    }
    $fixture=Join-Path "$base\fixtures" $t.fixtureId
    Assert-Plain $fixture
    $count=1
    if($saved){
        $count=2
        $name='demo-'+[char]0x590D+[char]0x6838
        $out=Join-Path $fixture $name
        Assert-Plain $out
        if(@(Get-ChildItem -LiteralPath $out -Force).Count -ne 2 -or
           (Digest "$out\$name.pdf") -ne $t.arcslotPdfSha256 -or
           (Digest "$out\$name.SLDDRW") -ne $t.arcslotDrawingSha256){throw 'Changed arc pair'}
    }
    if(@(Get-ChildItem -LiteralPath $fixture -Force).Count -ne $count -or
       (Digest "$fixture\demo.SLDPRT") -ne $t.partHash -or
       (Digest "$install\SWPlateAssistant.dll") -ne $Report.engineerHash -or
       (Digest "$install\templates.json") -ne $Report.templateHash){
        throw 'Arc slot source or installed package changed'
    }
}
Assert-Quiet
if($PinnedH07Hash -or $PinnedBM02Hash -or $PinnedArcReceipt -or $PinnedPdfFailure -or $PinnedNotchFailure -or $PinnedNotchDrawing -or $PinnedR3Recovery -or $PinnedChannelReceipt -or $PinnedFinishFixture){
    Assert-Plain $base
    Assert-Plain "$base\result.json"
}
$r=Get-Content "$base\result.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$retained139=$StepRun -eq 'a0fc0c0b3f9c43bd9b2249f5cb194a61'
$recoveredR3=$false
if($PinnedR3Recovery){
    $pins=Get-R3RecoveryPins $StepRun
    $recoveredR3=Test-R3AssistedExit $pins $PreviousHash $PinnedR3Recovery
}
$recovered170=$StepRun -ceq 'ab9ed5c276454b549196fa1a427c3571' -and $PinnedNotchFailure
if($r.runId -ne $StepRun -or $r.phase -ne 'done' -or (!$retained139 -and !$recovered170 -and !$recoveredR3 -and $r.exitCode -ne 0) -or
   $r.eventCheck -ne 'clear'){throw 'Previous desktop session not complete'}
if($PinnedH13Hash -or $PinnedH07Hash -or $PinnedBM02Hash -or $PinnedArcReceipt -or $PinnedPdfFailure -or $PinnedNotchFailure -or $PinnedNotchDrawing -or $PinnedR3Recovery -or $PinnedChannelReceipt -or $PinnedFinishFixture){
    # Only the clean exit of the last session matters for upgrade safety.
    # A retired menu run is never evidence of a successful H13 delivery.
    # task.ps1 attaches probeCleanup to stdout after result.json is finalized.
    # Verify the actual probe registrations again at the time of upgrade.
    $probeId='{AE316C42-861B-409F-9284-C16D6321A673}'
    foreach($key in @("HKLM:\SOFTWARE\SolidWorks\Addins\$probeId","HKLM:\Software\Classes\CLSID\$probeId",
                      "HKCU:\Software\SolidWorks\AddInsStartup\$probeId",'Registry::HKEY_CLASSES_ROOT\SWOffline.Probe')){
        if(Test-Path -LiteralPath $key){throw 'Unexpected probe registration'}
    }
}
if($PinnedFinishFixture){
    Assert-FinishExit $r
}elseif($PinnedChannelReceipt){
    Assert-ChannelExit $r
}elseif($PinnedR3Recovery){
    Assert-R3Recovery $r
}elseif($PinnedNotchDrawing){
    Assert-NotchDrawingExit $r
}elseif($PinnedNotchFailure){
    Assert-NotchFailureExit $r
}elseif($PinnedPdfFailure){
    Assert-PdfFailureExit $r
}elseif($PinnedArcReceipt){
    Assert-ArcExit $r
}elseif($retained139){
    Assert-Retained139 $r
}elseif($PinnedBM02Hash){
    if($r.status -ceq 'passed'){Assert-BM02Delivery $r}else{Assert-BM02Failure $r}
}elseif($PinnedH07Hash){
    Assert-H07Delivery $r
}elseif($PinnedH13Hash){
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
if($PinnedH07Hash -and (Digest "$PSScriptRoot\previous\SWPlateAssistant.dll") -ne $r.engineerHash){
    throw 'Previous package does not match the H07 installed build'
}
if(($PinnedBM02Hash -or $PinnedArcReceipt -or $PinnedPdfFailure -or $PinnedNotchFailure -or $PinnedNotchDrawing -or $PinnedR3Recovery -or $PinnedChannelReceipt -or $PinnedFinishFixture) -and ((Digest "$PSScriptRoot\previous\SWPlateAssistant.dll") -ne $r.engineerHash -or
                        (Digest "$PSScriptRoot\previous\templates.json") -ne $r.templateHash)){
    throw 'Previous package does not match the installed build'
}
Invoke-Package previous Verify
if($PinnedArcReceipt){Assert-ArcExit $r}
if($PinnedPdfFailure){Assert-PdfFailureExit $r}
if($PinnedNotchFailure){Assert-NotchFailureExit $r}
if($PinnedNotchDrawing){Assert-NotchDrawingExit $r}
if($PinnedR3Recovery){Assert-R3Recovery $r}
if($PinnedChannelReceipt){Assert-ChannelExit $r}
if($PinnedFinishFixture){Assert-FinishExit $r}
if($retained139){
    Assert-Retained139 $r
    if(Get-ScheduledTask -ErrorAction Stop | Where-Object TaskName -like 'swpa-r139-*'){
        throw 'Unexpected round 139 recovery task'
    }
}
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
