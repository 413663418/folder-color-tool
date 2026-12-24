# Run with Windows PowerShell after a Release build.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
[Windows.Forms.Application]::EnableVisualStyles()
$exe = Join-Path $PSScriptRoot 'bin\Release\net48\FolderHeat.CSharp.exe'
$assembly = [Reflection.Assembly]::LoadFrom($exe)
$type = $assembly.GetType('FolderHeat.PictureEditor')
$flags = [Reflection.BindingFlags]'Instance,NonPublic'
$out = Join-Path (Split-Path $PSScriptRoot) 'artifacts\editor-dev'
New-Item -Path $out -ItemType Directory -Force | Out-Null
function Get-EditorField($name) {
    return ,$type.GetField($name,$flags).GetValue($form)
}
function Test-EditorPalette($code, $accept) {
    $timer = New-Object Windows.Forms.Timer
    $timer.Interval = 80
    $state = @{ok=$false}
    $timer.Add_Tick({
        $timer.Stop()
        $dialog = $form.OwnedForms[0]
        try {
            $hex = $dialog.Controls | Where-Object {$_ -is [Windows.Forms.TextBox]}
            $hex.Text = $code
            $state.ok = (Get-EditorField 'tintTitle').Text.EndsWith($code)
            if ($accept -and $state.ok) { $dialog.AcceptButton.PerformClick() }
            else { $dialog.CancelButton.PerformClick() }
        } finally { if ($dialog.Visible) { $dialog.Close() } }
    })
    $timer.Start()
    try { (Get-EditorField 'custom').PerformClick() } finally { $timer.Dispose() }
    if (!$state.ok) {throw 'live tint'}
}
function Save-EditorView($name) {
    $bitmap = New-Object Drawing.Bitmap $form.Width,$form.Height
    $form.DrawToBitmap($bitmap,(New-Object Drawing.Rectangle 0,0,$form.Width,$form.Height))
    $bitmap.Save((Join-Path $out $name),[Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
}
$run = New-Item -ItemType Directory (Join-Path $out ([guid]::NewGuid().ToString()))
$assembly.GetType('FolderHeat.Paths').GetField('Data').SetValue($null,(Join-Path $run.FullName 'test.json'))
$assembly.GetType('FolderHeat.Paths').GetField('Icons').SetValue($null,(Join-Path $run.FullName 'icons'))
$target = New-Item -ItemType Directory (Join-Path $run.FullName 'example')
$ini = Join-Path $target.FullName 'desktop.ini'
$change = $assembly.GetType('FolderHeat.Engine').GetMethod('Change')
function Change-TestIcon($color, $bytes) {
    $arguments = [object[]]::new(4)
    $arguments[0] = [string[]]@($target.FullName)
    $arguments[1] = $color
    $arguments[2] = $false
    $arguments[3] = $bytes
    if ($change.Invoke($null,$arguments) -ne 1) {throw 'test change failed'}
}
$source = New-Object Drawing.Bitmap 360,360
$g = [Drawing.Graphics]::FromImage($source)
$g.SmoothingMode = 'AntiAlias'
$g.FillEllipse([Drawing.Brushes]::Coral,40,20,100,100)
$g.FillEllipse([Drawing.Brushes]::Coral,220,20,100,100)
$g.FillEllipse([Drawing.Brushes]::Orange,15,45,330,295)
$g.FillEllipse([Drawing.Brushes]::MidnightBlue,94,145,44,52)
$g.FillEllipse([Drawing.Brushes]::MidnightBlue,222,145,44,52)
$g.FillEllipse([Drawing.Brushes]::White,115,198,130,90)
$g.FillEllipse([Drawing.Brushes]::Brown,155,205,50,30)
$g.Dispose()
$source.Save((Join-Path $out 'subject.png'),[Drawing.Imaging.ImageFormat]::Png)
for($i=0;$i -lt 4;$i++) {
    $form = [Activator]::CreateInstance($type,[object[]]@($source.PSObject.BaseObject))
    try {
        $form.ShowInTaskbar = $false
        $form.Opacity = 0
        $form.Show()
        [Windows.Forms.Application]::DoEvents()
        $modes = Get-EditorField 'modes'
        $colors = Get-EditorField 'colors'
        $sliders = Get-EditorField 'sliders'
        $modes[$i].PerformClick()
        if($i -lt 3) {
            $colors[4].PerformClick()
            if((Get-EditorField 'tint') -ne 4) {throw 'color'}
            Test-EditorPalette '#23B59D' $false
            if ((Get-EditorField 'tint') -ne 4) {throw 'preset rollback'}
            Test-EditorPalette '#23B59D' $true
            Test-EditorPalette '#CC2277' $false
            if (!(Get-EditorField 'tintTitle').Text.EndsWith('#23B59D')) {throw 'custom rollback'}
            if ($i -eq 0) {Save-EditorView 'custom.png'}
            $colors[2].PerformClick()
        } elseif ($colors[1].Enabled -or (Get-EditorField "custom").Enabled) { throw 'original color' }
        $toggle = Get-EditorField 'toggle'
        if($sliders[0].Visible){throw 'should start collapsed'}
        $toggle.PerformClick()
        if(!$sliders[0].Visible){throw 'expand'}
        if($i -eq 1){Save-EditorView 'fine.png'}
        $toggle.PerformClick()
        if($sliders[0].Visible){throw 'collapse'}
        $form.Activate()
        $point=(Get-EditorField 'preview').PointToScreen([Drawing.Point]::new(32,32))
        $m=[Windows.Forms.Message]::Create($form.Handle,0x20a,[IntPtr](120 -shl 16),[IntPtr](($point.Y -shl 16) -bor ($point.X -band 65535)))
        if ($form.ContainsFocus) {
            if(!$form.PreFilterMessage([ref]$m) -or $sliders[0].Value -ne 105){throw 'mouse wheel'}
            if(!$sliders[1].Value){throw 'cursor zoom'}
            if($i -eq 0){'wheel OK'}
        }
        $sliders[0].Value = 125
        $box = Get-EditorField 'preview'
        foreach ($event in 'OnMouseDown','OnMouseMove','OnMouseUp'){
            $x = if ($event -eq 'OnMouseDown') {100} else {129}
            $mouse = [Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,$x,140,0)
            [Windows.Forms.Control].GetMethod($event,$flags).Invoke($box,[object[]]@($mouse))
        }
        if($sliders[1].Value -le 0){throw 'drag'}
        $type.GetMethod('SetTransform',$flags).Invoke($form,[object[]]@(126,9,-4))
        if($sliders[1].Value -ne 9 -or $sliders[2].Value -ne -4){throw 'position'}
        ($form.Controls | Where-Object Text -eq '重置位置和大小').PerformClick()
        if($sliders[0].Value -ne 100 -or $sliders[1].Value -or $sliders[2].Value){throw 'reset'}
        Start-Sleep -Milliseconds 180
        [Windows.Forms.Application]::DoEvents()
        if($box.Image.Width -ne 512){throw 'refine'}
        if($i -eq 0){
            Save-EditorView 'window.png'
            # The unobstructed left edge must be a single gradient above the front cover.
            $frame = (Get-EditorField 'preview').Image
            $previous = $frame.GetPixel(80,120)
            foreach($y in 121..294){
                $pixel = $frame.GetPixel(80,$y)
                if([Math]::Abs($pixel.B-$previous.B) -gt 5 -or $pixel.A -ne 255){throw 'extra layer in peek mode'}
                $previous = $pixel
            }
        }
        (Get-EditorField 'preview').Image.Save((Join-Path $out "sample-$i.png"),[Drawing.Imaging.ImageFormat]::Png)
        if ($i -lt 3) {
            Test-EditorPalette '#23B59D' $true
            $expected = $assembly.GetType('FolderHeat.PictureIcon').GetMethod('Encode',[Reflection.BindingFlags]'NonPublic,Static').Invoke($null,@((Get-EditorField 'preview').Image))
        }
        $form.AcceptButton.PerformClick()
        if ($i -lt 3 -and [Convert]::ToBase64String($expected) -ne [Convert]::ToBase64String($form.Result)) {throw 'custom icon encoding'}
        if($form.DialogResult -ne 'OK' -or !$form.Result) {throw 'apply'}
        [IO.File]::WriteAllBytes((Join-Path $out "mode-$i.ico"),$form.Result)
        Change-TestIcon $null $form.Result
        $ref = (Get-Content -LiteralPath $ini -Force | Where-Object {$_ -like 'IconResource=*'}).Substring(13).Split(',')[0]
        if ((Get-FileHash -LiteralPath $ref).Hash -ne (Get-FileHash (Join-Path $out "mode-$i.ico")).Hash){throw 'folder icon mismatch'}
        Change-TestIcon 'green' $null
        Change-TestIcon $null $null
        if(Test-Path -LiteralPath $ini){throw 'restore'}
    } finally { $form.Dispose() }
}
$source.Dispose()
$photo=New-Object Drawing.Bitmap 640,360
$g=[Drawing.Graphics]::FromImage($photo)
$g.Clear([Drawing.Color]::CadetBlue)
$g.Dispose()
$form=[Activator]::CreateInstance($type,[object[]]@($photo.PSObject.BaseObject))
try {
    if((Get-EditorField 'cutout')){ throw 'photo transparency' }
    $form.Opacity=0
    $form.ShowInTaskbar=$false
    $form.Show()
    if(!(Get-EditorField 'replace').Enabled){throw 'replace disabled'}
    (Get-EditorField 'modes')[1].PerformClick()
    Test-EditorPalette '#23B59D' $true
    $type.GetMethod('SetTransform',$flags).Invoke($form,[object[]]@(133,18,-12))
    $replacement=[Drawing.Bitmap]::new((Join-Path $out 'subject.png'))
    $type.GetMethod('ReplaceImage',$flags).Invoke($form,[object[]]@($replacement))
    $values=Get-EditorField 'sliders'
    if(!(Get-EditorField 'cutout') -or (Get-EditorField 'mode').ToString() -ne 'Sticker' -or
        !(Get-EditorField 'tintTitle').Text.EndsWith('#23B59D') -or
        $values[0].Value -ne 133 -or $values[1].Value -ne 18 -or $values[2].Value -ne -12){throw 'replace state'}
    Save-EditorView 'replacement.png'
    $form.CancelButton.PerformClick()
    if($form.Result -or $form.DialogResult -ne 'Cancel'){ throw 'cancel' }
} finally { $form.Dispose(); $photo.Dispose() }
'4 modes, color, scale, position, reset, apply, cancel OK'
