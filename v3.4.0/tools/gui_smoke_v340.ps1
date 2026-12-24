# tools\gui_smoke_v340.ps1 —— v3.4.0 GUI 冒烟：主窗 → 引擎子系统 → Strata 专用模型
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public class W2 {
  [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr h, EnumProc cb, IntPtr p);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr p);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  public delegate bool EnumProc(IntPtr h, IntPtr p);
  public static string Text(IntPtr h) { StringBuilder t = new StringBuilder(512); GetWindowTextW(h, t, 512); return t.ToString(); }
  public static string Cls(IntPtr h) { StringBuilder c = new StringBuilder(128); GetClassNameW(h, c, 128); return c.ToString(); }
  public static List<IntPtr> Kids(IntPtr root) {
    List<IntPtr> r = new List<IntPtr>();
    EnumChildWindows(root, delegate(IntPtr h, IntPtr p) { r.Add(h); return true; }, IntPtr.Zero);
    return r;
  }
  public static List<IntPtr> TopOf(uint pid) {
    List<IntPtr> r = new List<IntPtr>();
    EnumWindows(delegate(IntPtr h, IntPtr p) {
      uint q; GetWindowThreadProcessId(h, out q);
      if (q == pid && IsWindowVisible(h)) r.Add(h);
      return true;
    }, IntPtr.Zero);
    return r;
  }
  public static IntPtr FindBtn(IntPtr form, string prefix) {
    foreach (IntPtr k in Kids(form)) {
      if (Cls(k) == "Button") {
        string t = Text(k);
        if (t.StartsWith(prefix)) return k;
      }
    }
    return IntPtr.Zero;
  }
  public static IntPtr FindFormByTitle(uint pid, string prefix) {
    foreach (IntPtr h in TopOf(pid)) { if (Text(h).StartsWith(prefix)) return h; }
    return IntPtr.Zero;
  }
}
"@
Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices;
public struct RECT2 { public int L, T, R, B; }
public class G2 { [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT2 r); }
"@

$b = Split-Path -Parent $PSScriptRoot
$exe = (Get-ChildItem (Join-Path $b 'dist') -Filter '*v3.4.0*.exe' | Select-Object -First 1).FullName
"EXE=" + $exe
$p = Start-Process -FilePath $exe -PassThru
$ok = $false
for ($i = 0; $i -lt 40; $i++) { Start-Sleep -Milliseconds 300; $p.Refresh(); if ($p.MainWindowHandle -ne [IntPtr]::Zero) { $ok = $true; break } }
if (-not $ok) { "WINDOW_FAIL"; try { $p.Kill() } catch {}; exit 1 }
Start-Sleep -Milliseconds 1800
$p.Refresh()
"TITLE=" + $p.MainWindowTitle
$main = $p.MainWindowHandle

$btns = [W2]::Kids($main) | Where-Object { [W2]::Cls($_) -eq 'Button' } | ForEach-Object { [W2]::Text($_) } | Where-Object { $_ -ne '' }
"BUTTON_COUNT=" + $btns.Count
$btns | ForEach-Object { "  BTN: " + $_ }

function Shot($h, $name) {
  $rc = New-Object RECT2
  [G2]::GetWindowRect($h, [ref]$rc) | Out-Null
  $w = $rc.R - $rc.L; $hh = $rc.B - $rc.T
  $bmp = New-Object System.Drawing.Bitmap($w, $hh)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($rc.L, $rc.T, 0, 0, (New-Object System.Drawing.Size($w, $hh)))
  $shot = (Join-Path $b 'evidence') + '\' + $name
  $bmp.Save($shot, [System.Drawing.Imaging.ImageFormat]::Png)
  $g.Dispose(); $bmp.Dispose()
  "SHOT=" + $shot + " " + $w + "x" + $hh
}

Shot $main 'gui-v3.4.0.png'

# 1) 点「引擎子系统」进入引擎面板
$eng = [W2]::FindBtn($main, '引擎子系统')
"ENG_BTN=" + $eng
if ($eng -ne [IntPtr]::Zero) {
  [W2]::SendMessage($eng, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
  Start-Sleep -Milliseconds 2500
  $engForm = [W2]::FindFormByTitle($p.Id, '引擎子系统')
  "ENG_FORM=" + $engForm
  if ($engForm -ne [IntPtr]::Zero) {
    [W2]::SetForegroundWindow($engForm) | Out-Null
    Start-Sleep -Milliseconds 800
    Shot $engForm 'gui-engines-v3.4.0.png'
    $eb = [W2]::Kids($engForm) | Where-Object { [W2]::Cls($_) -eq 'Button' } | ForEach-Object { [W2]::Text($_) } | Where-Object { $_ -ne '' }
    "ENG_BUTTONS=" + ($eb -join ' | ')

    # 2) 点「Strata 专用模型…」进入模型面板
    $mb = [W2]::FindBtn($engForm, 'Strata 专用模型')
    "MODELS_BTN=" + $mb
    if ($mb -ne [IntPtr]::Zero) {
      [W2]::SendMessage($mb, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
      Start-Sleep -Milliseconds 2500
      $mForm = [W2]::FindFormByTitle($p.Id, 'Strata 专用模型')
      "MODELS_FORM=" + $mForm
      if ($mForm -ne [IntPtr]::Zero) {
        [W2]::SetForegroundWindow($mForm) | Out-Null
        Start-Sleep -Milliseconds 800
        Shot $mForm 'gui-models-v3.4.0.png'
      }
    }
  }
}

Start-Sleep -Milliseconds 500
try { $p.CloseMainWindow() | Out-Null } catch {}
Start-Sleep -Milliseconds 700
try { if (-not $p.HasExited) { $p.Kill() } } catch {}
"closed"
