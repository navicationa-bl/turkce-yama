using System.Text;
using System.Text.RegularExpressions;
using TurkceYamaArac;

namespace Kurucu
{
    /// <summary>
    /// Elle çeviri: oyunda bulunan tüm metinler (çıkarılan şablon + oyun içinde görülüp sözlükte olmayanlar + mevcut çeviriler)
    /// tek tek düzenlenir, ya da "Orijinal=Türkçe" txt dosyası olarak dışa aktarılıp (kendin ya da güvendiğin bir yapay zekâ ile)
    /// çevrildikten sonra içe aktarılır. Elle çeviriler paketin Ceviri\10_elle.txt dosyasına yazılır ve makine çevirisinin önüne geçer.
    /// </summary>
    internal sealed class ElleCeviriFormu : Form
    {
        sealed class Kayit
        {
            public string Orj, Tr, Kaynak;
            public bool Anlamli;   // gerçek İngilizce cümle/kelime mi (animasyon/kod adı değil)
            public string Satir => Tek(Orj);
        }

        const string ElleDosya = "10_elle.txt";
        readonly Paket _p;
        readonly string _oyun, _ceviriKlasoru;
        readonly List<Kayit> _hepsi = new();
        List<Kayit> _gorunen = new();
        readonly Dictionary<string, string> _elle = new(StringComparer.Ordinal);
        bool _kaydedilmedi;

        readonly TextBox _ara = new() { Width = 260, PlaceholderText = "Ara (İngilizce ya da Türkçe)" };
        readonly ComboBox _suzgec = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 210 };
        readonly Label _sayi = new() { AutoSize = true, Margin = new Padding(10, 8, 3, 3) };
        readonly DataGridView _tablo = new()
        {
            Dock = DockStyle.Fill, VirtualMode = true, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false, RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None, BackgroundColor = SystemColors.Window
        };
        readonly TextBox _orj = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Font = new Font("Segoe UI", 10.5f) };
        readonly TextBox _tr = new() { Multiline = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Font = new Font("Segoe UI", 10.5f), AcceptsReturn = true };
        readonly Label _uyari = new() { AutoSize = true, ForeColor = Color.Firebrick, Margin = new Padding(6, 8, 3, 3) };
        readonly NumericUpDown _parca = new() { Minimum = 0, Maximum = 100000, Increment = 100, Value = 0, Width = 80 };
        int _secili = -1;
        bool _yukleniyor;

        public ElleCeviriFormu(Paket p, string oyun)
        {
            _p = p; _oyun = oyun; _ceviriKlasoru = Path.Combine(p.Klasor, "Ceviri");
            Text = $"Elle çeviri — {p.Ad}";
            Width = 1150; Height = 760; MinimumSize = new Size(820, 560);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 9.75f);
            KeyPreview = true;

            _suzgec.Items.AddRange(new object[] { "Tümü", "Çevrilmemiş", "Makine çevirisi", "Elle çevrilmiş", "Oyun içinde bulunanlar", "Çevrilmemiş (kod adları dahil)" });
            _suzgec.SelectedIndex = 1;
            var ust = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6) };
            ust.Controls.AddRange(new Control[] { new Label { Text = "Göster:", AutoSize = true, Margin = new Padding(3, 8, 3, 3) }, _suzgec, _ara, _sayi });

            _tablo.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Orijinal", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 50 });
            _tablo.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Türkçe", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 50 });
            _tablo.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Kaynak", Width = 110 });
            _tablo.CellValueNeeded += (_, e) =>
            {
                if (e.RowIndex >= _gorunen.Count) return;
                var k = _gorunen[e.RowIndex];
                e.Value = e.ColumnIndex switch { 0 => k.Satir, 1 => Tek(k.Tr ?? ""), _ => k.Kaynak };
            };
            _tablo.CellFormatting += (_, e) =>
            {
                if (e.RowIndex < _gorunen.Count && e.ColumnIndex == 1 && string.IsNullOrEmpty(_gorunen[e.RowIndex].Tr)) e.CellStyle.BackColor = Color.FromArgb(255, 244, 230);
            };
            _tablo.SelectionChanged += (_, _) => Sec();

            // Düzenleyici
            var duzen = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 240, ColumnCount = 2, RowCount = 3, Padding = new Padding(6) };
            duzen.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); duzen.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            duzen.RowStyles.Add(new RowStyle(SizeType.AutoSize)); duzen.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); duzen.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            duzen.Controls.Add(new Label { Text = "Orijinal", AutoSize = true }, 0, 0);
            duzen.Controls.Add(new Label { Text = "Türkçe  (Ctrl+Enter: kaydet ve sonrakine geç · Ctrl+↑/↓: önceki/sonraki)", AutoSize = true }, 1, 0);
            duzen.Controls.Add(_orj, 0, 1); duzen.Controls.Add(_tr, 1, 1);
            var onceki = new Button { Text = "◀ Önceki", AutoSize = true };
            var sonraki = new Button { Text = "Sonraki ▶", AutoSize = true };
            var uygula = new Button { Text = "Bu çeviriyi uygula", AutoSize = true };
            var orjKopyala = new Button { Text = "Orijinali kopyala", AutoSize = true };
            var dugmeler = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
            dugmeler.Controls.AddRange(new Control[] { onceki, sonraki, uygula, orjKopyala, _uyari });
            duzen.Controls.Add(dugmeler, 0, 2); duzen.SetColumnSpan(dugmeler, 2);
            onceki.Click += (_, _) => { Uygula(); Git(-1); };
            sonraki.Click += (_, _) => { Uygula(); Git(1); };
            uygula.Click += (_, _) => Uygula();
            orjKopyala.Click += (_, _) => { if (_secili >= 0) _tr.Text = _orj.Text; };
            _tr.TextChanged += (_, _) => Denetle();

            // Alt düğmeler
            var disa = new Button { Text = "Dışa aktar (txt)...", AutoSize = true, Padding = new Padding(6, 3, 6, 3) };
            var ice = new Button { Text = "İçe aktar (txt)...", AutoSize = true, Padding = new Padding(6, 3, 6, 3) };
            var istem = new Button { Text = "Yapay zekâ istemini kopyala", AutoSize = true, Padding = new Padding(6, 3, 6, 3) };
            var kaydet = new Button { Text = "Kaydet", AutoSize = true, Padding = new Padding(14, 3, 14, 3) };
            var kapat = new Button { Text = "Kapat", AutoSize = true, Padding = new Padding(8, 3, 8, 3) };
            var alt = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(6) };
            alt.Controls.AddRange(new Control[] { disa, new Label { Text = "Dosya başına satır (0 = tek dosya):", AutoSize = true, Margin = new Padding(8, 8, 3, 3) }, _parca, ice, istem, kaydet, kapat });
            disa.Click += (_, _) => DisaAktar();
            ice.Click += (_, _) => IceAktar();
            istem.Click += (_, _) => { Clipboard.SetText(Istem()); MessageBox.Show(this, "İstem panoya kopyalandı. Yapay zekâ sohbetine yapıştırıp dışa aktardığın txt dosyasını ekle; dönen dosyayı \"İçe aktar\" ile al.", Text); };
            kaydet.Click += (_, _) => Kaydet();
            kapat.Click += (_, _) => Close();

            Controls.Add(_tablo); Controls.Add(duzen); Controls.Add(alt); Controls.Add(ust);

            _suzgec.SelectedIndexChanged += (_, _) => Suz();
            var zamanlayici = new System.Windows.Forms.Timer { Interval = 300 };
            zamanlayici.Tick += (_, _) => { zamanlayici.Stop(); Suz(); };
            _ara.TextChanged += (_, _) => { zamanlayici.Stop(); zamanlayici.Start(); };
            KeyDown += (_, e) =>
            {
                if (e.Control && e.KeyCode == Keys.Enter) { Uygula(); Git(1); e.SuppressKeyPress = true; }
                else if (e.Control && e.KeyCode == Keys.Down) { Uygula(); Git(1); e.SuppressKeyPress = true; }
                else if (e.Control && e.KeyCode == Keys.Up) { Uygula(); Git(-1); e.SuppressKeyPress = true; }
                else if (e.Control && e.KeyCode == Keys.S) { Uygula(); Kaydet(); e.SuppressKeyPress = true; }
            };
            FormClosing += (_, e) =>
            {
                Uygula();
                if (!_kaydedilmedi) return;
                var r = MessageBox.Show(this, "Kaydedilmemiş çeviriler var. Kaydedilsin mi?", Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (r == DialogResult.Cancel) e.Cancel = true; else if (r == DialogResult.Yes) Kaydet();
            };
            Shown += (_, _) => { UseWaitCursor = true; try { Yukle(); } finally { UseWaitCursor = false; } };
        }

        static string Tek(string s) => s.Replace("\r", "").Replace("\n", " ⏎ ");

        // ---------------- yükleme ----------------
        void Yukle()
        {
            var orjSira = new List<string>(); var gor = new HashSet<string>(StringComparer.Ordinal);
            var oyunIci = new HashSet<string>(StringComparer.Ordinal);
            void Ekle(string s) { if (s.Trim().Length > 0 && gor.Add(s)) orjSira.Add(s); }

            // 1) şablonlar (çıkarılan metinler)
            var cal = Islem.Calisma(_p);
            if (Directory.Exists(cal))
            {
                var dosyalar = _p.Motor == "unreal"
                    ? Directory.GetFiles(cal, "*.txt", SearchOption.AllDirectories).Where(f => !f.Contains("otomatik"))
                    : Directory.GetFiles(cal, "sablon*.txt", SearchOption.AllDirectories);
                foreach (var f in dosyalar.OrderBy(x => x))
                    foreach (var s in File.ReadLines(f, Encoding.UTF8))
                        if (!s.StartsWith("//") && s.EndsWith("=") && !s.EndsWith("\\=") && s.Length > 1) Ekle(Sozluk.Coz(s[..^1]));
            }
            // 2) oyun içinde görülüp sözlükte olmayanlar
            foreach (var s in Islem.OyunIciMetinler(_p, _oyun)) { Ekle(s); oyunIci.Add(s); }

            // 3) mevcut çeviriler (eklentiyle aynı sırada: alfabetik, sonraki dosya öncekini ezer)
            var tr = new Dictionary<string, (string t, string kaynak)>(StringComparer.Ordinal);
            if (Directory.Exists(_ceviriKlasoru))
                foreach (var f in Directory.GetFiles(_ceviriKlasoru, "*.txt", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    var ad = Path.GetFileName(f);
                    string kaynak = ad.Contains("otomatik") ? "makine" : ad.Equals(ElleDosya, StringComparison.OrdinalIgnoreCase) ? "elle" : Path.GetFileNameWithoutExtension(ad);
                    var soz = new Sozluk(); foreach (var l in File.ReadLines(f, Encoding.UTF8)) soz.SatirEkle(l);
                    foreach (var (k, v) in soz.Ciftler())
                    {
                        tr[k] = (v, kaynak); Ekle(k);
                        if (kaynak == "elle") _elle[k] = v;
                    }
                }

            _hepsi.Clear();
            var sozcuk = Kelimeler();
            // eklentinin oyunda yaptığı gibi: BÜYÜK HARFLİ ve "--SÜSLÜ--" biçimler sözlükteki karşılıktan türetilir
            var harfsiz = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in tr) harfsiz.TryAdd(kv.Key, kv.Value.t);
            var trKultur = new System.Globalization.CultureInfo("tr-TR");
            string Turet(string o)
            {
                const string sus = " -=*~[]•·>:_|+";
                int b = 0, e = o.Length;
                while (b < e && sus.IndexOf(o[b]) >= 0) b++;
                while (e > b && sus.IndexOf(o[e - 1]) >= 0) e--;
                if (e - b < 2) return null;
                var c = o[b..e];
                string t = tr.TryGetValue(c, out var x) ? x.t : harfsiz.TryGetValue(c, out var y) ? y : null;
                if (t == null) return null;
                if (c.Any(char.IsLetter) && c.Where(char.IsLetter).All(char.IsUpper))
                    t = string.Equals(t, c, StringComparison.OrdinalIgnoreCase) ? c : t.ToUpper(trKultur);
                return o[..b] + t + o[e..];
            }
            foreach (var o in orjSira)
            {
                tr.TryGetValue(o, out var t);
                if (t.t == null && Turet(o) is string tt) t = (tt, "türetilmiş");
                _hepsi.Add(new Kayit { Orj = o, Tr = t.t, Kaynak = t.kaynak ?? (oyunIci.Contains(o) ? "oyun içi" : "—"), Anlamli = AnlamliMi(o, sozcuk) });
            }
            // oyun içinde görülenler başa (oyuncunun gerçekten karşılaştığı metinler); List.Sort kararsız olduğundan sıra korunarak
            var once = _hepsi.Where(k => oyunIci.Contains(k.Orj)).ToList();
            var sonra = _hepsi.Where(k => !oyunIci.Contains(k.Orj)).ToList();
            _hepsi.Clear(); _hepsi.AddRange(once); _hepsi.AddRange(sonra);
            _oyunIci = oyunIci;
            Suz();
            if (_hepsi.Count == 0)
                MessageBox.Show(this, "Bu oyun için henüz metin yok. Önce \"Metinleri çıkar\" ya da \"Türkçe yap\" çalıştır; Unity oyunlarında oyunu biraz oynamak da ekranda görülen metinleri toplar.", Text);
        }
        HashSet<string> _oyunIci = new(StringComparer.Ordinal);

        static HashSet<string> Kelimeler()
        {
            var h = new HashSet<string>(StringComparer.Ordinal);
            var yol = Environment.GetEnvironmentVariable("TY_KELIMELER") ?? Path.Combine(TurkceYamaArac.Yollar.Araclar, "ingilizce_kelimeler.txt");
            try { if (File.Exists(yol)) foreach (var k in File.ReadLines(yol)) { var s = k.Trim(); if (s.Length >= 2) h.Add(s); } } catch { }
            return h;
        }

        static readonly Regex Etiket = new(@"<[^<>]{1,80}>", RegexOptions.Compiled);

        /// <summary>Makine çevirisindeki süzgeçle aynı: kelimelerin çoğu gerçek İngilizce olmalı; "Shoot2", "Fire16" gibi kod adları elenir.</summary>
        static bool AnlamliMi(string s, HashSet<string> sozcuk)
        {
            if (sozcuk.Count == 0) return true;
            var d = Etiket.Replace(s, " ");
            if (!d.Contains(' ') && Regex.IsMatch(d.Trim(), @"^[A-Za-z]+\d+$|[a-z][A-Z]|_")) return false;   // Shoot2, ShopIdle, fire_loop
            var kel = Regex.Matches(d, "[A-Za-z]{2,}").Select(m => m.Value.ToLowerInvariant()).ToList();
            if (kel.Count == 0) return false;
            return kel.Count(k => sozcuk.Contains(k)) >= Math.Ceiling(kel.Count * 0.6);
        }

        void Suz()
        {
            Uygula();
            string a = _ara.Text.Trim();
            int sz = _suzgec.SelectedIndex;
            _gorunen = _hepsi.Where(k =>
                (sz switch
                {
                    1 => string.IsNullOrEmpty(k.Tr) && k.Anlamli,
                    2 => k.Kaynak == "makine",
                    3 => k.Kaynak == "elle",
                    4 => _oyunIci.Contains(k.Orj),
                    5 => string.IsNullOrEmpty(k.Tr),
                    _ => true
                }) &&
                (a.Length == 0 || k.Orj.Contains(a, StringComparison.OrdinalIgnoreCase) || (k.Tr?.Contains(a, StringComparison.OrdinalIgnoreCase) ?? false))).ToList();
            _tablo.RowCount = 0;
            _tablo.RowCount = _gorunen.Count;
            int cevrili = _hepsi.Count(k => !string.IsNullOrEmpty(k.Tr));
            int anlamsiz = _hepsi.Count(k => string.IsNullOrEmpty(k.Tr) && !k.Anlamli);
            _sayi.Text = $"{_gorunen.Count} gösteriliyor · toplam {_hepsi.Count} metin: {cevrili} çevrili, {_hepsi.Count - cevrili - anlamsiz} çevrilmemiş, {anlamsiz} kod adı gibi görünen";
            _secili = -1;
            if (_gorunen.Count > 0) { _tablo.CurrentCell = _tablo.Rows[0].Cells[0]; Sec(); }
            else { _yukleniyor = true; _orj.Text = _tr.Text = ""; _yukleniyor = false; }
        }

        void Sec()
        {
            if (_tablo.CurrentCell == null) return;
            int i = _tablo.CurrentCell.RowIndex;
            if (i == _secili || i < 0 || i >= _gorunen.Count) return;
            Uygula();
            _secili = i;
            var k = _gorunen[i];
            _yukleniyor = true;
            _orj.Text = k.Orj.Replace("\r", "").Replace("\n", "\r\n");
            _tr.Text = (k.Tr ?? "").Replace("\r", "").Replace("\n", "\r\n");
            _yukleniyor = false;
            Denetle();
        }

        void Git(int yon)
        {
            if (_gorunen.Count == 0) return;
            int j = Math.Clamp((_secili < 0 ? 0 : _secili) + yon, 0, _gorunen.Count - 1);
            _tablo.CurrentCell = _tablo.Rows[j].Cells[0];
            _tablo.FirstDisplayedScrollingRowIndex = Math.Max(0, j - 5);
            Sec();
            _tr.Focus(); _tr.SelectionStart = _tr.TextLength;
        }

        /// <summary>Düzenleyicideki metni seçili kayda yazar.</summary>
        void Uygula()
        {
            if (_yukleniyor || _secili < 0 || _secili >= _gorunen.Count) return;
            var k = _gorunen[_secili];
            var yeni = _tr.Text.Replace("\r\n", "\n");
            if (yeni == (k.Tr ?? "")) return;
            Ata(k, yeni);
            _tablo.InvalidateRow(_secili);
        }

        void Ata(Kayit k, string yeni)
        {
            if (yeni.Trim().Length == 0) { _elle.Remove(k.Orj); k.Tr = null; k.Kaynak = "—"; }
            else { _elle[k.Orj] = yeni; k.Tr = yeni; k.Kaynak = "elle"; }
            _kaydedilmedi = true;
        }

        static readonly Regex Ozel = new(@"<[^<>]{1,80}>|\{\d+\}|%[sd]|\\n|\n", RegexOptions.Compiled);

        /// <summary>Etiket / yer tutucu / satır sonu sayısı orijinalle tutmuyorsa uyarır (oyunda bozuk görünmesin).</summary>
        void Denetle()
        {
            if (_secili < 0 || _secili >= _gorunen.Count || _tr.TextLength == 0) { _uyari.Text = ""; return; }
            var o = Ozel.Matches(_gorunen[_secili].Orj).Select(m => m.Value).OrderBy(x => x).ToList();
            var t = Ozel.Matches(_tr.Text.Replace("\r\n", "\n")).Select(m => m.Value).OrderBy(x => x).ToList();
            _uyari.Text = o.SequenceEqual(t) ? "" : "⚠ Etiketler (<...>), {0} gibi yer tutucular ya da satır sonları orijinalle aynı değil.";
        }

        // ---------------- kaydet ----------------
        void Kaydet()
        {
            Uygula();
            Directory.CreateDirectory(_ceviriKlasoru);
            var sb = new StringBuilder("// Elle yapılan çeviriler (Türkçe Yama Kurucu > Elle çeviri). Makine çevirisinin önüne geçer.\n");
            foreach (var kv in _elle) sb.Append(Sozluk.Kac(kv.Key)).Append('=').Append(Sozluk.Kac(kv.Value)).Append('\n');
            var yol = Path.Combine(_ceviriKlasoru, ElleDosya);
            File.WriteAllText(yol, sb.ToString(), new UTF8Encoding(false));
            string ek = "";
            var kurulu = Islem.KuruluCeviri(_p, _oyun);
            if (kurulu != null && Directory.Exists(kurulu))
            {
                try { File.Copy(yol, Path.Combine(kurulu, ElleDosya), true); ek = "\n\nYama kurulu olduğu için oyuna da kopyalandı: oyun açıksa F9 ile anında yüklenir."; }
                catch (Exception e) { ek = "\n\nOyuna kopyalanamadı (" + e.Message + "); \"Türkçe yap\" ile uygula."; }
            }
            else ek = "\n\nOyuna uygulamak için ana pencerede \"Türkçe yap\"a bas.";
            _kaydedilmedi = false;
            MessageBox.Show(this, $"{_elle.Count} elle çeviri kaydedildi:\n{yol}{ek}", Text);
        }

        // ---------------- dışa / içe aktar ----------------
        string Baslik() =>
            $"// {_p.Ad} — Türkçe Yama çeviri dosyası ({DateTime.Now:yyyy-MM-dd})\n" +
            "// Her satır: Orijinal=Türkçe. Yalnızca \"=\" işaretinin SAĞ tarafını yaz/değiştir; sol tarafa dokunma.\n" +
            "// \\n satır sonudur; <color=...> gibi etiketler, {0} gibi yer tutucular ve \\= aynen kalmalı. Boş bırakılan satır çevrilmemiş sayılır.\n" +
            "// Each line is Original=Turkish. Only fill/edit the text RIGHT of the first unescaped '='. Keep tags, {0} placeholders and \\n escapes.\n";

        void DisaAktar()
        {
            Uygula();
            if (_gorunen.Count == 0) { MessageBox.Show(this, "Listede gösterilen metin yok (süzgeci değiştir).", Text); return; }
            using var d = new SaveFileDialog { Filter = "Metin dosyası (*.txt)|*.txt", FileName = $"{_p.Ad}_ceviri.txt", Title = $"Listede gösterilen {_gorunen.Count} metni dışa aktar" };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            int parca = (int)_parca.Value;
            var gruplar = parca <= 0 ? new List<List<Kayit>> { _gorunen } : _gorunen.Chunk(parca).Select(c => c.ToList()).ToList();
            var yazilan = new List<string>();
            for (int g = 0; g < gruplar.Count; g++)
            {
                var yol = gruplar.Count == 1 ? d.FileName
                    : Path.Combine(Path.GetDirectoryName(d.FileName), $"{Path.GetFileNameWithoutExtension(d.FileName)}_{g + 1:D3}.txt");
                var sb = new StringBuilder(Baslik());
                foreach (var k in gruplar[g]) sb.Append(Sozluk.Kac(k.Orj)).Append('=').Append(Sozluk.Kac(k.Tr ?? "")).Append('\n');
                File.WriteAllText(yol, sb.ToString(), new UTF8Encoding(false));
                yazilan.Add(yol);
            }
            MessageBox.Show(this, $"{_gorunen.Count} metin {yazilan.Count} dosyaya yazıldı:\n{string.Join("\n", yazilan.Take(5))}{(yazilan.Count > 5 ? "\n..." : "")}\n\n" +
                "Dosyayı kendin çevirebilir ya da \"Yapay zekâ istemini kopyala\" ile bir yapay zekâya çevirtebilirsin. Sonra \"İçe aktar\".", Text);
        }

        void IceAktar()
        {
            Uygula();
            using var d = new OpenFileDialog { Filter = "Metin dosyası (*.txt)|*.txt|Tüm dosyalar|*.*", Multiselect = true, Title = "Çevrilmiş dosya(lar)ı seç" };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            var dizin = _hepsi.ToDictionary(k => k.Orj, StringComparer.Ordinal);
            var kirpik = new Dictionary<string, Kayit>(StringComparer.Ordinal);
            foreach (var k in _hepsi) kirpik.TryAdd(k.Orj.Trim(), k);
            int alinan = 0, ayni = 0, yeni = 0, uyumsuz = 0;
            foreach (var f in d.FileNames)
                foreach (var ham in File.ReadLines(f, Encoding.UTF8))
                {
                    var satir = ham.TrimEnd('\r');
                    if (satir.Length == 0 || satir.TrimStart().StartsWith("//")) continue;
                    int e = Ayrac(satir); if (e <= 0) continue;
                    var orj = Sozluk.Coz(satir[..e]); var tr = Sozluk.Coz(satir[(e + 1)..]);
                    if (tr.Trim().Length == 0) continue;
                    // yapay zekâlar bazen "=" çevresine boşluk koyar
                    if (!dizin.TryGetValue(orj, out var k) && !kirpik.TryGetValue(orj.Trim(), out k))
                    {
                        // listede olmayan metin: yine de elle çevirilere eklenir
                        k = new Kayit { Orj = orj.Trim(), Kaynak = "elle" }; _hepsi.Add(k); dizin[k.Orj] = k; kirpik.TryAdd(k.Orj, k); yeni++;
                    }
                    else if (orj != k.Orj && tr.StartsWith(" ") && !k.Orj.EndsWith(" ")) tr = tr.TrimStart();
                    if (tr == k.Tr) { ayni++; continue; }
                    if (Ozel.Matches(k.Orj).Count != Ozel.Matches(tr).Count) uyumsuz++;
                    Ata(k, tr); alinan++;
                }
            Suz();
            MessageBox.Show(this, $"{alinan} çeviri alındı ({ayni} zaten aynıydı{(yeni > 0 ? $", {yeni} listede olmayan metin eklendi" : "")})." +
                (uyumsuz > 0 ? $"\n⚠ {uyumsuz} çeviride etiket/yer tutucu/satır sonu sayısı orijinalden farklı; \"Elle çevrilmiş\" süzgeciyle kontrol edebilirsin." : "") +
                "\n\nKalıcı olması için \"Kaydet\"e bas.", Text);
        }

        static int Ayrac(string s)
        {
            for (int i = 0; i < s.Length; i++) { if (s[i] == '\\') { i++; continue; } if (s[i] == '=') return i; }
            return -1;
        }

        string Istem() =>
            $"Aşağıdaki dosya \"{_p.Ad}\" adlı video oyununun metinlerini içeriyor. Her satır \"Orijinal=Türkçe\" biçiminde.\n" +
            "Görevin: her satırın \"=\" işaretinden SONRAKİ kısmına, soldaki İngilizce metnin doğal, akıcı ve oyun diline uygun Türkçe çevirisini yazmak.\n" +
            "Kurallar:\n" +
            "- Sol tarafı (ilk \"=\" işaretine kadar) ASLA değiştirme; satır sırasını ve sayısını koru, satır ekleme/silme.\n" +
            "- <color=...>, </b> gibi etiketleri, {0} gibi yer tutucuları, \\n kaçışlarını ve \\= işaretlerini aynen koru; etiketlerin içindeki kelimeleri de uygun yere taşıyarak çevir.\n" +
            "- Düğme ve menü yazılarını kısa tut (\"Play\" = \"Oyna\", \"Quit\" = \"Çıkış\"). TAMAMI BÜYÜK HARF olan metinleri Türkçe büyük harfle yaz (i → İ).\n" +
            "- Özel adları, marka adlarını (Discord, Steam) ve oyuna özgü terimleri çevirme ya da tutarlı çevir.\n" +
            "- Sağ tarafı zaten dolu satırları gözden geçir, hatalıysa düzelt.\n" +
            "- Cevap olarak yalnızca dosyanın tam içeriğini aynı biçimde ver (yorum satırları dahil); açıklama ekleme. Uzunsa parça parça devam et.\n";
    }
}
