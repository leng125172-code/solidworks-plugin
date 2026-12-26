# Dedicated offline VM only. Exercise the extracted archive beside this test.
param([Parameter(Mandatory=$true)][string]$Folder)
$ErrorActionPreference='Stop'
$setup=(Resolve-Path -LiteralPath (Join-Path $Folder 'Setup.ps1')).Path
function Invoke-Setup([string]$Action) {
    $result=@(& $setup $Action)
    if($result -notcontains "PASS $Action"){throw "No receipt: $Action"}
    "PASS $Action"
}
Invoke-Setup Check
$installed=$false
try {
    Invoke-Setup Install
    $installed=$true
    Invoke-Setup Verify
    try{
        Invoke-Setup Install
        throw 'Unexpected second installation'
    }catch{
        if($_.Exception.Message -ne 'Existing installation or registration. No overwrite.'){throw}
        'PASS prevented overwrite'
    }
    Invoke-Setup Verify
}finally{
    if($installed){Invoke-Setup Uninstall}
}
Invoke-Setup Check
