using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace TurkceYamaArac
{
    /// <summary>
    /// Unity "UnityFS" paket (AssetBundle / Addressables .bundle, sıkıştırılmış data.unity3d) okuyucu.
    /// Bloklar (LZ4 / LZ4HC / LZMA / sıkıştırmasız) açılıp içteki seri dosyalar geçici bir dosyaya yazılır.
    /// </summary>
    public static class UnityFS
    {
        public static bool Mi(string yol)
        {
            try { using var f = File.OpenRead(yol); var b = new byte[8]; return f.Read(b, 0, 8) == 8 && Encoding.ASCII.GetString(b, 0, 7) == "UnityFS"; }
            catch { return false; }
        }

        static uint U32(BinaryReader r) { var b = r.ReadBytes(4); return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]); }
        static long I64(BinaryReader r) { var b = r.ReadBytes(8); long v = 0; foreach (var x in b) v = v << 8 | x; return v; }
        static ushort U16(BinaryReader r) { var b = r.ReadBytes(2); return (ushort)(b[0] << 8 | b[1]); }
        static string CStr(BinaryReader r) { var l = new List<byte>(); byte c; while ((c = r.ReadByte()) != 0) l.Add(c); return Encoding.UTF8.GetString(l.ToArray()); }
        static void Hizala(Stream s, int n) { long m = s.Position % n; if (m != 0) s.Position += n - m; }

        /// <summary>Paketi açar, içteki her dosyayı (ad, geçici dosya yolu) olarak verir. Çağıran geçici dosyaları siler.</summary>
        public static List<(string ad, string yol)> Ac(string paket, string geciciKlasor)
        {
            Directory.CreateDirectory(geciciKlasor);
            using var fs = File.OpenRead(paket);
            var r = new BinaryReader(fs);
            CStr(r); uint surum = U32(r); CStr(r); CStr(r);
            long boyut = I64(r); uint bilgiSikisik = U32(r), bilgiAcik = U32(r), bayrak = U32(r);
            if (surum >= 7) Hizala(fs, 16);
            long veriBasi;
            byte[] bilgiHam;
            if ((bayrak & 0x80) != 0)
            {
                veriBasi = fs.Position;
                fs.Position = fs.Length - bilgiSikisik;
                bilgiHam = r.ReadBytes((int)bilgiSikisik);
            }
            else
            {
                bilgiHam = r.ReadBytes((int)bilgiSikisik);
                if ((bayrak & 0x200) != 0) Hizala(fs, 16);
                veriBasi = fs.Position;
            }
            var bilgi = Coz(bilgiHam, (int)bilgiAcik, (int)(bayrak & 0x3F));
            var br = new BinaryReader(new MemoryStream(bilgi));
            br.ReadBytes(16);
            int blokSay = (int)U32(br);
            var bloklar = new List<(uint acik, uint sikisik, ushort bayrak)>();
            for (int i = 0; i < blokSay; i++) bloklar.Add((U32(br), U32(br), U16(br)));
            int dugumSay = (int)U32(br);
            var dugumler = new List<(long ofs, long boy, string ad)>();
            for (int i = 0; i < dugumSay; i++) { long o = I64(br), b = I64(br); U32(br); dugumler.Add((o, b, CStr(br))); }

            // Tüm blokları tek bir geçici akışa aç
            var tumYol = Path.Combine(geciciKlasor, Path.GetFileName(paket) + ".acik");
            using (var tum = File.Create(tumYol))
            {
                fs.Position = veriBasi;
                foreach (var (acik, sikisik, bb) in bloklar)
                {
                    var ham = r.ReadBytes((int)sikisik);
                    var cozulmus = Coz(ham, (int)acik, bb & 0x3F);
                    tum.Write(cozulmus, 0, cozulmus.Length);
                }
            }
            var sonuc = new List<(string, string)>();
            using (var tum = File.OpenRead(tumYol))
            {
                int n = 0;
                foreach (var (ofs, boy, ad) in dugumler)
                {
                    if (ad.EndsWith(".resS") || ad.EndsWith(".resource")) continue; // doku/ses verisi, metin yok
                    var hedef = Path.Combine(geciciKlasor, $"{Path.GetFileName(paket)}_{n++}");
                    using var h = File.Create(hedef);
                    tum.Position = ofs; Kopyala(tum, h, boy);
                    sonuc.Add((ad, hedef));
                }
            }
            File.Delete(tumYol);
            return sonuc;
        }

        static void Kopyala(Stream k, Stream h, long n)
        {
            var b = new byte[1 << 20];
            while (n > 0) { int o = k.Read(b, 0, (int)Math.Min(b.Length, n)); if (o <= 0) break; h.Write(b, 0, o); n -= o; }
        }

        static byte[] Coz(byte[] veri, int acikBoy, int tur) => tur switch
        {
            0 => veri,
            1 => Lzma(veri, acikBoy),
            2 or 3 => Lz4(veri, acikBoy),
            _ => throw new NotSupportedException($"UnityFS sıkıştırma türü {tur}")
        };

        /// <summary>Ham LZ4 blok çözücü.</summary>
        public static byte[] Lz4(byte[] g, int acikBoy)
        {
            var c = new byte[acikBoy]; int ip = 0, op = 0;
            while (ip < g.Length)
            {
                int token = g[ip++];
                int lit = token >> 4;
                if (lit == 15) { int b; do { b = g[ip++]; lit += b; } while (b == 255); }
                Buffer.BlockCopy(g, ip, c, op, lit); ip += lit; op += lit;
                if (ip >= g.Length) break;
                int ofs = g[ip] | g[ip + 1] << 8; ip += 2;
                int ml = token & 15;
                if (ml == 15) { int b; do { b = g[ip++]; ml += b; } while (b == 255); }
                ml += 4;
                int kaynak = op - ofs;
                for (int i = 0; i < ml; i++) c[op++] = c[kaynak++];   // örtüşmeli kopya
            }
            return c;
        }

        static byte[] Lzma(byte[] g, int acikBoy)
        {
            var dec = new SevenZip.Compression.LZMA.Decoder();
            dec.SetDecoderProperties(g[..5]);
            using var giris = new MemoryStream(g, 5, g.Length - 5);
            using var cikis = new MemoryStream(acikBoy);
            dec.Code(giris, cikis, g.Length - 5, acikBoy, null);
            return cikis.ToArray();
        }
    }
}
