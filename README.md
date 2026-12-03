# Türkçe Yama

Unity, Unreal, GameMaker ve Godot oyunlarını **orijinal dosyalarını bozmadan** ve **tek tıkla geri alınabilir** şekilde
Türkçeleştiren araç seti. Metinleri, yazı tiplerini (eksik ş ğ ı İ harfleri) ve resimlerdeki yazıları çevirir.

## Kurulum (kullanıcılar için)
1. [.NET 10 Masaüstü Çalışma Zamanı](https://dotnet.microsoft.com/download/dotnet/10.0)'nı kur (Windows x64, "Desktop Runtime").
2. [Sürümler](../../releases/latest) sayfasından `TurkceYama-x.y.z.zip` dosyasını indir, istediğin bir klasöre (ör. `Belgeler\TurkceYama`) çıkar.
3. `TurkceYamaKurucu.exe`'yi aç. Program açılışta yeni sürüm olup olmadığına bakar ve **kendini otomatik günceller**;
   oyunlara kurduğun Unity eklentisi de yeni sürümle güncellenir. Oyun paketlerin ve ayarların korunur.

Gereken açık kaynak araçlar (BepInEx, XUnity.AutoTranslator, AssetStudio, GDRE Tools, repak, retoc, kelime listesi)
ilk gerektiğinde resmî sayfalarından kendiliğinden indirilir.

## Kullanım
- **Oyun ekle / tanı...** → oyunun klasörünü seç: motor tanınır (Unity Mono/IL2CPP, Unreal, GameMaker VM/YYC, Godot), paket oluşur.
  Steam kütüphanelerindeki oyunlar kendiliğinden bulunur.
- **Türkçe yap**: metinleri çıkarır, eksikleri makine çevirisiyle doldurur, gerekirse resimlerdeki yazıları çevirir ve yamayı kurar.
  Gereken bileşenler (BepInEx 5/6, XUnity, yedek fontlar) kendiliğinden kurulur.
- **Orijinale dön** yamayı kaldırır; **Kaldır** ayrıca yamanın oluşturduğu kopya/yedek/önbellekleri siler.
- **Elle çeviri / txt aktar...**: bütün metinleri tek tek düzenle ya da txt olarak dışa aktarıp kendin veya güvendiğin bir yapay
  zekâyla çevirip geri al (hazır istem düğmesi var). Elle çeviriler makine çevirisinin önüne geçer.
- **Çeviri kaynakları...**: makine çevirisi kaynaklarının sırası ve API anahtarları.

| Motor | Yöntem | Oyun klasörüne yazılan |
|---|---|---|
| Unity (Mono) | BepInEx 5 + TürkçeYama eklentisi; çeviri bellekte | `BepInEx\` |
| Unity (IL2CPP) | BepInEx 6 + XUnity.AutoTranslator + Türkçe harfli TMP yedek fontu | `BepInEx\` ve doorstop dosyaları |
| Unreal (UE4/UE5) | Türkçe `.locres` içeren `_P` mod pak'ı | `Paks\~mods\TurkceYama_P.*` |
| GameMaker YYC | Kayıt klasörüne metin + Türkçe harfli fontlar | hiçbir şey |
| GameMaker VM | Türkçe `data.win` kopyası; bitmap fontlara ş ğ ı İ çizilir | hiçbir şey (isteğe bağlı "yerinde" mod yedekler) |
| Godot 3/4 | Yamalı pck kopyası: `tr.po` + `override.cfg` + fontlar | hiçbir şey |

## Makine çevirisi
Kaynaklar sırayla denenir; sınıra takılan atlanır:

| Kaynak | Ücret | Not |
|---|---|---|
| Claude (Anthropic) | ücretli | EN→TR'de en yüksek kalite |
| Google Gemini | ücretsiz katman | |
| DeepL | ayda 500.000 karakter ücretsiz | |
| Groq (açık modeller) | ücretsiz katman | çok hızlı |
| OpenRouter (`:free` modeller) | ücretsiz | öntanımlı Gemma 4 31B |
| Google Çeviri | anahtarsız | yoğun kullanımda geçici engel |
| Ollama (yerel) | ücretsiz, internetsiz | TranslateGemma önerilir |

- Yapay zekâ kaynaklarına oyunun adı ve aynı ekrandaki komşu metinler bağlam olarak verilir (PRIMARY/SECONDARY gibi
  belirsiz kelimeler oyunun anlamında çevrilir).
- **Gözden geçirme turu:** klasik çeviriden (DeepL/Google/yerel) gelen kısa arayüz metinleri bir yapay zekâ kaynağı tarafından
  bağlamıyla kontrol edilip düzeltilir ("Run: Çalıştır → Koş", "Attack: Saldırı → Saldır").
- Kurulum en çok 15 dakika bekletir; çeviri bitmemişse kalanı arka planda sürer, Unity oyunlarına oyun açıkken yüklenir.
- Ortak arayüz sözlüğü (`Arac\Ortak\arayuz.txt`) makine çevirisinden önce gelir.
- API anahtarları `%APPDATA%\TurkceYama\ceviri_kaynaklari.json` içinde Windows DPAPI ile şifreli saklanır.

## Unity eklentisinin yaptıkları
- `UI.Text`, `TextMeshPro`, `TextMesh` metinleri ekrana yazılırken Türkçesi konur; oyun kodu metni okuduğunda orijinali alır
  (oyun mantığı ve kayıtlar bozulmaz).
- Daktilo efektleri (harf harf yazılan, sonunda imleç olan ya da kalanı saydam tutulan metinler) Türkçe olarak aynı efektle yazılır.
- `--BAŞLIK--` gibi süslü başlıklar, BÜYÜK HARFLİ metinler (Türkçe İ/I kuralıyla), cümle içindeki renk etiketleri.
- Eksik Türkçe harfler için yedek yazı tipi; kalın (`<b>`) metinde yedek harflerin görünmez çıkması düzeltilir.
- Oyun BepInEx nesnesini yok etse bile (ör. ULTRAKILL) kendi gizli çalıştırıcısıyla çalışmayı sürdürür.
- Resimlerdeki yazılar: OCR ile bulunup Türkçe yeniden çizilen PNG'ler bellekte değiştirilir.
- Oyun içi tuşlar: **F10** Türkçe/Orijinal, **F9** çevirileri yeniden yükle, **F11** doku dökümü, **Shift+F11** metin dökümü.

## Sözlük biçimi (`Oyunlar\<oyun>\Ceviri\*.txt`, UTF-8)
```
// yorum
Quit Game=Oyundan Çık
Line one\nLine two=Birinci satır\nİkinci satır
Recovers {0} Health.={0} Can yeniler.        (sayılar otomatik eşlenir)
r:"^You got: (.+)!$"=Aldın: $1!               (regex; $1 ayrıca çevrilir)
```
Dosyalar alfabetik sırayla yüklenir (sonraki öncekini ezer): `00_otomatik.txt` makine çevirisi, `10_elle.txt` elle çeviriler.

## Kaynaktan derleme (geliştiriciler için)
- .NET 10 SDK. Projeler: `Kurucu` (WinForms arayüz), `Arac` (komut satırı aracı), `DokuArac` (OCR), `GmArac` (GameMaker),
  kök `TurkceYama.csproj` (Unity Mono eklentisi, net472).
- Eklenti için BepInEx 5 kurulu bir Unity Mono oyunu gerekir: `dotnet build TurkceYama.csproj -p:OyunKlasoru="C:\Oyun"`
  (ya da `TY_UNITY_OYUN` ortam değişkeni).
- GmArac için [UndertaleModTool](https://github.com/UnderminersTeam/UndertaleModTool) CLI klasörü: `-p:UtmtDir=...` (ya da `TY_UTMT`).
- Yayın paketi: `Yayinla.ps1 -Surum x.y.z` (derler, paketler, isteğe bağlı GitHub sürümü oluşturur).
- Ortam değişkenleri: `TY_KOK` (Kur.ps1 + Oyunlar), `TY_VERI` (Araclar/Calisma/Kurulu/Yedek), `TY_OBJ` (ara derleme klasörü),
  `TY_OLLAMA_EXE`.

## Lisans ve teşekkür
GPL-3.0 (GmArac, GPL lisanslı UndertaleModLib'i kullanır). Kullanılan/indirilen açık kaynak projeler:
[BepInEx](https://github.com/BepInEx/BepInEx) (LGPL), [Harmony](https://github.com/pardeike/Harmony) (MIT),
[XUnity.AutoTranslator](https://github.com/bbepis/XUnity.AutoTranslator) (MIT),
[AssetStudioMod](https://github.com/aelurum/AssetStudioMod) (MIT), [GDRE Tools](https://github.com/GDRETools/gdsdecomp) (MIT),
[repak](https://github.com/trumank/repak), [retoc](https://github.com/trumank/retoc) (MIT/Apache),
[UndertaleModTool](https://github.com/UnderminersTeam/UndertaleModTool) (GPL-3.0),
[dwyl/english-words](https://github.com/dwyl/english-words) (Unlicense), [LZMA SDK](https://www.7-zip.org/sdk.html) (kamu malı),
[Anthropic C# SDK](https://github.com/anthropics/anthropic-sdk-csharp) (MIT).

Oyun dosyaları ve oyunlardan çıkarılan metin/resimler bu depoda **bulunmaz**; araç bunları kullanıcının kendi bilgisayarında işler.
