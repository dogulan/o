# Test makinesine imzalı sanal ekran sürücüsünü (Virtual Display Driver) kurar ve ikinci ekranı açar.
$ErrorActionPreference = "Continue"
Add-Type -AssemblyName System.Windows.Forms
Write-Host "Önce: $([System.Windows.Forms.Screen]::AllScreens.Count) ekran"; Get-PnpDevice -Class Display, Monitor -EA 0 | Format-Table Status, Class, FriendlyName, InstanceId -Auto
$id = "VirtualDrivers.Virtual-Display-Driver"
if (-not (Get-Command winget -EA 0)) { Write-Host "::error::winget yok"; exit 1 }
$ProgressPreference = "SilentlyContinue"
$dir = "$env:RUNNER_TEMP\vdd"; New-Item -ItemType Directory -Force $dir | Out-Null
winget download --id $id -e -d $dir --accept-source-agreements --accept-package-agreements --disable-interactivity | Select-String "hash|Version|downloaded" | Write-Host
$zip = Get-ChildItem $dir -Recurse -Filter *.zip | Select-Object -First 1
if (-not $zip) { Write-Host "::error::Paket inmedi"; exit 1 }
[System.IO.Compression.ZipFile]::ExtractToDirectory($zip.FullName, "$dir\ac")
Write-Host "Paket açıldı"; Get-ChildItem "$dir\ac" -Recurse -File | Where-Object { $_.Extension -in ".inf", ".cat", ".xml", ".exe", ".zip", ".bat", ".ps1", ".sys" -or $_.Length -gt 5MB } | Select-Object -First 60 | ForEach-Object { Write-Host "  $($_.Length) $($_.FullName.Substring($dir.Length))" }
$inf = Get-ChildItem "$dir\ac" -Recurse -Filter *.inf -EA 0
$inf | ForEach-Object { Write-Host "Sürücü: $($_.FullName)" }
$inf = $inf | Where-Object { (Get-Content $_.FullName -Raw) -match "MttVDD" } | Sort-Object { $_.FullName -match "ARM64" } | Select-Object -First 1
if (-not $inf) { Write-Host "::error::Pakette sürücü (.inf) yok"; exit 1 }
if ($inf) {
  $sig = Get-AuthenticodeSignature (Get-ChildItem $inf.DirectoryName -Filter *.cat | Select-Object -First 1).FullName
  Write-Host "İmza: $($sig.Status) $($sig.SignerCertificate.Subject)"
  if ($sig.Status -ne "Valid") { Write-Host "::error::Sürücünün imzası geçerli değil"; exit 1 }
  $store = [System.Security.Cryptography.X509Certificates.X509Store]::new("TrustedPublisher", "LocalMachine"); $store.Open("ReadWrite"); $store.Add($sig.SignerCertificate); $store.Close()
  New-Item -ItemType Directory -Force "C:\VirtualDisplayDriver" | Out-Null
  $xml = Get-ChildItem $dir, $inf.DirectoryName -Recurse -Filter vdd_settings.xml -EA 0 | Select-Object -First 1
  if ($xml -and -not (Test-Path "C:\VirtualDisplayDriver\vdd_settings.xml")) { Copy-Item $xml.FullName "C:\VirtualDisplayDriver" }
  if (-not (Get-PnpDevice -EA 0 | Where-Object InstanceId -like "ROOT\DISPLAY\*")) {
    Add-Type @"
using System; using System.Runtime.InteropServices;
public static class Kok {
  [StructLayout(LayoutKind.Sequential)] struct D { public int cb; public Guid g; public int inst; public IntPtr r; }
  [DllImport("setupapi", SetLastError=true)] static extern IntPtr SetupDiCreateDeviceInfoList(ref Guid g, IntPtr w);
  [DllImport("setupapi", SetLastError=true, CharSet=CharSet.Unicode)] static extern bool SetupDiCreateDeviceInfoW(IntPtr s, string n, ref Guid g, string d, IntPtr w, int f, ref D o);
  [DllImport("setupapi", SetLastError=true, CharSet=CharSet.Unicode)] static extern bool SetupDiSetDeviceRegistryPropertyW(IntPtr s, ref D d, int p, byte[] b, int n);
  [DllImport("setupapi", SetLastError=true)] static extern bool SetupDiCallClassInstaller(int f, IntPtr s, ref D d);
  [DllImport("newdev", SetLastError=true, CharSet=CharSet.Unicode)] static extern bool UpdateDriverForPlugAndPlayDevicesW(IntPtr w, string id, string inf, int f, out bool reboot);
  public static string Ekle(string id, string inf) {
    var g = new Guid("4d36e968-e325-11ce-bfc1-08002be10318"); var s = SetupDiCreateDeviceInfoList(ref g, IntPtr.Zero);
    var d = new D(); d.cb = Marshal.SizeOf(typeof(D));
    if (!SetupDiCreateDeviceInfoW(s, "Display", ref g, null, IntPtr.Zero, 1, ref d)) return "oluşturma " + Marshal.GetLastWin32Error();
    var b = System.Text.Encoding.Unicode.GetBytes(id + "\0\0");
    if (!SetupDiSetDeviceRegistryPropertyW(s, ref d, 1, b, b.Length)) return "kimlik " + Marshal.GetLastWin32Error();
    if (!SetupDiCallClassInstaller(0x19, s, ref d)) return "kayıt " + Marshal.GetLastWin32Error();
    bool r; if (!UpdateDriverForPlugAndPlayDevicesW(IntPtr.Zero, id, inf, 1, out r)) return "sürücü " + Marshal.GetLastWin32Error();
    return "tamam, yeniden başlatma: " + r;
  }
}
"@
    Write-Host "Aygıt ekleniyor"; Write-Host "Aygıt: $([Kok]::Ekle('Root\MttVDD', $inf.FullName))"
  }
}
foreach ($i in 1..15) { Start-Sleep 2; $n = @(Get-CimInstance Win32_PnPEntity -Filter "PNPClass='Monitor'").Count; if ($n -ge 2) { break } }
if (Test-Path C:\VirtualDisplayDriver\vdd_settings.xml) { Get-Content C:\VirtualDisplayDriver\vdd_settings.xml -TotalCount 30 | Write-Host }
Write-Host "Masaüstü genişletiliyor"; $d = Start-Process "$env:SystemRoot\System32\DisplaySwitch.exe" "/extend" -PassThru; Start-Sleep 6; if (-not $d.HasExited) { $d | Stop-Process -Force -EA 0 }
Get-PnpDevice -Class Display, Monitor -EA 0 | Format-Table Status, Class, FriendlyName, InstanceId -Auto
$s = pwsh -NoProfile -Command 'Add-Type -AssemblyName System.Windows.Forms; [System.Windows.Forms.Screen]::AllScreens | ForEach-Object { "$($_.DeviceName) $($_.Bounds) birincil=$($_.Primary)" }'
$s | Write-Host
if (@($s).Count -lt 2) { Write-Host "::error::İkinci ekran açılamadı"; exit 1 }
