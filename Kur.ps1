# Türkçe Yama — Kurulum
# Kullanım:  powershell -ExecutionPolicy Bypass -File Kur.ps1 -Oyun "C:\Oyunlar\ATLYSS"
#            (-Kaldir ile kaldırır)
# Oyun dosyalarının hiçbiri değiştirilmez; yalnızca BepInEx (gerekirse) ve BepInEx\plugins\TurkceYama eklenir.
param(
    [Parameter(Mandatory = $true)][string]$Oyun,
    [switch]$Kaldir
)
$ErrorActionPreference = 'Stop'
$kok = $PSScriptRoot
$Oyun = (Resolve-Path $Oyun).Path
$hedef = Join-Path $Oyun 'BepInEx\plugins\TurkceYama'

if ($Kaldir) {
    if (Test-Path $hedef) { Remove-Item $hedef -Recurse -Force; Write-Host "Türkçe Yama kaldırıldı: $hedef" }
    else { Write-Host 'Türkçe Yama zaten kurulu değil.' }
    Write-Host '(BepInEx yerinde bırakıldı; başka modlar onu kullanıyor olabilir.)'
    return
}

# --- Oyun türünü denetle ---
$exe = Get-ChildItem $Oyun -Filter *.exe | Where-Object { $_.Name -notmatch 'UnityCrashHandler|unins' } | Select-Object -First 1
if (-not $exe) { throw 'Oyun klasöründe .exe bulunamadı.' }
$veri = Join-Path $Oyun ($exe.BaseName + '_Data')
if (-not (Test-Path $veri)) { throw "Bu bir Unity oyunu gibi görünmüyor ($($exe.BaseName)_Data yok)." }
if (Test-Path (Join-Path $Oyun 'GameAssembly.dll')) {
    throw 'Bu oyun IL2CPP ile derlenmiş. Bu eklenti Mono Unity oyunları içindir (IL2CPP için BepInEx 6 + farklı bir derleme gerekir).'
}
if (-not (Test-Path (Join-Path $veri 'Managed\UnityEngine.CoreModule.dll'))) { throw 'Managed klasörü/Unity kütüphaneleri bulunamadı.' }

# --- BepInEx 5 (açık kaynak, github.com/BepInEx/BepInEx) ---
if (-not (Test-Path (Join-Path $Oyun 'BepInEx\core\BepInEx.dll'))) {
    $mimari = 'x64'
    $bayt = [IO.File]::ReadAllBytes($exe.FullName)
    $pe = [BitConverter]::ToInt32($bayt, 0x3C)
    if ([BitConverter]::ToUInt16($bayt, $pe + 4) -eq 0x14c) { $mimari = 'x86' }
    $surum = '5.4.23.2'
    $url = "https://github.com/BepInEx/BepInEx/releases/download/v$surum/BepInEx_win_${mimari}_$surum.zip"
    $zip = Join-Path $env:TEMP "BepInEx_$mimari.zip"
    Write-Host "BepInEx bulunamadı, indiriliyor ($mimari): $url"
    Invoke-WebRequest -Uri $url -OutFile $zip -UseBasicParsing
    Expand-Archive -Path $zip -DestinationPath $Oyun -Force
    Remove-Item $zip -Force
    Write-Host 'BepInEx kuruldu.'
}

# --- Eklenti ---
$dll = Join-Path $kok 'Eklenti\TurkceYama.dll'   # yayın paketi
if (-not (Test-Path $dll)) { $dll = Join-Path $kok 'TurkceYama.dll' }
if (-not (Test-Path $dll)) { $dll = Join-Path $kok 'bin\Release\net472\TurkceYama.dll' }   # kaynaktan derleme
if (-not (Test-Path $dll)) { throw 'TurkceYama.dll bulunamadı (önce: dotnet build -c Release).' }
New-Item -ItemType Directory -Force (Join-Path $hedef 'Ceviri'), (Join-Path $hedef 'Dokular') | Out-Null
Copy-Item $dll $hedef -Force

# --- Oyuna özel çeviri paketi (Oyunlar\<exe adı>) ---
$paket = Join-Path $kok ("Oyunlar\" + $exe.BaseName)
if (Test-Path $paket) {
    Copy-Item (Join-Path $paket 'Ceviri\*') (Join-Path $hedef 'Ceviri') -Recurse -Force
    foreach ($f in 'KaynakAlanlari.txt') { if (Test-Path (Join-Path $paket $f)) { Copy-Item (Join-Path $paket $f) $hedef -Force } }
    if (Test-Path (Join-Path $paket 'Dokular')) { Copy-Item (Join-Path $paket 'Dokular\*') (Join-Path $hedef 'Dokular') -Recurse -Force }
    Write-Host "$($exe.BaseName) için hazır Türkçe çeviri paketi kuruldu."
} else {
    Write-Host "Bu oyun için hazır çeviri paketi yok. Oyunu bir kez açıp kapatın; görülen metinler"
    Write-Host "  $hedef\Dokum\Cevrilmemis.txt"
    Write-Host "dosyasına 'Orijinal=' biçiminde yazılır. Çevirip Ceviri klasörüne koyun (F9 ile anında yüklenir)."
    Write-Host "İsterseniz BepInEx\config\tr.turkceyama.cfg içinde [OtomatikCeviri] Etkin = true yaparak makine çevirisini açabilirsiniz."
}
Write-Host ''
Write-Host "Kurulum tamam: $hedef"
Write-Host 'Oyun içinde: F10 = Türkçe/Orijinal geçiş, F9 = çevirileri yeniden yükle, F11 = doku dökümü, Shift+F11 = metin dökümü'
