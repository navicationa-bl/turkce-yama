using System;
using System.IO;

namespace TurkceYamaArac
{
    /// <summary>
    /// Bütün araçların ortak klasör düzeni. Yayın paketinde hepsi tek klasördedir:
    ///   &lt;kök&gt;\TurkceYamaKurucu.exe, Kur.ps1, Eklenti\, Arac\, GmArac\, DokuArac\, Oyunlar\, Araclar\, Calisma\, Kurulu\, Yedek\
    /// Kök: TY_KOK ortam değişkeni, yoksa exe'nin bulunduğu klasörden yukarı doğru Kur.ps1'in bulunduğu ilk klasör.
    /// Veri (Araclar, Calisma, Kurulu, Yedek): TY_VERI, yoksa yukarı doğru "Araclar" klasörü olan ilk klasör, yoksa kök.
    /// (Geliştirme makinesinde kaynak ve büyük dosyalar ayrı disklerde durabilsin diye ikisi ayrı tutulur.)
    /// </summary>
    public static class Yollar
    {
        static string _kok, _veri;
        /// <summary>Yayın paketi düzeninde mi çalışıyoruz (Kur.ps1 exe'nin yanında/üstünde).</summary>
        public static bool Paket { get; private set; }

        static string YukariAra(Func<string, bool> uygun)
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d != null) { if (uygun(d.FullName)) return d.FullName; d = d.Parent; }
            return null;
        }

        public static string Kok
        {
            get
            {
                if (_kok != null) return _kok;
                // yayın paketi: exe'nin yanında/üstünde Kur.ps1 → her şey o klasörde
                var paket = YukariAra(d => File.Exists(Path.Combine(d, "Kur.ps1")));
                if (paket != null) { Paket = true; return _kok = paket; }
                var e = Environment.GetEnvironmentVariable("TY_KOK");
                if (!string.IsNullOrEmpty(e) && Directory.Exists(e)) return _kok = e;
                return _kok = AppContext.BaseDirectory.TrimEnd('\\');
            }
        }

        public static string Veri
        {
            get
            {
                if (_veri != null) return _veri;
                var e = Environment.GetEnvironmentVariable("TY_VERI");
                if (!string.IsNullOrEmpty(e) && Directory.Exists(e)) return _veri = e;
                var k = Kok;
                if (Paket) return _veri = k;
                return _veri = YukariAra(d => Directory.Exists(Path.Combine(d, "Araclar"))) ?? k;
            }
        }

        static string Klasor(string kok, string ad) { var k = Path.Combine(kok, ad); Directory.CreateDirectory(k); return k; }

        public static string Oyunlar => Klasor(Kok, "Oyunlar");
        public static string Araclar => Klasor(Veri, "Araclar");
        public static string Calisma => Klasor(Veri, "Calisma");
        public static string Kurulu => Klasor(Veri, "Kurulu");
        public static string Yedek => Klasor(Veri, "Yedek");

        /// <summary>Kök altındaki bir program: önce kök\alt\exe, yoksa veri\alt\exe (geliştirme düzeni).</summary>
        public static string Program(string alt, string exe)
        {
            var a = Path.Combine(Kok, alt, exe);
            if (File.Exists(a)) return a;
            var b = Path.Combine(Veri, alt, exe);
            return File.Exists(b) ? b : a;
        }
    }
}
