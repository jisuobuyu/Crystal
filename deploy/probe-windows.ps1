param([string]$OutPrefix)
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class Inp {
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
}
"@
[Inp]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
$p = Get-Process Client -ErrorAction Stop
$h = $p.MainWindowHandle
[Inp]::ShowWindow($h, 9) | Out-Null
[Inp]::SetForegroundWindow($h) | Out-Null
Start-Sleep -Milliseconds 800
$rect = New-Object Inp+RECT
[Inp]::GetWindowRect($h, [ref]$rect) | Out-Null
function Capture([string]$name) {
  Start-Sleep -Milliseconds 900
  $w = $rect.Right - $rect.Left; $ht = $rect.Bottom - $rect.Top
  $bmp = New-Object System.Drawing.Bitmap($w, $ht)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($rect.Left, $rect.Top, 0, 0, (New-Object System.Drawing.Size($w, $ht)))
  $bmp.Save($OutPrefix + $name + '.png', [System.Drawing.Imaging.ImageFormat]::Png)
  $g.Dispose(); $bmp.Dispose()
  Write-Output ("saved " + $name)
}
[System.Windows.Forms.SendKeys]::SendWait('{F9}')
Capture 'inv'
[System.Windows.Forms.SendKeys]::SendWait('{F10}')
Capture 'equip'
[System.Windows.Forms.SendKeys]::SendWait('{ESC}')
[System.Windows.Forms.SendKeys]::SendWait('h')
Capture 'help'
[System.Windows.Forms.SendKeys]::SendWait('{ESC}')
Write-Output ('window ' + $rect.Left + ',' + $rect.Top + ' ' + ($rect.Right-$rect.Left) + 'x' + ($rect.Bottom-$rect.Top))