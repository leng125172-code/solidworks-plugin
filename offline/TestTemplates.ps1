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
