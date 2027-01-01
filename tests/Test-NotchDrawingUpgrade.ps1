# Read-only replay on the dedicated desktop. Do not invoke the installer.
param(
    [Parameter(Mandatory=$true)][string]$UpgradeScript,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-f0-9]{32}\z')][string]$StepRun,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-fA-F0-9]{64}\z')][string]$PinnedNotchDrawing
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
foreach($name in 'Assert-Quiet','Assert-Plain','Digest','Assert-NotchDrawingExit'){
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


$PreviousHash='5bcda6b489b3b8b2ba3a7c501034edb090f9929a84036ddb6e8d16e89c3ea1f1'
Assert-NotchDrawingExit $original
foreach($key in 'notchInputSha256','notchDrawingSha256','notchPdfSha256','notchRepeat','partHash'){
    $changed=$json|ConvertFrom-Json
    $changed.trial.$key='0'*64
    $rejected=$false
    try{Assert-NotchDrawingExit $changed}catch{$rejected=$true}
    if(!$rejected){throw "Accepted changed $key"}
}
foreach($key in 'PreviousHash','PinnedNotchDrawing','StepRun'){
    $value=Get-Variable -Name $key -ValueOnly
    Set-Variable -Name $key -Value ('0'*$value.Length)
    $rejected=$false
    try{Assert-NotchDrawingExit $original}catch{$rejected=$true}
    if(!$rejected){throw "Accepted changed $key"}
    Set-Variable -Name $key -Value $value
}
Assert-NotchDrawingExit $original
'PASS notch drawing read-only upgrade preflight and mutation checks'
