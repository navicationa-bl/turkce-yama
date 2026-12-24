using TurkceYama.Ceviri;
using TurkceYama.Motorlar;

namespace TurkceYama.Isler;

/// <summary>Komut satırı: arayüzün yaptığı her iş buradan da yapılabilir (deneme ve otomasyon için).</summary>
public static class Komut
{
    public static async Task<int> Calistir(string[] a, CancellationToken iptal = default)
    {
        bool json = a.Contains("--json"); if (json) Console.OutputEncoding = new System.Text.UTF8Encoding(false); var g = json ? Gunluk.Json() : Gunluk.Konsol(a.Contains("--ayrinti")); a = a.Where(x => x is not ("--ayrinti" or "--json")).ToArray();
        if (a.Length == 0) { Console.WriteLine("Komutlar: liste | tani <klasör> | cikar <oyun> | cevir <oyun> | kur <oyun> | kaldir <oyun> | yap <oyun> | metinler <oyun> [aranan] | ceviriler <oyun> [aranan]"); return 2; }
        try
        {
            switch (a[0])
            {
                case "liste": foreach (var o in Oyunlar.Hepsi()) Console.WriteLine($"{o.Ad,-44} {o.Motor?.Ad ?? "-",-14} {(Yedek.Kurulu(o.Kok) ? "TÜRKÇE" : ""),-7} {o.Magaza,-7} {o.Kok}"); return 0;
                case "kaynaklar":
                    // her kaynağa küçük bir deneme isteği
                    await Task.WhenAll(Kaynaklar.Yukle().Kur(g, a.Contains("yerel")).Where(s => a.Length < 2 || a[1..].Contains(s.Kod)).Select(async s =>
                    {
                        var z = System.Diagnostics.Stopwatch.StartNew(); string r;
                        try
                        {
                            if (s.Sohbet) r = await s.Sor(Yonerge.Sistem("Test", null, Ayarlar.Simdiki, true), "{\"items\":[{\"i\":1,\"en\":\"Whatever floats your boat.\",\"type\":\"dialogue\"},{\"i\":2,\"en\":\"Forces 1 card to always be selected\",\"type\":\"description\"},{\"i\":3,\"en\":\"Reload\",\"type\":\"ui\"}]}", iptal);
                            else r = string.Join(" | ", await s.Cevir(new[] { "Whatever floats your boat.", "Reload" }, "video game", iptal));
                        }
                        catch (Exception e) { r = "HATA " + e.GetType().Name + ": " + e.Message; }
                        Console.WriteLine($"{s.Ad} [{z.Elapsed.TotalSeconds:0.0} sn]{(s.Engelli ? " (engelli: " + s.EngelNedeni + ")" : "")}: {r?.Replace("\n", " ")}");
                    })); return 0;
                case "tani": { var o = Oyunlar.Klasorden(a[1]); var d = Guvenlik.Denetle(o.Kok); Console.WriteLine($"{o.Ad} | {o.Motor?.Ad ?? "tanınmadı"} | {o.Kok} | resmî Türkçe: {o.Motor?.ResmiTurkce(o) ?? "yok"} | koruma: {d.HileKorumasi ?? "yok"} | çevrimiçi: {string.Join(",", d.Cevrimici)} | kilit: {d.Kilitli ?? "yok"}"); return 0; }
            }
            var oyun = Bul(a[1]); if (oyun.Motor == null) { g.Hata("Bu oyunun motoru tanınmadı: " + oyun.Kok); return 1; }
            using var t = new Turkcelestirici(oyun, g);
            switch (a[0])
            {
                case "cikar": foreach (var n in t.Cikar(iptal, a.Contains("resim") || t.P.Bilgi("resim") == "1" && !a.Contains("resimsiz")).notlar) g.Yaz(n); break;
                case "cevir": { List<Saglayici> s = null; if (a.Length > 2) s = Kaynaklar.Yukle().Kur(g).Where(x => a[2..].Contains(x.Kod)).ToList(); var o = await t.Cevir(iptal, s); g.Yaz($"Toplam {o.Toplam:N0}, hazır {o.Hazir:N0}, yeni {o.Yeni:N0} ({string.Join(", ", o.Kaynaga.Select(k => k.Key + " " + k.Value))}), kalan {o.Kalan:N0}. {o.Neden}"); break; }
                case "sifirla": t.P.Sifirla(); g.Iyi("Çeviriler silindi; elle düzeltilenler duruyor."); break;
                case "kunye": Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(t.P.Bilgi<Kunye>("kunye"), new System.Text.Json.JsonSerializerOptions(Kunye.Duz) { WriteIndented = true })); break;
                case "kur": { var s = t.Kur(iptal, !a.Contains("resimsiz")); g.Iyi($"Yazıldı: {s.Yazilan:N0} metin, {s.Dosya} dosya; eksik {s.Eksik:N0}; doğrulanan %{s.Oran * 100:0.0}"); foreach (var n in s.Notlar) g.Yaz(n); break; }
                case "kaldir": { var (ge, gu) = t.Kaldir(); g.Iyi($"{ge} dosya orijinaline döndü" + (gu > 0 ? $", {gu} dosya oyun güncellendiği için zaten yeniydi" : "")); break; }
                case "yap": t.Cikar(iptal, !a.Contains("resimsiz")); await t.Cevir(iptal); goto case "kur";
                case "dene": { var s = await new OtoDeneme(oyun, g).DeneVeOnar(iptal); DenemeYaz(g, s); break; }
                case "tam":
                    {
                        // arayüzün "Türkçe Yap" düğmesi: metinler → çeviri → oyuna yazma → deneme. Çeviri yarım kalsa da hazır olanlar oyuna girer
                        g.Yaz("@adim cikar"); t.Cikar(iptal, !a.Contains("resimsiz")); g.Yaz("@adim cevir"); Cevirmen.Ozet oz = null; try { oz = await t.Cevir(iptal); } catch (InvalidOperationException e) when (t.P.Ceviriler().Count > 0) { g.Uyar(e.Message + " Hazır çevirilerle sürülüyor."); } if (oz is { Kalan: > 0 }) g.Uyar($"{oz.Kalan:N0} metin henüz çevrilemedi ({oz.Neden}). Sonra yeniden \"Türkçe Yap\" dersen kaldığı yerden sürer.");
                        g.Yaz("@adim kur"); var ks = t.Kur(iptal, !a.Contains("resimsiz")); if (ks.Yazilan == 0) { g.Hata("Oyuna yazılacak çeviri bulunamadı."); return 1; } g.Iyi($"{ks.Yazilan:N0} metin oyuna yazıldı{(ks.Eksik > 0 ? $", {ks.Eksik:N0} metin İngilizce kaldı" : "")}; geri okumada %{ks.Oran * 100:0.#} doğrulandı."); foreach (var n in ks.Notlar) g.Yaz("@not " + n); if (a.Contains("denemesiz")) break; g.Yaz("@adim dene"); DenemeYaz(g, await new OtoDeneme(oyun, g).DeneVeOnar(iptal)); break;
                    }
                case "resimler": foreach (var v in t.P.Gorseller().Values.Where(v => v.Durum != "yok")) Console.WriteLine($"{v.Durum,-7} {v.Ad} | {string.Join(" / ", System.Text.Json.JsonSerializer.Deserialize<ResimKaydi>(v.Kaynak).Blok.Select(b => string.Join(" ", b.L.Select(l => l.M))))} | {v.Dosya}"); break;
                case "metinler": foreach (var m in t.P.Metinler().Where(m => a.Length < 3 || m.Kaynak.Contains(a[2], StringComparison.OrdinalIgnoreCase) || m.Kimlik.Contains(a[2], StringComparison.OrdinalIgnoreCase))) Console.WriteLine($"{m.Kimlik} [{m.Tur}{(m.Konusan != null ? ":" + m.Konusan : "")}] {m.Kaynak.Replace("\n", "\\n")}"); break;
                case "ceviriler": { var c = t.P.Ceviriler(); foreach (var m in t.P.Metinler().Where(m => a.Length < 3 || m.Kaynak.Contains(a[2], StringComparison.OrdinalIgnoreCase) || m.Kimlik.Contains(a[2], StringComparison.OrdinalIgnoreCase))) Console.WriteLine(c.TryGetValue((m.Kaynak, Proje.Sinif(m.Tur)), out var k) ? $"[{k.Kaynakci}{(k.Sorun != null ? "!" + k.Sorun : "")}] {m.Kaynak.Replace("\n", "\\n")}\n      → {k.Hedef.Replace("\n", "\\n")}" : $"[YOK] {m.Kaynak.Replace("\n", "\\n")}"); break; }
                default: g.Hata("Bilinmeyen komut: " + a[0]); return 2;
            }
            return 0;
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException) { g.Hata(e.Message); g.Ayrinti(e.ToString()); return 1; }
        finally { using var ben = System.Diagnostics.Process.GetCurrentProcess(); g.Ayrinti($"En çok {ben.PeakWorkingSet64 >> 20:N0} MB bellek, {(DateTime.Now - ben.StartTime).TotalSeconds:0.0} sn"); }
    }
    static void DenemeYaz(Gunluk g, OtoDeneme.Sonuc s) { if (!s.Acildi) g.Uyar(s.Not); else if (s.Coktu) g.Hata("Oyun açılışta kapanıyor: " + s.Not); else if (s.TurkceGoruldu) g.Iyi("Oyun açıldı ve ekranda Türkçe göründü."); else g.Uyar("Oyun sorunsuz açıldı; ilk ekranda Türkçe yazı görülemedi (yazısız bir açılış ekranı olabilir)."); if (s.Goruntu != null) g.Yaz("@goruntu " + s.Goruntu); }
    public static Oyun Bul(string s)
    {
        if (Directory.Exists(s) || File.Exists(s)) return Oyunlar.Klasorden(s);
        var l = Oyunlar.Hepsi(); return l.FirstOrDefault(o => o.Ad.Equals(s, StringComparison.OrdinalIgnoreCase)) ?? l.FirstOrDefault(o => o.Ad.Contains(s, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException("Oyun bulunamadı: " + s);
    }
}
