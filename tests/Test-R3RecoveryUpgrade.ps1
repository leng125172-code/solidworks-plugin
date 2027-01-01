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
foreach($name in 'Assert-Quiet','Assert-Plain','Digest','Get-R3RecoveryPins','Assert-R3BlockedExit','Test-R3AssistedExit','Assert-R3Recovery'){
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
# Independent archive expectations. A valid hash from the other recovery
# must not be accepted by the gate for this run.
$archives=@{
    'dc36966b464445d5a05fbe6410e903e2'='3e3996f321800f98136e5ebae4aa1962b755d80b28b491f70772a80c411957f5'
    'e528a4bb49964ec492d069fc2c9e1cf4'='b61193465c01d384f5f5e9d0a806388d89cd3fd2c3abc7c667544d5306a2c89e'
    'a17d4eb4c2d84c5c8e41404828a867c8'='3a168174fdcfb36118d362d663dea785ffd426e61c59d10d2e768573cb3188fd'
    '44202b7568664f698804f2e80649f95a'='1007ea4ef9fb6cd56f0faf60768f946898fd23785277cfa8798a9f623af1804b'
    '3304e66d611b42ec844a69dfe320a6aa'='22a6940dd520234c6c3d06cf2d926f1c466ff25fec5761db4fc80b26599b615e'
    'dc4fa209f04f42f4b3864dbbbf8a9ad2'='fc07db260c7c2ea047d7effdb812d665a8e24c6d169571ebd80789530b0a1b4c'
    'e91c00e117504266bd32a128c4084238'='67d4d9c1e83263dc18accbf6d16cfac38c1e7f74061bea1788727d29a577c132'
    'c247640781ae419e80ea997373b3bd23'='fc268dc2b6ca8d202a7caf1905601163197552d410b764f92f8e379590ce3554'
    '6e1f01f4e48d4f1995d297a7f69620f1'='963bd77a4cf56179f8433ff7e57a186e0047dedf78afdece97c916e7752ab9a8'
    'ba595dff009d4ee1bc9ed409f5677863'='76a19b9bf9ea1d2c8cc8103744a50bf1e07fa77453ecf7af936d1ed8d29a7d3d'
}
if($StepRun -cnotin $archives.Keys){throw 'Unknown preflight run'}
$PreviousHash=$archives[$StepRun]
Assert-R3Recovery $original
$pins=Get-R3RecoveryPins $StepRun
if($null -eq $original.exitCode -and !(Test-R3AssistedExit $pins $PreviousHash $PinnedR3Recovery)){
    throw 'Receipt cannot reach the assisted exit gate'
}
if((Test-R3AssistedExit $pins ('0'*64) $PinnedR3Recovery) -or
   (Test-R3AssistedExit $pins $PreviousHash ('0'*64))){
    throw 'Assisted exit accepted a mismatched handoff'
}
$trialKeys='fixtureId','partHash'
if($pins.Round -eq 205){$trialKeys='error','detail','stage','entryPoint'}
elseif($pins.Round -eq 184){$trialKeys+='r3frontWorkWebDisplay','r3frontWorkIssues','r3frontWorkReviewCount'}
elseif($pins.Round -in 191,193){$trialKeys+='eqbevelBlockers','eqbevelDatumPrompt','eqbevelSource'}
elseif($pins.Round -eq 203){$trialKeys+='error','raisedbossSource','raisedbossGeometry','raisedbossDesign','raisedbossDatumPrompt','raisedbossWorkReferences','raisedbossSavePrompt'}
elseif($pins.Round -eq 200){$trialKeys+='raisedbossBlockers','raisedbossSource','raisedbossGeometry','raisedbossDesign','raisedbossDatumPrompt'}
elseif($pins.Round -eq 192){$trialKeys+='eqbevelBlockers','eqbevelCutReadback','eqbevelIssueReturned'}
else{$trialKeys+='r3frontBlockers'}
if($pins.Round -in 182,184,192){
    if($pins.Round -eq 192){$trialKeys+='eqbevelGeometry','eqbevelSource','eqbevelDatumPrompt'}
    else{$trialKeys+='r3frontDiscard','r3frontSource','r3frontReviewButton'}
    # Exercise exit semantics independently of the immutable receipt hash.
    $controller=Get-Content -Raw -LiteralPath "$evidenceRoot\output.log" -Encoding UTF8|ConvertFrom-Json
    Assert-R3BlockedExit $original $controller $pins
    $mutations=@{
        exitCode=1; remainingPids=@(42); monitorPids=@(42); eventCheck='fault'; errorReport=$true
        beforeUnload=1; beforeClose=1; unloadCode=1; exitOk=$false; closeMethod='other'
    }
    foreach($key in $mutations.Keys){
        $changed=$json|ConvertFrom-Json
        $changed.$key=$mutations[$key]
        $rejected=$false
        try{Assert-R3BlockedExit $changed $controller $pins}catch{$rejected=$true}
        if(!$rejected){throw "Accepted unsafe $key"}
    }
    $controller.probeCleanup=$false
    $rejected=$false
    try{Assert-R3BlockedExit $original $controller $pins}catch{$rejected=$true}
    if(!$rejected){throw 'Accepted missing probe cleanup'}
}elseif($pins.Round -eq 205){
    $trialKeys+='crosschannelRetained'
}elseif($pins.Round -in 200,203){
    $trialKeys+='raisedbossRetained'
}elseif($pins.Round -in 191,193){
    $trialKeys+='eqbevelRetained'
}else{
    $trialKeys+='r3frontRetained'
}
foreach($key in $trialKeys){
    $changed=$json|ConvertFrom-Json
    $changed.trial.$key='0'*64
    $rejected=$false
    try{Assert-R3Recovery $changed}catch{$rejected=$true}
    if(!$rejected){throw "Accepted changed $key"}
}
foreach($other in $archives.Keys){
    if($other -ceq $StepRun){continue}
    $PreviousHash=$archives[$other]
    $rejected=$false
    try{Assert-R3Recovery $original}catch{$rejected=$true}
    if(!$rejected){throw 'Accepted archive from a different run'}
    $PreviousHash=$archives[$StepRun]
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
