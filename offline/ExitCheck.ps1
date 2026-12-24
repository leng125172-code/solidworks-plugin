function Get-ExitEvidence([System.Diagnostics.Process]$Process,[int]$TimeoutMs=30000) {
    $closed=$Process.WaitForExit($TimeoutMs)
    $code=$null
    if($closed){$code=$Process.ExitCode}
    [pscustomobject]@{closed=$closed;exitCode=$code;exitOk=($closed -and $null -ne $code -and $code -eq 0)}
}
