param([string]$OutPrefix)
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class Inp8 {
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
}
"@
[Inp8]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
$p = Get-Process Client -ErrorAction Stop
$h = $p.MainWindowHandle
[Inp8]::ShowWindow($h, 9) | Out-Null
[Inp8]::SetWindowPos($h, [IntPtr](-1), 0, 0, 0, 0, 0x0003) | Out-Null
[Inp8]::SetForegroundWindow($h) | Out-Null
Start-Sleep -Milliseconds 600
$rect = New-Object Inp8+RECT
[Inp8]::GetWindowRect($h, [ref]$rect) | Out-Null
$W = $rect.Right - $rect.Left; $H = $rect.Bottom - $rect.Top
function Capture([string]$name) {
  Start-Sleep -Milliseconds 800
  $bmp = New-Object System.Drawing.Bitmap($W, $H)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($rect.Left, $rect.Top, 0, 0, (New-Object System.Drawing.Size($W, $H)))
  $bmp.Save($OutPrefix + $name + '.png', [System.Drawing.Imaging.ImageFormat]::Png)
  $g.Dispose(); $bmp.Dispose()
  Write-Output ("saved " + $name)
}
function ClickAt([int]$x, [int]$y) {
  [Inp8]::SetCursorPos($rect.Left + $x, $rect.Top + $y) | Out-Null
  Start-Sleep -Milliseconds 350
  [Inp8]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
  Start-Sleep -Milliseconds 120
  [Inp8]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
  Start-Sleep -Milliseconds 600
}
Start-Sleep -Milliseconds 800

Start-Sleep -Milliseconds 1200
Capture 'pre'
[System.Windows.Forms.SendKeys]::SendWait('{ESC}')
Start-Sleep -Milliseconds 800
ClickAt 890 545
Start-Sleep -Seconds 7
Capture 'potion'
Start-Sleep -Seconds 3
Capture 'reopen'
Write-Output 'done'