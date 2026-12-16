# Draws the Offheft icon: an H made of treemap tiles. Writes ui\icon.png and ui\offheft.ico.
Add-Type -AssemblyName System.Drawing
function Round($x,$y,$w,$h,$r){ $p=[Drawing.Drawing2D.GraphicsPath]::new(); $d=[Math]::Max(0.5,2*$r); $p.AddArc($x,$y,$d,$d,180,90); $p.AddArc($x+$w-$d,$y,$d,$d,270,90); $p.AddArc($x+$w-$d,$y+$h-$d,$d,$d,0,90); $p.AddArc($x,$y+$h-$d,$d,$d,90,90); $p.CloseFigure(); $p }
function Draw($n){
  $b=[Drawing.Bitmap]::new($n,$n); $g=[Drawing.Graphics]::FromImage($b); $g.SmoothingMode='AntiAlias'; $s=$n/256.0
  $bg=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#1b1d1f')); $g.FillPath($bg,(Round 0 0 $n $n (56*$s)))
  foreach($t in @(48,44,52,104,'#338ced'),@(48,156,52,56,'#1d5fb0'),@(108,104,40,48,'#eb6263'),@(156,44,52,56,'#00a888'),@(156,108,52,104,'#338ced')){
    $c=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($t[4])); $g.FillPath($c,(Round ($t[0]*$s) ($t[1]*$s) ($t[2]*$s) ($t[3]*$s) (9*$s))) }
  $g.Dispose(); $m=[IO.MemoryStream]::new(); $b.Save($m,'Png'); $b.Dispose(); ,$m.ToArray()
}
$sizes=16,20,24,32,48,64,256; $img=@($sizes | % { ,(Draw $_) })
[IO.File]::WriteAllBytes("$PSScriptRoot\ui\icon.png",$img[6])
$f=[IO.File]::Create("$PSScriptRoot\ui\offheft.ico"); $w=[IO.BinaryWriter]::new($f); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count); $o=6+16*$sizes.Count
for($i=0;$i -lt $sizes.Count;$i++){ $z=[byte]($sizes[$i] % 256); $w.Write($z); $w.Write($z); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$img[$i].Length); $w.Write([uint32]$o); $o+=$img[$i].Length }
foreach($d in $img){ $w.Write([byte[]]$d) }; $w.Close()
