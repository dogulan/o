# Mac Mode'u iki ekranda ve gerçek bir Direct3D tam ekran programıyla dener. Yardımcılar tools/verify.ps1'den gelir.
param([Parameter(Mandatory)][string]$Exe, [string]$Shots = "shots")
$text = Get-Content "$PSScriptRoot\..\..\tools\verify.ps1" -Raw
. ([scriptblock]::Create($text.Substring(0, $text.IndexOf("`ntry {")))) -Exe $Exe -Shots $Shots
$ErrorActionPreference = "Stop"
$S = [System.Windows.Forms.Screen]
function Shot-All([string]$Name) {
  $b = [System.Windows.Forms.SystemInformation]::VirtualScreen; $bmp = [System.Drawing.Bitmap]::new($b.Width, $b.Height)
  $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size); $g.Dispose()
  $k = [Math]::Min(1, 2000 / $b.Width); $small = [System.Drawing.Bitmap]::new($bmp, [int]($b.Width * $k), [int]($b.Height * $k)); Save-Shot $small $Name; $bmp.Dispose(); $small.Dispose()
}
# Mac Mode'un bu ekrandaki görünen pencereleri: ad ve yer
Add-Type @"
using System; using System.Runtime.InteropServices; using System.Text; using System.Collections.Generic;
public static class W { delegate bool EP(IntPtr h, IntPtr l); [StructLayout(LayoutKind.Sequential)] public struct R { public int l,t,r,b; }
  [DllImport("user32")] static extern bool EnumWindows(EP p, IntPtr l); [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p); [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out R r); [DllImport("user32", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n); [DllImport("user32", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  public static string[] Of(uint pid) { var o = new List<string>(); EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); R r; if (p == pid && IsWindowVisible(h) && GetWindowRect(h, out r) && r.r - r.l > 40 && r.b - r.t > 10) { var s = new StringBuilder(200); GetWindowText(h, s, 200); o.Add(s + "|" + r.l + "|" + r.t + "|" + r.r + "|" + r.b); } return true; }, IntPtr.Zero); return o.ToArray(); }
  public static string[] Bars() { var o = new List<string>(); EnumWindows((h, l) => { var s = new StringBuilder(200); GetClassName(h, s, 200); if (s.ToString() == "Shell_TrayWnd" || s.ToString() == "Shell_SecondaryTrayWnd") o.Add(s + "=" + IsWindowVisible(h)); return true; }, IntPtr.Zero); o.Sort(); return o.ToArray(); } }
"@
function Mine($Screen, [string]$Like = "*") {
  @([W]::Of($Main.Id) | ForEach-Object { $a = $_ -split "\|"; [pscustomobject]@{ Name = $a[0]; L = [int]$a[1]; T = [int]$a[2]; R = [int]$a[3]; B = [int]$a[4] } } |
    Where-Object { $x = ($_.L + $_.R) / 2; $y = ($_.T + $_.B) / 2; $_.Name -like $Like -and $x -ge $Screen.Bounds.Left -and $x -lt $Screen.Bounds.Right -and $y -ge $Screen.Bounds.Top -and $y -lt $Screen.Bounds.Bottom })
}
function Has-Bar($Screen) { [bool](Mine $Screen | Where-Object { $_.T -eq $Screen.Bounds.Top -and $_.L -eq $Screen.Bounds.Left -and $_.R -eq $Screen.Bounds.Right -and ($_.B - $_.T) -lt 90 }) }
function Has-Dock($Screen) { [bool](Mine $Screen | Where-Object { $_.B -ge $Screen.Bounds.Bottom - 4 -and $_.T -gt $Screen.Bounds.Top + $Screen.Bounds.Height / 2 }) }
function List($Screen) { (Mine $Screen | ForEach-Object { "[$($_.Name)] $($_.L),$($_.T),$($_.R),$($_.B)" }) -join "  " }
function Game([int]$Index, [int]$Seconds) {
  $out = "$Shots\oyun-$([guid]::NewGuid()).txt"
  $si = [System.Diagnostics.ProcessStartInfo]::new("pwsh"); $si.CreateNoWindow = $true; $si.UseShellExecute = $false; $si.RedirectStandardError = $true
  foreach ($a in "-NoProfile", "-File", "$PSScriptRoot\oyun.ps1", "-Screen", "$Index", "-Seconds", "$Seconds", "-Out", $out) { $si.ArgumentList.Add($a) }
  [V]::Keys(0x12); [pscustomobject]@{ P = [System.Diagnostics.Process]::Start($si); Out = $out }
}
function Game-End($G) { [void]$G.P.WaitForExit(60000); if (Test-Path $G.Out) { Get-Content $G.Out -Raw } else { "sonuç yok: $($G.P.StandardError.ReadToEnd())" } }
function Wait-Game {
  $ok = Wait-For { $h = [V]::FindWindow([NullString]::Value, "Oyun"); $h -ne 0 -and [V]::IsWindowVisible($h) } 25000
  $h = [V]::FindWindow([NullString]::Value, "Oyun"); Start-Sleep -Milliseconds 700; $f = [V]::Front($h); Write-Host "  Oyun penceresi: $ok, önde: $f, $([V]::Rect($h))"; $ok
}
try {
  $all = @($S::AllScreens); $one = $all | Where-Object Primary; $two = $all | Where-Object { -not $_.Primary } | Select-Object -First 1
  $all | ForEach-Object { Write-Host "  $($_.DeviceName) $($_.Bounds) çalışma $($_.WorkingArea)" }
  $probe = Start-Process notepad -PassThru; Start-Sleep 3; $probe.Refresh(); $n1 = $probe.MainWindowHandle; [void][V]::MoveWindow($n1, 60, 40, 560, 360, $true)
  $barsBefore = ([W]::Bars()) -join " "; Write-Host "  Görev çubukları: $barsBefore"

  if ($two) {
    $w2 = $two.Bounds; $probe2 = Start-Process notepad -PassThru; Start-Sleep 2; $probe2.Refresh(); $n2 = $probe2.MainWindowHandle; [void][V]::MoveWindow($n2, $w2.Left + 80, $w2.Top + 60, 600, 380, $true); Start-Sleep 1
    $r1 = [V]::Rect($n1); $r2 = [V]::Rect($n2); $wa2 = "$($two.WorkingArea)"; Shot-All "ekran-0-once"
    Write-Host "1) İki ekranda açılış"; $ms = Start-Mac; Start-Sleep 3; Shot-All "ekran-1-mac-mode"; Write-Host "  $ms ms`n  1: $(List $one)`n  2: $(List $two)"
    Check "Menü çubuğu iki ekranda" ((Has-Bar $one) -and (Has-Bar $two)); Check "Dock iki ekranda" ((Has-Dock $one) -and (Has-Dock $two))
    $bars = ([W]::Bars()) -join " "; Check "Görev çubukları gizli" ($bars -notlike "*True*") $bars
    $now2 = @($S::AllScreens | Where-Object { -not $_.Primary })[0]; Write-Host "  İkinci ekranın çalışma alanı: $wa2 -> $($now2.WorkingArea)"
    [void][V]::Front($n2); Start-Sleep 1; Check "İkinci ekrandaki pencerede Mac düğmeleri" ([V]::Buttons($n2) -ne 0)
    [void][V]::MoveWindow($n1, $w2.Left + 300, $w2.Top + 200, 560, 360, $true); [void][V]::Front($n1); Start-Sleep 1
    $o = [V]::Buttons($n1); Check "Öteki ekrana taşınan pencerede düğmeler izliyor" ($o -ne 0 -and [V]::Frame($o).l -ge $w2.Left) "$([V]::Rect($n1))"
    Write-Host "2) Fare ikinci ekrandayken"; [V]::Move($w2.Left + 500, $w2.Top + 400); Start-Sleep -Milliseconds 300
    $sw = [Diagnostics.Stopwatch]::StartNew(); [V]::Keys(0x5B); [void](Wait-For { [V]::Find("Launchpad", $Main.Id) -ne 0 } 6000); Write-Host "  İlk Launchpad açılışı: $($sw.ElapsedMilliseconds) ms"; Start-Sleep 2; Shot-All "ekran-2-launchpad"; Check "Launchpad ikinci ekranda" ((Mine $two "Launchpad").Count -eq 1) "$(List $two)"; [V]::Keys(0x1B); Start-Sleep 1
    [V]::Keys(0x12, 0x20); Start-Sleep 1; Shot-All "ekran-3-spotlight"; Check "Spotlight ikinci ekranda" ((Mine $two "Spotlight").Count -eq 1) "$(List $two)"; [V]::Keys(0x1B); Start-Sleep 1
    [V]::Keys(0x5B, 0x09); Start-Sleep 2; Shot-All "ekran-4-mission-control"; [V]::Keys(0x1B); Start-Sleep 1
    Write-Host "3) Oyun yalnızca ikinci ekranda"; $g = Game ([array]::IndexOf($all, $two)) 12; [void](Wait-Game); Start-Sleep 3
    Check "Oyunun ekranında katman gizli" (-not (Has-Bar $two) -and -not (Has-Dock $two)) "$(List $two)"; Check "Öteki ekranda menü çubuğu duruyor" (Has-Bar $one) "$(List $one)"; Shot-All "ekran-5-oyun-ikincide"
    Write-Host "  $(Game-End $g)"; Start-Sleep 3; Check "Oyun bitince geri geldi" ((Has-Bar $two) -and (Has-Dock $two))
    Write-Host "4) İkinci ekranı çıkarıp takmak"
    $dev = Get-PnpDevice -Class Display | Where-Object InstanceId -like "ROOT\*" | Select-Object -First 1
    if ($dev) {
      $dev | Disable-PnpDevice -Confirm:$false; Start-Sleep 6; $n = @($S::AllScreens).Count; Shot "ekran-6-cikarildi"
      Check "Ekran çıkınca çalışmayı sürdürdü" ((Mac) -and $n -eq 1 -and (Has-Bar $one) -and (Has-Dock $one)) "$n ekran; $(List $one)"
      $dev | Enable-PnpDevice -Confirm:$false; Start-Sleep 9; $two = @($S::AllScreens | Where-Object { -not $_.Primary })[0]
      if ($two) { Shot-All "ekran-7-takildi"; Check "Ekran takılınca katman orada da açıldı" ((Has-Bar $two) -and (Has-Dock $two)) "$(List $two)" } else { Write-Host "  [BİLGİ] Sanal ekran geri gelmedi" }
    }
    Write-Host "5) Windows'a dönüş"; [V]::Emergency(); $t = Wait-Gone; Check "1 saniye içinde kapandı" ($t -lt 1000) "$t ms"; Start-Sleep 2; Shot-All "ekran-8-geri-dondu"
    if ($two) { $bars = ([W]::Bars()) -join " "; Check "İki ekranın görev çubuğu geri geldi" ($bars -eq $barsBefore) "$barsBefore / $bars"
      $two = @($S::AllScreens | Where-Object { -not $_.Primary })[0]; Check "İkinci ekranın çalışma alanı eski hâlinde" ("$($two.WorkingArea)" -eq $wa2) "$wa2 / $($two.WorkingArea)" }
    Write-Host "6) Yalnızca ana ekran"; $file = "$env:LOCALAPPDATA\MacMode\settings.json"; (Get-Content $file -Raw) -replace '"Monitors": "All"', '"Monitors": "Primary"' | Set-Content $file
    [void](Start-Mac @("--start", "--no-boot")); Start-Sleep 3; Shot-All "ekran-9-yalniz-ana"; Check "Mac yalnızca ana ekranda" ((Has-Bar $one) -and ($two -eq $null -or -not (Has-Bar $two)))
    Write-Host "  Görev çubukları: $(([W]::Bars()) -join ' ')"; & $Exe --exit; [void](Wait-Gone); (Get-Content $file -Raw) -replace '"Monitors": "Primary"', '"Monitors": "All"' | Set-Content $file
    $bars = ([W]::Bars()) -join " "; if ($two) { Check "Görev çubukları geri geldi" ($bars -eq $barsBefore) $bars }
  } else { $script:Failed++; Write-Host "::error::İkinci ekran yok; çift ekran bölümü atlandı" }

  Write-Host "7) Direct3D tam ekran oyun"
  $g = Game ([array]::IndexOf($all, $one)) 12; [void](Wait-Game); Write-Host "  Mac Mode kapalı: $(Game-End $g)"; Start-Sleep 2
  [void](Start-Mac @("--start", "--no-boot")); Start-Sleep 5
  $g = Game ([array]::IndexOf($all, $one)) 18; Check "Oyun öne geldi" (Wait-Game); Start-Sleep 5
  $m = Get-Process -Id $Main.Id; $c0 = $m.TotalProcessorTime.TotalMilliseconds; Start-Sleep 5; $m.Refresh(); $used = $m.TotalProcessorTime.TotalMilliseconds - $c0
  Check "Oyun sırasında katman gizli" (-not (Has-Bar $one) -and -not (Has-Dock $one)) "$(List $one)"; Check "Oyun sırasında Mac Mode işlemci kullanmıyor" ($used -lt 20) "$used ms / 5 sn"; Ram "oyun"
  Write-Host "  Mac Mode açık: $(Game-End $g)"; Start-Sleep 3; Shot "oyun-sonrasi"
  Check "Oyundan sonra katman geri geldi" ((Has-Bar $one) -and (Has-Dock $one)) "$(List $one)"

  Write-Host "8) Kare hızı: dönüşümlü, ölçüm sırasında başka iş yok"
  & $Exe --exit; [void](Wait-Gone); Start-Sleep 3; $rate = @{ kapalı = @(); açık = @() }
  foreach ($i in 1..5) {
    foreach ($mode in $(if ($i % 2) { "kapalı", "açık" } else { "açık", "kapalı" })) {
      if ($mode -eq "açık") { [void](Start-Mac @("--start", "--no-boot")); Start-Sleep 6 }
      $g = Game ([array]::IndexOf($all, $one)) 9; [void](Wait-Game); $line = Game-End $g; Write-Host "  $i $mode`: $line"
      if ($line -match "tam ekran: evet; (\d+) kare") { $rate[$mode] += [int]$Matches[1] }
      if ($mode -eq "açık") { & $Exe --exit; [void](Wait-Gone) }; Start-Sleep 3
    }
  }
  foreach ($mode in "kapalı", "açık") { $v = $rate[$mode] | Sort-Object; Write-Host "  [SONUÇ] Mac Mode $mode`: ortanca $($v[[int][Math]::Floor($v.Count / 2)]) kare/sn, değerler $($v -join ', ')" }
}
catch { $script:Failed++; Write-Host "::error::$_ $($_.ScriptStackTrace)" }
finally {
  if (Mac) { & $Exe --exit; [void](Wait-Gone); Stop-Process -Name MacMode -Force -EA 0; & $Exe --restore }
  Get-Process notepad -EA 0 | Stop-Process -Force
  if (Test-Path $LogFile) { Write-Host "--- log.txt"; Get-Content $LogFile | Select-Object -Last 60 | Write-Host }
}
if ($Failed) { Write-Host "$Failed doğrulama başarısız"; exit 1 }
