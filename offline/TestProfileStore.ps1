$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$asm=[Reflection.Assembly]::LoadFrom((Resolve-Path 'bin\Release\net48\SWOfflineProbe.dll').Path)
$store=$asm.GetType('SWOffline.Profiles.ProfileStore',$true)
$field=$asm.GetType('SWOffline.Profiles.Mapping',$true)
$folder=Join-Path $env:TEMP ([guid]::NewGuid().ToString('N'))
$file=Join-Path $folder 'profiles.json'
$seed=Join-Path $PSScriptRoot 'templates.json'
function Open-TemporaryStore { [Activator]::CreateInstance($store,[object[]]@([string]$file)) }
function Assert-Rejected($edit) {
    $before=[IO.File]::ReadAllBytes($file)
    $writer=Open-TemporaryStore
    $data=$writer.Load($seed)
    & $edit $data
    $failed=$false
    try {$writer.Save($data)}catch{
        if($_.Exception.GetBaseException() -isnot [IO.InvalidDataException]){throw}
        $failed=$true
    }
    if(!$failed -or [Convert]::ToBase64String($before) -ne [Convert]::ToBase64String([IO.File]::ReadAllBytes($file))){throw 'Invalid write not stopped'}
}
try {
    $writer=Open-TemporaryStore
    $data=$writer.Load($seed)
    $profile=$data.profiles[0].Copy('custom-test')
    if(!$profile.isoHiddenLines -or $profile.applyIsoToExisting){throw 'Incorrect default for view style'}
    $profile.isoHiddenLines=$false
    $profile.applyIsoToExisting=$true
    $profile.frameMm=7
    $profile.reserved[0].width=175
    if($data.profiles[0].reserved[0].width -ne 180){throw 'Zone copy shared'}
    $profile.font='Arial'
    $profile.scaleNumerator=3
    $profile.scaleDenominator=4
    $profile.textHeightMm=4.5
    $profile.clearanceMm=1.25
    $profile.decimals=3
    $mapping=[Activator]::CreateInstance($field)
    $mapping.target='Title'
    $mapping.property='Description'
    $mapping.cell=[Activator]::CreateInstance($asm.GetType('SWOffline.Layout.TitleCell',$true))
    $mapping.cell.x=361
    $mapping.cell.y=29
    $mapping.cell.width=48
    $mapping.cell.height=18
    $profile.fields.Add($mapping)
    $copied=$profile.Copy('cell-copy')
    $copied.fields[0].cell.width=12
    if($mapping.cell.width -ne 48){throw 'Shared title cell'}
    $data.profiles.Add($profile)
    $data.Default=$profile.name
    $writer.Save($data)
    $initial=[Convert]::ToBase64String([IO.File]::ReadAllBytes($file))
    $stale=Open-TemporaryStore
    $snapshot=$stale.Load($seed)
    $p=$snapshot.profiles[$snapshot.profiles.Count-1]
    if($p.isoHiddenLines -or !$p.applyIsoToExisting -or $snapshot.Default -ne 'custom-test' -or $p.fields[0].property -ne 'Description' -or
       $p.fields[0].cell.x -ne 361 -or $p.fields[0].cell.height -ne 18 -or
       $p.frameMm -ne 7 -or $p.reserved[0].width -ne 175 -or $p.font -ne 'Arial' -or $p.textHeightMm -ne 4.5 -or $p.decimals -ne 3 -or
       $p.clearanceMm -ne 1.25 -or $p.scaleNumerator -ne 3 -or $p.scaleDenominator -ne 4){ throw 'Round trip failed' }
    $profile.decimals=4
    $writer.Save($data)
    if([Convert]::ToBase64String([IO.File]::ReadAllBytes($file+'.bak')) -ne $initial){throw 'Wrong backup'}
    $failed=$false
    try {$stale.Save($snapshot)} catch {
        if($_.Exception.GetBaseException() -isnot [IO.InvalidDataException]){throw}
        $failed=$true
    }
    if(!$failed){throw 'Stale write'}
    Assert-Rejected {param($d) $d.profiles[0].scaleDenominator=0}
    Assert-Rejected {param($d) $d.profiles[0].drawing='..\bad.drwdot'}
    Assert-Rejected {param($d) $d.profiles[0].name='CUSTOM-TEST'}
    Assert-Rejected {param($d) $d.Default='absent'}
    Assert-Rejected {param($d) $d.profiles[0].clearanceMm=-1}
    Assert-Rejected {param($d) $d.profiles[$d.profiles.Count-1].fields.Add($mapping)}
    Assert-Rejected {param($d) $d.profiles[$d.profiles.Count-1].fields[0].property='Bad"Field'}
    Assert-Rejected {param($d) $d.profiles[$d.profiles.Count-1].fields[0].target="Bad`nField"}
    Assert-Rejected {param($d) $d.profiles[$d.profiles.Count-1].fields[0].cell.x=380}
    Assert-Rejected {param($d) $d.profiles[$d.profiles.Count-1].fields[0].cell.y=[double]::NaN}
    Assert-Rejected {param($d) $d.profiles[$d.profiles.Count-1].fields[0].cell.height=0}
    Assert-Rejected {param($d) $d.profiles[0].widthMm=10001}
    Assert-Rejected {param($d) $d.profiles[0].textHeightMm=0.01}
    Assert-Rejected {param($d) $d.profiles[0].frameMm=150}
    Assert-Rejected {param($d) $d.profiles[0].reserved[0].width=200}
    Assert-Rejected {param($d) $d.profiles[0].reserved[0].x=[double]::NaN}
    $mapping.cell=$null
    $writer.Save($data)
    $legacy=(Open-TemporaryStore).Load($seed)
    $legacyMapping=$legacy.profiles[$legacy.profiles.Count-1].fields[0]
    if($null -ne $legacyMapping.cell -or $legacyMapping.property -ne 'Description'){throw 'Legacy mapping changed'}
    'PASS: profile round trip, legacy mapping, backup, concurrent edit, sixteen invalid inputs'
} finally {
    if(Test-Path -LiteralPath $folder){Remove-Item -LiteralPath $folder -Force -Recurse}
}
