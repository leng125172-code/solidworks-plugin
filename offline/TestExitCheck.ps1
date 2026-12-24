$ErrorActionPreference='Stop'
. "$PSScriptRoot\ExitCheck.ps1"
foreach($code in 0,7){
    $p=[Diagnostics.Process]::Start($env:ComSpec, "/d /c exit $code")
    try{
        $result=Get-ExitEvidence $p 5000
        if(!$result.closed -or $result.exitCode -ne $code -or $result.exitOk -ne ($code -eq 0)){throw 'Exit guard mismatch'}
        $result | ConvertTo-Json -Compress
    } finally {$p.Dispose()}
}
