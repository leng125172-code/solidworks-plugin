# Windows PowerShell 5.1, x64. Only the dedicated product directories and keys.
[CmdletBinding()]
param([Parameter(Mandatory=$true)][ValidateSet('Check','Install','Verify','Uninstall')][string]$Action)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
if(![Environment]::Is64BitProcess -or $PSVersionTable.PSEdition -ne 'Desktop'){throw 'Use Windows PowerShell x64'}
$admin=[Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if(!$admin.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){throw 'Administrator required'}
$root=Join-Path $env:ProgramW6432 'SWPlateAssistant'
$api=Join-Path $env:ProgramW6432 'SOLIDWORKS Corp\SOLIDWORKS\api\redist'
$regasm=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\RegAsm.exe'
$id='{25C8141D-AD69-41CC-B29D-480806C6CB36}'
$cls="HKLM:\SOFTWARE\Classes\CLSID\$id"
$prog='HKLM:\SOFTWARE\Classes\SWPlateAssistant.AddIn'
$key="HKLM:\SOFTWARE\SolidWorks\Addins\$id"
$start="HKCU:\Software\SolidWorks\AddInsStartup\$id"
$dll=Join-Path $root 'SWPlateAssistant.dll'
$hashes=@{
    'SWPlateAssistant.dll'='@DLL_HASH@'
    'templates.json'='@SEED_HASH@'
    'SolidWorks.Interop.swconst.dll'='5687EED5CFC46CCC020AE5FE04AC2B2F941875615978377CDE4419723FA9C63D'
    'SolidWorks.Interop.swpublished.dll'='7B0FED3D65864453BD8825A6A94907D632DEA360DD7D50A857AC79F8A1405B4A'
    'SolidWorks.Interop.sldworks.dll'='12814079734B14B08F61D7C6F1ECAA63A58E559D4C84FC8E32789B6AB4EFCBF5'
}
function Assert-PlainItem([string]$Path) {
    if((Get-Item -LiteralPath $Path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Linked file or directory refused'}
}
function Assert-Payload([string]$Path,[string]$Name) {
    Assert-PlainItem $Path
    if((Get-FileHash -LiteralPath $Path).Hash -ne $hashes[$Name]){throw "Unexpected file: $Name"}
}
function Assert-Idle {
    if(Get-Process SLDWORKS,sldProcMon -ErrorAction SilentlyContinue){throw 'Close SOLIDWORKS before setup'}
}
function Assert-Registration {
    $server=Get-Item -LiteralPath "$cls\InprocServer32"
    if($server.GetValue('Class') -ne 'SWOffline.Probe' -or
       ([uri]$server.GetValue('CodeBase')).LocalPath -ne $dll -or
       (Get-Item "$prog\CLSID").GetValue('') -ne $id){throw 'Unexpected COM registration'}
}
function Assert-Installed {
    Assert-PlainItem $root
    foreach($name in $hashes.Keys){Assert-Payload (Join-Path $root $name) $name}
    Assert-Registration
    $add=Get-Item -LiteralPath $key
    if($add.GetValue('Title') -ne 'SWPlateAssistant' -or $add.GetValue('Build') -ne $hashes['SWPlateAssistant.dll']){
        throw 'Unexpected add-in registration'
    }
}
function Remove-Registration {
    Assert-Registration
    & $regasm $dll /unregister /silent
    if($LASTEXITCODE -or (Test-Path $cls) -or (Test-Path $prog)){throw 'COM removal incomplete'}
}
function Remove-ProductFiles {
    foreach($name in $hashes.Keys){
        $path=Join-Path $root $name
        if(Test-Path -LiteralPath $path){
            Assert-Payload $path $name
            Remove-Item -LiteralPath $path
        }
    }
    if(!@(Get-ChildItem -LiteralPath $root -Force).Count){[IO.Directory]::Delete($root)}
}
Assert-Idle
if($Action -in 'Verify','Uninstall'){
    Assert-Installed
    if($Action -eq 'Verify'){'PASS Verify';return}
    if((Get-Item $key).SubKeyCount){throw 'Unexpected add-in subkeys'}
    if((Test-Path $start) -and (Get-Item $start).SubKeyCount){throw 'Unexpected startup subkeys'}
    Remove-Registration
    Remove-Item -LiteralPath $key
    if(Test-Path $start){Remove-Item -LiteralPath $start}
    Remove-ProductFiles
    foreach($entry in @($key,$start,$prog,$cls,$dll)){if(Test-Path $entry){throw 'Removal incomplete'}}
    'PASS Uninstall'
    return
}
foreach($entry in @($root,$key,$start,$prog,$cls)){
    if(Test-Path -LiteralPath $entry){throw 'Existing installation or registration. No overwrite.'}
}
$sources=@{}
foreach($name in $hashes.Keys){
    $base=if($name.StartsWith('SolidWorks.Interop.')){$api}else{$PSScriptRoot}
    $sources[$name]=Join-Path $base $name
    Assert-Payload $sources[$name] $name
}
if(!(Test-Path -LiteralPath $regasm)){throw 'Missing .NET Framework registration tool'}
if($Action -eq 'Check'){'PASS Check';return}
$createdKey=$false
New-Item -ItemType Directory -Path $root | Out-Null
try{
    foreach($name in $hashes.Keys){
        $path=Join-Path $root $name
        [IO.File]::Copy($sources[$name],$path,$false)
        Assert-Payload $path $name
    }
    Assert-Idle
    & $regasm $dll /codebase /silent
    if($LASTEXITCODE){throw 'Registration failed'}
    Assert-Registration
    $add=New-Item -Path $key
    $createdKey=$true
    try{
        $add.SetValue('',0,[Microsoft.Win32.RegistryValueKind]::DWord)
        $add.SetValue('Title','SWPlateAssistant')
        $add.SetValue('Description','Plate drawing and dimension review')
        $add.SetValue('Build',$hashes['SWPlateAssistant.dll'])
    }finally{$add.Close()}
    Assert-Installed
    'PASS Install'
}catch{
    Assert-Idle
    if($createdKey){Remove-Item -LiteralPath $key}
    if(Test-Path $cls){Remove-Registration}
    Remove-ProductFiles
    throw
}
