Add-Type -AssemblyName System.Drawing
$base = Join-Path $PSScriptRoot '../../../../artifacts/et-kit-icons'
$out = Join-Path $PSScriptRoot '../Resources/Components'
function Compose($name, $layers) {
 $canvas = [Drawing.Bitmap]::new(20,20,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
 try {
  foreach($layer in $layers) {
   $source = [Drawing.Bitmap]::new((Join-Path $base ($layer[0]+'.png')))
   try {
    for($y=0;$y -lt $source.Height;$y++) { for($x=0;$x -lt $source.Width;$x++) {
     $color=$source.GetPixel($x,$y)
     if($color.A -eq 255) { $canvas.SetPixel($x+$layer[1],$y+$layer[2],$color) }
     elseif($color.A -ne 0) {
      $back=$canvas.GetPixel($x+$layer[1],$y+$layer[2]); $a=$color.A/255.0; $b=$back.A/255.0
      $alpha=$a+$b*(1-$a)
      $r=[int][Math]::Round(($color.R*$a+$back.R*$b*(1-$a))/$alpha)
      $g=[int][Math]::Round(($color.G*$a+$back.G*$b*(1-$a))/$alpha)
      $blue=[int][Math]::Round(($color.B*$a+$back.B*$b*(1-$a))/$alpha)
      $canvas.SetPixel($x+$layer[1],$y+$layer[2],[Drawing.Color]::FromArgb([int][Math]::Round($alpha*255),$r,$g,$blue))
     }
    }}
   } finally {$source.Dispose()}
  }
  $canvas.Save((Join-Path $out $name),[Drawing.Imaging.ImageFormat]::Png)
 } finally {$canvas.Dispose()}
}
Compose 'ET-structure.png' @(@('scrappanel',4,2),@('nails',10,10))
Compose 'ET-textile.png' @(@('canvas',3,2),@('string',9,10))
Compose 'ET-electrical.png' @(@('circuitboard',3,4),@('bundleofwires',9,9))

Compose 'ET-precision.png' @(@('titaniumsheet',2,2),@('flexiglass',7,8))
