# Türkçe Yama — yayın paketi
# Kullanım: powershell -ExecutionPolicy Bypass -File Yayinla.ps1 -Surum 1.0.0 [-Yukle] [-Notlar "..."] [-KaynakGonder]
#  - Bütün projeleri derler, tek klasörde toplar, TurkceYama-<sürüm>.zip üretir.
#  - -Yukle: GitHub'da v<sürüm> sürümünü oluşturup zip'i ekler (gh CLI gerekir). Kurucu'nun otomatik güncellemesi bunu okur.
#  - -KaynakGonder: kaynak kodu GitHub deposuna (main) gönderir (git gerekmez; gh api kullanılır).
# Gerekenler: .NET 10 SDK; eklenti için TY_UNITY_OYUN (BepInEx 5'li bir Unity Mono oyunu); GmArac için TY_UTMT.
param(
    [Parameter(Mandatory = $true)][string]$Surum,
    [switch]$Yukle,
    [switch]$KaynakGonder,
    [string]$Notlar = "",
    [string]$Depo = "navicationa-bl/turkce-yama",
    [string]$Cikti = ""
)
$ErrorActionPreference = 'Stop'
$kok = $PSScriptRoot
if (-not $Cikti) { $Cikti = Join-Path ([IO.Path]::GetTempPath()) "TurkceYama_yayin" }
$sahne = Join-Path $Cikti "TurkceYama"
if (Test-Path $sahne) { Remove-Item $sahne -Recurse -Force }
New-Item -ItemType Directory -Force $sahne | Out-Null

function Derle($proje, $hedef) {
    Write-Host "== $proje"
    & dotnet publish (Join-Path $kok $proje) -c Release -r win-x64 --self-contained false "-p:Version=$Surum" -o $hedef -v q -nologo
    if ($LASTEXITCODE -ne 0) { throw "$proje derlenemedi" }
}
Derle 'Kurucu' $sahne
Derle 'Arac' (Join-Path $sahne 'Arac')
Derle 'DokuArac' (Join-Path $sahne 'DokuArac')
Derle 'GmArac' (Join-Path $sahne 'GmArac')

Write-Host "== Unity eklentisi"
& dotnet build (Join-Path $kok 'TurkceYama.csproj') -c Release -v q -nologo
if ($LASTEXITCODE -ne 0) { throw 'Eklenti derlenemedi' }
New-Item -ItemType Directory -Force (Join-Path $sahne 'Eklenti') | Out-Null
Copy-Item (Join-Path $kok 'bin\Release\net472\TurkceYama.dll') (Join-Path $sahne 'Eklenti')

foreach ($f in 'Kur.ps1', 'Kur.bat', 'README.md', 'BENIOKU.md', 'LICENSE') { Copy-Item (Join-Path $kok $f) $sahne }
Copy-Item (Join-Path $kok 'Sablonlar') $sahne -Recurse
New-Item -ItemType Directory -Force (Join-Path $sahne 'Oyunlar') | Out-Null
Get-ChildItem $sahne -Recurse -Filter *.pdb | Remove-Item -Force

$zip = Join-Path $Cikti "TurkceYama-$Surum.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $sahne '*') -DestinationPath $zip -CompressionLevel Optimal
Write-Host ("Paket: $zip ({0:N1} MB)" -f ((Get-Item $zip).Length / 1MB))

if ($KaynakGonder) { & (Join-Path $kok 'tools\Kaynak-Gonder.ps1') -Depo $Depo -Mesaj "Sürüm $Surum" }

if ($Yukle) {
    if (-not $Notlar) { $Notlar = "Türkçe Yama $Surum" }
    $nf = Join-Path $Cikti "notlar.md"
    [IO.File]::WriteAllText($nf, $Notlar, (New-Object Text.UTF8Encoding $false))   # PowerShell 5 tırnaklı argümanları bozuyor
    & gh release create "v$Surum" $zip --repo $Depo --title "Türkçe Yama $Surum" --notes-file $nf
    if ($LASTEXITCODE -ne 0) { throw 'GitHub sürümü oluşturulamadı' }
    Write-Host "Yayınlandı: https://github.com/$Depo/releases/tag/v$Surum"
}
