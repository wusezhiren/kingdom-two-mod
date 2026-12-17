# Generate a transparent, point-filtered carousel illustration.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$b=[Drawing.Bitmap]::new(320,160)
$g=[Drawing.Graphics]::FromImage($b)
$g.TextRenderingHint='SingleBitPerPixelGridFit'
$brushes=@{}
function ink($c){if(!$brushes[$c]){$brushes[$c]=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml("#$c"))};$brushes[$c]}
function box($c,$x,$y,$w,$h){$g.FillRectangle((ink $c),[int]$x,[int]$y,[int]$w,[int]$h)}
function poly($c,$a){$p=for($i=0;$i -lt $a.Length;$i+=2){[Drawing.Point]::new($a[$i],$a[($i+1)])};$g.FillPolygon((ink $c),[Drawing.Point[]]$p)}
$rng=[Random]::new(517)
$g.FillEllipse((ink 'ebb066'),128,9,64,64)
$g.FillEllipse((ink 'ffe9a4'),130,10,60,60)
foreach($x in 68,111,184,213){$y=$rng.Next(16,34);box 'efa96a' $x $y 33 2;box 'ffd494' ($x+8) ($y-2) 17 2;box 'fff0bb' ($x+13) ($y-4) 7 2}
foreach($x in 100,122,206,228){$y=$rng.Next(7,23);box 'f4d299' $x $y 3 1;box 'f4d299' ($x+3) ($y+1) 2 1;box 'f4d299' ($x+5) $y 3 1}
foreach($isle in @(@(49,73,23,14),@(96,64,33,22),@(160,58,37,23),@(223,65,29,23),@(272,75,22,15))){
 $x,$y,$w,$h=$isle
 for($j=0;$j -lt $h;$j++){
  $k=[int]($w*(0.3+0.7*$j/$h))+$rng.Next(-1,2)
  box '163644' ($x-$k) ($y-$h+$j) ($k*2) 1
  box '225962' ($x-$k+2) ($y-$h+$j) ($k-2+$rng.Next(0,5)) 1
  box '498579' ($x-$k+1) ($y-$h+$j) ($rng.Next(1,6)) 1
 }
 for($i=-2;$i -le 2;$i++){
  $u=$x+$i*8;$v=$y-$h+([math]::Abs($i)*3);$l=$rng.Next(8,21)
  box '224549' $u ($v-$l) 2 ($l+2)
  foreach($o in 0,4,8){$t=$v-$l+$o;$z=4+$o/2;poly '32655b' @($u,($t-5),($u-$z),($t+4),($u+$z),($t+4));box '80a960' ($u-$z) ($t+3) $z 1}
 }
 box '76dfcb' ($x-$w-4) $y ($w*2+8) 2
}
foreach($tower in @(@(144,30,10),@(156,20,11),@(171,32,8))){
 $x,$y,$w=$tower;box '49354b' $x $y $w (49-$y);box '975356' $x $y 4 (47-$y);box 'ffcf77' ($x+2) ($y+4) 2 5
 poly '803646' @(($x-3),$y,($x+5),($y-10),($x+$w+3),$y);box 'ef9461' ($x-2) $y ($w+4) 1
}
box 'ffd987' 161 1 1 11;poly 'db5350' @(162,1,181,4,174,6,162,7)
for($i=0;$i -lt 320;$i++){$y=$rng.Next(61,154);$dx=[int](151-[math]::Abs($y-104)*0.85);box @('123e53','146478','2a979a','78d6bd')[$i%4] ($rng.Next(160-$dx,160+$dx)) $y ($rng.Next(2,14)) 2}
poly '102237' @(8,77,51,77,67,66,118,66,136,54,184,54,202,66,253,66,269,77,312,77,297,102,312,126,260,126,234,139,86,139,60,126,8,126,23,102)
foreach($i in 0,1,2,3){$c=@('57394a','c58049','ffe19a','663b3b')[$i];$a=32+$i;$z=288-$i;$y=73+$i;$v=137-$i;poly $c @(($a+13),$y,($z-13),$y,$z,($y+13),$z,($v-13),($z-13),$v,($a+13),$v,$a,($v-13),$a,($y+13))}
box '143849' 37 88 246 34;box '143849' 48 78 224 54
foreach($x in 44,276){poly 'ffdb87' @($x,89,($x+8),105,$x,121,($x-8),105);poly '23999c' @($x,96,($x+4),105,$x,114,($x-4),105)}
function title($s,$face,$size,$y){$f=[Drawing.Font]::new($face,$size,[Drawing.FontStyle]::Bold,[Drawing.GraphicsUnit]::Pixel);$fmt=[Drawing.StringFormat]::new();$fmt.Alignment='Center';foreach($dy in 3,1,0){$g.DrawString($s,$f,(ink @('ffdf93','be7541','332637','081c2b')[$dy]),[Drawing.PointF]::new(160,($y+$dy)),$fmt)};$fmt.Dispose();$f.Dispose()}
title 'F I V E   I S L A N D S' 'Georgia' 14 56
title (-join ([char[]](0x4e94,0x5c9b,0x6218,0x5f79))) 'SimHei' 49 76
$out=Join-Path $PSScriptRoot '../src/Presenters/FiveIslands.png'
$b.Save($out,[Drawing.Imaging.ImageFormat]::Png)
$g.Dispose();$b.Dispose();foreach($v in $brushes.Values){$v.Dispose()}
