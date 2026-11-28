param([string]$OutPrefix)
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class Inp2 {
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
}
"@
[Inp2]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
$p = Get-Process Client -ErrorAction Stop
$h = $p.MainWindowHandle
[Inp2]::ShowWindow($h, 9) | Out-Null
[Inp2]::SetForegroundWindow($h) | Out-Null
Start-Sleep -Milliseconds 600
$rect = New-Object Inp2+RECT
[Inp2]::GetWindowRect($h, [ref]$rect) | Out-Null
function Capture([string]$name) {
  Start-Sleep -Milliseconds 800
  $w = $rect.Right - $rect.Left; $ht = $rect.Bottom - $rect.Top
  $bmp = New-Object System.Drawing.Bitmap($w, $ht)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($rect.Left, $rect.Top, 0, 0, (New-Object System.Drawing.Size($w, $ht)))
  $bmp.Save($OutPrefix + $name + '.png', [System.Drawing.Imaging.ImageFormat]::Png)
  $g.Dispose(); $bmp.Dispose()
  Write-Output ("saved " + $name)
}
[System.Windows.Forms.SendKeys]::SendWait('{ESC}')
Start-Sleep -Milliseconds 300
[System.Windows.Forms.SendKeys]::SendWait('{F12}')
Capture 'options'
[System.Windows.Forms.SendKeys]::SendWait('{ESC}')
[Inp2]::SetCursorPos($rect.Left + 632, $rect.Top + 862) | Out-Null
Capture 'tooltip'
Write-Output ('rect ' + $rect.Left + ',' + $rect.Top)