namespace TurkceYama;

/// <summary>Metnin oyundaki görevi. Çeviri üslubunu ve öncelik sırasını belirler.</summary>
public enum MetinTuru
{
    Bilinmiyor = 0,
    /// <summary>Düğme, menü, ayar adı: kısa emir ya da isim.</summary>
    Arayuz = 1,
    /// <summary>Karakter konuşması.</summary>
    Diyalog = 2,
    /// <summary>Oyuncunun seçtiği cevap.</summary>
    Secenek = 3,
    /// <summary>Eşya, yetenek, görev açıklaması.</summary>
    Aciklama = 4,
    /// <summary>Eşya, yer, düşman, yetenek adı.</summary>
    Ad = 5,
    /// <summary>Eğitim ve ipucu.</summary>
    Egitim = 6,
    /// <summary>Hata, durum, bildirim.</summary>
    Sistem = 7,
    /// <summary>Anlatım, kitap, not.</summary>
    Anlati = 8,
    /// <summary>Resmin üstündeki yazı.</summary>
    Gorsel = 9,
}

/// <summary>
/// Oyundan çıkarılan tek metin. Motor aynı gezintiyi hem çıkarırken hem yazarken yapar; Kimlik iki gezintide de aynıdır,
/// bu yüzden aynı İngilizce söz farklı yerlerde farklı çevrilebilir.
/// </summary>
public sealed class Metin
{
    /// <summary>Kararlı adres: dosya|nesne|alan. Oyun güncellense de aynı metin aynı kimliği taşır.</summary>
    public string Kimlik = "";
    /// <summary>Oyundaki ham metin (etiketleri, kodları ve satır sonlarıyla).</summary>
    public string Kaynak = "";
    public MetinTuru Tur;
    /// <summary>Konuşan karakter (biliniyorsa).</summary>
    public string Konusan;
    /// <summary>Oyunun kendi dil anahtarı ("menu_quit_confirm"): anlamı ele verir.</summary>
    public string Anahtar;
    /// <summary>Aynı sahne/dosya/tablo: komşu metinler bağlam olur.</summary>
    public string Yer = "";
    /// <summary>Çeviriciye yardımcı not ("ekrandaki tuş adı araya girer" gibi).</summary>
    public string Not;
    /// <summary>Bir satıra sığan harf sayısı ve satır sayısı; 0: bilinmiyor.</summary>
    public int SatirGenisligi, SatirSayisi;
    /// <summary>Satırlar tek bir akan cümlenin parçaları (dizi hâlinde saklanan metin): çeviriden önce birleştirilir.</summary>
    public bool Sarili;
    /// <summary>
    /// Kodda parçalar hâlinde duran cümle ("Press '" + tuş + "' to jump"). Kaynak alanında araya giren değişkenler
    /// ⟪1⟫, ⟪2⟫… ile gösterilir; çeviride sıraları korunur ki parçalar geri bölünebilsin.
    /// </summary>
    public bool Birlesik;
    /// <summary>Oyun kodunun metnin içinde aradığı parçalar ("PLAYERNAME", ";"): çeviride aynen ve aynı sayıda kalmalı.</summary>
    public List<string> Koru;
}

/// <summary>Motor gezinirken bulduğu her metni buna verir: çıkarırken kaydeder ve null döner, yazarken Türkçesini döner.</summary>
public interface IMetinAlici
{
    string Al(Metin m);
}

/// <summary>Yalnız delege ile alıcı.</summary>
public sealed class MetinAlici(Func<Metin, string> f) : IMetinAlici { public string Al(Metin m) => f(m); }
