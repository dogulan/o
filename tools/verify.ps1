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
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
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
  public static string Wallpaper() { var s = new StringBuilder(1024); SystemParametersInfo(0x73, 1024, s, 0); return s.ToString(); }
  public static int BarState() { var d = new ABD(); d.cb = Marshal.SizeOf(d); return (int)SHAppBarMessage(4, ref d); }
  public static void Emergency() { byte[] k = {0x11,0x10,0x12,0x57}; foreach (var x in k) keybd_event(x,0,0,UIntPtr.Zero); Array.Reverse(k); foreach (var x in k) keybd_event(x,0,2,UIntPtr.Zero); }
}
"@
[void][V]::SetProcessDpiAwarenessContext([IntPtr]-4)
$Session = "$env:LOCALAPPDATA\MacMode\session.json"; $LogFile = "$env:LOCALAPPDATA\MacMode\log.txt"
$script:Failed = 0
$SW = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Width; $SH = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Height

function State {
  [ordered]@{
    TaskbarVisible = [V]::IsWindowVisible([V]::FindWindow("Shell_TrayWnd", $null))
    TaskbarState   = [V]::BarState()
    Wallpaper      = [V]::Wallpaper()
    WorkArea       = [string][System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    NotifySound    = (Get-Item "HKCU:\AppEvents\Schemes\Apps\.Default\Notification.Default\.Current" -EA 0)?.GetValue("")
    RunOnce        = [bool](Get-ItemProperty "HKCU:\Software\Microsoft\Windows\CurrentVersion\RunOnce" -EA 0).MacModeRestore
    Session        = Test-Path $Session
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
function Ram([string]$When) {
  $all = Get-Process MacMode; $all.Refresh()
  Write-Host ("  Bellek ({0}): {1}" -f $When, (($all | ForEach-Object { "{0:N0} MB (özel {1:N0})" -f ($_.WorkingSet64/1MB), ($_.PrivateMemorySize64/1MB) }) -join " + bekçi "))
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
  Start-Sleep -Milliseconds 1200
  $now = State
  foreach ($k in $script:Before.Keys) { Check "$How → $k geri geldi" ("$($now[$k])" -eq "$($script:Before[$k])") "($($script:Before[$k]) / $($now[$k]))" }
}

try {
  $script:Before = State
  Write-Host "Başlangıç:"; $Before | Format-Table -Auto | Out-String | Write-Host
  Shot "0-once"

  Write-Host "1) Açılış"
  $ms = Start-Mac; Start-Sleep 2; $on = State; Shot "1-mac-mode"
  Check "Açılış" $true "$ms ms"
  Check "Görev çubuğu gizli" (-not $on.TaskbarVisible)
  Check "Geri alma kaydı yazılmış" ($on.Session -and $on.RunOnce)
  Start-Sleep 6
  $p = Get-Process -Id $Main.Id; $c0 = $p.TotalProcessorTime.TotalMilliseconds; Start-Sleep 5; $p.Refresh()
  $cpu = ($p.TotalProcessorTime.TotalMilliseconds - $c0) / 50 / [Environment]::ProcessorCount
  Ram "boşta"
  Check "Boşta CPU ~%0" ($cpu -lt 1) ("%{0:N2}" -f $cpu)

  Write-Host "1b) Arayüz turu"
  $np = Start-Process notepad -PassThru; Start-Sleep 3
  [V]::Click(28, 14); Start-Sleep 1; Shot "tur-1-apple-menu"
  [V]::Move(190, 14); Start-Sleep 1; Shot "tur-2-dosya-menusu"; [V]::Keys(0x1B); Start-Sleep -Milliseconds 400
  [V]::Click($SW - 130, 14); Start-Sleep 1; Shot "tur-3-kontrol-merkezi"; [V]::Click(500, 400); Start-Sleep -Milliseconds 400
  [V]::Click(28, 14); Start-Sleep -Milliseconds 600; [V]::Click(80, 52); Start-Sleep 5; Shot "tur-4-bu-mac-hakkinda"; [V]::Keys(0x1B); Start-Sleep -Milliseconds 400
  Get-Process notepad -EA 0 | Stop-Process -Force
  Ram "tur sonrası"

  Write-Host "2) Ctrl+Shift+Alt+W"
  [V]::Emergency(); $t = Wait-Gone
  Check "1 saniye içinde kapandı" ($t -lt 1500) "$t ms"; Shot "2-geri-dondu"; Compare-Restored "Kısayol"

  Write-Host "3) Görev Yöneticisi'nden zorla sonlandırma"
  [void](Start-Mac @("--no-boot")); Stop-Process -Id $Main.Id -Force; $t = Wait-Gone
  Check "Bekçi devraldı" ($t -lt 6000) "$t ms"; Compare-Restored "Çökme"
}
catch { $script:Failed++; Write-Host "::error::$_" }
finally {
  if (Mac) { Shot "hata"; & $Exe --exit; [void](Wait-Gone); Stop-Process -Name MacMode -Force -EA 0; & $Exe --restore }
  if (Test-Path $LogFile) { Copy-Item $LogFile "$Shots\log.txt"; Write-Host "--- log.txt"; Get-Content $LogFile | Select-Object -Last 60 | Write-Host }
}
if ($Failed) { Write-Host "$Failed doğrulama başarısız"; exit 1 }
Write-Host "Tüm doğrulamalar geçti."
