# Read-only replay on the dedicated desktop. Do not invoke the installer.
param(
    [Parameter(Mandatory=$true)][string]$UpgradeScript,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-f0-9]{32}\z')][string]$StepRun,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-fA-F0-9]{64}\z')][string]$PinnedNotchFailure
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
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
foreach($name in 'Assert-Quiet','Assert-Plain','Digest','Assert-NotchFailureExit'){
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

$review=$StepRun -ceq '640349ca1fcd45d4bc7364f40e1dddd0'
$rejectedPdf=$StepRun -cin 'c5d60fab976c4dca8c81db927605faa3','81e7b786e3d44d82b31810aee6e65113'
$recovered=$StepRun -ceq 'ab9ed5c276454b549196fa1a427c3571'
$blocked=$StepRun -cin 'ea4c44ff4ada400c88389a6074dfbc98','cb2d6d268df04fe8bcca6c1e8213ee60','edd34d5b600c47f588c2c1344235061d','f3db0f128e49410a99365e1321a81fe9','047ac9f3480d4c3a8c5ef1f2484e2856'
$PreviousHash=if($StepRun -ceq 'ea4c44ff4ada400c88389a6074dfbc98'){'8ea81c67e6c3a14561b0bfd50a3bd30e5a4be4e031a9569d9a5c06e3199f5bd7'}elseif($StepRun -ceq 'cb2d6d268df04fe8bcca6c1e8213ee60'){'90233ad628c4b559a703356fe5754e0b55e682ce1a227f9529f45eea8e22f0a0'}elseif($StepRun -ceq 'edd34d5b600c47f588c2c1344235061d'){'1d66648cb28b3c77d91234ae272543e93ce5b034ffb6ea5409436a5e9fa7b671'}elseif($blocked){'4e7ed7f62c766788ee00491a2bcbf6772bfb2e191c66855127b8ad1c42edbf6f'}elseif($recovered){'4539c3d3b09ecd74ed1d92f3a08ae5cf2ca7ef000c7e5225383ae4ab1f9fbc7e'}elseif($StepRun -ceq '81e7b786e3d44d82b31810aee6e65113'){'6d9ff7a729569ed24464500884b071a87449244d619e61675c58e8a77c37354b'}elseif($rejectedPdf){'b6cf15ead190c1c5ff6c94ee058f2b0e1f12944221e7407d751fca3f90f53073'}elseif($review){'13d23ba85a79b30f28bd3f1a973f2bcf0d22578a0b43c639d08ee7a3e83f35d9'}else{'28655e3fe763eb133765c94fafd20bd465ea992f3d2d052f0ec6cb7410246b1c'}
Assert-NotchFailureExit $original
function Reject([string]$Key,$Value,[switch]$Trial){
    $copy=$json | ConvertFrom-Json
    if($Trial){$copy.trial.$Key=$Value}else{$copy.$Key=$Value}
    try{Assert-NotchFailureExit $copy}catch{return}
    throw "Accepted changed $Key"
}
if($recovered){
    Reject closed $true
    Reject notchBlockers 'unknown' -Trial
    Reject failedAt 'done'
}else{
    Reject closed $false
    Reject beforeClose 1
}
Reject exitCode 1
if($rejectedPdf){
    Reject status 'failed'
    Reject notchFilesVerified $false
    Reject notchDelivery 'SLDDRW' -Trial
    Reject notchReopened '0' -Trial
    Reject notchSavedReferences 'unknown' -Trial
    Reject notchDrawingSha256 ('0'*64) -Trial
    Reject notchPdfSha256 ('0'*64) -Trial
}else{Reject status 'passed'}
if($blocked){
    Reject notchDiscard 'unknown' -Trial
    Reject notchCheck 'passed' -Trial
    Reject notchWorkScale '1:2' -Trial
    Reject notchReviewButton 'available' -Trial
}elseif($review){
    Reject notchDiscard 'unknown' -Trial
    Reject notchReviewButton 'available' -Trial
    Reject notchWorkReviewCount '17/0' -Trial
}elseif(!$rejectedPdf -and !$recovered){
    Reject notchIssueReturned 'unknown' -Trial
    Reject notchIssue 'G53' -Trial
}
Reject notchGeometry 'unknown' -Trial
Reject mode 'engnotchdrawing'
Reject notchSource 'changed' -Trial
Reject partHash ('0'*64) -Trial
$verified=$PreviousHash
$PreviousHash='0'*64
$rejected=$false
try{Assert-NotchFailureExit $original}catch{$rejected=$true}
if(!$rejected){throw 'Accepted wrong previous package'}
$PreviousHash=$verified
$PinnedNotchFailure='0'*64
try{Assert-NotchFailureExit $original}catch{
    'PASS notch failure read-only upgrade preflight and mutation checks'
    return
}
throw 'Accepted wrong guest digest'
