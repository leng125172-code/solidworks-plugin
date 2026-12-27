# Isolated Win10 test only. Run beside fresh, locally verified current.zip and previous.zip.
param(
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-fA-F0-9]{64}$')][string]$CurrentHash,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-fA-F0-9]{64}$')][string]$PreviousHash,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-f0-9]{32}$')][string]$StepRun
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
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
Assert-Quiet
$r=Get-Content "$base\result.json" -Raw | ConvertFrom-Json
if($r.mode -ne 'engstepped' -or $r.runId -ne $StepRun -or $r.status -ne 'passed' -or
   $r.phase -ne 'done' -or $r.exitCode -ne 0 -or $r.eventCheck -ne 'clear' -or
   $r.trial.fixtureId -notmatch '^[a-f0-9]{32}$'){throw 'Expected a completed seven-hole trial'}
$fixture=Join-Path "$base\fixtures" $r.trial.fixtureId
Assert-Plain $fixture
Assert-Plain (Split-Path $settings)
foreach($item in @($settings,"$settings.bak","$settings.lock")){
    if(Test-Path -LiteralPath $item){throw 'Personal settings present'}
}
$hadStart=Test-Path -LiteralPath $startup
if($hadStart){
    $key=Get-Item -LiteralPath $startup
    if($key.ValueCount -ne 1 -or $key.SubKeyCount -ne 0 -or $key.GetValueKind('') -ne 'DWord' -or
        $key.GetValue('') -ne 0){throw 'Unexpected startup preference'}
    $key.Close()
}
if(@(Get-ChildItem -LiteralPath $install -Force).Count -ne 5){throw 'Unexpected installation content'}
foreach($version in 'current','previous'){
    $zip="$PSScriptRoot\$version.zip"
    $hash=if($version -eq 'current'){$CurrentHash}else{$PreviousHash}
    if((Digest $zip) -ne $hash -or (Test-Path "$PSScriptRoot\$version")){throw 'Archive mismatch or reused folder'}
    Expand-Archive -LiteralPath $zip -DestinationPath "$PSScriptRoot\$version"
}
$now=Digest "$PSScriptRoot\current\SWPlateAssistant.dll"
$old=Digest "$PSScriptRoot\previous\SWPlateAssistant.dll"
if($now -ne $r.engineerHash -or $now -eq $old){throw 'Unexpected candidate identities'}
Invoke-Package current Verify
# Wrong-version verification is read-only.
try{
    Invoke-Package previous Verify
    throw 'Wrong version accepted'
}catch{
    if($_.Exception.Message -ne 'Unexpected file: SWPlateAssistant.dll'){throw}
    'PASS wrong version rejected'
}
$files=@(Get-ChildItem -LiteralPath $fixture -File -Recurse -Force)
if(($files.Extension | Sort-Object) -join ',' -ne '.pdf,.pdf,.SLDDRW,.SLDDRW,.SLDPRT'){throw 'Unexpected fixture files'}
$before=@{}
foreach($file in $files){$before[$file.FullName]=Digest $file.FullName}
$sample="$PSScriptRoot\sample.json"
$content=[IO.File]::ReadAllText("$PSScriptRoot\current\templates.json").Replace('"default": "GB-A3"','"default": "GB-A4"')
if(($content|ConvertFrom-Json).default -ne 'GB-A4'){throw 'Missing test default'}
[IO.File]::WriteAllText($sample,$content)
$expected=Digest $sample
function Assert-Preserved {
    if((Digest $settings) -ne $expected){throw 'Test settings changed'}
    if(@(Get-ChildItem -LiteralPath $fixture -File -Recurse -Force).Count -ne 5){throw 'Fixture count changed'}
    foreach($path in $before.Keys){if((Digest $path) -ne $before[$path]){throw 'Fixture changed'}}
    'PASS profile and five files preserved'
}
[IO.File]::Move($sample,$settings)
try{
    Invoke-Package current Uninstall
    try{
        Invoke-Package previous Check
        Assert-Preserved
        Invoke-Package previous Install
        try{
            Invoke-Package previous Verify
            Assert-Preserved
        }finally{
            Invoke-Package previous Uninstall
        }
        Invoke-Package current Check
        Assert-Preserved
    }finally{
        if(!(Test-Path -LiteralPath $install)){
            Invoke-Package current Install
            Invoke-Package current Verify
            if($hadStart -and !(Test-Path -LiteralPath $startup)){
                $restored=New-Item -Path $startup
                try{$restored.SetValue('',0,[Microsoft.Win32.RegistryValueKind]::DWord)}finally{$restored.Close()}
            }
        }
    }
    if((Digest "$install\SWPlateAssistant.dll") -ne $now -or
       (Test-Path -LiteralPath $startup) -ne $hadStart){throw 'Restore incomplete'}
    if($hadStart -and (Get-Item -LiteralPath $startup).GetValue('') -ne 0){throw 'Startup flag changed'}
    Assert-Preserved
}finally{
    if((Digest $settings) -ne $expected){throw 'Changed profile left untouched'}
    [IO.File]::Move($settings,$sample)
}
Assert-Quiet
if(Test-Path -LiteralPath $settings){throw 'Test settings remain'}
"PASS restored $now after $old"
