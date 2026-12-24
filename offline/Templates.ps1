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
