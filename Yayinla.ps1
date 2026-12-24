# Türkçe Yama 2 — paketleme ve yayınlama
#   powershell -ExecutionPolicy Bypass -File Yayinla.ps1 -Surum 2.0.0 [-Kur] [-Yukle] [-KaynakGonder] [-Notlar "..."]
#  - Programı kendi .NET çalışma zamanıyla tek klasörde toplar, TurkceYama-<sürüm>.zip üretir (kullananın ayrıca bir şey kurması gerekmez).
#  - -Kur: bu bilgisayara da kurar (veri klasöründeki Program) ve masaüstüne kısayol koyar.
#  - -Yukle: GitHub'da v<sürüm> sürümünü oluşturup zip'i ekler (gh CLI). Programın kendi güncellemesi bunu okur.
#  - -KaynakGonder: kaynak kodu GitHub deposuna gönderir (git gerekmez).
# Gerekenler: .NET 10 SDK ya da yenisi; TY_UTMT = UndertaleModTool CLI klasörü (GameMaker desteği).
param([Parameter(Mandatory = $true)][string]$Surum, [switch]$Kur, [switch]$Yukle, [switch]$KaynakGonder, [string]$Notlar = '', [string]$Depo = 'navicationa-bl/turkce-yama', [string]$Cikti = '', [string]$Hedef = '')
$ErrorActionPreference = 'Stop'; $kok = $PSScriptRoot; if (-not $env:TY_UTMT) { throw 'TY_UTMT ortam değişkeni UndertaleModTool CLI klasörünü göstermeli' }
if (-not $Cikti) { $Cikti = if ($env:TY_OBJ) { Join-Path (Split-Path $env:TY_OBJ) 'Yayin' } else { Join-Path ([IO.Path]::GetTempPath()) 'TurkceYama_yayin' } }
$sahne = Join-Path $Cikti 'TurkceYama2'; if (Test-Path $sahne) { Remove-Item $sahne -Recurse -Force }; New-Item -ItemType Directory -Force $sahne | Out-Null
& dotnet publish (Join-Path $kok 'Uygulama\Uygulama.csproj') -c Release -r win-x64 --self-contained true "-p:Version=$Surum" -p:PublishReadyToRun=false -p:DebugType=none -o $sahne -v q -nologo; if ($LASTEXITCODE -ne 0) { throw 'Derlenemedi' }
foreach ($f in 'README.md', 'LICENSE', 'LISANSLAR.txt') { Copy-Item (Join-Path $kok $f) $sahne }; Get-ChildItem $sahne -Recurse -Filter *.pdb | Remove-Item -Force
# 1.x sürümünün güncelleyicisi bu adı başlatır
Copy-Item (Join-Path $sahne 'TurkceYama.exe') (Join-Path $sahne 'TurkceYamaKurucu.exe')
$zip = Join-Path $Cikti "TurkceYama-$Surum.zip"; if (Test-Path $zip) { Remove-Item $zip -Force }; Add-Type -AssemblyName System.IO.Compression.FileSystem; [IO.Compression.ZipFile]::CreateFromDirectory($sahne, $zip, [IO.Compression.CompressionLevel]::Optimal, $false)
Write-Host ("Paket: $zip ({0:N1} MB)" -f ((Get-Item $zip).Length / 1MB))
if ($Kur) {
    if (-not $Hedef) { $Hedef = if ($env:TY_OBJ) { Join-Path (Split-Path $env:TY_OBJ) 'Program' } else { Join-Path $env:LOCALAPPDATA 'Programs\TurkceYama' } }
    if (Get-Process TurkceYama -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$Hedef\*" }) { throw 'Program açık; kapatıp yeniden dene' }
    New-Item -ItemType Directory -Force $Hedef | Out-Null; & robocopy $sahne $Hedef /MIR /NFL /NDL /NJH /NJS /NP | Out-Null; if ($LASTEXITCODE -ge 8) { throw 'Kopyalanamadı' }; $global:LASTEXITCODE = 0
    $s = New-Object -ComObject WScript.Shell; $l = $s.CreateShortcut((Join-Path ([Environment]::GetFolderPath('Desktop')) 'Türkçe Yama.lnk')); $l.TargetPath = Join-Path $Hedef 'TurkceYama.exe'; $l.WorkingDirectory = $Hedef; $l.IconLocation = (Join-Path $Hedef 'TurkceYama.exe') + ',0'; $l.Description = 'Oyunları Türkçeleştirir'; $l.Save(); Write-Host "Kuruldu: $Hedef"
}
if ($KaynakGonder) { & (Join-Path $kok 'tools\Kaynak-Gonder.ps1') -Depo $Depo -Mesaj "Sürüm $Surum" }
if ($Yukle) {
    if (-not $Notlar) { $Notlar = "Türkçe Yama $Surum" }; $nf = Join-Path $Cikti 'notlar.md'; [IO.File]::WriteAllText($nf, $Notlar, (New-Object Text.UTF8Encoding $false))
    & gh release create "v$Surum" $zip --repo $Depo --title "Türkçe Yama $Surum" --notes-file $nf; if ($LASTEXITCODE -ne 0) { throw 'GitHub sürümü oluşturulamadı' }; Write-Host "Yayınlandı: https://github.com/$Depo/releases/tag/v$Surum"
}
