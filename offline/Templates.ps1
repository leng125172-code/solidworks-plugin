function Resolve-DrawingProfile([string]$File,[string]$Name) {
    $config=Get-Content -LiteralPath $File -Raw -Encoding UTF8 | ConvertFrom-Json
    if(!$Name){$Name=$config.default}
    $profiles=@($config.profiles|Where-Object name -eq $Name)
    if($profiles.Count -ne 1){throw 'Missing or duplicate drawing profile'}
    $item=$profiles[0]
    $root=Join-Path $env:PROGRAMDATA 'SOLIDWORKS\SOLIDWORKS 2021'
    $paths=@{}
    foreach($field in 'drawing','format'){
        $value=$item.$field
        if($field -eq 'drawing'){$ext='.drwdot';$dirs=@('templates')}
        else{$ext='.slddrt';$dirs=@('lang\chinese-simplified\sheetformat','lang\english\sheetformat')}
        if([IO.Path]::GetExtension($value) -ne $ext){throw "Invalid $field extension"}
        $candidates=if($value -match '^[a-zA-Z]:[\\/]'){@($value)}
        elseif([IO.Path]::GetFileName($value) -eq $value){$dirs|ForEach-Object {Join-Path (Join-Path $root $_) $value}}
        else{throw "Expected local path or template filename"}
        $paths[$field]=$candidates|Where-Object {Test-Path -LiteralPath $_ -PathType Leaf}|Select-Object -First 1
        if(!$paths[$field]){throw "Missing $field file"}
    }
    if($item.widthMm -le 0 -or $item.heightMm -le 0){throw 'Invalid paper size'}
    [pscustomobject]@{drawing=$paths.drawing;format=$paths.format;widthMm=$item.widthMm;heightMm=$item.heightMm}
}

# Read only the settings selected by the installed add-in. No substitutions,
# writes or backup recovery. Personal profiles require an explicit local pin.
function Get-H13TemplateIdentity([string]$Seed,[string]$Expected) {
    $dir=Join-Path $env:LOCALAPPDATA 'SWPlateAssistant'
    $file=Join-Path $dir 'profiles.json'
    if((Test-Path -LiteralPath $dir) -and
        ((Get-Item -Force -LiteralPath $dir).Attributes -band [IO.FileAttributes]::ReparsePoint)){
        throw 'Redirected profile directory'
    }
    if(Test-Path -LiteralPath "$file.lock"){throw 'Profile editor lock present'}
    if($Expected){
        if($Expected -notmatch '^[0-9a-f]{64}$' -or
            ((Get-Item -LiteralPath $file -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            (Get-FileHash -LiteralPath $file).Hash -ne $Expected){throw 'Profile pin mismatch'}
        $config=Get-Content -LiteralPath $file -Raw -Encoding UTF8 | ConvertFrom-Json
        $item=@($config.profiles | Where-Object name -ceq $config.default)
        if($item.Count -ne 1 -or $item[0].fourCorners -isnot [bool] -or !$item[0].fourCorners -or
           $item[0].formatSha256 -notmatch '^[A-Fa-f0-9]{64}$'){throw 'Require locked four-corner profile'}
        $source='configured'
    }else{
        if((Test-Path -LiteralPath $file) -or (Test-Path -LiteralPath "$file.bak")){throw 'Profile not pinned'}
        $file=$Seed
        $source='factory'
    }
    $selection=Resolve-DrawingProfile $file ''
    if($selection.widthMm -ne 420 -or $selection.heightMm -ne 297){throw 'Expected H13 A3 landscape'}
    $hashes=@{}
    foreach($key in 'drawing','format'){
        $f=Get-Item -LiteralPath $selection.$key -Force
        if($f.Length -le 0 -or ($f.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Invalid template file'}
        $hashes[$key]=(Get-FileHash -LiteralPath $f.FullName).Hash
    }
    $digest=(Get-FileHash -LiteralPath $file).Hash
    if($Expected -and ($digest -ne $Expected -or $hashes.format -ne $item[0].formatSha256)){
        throw 'Active format or profile changed'
    }
    [pscustomobject]@{source=$source;config=$digest;drawing=$hashes.drawing;format=$hashes.format}
}
