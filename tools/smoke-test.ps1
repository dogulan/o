# GlassShell Windows kabul testi (GitHub Actions windows-latest, Windows PowerShell 5.1).
# Uygulamayı gerçekten çalıştırır, gerçek fare tıklamalarıyla dener ve sonuçları "::notice::"
# satırlarıyla raporlar (GitHub adım başına en fazla 10 not saklar; bu yüzden az ve toplu not).
param([string]$Exe = "out\GlassShell\GlassShell.exe")
$ErrorActionPreference = "Continue"
$Exe = (Resolve-Path $Exe).Path

Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
Add-Type @"
using System;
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
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
  [DllImport("user32.dll")] public static extern bool SystemParametersInfo(int a, int b, out RECT r, int c);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(int f, int x, int y, int d, IntPtr e);
  public static string Windows(uint pid) {
    var sb = new StringBuilder();
    EnumWindows(delegate(IntPtr h, IntPtr l) {
      uint p; GetWindowThreadProcessId(h, out p);
      if ((pid == 0 || p == pid) && IsWindowVisible(h)) {
        var t = new StringBuilder(256); GetWindowText(h, t, 256);
        if (pid == 0 && t.Length == 0) return true;
        RECT r; GetWindowRect(h, out r);
        sb.AppendFormat("[{0}] {1},{2} {3}x{4}; ", t, r.L, r.T, r.R - r.L, r.B - r.T);
      }
      return true; }, IntPtr.Zero);
    return sb.ToString();
  }
  public static string WorkArea() { RECT r; SystemParametersInfo(0x30, 0, out r, 0); return r.L + "," + r.T + " " + (r.R - r.L) + "x" + (r.B - r.T); }
  // Explorer'ın görev çubuğu (GlassShell'in kendi tepsi penceresi de aynı sınıfta; onu atla)
  public static bool ExplorerTaskbarVisible(uint glassPid) {
    IntPtr h = IntPtr.Zero;
    while ((h = FindWindowEx(IntPtr.Zero, h, "Shell_TrayWnd", null)) != IntPtr.Zero) {
      uint p; GetWindowThreadProcessId(h, out p);
      if (p != glassPid) return IsWindowVisible(h);
    }
    return false;
  }
  public static void Click(int x, int y, bool right) {
    SetCursorPos(x, y); System.Threading.Thread.Sleep(150);
    mouse_event(right ? 8 : 2, 0, 0, 0, IntPtr.Zero); mouse_event(right ? 16 : 4, 0, 0, 0, IntPtr.Zero);
  }
}
"@

$report = New-Object System.Collections.Generic.List[string]
function R($msg) { $report.Add($msg); Write-Host $msg }
function Shot($name) {
  try {
    $b = [System.Windows.Forms.SystemInformation]::VirtualScreen
    $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($b.Left, $b.Top, 0, 0, $bmp.Size)
    $codec = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object { $_.MimeType -eq "image/jpeg" }
    $ep = New-Object System.Drawing.Imaging.EncoderParameters 1
    $ep.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter ([System.Drawing.Imaging.Encoder]::Quality), 50L
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, $codec, $ep)
    Write-Host "::notice title=shot-$name::$([Convert]::ToBase64String($ms.ToArray()))"
  } catch { R "shot $name HATA: $_" }
}
function FindUia($name) {
  $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
  return [System.Windows.Automation.AutomationElement]::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
}
function ClickUia($name, [bool]$right = $false) {
  $e = FindUia $name
  if ($e -eq $null) { R "UIA: '$name' bulunamadı"; return $false }
  $r = $e.Current.BoundingRectangle
  [W]::Click([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2), $right)
  R "UIA: '$name' tıklandı ($([int]$r.X),$([int]$r.Y) $([int]$r.Width)x$([int]$r.Height), sağ=$right)"
  return $true
}

# Temiz masaüstü: runner'ın açık pencerelerini küçült
(New-Object -ComObject Shell.Application).MinimizeAll()
Start-Sleep -Seconds 1
$wa0 = [W]::WorkArea()
R "OS: $([Environment]::OSVersion.VersionString); ekran $([System.Windows.Forms.SystemInformation]::VirtualScreen.Size); çalışma alanı ÖNCE $wa0; görev çubuğu görünür=$([W]::ExplorerTaskbarVisible(0))"

# Tepsi simgesi olan bir test uygulaması (GlassShell'den ÖNCE açılır: TaskbarCreated ile bize taşınmalı)
$trayApp = @'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$n = New-Object System.Windows.Forms.NotifyIcon
$n.Icon = [System.Drawing.SystemIcons]::Information
$n.Text = "GlassShell Test Simgesi"
$m = New-Object System.Windows.Forms.ContextMenuStrip
[void]$m.Items.Add("Test menüsü öğesi")
$n.ContextMenuStrip = $m
$n.Visible = $true
[System.Windows.Forms.Application]::Run()
'@
$trayProc = Start-Process powershell -ArgumentList "-NoProfile", "-Command", $trayApp -WindowStyle Hidden -PassThru
Start-Sleep -Seconds 3

$p = Start-Process -FilePath $Exe -PassThru
Start-Sleep -Seconds 12
$gp = [uint32]$p.Id
R "BAŞLANGIÇ: çalışıyor=$(-not $p.HasExited); Explorer görev çubuğu görünür=$([W]::ExplorerTaskbarVisible($gp)); çalışma alanı $([W]::WorkArea()) (değişmemeli: $wa0)"
R "pencereler: $([W]::Windows($gp))"
Shot "1-baslangic"

# Ayarlar penceresini kapat
Get-Process -Id $p.Id | ForEach-Object { $_.CloseMainWindow() | Out-Null }
Start-Sleep -Seconds 1
$scr = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds

# Çentik: fare üstüne
[W]::SetCursorPos([int]($scr.Width / 2), 3) | Out-Null
Start-Sleep -Seconds 2
R "çentik açıkken: $([W]::Windows($gp))"
Shot "2-centik-acik"
[W]::SetCursorPos([int]($scr.Width / 2), [int]($scr.Height / 2)) | Out-Null
Start-Sleep -Seconds 1

# Dock + bir uygulama
Start-Process notepad.exe | Out-Null
Start-Sleep -Seconds 3
R "notepad sonrası: $([W]::Windows($gp))"
Shot "3-dock"

# Tepsi paneli: ˄ okuna gerçek tıklama
if (ClickUia "Gizli simgeler") {
  Start-Sleep -Seconds 2
  R "tepsi paneli: $([W]::Windows($gp))"
  $icon = FindUia "GlassShell Test Simgesi"
  R "test simgesi panelde=$($icon -ne $null)"
  Shot "4-tepsi-paneli"
  if ($icon -ne $null) {
    [void](ClickUia "GlassShell Test Simgesi" $true)
    Start-Sleep -Seconds 2
    $menu = FindUia "Test menüsü öğesi"
    R "sağ tık menüsü açıldı=$($menu -ne $null)"
    Shot "5-tepsi-menu"
    [System.Windows.Forms.SendKeys]::SendWait("{ESC}")
  }
}

# Oyun modu: kenarlıksız tam ekran pencere
$fsApp = @'
Add-Type -AssemblyName System.Windows.Forms
$f = New-Object System.Windows.Forms.Form
$f.FormBorderStyle = "None"; $f.WindowState = "Maximized"; $f.BackColor = "DarkGreen"; $f.Text = "Tam Ekran Test"
$t = New-Object System.Windows.Forms.Timer; $t.Interval = 6000; $t.Add_Tick({ $f.Close() }); $t.Start()
[void]$f.ShowDialog()
'@
$fs = Start-Process powershell -ArgumentList "-NoProfile", "-Command", $fsApp -PassThru
Start-Sleep -Seconds 4
R "TAM EKRAN sırasında GlassShell görünür pencereleri: '$([W]::Windows($gp))' (boş olmalı)"
$fs.WaitForExit(10000) | Out-Null
Start-Sleep -Seconds 3
R "tam ekran bitince: $([W]::Windows($gp))"

# Düzgün kapanış
try { [System.Threading.EventWaitHandle]::OpenExisting("Local\GlassShell.Quit").Set() | Out-Null } catch { R "Quit olayı yok: $_" }
Start-Sleep -Seconds 5
R "KAPANIŞ: süreç bitti=$($p.HasExited); Explorer görev çubuğu görünür=$([W]::ExplorerTaskbarVisible(0)); çalışma alanı $([W]::WorkArea()) (ÖNCE $wa0)"
Shot "6-kapanis"
Stop-Process -Id $trayProc.Id -ErrorAction SilentlyContinue

Write-Host "::notice title=rapor::$(($report -join ' || ') -replace "`r?`n", ' ')"
$log = Join-Path $env:APPDATA "GlassShell\log.txt"
$logText = if (Test-Path $log) { (Get-Content $log) -join ' || ' } else { "log yok" }
if ($logText.Length -gt 60000) { $logText = $logText.Substring($logText.Length - 60000) }
Write-Host "::notice title=log::$logText"
