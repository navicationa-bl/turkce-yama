using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace TurkceYamaArac
{
    /// <summary>
    /// Unreal Engine .locres okuyucu/yazıcı (sürüm 0-3).
    /// Biçim açık kaynak UE kaynak kodundaki TextLocalizationResource.cpp ile aynıdır.
    /// Yazarken anahtar/kaynak hash'leri orijinal dosyadan aynen korunur; yalnızca çeviri metinleri değişir.
    /// </summary>
    public sealed class Locres
    {
        static readonly byte[] Sihir = { 0x0E, 0x14, 0x74, 0x75, 0x67, 0x4A, 0x03, 0xFC, 0x4A, 0x15, 0x90, 0x9D, 0xC3, 0x37, 0x7F, 0x1B };

        public sealed class Girdi
        {
            public string AdAlani = "", Anahtar = "", Metin = "";
            public uint AnahtarHash, KaynakHash;
        }
        public sealed class AdAlani
        {
            public string Ad = ""; public uint Hash;
            public List<Girdi> Girdiler = new List<Girdi>();
        }

        public byte Surum;
        public List<AdAlani> AdAlanlari = new List<AdAlani>();

        public IEnumerable<Girdi> Hepsi() { foreach (var a in AdAlanlari) foreach (var g in a.Girdiler) yield return g; }

        public static Locres Oku(string yol)
        {
            var l = new Locres();
            using var br = new BinaryReader(File.OpenRead(yol));
            var bas = br.ReadBytes(16);
            bool sihirli = true;
            for (int i = 0; i < 16; i++) if (bas[i] != Sihir[i]) { sihirli = false; break; }
            List<string> tablo = null;
            if (!sihirli) { br.BaseStream.Position = 0; l.Surum = 0; }
            else
            {
                l.Surum = br.ReadByte();
                long ofs = br.ReadInt64();
                long don = br.BaseStream.Position;
                br.BaseStream.Position = ofs;
                int n = br.ReadInt32();
                tablo = new List<string>(n);
                for (int i = 0; i < n; i++) { tablo.Add(FOku(br)); if (l.Surum >= 3) br.ReadInt32(); }
                br.BaseStream.Position = don;
                if (l.Surum >= 2) br.ReadUInt32(); // toplam girdi sayısı
            }
            uint nsSay = br.ReadUInt32();
            for (uint i = 0; i < nsSay; i++)
            {
                var a = new AdAlani();
                if (l.Surum >= 2) a.Hash = br.ReadUInt32();
                a.Ad = FOku(br);
                uint kSay = br.ReadUInt32();
                for (uint k = 0; k < kSay; k++)
                {
                    var g = new Girdi { AdAlani = a.Ad };
                    if (l.Surum >= 2) g.AnahtarHash = br.ReadUInt32();
                    g.Anahtar = FOku(br);
                    g.KaynakHash = br.ReadUInt32();
                    if (l.Surum >= 1) { int idx = br.ReadInt32(); g.Metin = idx >= 0 && idx < tablo.Count ? tablo[idx] : ""; }
                    else g.Metin = FOku(br);
                    a.Girdiler.Add(g);
                }
                l.AdAlanlari.Add(a);
            }
            return l;
        }

        public void Yaz(string yol)
        {
            using var ms = new MemoryStream();
            using var bw = new BinaryWriter(ms);
            var tablo = new List<string>();
            var sira = new Dictionary<string, int>(StringComparer.Ordinal);
            var sayac = new List<int>();
            int Indeks(string s)
            {
                if (!sira.TryGetValue(s, out int i)) { i = tablo.Count; sira[s] = i; tablo.Add(s); sayac.Add(0); }
                sayac[i]++; return i;
            }
            long ofsYeri = 0;
            if (Surum >= 1)
            {
                bw.Write(Sihir); bw.Write(Surum);
                ofsYeri = ms.Position; bw.Write(0L);
                if (Surum >= 2) { int t = 0; foreach (var a in AdAlanlari) t += a.Girdiler.Count; bw.Write((uint)t); }
            }
            bw.Write((uint)AdAlanlari.Count);
            foreach (var a in AdAlanlari)
            {
                if (Surum >= 2) bw.Write(a.Hash);
                FYaz(bw, a.Ad);
                bw.Write((uint)a.Girdiler.Count);
                foreach (var g in a.Girdiler)
                {
                    if (Surum >= 2) bw.Write(g.AnahtarHash);
                    FYaz(bw, g.Anahtar);
                    bw.Write(g.KaynakHash);
                    if (Surum >= 1) bw.Write(Indeks(g.Metin)); else FYaz(bw, g.Metin);
                }
            }
            if (Surum >= 1)
            {
                long ofs = ms.Position;
                bw.Write(tablo.Count);
                for (int i = 0; i < tablo.Count; i++) { FYaz(bw, tablo[i]); if (Surum >= 3) bw.Write(sayac[i]); }
                ms.Position = ofsYeri; bw.Write(ofs);
            }
            File.WriteAllBytes(yol, ms.ToArray());
        }

        public static string FOku(BinaryReader br)
        {
            int n = br.ReadInt32();
            if (n == 0) return "";
            if (n > 0) { var b = br.ReadBytes(n); return Encoding.Latin1.GetString(b, 0, n - 1); }
            n = -n; var u = br.ReadBytes(n * 2); return Encoding.Unicode.GetString(u, 0, (n - 1) * 2);
        }

        public static void FYaz(BinaryWriter bw, string s)
        {
            if (string.IsNullOrEmpty(s)) { bw.Write(1); bw.Write((byte)0); return; } // UE boş metni de "\0" ile yazar
            bool ascii = true; foreach (char c in s) if (c > 127) { ascii = false; break; }
            if (ascii) { bw.Write(s.Length + 1); bw.Write(Encoding.ASCII.GetBytes(s)); bw.Write((byte)0); }
            else { bw.Write(-(s.Length + 1)); bw.Write(Encoding.Unicode.GetBytes(s)); bw.Write((short)0); }
        }
    }
}
