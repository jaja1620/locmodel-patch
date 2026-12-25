$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System; using System.Runtime.InteropServices;
public struct RECT { public int L,T,R,B; }
public class PW {
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
}
"@
$b = Split-Path -Parent $PSScriptRoot
$exe = (Get-ChildItem (Join-Path $b 'dist') -Filter '*.exe' | Where-Object { $_.Name -like '*v3.2.0*' } | Select-Object -First 1).FullName
$p = Start-Process -FilePath $exe -PassThru
for ($i=0; $i -lt 40; $i++) { Start-Sleep -Milliseconds 300; $p.Refresh(); if ($p.MainWindowHandle -ne [IntPtr]::Zero) { break } }
Start-Sleep -Milliseconds 2000
$p.Refresh()
[PW]::SetForegroundWindow($p.MainWindowHandle) | Out-Null
Start-Sleep -Milliseconds 800
$rc = New-Object RECT
[PW]::GetWindowRect($p.MainWindowHandle, [ref]$rc) | Out-Null
$w = $rc.R-$rc.L; $h = $rc.B-$rc.T
$bmp = New-Object System.Drawing.Bitmap($w,$h)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$hdc = $g.GetHdc()
[PW]::PrintWindow($p.MainWindowHandle, $hdc, 2) | Out-Null
$g.ReleaseHdc($hdc); $g.Dispose()
$out = (Join-Path $b 'dist') + '\gui_pw.png'
$bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
"SHOT=" + $out + " " + $w + "x" + $h
try { $p.CloseMainWindow() | Out-Null } catch {}
Start-Sleep -Milliseconds 600
try { if (-not $p.HasExited) { $p.Kill() } } catch {}
'done'
