Add-Type -AssemblyName System.Drawing
$img=New-Object Drawing.Bitmap 128,128
$g=[Drawing.Graphics]::FromImage($img)
$g.SmoothingMode="AntiAlias"
$blue=New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(40,85,217))
$g.FillRectangle($blue,0,36,128,56)
$g.FillRectangle($blue,36,0,56,128)
foreach($x in @(0,56)){foreach($y in @(0,56)){$g.FillEllipse($blue,$x,$y,72,72)}}
$pen=New-Object Drawing.Pen ([Drawing.Color]::White,9)
$pen.StartCap="Round"
$pen.EndCap="Round"
$g.DrawArc($pen,25,25,78,78,99,240)
$g.DrawEllipse($pen,53,53,22,22)
$g.DrawLines($pen,[Drawing.Point[]]@([Drawing.Point]::new(71,92),[Drawing.Point]::new(82,103),[Drawing.Point]::new(107,75)))
$m=New-Object IO.MemoryStream
$img.Save($m,[Drawing.Imaging.ImageFormat]::Png)
$w=New-Object IO.BinaryWriter ([IO.File]::Create((Join-Path $PSScriptRoot 'disk.ico')))
$w.Write([byte[]](0,0,1,0,1,0,128,128,0,0,1,0,32,0))
$w.Write([int]$m.Length)
$w.Write([int]22)
$w.Write($m.ToArray())
$w.Dispose()
$g.Dispose()
$img.Dispose()
