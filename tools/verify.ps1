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
  [DllImport("user32", EntryPoint="GetWindowThreadProcessId")] public static extern uint Pid(IntPtr h, out uint pid);
  delegate bool EP(IntPtr h, IntPtr l);
  [DllImport("user32")] static extern bool EnumWindows(EP p, IntPtr l);
  [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  // Sürecin görünen ve alanı olan pencere sayısı
  public static int Visible(uint pid) { int n = 0; EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); R r; if (p == pid && IsWindowVisible(h) && GetWindowRect(h, out r) && r.r - r.l > 40 && r.b - r.t > 10) n++; return true; }, IntPtr.Zero); return n; }
  [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
  // İki görüntü arasında gözle ayırt edilir biçimde farklı piksellerin yüzdesi (BGRA)
  public static double Diff(byte[] a, byte[] b) { int n = 0; for (int i = 0; i < a.Length; i += 4) if (Math.Abs(a[i]-b[i]) > 24 || Math.Abs(a[i+1]-b[i+1]) > 24 || Math.Abs(a[i+2]-b[i+2]) > 24) n++; return 400.0 * n / a.Length; }
  [DllImport("user32")] public static extern bool IsIconic(IntPtr h);
  [DllImport("user32")] public static extern bool IsHungAppWindow(IntPtr h);
  public static int Cloaked(IntPtr h) { int c; DwmInt(h, 14, out c, 4); return c; }
  [DllImport("user32")] public static extern bool IsZoomed(IntPtr h);
  [DllImport("user32")] public static extern bool IsWindow(IntPtr h);
  [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32")] static extern IntPtr GetWindow(IntPtr h, uint c);
  [DllImport("user32", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32")] static extern IntPtr GetWindowLongPtrW(IntPtr h, int i);
  [DllImport("user32")] static extern bool SystemParametersInfo(uint a, uint p, IntPtr v, uint f);
  [DllImport("user32")] static extern bool SystemParametersInfo(uint a, uint p, ref int v, uint f);
  [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out R r, int s);
  public static R Frame(IntPtr h) { R r; if (DwmGetWindowAttribute(h, 9, out r, 16) != 0) GetWindowRect(h, out r); return r; }
  public static string Class(IntPtr h) { var s = new StringBuilder(256); GetClassName(h, s, 256); return s.ToString(); }
  public static string Text(IntPtr h) { var s = new StringBuilder(256); GetWindowText(h, s, 256); return s.ToString(); }
  public static bool Animations(int on) { int v = 0; SystemParametersInfo(0x1042, 0, ref v, 0); if (on >= 0) SystemParametersInfo(0x1043, 0, (IntPtr)on, 0); return v != 0; }
  // Pencerenin hemen üstündeki Mac düğmesi örtüsü (yoksa sıfır)
  public static IntPtr Buttons(IntPtr h) { for (var p = GetWindow(h, 3); p != IntPtr.Zero; p = GetWindow(p, 3)) { if (!IsWindowVisible(p)) continue; return Class(p) == "MacModeButtons" ? p : IntPtr.Zero; } return IntPtr.Zero; }
  public static bool Topmost(IntPtr h) { return ((long)GetWindowLongPtrW(h, -20) & 8) != 0; }
  public static IntPtr Find(string title, uint pid) { IntPtr f = IntPtr.Zero; EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h) && Text(h) == title) { f = h; return false; } return true; }, IntPtr.Zero); return f; }
  // Başlığı olan, görünen uygulama pencereleri
  public static IntPtr[] Apps() { var l = new System.Collections.Generic.List<IntPtr>(); EnumWindows((h, _) => { R r = Frame(h); int c; DwmInt(h, 14, out c, 4); if (IsWindowVisible(h) && !IsIconic(h) && c == 0 && Text(h) != "" && r.r - r.l > 200 && r.b - r.t > 80 && ((long)GetWindowLongPtrW(h, -16) & 0xC80000) == 0xC80000) l.Add(h); return true; }, IntPtr.Zero); return l.ToArray(); }
  [DllImport("dwmapi", EntryPoint="DwmGetWindowAttribute")] static extern int DwmInt(IntPtr h, int a, out int r, int s);
  public static void Drag(int x, int y, int dx, int dy) { Move(x, y); System.Threading.Thread.Sleep(150); mouse_event(2,0,0,0,UIntPtr.Zero); System.Threading.Thread.Sleep(150); for (int i = 1; i <= 10; i++) { SetCursorPos(x + dx*i/10, y + dy*i/10); mouse_event(1,0,0,0,UIntPtr.Zero); System.Threading.Thread.Sleep(25); } System.Threading.Thread.Sleep(100); mouse_event(4,0,0,0,UIntPtr.Zero); }
  // Windows, son girdiyi alan sürece öne getirme hakkı verir: etkisiz bir tuş yeter
  public static bool Front(IntPtr h) { for (int i = 0; i < 6; i++) { keybd_event(0xE8, 0, 0, UIntPtr.Zero); keybd_event(0xE8, 0, 2, UIntPtr.Zero); System.Threading.Thread.Sleep(60); SetForegroundWindow(h); System.Threading.Thread.Sleep(60); if (GetForegroundWindow() == h) return true; } return false; }
  public static string Order(IntPtr h) { var s = new StringBuilder(); int n = 0; for (var p = GetWindow(h, 3); p != IntPtr.Zero && n < 8; p = GetWindow(p, 3), n++) { R r = Frame(p); s.Append(Class(p) + (IsWindowVisible(p) ? "+" : "-") + r.l + "," + r.t + "," + r.r + "," + r.b + " | "); } return s.ToString(); }
  public static void Key(byte k, bool down) { keybd_event(k, 0, down ? 0u : 2u, UIntPtr.Zero); }
  public static string Wallpaper() { var s = new StringBuilder(1024); SystemParametersInfo(0x73, 1024, s, 0); return s.ToString(); }
  public static int BarState() { var d = new ABD(); d.cb = Marshal.SizeOf(d); return (int)SHAppBarMessage(4, ref d); }
  [DllImport("user32")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
  public static void Close(IntPtr h) { PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); }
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
  Save-Shot $bmp $Name; $g.Dispose(); $bmp.Dispose()
}
function Save-Shot($bmp, [string]$Name) {
  $bmp.Save("$Shots\$Name.png")
  if ($env:LOG_SHOTS) {
    # Görüntüyü iş günlüğüne de yaz (yapıt deposuna erişilemeyen ortamlar için)
    $jpg = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq "image/jpeg"
    $ep = [System.Drawing.Imaging.EncoderParameters]::new(1); $ep.Param[0] = [System.Drawing.Imaging.EncoderParameter]::new([System.Drawing.Imaging.Encoder]::Quality, [long]72)
    $ms = [IO.MemoryStream]::new(); $bmp.Save($ms, $jpg, $ep)
    Write-Host "SHOT:$Name`:$([Convert]::ToBase64String($ms.ToArray()))"
  }
}
# Penceredeki 1., 2., 3. Mac düğmesinin ortası. Sıradan başlıkta solda, kendi başlığını çizen uygulamada sağdadır.
function Light($Wnd, [int]$I) {
  $o = [V]::Buttons($Wnd); if ($o -eq 0) { throw "Mac düğmesi yok: $([V]::Text($Wnd)) üstündekiler: $([V]::Order($Wnd))" }
  $b = [V]::Frame($o); $f = [V]::Frame($Wnd); $left = ($b.l - $f.l) -lt 20
  $x = if ($left) { $b.l + 20 + 22 * $I } else { $b.r - 21 - 22 * (2 - $I) }
  @($x, [int](($b.t + $b.b) / 2))
}
function Wait-For([scriptblock]$Test, [int]$Ms = 3000) { $sw = [Diagnostics.Stopwatch]::StartNew(); while ($sw.ElapsedMilliseconds -lt $Ms) { if (& $Test) { return $true }; Start-Sleep -Milliseconds 40 }; $false }
# Animasyonu kare kare yakalar; dosyaya yazma sonraya kalır ki kareler gecikmesin
function Film([string]$Name, [int]$Count, [int]$Every, [scriptblock]$Do) {
  $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds; $frames = @(); $sw = [Diagnostics.Stopwatch]::StartNew()
  & $Do
  for ($i = 0; $i -lt $Count; $i++) {
    while ($sw.ElapsedMilliseconds -lt $Every * ($i + 1)) { Start-Sleep -Milliseconds 5 }
    $f = [System.Drawing.Bitmap]::new($b.Width, $b.Height); $g = [System.Drawing.Graphics]::FromImage($f); $g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size); $g.Dispose(); $frames += $f
  }
  # Tek görüntüde yan yana küçük kareler
  $cols = 3; $w = 560; $h = [int]($w * $b.Height / $b.Width); $rows = [Math]::Ceiling($Count / $cols)
  $sheet = [System.Drawing.Bitmap]::new($cols * $w, $rows * $h); $g = [System.Drawing.Graphics]::FromImage($sheet); $g.InterpolationMode = "HighQualityBicubic"
  for ($i = 0; $i -lt $Count; $i++) { $g.DrawImage($frames[$i], ($i % $cols) * $w, [Math]::Floor($i / $cols) * $h, $w - 4, $h - 4); $frames[$i].Dispose() }
  $g.Dispose(); Save-Shot $sheet $Name; $sheet.Dispose()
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
# Not Defteri açar ve penceresini verir. Windows 11'de tüm pencereler tek süreçtedir; sürece değil pencereye bakılır.
function Notes { @([V]::Apps() | Where-Object { [V]::Class($_) -eq "Notepad" }) }
function New-Note([string]$File) {
  $old = Notes; if ($File) { Start-Process notepad "`"$File`"" } else { Start-Process notepad }
  # Yeni kurulmuş Windows 11'de ilk açılış yarım dakika sürebilir
  [void](Wait-For { @(Notes | Where-Object { $_ -notin $old -or ($File -and [V]::Text($_) -like "*$([IO.Path]::GetFileNameWithoutExtension($File))*") }).Count -gt 0 } 45000); Start-Sleep 2
  $w = Notes | Where-Object { $_ -notin $old } | Select-Object -First 1
  if (-not $w) { $w = Notes | Where-Object { $File -and [V]::Text($_) -like "*$([IO.Path]::GetFileNameWithoutExtension($File))*" } | Select-Object -First 1; $script:NoteTab = [bool]$w } else { $script:NoteTab = $false } # Windows 11: açık pencerede yeni sekme
  if (-not $w) { Shot "not-defteri-yok"; throw "Not Defteri penceresi açılamadı" }
  $w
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
  [V]::Move($ScreenW - 12, $ScreenH - 90); Start-Sleep -Milliseconds 300 # ipucu balonu ve vurgu karşılaştırmaya girmesin
  $sw = [Diagnostics.Stopwatch]::StartNew()
  do { $diff = [V]::Diff($script:BeforePixels, (Pixels)); $at = $sw.ElapsedMilliseconds; if ($diff -ge 0.3) { Start-Sleep -Milliseconds 100 } } while ($diff -ge 0.3 -and $at -lt 10000)
  Check "$How → ekran ilk hâliyle aynı" ($diff -lt 0.3) ("%{0:N2} fark, {1} ms sonra" -f $diff, $at); Shot "son-$How"
  if ($at -lt 1200) { Start-Sleep -Milliseconds (1200 - $at) }
  $now = State
  foreach ($k in $script:Before.Keys) { Check "$How → $k geri geldi" ("$($now[$k])" -eq "$($script:Before[$k])") "($($script:Before[$k]) / $($now[$k]))" }
}

try {
  $docs = [Environment]::GetFolderPath("MyDocuments"); New-Item -ItemType Directory -Force $docs | Out-Null
  $doc = Join-Path $docs "Bütçe 2027.txt"; "Golden Gate 27 metin denemesi" | Set-Content $doc
  Set-Service WSearch -StartupType Manual -EA 0; Start-Service WSearch -EA 0; Write-Host "Windows Search hizmeti: $((Get-Service WSearch -EA 0).Status)"
  [V]::Keys(0x1B); Start-Sleep 1 # ilk oturumda kendiliğinden açılan Başlat menüsü kapansın
  $probeWnd = New-Note
  # Ekranın sağından taşan pencere: Windows, çalışma alanı her değiştiğinde böyle pencereleri içeri çeker
  $edgeWnd = New-Note
  if ($edgeWnd -eq $probeWnd -or -not $edgeWnd) { throw "İkinci deneme penceresi açılamadı" }
  [void][V]::MoveWindow($edgeWnd, $ScreenW - 560, 200, 620, 300, $true)
  [void][V]::MoveWindow($probeWnd, 60, 0, 620, 420, $true); [void][V]::Front($probeWnd); [V]::Move($ScreenW - 12, $ScreenH - 90); Start-Sleep 2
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
  Check "Geri alma kaydı yazılmış" $on.Session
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
  [void][V]::MoveWindow($probeWnd, 160, 140, 620, 420, $true); [void][V]::Front($probeWnd); Start-Sleep 1; Shot "tur-8-trafik-isiklari"
  [V]::Keys(0x12, 0x20); Start-Sleep 1; [System.Windows.Forms.SendKeys]::SendWait("not"); Start-Sleep 2; Shot "tur-9-spotlight"
  [System.Windows.Forms.SendKeys]::SendWait("^a"); [System.Windows.Forms.SendKeys]::SendWait("butce"); Start-Sleep 2; Shot "tur-10-spotlight-dosya"; [V]::Keys(0x1B); Start-Sleep -Milliseconds 200; [V]::Keys(0x1B); Start-Sleep 1
  Click-Ui "Apple menüsü"; Start-Sleep -Milliseconds 800; Click-Ui "Mac Mode Ayarları…"; Start-Sleep 2; Shot "tur-11-ayarlar"
  Click-Ui "Duvar Kağıdı"; Start-Sleep 1; Click-Ui "Mavi Dalga"; Start-Sleep 3; Shot "tur-12-mavi-dalga"; Click-Ui "Altın Kapı"; Start-Sleep 3; Shot "tur-13-altin-kapi"; [V]::Keys(0x1B); Start-Sleep 5
  Ram "tur sonrası"

  Write-Host "1b2) Siri, Spotlight, Görsel Zeka ve Liquid Glass"
  function Type-Text([string]$T) { [System.Windows.Forms.SendKeys]::SendWait($T); Start-Sleep -Milliseconds 400 }
  function Siri-Ask([string]$T) { Type-Text $T; [V]::Keys(0x0D); Start-Sleep -Milliseconds 1500 }
  $history = "$env:LOCALAPPDATA\MacMode\siri.json"
  Click-Ui "Siri"; Start-Sleep 1; Check "Siri paneli açıldı" ([V]::Find("Siri", $Main.Id) -ne 0); Shot "siri-1-panel"
  Siri-Ask "saat kac"; Siri-Ask "250'nin yuzde 18'i kac"; Siri-Ask "dunyanin en yuksek dagi hangisi"; Shot "siri-2-sohbet"
  $h = if (Test-Path $history) { Get-Content $history -Raw } else { "" }
  Check "Siri yanıtladı" ($h -match "Saat \d\d:\d\d" -and $h -match '"45"') $(if ($h.Length -lt 60) { $h })
  Siri-Ask "koyu moda gec"; Start-Sleep 1; Shot "siri-3-koyu"; Click-Ui "Kontrol Merkezi"; Start-Sleep 1; Shot "siri-4-koyu-kontrol-merkezi"; [V]::Keys(0x1B); Start-Sleep 1
  Click-Ui "Siri uygulamasında aç"; Start-Sleep 2; Shot "siri-5-uygulama"; Siri-Ask "acik moda gec"; Start-Sleep 1; Shot "siri-6-uygulama-acik"; $open = @(Notes).Count; Siri-Ask "not defterini ac"; Check "Siri Not Defteri'ni açtı" (Wait-For { @(Notes).Count -gt $open } 15000); Start-Sleep 2; Shot "siri-7-uygulama-acti"
  $sw7 = [V]::Find("Siri", $Main.Id); if ($sw7 -ne 0) { [void][V]::Front($sw7); [V]::Keys(0x1B); Start-Sleep 1 }
  Check "Siri penceresi kapandı" ([V]::Find("Siri", $Main.Id) -eq 0)
  [V]::Keys(0x12, 0x20); Start-Sleep 1; Shot "spotlight-1-bos"; Type-Text "bugun gunlerden ne"; Shot "spotlight-2-siriye-sor"; [V]::Keys(0x0D); Start-Sleep 2; Shot "spotlight-3-siri-yaniti"
  Check "Spotlight Siri'ye sordu" ((Get-Content $history -Raw) -match "Bugün \d+"); [V]::Keys(0x1B); Start-Sleep 1
  $nw = New-Note $doc; [void][V]::MoveWindow($nw, 120, 160, 620, 300, $true); [void][V]::Front($nw); Start-Sleep 1
  Set-Clipboard "bos"; 
  foreach ($try in 1..3) {
    try { Click-Ui "Görünüm"; Start-Sleep -Milliseconds 700; Click-Ui "Görsel Zeka…" } catch { Write-Host "  [BİLGİ] $try. deneme: menü kapandı" }
    if (Wait-For { [V]::Find("Görsel Zeka", $Main.Id) -ne 0 } 6000) { break }
    Write-Host "  [BİLGİ] $try. deneme: Görsel Zeka açılmadı, öndeki: $([V]::Text([V]::GetForegroundWindow()))"
  }
  Check "Görsel Zeka açıldı" ([V]::Find("Görsel Zeka", $Main.Id) -ne 0) "$try. deneme"; Start-Sleep 1
  $f = [V]::Frame($nw); [V]::Drag($f.l + 4, $f.t + 34, 420, 110); Start-Sleep 3; Shot "gorsel-zeka-1-secim"
  Click-Ui "Metni Kopyala"; Start-Sleep 1; Shot "gorsel-zeka-2-bildirim"; $clip = Get-Clipboard -Raw
  if ($clip -eq "bos") { Write-Host "  [BİLGİ] Bu Windows'ta metin tanıma dili yok ya da metin okunamadı" } else { Check "Görsel Zeka ekrandaki metni okudu" ($clip -match "Golden") $clip }
  if ([V]::Find("Görsel Zeka", $Main.Id) -ne 0) { [V]::Keys(0x1B); Start-Sleep 1 }; Check "Görsel Zeka kapandı" ([V]::Find("Görsel Zeka", $Main.Id) -eq 0)
  if ($NoteTab) { [void][V]::Front($nw); [V]::Keys(0x11, 0x57); Start-Sleep 1; if ($nw -eq $probeWnd) { [void][V]::MoveWindow($nw, 60, 28, 620, 420, $true) } } else { [V]::Close($nw) }; Start-Sleep 1
  Click-Ui "Apple menüsü"; Start-Sleep -Milliseconds 800; Click-Ui "Mac Mode Ayarları…"; Start-Sleep 2; $st = [V]::Find("Mac Mode Ayarları", $Main.Id); $r = [V]::Frame($st)
  $A = [System.Windows.Automation.AutomationElement]; $win = $A::FromHandle($st); $tab = $win.FindFirst("Descendants", [System.Windows.Automation.PropertyCondition]::new($A::NameProperty, "Görünüm")).Current.BoundingRectangle
  [V]::Click([int]($tab.X + 40), [int]($tab.Y + $tab.Height/2)); Start-Sleep 1; Shot "cam-1-ayar"
  $g = $win.FindFirst("Descendants", [System.Windows.Automation.PropertyCondition]::new($A::NameProperty, "Liquid Glass")); Write-Host "  Liquid Glass sürgüsü: $($g.Current.ControlType.ProgrammaticName) $($g.Current.BoundingRectangle)"
  foreach ($step in @(@("saydam", 0.0), @("renkli", 1.0), @("orta", 0.5))) {
    $b = ($win.FindAll("Descendants", [System.Windows.Automation.PropertyCondition]::new($A::NameProperty, "Liquid Glass")) | Where-Object { $_.Current.ControlType -eq [System.Windows.Automation.ControlType]::Button } | ForEach-Object { $_.Current.BoundingRectangle } | Select-Object -First 1)
    if (-not $b) { Write-Host "  [BİLGİ] Sürgü erişilebilirlik ağacında yok"; break }
    [V]::Click([int]($b.X + 12 + ($b.Width - 24) * $step[1]), [int]($b.Y + $b.Height/2)); Start-Sleep 2; Shot "cam-2-$($step[0])"
    $s = Get-Content "$env:LOCALAPPDATA\MacMode\settings.json" -Raw | ConvertFrom-Json; Check "Cam sürgüsü: $($step[0])" ([Math]::Abs($s.GlassTint - $step[1]) -lt .06) $s.GlassTint
  }
  [V]::Keys(0x1B); Start-Sleep 1; Notes | Where-Object { $_ -ne $probeWnd -and $_ -ne $edgeWnd } | ForEach-Object { [V]::Close($_) }
  [void][V]::Front($probeWnd); Start-Sleep 4; Ram "Siri ve Görsel Zeka sonrası"

  Write-Host "1ba) Mac pencere düğmeleri"
  $anim = [V]::Animations(1)
  Start-Process explorer "C:\"; Start-Process "ms-settings:about"
  $edgeExe = "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe"
  if (Test-Path $edgeExe) { Start-Process $edgeExe "--no-first-run --no-default-browser-check about:blank" }
  Start-Sleep 9; Shot "dugme-1-cok-pencere"
  foreach ($w in [V]::Apps()) {
    [uint32]$wp = 0; [void][V]::Pid($w, [ref]$wp); if ($wp -eq $Main.Id) { continue }
    [void][V]::Front($w); $sw = [Diagnostics.Stopwatch]::StartNew(); [void](Wait-For { [V]::Buttons($w) -ne 0 } 6000); $late = $sw.ElapsedMilliseconds; Start-Sleep -Milliseconds 900
    $o = [V]::Buttons($w); $f = [V]::Frame($w); $b = [V]::Frame($o)
    Check "Mac düğmeleri: $([V]::Text($w)) [$([V]::Class($w))]" ($o -ne 0 -and -not [V]::Topmost($o)) "pencere $($f.l),$($f.t),$($f.r),$($f.b) örtü $($b.l),$($b.t),$($b.r),$($b.b) öndeki: $([V]::GetForegroundWindow() -eq $w), $late ms"
    Shot ("dugme-2-" + [V]::Class($w)).Replace(".", "").Replace("#", "")
  }
  $tw = New-Note
  [void][V]::MoveWindow($tw, 300, 160, 560, 380, $true); $front = [V]::Front($tw); Start-Sleep 1; Shot "dugme-2b-ucuncu"
  Write-Host "  Üçüncü pencere: öndeki $front, donmuş $([V]::IsHungAppWindow($tw)), simge $([V]::IsIconic($tw)), örtülü $([V]::Cloaked($tw)), $([V]::Order($tw))"
  $f = [V]::Frame($tw); [V]::Drag($f.l + 360, $f.t + 15, 90, 60); Start-Sleep -Milliseconds 500; $n = [V]::Frame($tw)
  Check "Başlıktan sürükleme" (($n.l - $f.l) -eq 90 -and ($n.t - $f.t) -eq 60) "$($n.l - $f.l),$($n.t - $f.t)"
  $p = Light $tw 2; [V]::Move($p[0], $p[1]); Start-Sleep -Milliseconds 300; Shot "dugme-3-uzerinde"; Start-Sleep 1; Shot "dugme-4-yerlestirme-menusu"; [V]::Keys(0x1B); Start-Sleep -Milliseconds 400
  [V]::Click($p[0], $p[1]); Check "Yeşil: büyüttü" (Wait-For { [V]::IsZoomed($tw) }); Start-Sleep 1; Shot "dugme-5-buyutulmus"
  $p = Light $tw 2; [V]::Click($p[0], $p[1]); Check "Yeşil: eski boyuna döndü" (Wait-For { -not [V]::IsZoomed($tw) }); Start-Sleep 1
  $before3 = [V]::Rect($tw); $p = Light $tw 1
  Film "animasyon-1-cin-kucultme" 9 85 { [V]::Click($p[0], $p[1]) }
  Check "Sarı: küçülttü" (Wait-For { [V]::IsIconic($tw) }); Start-Sleep 1
  $p = Find-Dock "Notlar"; [V]::Click($p[0], $p[1]); Start-Sleep -Milliseconds 500; if ([V]::IsIconic($tw)) { Start-Sleep -Milliseconds 400; [V]::Click($p[0], $p[1]) }
  Check "Dock'tan geri açıldı" (Wait-For { -not [V]::IsIconic($tw) }) "$before3 / $([V]::Rect($tw))"; Start-Sleep 1; Shot "dugme-6-geri-acildi"
  [void][V]::Front($tw); Start-Sleep 1; $p = Light $tw 0; [V]::Click($p[0], $p[1])
  Check "Kırmızı: kapattı" (Wait-For { -not [V]::IsWindow($tw) })

  Write-Host "1bb) Klavye ve Mission Control"
  Film "animasyon-2-win-launchpad" 6 90 { [V]::Keys(0x5B) }
  $lp = [V]::Find("Launchpad", $Main.Id); Check "Win tuşu Launchpad açtı" ($lp -ne 0 -and [V]::GetForegroundWindow() -eq $lp) "öndeki: $([V]::Class([V]::GetForegroundWindow())) $([V]::Text([V]::GetForegroundWindow()))"
  [System.Windows.Forms.SendKeys]::SendWait("not"); Start-Sleep 1; Shot "klavye-1-launchpad-arama"; [V]::Keys(0x5B); Start-Sleep 1
  Check "Win tuşu Launchpad'i kapattı" ([V]::Find("Launchpad", $Main.Id) -eq 0)
  Film "animasyon-3-mission-control" 6 90 { [V]::Keys(0x5B, 0x09) }
  Start-Sleep 1; $mc = [V]::Find("Mission Control", $Main.Id); Check "Win+Tab Mission Control açtı" ($mc -ne 0); [V]::Move(500, 400); Start-Sleep -Milliseconds 300; Shot "klavye-2-mission-control"
  [V]::Click(500, 400); Start-Sleep 1; Check "Mission Control kapandı" ([V]::Find("Mission Control", $Main.Id) -eq 0) "öndeki: $([V]::Text([V]::GetForegroundWindow()))"
  $was = [V]::GetForegroundWindow(); [V]::Key(0x12, $true); [V]::Keys(0x09); Start-Sleep -Milliseconds 700; Shot "klavye-3-alt-tab"
  Check "Alt+Tab uygulama değiştirici" ([V]::Find("Uygulama değiştirici", $Main.Id) -ne 0); [V]::Key(0x12, $false); Start-Sleep 1
  Check "Alt bırakınca öteki uygulamaya geçti" ([V]::GetForegroundWindow() -ne $was) "$([V]::Text($was)) -> $([V]::Text([V]::GetForegroundWindow()))"
  [V]::Keys(0x11, 0x1B); Start-Sleep 1; Check "Ctrl+Esc Launchpad açtı" ([V]::Find("Launchpad", $Main.Id) -ne 0); [V]::Keys(0x1B); Start-Sleep 1
  Click-Ui "Tarih ve saat"; Start-Sleep 1; Shot "klavye-4-bildirim-merkezi"; [V]::Keys(0x1B); Start-Sleep 1
  $proc.Refresh(); $c0 = $proc.TotalProcessorTime.TotalMilliseconds; Start-Sleep 5; $proc.Refresh(); $cpu = ($proc.TotalProcessorTime.TotalMilliseconds - $c0) / 50 / [Environment]::ProcessorCount
  Check "Çok pencere açıkken CPU ~%0" ($cpu -lt 1) ("%{0:N2}" -f $cpu); Ram "çok pencere"
  foreach ($w in [V]::Apps()) { if ([V]::Class($w) -in "CabinetWClass", "ApplicationFrameWindow", "Chrome_WidgetWin_1") { [void][V]::Front($w); Start-Sleep -Milliseconds 500; $p = Light $w 0; [V]::Click($p[0], $p[1]); Start-Sleep -Milliseconds 900 } }
  Check "Açılan pencereler kırmızı düğmeyle kapandı" (-not ([V]::Apps() | Where-Object { [V]::Class($_) -in "CabinetWClass", "ApplicationFrameWindow", "Chrome_WidgetWin_1" }))
  [void][V]::Animations([int]$anim); [void][V]::Front($probeWnd); Start-Sleep 1

  Write-Host "1bc) Açıkken gelen geri yükleme isteği"
  Start-Process $Exe "--restore" -Wait; Start-Sleep 1; $on = State
  Check "Açık Mac Mode bozulmadı" ($on.Wallpaper -like "*MacMode*" -and -not $on.TaskbarVisible -and $on.Session -and $on.Cursor -ne $Before.Cursor)
  Check "Oturum açılışı kaydı yerinde" $on.RunOnce # Windows oturum açılışında tüketmiş olsa bile dakika başında yeniden yazılır

  Write-Host "1c) Oyun kipi"
  $seen = [V]::Visible($Main.Id)
  # CreateNoWindow: -WindowStyle Hidden kullanılsaydı form da gizli açılırdı
  $si = [System.Diagnostics.ProcessStartInfo]::new("pwsh"); $si.CreateNoWindow = $true; $si.UseShellExecute = $false
  $si.ArgumentList.Add("-NoProfile"); $si.ArgumentList.Add("-Command")
  $si.ArgumentList.Add('Add-Type -AssemblyName System.Windows.Forms; $f = [System.Windows.Forms.Form]::new(); $f.Text = "Oyun"; $f.FormBorderStyle = "None"; $f.BackColor = "DarkGreen"; $f.StartPosition = "Manual"; $f.Bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds; $f.Add_Shown({ $f.Activate() }); $f.ShowDialog()')
  [V]::Keys(0x12); $game = [System.Diagnostics.Process]::Start($si)
  Start-Sleep 6; Shot "oyun-1-tam-ekran"
  Write-Host "  Öndeki: $([V]::Text([V]::GetForegroundWindow()))"
  Check "Tam ekranda katman gizli" ([V]::Visible($Main.Id) -eq 0) "($seen -> $([V]::Visible($Main.Id)) pencere)"
  $p = $proc; $p.Refresh(); $c0 = $p.TotalProcessorTime.TotalMilliseconds; Start-Sleep 5; $p.Refresh()
  Check "Oyun sırasında CPU 0" (($p.TotalProcessorTime.TotalMilliseconds - $c0) -lt 20) "$($p.TotalProcessorTime.TotalMilliseconds - $c0) ms / 5 sn"
  Ram "oyun"
  Stop-Process -Id $game.Id -Force; Start-Sleep 2; Shot "oyun-2-sonra"
  Check "Oyundan sonra katman geri geldi" ([V]::Visible($Main.Id) -ge 2) "$([V]::Visible($Main.Id)) pencere"
  [void][V]::Front($edgeWnd); [void][V]::Front($probeWnd) # denemeler pencere sırasını karıştırdı: başlangıçtaki sıraya dön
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
  Get-Process notepad -EA 0 | Stop-Process -Force; if ($null -ne $anim) { [void][V]::Animations([int]$anim) }
  if ($doc) { Remove-Item $doc -EA 0 }
  if (Mac) { Shot "hata"; & $Exe --exit; [void](Wait-Gone); Stop-Process -Name MacMode -Force -EA 0; & $Exe --restore }
  if (Test-Path $LogFile) { Copy-Item $LogFile "$Shots\log.txt"; Write-Host "--- log.txt"; Get-Content $LogFile | Select-Object -Last 60 | Write-Host }
}
if ($Failed) { Write-Host "$Failed doğrulama başarısız"; exit 1 }
Write-Host "Tüm doğrulamalar geçti."
