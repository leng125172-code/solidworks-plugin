# Read-only replay on the dedicated desktop. Do not invoke the installer.
param(
    [Parameter(Mandatory=$true)][string]$UpgradeScript,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-f0-9]{32}\z')][string]$StepRun,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-fA-F0-9]{64}\z')][string]$PinnedPdfFailure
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
foreach($name in 'Assert-Quiet','Assert-Plain','Digest','Assert-PdfFailureExit'){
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

$PreviousHash='07e12b89c959cc44079e05785afdff0c2a0ba5ee0be82eee53ee3a84c16e225c'
Assert-PdfFailureExit $original
function Reject([string]$Key,$Value,[switch]$Trial){
    $copy=$json | ConvertFrom-Json
    if($Trial){$copy.trial.$Key=$Value}else{$copy.$Key=$Value}
    try{Assert-PdfFailureExit $copy}catch{return}
    throw "Accepted changed $Key"
}
Reject closed $false
Reject beforeClose 1
Reject exitCode 1
Reject status 'passed'
Reject bm02FailureClosed '2' -Trial
Reject bm02FailureWorkSha256 ('0'*64) -Trial
Reject mode 'engbm02compounddrawing'
Reject bm02Source 'changed' -Trial
Reject bm02Input 'changed' -Trial
Reject partHash ('0'*64) -Trial
$verified=$PreviousHash
$PreviousHash='0'*64
$rejected=$false
try{Assert-PdfFailureExit $original}catch{$rejected=$true}
if(!$rejected){throw 'Accepted wrong previous package'}
$PreviousHash=$verified
$PinnedPdfFailure='0'*64
try{Assert-PdfFailureExit $original}catch{
    'PASS PDF failure read-only upgrade preflight and mutation checks'
    return
}
throw 'Accepted wrong guest digest'
