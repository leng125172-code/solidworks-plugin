$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='1'
$env:DOTNET_NOLOGO='1'
$env:NUGET_CERT_REVOCATION_MODE='offline'
$portableSdk=Join-Path $env:LOCALAPPDATA 'SWOfflineSdk'
if(Test-Path -LiteralPath "$portableSdk\dotnet.exe" -PathType Leaf){
  $env:DOTNET_ROOT=$portableSdk
  $env:PATH="$portableSdk;$env:PATH"
}
if((Get-FileHash feed\microsoft.netframework.referenceassemblies.net48.1.0.3.nupkg).Hash -ne '8a7e348538e7eb91351696911689f49e3d4f63f8bab517432bbe159b8b1104a2'){throw 'Reference package mismatch'}
foreach($n in 'swconst','swpublished','sldworks'){
  $file="C:\Program Files\SOLIDWORKS Corp\SOLIDWORKS\api\redist\SolidWorks.Interop.$n.dll"
  if([Reflection.AssemblyName]::GetAssemblyName($file).Version.ToString() -ne '29.5.1.1'){throw "Wrong API: $n"}
}
dotnet restore Probe.csproj --configfile NuGet.Config --force
if($LASTEXITCODE){throw 'Restore failed'}
dotnet build Probe.csproj --no-restore -c Release -t:Rebuild
if($LASTEXITCODE){throw 'Build failed'}
$assembly=[Reflection.Assembly]::LoadFrom((Resolve-Path 'bin\Release\net48\SWOfflineProbe.dll').Path)
$type=$assembly.GetType('SWOffline.Probe',$true)
if($assembly.GetName().ProcessorArchitecture -ne 'Amd64' -or
   $type.GetInterfaces().FullName -notcontains 'SolidWorks.Interop.swpublished.ISwAddin' -or
   $type.GUID.ToString('B') -ne '{AE316C42-861B-409F-9284-C16D6321A673}'){throw 'Unexpected add-in metadata'}
[void][Activator]::CreateInstance($type)
'PASS: x64, ISwAddin, class ID and constructor'
