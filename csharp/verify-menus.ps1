# Windows PowerShell, read-only menu status and isolated cache.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
[Windows.Forms.Application]::EnableVisualStyles()
$assembly=[Reflection.Assembly]::LoadFrom((Join-Path $PSScriptRoot 'bin\Release\net48\FolderHeat.CSharp.exe'))
$out=Join-Path (Split-Path $PSScriptRoot) 'artifacts\menu-dev'
New-Item -ItemType Directory -Path $out -Force|Out-Null
$test=New-Item -ItemType Directory -Path (Join-Path $out ([guid]::NewGuid().ToString()))
$assembly.GetType('FolderHeat.Paths').GetField('Data').SetValue($null,(Join-Path $test.FullName 'test.json'))
$flags=[Reflection.BindingFlags]'Instance,NonPublic'
function Save-Window($window,$name) {
    $window.Opacity=0
    if($window -is [Windows.Forms.Form]){
        $window.ShowInTaskbar=$false
        $window.Show()
    }else{
        $window.Show([Drawing.Point]::new(40,40))
    }
    [Windows.Forms.Application]::DoEvents()
    $bmp=[Drawing.Bitmap]::new($window.Width,$window.Height)
    $window.DrawToBitmap($bmp,[Drawing.Rectangle]::new(0,0,$window.Width,$window.Height))
    $bmp.Save((Join-Path $out "$name.png"),[Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $window.Hide()
}
$t=$assembly.GetType('FolderHeat.MainForm')
$main=[Activator]::CreateInstance($t)
try{
    $more=$t.GetField('more',$flags).GetValue($main)
    $filter=$t.GetField('filter',$flags).GetValue($main)
    $choices=$filter.GetType().GetField('choices',$flags).GetValue($filter)
    $row=$t.GetField('row',$flags).GetValue($main)
    $list=$t.GetField('list',$flags).GetValue($main)
    $null=$list.Handle
    $demo=$list.Items.Add('sample')
    $demo.Tag=$test.FullName
    $demo.ImageKey='green'
    $demo.Selected=$true
    if($more.Items.Count -ne 6 -or $more.Items[1].DropDownItems.Count -ne 5){throw 'menu entries'}
    Save-Window $more 'more'
    Save-Window $more.Items[1].DropDown 'data'
    Save-Window $choices 'filter'
    Save-Window $row 'row'
    $choices.Items[2].PerformClick()
    if(!$choices.Items[2].Checked -or $filter.SelectedIndex -ne 2){throw 'checked filter'}
    foreach($class in 'MenuSettings','PictureCache+CacheWindow'){
        $form=[Activator]::CreateInstance($assembly.GetType("FolderHeat.$class"))
        try{
            Save-Window $form $class
            if($class -like 'PictureCache*' -and $form.GetType().GetField('clean',$flags).GetValue($form).Enabled){throw 'empty cache'}
        } finally { $form.Dispose() }
    }
    $dialog=[Activator]::CreateInstance($assembly.GetType('FolderHeat.Notice'),[object[]]@('将恢复所有文件夹的原图标，包括已从列表移除和被筛选隐藏的项目。','还原全部图标','全部还原',$true))
    try{
        Save-Window $dialog 'confirm'
        if($dialog.AcceptButton -ne $dialog.CancelButton){throw 'unsafe default'}
    } finally { $dialog.Dispose() }
    'menus, settings, cache and safe confirmation OK'
}finally{ $main.Dispose() }
