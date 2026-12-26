# Build only. Never register an add-in or start CAD in this step.
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
if(Get-Process SLDWORKS,sldProcMon -ErrorAction SilentlyContinue){throw 'CAD is busy'}
# Share the pinned offline reference checks and verify the test build still works.
. "$PSScriptRoot\build.ps1"
dotnet build Probe.csproj --no-restore -c Release -t:Rebuild -p:EngineerBuild=true -warnaserror
if($LASTEXITCODE){throw 'Engineer build failed'}
$file=(Resolve-Path 'bin\Engineer\net48\SWPlateAssistant.dll').Path
$product=[Reflection.Assembly]::LoadFrom($file)
$entry=$product.GetType('SWOffline.Probe',$true)
if($product.GetName().Name -ne 'SWPlateAssistant' -or
   $product.GetName().ProcessorArchitecture -ne 'Amd64' -or
   $entry.GUID.ToString('B') -ne '{25C8141D-AD69-41CC-B29D-480806C6CB36}' -or
   [Runtime.InteropServices.Marshal]::GenerateProgIdForType($entry) -ne 'SWPlateAssistant.AddIn' -or
   $entry.GetInterfaces().FullName -notcontains 'SolidWorks.Interop.swpublished.ISwAddin'){
    throw 'Engineer COM identity mismatch'
}
if($product.GetTypes().Name -match 'Trial$|^CadSession$' -or
   $product.GetReferencedAssemblies().Name -contains 'SWOfflineProbe' -or
   $entry.GetMethods([Reflection.BindingFlags]'Static,NonPublic').Name -match '^(Mark|TestState)$'){
    throw 'Test code present'
}
foreach($method in 'ReviewSheet','ConfigureProfiles','DraftCommand','ConnectToSW','DisconnectFromSW'){
    if(!$entry.GetMethod($method)){throw "Missing callback $method"}
}
[void][Activator]::CreateInstance($entry)
# Check paths without opening, reading or writing any user configuration.
$env:SWPLATE_TEST_PROFILE=[Guid]::NewGuid().ToString('N')
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$seed=$entry.GetMethod('TemplateSeed',$flags).Invoke($null,$null)
$settings=$entry.GetMethod('ProfilePath',$flags).Invoke($null,$null)
if($seed -ne (Join-Path (Split-Path $file) 'templates.json') -or
   $settings -ne (Join-Path $env:LOCALAPPDATA 'SWPlateAssistant\profiles.json')){
    throw 'Template isolation failed'
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'engineer-defaults.json') -Destination $seed -Force
'PASS engineer '+(Get-FileHash -LiteralPath $file).Hash
