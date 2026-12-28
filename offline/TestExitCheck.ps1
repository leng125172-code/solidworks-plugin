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

$self=Get-Process -Id $PID
try {
    $timeout=Get-ExitEvidence $self 1
    if($timeout.closed -or $timeout.exitOk -or $null -ne $timeout.exitCode -or
       $timeout.timeoutMs -ne 1 -or $timeout.threadCount -lt 1){throw 'Invalid timeout evidence'}
    'PASS timeout retains failure and thread count'
} finally {$self.Dispose()}

# Simulate event log responses. No CAD process is started.
function Get-WinEvent {
    param($FilterHashtable,$ErrorAction)
    if($script:denyRead){throw 'Simulated read failure'}
    foreach($item in @(
        @{event=1000;app='SLDWORKS.exe';proc=42},
        @{event=1000;app='another.exe';proc=53},
        @{event=1000;app='SLDWORKS.exe';proc=53},
        @{event=1002;app='SLDWORKS.exe';proc='0x35'},
        @{event=1000;app='SLDWORKS.exe';proc='17b8'},
        @{event=1000;app='SLDWORKS.exe';proc='1200'}
    )){
        $values=@($item.app,0,$item.proc,'sample.dll',0,0,'c0000374',0,$item.proc)
        [pscustomobject]@{Id=$item.event;TimeCreated=Get-Date;Properties=@($values|ForEach-Object {[pscustomobject]@{Value=$_}})}
    }
}
$since=[datetimeoffset]::Now
$events=@(Get-CadFaultEvidence 53 $since)
if($events.Count -ne 2 -or $events[0].code -ne 'c0000374' -or $events[1].event -ne 1002){throw 'Fault matching failed'}
if(@(Get-CadFaultEvidence 99 $since).Count){throw 'PID mismatch'}
foreach($proc in 6072,4608,1200){
    if(@(Get-CadFaultEvidence $proc $since).Count -ne 1){throw 'Legacy event PID missed'}
}
$script:denyRead=$true
$rejected=$false
try {Get-CadFaultEvidence 53 $since} catch {$rejected=$true}
if(!$rejected){throw 'Read failure ignored'}
'PASS fault PID, hang, unrelated process and inaccessible log'

function Get-CimInstance {
    param($ClassName,$Filter,$Property,$ErrorAction)
    if($Filter -ne "Name='sldProcMon.exe'" -or $Property -ne 'ProcessId'){throw 'Unexpected query'}
    if($script:failInventory){throw 'Unavailable'}
    foreach($item in $script:sampleIds){[pscustomobject]@{ProcessId=$item}}
}
$script:sampleIds=@()
if(@(Get-SwMonitorIds).Count -ne 0){throw 'False positive'}
$script:sampleIds=@(9,27)
if((@(Get-SwMonitorIds) -join ',') -ne '9,27'){throw 'Missing monitor'}
$script:failInventory=$true
$rejected=$false
try {Get-SwMonitorIds} catch {$rejected=$true}
if(!$rejected){throw 'Unavailable inventory accepted'}
'PASS empty, residual and unavailable performance monitor inventory'

$sample=@{pid=123;started='A';tick=10;cpu=1.25}
$later=@{pid=123;started='A';tick=(10+2*[Diagnostics.Stopwatch]::Frequency);cpu=3.25}
$observed=Measure-MonitorExit $sample $later
if($observed.corePercent -ne 100 -or $observed.cpuSeconds -ne 2 -or $observed.seconds -ne 2){throw 'Exit rate'}
foreach($key in 'started','pid','tick','cpu'){
    $bad=$later.Clone()
    $bad[$key]=0
    if($null -ne (Measure-MonitorExit $sample $bad)){throw "Bad monitor pair $key"}
}
if($null -ne (Measure-MonitorExit $sample $null)){throw 'Missing process counted as idle'}
'PASS monitor exit interval, identity, clock and unavailable sample'
& {
    $fake=[pscustomobject]@{ProcessName='sldProcMon';Id=42;StartTime=[datetime]::Now;TotalProcessorTime=[timespan]::FromSeconds(3);Disposed=$false}
    $fake | Add-Member ScriptMethod Dispose {$this.Disposed=$true}
    function Get-Process($Id){if($Id -ne 42){throw 'missing'}; $fake}
    $identities=@(@{pid=42;started=$fake.StartTime.ToString('o')})
    $actual=Get-MonitorExitSample $identities[-1]
    if(!$fake.Disposed -or $actual.cpu -ne 3 -or $actual.pid -ne 42){throw 'Close sample'}
    $fake.Disposed=$false
    $fake.StartTime=$fake.StartTime.AddSeconds(1)
    if($null -ne (Get-MonitorExitSample $actual) -or !$fake.Disposed){throw 'Reused monitor'}
}
'PASS close sampler capture and release'
