namespace Kurucu
{
    /// <summary>Her motor için: kurulu mu, Türkçe yap, orijinale dön ve tamamen kaldır komutları.</summary>
    public static class Islem
    {
        // Klasör düzeni: TurkceYamaArac.Yollar (yayın paketinde hepsi Kurucu'nun klasöründe)
        public static string Kok => TurkceYamaArac.Yollar.Kok;
        public static string Arac = Ayar("TY_ARAC", TurkceYamaArac.Yollar.Program("Arac", "TurkceYamaArac.exe"));
        public static string GmArac = Ayar("TY_GMARAC", TurkceYamaArac.Yollar.Program("GmArac", "GmArac.exe"));
        /// <summary>"Zayıf makine çevirilerini daha iyi kaynakla yenile" seçeneği.</summary>
        public static bool ZayiflariYenile;
        public static string DokuArac = Ayar("TY_DOKUARAC", TurkceYamaArac.Yollar.Program("DokuArac", "DokuArac.exe"));
        /// <summary>İlk kullanımda Arac "arac-hazirla assetstudio" ile indirilir.</summary>
        public static string AssetStudio = Ayar("TY_ASSETSTUDIO", Path.Combine(TurkceYamaArac.Yollar.Araclar, "AssetStudioCLI", "AssetStudioModCLI.exe"));
        static string Ayar(string ad, string v) => Environment.GetEnvironmentVariable(ad) ?? v;

        public static string Oyunlar => TurkceYamaArac.Yollar.Oyunlar;

        public static bool KuruluMu(Paket p, string oyun)
        {
            switch (p.Motor)
            {
                case "unity-mono": return oyun != null && Directory.Exists(Path.Combine(oyun, "BepInEx", "plugins", "TurkceYama"));
                case "unity-il2cpp": return File.Exists(Path.Combine(p.Klasor, "kurulum.kayit"));
                case "unreal": return oyun != null && Directory.EnumerateFiles(oyun, "TurkceYama_P.pak", SearchOption.AllDirectories).Any();
                case "gamemaker":
                    return File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TurkceYama", "kurulumlar", Path.GetFileName(p.Klasor) + ".txt"));
                case "gamemaker-vm":
                case "godot": return File.Exists(Path.Combine(p.Klasor, "kurulum.kayit"));
                default: return false;
            }
        }

        /// <summary>Yerinde (oyun klasörüne yedekli) kurulmuş mu — yalnız GameMaker VM.</summary>
        public static bool YerindeMi(Paket p)
        {
            var k = Path.Combine(p.Klasor, "kurulum.kayit");
            return File.Exists(k) && File.ReadAllLines(k).Any(l => l.StartsWith("YERINDE|"));
        }

        public static (string exe, string[] arg)[] TurkceYap(Paket p, string oyun, bool yerinde) => p.Motor switch
        {
            "unity-mono" => new[] { Ps(Path.Combine(Kok, "Kur.ps1"), "-Oyun", oyun) },
            "unity-il2cpp" => new[] { (Arac, new[] { "unity-kur", oyun, p.Klasor }) },
            "unreal" => new[] { (Arac, new[] { "unreal-kur", oyun, p.Klasor }) },
            "gamemaker" => Yyc(p, oyun, true),
            "gamemaker-vm" => new[] { (GmArac, new[] { "kur", oyun, p.Klasor, yerinde ? "--yerinde" : "--kopya" }) },
            "godot" => new[] { (Arac, new[] { "godot-kur", oyun, p.Klasor }) },
            _ => throw new NotSupportedException($"{p.MotorAdi} için kurulum yok.")
        };

        public static (string exe, string[] arg)[] OrijinaleDon(Paket p, string oyun) => p.Motor switch
        {
            "unity-mono" => new[] { Ps(Path.Combine(Kok, "Kur.ps1"), "-Oyun", oyun, "-Kaldir") },
            "unity-il2cpp" => new[] { (Arac, new[] { "unity-kaldir", p.Klasor }) },
            "unreal" => new[] { (Arac, new[] { "unreal-kaldir", oyun }) },
            "gamemaker" => Yyc(p, oyun, false),
            "gamemaker-vm" => new[] { (GmArac, new[] { "kaldir", p.Klasor }) },
            "godot" => new[] { (Arac, new[] { "godot-kaldir", p.Klasor }) },
            _ => throw new NotSupportedException($"{p.MotorAdi} için kaldırma yok.")
        };

        /// <summary>
        /// "Türkçe yap" öncesi hazırlık: şablon yoksa metinleri çıkar, sonra eksik metinleri makine çevirisiyle tamamla.
        /// Elle yapılmış çeviriler her zaman önce gelir (00_otomatik.txt yalnız eksikleri doldurur).
        /// </summary>
        public static List<(string exe, string[] arg)> Hazirlik(Paket p, string oyun, bool makineCevirisi, bool doku = false)
        {
            var l = new List<(string, string[])>();
            l.AddRange(MetinHazirlik(p, oyun, makineCevirisi));
            if (doku) l.AddRange(DokuHazirlik(p, oyun, makineCevirisi));
            return l;
        }

        /// <summary>
        /// Doku çevirisi: oyunun görsellerini PNG olarak döker, üzerinde yazı olanları OCR ile bulup Türkçe yeniden çizer;
        /// sonuçlar paketin Dokular klasörüne gider (Unity Mono eklentisi ve GameMaker kurulumu bunları uygular).
        /// </summary>
        public static List<(string exe, string[] arg)> DokuHazirlik(Paket p, string oyun, bool makine)
        {
            var l = new List<(string, string[])>();
            string cal = Calisma(p), orj = Path.Combine(cal, "doku_orj"), hedef = Path.Combine(p.Klasor, "Dokular");
            if (Directory.Exists(hedef) && Directory.EnumerateFiles(hedef, "*.png").Any()) return l;   // daha önce yapılmış
            bool dokVar = Directory.Exists(orj) && Directory.EnumerateFiles(orj, "*.png", SearchOption.AllDirectories).Any();
            switch (p.Motor)
            {
                case "unity-mono":
                    var veri = Directory.GetDirectories(oyun, "*_Data").FirstOrDefault();
                    if (veri == null) return l;
                    if (!dokVar && !File.Exists(AssetStudio)) l.Add((Arac, new[] { "arac-hazirla", "assetstudio" }));
                    if (!dokVar) l.Add((AssetStudio, new[] { veri, "-m", "export", "-t", "tex2d", "-g", "none", "-f", "assetName", "-o", orj, "--log-level", "warning", "--image-format", "png" }));
                    break;
                case "gamemaker-vm":
                case "gamemaker":
                    var win = Path.Combine(oyun, p.Ini.GetValueOrDefault("Oyun")?.GetValueOrDefault("Veri") ?? "data.win");
                    if (!File.Exists(win)) return l;
                    if (!dokVar) l.Add((GmArac, new[] { "doku-dok", win, orj }));
                    break;
                default: return l;   // Godot / Unreal / Unity IL2CPP: doku değişimi henüz yok
            }
            var arg = new List<string> { "doku-cevir", orj, hedef, Path.Combine(p.Klasor, "Ceviri") };
            if (makine) arg.Add("--makine");
            l.Add((DokuArac, arg.ToArray()));
            return l;
        }

        static List<(string exe, string[] arg)> MetinHazirlik(Paket p, string oyun, bool makineCevirisi)
        {
            var l = new List<(string, string[])>();
            if (!makineCevirisi) return l;
            if (p.Motor == "gamemaker" && !p.Ini.ContainsKey("Metin")) return l;   // YYC: yalnız font düzeltmesi
            string cal = Calisma(p);
            string sablon = p.Motor == "unreal" ? cal : Path.Combine(cal, "sablon_en.txt");
            bool var = p.Motor == "unreal" ? Directory.Exists(cal) && Directory.GetFiles(cal, "*.txt", SearchOption.AllDirectories).Length > 0 : File.Exists(sablon);
            // Unity şablonu eski bir çıkarıcıyla üretildiyse (renkli/BÜYÜK HARFLİ metinleri kaçırıyordu) yeniden çıkar
            if (var && p.Motor.StartsWith("unity") && File.ReadLines(sablon).FirstOrDefault() != UnitySablonSurumu) var = false;
            if (!var) { var (exe, arg, _) = Dok(p, oyun); l.Add((exe, arg)); }
            try { int n = OyunIciBulunanlar(p, oyun); if (n > 0) Gunluk?.Invoke($"  Oyun oynarken bulunup sözlükte olmayan {n} metin de çevrilecek."); } catch { }
            var ceviri = Path.Combine(p.Klasor, "Ceviri"); Directory.CreateDirectory(ceviri);
            l.Add((Arac, ZayiflariYenile ? new[] { "cevir-otomatik", sablon, ceviri, Path.Combine(ceviri, "00_otomatik.txt"), "--yenile" } : new[] { "cevir-otomatik", sablon, ceviri, Path.Combine(ceviri, "00_otomatik.txt") }));
            return l;
        }

        /// <summary>
        /// Oyun sırasında ekrana gelen ama sözlükte olmayan metinleri de çevirtir (önceden çıkarılamayan dinamik metinler).
        /// Unity Mono: TurkceYama eklentisinin OtomatikCeviri'si; Unity IL2CPP: XUnity'nin Google uç noktası.
        /// </summary>
        public static string CanliCeviriAyarla(Paket p, string oyun, bool ac)
        {
            try
            {
                if (p.Motor == "unity-mono")
                {
                    var cfg = Path.Combine(oyun, "BepInEx", "config", "tr.turkceyama.cfg");
                    Directory.CreateDirectory(Path.GetDirectoryName(cfg));
                    var t = File.Exists(cfg) ? File.ReadAllText(cfg) : "";
                    var deger = ac ? "true" : "false";
                    if (System.Text.RegularExpressions.Regex.IsMatch(t, @"\[OtomatikCeviri\][\s\S]*?Etkin\s*=\s*\w+"))
                        t = System.Text.RegularExpressions.Regex.Replace(t, @"(\[OtomatikCeviri\][\s\S]*?Etkin\s*=\s*)\w+", "${1}" + deger);
                    else t += $"\n[OtomatikCeviri]\n\nEtkin = {deger}\n";
                    File.WriteAllText(cfg, t);
                    return ac ? "Oyun içi canlı çeviri açık (eksik metinler oynarken çevrilir)." : null;
                }
                if (p.Motor == "unity-il2cpp")
                {
                    var cfg = Path.Combine(oyun, "BepInEx", "config", "AutoTranslatorConfig.ini");
                    if (!File.Exists(cfg)) return null;
                    var t = File.ReadAllText(cfg);
                    t = System.Text.RegularExpressions.Regex.Replace(t, @"(?m)^Endpoint=.*$", "Endpoint=" + (ac ? "GoogleTranslateV2" : "Passthrough"));
                    t = System.Text.RegularExpressions.Regex.Replace(t, @"(?m)^FallbackEndpoint=.*$", "FallbackEndpoint=" + (ac ? "GoogleTranslate" : ""));
                    File.WriteAllText(cfg, t);
                    return ac ? "Oyun içi canlı çeviri açık (XUnity, eksik metinler oynarken çevrilir)." : null;
                }
            }
            catch (Exception e) { return "Canlı çeviri ayarlanamadı: " + e.Message; }
            return null;
        }

        /// <summary>YYC: [Metin] varsa kayıt klasörü metin/font paketi, [Veri] varsa data.win font düzeltmesi (kopya + kısayol).</summary>
        static (string, string[])[] Yyc(Paket p, string oyun, bool kur)
        {
            var l = new List<(string, string[])>();
            if (p.Ini.ContainsKey("Metin")) l.Add(kur ? (Arac, new[] { "paket-kur", oyun, p.Klasor }) : (Arac, new[] { "paket-kaldir", p.Klasor }));
            if (VeriVar(p)) l.Add(kur ? (GmArac, new[] { "kur", oyun, p.Klasor, "--kopya" }) : (GmArac, new[] { "kaldir", p.Klasor }));
            return l.ToArray();
        }

        /// <summary>Arac\Unity.cs SablonSurumu ile aynı olmalı.</summary>
        public const string UnitySablonSurumu = "// TY-sablon 2";
        public static Action<string> Gunluk;
        /// <summary>Üzerinde çalışılan oyunun adı (makine çevirisine bağlam olarak verilir).</summary>
        public static string EtkinOyun;

        /// <summary>Unity Mono eklentisinin oyun içinde kaydettiği çevrilmemiş metinler (Dokum\Cevrilmemis.txt).</summary>
        public static string CevrilmemisDosyasi(Paket p, string oyun) =>
            p.Motor == "unity-mono" && oyun != null ? Path.Combine(oyun, "BepInEx", "plugins", "TurkceYama", "Dokum", "Cevrilmemis.txt") : null;

        /// <summary>Kurulu eklentinin Ceviri klasörü (elle çeviriler oyunu kapatmadan F9 ile denenebilsin diye oraya da kopyalanır).</summary>
        public static string KuruluCeviri(Paket p, string oyun) =>
            p.Motor == "unity-mono" && oyun != null ? Path.Combine(oyun, "BepInEx", "plugins", "TurkceYama", "Ceviri") : null;

        static readonly string Imlecler = "█▌▐▋▊▉■▮";

        /// <summary>
        /// Oyun içinde görülüp sözlükte bulunamayan metinleri okur. Daktilo efektinin ara adımları ("Hi", "Hig", "High"...)
        /// ve imleçli kopyalar atılır: başka bir kaydın başı olan kayıt alınmaz.
        /// </summary>
        public static List<string> OyunIciMetinler(Paket p, string oyun)
        {
            var yol = CevrilmemisDosyasi(p, oyun);
            var l = new List<string>();
            if (yol == null || !File.Exists(yol)) return l;
            // zaten Türkçe olanlar (bir çevirinin kendisi, ör. "ACIMASIZ") ve "KIYMALIB{0}REK" gibi oyuncu adları alınmaz
            var turkce = new HashSet<string>(TurkceYamaArac.Sozluk.Yukle(Path.Combine(p.Klasor, "Ceviri")).Ciftler().Select(c => c.Item2.Trim()), StringComparer.OrdinalIgnoreCase);
            foreach (var s in File.ReadAllLines(yol, System.Text.Encoding.UTF8))
            {
                if (!s.EndsWith("=") || s.EndsWith("\\=")) continue;
                var k = TurkceYamaArac.Sozluk.Coz(s[..^1]);
                if (k.Length < 2 || k.IndexOfAny(Imlecler.ToCharArray()) >= 0 || k.Count(char.IsLetter) < 2) continue;
                if (turkce.Contains(k.Trim()) || System.Text.RegularExpressions.Regex.IsMatch(k, @"[A-Za-z]\{\d+\}[A-Za-z]")) continue;
                l.Add(k);
            }
            var sirali = l.Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
            var sonuc = new List<string>();
            for (int i = 0; i < sirali.Count; i++)
                if (i + 1 >= sirali.Count || !sirali[i + 1].StartsWith(sirali[i], StringComparison.Ordinal)) sonuc.Add(sirali[i]);
            return sonuc;
        }

        /// <summary>Oyun içinde bulunanları çalışma klasörüne sablon_oyun.txt olarak yazar (makine çevirisi bunu da okur).</summary>
        public static int OyunIciBulunanlar(Paket p, string oyun)
        {
            var l = OyunIciMetinler(p, oyun);
            if (l.Count == 0) return 0;
            var cal = Calisma(p); Directory.CreateDirectory(cal);
            var sb = new System.Text.StringBuilder("// oyun içinde bulunanlar\n");
            foreach (var k in l) sb.Append(TurkceYamaArac.Sozluk.Kac(k)).Append("=\n");
            File.WriteAllText(Path.Combine(cal, "sablon_oyun.txt"), sb.ToString(), new System.Text.UTF8Encoding(false));
            return l.Count;
        }

        public static string Calisma(Paket p) =>Path.Combine(TurkceYamaArac.Yollar.Calisma, Path.GetFileName(p.Klasor));

        /// <summary>Motora göre metin şablonu çıkarma komutu.</summary>
        public static (string exe, string[] arg, string sablon) Dok(Paket p, string oyun)
        {
            string cal = Calisma(p); Directory.CreateDirectory(cal);
            string sab = Path.Combine(cal, "sablon_en.txt");
            string Al(string b, string k) => p.Ini.GetValueOrDefault(b)?.GetValueOrDefault(k);
            return p.Motor switch
            {
                "unity-mono" or "unity-il2cpp" => (Arac, new[] { "unity-dok", oyun, cal }, sab),
                "godot" => (Arac, new[] { "godot-dok", Path.Combine(oyun, Al("Oyun", "Pck") ?? p.Exe), cal }, sab),
                "gamemaker-vm" => (GmArac, new[] { "metin-dok", Path.Combine(oyun, Al("Oyun", "Veri") ?? "data.win"), Al("Veri", "Desen") ?? "", sab }, sab),
                "unreal" => (Arac, new[] { "unreal-dok", oyun, cal }, cal),
                _ => throw new NotSupportedException($"{p.MotorAdi} için otomatik metin çıkarma yok (oyuna özel yöntem gerekir).")
            };
        }

        /// <summary>Paketi olmayan bir oyun için Oyunlar\<exe adı>\oyun.ini oluşturur (motora göre varsayılanlarla).</summary>
        public static string YeniPaket(string kok, string motor)
        {
            var exeler = Directory.GetFiles(kok, "*.exe").Where(e => { var n = Path.GetFileName(e).ToLowerInvariant(); return !(n.Contains("crash") || n.StartsWith("unins") || n.Contains("redist")); }).ToList();
            string exe = exeler.FirstOrDefault(e => Directory.Exists(Path.ChangeExtension(e, null) + "_Data"))
                         ?? exeler.OrderByDescending(e => new FileInfo(e).Length).FirstOrDefault() ?? throw new Exception("Klasörde .exe yok.");
            string ad = Path.GetFileNameWithoutExtension(exe);
            string paket = Path.Combine(Oyunlar, ad);
            Directory.CreateDirectory(Path.Combine(paket, "Ceviri"));
            var sb = new System.Text.StringBuilder();
            sb.Append($"; {ad} — Türkçe Yama Kurucu tarafından oluşturuldu ({DateTime.Now:yyyy-MM-dd})\n\n[Oyun]\nAd={ad}\nMotor={motor}\nExe={Path.GetFileName(exe)}\nKonum={kok}\n");
            string kurulu = Path.Combine(TurkceYamaArac.Yollar.Kurulu, ad);
            switch (motor)
            {
                case "godot":
                    string pck = File.Exists(Path.ChangeExtension(exe, ".pck")) ? Path.GetFileName(Path.ChangeExtension(exe, ".pck")) : Path.GetFileName(exe);
                    sb.Append($"Pck={pck}\n\n[Godot]\nCalisma={Path.Combine(TurkceYamaArac.Yollar.Calisma, ad)}\nCikti={Path.Combine(kurulu, ad + "_tr.pck")}\nKisayol={ad} (Türkçe)\n");
                    break;
                case "gamemaker-vm":
                    sb.Append($"Veri=data.win\n\n[Veri]\nDesen=\nCikti={Path.Combine(kurulu, "data_tr.win")}\nKisayol={ad} (Türkçe)\n");
                    break;
                case "gamemaker":
                    sb.Append($"\n[Veri]\n; YYC: data.win yalnız varlık taşır; bitmap fontlara Türkçe harf eklenir\nDesen=_YOK_\nCikti={Path.Combine(kurulu, "data_tr.win")}\nKisayol={ad} (Türkçe)\n");
                    break;
            }
            File.WriteAllText(Path.Combine(paket, "oyun.ini"), sb.ToString(), new System.Text.UTF8Encoding(false));
            return paket;
        }

        /// <summary>YYC paketinde data.win font düzeltmesi ([Veri] bölümü) var mı.</summary>
        static bool VeriVar(Paket p) => p.Ini.ContainsKey("Veri");

        static (string, string[]) Ps(string betik, params string[] a) =>
            ("powershell.exe", new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", betik }.Concat(a).ToArray());

        /// <summary>
        /// "Kaldır": orijinale döndükten sonra yamanın kendi yarattığı her şeyi temizler
        /// (Türkçe kopyaların klasörü, yedekler, çalışma önbelleği; Unity'de yalnız bizim eklentimizi taşıyan BepInEx).
        /// </summary>
        public static IEnumerable<string> Temizle(Paket p, string oyun)
        {
            var silinen = new List<string>();
            void Sil(string yol)
            {
                try
                {
                    if (Directory.Exists(yol)) { Directory.Delete(yol, true); silinen.Add(yol); }
                    else if (File.Exists(yol)) { File.Delete(yol); silinen.Add(yol); }
                }
                catch (Exception e) { silinen.Add($"{yol} silinemedi: {e.Message}"); }
            }
            string Al(string bolum, string anahtar) => p.Ini.GetValueOrDefault(bolum)?.GetValueOrDefault(anahtar);

            switch (p.Motor)
            {
                case "gamemaker-vm":
                    if (Al("Veri", "Cikti") is string c1) Sil(Path.GetDirectoryName(c1));
                    Sil(Path.Combine(TurkceYamaArac.Yollar.Yedek, p.Ad));
                    break;
                case "godot":
                    if (Al("Godot", "Cikti") is string c2) Sil(Path.GetDirectoryName(c2));
                    if (Al("Godot", "Calisma") is string cal) { Sil(Path.Combine(cal, "proje")); Sil(Path.Combine(cal, "yama")); }
                    break;
                case "unity-mono":
                    if (oyun == null) break;
                    var plugins = Path.Combine(oyun, "BepInEx", "plugins");
                    bool sadeceBiz = !Directory.Exists(plugins) || !Directory.EnumerateFileSystemEntries(plugins).Any();
                    if (sadeceBiz)
                    {
                        Sil(Path.Combine(oyun, "BepInEx"));
                        foreach (var f in new[] { "winhttp.dll", "doorstop_config.ini", ".doorstop_version", "changelog.txt" }) Sil(Path.Combine(oyun, f));
                    }
                    else silinen.Add("BepInEx yerinde bırakıldı (başka eklentiler var).");
                    break;
            }
            return silinen;
        }
    }
}
