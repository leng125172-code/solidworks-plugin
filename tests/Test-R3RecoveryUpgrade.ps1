# Read-only replay on the dedicated desktop. Do not invoke the installer.
param(
    [Parameter(Mandatory=$true)][string]$UpgradeScript,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-f0-9]{32}\z')][string]$StepRun,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-fA-F0-9]{64}\z')][string]$PinnedR3Recovery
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
foreach($name in 'Assert-Quiet','Assert-Plain','Digest','Assert-R3Recovery'){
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


$PreviousHash='963bd77a4cf56179f8433ff7e57a186e0047dedf78afdece97c916e7752ab9a8'
Assert-R3Recovery $original
foreach($key in 'r3frontBlockers','r3frontRetained','fixtureId','partHash'){
    $changed=$json|ConvertFrom-Json
    $changed.trial.$key='0'*64
    $rejected=$false
    try{Assert-R3Recovery $changed}catch{$rejected=$true}
    if(!$rejected){throw "Accepted changed $key"}
}
foreach($key in 'PreviousHash','PinnedR3Recovery','StepRun'){
    $value=Get-Variable -Name $key -ValueOnly
    Set-Variable -Name $key -Value ('0'*$value.Length)
    $rejected=$false
    try{Assert-R3Recovery $original}catch{$rejected=$true}
    if(!$rejected){throw "Accepted changed $key"}
    Set-Variable -Name $key -Value $value
}
Assert-R3Recovery $original
'PASS R3 recovery read-only upgrade preflight and mutation checks'
