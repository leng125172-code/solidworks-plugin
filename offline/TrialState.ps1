# The task owns its files until the scheduler confirms a terminal state.
function Wait-TrialReady([string]$Name,[string]$RunId,[int]$TimeoutSeconds=510) {
    $clock=[Diagnostics.Stopwatch]::StartNew()
    do {
        $state=(Get-ScheduledTask -TaskName $Name -ErrorAction Stop).State
        if($state -eq 'Ready' -and (Test-Path -LiteralPath result.json)){
            $report=Get-Content -LiteralPath result.json -Raw | ConvertFrom-Json
            if($report.runId -eq $RunId){
                if($report.phase -eq 'done'){return $report}
                throw 'Desktop task stopped without a terminal report'
            }
        }
        if($clock.Elapsed.TotalSeconds -ge $TimeoutSeconds){break}
        Start-Sleep -Seconds 2
    } while($true)
    throw 'Task observation timed out. Check task state and run ID before any retry.'
}

function Save-PreviousTrial {
    if(!(Test-Path -LiteralPath result.json)){return}
    $folder=Join-Path $PWD.Path 'history'
    [void][IO.Directory]::CreateDirectory($folder)
    # Keep even interrupted or legacy reports. Never parse and rewrite old bytes.
    $dest=Join-Path $folder (([guid]::NewGuid().ToString('N'))+'.json')
    [IO.File]::Move((Join-Path $PWD.Path 'result.json'),$dest)
}
