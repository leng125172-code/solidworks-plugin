# Test locally installed definition patterns without COM, registration, or CAD startup.
param([switch]$Engineer)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$binary=if($Engineer){'bin\Engineer\net48\SWPlateAssistant.dll'}else{'bin\Release\net48\SWOfflineProbe.dll'}
$asm=[Reflection.Assembly]::LoadFrom((Resolve-Path $binary).Path)
$flags=[Reflection.BindingFlags]'NonPublic,Static'
$instance=[Reflection.BindingFlags]'NonPublic,Instance'
$props=@{}
Get-Content -Encoding UTF8 -LiteralPath H13.properties | ForEach-Object {
    $k,$v=$_ -split '=',2
    $props.Add($k,$v)
}
$reader=[Func[string,string]]{param($name) $props[$name]}
$records=$asm.GetType('SWOffline.Layout.HoleSchedule',$true).GetMethod('Read',$flags).Invoke($null,@($reader,'Plate',12))
$geom=$asm.GetType('SWOffline.Layout.BoreGeometry',$true)
$spec=$asm.GetType('SWOffline.Layout.BoreGeometry+Spec',$true)
$kind=$asm.GetType('SWOffline.Layout.BoreGeometry+Kind',$true)
$side=$asm.GetType('SWOffline.Layout.BoreGeometry+Side',$true)
$ctor=$spec.GetConstructors($instance)
$base=$ctor | Where-Object {$_.GetParameters().Count -eq 6}
$bind=$ctor | Where-Object {$_.GetParameters()[0].ParameterType -eq $spec}
$match=$geom.GetMethod('LabelMatches',$flags)
$format=Join-Path $env:ProgramW6432 'SOLIDWORKS Corp\SOLIDWORKS\lang\chinese-simplified\calloutformat.txt'
$lines=Get-Content -LiteralPath $format
$seen=@{}
$plainRejected=0
function Check-Plain($index,$type,$face,[double]$pilot,[double]$outer,[double]$depth,$text,$above,$below,$variables) {
    $shape=$base.Invoke(@([Enum]::Parse($kind,$type),[Enum]::Parse($side,$face),$pilot,$outer,$depth,0.0))
    $s=$bind.Invoke(@($shape,$records[$index-1]))
    if(!$match.Invoke($null,@($s,1,$text,$above,$below))){throw "H$index mismatch $group"}
    foreach($key in $variables.Keys){
        $a=$above.Replace($key,$variables[$key])
        $b=$below.Replace($key,$variables[$key])
        if($match.Invoke($null,@($s,1,$text,$a,$b))){throw "H$index accepted unlinked $key in $group"}
        $script:plainRejected++
    }
    $seen.Add("$group-H$index",$true)
}
for($i=0;$i -lt $lines.Length;$i++){
    $line=$lines[$i].Trim()
    if($line -match '^\['){$group=$line}
    if($group -notin '[GB]','[ISO]'){continue}
    if($line.StartsWith('HOLE-THRU=')){
        $upper,$lower=($line -split '=',2)[1] -split ';',2
        Check-Plain 1 Through Both 8 0 0 '<MOD-DIAM>8贯穿' $upper $lower @{'<hw-diam>'='8';'<hw-thru>'='贯穿'}
        continue
    }
    if($line.StartsWith('COUNTERBORE-THRU=') -or $line.StartsWith('COUNTERSINK-THRU=')){
        $upper=($line -split '=',2)[1]
        if(!$upper.EndsWith(';\')){throw 'Expected two linked mouth rows'}
        $upper=$upper.Substring(0,$upper.Length-2)
        $lower=$lines[$i+1].Trim()
        $vars=@{'<hw-thruholedia>'='7';'<hw-thru>'='贯穿'}
        if($line.StartsWith('COUNTERBORE-')){
            $vars['<hw-cbdia>']='13'
            $vars['<hw-cbdepth>']='5'
            $mouth='<HOLE-SPOT><MOD-DIAM>13<HOLE-DEPTH>5'
            Check-Plain 4 Counterbore Front 7 13 5 ('<MOD-DIAM>7贯穿'+$mouth) $upper $lower $vars
            Check-Plain 5 Counterbore Rear 7 13 5 ('<MOD-DIAM>7贯穿反面'+$mouth) $upper $lower $vars
        }else{
            $vars['<hw-csdia>']='14'
            $vars['<hw-csang>']='90°'
            Check-Plain 6 Countersink Front 7 14 3.5 '<MOD-DIAM>7贯穿<HOLE-SINK><MOD-DIAM>14X90°' $upper $lower $vars
        }
        continue
    }
    if($line.StartsWith('HOLE-BLIND=')){
        $upper,$lower=($line -split '=',2)[1] -split ';',2
        Check-Plain 2 Blind Front 10 0 12 '<MOD-DIAM>10<HOLE-DEPTH>12' $upper $lower @{'<hw-diam>'='10';'<hw-depth>'='12'}
        $shape=$base.Invoke(@([Enum]::Parse($kind,'Blind'),[Enum]::Parse($side,'Front'),8.0,0.0,12.0,2.403442))
        $s=$bind.Invoke(@($shape,$records[2]))
        $upper,$lower=($line -split '=',2)[1] -split ';',2
        $lower+=' 钻尖118°'
        $text='<MOD-DIAM>8<HOLE-DEPTH>12钻尖118°'
        if(!$match.Invoke($null,@($s,1,$text,$upper,$lower))){throw "Drill mismatch $group"}
        foreach($key in '<hw-diam>','<hw-depth>'){
            $number=if($key -eq '<hw-diam>'){'8'}else{'12'}
            if($match.Invoke($null,@($s,1,$text,$upper.Replace($key,$number),$lower.Replace($key,$number)))){
                throw "Unlinked drill accepted $group $key"
            }
        }
        $seen.Add("$group-drill",$true)
        continue
    }
    if($line.StartsWith('DOWEL-NOMINAL-THRU=')){
        $shape=$base.Invoke(@([Enum]::Parse($kind,'Through'),[Enum]::Parse($side,'Both'),8.0,0.0,0.0,0.0))
        $s=$bind.Invoke(@($shape,$records[8]))
        $upper,$lower=($line -split '=',2)[1] -split ';',2
        $lower+=' 销孔配合H7'
        $text='<MOD-DIAM>8贯穿销孔配合H7'
        if(!$match.Invoke($null,@($s,1,$text,$upper,$lower))){throw "Pin mismatch $group"}
        if($match.Invoke($null,@($s,1,$text,$upper,$lower.Replace('<hw-diam>','8')))){throw 'Fixed pin diameter accepted'}
        $seen.Add("$group-pin",$true)
        continue
    }
    if($line -notmatch '^(TAP-THRU\(tt\)|TAP-BLIND)='){continue}
    $blind=$line.StartsWith('TAP-BLIND=')
    $upper=($line -split '=',2)[1]
    if(!$upper.EndsWith(';\')){throw 'Expected two native rows'}
    $upper=$upper.Substring(0,$upper.Length-2)
    $lower=$lines[$i+1].Trim()
    if($blind){
        $shape=$base.Invoke(@([Enum]::Parse($kind,'Blind'),[Enum]::Parse($side,'Front'),8.5,0.0,16.0,2.553658))
        $s=$bind.Invoke(@($shape,$records[10]))
        $tap='M10X1.5-6H<HOLE-DEPTH>12'
        $pilot='<MOD-DIAM>8.5<HOLE-DEPTH>16'
        $suffix='钻尖118°'
    }else{
        $shape=$base.Invoke(@([Enum]::Parse($kind,'Through'),[Enum]::Parse($side,'Both'),8.5,0.0,0.0,0.0))
        $s=$bind.Invoke(@($shape,$records[9]))
        $tap='M10X1.5-6H贯穿'
        $pilot='<MOD-DIAM>8.5贯穿'
        $suffix=''
    }
    $text=if($group -eq '[GB]'){$tap+$pilot+$suffix}else{$pilot+$tap+$suffix}
    $lower+=$suffix
    if(!$match.Invoke($null,@($s,1,$text,$upper,$lower))){throw "Template mismatch $group blind=$blind"}
    $variable='<hw-threaddesc>'
    if($match.Invoke($null,@($s,1,$text,$upper.Replace($variable,'M10X1.5'),$lower.Replace($variable,'M10X1.5')))){
        throw 'Fixed thread descriptor accepted'
    }
    $seen.Add("$group-$blind",$true)
}
if($seen.Count -ne 18 -or $plainRejected -ne 32){throw 'Missing GB/ISO definition'}
Write-Output "PASS: 18 installed GB/ISO hole cases and 42 fixed-text rejections, engineer=$Engineer"
$sites=$asm.GetType('SWOffline.Layout.WizardTap',$true).GetMethod('CheckSites',$flags)
function Test-Sites([string[]]$found,[string]$missing) {
    $values=New-Object 'object[]' 2
    $values[0]=$records
    $values[1]=$found
    try { $sites.Invoke($null,$values) }
    catch {
        if(!$missing -or !$_.Exception.GetBaseException().Message.StartsWith("H43 $missing X=")){throw}
        return
    }
    if($missing){throw "Missing tap accepted: $missing"}
}
Test-Sites @('H11','H10') ''
Test-Sites @('H10','H10') 'H11'
Test-Sites @('H11','H09') 'H10'
Test-Sites @() 'H10'
Write-Output "PASS: H13 two tap sites and three missing-site controls, engineer=$Engineer"
