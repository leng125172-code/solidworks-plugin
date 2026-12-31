# Read-only replay on the dedicated desktop. Do not invoke the installer.
param(
    [Parameter(Mandatory=$true)][string]$UpgradeScript,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-f0-9]{32}\z')][string]$StepRun,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-fA-F0-9]{64}\z')][string]$PinnedBM02Hash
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
$ast=[System.Management.Automation.Language.Parser]::ParseFile($path,[ref]$tokens,[ref]$parseErrors)
if($parseErrors.Count){throw 'Upgrade script parse failure'}
foreach($name in 'Assert-Plain','Digest','Assert-BM02Session','Assert-BM02Delivery'){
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
Assert-BM02Delivery $original
function Reject([string]$Key,$Value,[switch]$Trial) {
    $copy=$json | ConvertFrom-Json
    $target=if($Trial){$copy.trial}else{$copy}
    $target.$Key=$Value
    try{Assert-BM02Delivery $copy}
    catch{return}
    throw "BM02 upgrade accepted bad $Key"
}
Reject mode 'engbm02conflictdrawing'
Reject inputPolicy 'shared'
Reject remaining 1
Reject beforeClose 1
Reject exitCode 1
Reject eventCheck 'failed'
Reject bm02FilesVerified $false
Reject bm02Source 'changed' -Trial
Reject bm02SavedPrinted0 'M10' -Trial
Reject bm02WorkMarks 'M10,M8' -Trial
foreach($key in 'partHash','bm02PdfSha256','bm02DrawingSha256'){
    Reject $key ('0'*64) -Trial
}
if($original.trial.entryPoint -ceq 'SLDDRW'){
    Reject bm02InputSha256 ('0'*64) -Trial
    Reject bm02Input 'changed' -Trial
    Reject bm02Repeat 'changed' -Trial
    Reject bm02KeptX '0,35' -Trial
    Reject bm02OpenLock 'unknown' -Trial
}
if($original.mode -ceq 'engbm02suppresseddrawing'){
    Reject bm02Suppressed '170/90/10' -Trial
}
if($original.mode -cin 'engbm02lhpart','engbm02lhdrawing'){
    Reject bm02TapDesign 'M10x1.5-6H-RH:15/M8x1.25-6H-RH:15' -Trial
}
"PASS BM02 read-only upgrade preflight and mutation checks $($original.mode)"
