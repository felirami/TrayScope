# Generate the multiresolution tray/ribbon mark using System.Drawing.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$dir = Join-Path $PSScriptRoot '..\assets'
New-Item -ItemType Directory -Force $dir | Out-Null
$images = @{}
$sizes = @(16,20,24,32,40,48,64,128,256)
foreach ($size in $sizes) {
    $image = [Drawing.Bitmap]::new($size,$size)
    $g = [Drawing.Graphics]::FromImage($image)
    $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.ScaleTransform(($size/256.0),($size/256.0))
    $path = [Drawing.Drawing2D.GraphicsPath]::new()
    foreach ($arc in @(@(4,4,180),@(140,4,270),@(140,140,0),@(4,140,90))) {
        $path.AddArc($arc[0],$arc[1],112,112,$arc[2],90)
    }
    $path.CloseFigure()
    $brush = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Rectangle]::new(0,0,256,256),
        [Drawing.ColorTranslator]::FromHtml('#243449'),[Drawing.ColorTranslator]::FromHtml('#091424'),45.0)
    $g.FillPath($brush,$path)
    foreach ($bar in @(@(56,140,48,'#59dfc1'),@(104,86,102,'#70e7ff'),@(152,46,142,'#879dff'),@(200,106,82,'#c2acff'))) {
        $pen = [Drawing.Pen]::new([Drawing.ColorTranslator]::FromHtml($bar[3]),28)
        $pen.StartCap=$pen.EndCap=[Drawing.Drawing2D.LineCap]::Round
        $g.DrawLine($pen,$bar[0],$bar[1],$bar[0],($bar[1]+$bar[2]))
        $pen.Dispose()
    }
    $buf = [IO.MemoryStream]::new()
    $image.Save($buf,[Drawing.Imaging.ImageFormat]::Png)
    $images[$size]=$buf.ToArray()
    if ($size -eq 256) { [IO.File]::WriteAllBytes((Join-Path $dir 'mark.png'),$images[$size]) }
    $buf.Dispose()
    $path.Dispose()
    $brush.Dispose()
    $g.Dispose()
    $image.Dispose()
}
$file = [IO.File]::Create((Join-Path $dir 'TrayScope.ico'))
$w = [IO.BinaryWriter]::new($file)
try {
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
    $offset=6+16*$sizes.Count
    foreach ($size in $sizes) {
        $w.Write([byte]($size%256)); $w.Write([byte]($size%256))
        $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32)
        $w.Write([int]$images[$size].Length); $w.Write([int]$offset)
        $offset += $images[$size].Length
    }
    foreach ($size in $sizes) { $w.Write([byte[]]$images[$size]) }
} finally { $w.Dispose() }
