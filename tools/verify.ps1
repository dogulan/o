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
  [DllImport("user32")] static extern void keybd_event(byte k, byte s, uint f, UIntPtr e);
  public static string Wallpaper() { var s = new StringBuilder(1024); SystemParametersInfo(0x73, 1024, s, 0); return s.ToString(); }
  public static int BarState() { var d = new ABD(); d.cb = Marshal.SizeOf(d); return (int)SHAppBarMessage(4, ref d); }
  public static void Emergency() { byte[] k = {0x11,0x10,0x12,0x57}; foreach (var x in k) keybd_event(x,0,0,UIntPtr.Zero); Array.Reverse(k); foreach (var x in k) keybd_event(x,0,2,UIntPtr.Zero); }
}
"@
[void][V]::SetProcessDpiAwarenessContext([IntPtr]-4)
$Session = "$env:LOCALAPPDATA\MacMode\session.json"; $LogFile = "$env:LOCALAPPDATA\MacMode\log.txt"
$script:Failed = 0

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
  $bmp.Save("$Shots\$Name.png"); $g.Dispose(); $bmp.Dispose()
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
  Write-Host ("  Boşta CPU: %{0:N2}   Bellek: {1:N0} MB (özel {2:N0} MB)" -f $cpu, ($p.WorkingSet64/1MB), ($p.PrivateMemorySize64/1MB))
  Check "Boşta CPU ~%0" ($cpu -lt 1) ("%{0:N2}" -f $cpu)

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
