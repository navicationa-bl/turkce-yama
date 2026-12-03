using System.Diagnostics;
using System.Text;
using TurkceYamaArac;

namespace Kurucu
{
    /// <summary>
    /// Çeviri kaynakları: sıra, açık/kapalı, API anahtarı (DPAPI ile şifreli saklanır), model adı, "Kaynakları dene".
    /// </summary>
    internal sealed class KaynakFormu : Form
    {
        readonly CeviriAyarlari _a = CeviriAyarlari.Yukle();
        readonly ListBox _sira = new() { Dock = DockStyle.Fill, IntegralHeight = false, FormattingEnabled = true };
        readonly CheckBox _etkin = new() { Text = "Bu kaynağı kullan", AutoSize = true };
        readonly TextBox _anahtar = new() { Width = 420, UseSystemPasswordChar = true };
        readonly TextBox _model = new() { Width = 420 };
        readonly Label _not = new() { AutoSize = true, MaximumSize = new Size(440, 0), ForeColor = Color.DimGray };
        readonly Label _anahtarEt = new() { Text = "API anahtarı:", AutoSize = true };
        readonly LinkLabel _adres = new() { AutoSize = true, Text = "Anahtar al" };
        readonly TextBox _sonuc = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Font = new Font("Consolas", 9f) };
        readonly Dictionary<string, string> _yeniAnahtar = new(StringComparer.OrdinalIgnoreCase);
        string _secili;
        bool _yukleniyor;

        public KaynakFormu()
        {
            Text = "Çeviri kaynakları";
            Width = 900; Height = 640; MinimumSize = new Size(760, 520);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 9.75f);

            var ust = new Label
            {
                Dock = DockStyle.Top, AutoSize = false, Height = 54, Padding = new Padding(8, 6, 8, 0),
                Text = "Makine çevirisi bu sırayla denenir; sınıra takılan kaynak atlanır, sıradakine geçilir.\n" +
                       "Anahtarlar yalnızca bu bilgisayarda, Windows hesabına özel şifrelenerek saklanır."
            };

            var sol = new Panel { Dock = DockStyle.Left, Width = 360, Padding = new Padding(8) };
            var yukari = new Button { Text = "▲ Yukarı", AutoSize = true };
            var asagi = new Button { Text = "▼ Aşağı", AutoSize = true };
            var sdugme = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
            sdugme.Controls.AddRange(new Control[] { yukari, asagi });
            sol.Controls.Add(_sira); sol.Controls.Add(sdugme);

            var sag = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Padding = new Padding(8) };
            sag.Controls.Add(_etkin); sag.Controls.Add(_not);
            sag.Controls.Add(_anahtarEt); sag.Controls.Add(_anahtar);
            var goster = new CheckBox { Text = "Anahtarı göster", AutoSize = true };
            goster.CheckedChanged += (_, _) => _anahtar.UseSystemPasswordChar = !goster.Checked;
            sag.Controls.Add(goster);
            sag.Controls.Add(new Label { Text = "Model (boş = önerilen):", AutoSize = true, Margin = new Padding(3, 10, 3, 0) });
            sag.Controls.Add(_model);
            sag.Controls.Add(_adres);

            var dene = new Button { Text = "Kaynakları dene", AutoSize = true, Padding = new Padding(8, 3, 8, 3) };
            var kaydet = new Button { Text = "Kaydet", AutoSize = true, Padding = new Padding(14, 3, 14, 3) };
            var iptal = new Button { Text = "Kapat", AutoSize = true, Padding = new Padding(8, 3, 8, 3), DialogResult = DialogResult.Cancel };
            var alt = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
            alt.Controls.AddRange(new Control[] { iptal, kaydet, dene });

            var sagKap = new Panel { Dock = DockStyle.Fill };
            sagKap.Controls.Add(_sonuc); sagKap.Controls.Add(sag);
            Controls.Add(sagKap); Controls.Add(sol); Controls.Add(alt); Controls.Add(ust);
            CancelButton = iptal;

            foreach (var k in _a.Sira) _sira.Items.Add(k);
            _sira.Format += (_, e) => { var k = (string)e.ListItem; e.Value = (_a.Etkin(k) ? "" : "(kapalı) ") + CeviriAyarlari.Bilgi[k].Ad + (Hazir(k) ? "" : "  — anahtar yok"); };
            _sira.SelectedIndexChanged += (_, _) => Sec();
            _etkin.CheckedChanged += (_, _) => { if (_yukleniyor || _secili == null) return; _a.Kaynaklar[_secili].Etkin = _etkin.Checked; Yenile(); };
            _anahtar.TextChanged += (_, _) => { if (!_yukleniyor && _secili != null) { _yeniAnahtar[_secili] = _anahtar.Text; Yenile(); } };
            _model.TextChanged += (_, _) => { if (!_yukleniyor && _secili != null) _a.Kaynaklar[_secili].Model = _model.Text.Trim(); };
            _adres.LinkClicked += (_, _) => { var u = CeviriAyarlari.Bilgi[_secili].Adres; if (u.Length > 0) Process.Start(new ProcessStartInfo(u) { UseShellExecute = true }); };
            yukari.Click += (_, _) => Tasi(-1);
            asagi.Click += (_, _) => Tasi(1);
            kaydet.Click += (_, _) => { Kaydet(); _sonuc.Text = "Kaydedildi: " + CeviriAyarlari.Yol; };
            dene.Click += async (_, _) => { Kaydet(); await Dene(dene); };
            if (_sira.Items.Count > 0) _sira.SelectedIndex = 0;
        }

        bool Hazir(string k) => !CeviriAyarlari.Bilgi[k].AnahtarGerekli ||
            (_yeniAnahtar.TryGetValue(k, out var y) ? y.Trim().Length > 0 : _a.AnahtarAl(k).Length > 0);

        void Yenile() { _yukleniyor = true; int i = _sira.SelectedIndex; _sira.Items[i] = _sira.Items[i]; _sira.SelectedIndex = i; _yukleniyor = false; }

        void Sec()
        {
            if (_sira.SelectedItem is not string k) return;
            _yukleniyor = true;
            _secili = k;
            var b = CeviriAyarlari.Bilgi[k];
            _etkin.Checked = _a.Etkin(k);
            _not.Text = b.Not;
            _anahtar.Visible = _anahtarEt.Visible = b.AnahtarGerekli;
            _anahtar.Text = _yeniAnahtar.TryGetValue(k, out var y) ? y : _a.AnahtarAl(k);
            _model.Text = _a.Kaynaklar.TryGetValue(k, out var ka) ? ka.Model : "";
            _model.PlaceholderText = b.Model;
            _model.Enabled = k is not ("deepl" or "google");
            _adres.Visible = b.Adres.Length > 0;
            _adres.Text = b.AnahtarGerekli ? "Anahtar al: " + b.Adres : "Model sayfası: " + b.Adres;
            _yukleniyor = false;
        }

        void Tasi(int yon)
        {
            int i = _sira.SelectedIndex, j = i + yon;
            if (i < 0 || j < 0 || j >= _sira.Items.Count) return;
            var o = _sira.Items[i]; _sira.Items.RemoveAt(i); _sira.Items.Insert(j, o); _sira.SelectedIndex = j;
        }

        void Kaydet()
        {
            foreach (var kv in _yeniAnahtar) _a.AnahtarYaz(kv.Key, kv.Value);
            _yeniAnahtar.Clear();
            _a.Sira = _sira.Items.Cast<string>().ToList();
            _a.Kaydet();
        }

        async Task Dene(Button d)
        {
            d.Enabled = false; _sonuc.Text = "Her kaynak örnek metinlerle deneniyor (yerel model bir iki dakika sürebilir)...\r\n";
            try
            {
                var psi = new ProcessStartInfo(Islem.Arac, "kaynak-dene")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
                using var p = Process.Start(psi);
                p.OutputDataReceived += (_, e) => { if (e.Data != null) BeginInvoke(() => _sonuc.AppendText(e.Data + "\r\n")); };
                p.ErrorDataReceived += (_, e) => { if (e.Data != null) BeginInvoke(() => _sonuc.AppendText(e.Data + "\r\n")); };
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                await p.WaitForExitAsync();
            }
            catch (Exception e) { _sonuc.AppendText("Hata: " + e.Message); }
            finally { d.Enabled = true; }
        }
    }
}
