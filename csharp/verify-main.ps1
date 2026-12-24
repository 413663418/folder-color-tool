# Windows PowerShell, isolated D-drive fixtures only.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
[Windows.Forms.Application]::EnableVisualStyles()
$exe = Join-Path $PSScriptRoot 'bin\Release\net48\FolderHeat.CSharp.exe'
$a = [Reflection.Assembly]::LoadFrom($exe)
$flags = [Reflection.BindingFlags]'Instance,NonPublic'
$out = Join-Path (Split-Path $PSScriptRoot) 'artifacts\compact-dev'
New-Item -ItemType Directory -Path $out -Force|Out-Null
$dir = New-Item -ItemType Directory (Join-Path $out ([guid]::NewGuid().ToString().Substring(0,8)))
$data = Join-Path $dir.FullName 'demo.json'
$icons = Join-Path $dir.FullName 'icons'
$a.GetType('FolderHeat.Paths').GetField('Data').SetValue($null,$data)
$a.GetType('FolderHeat.Paths').GetField('Icons').SetValue($null,$icons)
$t = $a.GetType('FolderHeat.MainForm')
$folders = foreach($name in '设计素材','旅行照片','本月项目','待整理'){
    (New-Item -ItemType Directory (Join-Path $dir.FullName $name)).FullName
}
function Test-MenuAction($action,$folder) {
    $p=Start-Process $exe -WindowStyle Hidden -Wait -PassThru -ArgumentList "--system-action --data `"$data`" --icons `"$icons`" $action `"$folder`""
    if($p.ExitCode){throw 'command'}
}
Test-MenuAction '--quick-color blue' $folders[0]
Test-MenuAction '--quick-color green' $folders[2]
$image=Join-Path $out 'sample.png'
$bitmap=New-Object Drawing.Bitmap 64,64
$g=[Drawing.Graphics]::FromImage($bitmap)
$g.Clear([Drawing.Color]::SkyBlue)
$g.FillEllipse([Drawing.Brushes]::Gold,40,7,14,14)
$g.FillPolygon([Drawing.Brushes]::SeaGreen,[Drawing.Point[]]@([Drawing.Point]::new(0,64),[Drawing.Point]::new(27,12),[Drawing.Point]::new(64,64)))
$bitmap.Save($image,[Drawing.Imaging.ImageFormat]::Png)
$g.Dispose()
$bitmap.Dispose()
Test-MenuAction "--quick-image `"$image`"" $folders[1]
$demo = Get-Content $data -Raw -Encoding utf8|ConvertFrom-Json
$demo.folders = $folders
$demo | ConvertTo-Json -Depth 12 | Set-Content $data -Encoding utf8
$form = [Activator]::CreateInstance($t)
function Save-View($name) {
    [Windows.Forms.Application]::DoEvents()
    $bitmap = New-Object Drawing.Bitmap $form.Width,$form.Height
    $form.DrawToBitmap($bitmap,(New-Object Drawing.Rectangle 0,0,$form.Width,$form.Height))
    $bitmap.Save((Join-Path $out $name),[Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
}
try {
    $form.ShowInTaskbar=$false
    $form.Opacity=0
    $form.Show()
    $list=$t.GetField('list',$flags).GetValue($form)
    $actions=$t.GetField('actions',$flags).GetValue($form)
    $filter=$t.GetField('filter',$flags).GetValue($form)
    Save-View 'idle.png'
    if($actions.Visible -or $list.Items.Count -ne 4){throw 'initial state'}
    foreach($index in 0,2){
        $point=($list.Items[$index].Bounds.Y+20)*65536+20
        $msg=[Windows.Forms.Message]::Create($list.Handle,0x201,[intptr]1,[intptr]$point)
        $list.GetType().GetMethod("WndProc",$flags).Invoke($list,[object[]]@($msg))
    }
    Save-View 'selected.png'
    if(!$actions.Visible -or $list.SelectedItems.Count -ne 2){throw 'selection'}
    ($actions.Controls|Where-Object AccessibleName -eq '红色').PerformClick()
    if($list.SelectedItems.Count -ne 2){throw 'lost selection'}
    foreach($i in 0,2){
        if(!(Get-Content -LiteralPath (Join-Path $folders[$i] desktop.ini) -Force -Raw).Contains('red.ico')){throw 'apply'}
    }
    $choices=$filter.GetType().GetField('choices',$flags).GetValue($filter)
    if($choices.Items.Count -ne 4 -or $filter.Text -ne '全部文件夹'){throw 'filter choices'}
    $choices.Items[1].PerformClick()
    if(!$choices.Items[1].Checked -or $filter.Text -ne '已配色'){throw 'filter label'}
    if($list.Items.Count -ne 2 -or $actions.Visible){throw 'filter'}
    $filter.SelectedIndex=2
    if($list.Items.Count -ne 1 -or !$list.Items[0].ImageKey.StartsWith('img-')){throw 'picture'}
    $filter.SelectedIndex=0
    Test-MenuAction '--quick-color rgb-16B8A4' $folders[3]
    Start-Sleep -Milliseconds 820
    [Windows.Forms.Application]::DoEvents()
    if($list.Items[3].ImageKey -ne 'rgb-16B8A4'){throw 'live sync'}
    $form.Size=$form.MinimumSize
    $list.Items[2].Selected=$true
    Save-View 'minimum.png'
    $custom=$actions.Controls|Where-Object AccessibleName -eq '自定义颜色'
    if(!$custom -or ($actions.Controls|Where-Object {$_ -ne $custom -and $_.Bounds.IntersectsWith($custom.Bounds)})){throw 'palette layout'}
    if($list.Items[3].ToolTipText -ne '#16B8A4' -or !(Test-Path (Join-Path $icons 'rgb-16B8A4.ico'))){throw 'custom color'}
    "list=$($list.Size) client=$($list.ClientSize) column=$($list.Columns[0].Width) row=$($list.Items[0].Bounds)"
    ($actions.Controls|Where-Object Text -eq '还原所选').PerformClick()
    if(Test-Path -LiteralPath (Join-Path $folders[2] desktop.ini)){throw 'restore'}
    $t.GetMethod('Remove',$flags).Invoke($form,$null)
    if($list.Items.Count -ne 3){throw 'remove'}
    'main window, selection, batch color, filter, live sync, restore OK'
} finally { $form.Dispose() }
