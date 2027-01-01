# Read-only replay on the dedicated desktop. Do not invoke the installer.
param(
    [Parameter(Mandatory=$true)][string]$UpgradeScript,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-f0-9]{32}\z')][string]$StepRun,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-fA-F0-9]{64}\z')][string]$PinnedArcReceipt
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
foreach($name in 'Assert-Quiet','Assert-Plain','Digest','Assert-ArcExit'){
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

Assert-ArcExit $original
function Reject([string]$Key,$Value,[switch]$Trial){
    $copy=$json | ConvertFrom-Json
    if($Trial){$copy.trial.$Key=$Value}else{$copy.$Key=$Value}
    try{Assert-ArcExit $copy}catch{return}
    throw "Accepted changed $Key"
}
Reject closed $false
Reject beforeClose 1
Reject exitCode 1
if($original.status -ceq 'passed'){
    Reject status 'failed'
    Reject arcslotFilesVerified $false
    Reject arcslotSavedReferences 'wrong' -Trial
    Reject arcslotPdfSha256 ('0'*64) -Trial
    Reject arcslotDrawingSha256 ('0'*64) -Trial
}else{
    Reject status 'passed'
    Reject arcslotRejection 'unclassified' -Trial
}
Reject mode 'engarcslotdrawing'
Reject arcslotSource 'changed' -Trial
Reject partHash ('0'*64) -Trial
$PinnedArcReceipt='0'*64
try{Assert-ArcExit $original}catch{
    'PASS arc slot read-only upgrade preflight and mutation checks'
    return
}
throw 'Accepted wrong guest digest'
