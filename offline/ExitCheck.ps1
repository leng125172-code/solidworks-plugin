function Get-ExitEvidence([System.Diagnostics.Process]$Process,[int]$TimeoutMs=30000) {
    $closed=$Process.WaitForExit($TimeoutMs)
    $code=$null
    if($closed){$code=$Process.ExitCode}
    $result=[ordered]@{closed=$closed;exitCode=$code;exitOk=($closed -and $null -ne $code -and $code -eq 0)}
    if(!$closed){
        # HasExited alone is not sufficient. Keep a timeout failed even if
        # the process disappears while collecting the diagnostic snapshot.
        $result.timeoutMs=$TimeoutMs
        try {
            $Process.Refresh()
            $threads=@($Process.Threads)
            $result.threadCount=$threads.Count
            if($threads.Count -eq 1){
                $result.threadState=$threads[0].ThreadState.ToString()
                if($result.threadState -eq 'Wait'){
                    $result.waitReason=$threads[0].WaitReason.ToString()
                }
            }
        } catch {$result.snapshotUnavailable=$true}
    }
    [pscustomobject]$result
}

# Read only application name, PID, event time, fault module and code.
# Do not read event messages, paths, report IDs or dumps.
function Get-CadFaultEvidence([int]$ProcessId,[datetimeoffset]$Since) {
    if($ProcessId -le 0){throw 'Invalid CAD process ID'}
    $filter=@{LogName='Application';Id=1000,1002;StartTime=$Since.LocalDateTime}
    try { $entries=Get-WinEvent -FilterHashtable $filter -ErrorAction Stop }
    catch {
        if($_.FullyQualifiedErrorId -like 'NoMatchingEventsFound,*'){return}
        throw
    }
    foreach($entry in $entries){
        $p=$entry.Properties
        if(!$p -or $p[0].Value -ne 'SLDWORKS.exe'){continue}
        $index=if($entry.Id -eq 1000){8}else{2}
        if($p.Count -le $index){throw 'Incomplete CAD event'}
        $raw=[string]$p[$index].Value
        if($raw -notmatch '^(?:0x)?[0-9a-f]{1,8}$' -and $raw -notmatch '^[0-9]{9,10}$'){throw 'Unknown CAD event PID'}
        # Legacy Win10 application events can store a bare hexadecimal string.
        # If all digits are ambiguous, fail closed on either matching PID.
        $match=($raw -match '^[0-9]+$' -and [uint32]$raw -eq $ProcessId)
        if(!$match -and $p[$index].Value -is [string] -and $raw -match '^(?:0x)?[0-9a-f]{1,8}$'){
            $match=[Convert]::ToUInt32(($raw -replace '^0x',''),16) -eq $ProcessId
        }
        if(!$match){continue}
        $fault=[ordered]@{event=$entry.Id;time=$entry.TimeCreated.ToString('s');process=$ProcessId}
        if($entry.Id -eq 1000){
            $fault.module=[IO.Path]::GetFileName([string]$p[3].Value)
            $fault.code=[string]$p[6].Value
        }
        [pscustomobject]$fault
    }
}

# Read only IDs. An inaccessible process inventory must not look like an empty one.
function Get-SwMonitorIds {
    Get-CimInstance -ClassName Win32_Process -Filter "Name='sldProcMon.exe'" -Property ProcessId -ErrorAction Stop |
        ForEach-Object { [int]$_.ProcessId }
}

# The startup average cannot describe a busy loop triggered by WM_CLOSE.
# Sample only the previously identified monitor. Do not wait for it or hold
# a process handle across the exit request.
function Get-MonitorExitSample($Identity) {
    if(!$Identity){return}
    $monitor=$null
    try {
        $monitor=Get-Process -Id $Identity.pid -ErrorAction Stop
        if($monitor.ProcessName -ne 'sldProcMon' -or $monitor.StartTime.ToString('o') -ne $Identity.started){return}
        [pscustomobject]@{pid=$monitor.Id;started=$Identity.started;cpu=$monitor.TotalProcessorTime.TotalSeconds;
            tick=[Diagnostics.Stopwatch]::GetTimestamp()}
    }catch{return}finally{if($monitor){$monitor.Dispose()}}
}

function Measure-MonitorExit($Before,$After) {
    if(!$Before -or !$After -or $Before.pid -ne $After.pid -or $Before.started -ne $After.started -or
       $After.tick -le $Before.tick -or $After.cpu -lt $Before.cpu){return}
    $seconds=($After.tick-$Before.tick)/[double][Diagnostics.Stopwatch]::Frequency
    $cpu=$After.cpu-$Before.cpu
    [pscustomobject]@{pid=$Before.pid;seconds=$seconds;cpuSeconds=$cpu;corePercent=[Math]::Round(100*$cpu/$seconds,3)}
}
