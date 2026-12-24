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
    'PASS run identity, scheduler states, incomplete reports and byte preservation'
} finally {
    Pop-Location
    Remove-Item -LiteralPath $root -Recurse -Force
}
