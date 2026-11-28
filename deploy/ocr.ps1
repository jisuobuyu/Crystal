param([string]$Path, [string]$Language = 'en-US', [int]$Scale = 4)
Add-Type -AssemblyName System.Runtime.WindowsRuntime
Add-Type -AssemblyName System.Drawing
$null = [Windows.Globalization.Language,Windows.Globalization,ContentType=WindowsRuntime]
$null = [Windows.Storage.Streams.IRandomAccessStream,Windows.Storage.Streams,ContentType=WindowsRuntime]
$null = [Windows.Media.Ocr.OcrEngine,Windows.Media.Ocr,ContentType=WindowsRuntime]
$null = [Windows.Graphics.Imaging.BitmapDecoder,Windows.Graphics.Imaging,ContentType=WindowsRuntime]
$null = [Windows.Storage.StorageFile,Windows.Storage,ContentType=WindowsRuntime]
$asTask = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.IsGenericType }) | Select-Object -First 1
function Await($op, $type) { $t = $asTask.MakeGenericMethod($type).Invoke($null, @($op)); $t.Wait(-1) | Out-Null; $t.Result }
$src = [System.Drawing.Bitmap]::FromFile($Path)
$w = $src.Width * $Scale; $h = $src.Height * $Scale
$big = New-Object System.Drawing.Bitmap($w, $h)
$g = [System.Drawing.Graphics]::FromImage($big)
$g.Clear([System.Drawing.Color]::FromArgb(128,128,128))
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g.DrawImage($src, 0, 0, $w, $h)
$g.Dispose()
$tmp = [System.IO.Path]::Combine([System.IO.Path]::GetTempPath(), 'ocr_' + [System.Guid]::NewGuid().ToString('N') + '.png')
$big.Save($tmp, [System.Drawing.Imaging.ImageFormat]::Png)
$big.Dispose(); $src.Dispose()
$file = Await ([Windows.Storage.StorageFile]::GetFileFromPathAsync($tmp)) ([Windows.Storage.StorageFile])
$stream = Await ($file.OpenAsync([Windows.Storage.FileAccessMode]::Read)) ([Windows.Storage.Streams.IRandomAccessStream])
$decoder = Await ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($stream)) ([Windows.Graphics.Imaging.BitmapDecoder])
$bitmap = Await ($decoder.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap])
$engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromLanguage([Windows.Globalization.Language]::new($Language))
$result = Await ($engine.RecognizeAsync($bitmap)) ([Windows.Media.Ocr.OcrResult])
Write-Output ('SIZE ' + $bitmap.PixelWidth + 'x' + $bitmap.PixelHeight + ' lines=' + $result.Lines.Count)
foreach ($line in $result.Lines) {
  $parts = @()
  foreach ($word in $line.Words) { $r = $word.BoundingRect; $parts += (($word.Text) + '@' + [int]($r.X / $Scale) + ',' + [int]($r.Y / $Scale) + ',' + [int]($r.Width / $Scale) + 'x' + [int]($r.Height / $Scale)) }
  Write-Output ('LINE ' + ($parts -join ' '))
}
Remove-Item $tmp -ErrorAction SilentlyContinue