param([string]$OutPrefix)
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class Inp4 {
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
}
"@
[Inp4]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
$p = Get-Process Client -ErrorAction Stop
$h = $p.MainWindowHandle
[Inp4]::ShowWindow($h, 9) | Out-Null
[Inp4]::SetForegroundWindow($h) | Out-Null
Start-Sleep -Milliseconds 500
$rect = New-Object Inp4+RECT
[Inp4]::GetWindowRect($h, [ref]$rect) | Out-Null
$W = $rect.Right - $rect.Left; $H = $rect.Bottom - $rect.Top
Write-Output ('rect ' + $rect.Left + ',' + $rect.Top + ' ' + $W + 'x' + $H)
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
  [Inp4]::SetCursorPos($rect.Left + $x, $rect.Top + $y) | Out-Null
  Start-Sleep -Milliseconds 400
  [Inp4]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
  Start-Sleep -Milliseconds 150
  [Inp4]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
  Start-Sleep -Milliseconds 600
}
[System.Windows.Forms.SendKeys]::SendWait('{F10}')
Start-Sleep -Milliseconds 1000
ClickAt 1567 120
Capture 'status'
ClickAt 1627 120
Capture 'state'
ClickAt 1505 120
[System.Windows.Forms.SendKeys]::SendWait('{ESC}')
Write-Output 'done'