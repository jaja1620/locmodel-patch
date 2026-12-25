$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public class W {
  [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr h, EnumProc cb, IntPtr p);
  public delegate bool EnumProc(IntPtr h, IntPtr p);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
  public static List<string> Kids(IntPtr root) {
    List<string> r = new List<string>();
    EnumChildWindows(root, delegate(IntPtr h, IntPtr p) {
      StringBuilder t = new StringBuilder(512); GetWindowTextW(h, t, 512);
      StringBuilder c = new StringBuilder(128); GetClassNameW(h, c, 128);
      r.Add(c.ToString() + "|" + t.ToString());
      return true;
    }, IntPtr.Zero);
    return r;
  }
}
"@
Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices;
public struct RECT { public int L, T, R, B; }
public class G { [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r); }
"@

$b = Split-Path -Parent $PSScriptRoot
$exe = (Get-ChildItem (Join-Path $b 'dist') -Filter '*.exe' | Where-Object { $_.Name -like '*v3.2.0*' } | Select-Object -First 1).FullName
"EXE=" + $exe
$p = Start-Process -FilePath $exe -PassThru
$ok = $false
for ($i = 0; $i -lt 40; $i++) { Start-Sleep -Milliseconds 300; $p.Refresh(); if ($p.MainWindowHandle -ne [IntPtr]::Zero) { $ok = $true; break } }
if (-not $ok) { "WINDOW_FAIL"; try { $p.Kill() } catch {}; exit 1 }
Start-Sleep -Milliseconds 1500
$p.Refresh()
"TITLE=" + $p.MainWindowTitle
$kids = [W]::Kids($p.MainWindowHandle)
$btn = $kids | Where-Object { $_ -like 'Button|*' } | ForEach-Object { ($_ -split '\|',2)[1] } | Where-Object { $_ -ne '' }
"BUTTON_COUNT=" + $btn.Count
$btn | ForEach-Object { "  BTN: " + $_ }
$labels = $kids | Where-Object { $_ -like 'Static|*' } | ForEach-Object { ($_ -split '\|',2)[1] } | Where-Object { $_ -ne '' }
"LABEL_COUNT=" + $labels.Count
$labels | Select-Object -First 14 | ForEach-Object { "  LBL: " + $_ }
$rc = New-Object RECT
[G]::GetWindowRect($p.MainWindowHandle, [ref]$rc) | Out-Null
$w = $rc.R - $rc.L; $h = $rc.B - $rc.T
$bmp = New-Object System.Drawing.Bitmap($w, $h)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($rc.L, $rc.T, 0, 0, (New-Object System.Drawing.Size($w, $h)))
$shot = (Join-Path $b 'dist') + '\gui_v3.2.0.png'
$bmp.Save($shot, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
"SHOT=" + $shot + " size=" + $w + "x" + $h
try { $p.CloseMainWindow() | Out-Null } catch {}
Start-Sleep -Milliseconds 700
try { if (-not $p.HasExited) { $p.Kill() } } catch {}
"closed"

