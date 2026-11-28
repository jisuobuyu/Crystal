param([string]$OutPrefix)
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class Inp5 {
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
[Inp5]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
$p = Get-Process Client -ErrorAction Stop
$h = $p.MainWindowHandle
[Inp5]::ShowWindow($h, 9) | Out-Null
[Inp5]::SetWindowPos($h, [IntPtr](-1), 0, 0, 0, 0, 0x0003) | Out-Null
[Inp5]::SetForegroundWindow($h) | Out-Null
Start-Sleep -Milliseconds 700
$rect = New-Object Inp5+RECT
[Inp5]::GetWindowRect($h, [ref]$rect) | Out-Null
$W = $rect.Right - $rect.Left; $H = $rect.Bottom - $rect.Top
function Capture([string]$name) {
  Start-Sleep -Milliseconds 900
  $bmp = New-Object System.Drawing.Bitmap($W, $H)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($rect.Left, $rect.Top, 0, 0, (New-Object System.Drawing.Size($W, $H)))
  $bmp.Save($OutPrefix + $name + '.png', [System.Drawing.Imaging.ImageFormat]::Png)
  $g.Dispose(); $bmp.Dispose()
  Write-Output ("saved " + $name)
}
function ClickAt([int]$x, [int]$y) {
  [Inp5]::SetCursorPos($rect.Left + $x, $rect.Top + $y) | Out-Null
  Start-Sleep -Milliseconds 450
  [Inp5]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
  Start-Sleep -Milliseconds 150
  [Inp5]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
  Start-Sleep -Milliseconds 800
}
[System.Windows.Forms.SendKeys]::SendWait('{F10}')
Start-Sleep -Milliseconds 1200
Capture 'c1'
ClickAt 1572 120
Capture 'c2'
ClickAt 1632 120
Capture 'c3'
ClickAt 1512 120
Capture 'c4'
Write-Output 'done'