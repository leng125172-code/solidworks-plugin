# The task owns its files until the scheduler confirms a terminal state.
function Wait-TrialReady([string]$Name,[string]$RunId,[int]$TimeoutSeconds=930) {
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

# Keep both the ASCII snapshot and SSH stdout independent of Windows code pages.
function ConvertTo-TrialWireJson([string]$Json) {
    [regex]::Replace($Json,'[^\x00-\x7F]',[Text.RegularExpressions.MatchEvaluator]{
        param($m)
        '\u{0:x4}' -f [int][char]$m.Value
    })
}

# Publish a complete snapshot without deleting the last good report. A status
# reader may hold a non-delete-sharing handle briefly during registration.
function Publish-TrialState([string]$Json) {
    $dest=Join-Path $PWD.Path 'result.json'
    $tmp=Join-Path $PWD.Path (([guid]::NewGuid().ToString('N'))+'.tmp')
    try {
        [IO.File]::WriteAllText($tmp,(ConvertTo-TrialWireJson $Json),[Text.Encoding]::ASCII)
        if(![IO.File]::Exists($dest)){
            [IO.File]::Move($tmp,$dest)
            return
        }
        for($i=0;$i -lt 40;$i++){
            try{
                [IO.File]::Replace($tmp,$dest,($tmp+".bak"))
                return
            }catch{
                $cause=$_.Exception.GetBaseException()
                if($i -eq 39 -or ($cause.HResult -band 65535) -notin 5,32,33,183){throw}
                Start-Sleep -Milliseconds 50
            }
        }
    }finally{
        if([IO.File]::Exists($tmp)){[IO.File]::Delete($tmp)}
        if([IO.File]::Exists($dest) -and [IO.File]::Exists($tmp+".bak")){[IO.File]::Delete($tmp+".bak")}
    }
}
