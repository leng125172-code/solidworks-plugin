# Read-only replay on the dedicated desktop. Do not invoke the installer.
param(
    [Parameter(Mandatory=$true)][string]$UpgradeScript,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-f0-9]{32}\z')][string]$StepRun,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-fA-F0-9]{64}\z')][string]$PinnedChannelReceipt,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-fA-F0-9]{64}\z')][string]$PreviousHash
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
foreach($name in 'Assert-Quiet','Assert-Plain','Digest','Assert-ChannelFacts','Assert-ChannelExit'){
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
Assert-ChannelExit $original
# Exercise validation independently of the guest receipt and controller hashes.
$mutations=@{
    status='failed'; revision='29.5.0'; mode='engmenu'; eventCheck='fault'; process=0
    exitCode=1; remainingPids=@(42); monitorPids=@(42); errorReport=$true
    beforeUnload=1; beforeClose=1; unloadCode=1; exitOk=$false; closeMethod='other'
    loaded=$false; unloaded=$false; exitRequested=$false; monitorCorePercent=50
    observationSeconds=1; inputPolicy='other'; detachedAt=''; installModule=$false
}
$id=if($original.mode.StartsWith('engcross')){'crosschannel'}else{'deepchannel'}
$mutations[$id+'FilesVerified']=$false
foreach($key in $mutations.Keys){
    $changed=$json|ConvertFrom-Json
    $changed.$key=$mutations[$key]
    $rejected=$false
    try{Assert-ChannelFacts $changed}catch{$rejected=$true}
    if(!$rejected){throw "Accepted unsafe channel $key"}
}
foreach($key in $original.trial.PSObject.Properties.Name){
    $changed=$json|ConvertFrom-Json
    $changed.trial.$key='0'*64
    $rejected=$false
    try{Assert-ChannelFacts $changed}catch{$rejected=$true}
    if(!$rejected){throw "Accepted changed channel fact $key"}
}
$changed=$json|ConvertFrom-Json
$changed.trial | Add-Member -NotePropertyName deliveryBlocked -NotePropertyValue 'true'
$rejected=$false
try{Assert-ChannelFacts $changed}catch{$rejected=$true}
if(!$rejected){throw 'Accepted additional channel failure'}
foreach($key in 'StepRun','PinnedChannelReceipt','PreviousHash'){
    $value=Get-Variable -Name $key -ValueOnly
    Set-Variable -Name $key -Value ('0'*$value.Length)
    $rejected=$false
    try{Assert-ChannelExit $original}catch{$rejected=$true}
    if(!$rejected){throw "Accepted changed $key"}
    Set-Variable -Name $key -Value $value
}
Assert-ChannelExit $original
'PASS channel read-only upgrade preflight and mutation checks'
