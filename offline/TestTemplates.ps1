$ErrorActionPreference='Stop'
. "$PSScriptRoot\Templates.ps1"
$file=Join-Path $PSScriptRoot 'templates.json'
$default=Resolve-DrawingProfile $file ''
if(!$default.drawing -or !$default.format){throw 'Default profile lookup failed'}
$temp=[IO.Path]::GetTempFileName()
try {
    foreach($case in 'missing','duplicate','extension','absent','size','relative'){
        $p=[pscustomobject]@{name='test';drawing=$default.drawing;format=$default.format;widthMm=420;heightMm=297}
        $c=@{default='test';profiles=@($p)}
        switch($case){
            missing {$c.default='no-such-profile'}
            duplicate {$c.profiles+=@($p)}
            extension {$p.format='wrong.txt'}
            absent {$p.drawing=[guid]::NewGuid().ToString()+'.drwdot'}
            size {$p.widthMm=0}
            relative {$p.format='..\file.slddrt'}
        }
        $c|ConvertTo-Json|Set-Content -LiteralPath $temp -Encoding UTF8
        $rejected=$false
        try {Resolve-DrawingProfile $temp ''|Out-Null} catch {$rejected=$true}
        if(!$rejected){throw "Accepted invalid profile $case"}
        Write-Output "PASS rejected $case"
    }
} finally {Remove-Item -LiteralPath $temp}

# Exercise the read-only profile checks against temporary settings only.
# These are configuration tests, never SOLIDWORKS delivery evidence.
$originalLocal=$env:LOCALAPPDATA
$sandbox=Join-Path $env:TEMP ([Guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $sandbox -ErrorAction Stop
try {
    $env:LOCALAPPDATA=$sandbox
    $dir=Join-Path $sandbox 'SWPlateAssistant'
    $null=New-Item -ItemType Directory -Path $dir
    $cfg=Join-Path $dir 'profiles.json'
    $base=Get-H13TemplateIdentity $file ''
    if($base.source -cne 'factory' -or $base.config -ne (Get-FileHash $file).Hash){throw 'Missing factory evidence'}
    function Assert-RejectedSelection([string]$Pin,[string]$Reason) {
        try {Get-H13TemplateIdentity $file $Pin | Out-Null}
        catch {if($_.Exception.Message -ne $Reason){throw};return}
        throw "Expected rejection: $Reason"
    }
    function Write-ProfilePin {
        @{default='saved';profiles=@($profile)}|ConvertTo-Json -Depth 4|Set-Content -LiteralPath $cfg -Encoding UTF8
        (Get-FileHash -LiteralPath $cfg).Hash
    }
    $profile=@{name='saved';drawing=$default.drawing;format=$default.format;widthMm=420;heightMm=297;
        fourCorners=$true;formatSha256=$base.format}
    $pin=Write-ProfilePin
    $selection=Get-H13TemplateIdentity $file $pin
    if($selection.source -cne 'configured' -or $selection.config -ne $pin -or
        $selection.format -ne $base.format -or $selection.drawing -ne $base.drawing){throw 'Selection mismatch'}
    Assert-RejectedSelection '' 'Profile not pinned'
    Assert-RejectedSelection ('F'*64) 'Profile pin mismatch'
    $null=New-Item -Path "$cfg.lock" -ItemType File
    Assert-RejectedSelection $pin 'Profile editor lock present'
    Remove-Item -LiteralPath "$cfg.lock"
    if((Get-FileHash $cfg).Hash -ne $pin){throw 'Profile rewritten'}
    $profile.formatSha256='0'*64
    Assert-RejectedSelection (Write-ProfilePin) 'Active format or profile changed'
    $profile.fourCorners=$false
    Assert-RejectedSelection (Write-ProfilePin) 'Require locked four-corner profile'
    $profile.fourCorners=$true
    $profile.heightMm=210
    Assert-RejectedSelection (Write-ProfilePin) 'Expected H13 A3 landscape'
    Move-Item -LiteralPath $cfg -Destination "$cfg.bak"
    Assert-RejectedSelection '' 'Profile not pinned'
    'PASS pinned profile identity and fallback rejection'
} finally {
    $env:LOCALAPPDATA=$originalLocal
    Remove-Item -LiteralPath $sandbox -Force -Recurse
}
