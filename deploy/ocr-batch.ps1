param([string]$Dir, [string]$OutJson, [int]$Scale = 3, [int]$Limit = 0, [string]$Language = 'en-US')
Add-Type -AssemblyName System.Runtime.WindowsRuntime
Add-Type -AssemblyName System.Drawing
$null = [Windows.Media.Ocr.OcrEngine,Windows.Media.Ocr,ContentType=WindowsRuntime]
$null = [Windows.Graphics.Imaging.BitmapDecoder,Windows.Graphics.Imaging,ContentType=WindowsRuntime]
$null = [Windows.Globalization.Language,Windows.Globalization,ContentType=WindowsRuntime]
$null = [Windows.Storage.Streams.InMemoryRandomAccessStream,Windows.Storage.Streams,ContentType=WindowsRuntime]
$null = [Windows.Storage.Streams.DataWriter,Windows.Storage.Streams,ContentType=WindowsRuntime]
$asTask = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.IsGenericType }) | Select-Object -First 1
function Await($op, $type) { $t = $asTask.MakeGenericMethod($type).Invoke($null, @($op)); $t.Wait(-1) | Out-Null; $t.Result }
$engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromLanguage([Windows.Globalization.Language]::new($Language))
if ($engine -eq $null) { $engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromUserProfileLanguages() }
$files = Get-ChildItem $Dir -Filter '*.png' | Sort-Object { [int]($_.BaseName -replace '[^0-9]','') }
if ($Limit -gt 0) { $files = $files | Select-Object -First $Limit }
$results = New-Object System.Collections.ArrayList
$sw = [System.Diagnostics.Stopwatch]::StartNew()
foreach ($f in $files) {
  try {
    $src = [System.Drawing.Bitmap]::FromFile($f.FullName)
    $w = $src.Width * $Scale; $h = $src.Height * $Scale
    if ($w -lt 16 -or $h -lt 16) { $src.Dispose(); continue }
    $big = New-Object System.Drawing.Bitmap($w, $h, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($big)
    $g.Clear([System.Drawing.Color]::FromArgb(128,128,128))
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.DrawImage($src, 0, 0, $w, $h)
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $big.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $big.Dispose(); $src.Dispose()
    $bytes = $ms.ToArray(); $ms.Dispose()
    $ras = New-Object Windows.Storage.Streams.InMemoryRandomAccessStream
    $writer = New-Object Windows.Storage.Streams.DataWriter($ras)
    $writer.WriteBytes($bytes)
    $null = Await ($writer.StoreAsync()) ([uint32])
    $null = $writer.DetachStream(); $writer.Dispose()
    $ras.Seek(0)
    $decoder = Await ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($ras)) ([Windows.Graphics.Imaging.BitmapDecoder])
    $sb = Await ($decoder.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap])
    $res = Await ($engine.RecognizeAsync($sb)) ([Windows.Media.Ocr.OcrResult])
    $ras.Dispose()
    if ($res.Lines.Count -gt 0) {
      $lines = New-Object System.Collections.ArrayList
      foreach ($line in $res.Lines) {
        $minX = 99999.0; $minY = 99999.0; $maxX = 0.0; $maxY = 0.0
        $words = New-Object System.Collections.ArrayList
        foreach ($word in $line.Words) {
          $r = $word.BoundingRect
          $wx = $r.X / $Scale; $wy = $r.Y / $Scale; $ww = $r.Width / $Scale; $wh = $r.Height / $Scale
          if ($wx -lt $minX) { $minX = $wx }; if ($wy -lt $minY) { $minY = $wy }
          if (($wx + $ww) -gt $maxX) { $maxX = $wx + $ww }; if (($wy + $wh) -gt $maxY) { $maxY = $wy + $wh }
          $null = $words.Add([pscustomobject]@{ t = $word.Text; x = [int]$wx; y = [int]$wy; w = [int]$ww; h = [int]$wh })
        }
        $null = $lines.Add([pscustomobject]@{ t = $line.Text; x = [int]$minX; y = [int]$minY; w = [int]($maxX - $minX); h = [int]($maxY - $minY); words = $words })
      }
      $null = $results.Add([pscustomobject]@{ i = [int]($f.BaseName -replace '[^0-9]',''); w = $src.Width; h = $src.Height; lines = $lines })
    }
  } catch { }
}
$sw.Stop()
$results | ConvertTo-Json -Depth 6 | Set-Content -Path $OutJson -Encoding UTF8
Write-Output ('done files=' + $files.Count + ' withText=' + $results.Count + ' seconds=' + [math]::Round($sw.Elapsed.TotalSeconds,1))