using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using TurkceYama;
using TurkceYama.Motorlar.Godot;

namespace TyTest;

static partial class Program
{
    static void EsitN<T>(string ne, T beklenen, T gelen) => Esit(beklenen, gelen, ne); static void DogruN(string ne, bool k) => Dogru(k, ne);
    static byte[] PckKur(int surum, bool gomulu, Dictionary<string, byte[]> dosya)
    {
        using var m = new MemoryStream(); using var w = new BinaryWriter(m); if (gomulu) { w.Write((byte)'M'); w.Write((byte)'Z'); w.Write(new byte[1000]); } long bas = m.Position; w.Write("GDPC"u8); w.Write(surum); w.Write(surum == 1 ? 3 : 4); w.Write(2); w.Write(0); long tabanYeri = 0, dizinYeri = 0; if (surum >= 2) { w.Write(gomulu || surum == 3 ? 2 : 0); tabanYeri = m.Position; w.Write(0L); } if (surum == 3) { dizinYeri = m.Position; w.Write(0L); } w.Write(new byte[64]);
        int dizinBoy = 4 + dosya.Sum(d => 4 + (Encoding.UTF8.GetByteCount(d.Key) + 3) / 4 * 4 + 32 + (surum >= 2 ? 4 : 0)); long taban = surum == 1 ? 0 : (m.Position + (surum == 2 ? dizinBoy : 0) + 31) / 32 * 32, yer = surum == 1 ? m.Position + dizinBoy : taban; var konum = new Dictionary<string, long>(); long k = yer; foreach (var (a, v) in dosya) { k = (k + 31) / 32 * 32; konum[a] = k; k += v.Length; }
        void Dizin() { w.Write(dosya.Count); foreach (var (a, v) in dosya) { var ad = Encoding.UTF8.GetBytes(a); int u = (ad.Length + 3) / 4 * 4; w.Write(u); w.Write(ad); w.Write(new byte[u - ad.Length]); w.Write(konum[a] - (surum == 1 ? 0 : taban)); w.Write((long)v.Length); w.Write(MD5.HashData(v)); if (surum >= 2) w.Write(0); } }
        if (surum < 3) Dizin(); foreach (var (a, v) in dosya) { while (m.Position < konum[a]) w.Write((byte)0); w.Write(v); } if (surum == 3) { long d = m.Position; Dizin(); long son = m.Position; m.Position = dizinYeri; w.Write(d - bas); m.Position = son; } if (surum >= 2) { long son = m.Position; m.Position = tabanYeri; w.Write(gomulu || surum == 3 ? taban - bas : taban); m.Position = son; } if (gomulu) { long boy = m.Position - bas; w.Write(boy); w.Write("GDPC"u8); } return m.ToArray();
    }

    static void T_GodotPck()
    {
        var kok = Path.Combine(Yollar.Gecici, "tst_gd_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(kok); try
        {
            foreach (var (surum, gomulu) in new[] { (1, false), (1, true), (2, false), (2, true), (3, false), (3, true) })
            {
                var rg = new Random(surum * 7 + (gomulu ? 1 : 0)); var d = new Dictionary<string, byte[]>(); for (int i = 0; i < 40; i++) { var v = new byte[rg.Next(1, 5000)]; rg.NextBytes(v); d[$"res://klasor/dosya{i}.bin"] = v; } var ham = PckKur(surum, gomulu, d); var yol = Path.Combine(kok, $"oyun{surum}{gomulu}.pck"); File.WriteAllBytes(yol, ham); var ad = $"pck {surum}{(gomulu ? " gömülü" : "")}";
                var yeni = new Dictionary<string, byte[]>(d) { ["res://klasor/dosya0.bin"] = new byte[9000], ["res://klasor/dosya39.bin"] = "kısa"u8.ToArray(), ["res://çok/uzun/bir/klasör/adı/yeni_tablo.en.po"] = "yeni"u8.ToArray() }; for (int i = 0; i < 30; i++) yeni[$"res://eklenen/uzunca_bir_dosya_adi_{i}.txt"] = Encoding.UTF8.GetBytes("içerik " + i);
                using (var p = new GodotPck(File.OpenRead(yol))) { EsitN(ad + " dosya sayısı", 40, p.Dosyalar.Count); DogruN(ad + " okuma", d.All(x => p.Oku(p.Al(x.Key)).SequenceEqual(x.Value))); foreach (var (a, v) in yeni) if (!d.TryGetValue(a, out var e) || !e.SequenceEqual(v)) p.Koy(a, v); var (parca, ek) = p.Hazirla(); p.Dispose(); var y = new Yedek(kok); y.KoyYerinde(yol, parca, ek); }
                using (var p = new GodotPck(File.OpenRead(yol))) { EsitN(ad + " yeni dosya sayısı", yeni.Count, p.Dosyalar.Count); DogruN(ad + " yazılanlar yerinde", yeni.All(x => p.Al(x.Key) is { } g && p.Oku(g).SequenceEqual(x.Value) && g.Ozet.SequenceEqual(MD5.HashData(x.Value)))); }
                using (var s = new Yedek(kok).AsilAc(yol)) { var m = new MemoryStream(); s.CopyTo(m); DogruN(ad + " yamalıyken orijinali okunur", m.ToArray().SequenceEqual(ham)); } new Yedek(kok).GeriAl(); DogruN(ad + " geri alma birebir", File.ReadAllBytes(yol).SequenceEqual(ham)); File.Delete(yol);
            }
            // yazma yarıda kesilirse de geri alınır
            var h2 = PckKur(1, false, new() { ["res://a.txt"] = new byte[3000], ["res://b.txt"] = new byte[3000] }); var y2 = Path.Combine(kok, "yarim.pck"); File.WriteAllBytes(y2, h2); using (var p = new GodotPck(File.OpenRead(y2))) { p.Koy("res://a.txt", new byte[5000]); var (parca, ek) = p.Hazirla(); p.Dispose(); new Yedek(kok).KoyYerinde(y2, parca, ek); }
            var defter = Path.Combine(kok, Yedek.KlasorAdi, "kayit.json"); File.WriteAllText(defter, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(defter), "\"Boy\": \\d+", "\"Boy\": -1")); using (var f = File.OpenWrite(y2)) f.SetLength(f.Length - 700); new Yedek(kok).GeriAl(); DogruN("yarıda kesilen yerinde yazma geri alınır", File.ReadAllBytes(y2).SequenceEqual(h2));
        }
        finally { Directory.Delete(kok, true); }
    }

    static void T_GodotBetik()
    {
        var s = "extends Node\n\nconst ID_KAPI = \"door_open\"\nvar title := \"Main Menu\"\nvar lines = [\"Hello there, traveler!\", \"How are you today?\"]\nonready var etiket = $UI/Label\n\nfunc _ready():\n\tetiket.text = \"Press \" + tus + \" to jump\"\n\tif state == \"idle state now\":\n\t\tget_node(\"UI/Panel One\").show()\n\tlabel.text = \"Score: %d\" % puan\n\tshow_message(\"Bob\", \"Watch your step!\")\n\tvar a = {\"name\": \"Sword\", \"desc\": \"A sharp blade of old.\"}\n\tprint(\"debug text goes here\")\n\tbtn.connect(\"pressed\", self, \"_on_pressed\")\n\tx.text = tr(\"One \" + \"two three\")\n\tmatch mod:\n\t\t\"easy mode text\":\n\t\t\tpass\n\ty.text = \"Yes\" if ok else \"No\"\n";
        var b = new GodotBetik(Encoding.UTF8.GetBytes(s)); EsitN("çözülemeyen satır", 0, b.Atlanan); var y = b.Yazilar.ToDictionary(x => x.Metin); foreach (var g in new[] { "Main Menu", "Hello there, traveler!", "Score: %d", "Watch your step!", "Yes", "No", "A sharp blade of old." }) DogruN("bulundu: " + g, y.ContainsKey(g)); foreach (var g in new[] { "idle state now", "UI/Panel One", "debug text goes here", "pressed", "_on_pressed", "easy mode text", "name" }) DogruN("iç metin: " + g, !y.ContainsKey(g)); DogruN("karşılaştırılan anahtar", b.Anahtarlar.Contains("idle state now") && b.Anahtarlar.Contains("easy mode text")); EsitN("konuşan", "Bob", y["Watch your step!"].Konusan); DogruN("biçim", y["Score: %d"].Bicim);
        var z = b.Zincirler.Single(q => !q.Sabit); EsitN("zincir parçası", 3, z.Parca.Count); var t = b.Zincirler.Single(q => q.Sabit); DogruN("bölünmüş sabit tr()", t.Tr); b.Birlestir(z, "Zıplamak için {0} tuşuna bas"); b.TekYap(t, "Bir iki \"üç\""); b.Degistir(y["Yes"].J, "Evet"); var r = Encoding.UTF8.GetString(b.Sonuc());
        DogruN("zincir yazımı", r.Contains("etiket.text = \"Zıplamak için {0} tuşuna bas\".format([tus])")); DogruN("tek sabit", r.Contains("tr(\"Bir iki \\\"üç\\\"\")")); DogruN("öteki satırlar aynı", r.Contains("y.text = \"Evet\" if ok else \"No\"") && r.Contains("if state == \"idle state now\":")); EsitN("yeniden okunur", 0, new GodotBetik(b.Sonuc()).Atlanan);
    }
}
