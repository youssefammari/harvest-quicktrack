# Original QuickTrack clock glyph, generated in several sizes for Windows.
Add-Type -AssemblyName System.Drawing
$sizes=@(16,24,32,48,64,128,256)
$icon=[IO.BinaryWriter]::new([IO.File]::Create("$PSScriptRoot\QuickTrack.ico"))
try {
 $icon.Write([uint16]0);$icon.Write([uint16]1);$icon.Write([uint16]$sizes.Count)
 $offset=6+16*$sizes.Count
 $frames=[Collections.ArrayList]::new()
 foreach($size in $sizes){
    $b=[Drawing.Bitmap]::new($size,$size)
    $g=[Drawing.Graphics]::FromImage($b)
    $g.SmoothingMode='AntiAlias'
    $g.ScaleTransform($size/64,$size/64)
    $path=[Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddArc(1,1,34,34,180,90);$path.AddArc(29,1,34,34,270,90)
    $path.AddArc(29,29,34,34,0,90);$path.AddArc(1,29,34,34,90,90);$path.CloseFigure()
    $brush=[Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Rectangle]::new(0,0,64,64),[Drawing.Color]::FromArgb(255,166,57),[Drawing.Color]::FromArgb(247,89,4),80.0)
    $g.FillPath($brush,$path)
    $pen=[Drawing.Pen]::new([Drawing.Color]::White,3.6)
    $pen.StartCap='Round';$pen.EndCap='Round'
    $g.DrawEllipse($pen,13,13,38,38)
    $g.DrawLine($pen,32,20,32,32);$g.DrawLine($pen,32,32,41,37)
    $bytes=[IO.MemoryStream]::new()
    $b.Save($bytes,[Drawing.Imaging.ImageFormat]::Png)
    $icon.Write([byte]($size%256));$icon.Write([byte]($size%256));$icon.Write([uint16]0);$icon.Write([uint16]1);$icon.Write([uint16]32)
    $icon.Write([int]$bytes.Length);$icon.Write([int]$offset);$offset+=$bytes.Length
    [void]$frames.Add($bytes.ToArray())
    $bytes.Dispose();$pen.Dispose();$path.Dispose();$brush.Dispose();$g.Dispose();$b.Dispose()
 }
 foreach($frame in $frames){$icon.Write([byte[]]$frame)}
} finally {$icon.Dispose()}
