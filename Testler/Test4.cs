using System.Diagnostics;
using System.Text;
using TurkceYama;
using TurkceYama.Motorlar;
using TurkceYama.Motorlar.Unreal;

namespace TyTest;

static partial class Program
{
    static void FYaz(BinaryWriter w, string s, bool bos1 = false) { if (s.Length == 0 && !bos1) { w.Write(0); return; } if (s.All(c => c < 128)) { w.Write(s.Length + 1); w.Write(Encoding.ASCII.GetBytes(s)); w.Write((byte)0); } else { w.Write(-(s.Length + 1)); w.Write(Encoding.Unicode.GetBytes(s)); w.Write((short)0); } }
    static byte[] Varlik(Action<BinaryWriter> f) { using var m = new MemoryStream(); using var w = new BinaryWriter(m); var r = new Random(3); var c = new byte[700]; r.NextBytes(c); w.Write(c); f(w); r.NextBytes(c); w.Write(c); return m.ToArray(); }

    static void T_Unreal()
    {
        const string A1 = "0123456789ABCDEF0123456789ABCDEF", A2 = "AAAABBBBCCCCDDDDEEEEFFFF00001111", A3 = "11112222333344445555666677778888"; Esit(0xCBF43926u, UeCrcAscii("123456789"), "crc tablosu"); var repak = AracKutusu.HazirlaBekle("repak"); var ana = Path.Combine(Yollar.Gecici, "tst_ue_" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (var (surum, sik, dilli) in new[] { ("V5", "Zlib", true), ("V8B", "Zstd", false), ("V9", "LZ4", true), ("V11", "Oodle", false), ("V11", null, true) })
            {
                var ad = $"{surum}/{sik ?? "düz"}{(dilli ? "/dilli" : "")}"; var kok = Path.Combine(ana, ad.Replace('/', '_')); var icerik = Path.Combine(ana, "ic_" + ad.Replace('/', '_')); void D(string y, byte[] v) { y = Path.Combine(icerik, y); Directory.CreateDirectory(Path.GetDirectoryName(y)); File.WriteAllBytes(y, v); }
                D("Oyun/Content/UI/WBP_Menu.uexp", Varlik(w => { w.Write(0u); w.Write((byte)0); w.Write(0); FYaz(w, A1); FYaz(w, "Start Game"); w.Write(new byte[9]); w.Write(8u); w.Write((byte)0); FYaz(w, "Menu"); FYaz(w, A2); FYaz(w, "It’s time to go"); w.Write((byte)0x29); w.Write((byte)1); w.Write((byte)0x1F); w.Write("Press any key to continue\0"u8); w.Write((byte)0x1F); w.Write(Encoding.ASCII.GetBytes(A3 + "\0")); w.Write((byte)0x1F); w.Write((byte)0); }));
                D("Oyun/Content/Data/ST_Items.uasset", Varlik(w => { w.Write("StringTable\0"u8); FYaz(w, "ST_Items"); w.Write(2); FYaz(w, "sword_name"); FYaz(w, "Iron Sword"); FYaz(w, "sword_desc"); FYaz(w, "A heavy blade forged long ago."); })); D("Oyun/Content/Textures/T_Kaya.uasset", Varlik(w => { w.Write(0u); w.Write((byte)0); w.Write(0); FYaz(w, "FFFF2222333344445555666677778888"); FYaz(w, "Hidden texture text"); })); D("Oyun/Content/Buyuk.umap", Varlik(w => { var c = new byte[300000]; new Random(5).NextBytes(c.AsSpan(0, 150000)); w.Write(c); }));
                if (dilli) { var l = Locres.Yeni(new[] { new Locres.Girdi { Ad = "", Anahtar = A1, Metin = "Start Game", KaynakOzet = Locres.Ozet("Start Game") }, new Locres.Girdi { Ad = "HUD", Anahtar = "health", Metin = "Health: {0}", KaynakOzet = 5 } }); D("Oyun/Content/Localization/Game/en/Game.locres", l.Yaz()); l.Adlar[0].l[0].Metin = "Spiel starten"; D("Oyun/Content/Localization/Game/de/Game.locres", l.Yaz()); }
                var paks = Path.Combine(kok, "Oyun", "Content", "Paks"); Directory.CreateDirectory(paks); var p = new ProcessStartInfo(repak) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true }; foreach (var a in new[] { "pack", "-q", "--version", surum }.Concat(sik == null ? Array.Empty<string>() : new[] { "--compression", sik }).Concat(new[] { icerik, Path.Combine(paks, "Oyun-WindowsNoEditor.pak") })) p.ArgumentList.Add(a); using (var s = Process.Start(p)) { var h = s.StandardError.ReadToEnd(); s.WaitForExit(); if (s.ExitCode != 0) { Dogru(false, ad + " repak: " + h.Split('\n')[0]); continue; } }
                using (var pak = new UePak(Path.Combine(paks, "Oyun-WindowsNoEditor.pak"))) { Esit(dilli ? 6 : 4, pak.Dosyalar.Count, ad + " dosya sayısı"); Dogru(pak.Dosyalar.All(d => d.Oku().SequenceEqual(File.ReadAllBytes(Path.Combine(icerik, d.Yol)))), ad + " içerik birebir"); }
                var o = new Oyun { Ad = "Oyun", Kok = kok }; o.Motor = Motor.Bul(o); Esit("Unreal Engine", o.Motor?.Ad, ad + " motor"); Dogru(o.Motor.ResmiTurkce(o) == null, ad + " resmî Türkçe yok"); var l1 = new List<string>(); o.Motor.Gez(new Baglam { Oyun = o, Yedek = new Yedek(kok), Metinler = new MetinAlici(m => { l1.Add(m.Kaynak); return null; }) });
                foreach (var g in new[] { "Start Game", "It’s time to go", "Press any key to continue", "Iron Sword", "A heavy blade forged long ago." }.Concat(dilli ? new[] { "Health: {0}" } : Array.Empty<string>())) Esit(1, l1.Count(x => x == g), ad + " bulundu: " + g); Dogru(!l1.Contains("Hidden texture text"), ad + " doku varlığı atlandı");
                var y = new Yedek(kok); o.Motor.Gez(new Baglam { Oyun = o, Yedek = y, Yaz = true, Metinler = new MetinAlici(m => "Ğ " + m.Kaynak) }); Dogru(File.Exists(Path.Combine(paks, "~mods", "TurkceYama_P.pak")), ad + " paket kuruldu"); var ham = new HashSet<string>(); o.Motor.Gez(new Baglam { Oyun = o, Yedek = new Yedek(kok), Yamali = true, Ham = ham }); Dogru(l1.All(x => ham.Contains("Ğ " + x)), ad + " yazılanlar pakette: " + string.Join(" | ", l1.Where(x => !ham.Contains("Ğ " + x)))); new Yedek(kok).GeriAl(); Dogru(!Directory.Exists(Path.Combine(paks, "~mods")), ad + " iz bırakmadan kaldırıldı");
            }
        }
        finally { if (Directory.Exists(ana)) Directory.Delete(ana, true); }
    }
    static uint UeCrcAscii(string s) { uint c = ~0u; foreach (var ch in s) { c ^= ch; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? c >> 1 ^ 0xEDB88320 : c >> 1; } return ~c; }
}
