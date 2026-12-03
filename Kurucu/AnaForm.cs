using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Kurucu
{
    public sealed class AnaForm : Form
    {
        readonly ListView liste = new() { View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, Dock = DockStyle.Fill };
        readonly TextBox gunluk = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Font = new Font("Consolas", 9.5f), BackColor = Color.FromArgb(24, 24, 28), ForeColor = Color.Gainsboro };
        readonly Button btnKur = new() { Text = "Türkçe yap", AutoSize = true, Padding = new Padding(10, 4, 10, 4) };
        readonly Button btnDon = new() { Text = "Orijinale dön", AutoSize = true, Padding = new Padding(10, 4, 10, 4) };
        readonly Button btnKaldir = new() { Text = "Kaldır", AutoSize = true, Padding = new Padding(10, 4, 10, 4) };
        readonly Button btnKonum = new() { Text = "Oyun klasörü seç...", AutoSize = true, Padding = new Padding(6, 4, 6, 4) };
        readonly Button btnTani = new() { Text = "Oyun ekle / tanı...", AutoSize = true, Padding = new Padding(6, 4, 6, 4) };
        readonly Button btnCikar = new() { Text = "Metinleri çıkar", AutoSize = true, Padding = new Padding(6, 4, 6, 4) };
        readonly Button btnKaynak = new() { Text = "Çeviri kaynakları...", AutoSize = true, Padding = new Padding(6, 4, 6, 4) };
        readonly Button btnElle = new() { Text = "Elle çeviri / txt aktar...", AutoSize = true, Padding = new Padding(6, 4, 6, 4) };
        readonly CheckBox chkYenileZayif = new() { Text = "Zayıf makine çevirilerini daha iyi kaynakla yenile", AutoSize = true, Margin = new Padding(12, 9, 3, 3) };
        readonly Button btnYenile = new() { Text = "Yenile", AutoSize = true, Padding = new Padding(6, 4, 6, 4) };
        readonly CheckBox chkMakine = new() { Text = "Eksik metinleri makine çevirisiyle tamamla (internet)", AutoSize = true, Checked = true, Margin = new Padding(12, 9, 3, 3) };
        readonly CheckBox chkDoku = new() { Text = "Dokulardaki yazıları çevir (OCR)", AutoSize = true, Checked = true, Margin = new Padding(12, 9, 3, 3) };
        readonly CheckBox chkYerinde = new() { Text = "Steam'den doğrudan açılsın (orijinal yedeklenir; yalnız GameMaker VM)", AutoSize = true, Margin = new Padding(12, 9, 3, 3) };

        List<Paket> paketler = new();
        Dictionary<string, string> konumlar = new();
        static readonly string KonumDosyasi = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TurkceYama", "konumlar.json");
        bool mesgul;

        public AnaForm()
        {
            Text = "Türkçe Yama Kurucu";
            Width = 1000; Height = 680; MinimumSize = new Size(760, 480);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.75f);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            liste.Columns.Add("Oyun", 240); liste.Columns.Add("Motor", 140); liste.Columns.Add("Durum", 150); liste.Columns.Add("Oyun klasörü", 420);
            liste.SelectedIndexChanged += (_, _) => DugmeleriGuncelle();

            var ust = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6), WrapContents = true };
            ust.Controls.AddRange(new Control[] { btnKur, btnDon, btnKaldir, chkMakine, chkYenileZayif, chkDoku, chkYerinde });
            var alt = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(6) };
            alt.Controls.AddRange(new Control[] { btnTani, btnKonum, btnCikar, btnElle, btnKaynak, btnYenile });
            Islem.Gunluk = Yaz;
            var bol = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 230 };
            bol.Panel1.Controls.Add(liste); bol.Panel2.Controls.Add(gunluk);
            Controls.Add(bol); Controls.Add(alt); Controls.Add(ust);

            btnKur.Click += async (_, _) => await Calistir("kur");
            btnDon.Click += async (_, _) => await Calistir("don");
            btnKaldir.Click += async (_, _) => await Calistir("kaldir");
            btnKonum.Click += (_, _) => KonumSec();
            btnTani.Click += (_, _) => KlasorTani();
            btnCikar.Click += async (_, _) => await MetinleriCikar();
            btnYenile.Click += (_, _) => Yukle();
            btnKaynak.Click += (_, _) => { using var f = new KaynakFormu(); f.ShowDialog(this); };
            btnElle.Click += (_, _) => { var p = Secili; if (p == null) return; using var f = new ElleCeviriFormu(p, p.Konum); f.ShowDialog(this); };
            Text += " " + Guncelleyici.SurumYazi;
            Shown += async (_, _) =>
            {
                Yukle();
                foreach (var s in Guncelleyici.EklentileriGuncelle(paketler)) Yaz("  " + s);
                if (Environment.GetCommandLineArgs().Contains("--guncellendi")) Yaz($"✔ Türkçe Yama Kurucu {Guncelleyici.SurumYazi} sürümüne güncellendi.");
                await GuncellemeDenetle();
            };
            FormClosing += (_, e) =>
            {
                if (arkaPlan == null || arkaPlan.HasExited) return;
                if (MessageBox.Show(this, "Arka planda makine çevirisi sürüyor. Kapatılsın mı?\n(Yapılanlar kaybolmaz; kalanı bir sonraki \"Türkçe yap\"ta sürer.)",
                        Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) { e.Cancel = true; return; }
                try { arkaPlan.Kill(true); } catch { }
            };
        }

        void Yaz(string s)
        {
            if (InvokeRequired) { BeginInvoke(() => Yaz(s)); return; }
            if (string.IsNullOrWhiteSpace(s) || s.Contains("[===") || s.Contains("[   ")) return;   // boş ve ilerleme çubuğu satırları
            gunluk.AppendText(s.TrimEnd() + Environment.NewLine);
        }

        void Yukle()
        {
            try { if (File.Exists(KonumDosyasi)) konumlar = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(KonumDosyasi)) ?? new(); } catch { konumlar = new(); }
            var steam = Motor.SteamOyunlari();
            paketler = Directory.Exists(Islem.Oyunlar)
                ? Directory.GetDirectories(Islem.Oyunlar).Where(d => File.Exists(Path.Combine(d, "oyun.ini"))).Select(Paket.Oku).OrderBy(p => p.Ad).ToList()
                : new();
            int secili = liste.SelectedIndices.Count > 0 ? liste.SelectedIndices[0] : 0;
            liste.BeginUpdate(); liste.Items.Clear();
            foreach (var p in paketler)
            {
                p.Konum = Motor.Bul(p, konumlar, steam);
                bool kurulu = Islem.KuruluMu(p, p.Konum);
                string durum = p.Konum == null ? "Oyun bulunamadı" : kurulu ? (Islem.YerindeMi(p) ? "Türkçe (yerinde)" : "Türkçe") : "Orijinal";
                var it = new ListViewItem(new[] { p.Ad, p.MotorAdi, durum, p.Konum ?? "—" }) { Tag = p };
                if (p.Konum == null) it.ForeColor = Color.Gray; else if (kurulu) it.ForeColor = Color.ForestGreen;
                liste.Items.Add(it);
            }
            // Steam'deki, paketi olmayan ama motoru desteklenen oyunlar: "Türkçe yap" paketi kendisi oluşturur
            var kullanilan = new HashSet<string>(paketler.Where(p => p.Konum != null).Select(p => Path.GetFullPath(p.Konum).TrimEnd('\\')), StringComparer.OrdinalIgnoreCase);
            int sanal = 0;
            foreach (var d in steam)
            {
                if (kullanilan.Contains(Path.GetFullPath(d).TrimEnd('\\'))) continue;
                string m; try { m = Motor.Tani(d); } catch { continue; }
                if (m == "?") continue;
                var p = new Paket { Ad = Path.GetFileName(d), Motor = m, Konum = d, Sanal = true };
                liste.Items.Add(new ListViewItem(new[] { p.Ad, p.MotorAdi, "Paket yok (Türkçe yap oluşturur)", d }) { Tag = p, ForeColor = Color.SteelBlue });
                sanal++;
            }
            liste.EndUpdate();
            if (liste.Items.Count > 0) liste.Items[Math.Min(secili, liste.Items.Count - 1)].Selected = true;
            Yaz($"{paketler.Count} çeviri paketi bulundu ({Islem.Oyunlar})" + (sanal > 0 ? $"; Steam'de desteklenen {sanal} oyun daha var." : "."));
            DugmeleriGuncelle();
        }

        Paket Secili => liste.SelectedItems.Count > 0 ? (Paket)liste.SelectedItems[0].Tag : null;

        void DugmeleriGuncelle()
        {
            var p = Secili;
            bool var = p != null && p.Konum != null && !mesgul;
            bool gercek = p != null && !p.Sanal;
            btnKur.Enabled = var; btnDon.Enabled = var && gercek; btnKaldir.Enabled = var && gercek;
            btnKonum.Enabled = gercek && !mesgul; btnCikar.Enabled = var && gercek; btnElle.Enabled = gercek && !mesgul; btnTani.Enabled = btnYenile.Enabled = !mesgul;
            chkYerinde.Visible = p?.Motor == "gamemaker-vm";
            if (p?.Motor == "gamemaker-vm") chkYerinde.Checked = Islem.YerindeMi(p) || (chkYerinde.Checked && chkYerinde.Tag as string == p.Ad);
            chkYerinde.Tag = p?.Ad;
        }

        void KonumSec()
        {
            var p = Secili; if (p == null) return;
            using var d = new FolderBrowserDialog { Description = $"{p.Ad} oyununun klasörünü seç ({p.Exe} bu klasörde olmalı)", UseDescriptionForTitle = true };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            if (!Motor.Gecerli(p, d.SelectedPath)) { MessageBox.Show(this, $"Bu klasörde {p.Exe} yok.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            konumlar[p.Ad] = d.SelectedPath;
            Directory.CreateDirectory(Path.GetDirectoryName(KonumDosyasi));
            File.WriteAllText(KonumDosyasi, JsonSerializer.Serialize(konumlar));
            Yukle();
        }

        void KlasorTani()
        {
            using var d = new FolderBrowserDialog { Description = "Türkçeleştirmek istediğin oyunun klasörünü seç (oyunun .exe dosyasının olduğu klasör)", UseDescriptionForTitle = true };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            string m = Motor.Tani(d.SelectedPath);
            var exeler = Directory.GetFiles(d.SelectedPath, "*.exe").Select(Path.GetFileName).ToList();
            var paket = paketler.FirstOrDefault(p => p.Exe != null && exeler.Contains(p.Exe, StringComparer.OrdinalIgnoreCase));
            var ad = new Paket { Motor = m }.MotorAdi;
            Yaz($"{d.SelectedPath}: motor = {(m == "?" ? "tanınamadı" : ad)}");
            if (paket != null) { Yaz($"  Bu oyun için çeviri paketi var: {paket.Ad}"); konumlar[paket.Ad] = d.SelectedPath; File.WriteAllText(KonumDosyasi, JsonSerializer.Serialize(konumlar)); Yukle(); return; }
            if (m == "?") { Yaz("  Motor tanınamadı; bu oyun şimdilik desteklenmiyor."); return; }
            if (MessageBox.Show(this, $"{ad} oyunu bulundu ama henüz çeviri paketi yok.\n\nPaket oluşturulsun mu? Sonra:\n• \"Türkçe yap\" gereken bileşenleri (BepInEx, XUnity vb.) otomatik kurar,\n• \"Metinleri çıkar\" çevrilecek metinlerin şablonunu hazırlar.",
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            var yeni = Islem.YeniPaket(d.SelectedPath, m);
            Yaz($"  Paket oluşturuldu: {yeni}");
            Yukle();
            for (int i = 0; i < liste.Items.Count; i++) if (((Paket)liste.Items[i].Tag).Klasor == yeni) { liste.Items[i].Selected = true; liste.EnsureVisible(i); }
        }

        async Task MetinleriCikar()
        {
            var p = Secili; if (p == null || p.Konum == null) return;
            mesgul = true; DugmeleriGuncelle(); UseWaitCursor = true;
            Yaz($"===== {p.Ad}: Metinleri çıkar =====");
            try
            {
                var (exe, arg, sablon) = Islem.Dok(p, p.Konum);
                int kod = await Surec(exe, arg);
                Yaz(kod == 0 ? $"✔ Şablon hazır: {sablon}\n  Çevrilen metinler paketin Ceviri klasörüne \"Orijinal=Türkçe\" biçiminde yazılır." : $"✖ Başarısız (çıkış kodu {kod}).");
            }
            catch (Exception e) { Yaz("✖ " + e.Message); }
            finally { mesgul = false; UseWaitCursor = false; DugmeleriGuncelle(); }
        }
        async Task Calistir(string ne)
        {
            var p = Secili; if (p == null || p.Konum == null) return;
            if (p.Sanal)
            {
                if (ne != "kur") return;
                var yeni = Islem.YeniPaket(p.Konum, p.Motor);
                Yaz($"Paket oluşturuldu: {yeni}");
                konumlar[Path.GetFileName(yeni)] = p.Konum;
                var k = Paket.Oku(yeni); k.Konum = p.Konum; p = k;
            }
            string baslik = ne switch { "kur" => "Türkçe yap", "don" => "Orijinale dön", _ => "Kaldır" };
            if (ne == "kaldir" && MessageBox.Show(this, $"{p.Ad}: yama kaldırılacak, oyun orijinaline dönecek ve yamanın oluşturduğu kopyalar/yedekler/önbellek silinecek.\nDevam edilsin mi?", baslik, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            mesgul = true; DugmeleriGuncelle(); UseWaitCursor = true;
            Yaz($"===== {p.Ad}: {baslik} =====");
            Islem.EtkinOyun = p.Ad; mtYarim = false;
            try
            {
                var adimlar = new List<(string exe, string[] arg)>();
                if (ne == "kur") { Islem.ZayiflariYenile = chkYenileZayif.Checked; adimlar.AddRange(Islem.Hazirlik(p, p.Konum, chkMakine.Checked, chkDoku.Checked)); adimlar.AddRange(Islem.TurkceYap(p, p.Konum, chkYerinde.Checked)); }
                else adimlar.AddRange(Islem.OrijinaleDon(p, p.Konum));
                int kod = 0;
                foreach (var (exe, arg) in adimlar) { kod = await Surec(exe, arg); if (kod != 0) break; }
                if (ne == "kur" && kod == 0 && Islem.CanliCeviriAyarla(p, p.Konum, chkMakine.Checked) is string canli) Yaz("  " + canli);
                if (ne == "kaldir" && kod == 0) foreach (var s in Islem.Temizle(p, p.Konum)) Yaz("  Temizlendi: " + s);
                Yaz(kod == 0 ? $"✔ {baslik} tamamlandı." : $"✖ {baslik} başarısız (çıkış kodu {kod}). Ayrıntılar yukarıda.");
                if (ne == "kur" && kod == 0 && mtYarim && chkMakine.Checked) ArkaPlandaSurdur(p);
            }
            catch (Exception e) { Yaz("✖ " + e.Message); }
            finally { mesgul = false; UseWaitCursor = false; Yukle(); }
        }

        bool mtYarim;
        Process arkaPlan;

        async Task GuncellemeDenetle()
        {
            var y = await Guncelleyici.DenetleAsync();
            if (y == null) return;
            Yaz($"Yeni sürüm var: {y.Etiket} (şu an {Guncelleyici.SurumYazi}).");
            var notlar = y.Notlar.Length > 900 ? y.Notlar[..900] + "…" : y.Notlar;
            if (MessageBox.Show(this, $"Türkçe Yama'nın yeni sürümü çıktı: {y.Etiket}\nŞu anki sürüm: {Guncelleyici.SurumYazi}\n\n{notlar}\n\nŞimdi güncellensin mi? (Oyun paketlerin ve ayarların korunur.)",
                    "Güncelleme", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes) return;
            if (mesgul || (arkaPlan != null && !arkaPlan.HasExited)) { Yaz("Şu an bir işlem sürüyor; güncelleme Kurucu bir sonraki açılışta yapılacak."); return; }
            try
            {
                mesgul = true; DugmeleriGuncelle(); UseWaitCursor = true;
                if (await Guncelleyici.UygulaAsync(y, Yaz)) { Application.Exit(); return; }
            }
            catch (Exception e) { Yaz("✖ Güncelleme yapılamadı: " + e.Message); }
            finally { mesgul = false; UseWaitCursor = false; DugmeleriGuncelle(); }
        }

        /// <summary>
        /// Süre sınırında yarım kalan makine çevirisini arka planda, sınırsız sürdürür. Bitince Unity Mono'da sonuç kurulu eklentiye
        /// kopyalanır (eklenti değişikliği görüp oyunu kapatmadan yükler); diğer motorlarda "Türkçe yap" ile uygulanması söylenir.
        /// </summary>
        void ArkaPlandaSurdur(Paket p)
        {
            if (arkaPlan != null && !arkaPlan.HasExited) return;
            var cal = Islem.Calisma(p); var ceviri = Path.Combine(p.Klasor, "Ceviri");
            string sablon = p.Motor == "unreal" ? cal : Path.Combine(cal, "sablon_en.txt");
            var psi = new ProcessStartInfo(Islem.Arac) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
            foreach (var a in new[] { "cevir-otomatik", sablon, ceviri, Path.Combine(ceviri, "00_otomatik.txt") }) psi.ArgumentList.Add(a);
            psi.Environment["TY_MT_SURE_DK"] = "0"; psi.Environment["TY_OYUN"] = p.Ad;
            Yaz("  Çevirinin kalanı arka planda sürüyor (Kurucu'yu kapatma; oyunu oynayabilirsin).");
            arkaPlan = new Process { StartInfo = psi, EnableRaisingEvents = true };
            arkaPlan.OutputDataReceived += (_, e) => { if (e.Data != null && (e.Data.Contains("makine çevirisi ->") || e.Data.Contains("Gözden geçirme bitti"))) Yaz("  [arka plan] " + e.Data); };
            arkaPlan.ErrorDataReceived += (_, _) => { };
            arkaPlan.Exited += (_, _) =>
            {
                int kod = arkaPlan.ExitCode;
                try
                {
                    var kurulu = Islem.KuruluCeviri(p, p.Konum);
                    if (kod == 0 && kurulu != null && Directory.Exists(kurulu))
                    {
                        File.Copy(Path.Combine(ceviri, "00_otomatik.txt"), Path.Combine(kurulu, "00_otomatik.txt"), true);
                        Yaz($"✔ [{p.Ad}] Arka plan çevirisi bitti ve oyuna uygulandı (oyun açıksa birkaç saniye içinde yüklenir).");
                    }
                    else Yaz(kod == 0 ? $"✔ [{p.Ad}] Arka plan çevirisi bitti. Uygulamak için \"Türkçe yap\"a bas." : $"✖ [{p.Ad}] Arka plan çevirisi hata verdi (kod {kod}).");
                }
                catch (Exception e) { Yaz("✖ Arka plan sonucu uygulanamadı: " + e.Message); }
            };
            arkaPlan.Start(); arkaPlan.BeginOutputReadLine(); arkaPlan.BeginErrorReadLine();
        }

        Task<int> Surec(string exe, string[] arg)
        {
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            foreach (var a in arg) psi.ArgumentList.Add(a);
            // Windows PowerShell 5.1 çıktısı konsol kod sayfasıyla gelir: betiği UTF-8 çıktı verecek şekilde çalıştır
            if (Path.GetFileName(exe).Equals("powershell.exe", StringComparison.OrdinalIgnoreCase))
            {
                int fi = psi.ArgumentList.IndexOf("-File");
                if (fi >= 0 && fi + 1 < psi.ArgumentList.Count)
                {
                    static string Tirnak(string s) => "'" + s.Replace("'", "''") + "'";
                    var betik = psi.ArgumentList[fi + 1];
                    var kalan = psi.ArgumentList.Skip(fi + 2).Select(x => x.StartsWith("-") ? x : Tirnak(x));
                    var komut = "[Console]::OutputEncoding=[Text.Encoding]::UTF8; & " + Tirnak(betik) + " " + string.Join(" ", kalan);
                    var once = psi.ArgumentList.Take(fi).ToList();
                    psi.ArgumentList.Clear();
                    foreach (var x in once) psi.ArgumentList.Add(x);
                    psi.ArgumentList.Add("-Command"); psi.ArgumentList.Add(komut);
                }
            }
            // Makine çevirisi kurulumu saatlerce bekletmesin: en çok 15 dk, kalanı arka planda sürer (ArkaPlandaSurdur)
            if (Environment.GetEnvironmentVariable("TY_MT_SURE_DK") == null) psi.Environment["TY_MT_SURE_DK"] = "15";
            if (Islem.EtkinOyun != null) psi.Environment["TY_OYUN"] = Islem.EtkinOyun;
            var tcs = new TaskCompletionSource<int>();
            var pr = new Process { StartInfo = psi, EnableRaisingEvents = true };
            pr.OutputDataReceived += (_, e) =>
            {
                if (e.Data == null) return;
                if (e.Data.Contains("sonraki çalıştırmada")) mtYarim = true;
                Yaz(e.Data);
            };
            pr.ErrorDataReceived += (_, e) => { if (e.Data != null) Yaz(e.Data); };
            // Süreç bittiyse çıktı kanalını en çok 5 sn bekle: alt süreçlerden biri (ör. Ollama sunucusu) kanalı
            // devralıp açık tutarsa sonsuz beklemeye düşülmesin
            pr.Exited += (_, _) => { pr.WaitForExit(5000); tcs.TrySetResult(pr.ExitCode); pr.Dispose(); };
            Yaz($"> {Path.GetFileName(exe)} {string.Join(" ", arg.Select(x => x.Contains(' ') ? $"\"{x}\"" : x))}");
            pr.Start(); pr.BeginOutputReadLine(); pr.BeginErrorReadLine();
            return tcs.Task;
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            ApplicationConfiguration.Initialize();
            // TurkceYamaKurucu.exe --elle <paket adı>: elle çeviri penceresini doğrudan aç
            if (args.Length >= 2 && args[0] == "--elle")
            {
                var p = Paket.Oku(Path.Combine(Islem.Oyunlar, args[1]));
                p.Konum = Motor.Bul(p, new Dictionary<string, string>(), Motor.SteamOyunlari());
                Application.Run(new ElleCeviriFormu(p, p.Konum));
                return;
            }
            Application.Run(new AnaForm());
        }
    }
}
