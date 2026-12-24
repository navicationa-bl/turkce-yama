# Türkçe Yama

Oyunları kendi dosyalarının içinde Türkçeleştiren Windows programı. Oyunu seçip **Türkçe Yap** dersin; program metinleri bulur, çevirir, resimlerin üstündeki yazılarla birlikte oyunun içine yazar, yazı tiplerine eksik Türkçe harfleri ekler ve sonucu denetler.

## Kullanım
1. [Son sürümü](https://github.com/navicationa-bl/turkce-yama/releases/latest) indir, zip'i bir klasöre aç, `TurkceYama.exe`'yi çalıştır. Windows 10 ya da 11 (64 bit) gerekir. Program dijital olarak imzalı olmadığı için Windows uyarı gösterebilir: **Ek bilgi → Yine de çalıştır**.
2. **Ayarlar**'dan en az bir çeviri kaynağı ekle. Google Gemini'nin ücretsiz anahtarı yeterlidir. Anahtar girmezsen yaklaşık 1,3 GB'lık yerel model indirilir; daha yavaştır.
3. Soldan oyunu seç, **Türkçe Yap** de. Steam, Epic, GOG ve itch oyunları kendiliğinden listelenir; ötekiler için **Oyun ekle**.

Çevirileri ve resimleri tek tek görüp düzeltebilirsin; elle yazdığının üstüne yazılmaz. **Orijinale dön** oyunu ilk hâline getirir. Oyun güncellenirse yeniden **Türkçe Yap** demen yeterlidir, yalnız yeni metinler çevrilir.

## Desteklenen oyunlar
| Motor | Metin | Resim | Yazı tipi |
|---|---|---|---|
| Unity (Mono ve IL2CPP) | sahneler, veriler, oyun kodu | ✔ | TextMeshPro, uGUI |
| GameMaker | oyun kodu, dil dosyaları | ✔ | yazı tipi ve sprite harfler |
| Godot 3 / 4 | çeviri tabloları, sahneler, betikler | ✔ | ✔ |
| Unreal 4 / 5 | dil dosyaları (.locres), pak ve IoStore | – | oyunun kendi yazı tipleri |
| Ren'Py | bütün diyalog ve menüler | ✔ | ✔ |
| RPG Maker XP / VX / Ace / MV / MZ | veritabanı, haritalar, betikler | ✔ | ✔ |
| LÖVE (Balatro) | dil dosyaları, kod | ✔ | ✔ |
| .NET (XNA, FNA, MonoGame) | oyun kodu, gömülü ve .xnb verileri | ✔ | SpriteFont |
| HTML5, Electron, NW.js, Twine, Tyrano | sayfalar, betikler | ✔ | ✔ |
| Ötekiler | açıkta duran dil ve metin dosyaları | ✔ | ✔ |

Unity, GameMaker ve LÖVE desteği gerçek oyunlar açılarak denendi. Öteki motorlar şimdilik yalnız test dosyalarıyla sınandı; sorun çıkarsa **Orijinale dön** de ve [bildir](https://github.com/navicationa-bl/turkce-yama/issues).

Resimlerdeki yazılar ve canlı çeviri için Microsoft Visual C++ çalışma zamanı gerekir. Oyun oynanan bilgisayarların çoğunda vardır; yoksa program söyler ve [indirme adresini](https://aka.ms/vc14/vc_redist.x64.exe) açar. Kabartma, el yazısı ve çok küçük yazılı resimler olduğu gibi bırakılır.

Dosyaları çevrilemeyen oyunlarda **Canlı çeviri** kullanılabilir: oyun açıkken ekrandaki İngilizce yazıların yerinde Türkçesini gösterir, oyunun dosyalarına dokunmaz.

## Güvenlik
- Değişen her dosyanın aslı oyun klasöründeki `TurkceYama_Yedek` içinde durur; elektrik kesilse bile oyun geri alınabilir.
- Hile koruması bulunan oyunlara yama kurulmaz: dosya değiştirmek hesabın yasaklanmasına yol açabilir.
- Ağ üzerinden giden, kaydedilen ya da karşılaştırılan metinlere dokunulmaz.
- Oyunun metinleri, çevrilmek için seçtiğin çeviri hizmetine gönderilir. Anahtarlar yalnız bilgisayarında, Windows'un şifrelemesiyle saklanır.

## Derleme
.NET 10 SDK ve [UndertaleModTool CLI](https://github.com/UnderminersTeam/UndertaleModTool) gerekir (`TY_UTMT` ortam değişkeni klasörünü gösterir). Paket: `Yayinla.ps1 -Surum 2.0.0`. Testler: `Testler` projesini çalıştır.

Lisans: [GPL-3.0](LICENSE). Kullanılan projeler: [LISANSLAR.txt](LISANSLAR.txt).
