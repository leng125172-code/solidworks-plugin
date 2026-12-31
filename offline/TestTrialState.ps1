$ErrorActionPreference='Stop'
. "$PSScriptRoot\TrialState.ps1"
# All input is synthetic. No scheduler, registration or CAD access.
function Get-ScheduledTask {param($TaskName,$ErrorAction) [pscustomobject]@{State=$script:state}}
$root=Join-Path $env:TEMP ([guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root | Out-Null
Push-Location $root
try {
    $runId=[guid]::NewGuid().ToString('N')
    function Write-TestPhase($phase) {
        @{runId=$runId;phase=$phase;status='passed'}|ConvertTo-Json|Set-Content result.json
    }
    function Expect-Rejection($id) {
        try {$null=Wait-TrialReady 'mock' $id 0} catch {return}
        throw 'Unexpected success'
    }
    $script:state='Ready'
    Expect-Rejection $runId
    Write-TestPhase 'drawing'
    Expect-Rejection $runId
    Write-TestPhase 'done'
    Expect-Rejection ([guid]::NewGuid().ToString('N'))
    foreach($stateName in 'Queued','Running','Disabled'){
        $script:state=$stateName
        Expect-Rejection $runId
    }
    $script:state='Ready'
    if((Wait-TrialReady 'mock' $runId 0).runId -ne $runId){throw 'Wrong run'}
    $before=(Get-FileHash result.json).Hash
    Save-PreviousTrial
    if((Test-Path result.json) -or (Get-FileHash history\*.json).Hash -ne $before){throw 'Report changed'}
    Set-Content result.json 'incomplete'
    Save-PreviousTrial
    if(@(Get-ChildItem history).Count -ne 2){throw 'Archive overwritten'}
    Publish-TrialState '{"phase":"attach"}'
    Publish-TrialState '{"phase":"register"}'
    if((Get-Content result.json -Raw|ConvertFrom-Json).phase -ne 'register'){throw 'Replacement failed'}
    $reader=[IO.File]::OpenRead((Join-Path $PWD.Path 'result.json'))
    try{
        $rejected=$false
        try{Publish-TrialState '{"phase":"load"}'}catch{$rejected=$true}
        if(!$rejected){throw 'Expected reader lock'}
    }finally{$reader.Dispose()}
    if((Get-Content result.json -Raw|ConvertFrom-Json).phase -ne 'register' -or
       @(Get-ChildItem *.tmp).Count){throw 'Lost last report or leaked temp'}
    # Release a real Windows reader during the same publication, only after
    # two failed replacements. Avoid timing assumptions on a loaded VM.
    & {
        $lock=[IO.File]::OpenRead((Join-Path $PWD.Path 'result.json'))
        $attempts=[Collections.Generic.List[int]]::new()
        function Start-Sleep([int]$Milliseconds) {
            if($Milliseconds -ne 50){throw 'Unexpected retry interval'}
            $attempts.Add($Milliseconds)
            if($attempts.Count -eq 2){$lock.Dispose()}
            Microsoft.PowerShell.Utility\Start-Sleep -Milliseconds $Milliseconds
        }
        try{Publish-TrialState '{"phase":"load"}'}finally{$lock.Dispose()}
        if($attempts.Count -lt 2 -or @(Get-ChildItem -Filter '*.tmp*').Count){
            throw 'Replacement skipped retry or leaked temporary files'
        }
    }
    if((Get-Content result.json -Raw|ConvertFrom-Json).phase -ne 'load'){throw 'Recovery failed'}
    $leaf='demo-Plate-'+[char]0x590d+[char]0x6838
    Publish-TrialState (@{leaf=$leaf}|ConvertTo-Json)
    $saved=Get-Content result.json -Raw
    $wire=ConvertTo-TrialWireJson ($saved|ConvertFrom-Json|ConvertTo-Json)
    if($saved -notmatch '\\u590d\\u6838' -or $wire -match '[^\x00-\x7F]' -or
        ($wire|ConvertFrom-Json).leaf -cne $leaf){throw 'Unicode receipt lost'}
    'PASS run identity, scheduler states, incomplete reports and byte preservation'
} finally {
    Pop-Location
    Remove-Item -LiteralPath $root -Recurse -Force
}
