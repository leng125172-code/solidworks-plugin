param([ValidateSet('Run','Edit','Reopen','Verify','Updated','CornerEdit','CornerUpgrade','CornerReopen','TitleEdit','TitleReopen')][string]$Stage='Run',[string]$Id,[ValidateSet('Probe','Engineer')][string]$Build='Probe')
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
if($Stage -eq 'Run'){
    $Id=[guid]::NewGuid().ToString('N')
    $dir=Join-Path $env:TEMP "SWEditor-$Id"
    [void](New-Item -ItemType Directory -Path $dir)
    try {
        foreach($step in 'Edit','Reopen','Verify','Updated','CornerEdit','CornerUpgrade','CornerReopen'){
            & "$PSHOME\powershell.exe" -NoProfile -NonInteractive -STA -ExecutionPolicy RemoteSigned -File $PSCommandPath -Stage $step -Id $Id -Build $Build
            if($LASTEXITCODE){throw "Editor stage failed: $step"}
        }
    } finally {Remove-Item -LiteralPath $dir -Recurse -Force}
    return
}
if($Id -notmatch '^[0-9a-f]{32}$'){throw 'Invalid test ID'}
$dir=Join-Path $env:TEMP "SWEditor-$Id"
$installed=$Stage -in 'TitleEdit','TitleReopen'
if($installed){
    $dir=Join-Path $PSScriptRoot "fixtures\$Id.editor"
    if($Stage -eq 'TitleEdit'){[void](New-Item -ItemType Directory -Path $dir)}
    if(!(Test-Path -LiteralPath $dir -PathType Container)){throw 'Missing editor directory'}
}
$corners=$Stage -in 'CornerEdit','CornerUpgrade','CornerReopen'
$file=Join-Path $dir 'profiles.json'
if($corners){$file=Join-Path $dir 'corners.json'}
$seed=Join-Path $PSScriptRoot 'templates.json'
Add-Type -AssemblyName System.Windows.Forms
$assembly='bin\Release\net48\SWOfflineProbe.dll'
if($Build -eq 'Engineer'){$assembly='bin\Engineer\net48\SWPlateAssistant.dll'}
if($installed){
    $assembly=Join-Path $env:ProgramW6432 'SWPlateAssistant\SWPlateAssistant.dll'
    $seed=Join-Path $env:ProgramW6432 'SWPlateAssistant\templates.json'
    if((Get-FileHash $assembly).Hash -ne (Get-FileHash 'bin\Engineer\net48\SWPlateAssistant.dll').Hash -or
       (Get-FileHash $seed).Hash -ne (Get-FileHash 'engineer-defaults.json').Hash){throw 'Unexpected installation'}
}
$asm=[Reflection.Assembly]::LoadFrom((Resolve-Path $assembly).Path)
$store=[Activator]::CreateInstance($asm.GetType('SWOffline.Profiles.ProfileStore',$true),[object[]]@([string]$file))
if($Stage -eq 'CornerUpgrade'){
    # Reconstruct the unversioned format last written before schema 1.
    $json=[IO.File]::ReadAllText($file)
    $old=$json -replace ',"schemaVersion":1}', '}'
    if($json -ceq $old){throw 'Expected versioned fixture'}
    [IO.File]::WriteAllText($file,$old)
    $original=(Get-FileHash $file).Hash
}
$data=$store.Load($seed)
$type=$asm.GetType('SWOffline.Profiles.ProfileEditor',$true)
$form=[Activator]::CreateInstance($type,[object[]]@($store,$data))
function Get-Field($key){$type.GetField($key,'Instance,NonPublic').GetValue($form)}
function Assert-Editor($condition,$label){if(!$condition){throw "Editor mismatch: $label"}}
function Find-Button($node,$label){
    foreach($child in $node.Controls){
        if($child -is [Windows.Forms.Button] -and $child.Text -eq $label){return $child}
        $match=Find-Button $child $label
        if($match){return $match}
    }
}
function Invoke-Button($label){
    $button=Find-Button $form $label
    Assert-Editor ($button.Visible -and $button.Enabled) $label
    $button.PerformClick()
}
function Assert-Preview {
    Invoke-Button '预览图框'
    Invoke-Button '预览图框'
    $windows=@($form.OwnedForms | Where-Object {$_.GetType().Name -eq 'FramePreview'})
    Assert-Editor ($windows.Count -eq 1 -and $windows[0].Visible) 'one preview window'
    $preview=$windows[0]
    $preview.Refresh()
    $legend=($preview.Controls | Where-Object {$_ -is [Windows.Forms.TextBox]}).Text
    (Find-Button $preview '返回配置').PerformClick()
    Assert-Editor ($preview.IsDisposed) 'close preview'
    foreach($word in 'DrawingCode','右上偏差与粗糙度','左下技术要求','左上倒置图号','底部标题栏','180°','已记录版本'){
        Assert-Editor ($legend.Contains($word)) "preview $word"
    }
    Assert-Editor ($form.DialogResult -eq 'None') 'preview did not accept changes'
}
function Assert-Original {
    Assert-Editor ((Get-Field name).Text -eq 'GB-A3' -and (Get-Field w).Value -eq 420 -and
        (Get-Field automatic).Checked -and !(Get-Field num).Enabled -and (Get-Field text).Value -eq 4 -and
        $map.Rows.Count -eq 1 -and $zones.Rows[0].Cells[3].Value -eq 180) 'A3'
}
function Assert-Copy {
    Assert-Editor ($list.SelectedIndex -eq 2 -and (Get-Field name).Text -eq '安装板专用' -and
        (Get-Field num).Enabled -and (Get-Field num).Value -eq 3 -and (Get-Field den).Value -eq 4 -and
        (Get-Field text).Value -eq 4.5 -and (Get-Field places).Value -eq 3 -and (Get-Field gap).Value -eq 1.25 -and
        (Get-Field font).Text -eq '宋体' -and !(Get-Field hidden).Checked -and (Get-Field existing).Checked -and
        $zones.Rows[0].Cells[3].Value -eq 175 -and $map.Rows[0].Cells[1].Value -eq 'Description' -and
        $map.Rows[0].Cells[4].Value -eq 48) 'custom settings'
}
function Assert-Corners($property){
    Assert-Editor ($list.Items.Count -eq 3 -and $list.SelectedIndex -eq 2 -and $list.Items[0].StartsWith('★') -and
        !$list.Items[2].StartsWith('★') -and $zones.Rows.Count -eq 5) 'corner copy and original default'
    $expected=@('右上偏差与粗糙度','左下技术要求','左上倒置图号','底部标题栏')
    for($r=0;$r -lt 4;$r++){
        Assert-Editor ($zones.Rows[$r].Cells[0].Value -ceq $expected[$r]) "corner zone $r"
    }
    Assert-Editor ($map.Rows[0].Cells[0].Value -ceq '倒置图号' -and $map.Rows[1].Cells[0].Value -ceq '图号' -and
        $map.Rows[0].Cells[1].Value -ceq $property -and $map.Rows[1].Cells[1].Value -ceq $property) 'paired drawing number'
}
function Edit-MappingCell($row,$column,$value){
    $map.CurrentCell=$map.Rows[$row].Cells[$column]
    Assert-Editor ($map.BeginEdit($true)) "start cell $row/$column"
    $map.EditingControl.Text=$value
    Assert-Editor ($map.IsCurrentCellInEditMode -and $map.EditingControl.Text -ceq $value) "pending cell $row/$column"
}
try {
    $form.ShowInTaskbar=$false
    $form.Show()
    $list=Get-Field names
    $map=Get-Field map
    $zones=Get-Field zones
    if($installed){
        $rows=@(@('图样名称','PlateName','361','29','48','18'),@('图样代号','PlateCode','361','19.5','48','8'))
        if($Stage -eq 'TitleEdit'){
            Assert-Original
            Invoke-Button '复制'
            (Get-Field name).Text='Title-Test'
            Invoke-Button '设为默认'
            for($r=0;$r -lt 2;$r++){
                for($c=0;$c -lt 6;$c++){
                    Edit-MappingCell $r $c $rows[$r][$c]
                }
            }
            Assert-Editor ($map.IsCurrentCellInEditMode -and $map.CurrentCell.Value -ne '8') 'last cell not yet committed'
            Invoke-Button '保存配置'
            Assert-Editor ($form.DialogResult -eq 'OK' -and (Test-Path $file)) 'title save'
        }else{
            $before=(Get-FileHash $file).Hash
            Assert-Editor ($list.SelectedIndex -eq 2 -and $list.Items[2].StartsWith('★') -and
                (Get-Field name).Text -eq 'Title-Test' -and $map.Rows.Count -eq 3) 'title default'
            for($r=0;$r -lt 2;$r++){
                for($c=0;$c -lt 6;$c++){
                    Assert-Editor ([string]$map.Rows[$r].Cells[$c].Value -ceq $rows[$r][$c]) "reopen $r/$c"
                }
            }
            $list.SelectedIndex=0
            Assert-Original
            $list.SelectedIndex=2
            Edit-MappingCell 1 5 '300'
            Invoke-Button '保存配置'
            Assert-Editor ($form.DialogResult -eq 'None' -and $map.CurrentCell.RowIndex -eq 1 -and
                (Get-Field status).Text.Contains('标题栏') -and (Get-FileHash $file).Hash -eq $before) 'protect valid mapping'
            Edit-MappingCell 1 5 '6'
            Invoke-Button '取消'
            Assert-Editor ($form.DialogResult -eq 'Cancel' -and (Get-FileHash $file).Hash -eq $before) 'cancel cell edit'
        }
    } elseif($corners){
        Assert-Original
        if($Stage -eq 'CornerEdit'){
            Invoke-Button '复制为四角模板'
            Assert-Corners '图号'
            $fixture=Join-Path $dir 'proof.slddrt'
            [IO.File]::WriteAllText($fixture,'test-1')
            (Get-Field format).Text=$fixture
            Invoke-Button '锁定图纸格式版本'
            Assert-Editor ((Get-Field format).ReadOnly -and !(Get-Field formatBrowse).Enabled) 'format locked'
            $map.Parent.Parent.SelectedTab=$map.Parent
            $map.CurrentCell=$map.Rows[1].Cells[1]
            (Get-Field propertyName).SelectedItem='图号/规格'
            Invoke-Button '填入当前行'
            Assert-Editor ($map.Rows[0].Cells[1].Value -ceq '图号' -and
                $map.Rows[1].Cells[1].Value -ceq '图号/规格') 'selected row only'
            Invoke-Button '两处图号用“图号/规格”'
            Assert-Corners '图号/规格'
            Assert-Editor (!(Test-Path $file)) 'paired mapping requires explicit save'
            Edit-MappingCell 1 1 'DrawingCode'
            Invoke-Button '保存配置'
            Assert-Editor ($form.DialogResult -eq 'None' -and !(Test-Path $file) -and
                (Get-Field status).Text.Contains('图号')) 'reject inconsistent drawing numbers'
            Edit-MappingCell 0 1 'DrawingCode'
            Assert-Preview
            Assert-Editor (!(Test-Path $file)) 'preview did not write profile'
            Invoke-Button '保存配置'
            Assert-Editor ($form.DialogResult -eq 'OK' -and (Test-Path $file)) 'save equal drawing numbers'
        }elseif($Stage -eq 'CornerUpgrade'){
            Assert-Editor (($data.schemaVersion -eq 0) -and (Get-Field status).Text.Contains('旧版') -and
                (Get-FileHash $file).Hash -eq $original) 'load legacy unchanged'
            $list.SelectedIndex=2
            Assert-Corners 'DrawingCode'
            Assert-Preview
            Invoke-Button '保存配置'
            Assert-Editor ($form.DialogResult -eq 'OK' -and $data.schemaVersion -eq 1 -and
                (Get-FileHash "$file.bak").Hash -eq $original -and
                (Get-FileHash "$file.legacy-$original").Hash -eq $original) 'explicit legacy upgrade'
        }else{
            $before=(Get-FileHash $file).Hash
            $list.SelectedIndex=2
            Assert-Corners 'DrawingCode'
            Assert-Preview
            $fixture=Join-Path $dir 'proof.slddrt'
            Assert-Editor ((Get-Field format).ReadOnly -and (Get-Field format).Text -eq $fixture) 'reopen pinned file'
            [IO.File]::WriteAllText($fixture,'test-2')
            Invoke-Button '保存配置'
            Assert-Editor ($form.DialogResult -eq 'None' -and (Get-Field status).Text.Contains('锁定版本') -and
                (Get-FileHash $file).Hash -eq $before) 'reject changed format'
            Invoke-Button '解除图纸格式锁定'
            Assert-Editor (!(Get-Field format).ReadOnly -and (Get-Field formatBrowse).Enabled) 'unlock'
            Invoke-Button '锁定图纸格式版本'
            $map.Parent.Parent.SelectedTab=$map.Parent
            Edit-MappingCell 0 1 'DifferentCode'
            Invoke-Button '保存配置'
            Assert-Editor ($form.DialogResult -eq 'None' -and (Get-Field status).Text.Contains('图号') -and
                (Get-FileHash $file).Hash -eq $before) 'protect saved pair after reopening'
            $list.SelectedIndex=0
            Assert-Original
            Invoke-Button '取消'
            Assert-Editor ((Get-FileHash $file).Hash -eq $before) 'corner copy isolated'
        }
    } elseif($Stage -eq 'Edit'){
        Assert-Original
        $list.SelectedIndex=1
        Assert-Editor ((Get-Field w).Value -eq 210 -and (Get-Field h).Value -eq 297 -and
            (Get-Field format).Text -eq 'a4 - gb.slddrt' -and (Get-Field drawing).Text -eq 'gb_a4.drwdot' -and
            !(Get-Field num).Enabled -and $zones.Rows.Count -eq 2 -and $zones.Rows[0].Cells[3].Value -eq 190) 'A4'
        $list.SelectedIndex=0
        Invoke-Button '复制'
        (Get-Field name).Text='安装板专用'
        (Get-Field automatic).Checked=$false
        (Get-Field num).Value=3
        (Get-Field den).Value=4
        (Get-Field text).Value=4.5
        (Get-Field places).Value=3
        (Get-Field gap).Value=1.25
        (Get-Field font).Text='宋体'
        (Get-Field hidden).Checked=$false
        (Get-Field existing).Checked=$true
        $zones.Rows[0].Cells[3].Value=175
        [void]$map.Rows.Add([object[]]@('图样名称','Description',361,29,68,18))
        Invoke-Button '设为默认'
        $list.SelectedIndex=0
        Assert-Original
        Invoke-Button '保存配置'
        Assert-Editor ($form.DialogResult -eq 'None' -and !(Test-Path $file) -and (Get-Field status).Text.Contains('标题栏')) 'overflow rejection'
        Assert-Editor ($list.SelectedIndex -eq 2 -and $map.Visible -and $map.CurrentCell.RowIndex -eq 0) 'title row focus'
        $map.Rows[0].Cells[4].Value=48
        [void]$zones.Rows.Add([object[]]@('越界',400,10,30,10))
        $list.SelectedIndex=1
        Invoke-Button '保存配置'
        Assert-Editor ($form.DialogResult -eq 'None' -and !(Test-Path $file) -and $list.SelectedIndex -eq 2 -and
            $zones.Visible -and $zones.CurrentCell.RowIndex -eq 1) 'zone row focus'
        $zones.Rows.RemoveAt(1)
        $list.SelectedIndex=0
        Assert-Original
        $list.SelectedIndex=2
        Assert-Copy
        Invoke-Button '保存配置'
        Assert-Editor ($form.DialogResult -eq 'OK' -and (Test-Path $file)) 'save'
    } elseif($Stage -eq 'Updated'){
        Assert-Editor ($list.SelectedIndex -eq 1 -and $list.Items[1].StartsWith('★') -and
            (Get-Field name).Text -eq 'GB-A4') 'new default'
        $list.SelectedIndex=2
        Assert-Editor ($map.Rows[0].Cells[1].Value -eq 'PartName' -and
            $map.Rows[0].Cells[4].Value -eq 42 -and (Get-Field text).Value -eq 5) 'updated fields'
        $list.SelectedIndex=0
        Assert-Original
    } else {
        Assert-Copy
        Assert-Editor ($list.Items[2].StartsWith('★') -and $list.Items.Count -eq 3) 'default'
        $before=[Convert]::ToBase64String([IO.File]::ReadAllBytes($file))
        $list.SelectedIndex=0
        Assert-Original
        if($Stage -eq 'Reopen'){
            Invoke-Button '设为默认'
            Invoke-Button '复制'
            Invoke-Button '取消'
            Assert-Editor ($form.DialogResult -eq 'Cancel') 'cancel'
        }
        Assert-Editor ($before -eq [Convert]::ToBase64String([IO.File]::ReadAllBytes($file))) 'no change'
        if($Stage -eq 'Verify'){
            $list.SelectedIndex=2
            $map.Rows[0].Cells[1].Value='PartName'
            $map.Rows[0].Cells[4].Value=80
            (Get-Field text).Value=5
            $list.SelectedIndex=1
            Invoke-Button '设为默认'
            Invoke-Button '保存配置'
            Assert-Editor ($form.DialogResult -eq 'None' -and $list.SelectedIndex -eq 2 -and
                $before -eq [Convert]::ToBase64String([IO.File]::ReadAllBytes($file))) 'protect previous settings'
            $map.Rows[0].Cells[4].Value=42
            Invoke-Button '保存配置'
            Assert-Editor ($form.DialogResult -eq 'OK' -and
                $before -eq [Convert]::ToBase64String([IO.File]::ReadAllBytes($file+'.bak'))) 'update backup'
        }
    }
    "PASS: $Stage PID=$PID"
} finally {$form.Dispose()}
