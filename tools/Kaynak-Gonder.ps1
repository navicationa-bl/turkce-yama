# Kaynak kodu GitHub deposunun main dalına tek bir commit olarak gönderir (git kurulu olmasa da çalışır; gh CLI gerekir).
# .gitignore'daki klasörler (bin, obj, Oyunlar, ...) gönderilmez.
param(
    [string]$Depo = "navicationa-bl/turkce-yama",
    [string]$Dal = "main",
    [string]$Mesaj = "Güncelleme"
)
$ErrorActionPreference = 'Stop'
$kok = Split-Path $PSScriptRoot -Parent
$haric = '\\(bin|obj|\.vs|Oyunlar|_yedek[^\\]*)\\'
$gecici = Join-Path ([IO.Path]::GetTempPath()) "ty_gonder"
New-Item -ItemType Directory -Force $gecici | Out-Null

function Api($yol, $yontem, $govde) {
    $f = Join-Path $gecici "govde.json"
    [IO.File]::WriteAllText($f, ($govde | ConvertTo-Json -Depth 20 -Compress), (New-Object Text.UTF8Encoding $false))
    $s = & gh api "repos/$Depo/$yol" -X $yontem --input $f
    if ($LASTEXITCODE -ne 0) { throw "gh api $yol başarısız" }
    return $s | ConvertFrom-Json
}

# Boş depoda git veri API'si çalışmaz: önce tek bir dosyayla başlat
$bos = $false
try { $ref = & gh api "repos/$Depo/git/ref/heads/$Dal" 2>$null | ConvertFrom-Json; if (-not $ref.object) { $bos = $true } } catch { $bos = $true }
if ($bos) {
    Write-Host "Depo boş; ilk commit oluşturuluyor..."
    $icerik = [Convert]::ToBase64String([IO.File]::ReadAllBytes((Join-Path $kok 'README.md')))
    Api "contents/README.md" PUT @{ message = "İlk commit"; content = $icerik; branch = $Dal } | Out-Null
    $ref = & gh api "repos/$Depo/git/ref/heads/$Dal" | ConvertFrom-Json
}
$ust = $ref.object.sha

$dosyalar = Get-ChildItem $kok -Recurse -File -Force | Where-Object { ($_.FullName + '\') -notmatch $haric -and $_.FullName -notmatch '\\\.git\\' }
$agac = @(); $utf8 = New-Object Text.UTF8Encoding $false, $true
foreach ($d in $dosyalar) {
    $yol = $d.FullName.Substring($kok.Length + 1).Replace('\', '/')
    $bayt = [IO.File]::ReadAllBytes($d.FullName); $metin = $null; if ([Array]::IndexOf($bayt, [byte]0) -lt 0) { try { $metin = $utf8.GetString($bayt) } catch { } }
    # metin dosyaları ağaçla birlikte tek istekte gider; ikon, resim gibi ikili dosyalar ayrı yüklenir
    if ($null -ne $metin) { $agac += @{ path = $yol; mode = "100644"; type = "blob"; content = $metin } }
    else { $blob = Api "git/blobs" POST @{ content = [Convert]::ToBase64String($bayt); encoding = "base64" }; $agac += @{ path = $yol; mode = "100644"; type = "blob"; sha = $blob.sha } }
    Write-Host "  + $yol"
}
$tree = Api "git/trees" POST @{ tree = $agac }
# Commit bilgisi herkese açıktır: hesabın gerçek e-postası yerine GitHub'ın gizli adresi yazılır
$ben = & gh api user | ConvertFrom-Json; if ($LASTEXITCODE -ne 0) { throw "GitHub hesabı okunamadı" }
$kim = @{ name = $ben.login; email = "$($ben.id)+$($ben.login)@users.noreply.github.com"; date = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ") }
$commit = Api "git/commits" POST @{ message = $Mesaj; tree = $tree.sha; parents = @($ust); author = $kim; committer = $kim }
Api "git/refs/heads/$Dal" PATCH @{ sha = $commit.sha; force = $false } | Out-Null
Write-Host "Gönderildi: $($dosyalar.Count) dosya, commit $($commit.sha.Substring(0,7)) -> https://github.com/$Depo"
