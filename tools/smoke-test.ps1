# GlassShell Windows duman testi (GitHub Actions windows-latest üzerinde çalışır).
# Uygulamayı gerçekten başlatır; ekran görüntüsü, pencere konumları, görev çubuğu ve
# çalışma alanı ölçümlerini "::notice::" satırlarıyla raporlar (API'den okunabilsin diye).
param([string]$Exe = "out\GlassShell\GlassShell.exe")
$ErrorActionPreference = "Continue"

Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class W {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string t);
  [DllImport("user32.dll")] public static extern bool SystemParametersInfo(int a, int b, out RECT r, int c);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(int f, int x, int y, int d, IntPtr e);
  public static string Windows(uint pid) {
    var sb = new StringBuilder();
    EnumWindows((h, l) => {
      uint p; GetWindowThreadProcessId(h, out p);
      if (p == pid && IsWindowVisible(h)) {
        var t = new StringBuilder(256); GetWindowText(h, t, 256);
        var c = new StringBuilder(256); GetClassName(h, c, 256);
        RECT r; GetWindowRect(h, out r);
        sb.AppendFormat("[{0}|{1}] {2},{3} {4}x{5}; ", t, c, r.L, r.T, r.R - r.L, r.B - r.T);
      }
      return true; }, IntPtr.Zero);
    return sb.ToString();
  }
  public static string WorkArea() { RECT r; SystemParametersInfo(0x30, 0, out r, 0); return r.L + "," + r.T + " " + (r.R - r.L) + "x" + (r.B - r.T); }
  public static bool TaskbarVisible() { var h = FindWindow("Shell_TrayWnd", null); return h != IntPtr.Zero && IsWindowVisible(h); }
  public static void Click(int x, int y) { SetCursorPos(x, y); mouse_event(2, 0, 0, 0, IntPtr.Zero); mouse_event(4, 0, 0, 0, IntPtr.Zero); }
}
"@

function Note($msg) { Write-Host "::notice title=smoke::$($msg -replace "`r?`n", ' | ')" }

function Shot($name) {
  try {
    $b = [System.Windows.Forms.SystemInformation]::VirtualScreen
    $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($b.Left, $b.Top, 0, 0, $bmp.Size)
    $w = [Math]::Min(960, $b.Width); $h = [int]($b.Height * $w / $b.Width)
    $small = New-Object System.Drawing.Bitmap $bmp, $w, $h
    $codec = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object { $_.MimeType -eq "image/jpeg" }
    $ep = New-Object System.Drawing.Imaging.EncoderParameters 1
    $ep.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter ([System.Drawing.Imaging.Encoder]::Quality), 55L
    $ms = New-Object System.IO.MemoryStream
    $small.Save($ms, $codec, $ep)
    $b64 = [Convert]::ToBase64String($ms.ToArray())
    Write-Host "::notice title=shot-$name::$b64"
    Note "shot $name ${w}x$h $($ms.Length) bayt (ekran $($b.Width)x$($b.Height))"
  } catch { Note "shot $name HATA: $_" }
}

Note "işletim sistemi: $([Environment]::OSVersion.VersionString); ekran: $([System.Windows.Forms.SystemInformation]::VirtualScreen)"
Note "ÖNCE: görev çubuğu görünür=$([W]::TaskbarVisible()), çalışma alanı=$([W]::WorkArea())"
Shot "0-once"

$p = Start-Process -FilePath $Exe -PassThru
Start-Sleep -Seconds 12
Note "SONRA: süreç çalışıyor=$(-not $p.HasExited), görev çubuğu görünür=$([W]::TaskbarVisible()), çalışma alanı=$([W]::WorkArea())"
Note "pencereler: $([W]::Windows([uint32]$p.Id))"
Shot "1-baslangic"

# Ayarlar penceresini kapat, çentiğe fareyi götür (genişlemeli)
Get-Process -Id $p.Id | ForEach-Object { $_.CloseMainWindow() | Out-Null }
Start-Sleep -Seconds 1
$scr = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
[W]::SetCursorPos([int]($scr.Width / 2), 3) | Out-Null
Start-Sleep -Seconds 2
Note "çentik üstünde: $([W]::Windows([uint32]$p.Id))"
Shot "2-centik-acik"

[W]::SetCursorPos([int]($scr.Width / 2), [int]($scr.Height / 2)) | Out-Null
Start-Process notepad.exe | Out-Null
Start-Sleep -Seconds 3
Note "notepad sonrası: $([W]::Windows([uint32]$p.Id))"
Shot "3-dock-notepad"

# Aynı exe tekrar açılınca: kapanmamalı, ayarları göstermeli
Start-Process -FilePath $Exe | Out-Null
Start-Sleep -Seconds 3
Note "ikinci açılış: ilk süreç çalışıyor=$(-not $p.HasExited)"

# Düzgün kapanış: görev çubuğu ve çalışma alanı geri gelmeli
try { [System.Threading.EventWaitHandle]::OpenExisting("Local\GlassShell.Quit").Set() | Out-Null } catch { Note "Quit olayı yok: $_" }
Start-Sleep -Seconds 4
Note "KAPANIŞ: süreç bitti=$($p.HasExited), görev çubuğu görünür=$([W]::TaskbarVisible()), çalışma alanı=$([W]::WorkArea())"
Shot "4-kapanis"

$log = Join-Path $env:APPDATA "GlassShell\log.txt"
if (Test-Path $log) { Get-Content $log | ForEach-Object { Note "log: $_" } } else { Note "log yok" }
