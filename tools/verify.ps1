<#
  Mac Mode'u gerçek Windows masaüstünde açar, durumu ölçer, kapatır ve her şeyin geri geldiğini doğrular.
  Kullanım:  .\tools\verify.ps1 -Exe .\publish\MacMode.exe
  Not: Çalışırken ekranı birkaç kez Mac Mode'a geçirip geri döndürür.
#>
param([Parameter(Mandatory)][string]$Exe, [string]$Shots = "shots")
$ErrorActionPreference = "Stop"
$Exe = (Resolve-Path $Exe).Path
New-Item -ItemType Directory -Force $Shots | Out-Null
$Shots = (Resolve-Path $Shots).Path
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices; using System.Text;
public static class V {
  [StructLayout(LayoutKind.Sequential)] public struct ABD { public int cb; public IntPtr h; public uint m, e; public int l,t,r,b; public IntPtr p; }
  [DllImport("user32", CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string t);
  [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32")] public static extern bool SetProcessDpiAwarenessContext(IntPtr c);
  [DllImport("user32", CharSet=CharSet.Unicode)] static extern bool SystemParametersInfo(uint a, uint p, StringBuilder s, uint f);
  [DllImport("shell32")] static extern UIntPtr SHAppBarMessage(uint m, ref ABD d);
  [DllImport("user32")] static extern bool SetCursorPos(int x, int y);
  [DllImport("user32")] static extern void mouse_event(uint f, int x, int y, int d, UIntPtr e);
  public static void Move(int x, int y) { SetCursorPos(x, y); mouse_event(1, 1, 0, 0, UIntPtr.Zero); mouse_event(1, -1, 0, 0, UIntPtr.Zero); }
  public static void Click(int x, int y) { Move(x, y); System.Threading.Thread.Sleep(120); mouse_event(2,0,0,0,UIntPtr.Zero); System.Threading.Thread.Sleep(40); mouse_event(4,0,0,0,UIntPtr.Zero); }
  public static void Keys(params byte[] k) { foreach (var x in k) keybd_event(x,0,0,UIntPtr.Zero); System.Threading.Thread.Sleep(30); Array.Reverse(k); foreach (var x in k) keybd_event(x,0,2,UIntPtr.Zero); }
  [DllImport("user32")] static extern void keybd_event(byte k, byte s, uint f, UIntPtr e);
  [StructLayout(LayoutKind.Sequential)] public struct R { public int l,t,r,b; }
  [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hh, bool p);
  public static string Rect(IntPtr h) { R r; GetWindowRect(h, out r); return r.l + "," + r.t + "," + r.r + "," + r.b; }
  public static void Right(int x, int y) { Move(x, y); System.Threading.Thread.Sleep(120); mouse_event(8,0,0,0,UIntPtr.Zero); mouse_event(16,0,0,0,UIntPtr.Zero); }
  [DllImport("user32")] static extern IntPtr LoadCursor(IntPtr h, int id);
  [DllImport("user32")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr i, int w, int h, uint s, IntPtr b, uint f);
  public static void DrawArrow(IntPtr dc) { DrawIconEx(dc, 0, 0, LoadCursor(IntPtr.Zero, 32512), 0, 0, 0, IntPtr.Zero, 3); }
  delegate bool EP(IntPtr h, IntPtr l);
  [DllImport("user32")] static extern bool EnumWindows(EP p, IntPtr l);
  [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  // Sürecin görünen ve alanı olan pencere sayısı
  public static int Visible(uint pid) { int n = 0; EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); R r; if (p == pid && IsWindowVisible(h) && GetWindowRect(h, out r) && r.r - r.l > 40 && r.b - r.t > 10) n++; return true; }, IntPtr.Zero); return n; }
  [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
  // İki görüntü arasında gözle ayırt edilir biçimde farklı piksellerin yüzdesi (BGRA)
  public static double Diff(byte[] a, byte[] b) { int n = 0; for (int i = 0; i < a.Length; i += 4) if (Math.Abs(a[i]-b[i]) > 24 || Math.Abs(a[i+1]-b[i+1]) > 24 || Math.Abs(a[i+2]-b[i+2]) > 24) n++; return 400.0 * n / a.Length; }
  public static string Wallpaper() { var s = new StringBuilder(1024); SystemParametersInfo(0x73, 1024, s, 0); return s.ToString(); }
  public static int BarState() { var d = new ABD(); d.cb = Marshal.SizeOf(d); return (int)SHAppBarMessage(4, ref d); }
  public static void Emergency() { byte[] k = {0x11,0x10,0x12,0x57}; foreach (var x in k) keybd_event(x,0,0,UIntPtr.Zero); Array.Reverse(k); foreach (var x in k) keybd_event(x,0,2,UIntPtr.Zero); }
}
"@
[void][V]::SetProcessDpiAwarenessContext([IntPtr]-4)
$Session = "$env:LOCALAPPDATA\MacMode\session.json"; $LogFile = "$env:LOCALAPPDATA\MacMode\log.txt"
$script:Failed = 0
$ScreenW = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Width; $ScreenH = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Height

# Ok imlecinin görüntü özeti: imleç gerçekten değişti mi, gerçekten geri geldi mi?
function Cursor-Hash {
  $b = [System.Drawing.Bitmap]::new(64, 64); $g = [System.Drawing.Graphics]::FromImage($b); $g.Clear([System.Drawing.Color]::Gray)
  $dc = $g.GetHdc(); [V]::DrawArrow($dc); $g.ReleaseHdc($dc); $g.Dispose()
  $ms = [IO.MemoryStream]::new(); $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Bmp); $b.Dispose()
  [Convert]::ToHexString([System.Security.Cryptography.SHA256]::HashData($ms.ToArray())).Substring(0, 12)
}

function State {
  [ordered]@{
    TaskbarVisible = [V]::IsWindowVisible([V]::FindWindow("Shell_TrayWnd", $null))
    TaskbarState   = [V]::BarState()
    Wallpaper      = [V]::Wallpaper()
    WorkArea       = [string][System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    Cursor         = Cursor-Hash
    NotifySound    = (Get-Item "HKCU:\AppEvents\Schemes\Apps\.Default\Notification.Default\.Current" -EA 0)?.GetValue("")
    RunOnce        = [bool](Get-ItemProperty "HKCU:\Software\Microsoft\Windows\CurrentVersion\RunOnce" -EA 0).MacModeRestore
    Session        = Test-Path $Session
    ProbeWindow    = if ($probeWnd) { [V]::Rect($probeWnd) }
    EdgeWindow     = if ($edgeWnd) { [V]::Rect($edgeWnd) }
  }
}
function Check([string]$Name, [bool]$Ok, $Detail = "") {
  if ($Ok) { Write-Host "  [OK]   $Name $Detail" } else { $script:Failed++; Write-Host "::error::$Name $Detail" }
}
function Shot([string]$Name) {
  $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
  $bmp = [System.Drawing.Bitmap]::new($b.Width, $b.Height)
  $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
  $bmp.Save("$Shots\$Name.png")
  if ($env:LOG_SHOTS) {
    # Görüntüyü iş günlüğüne de yaz (yapıt deposuna erişilemeyen ortamlar için)
    $jpg = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq "image/jpeg"
    $ep = [System.Drawing.Imaging.EncoderParameters]::new(1); $ep.Param[0] = [System.Drawing.Imaging.EncoderParameter]::new([System.Drawing.Imaging.Encoder]::Quality, [long]72)
    $ms = [IO.MemoryStream]::new(); $bmp.Save($ms, $jpg, $ep)
    Write-Host "SHOT:$Name`:$([Convert]::ToBase64String($ms.ToArray()))"
  }
  $g.Dispose(); $bmp.Dispose()
}
# Ekranın görev çubuğu üstünde kalan bölümü (saat değiştiği için çubuk karşılaştırılmaz)
function Pixels {
  $h = $ScreenH - 60; $bmp = [System.Drawing.Bitmap]::new($ScreenW, $h, [System.Drawing.Imaging.PixelFormat]::Format32bppRgb)
  $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen(0, 0, 0, 0, $bmp.Size); $g.Dispose()
  $d = $bmp.LockBits([System.Drawing.Rectangle]::new(0, 0, $ScreenW, $h), "ReadOnly", $bmp.PixelFormat)
  $a = [byte[]]::new($d.Stride * $h); [System.Runtime.InteropServices.Marshal]::Copy($d.Scan0, $a, 0, $a.Length); $bmp.UnlockBits($d); $bmp.Dispose()
  , $a
}
function Ram([string]$When) {
  $all = @(Get-Process MacMode | Sort-Object { $_.Id -ne $script:Main.Id }) # önce ana süreç, sonra bekçi
  Write-Host ("  Bellek ({0}): {1}" -f $When, (($all | ForEach-Object { "{0:N0} MB (özel {1:N0})" -f ($_.WorkingSet64/1MB), ($_.PrivateMemorySize64/1MB) }) -join " + bekçi "))
}
# Mac Mode pencerelerinde adı verilen düğmenin ekrandaki ortası (erişilebilirlik ağacından)
function Find-Ui([string]$Name) {
  $A = [System.Windows.Automation.AutomationElement]
  $byPid = [System.Windows.Automation.PropertyCondition]::new($A::ProcessIdProperty, $script:Main.Id)
  $byName = [System.Windows.Automation.PropertyCondition]::new($A::NameProperty, $Name)
  foreach ($w in $A::RootElement.FindAll("Children", $byPid)) {
    $e = $w.FindFirst("Descendants", $byName)
    if ($e) { $r = $e.Current.BoundingRectangle; if ($r.Width -gt 0) { return @([int]($r.X + $r.Width/2), [int]($r.Y + $r.Height/2)) } }
  }
  throw "Arayüzde bulunamadı: $Name"
}
# Fareyi boş alana çekip Dock'un küçülmesini bekler; büyümüş Dock'ta ikon yerleri fareyle birlikte kayar
function Find-Dock([string]$Name) { [V]::Move([int]($ScreenW/2), 300); Start-Sleep -Milliseconds 700; Find-Ui $Name }
function Click-Ui([string]$Name) { $p = Find-Ui $Name; [V]::Click($p[0], $p[1]) }
# Menü çubuğunda (ekranın en üstü) bu adda bir öğe var mı?
function Bar-Has([string]$Name) {
  $A = [System.Windows.Automation.AutomationElement]
  $c = [System.Windows.Automation.AndCondition]::new([System.Windows.Automation.PropertyCondition]::new($A::ProcessIdProperty, $script:Main.Id), [System.Windows.Automation.PropertyCondition]::new($A::NameProperty, $Name))
  foreach ($e in $A::RootElement.FindAll("Descendants", $c)) { $r = $e.Current.BoundingRectangle; if ($r.Width -gt 0 -and $r.Bottom -le 40) { return $true } }
  $false
}
function Mac { Get-Process MacMode -EA 0 }
function Start-Mac([string[]]$A = @("--start")) {
  $sw = [Diagnostics.Stopwatch]::StartNew()
  $script:Main = Start-Process $Exe -ArgumentList $A -PassThru
  $ready = $null
  while ($sw.Elapsed.TotalSeconds -lt 40) {
    if (-not $ready) { [void][System.Threading.EventWaitHandle]::TryOpenExisting("Local\MacMode.Ready", [ref]$ready) }
    if ($ready -and $ready.WaitOne(50)) { $ready.Dispose(); return $sw.ElapsedMilliseconds }
    if ($script:Main.HasExited) { break }
    Start-Sleep -Milliseconds 50
  }
  throw "Mac Mode hazır olmadı"
}
function Wait-Gone { $sw = [Diagnostics.Stopwatch]::StartNew(); while ((Mac) -and $sw.Elapsed.TotalSeconds -lt 8) { Start-Sleep -Milliseconds 10 }; $sw.ElapsedMilliseconds }
function Compare-Restored([string]$How) {
  # Kayıtlı değerler yetmez: kullanıcının gördüğü masaüstü (resim, simge ve pencere yerleri) de aynı olmalı
  $sw = [Diagnostics.Stopwatch]::StartNew()
  do { $diff = [V]::Diff($script:BeforePixels, (Pixels)); $at = $sw.ElapsedMilliseconds; if ($diff -ge 0.3) { Start-Sleep -Milliseconds 100 } } while ($diff -ge 0.3 -and $at -lt 10000)
  Check "$How → ekran ilk hâliyle aynı" ($diff -lt 0.3) ("%{0:N2} fark, {1} ms sonra" -f $diff, $at); Shot "son-$How"
  if ($at -lt 1200) { Start-Sleep -Milliseconds (1200 - $at) }
  $now = State
  foreach ($k in $script:Before.Keys) { Check "$How → $k geri geldi" ("$($now[$k])" -eq "$($script:Before[$k])") "($($script:Before[$k]) / $($now[$k]))" }
}

try {
  $docs = [Environment]::GetFolderPath("MyDocuments"); New-Item -ItemType Directory -Force $docs | Out-Null
  $doc = Join-Path $docs "Bütçe 2027.txt"; "deneme" | Set-Content $doc
  Set-Service WSearch -StartupType Manual -EA 0; Start-Service WSearch -EA 0; Write-Host "Windows Search hizmeti: $((Get-Service WSearch -EA 0).Status)"
  $probe = Start-Process notepad -PassThru; Start-Sleep 3
  $probeWnd = (Get-Process notepad -EA 0 | Where-Object MainWindowHandle -ne 0 | Select-Object -First 1).MainWindowHandle
  # Ekranın sağından taşan pencere: Windows, çalışma alanı her değiştiğinde böyle pencereleri içeri çeker
  $edge = Start-Process notepad -PassThru; Start-Sleep 2; $edge.Refresh(); $edgeWnd = $edge.MainWindowHandle
  if ($edgeWnd -eq $probeWnd -or -not $edgeWnd) { throw "İkinci deneme penceresi açılamadı" }
  [void][V]::MoveWindow($edgeWnd, $ScreenW - 560, 200, 620, 300, $true)
  [void][V]::MoveWindow($probeWnd, 60, 0, 620, 420, $true); [void][V]::SetForegroundWindow($probeWnd); Start-Sleep 2
  $script:BeforePixels = Pixels
  $script:Before = State
  Write-Host "Başlangıç:"; $Before | Format-Table -Auto | Out-String | Write-Host
  Shot "0-once"

  Write-Host "1) Açılış"
  $ms = Start-Mac; Start-Sleep 2; $on = State; Shot "1-mac-mode"
  Check "Açılış" $true "$ms ms"
  Check "Menü çubuğunda etkin uygulama yazıyor" (Bar-Has "Notlar menüsü")
  Check "Görev çubuğu gizli" (-not $on.TaskbarVisible)
  Check "Duvar kağıdı uygulandı" ($on.Wallpaper -like "*MacMode*") $on.Wallpaper
  Check "İmleç uygulandı" ($on.Cursor -ne $Before.Cursor) "$($Before.Cursor) -> $($on.Cursor)"
  Check "Bildirim sesi uygulandı" ($on.NotifySound -like "*notification.wav") $on.NotifySound
  Check "Geri alma kaydı yazılmış" ($on.Session -and $on.RunOnce)
  Start-Sleep 6
  $proc = Get-Process -Id $Main.Id; $p = $proc; $c0 = $p.TotalProcessorTime.TotalMilliseconds; Start-Sleep 5; $p.Refresh()
  $cpu = ($p.TotalProcessorTime.TotalMilliseconds - $c0) / 50 / [Environment]::ProcessorCount
  Ram "boşta"
  Check "Boşta CPU ~%0" ($cpu -lt 1) ("%{0:N2}" -f $cpu)

  Write-Host "1b) Arayüz turu"
  Write-Host "  Pencere: $($Before.ProbeWindow) -> $([V]::Rect($probeWnd))"
  Write-Host "  Taşan pencere: $($Before.EdgeWindow) -> $([V]::Rect($edgeWnd))"
  Click-Ui "Apple menüsü"; Start-Sleep 1; Shot "tur-1-apple-menu"
  $p = Find-Ui "Düzenle"; [V]::Move($p[0], $p[1]); Start-Sleep 1; Shot "tur-2-duzenle-menusu"; [V]::Keys(0x1B); Start-Sleep -Milliseconds 400
  Click-Ui "Kontrol Merkezi"; Start-Sleep 1; Shot "tur-3-kontrol-merkezi"; [V]::Keys(0x1B); Start-Sleep -Milliseconds 400
  $p = Find-Ui "Apple menüsü"; [V]::Click($p[0], $p[1]); Start-Sleep -Milliseconds 600; [V]::Click($p[0] + 50, 52); Start-Sleep 5; Shot "tur-4-bu-mac-hakkinda"; [V]::Keys(0x1B); Start-Sleep -Milliseconds 400
  $p = Find-Dock "Çöp Sepeti"; [V]::Right($p[0], $p[1]); Start-Sleep 1; Shot "tur-5a-cop-menusu"; [V]::Keys(0x1B); Start-Sleep -Milliseconds 400
  $p = Find-Dock "Launchpad"; [V]::Move($p[0], $p[1]); Start-Sleep -Milliseconds 700; Shot "tur-5-dock"
  [V]::Click($p[0], $p[1]); Start-Sleep 3; Shot "tur-6-launchpad"; [V]::Keys(0x1B); Start-Sleep 1
  $p = Find-Dock "Çöp Sepeti"; [V]::Right($p[0], $p[1]); Start-Sleep 1; Shot "tur-7-dock-menusu"; [V]::Keys(0x1B); Start-Sleep -Milliseconds 400
  [void][V]::MoveWindow($probeWnd, 160, 140, 620, 420, $true); [void][V]::SetForegroundWindow($probeWnd); Start-Sleep 1; Shot "tur-8-trafik-isiklari"
  [V]::Keys(0x12, 0x20); Start-Sleep 1; [System.Windows.Forms.SendKeys]::SendWait("not"); Start-Sleep 2; Shot "tur-9-spotlight"
  [System.Windows.Forms.SendKeys]::SendWait("^a"); [System.Windows.Forms.SendKeys]::SendWait("butce"); Start-Sleep 2; Shot "tur-10-spotlight-dosya"; [V]::Keys(0x1B); Start-Sleep -Milliseconds 200; [V]::Keys(0x1B); Start-Sleep 1
  Click-Ui "Apple menüsü"; Start-Sleep -Milliseconds 800; Click-Ui "Mac Mode Ayarları…"; Start-Sleep 2; Shot "tur-11-ayarlar"
  Click-Ui "Duvar Kağıdı"; Start-Sleep 1; Click-Ui "Mavi Dalga"; Start-Sleep 3; Shot "tur-12-mavi-dalga"; [V]::Keys(0x1B); Start-Sleep 5
  Ram "tur sonrası"

  Write-Host "1c) Oyun kipi"
  $seen = [V]::Visible($Main.Id)
  # CreateNoWindow: -WindowStyle Hidden kullanılsaydı form da gizli açılırdı
  $si = [System.Diagnostics.ProcessStartInfo]::new("pwsh"); $si.CreateNoWindow = $true; $si.UseShellExecute = $false
  $si.ArgumentList.Add("-NoProfile"); $si.ArgumentList.Add("-Command")
  $si.ArgumentList.Add('Add-Type -AssemblyName System.Windows.Forms; $f = [System.Windows.Forms.Form]::new(); $f.Text = "Oyun"; $f.FormBorderStyle = "None"; $f.BackColor = "DarkGreen"; $f.StartPosition = "Manual"; $f.Bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds; $f.Add_Shown({ $f.Activate() }); $f.ShowDialog()')
  [V]::Keys(0x12); $game = [System.Diagnostics.Process]::Start($si)
  Start-Sleep 6; Shot "oyun-1-tam-ekran"
  Check "Tam ekranda katman gizli" ([V]::Visible($Main.Id) -eq 0) "($seen -> $([V]::Visible($Main.Id)) pencere)"
  $p = $proc; $p.Refresh(); $c0 = $p.TotalProcessorTime.TotalMilliseconds; Start-Sleep 5; $p.Refresh()
  Check "Oyun sırasında CPU 0" (($p.TotalProcessorTime.TotalMilliseconds - $c0) -lt 20) "$($p.TotalProcessorTime.TotalMilliseconds - $c0) ms / 5 sn"
  Ram "oyun"
  Stop-Process -Id $game.Id -Force; Start-Sleep 2; Shot "oyun-2-sonra"
  Check "Oyundan sonra katman geri geldi" ([V]::Visible($Main.Id) -ge 2) "$([V]::Visible($Main.Id)) pencere"
  [void][V]::MoveWindow($probeWnd, 60, 28, 620, 420, $true); Start-Sleep 1 # ölçülen yer: çıkışta eski konumuna dönmeli

  Write-Host "2) Ctrl+Shift+Alt+W"
  [V]::Emergency(); $t = Wait-Gone
  Check "1 saniye içinde kapandı" ($t -lt 1000) "$t ms"; Shot "2-geri-dondu"; Compare-Restored "Kısayol"

  Write-Host "3) Görev Yöneticisi'nden zorla sonlandırma"
  [void](Start-Mac @("--no-boot")); Stop-Process -Id $Main.Id -Force; $t = Wait-Gone
  Check "Bekçi devraldı" ($t -lt 6000) "$t ms"; Compare-Restored "Çökme"

  Write-Host "4) Yalnızca ana ekran kipi"
  $file = "$env:LOCALAPPDATA\MacMode\settings.json"; $keep = Get-Content $file -Raw
  $keep -replace '"Monitors": "All"', '"Monitors": "Primary"' | Set-Content $file
  [void](Start-Mac @("--start", "--no-boot")); Start-Sleep 3; $on = State; Shot "4-ana-ekran-kipi"
  Check "Görev çubuğu gizli" (-not $on.TaskbarVisible)
  Check "Menü çubuğunda etkin uygulama yazıyor (animasyonsuz)" (Bar-Has "Notlar menüsü")
  Check "Çalışma alanı ayarlandı" ($on.WorkArea -like "{X=0,Y=28,*Height=$($ScreenH - 28 - 76)}") $on.WorkArea
  Start-Process $Exe; $t = Wait-Gone # ikinci çift tık = Windows'a dön
  Check "İkinci çift tık kapattı" ($t -lt 3000) "$t ms"; Compare-Restored "Ana ekran"; Set-Content $file $keep
}
catch { $script:Failed++; Write-Host "::error::$_" }
finally {
  Get-Process notepad -EA 0 | Stop-Process -Force
  if ($doc) { Remove-Item $doc -EA 0 }
  if (Mac) { Shot "hata"; & $Exe --exit; [void](Wait-Gone); Stop-Process -Name MacMode -Force -EA 0; & $Exe --restore }
  if (Test-Path $LogFile) { Copy-Item $LogFile "$Shots\log.txt"; Write-Host "--- log.txt"; Get-Content $LogFile | Select-Object -Last 60 | Write-Host }
}
if ($Failed) { Write-Host "$Failed doğrulama başarısız"; exit 1 }
Write-Host "Tüm doğrulamalar geçti."
