// Yalnız geliştirme denemesi içindir: Unity (Mono) oyununun içinde çalışıp bütün sahneleri gezer, ekrandaki yazıları, taşmaları ve hataları listeler.
// Oyunun kendi UnityEngine.dll'ine karşı, C# 5 sözdizimiyle derlenir.
using System; using System.Collections; using System.Collections.Generic; using System.IO; using System.Reflection; using System.Text; using UnityEngine; using UnityEngine.SceneManagement;
public class TySurucu : MonoBehaviour
{
    static bool _basladi; static string _k; static StreamWriter _y; static float _bekle = 3f, _tikla = 6f; static readonly HashSet<string> _gorulen = new HashSet<string>(); static int _no, _hata, _bas, _son = 9999;
    static Type _tmp, _ui; static readonly System.Random _r = new System.Random(5); static readonly HashSet<int> _basilan = new HashSet<int>();
    public static void Baslat()
    {
        if (_basladi) return; _basladi = true; _k = Environment.GetEnvironmentVariable("TY_SURUCU"); if (string.IsNullOrEmpty(_k)) return;
        try
        {
            Directory.CreateDirectory(_k); _y = new StreamWriter(Path.Combine(_k, "surucu.tsv"), false, new UTF8Encoding(false)); _y.AutoFlush = true; float f; int n;
            if (float.TryParse(Environment.GetEnvironmentVariable("TY_BEKLE"), out f)) _bekle = f; if (float.TryParse(Environment.GetEnvironmentVariable("TY_TIKLA"), out f)) _tikla = f; if (int.TryParse(Environment.GetEnvironmentVariable("TY_SAHNEBAS"), out n)) _bas = n; if (int.TryParse(Environment.GetEnvironmentVariable("TY_SAHNESON"), out n)) _son = n;
            Application.runInBackground = true; Application.logMessageReceived += delegate (string c, string s, LogType t) { if (t == LogType.Exception || t == LogType.Error && _hata < 400) { _hata++; Yaz("HATA", t.ToString(), c, s); } };
            var g = new GameObject("TySurucu"); DontDestroyOnLoad(g); g.hideFlags = HideFlags.HideAndDontSave; g.AddComponent<TySurucu>(); Yaz("BASLADI", Application.unityVersion, SceneManager.sceneCountInBuildSettings.ToString(), Application.persistentDataPath);
        }
        catch (Exception e) { try { File.WriteAllText(Path.Combine(_k, "surucu_hata.txt"), e.ToString()); } catch { } }
    }
    static string T(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n"); }
    static void Yaz(string tur, params string[] a) { try { var b = new StringBuilder(tur); foreach (var x in a) b.Append('\t').Append(T(x)); _y.WriteLine(b.ToString()); } catch { } }
    void Start() { foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) { try { if (_tmp == null) _tmp = a.GetType("TMPro.TMP_Text"); if (_ui == null) _ui = a.GetType("UnityEngine.UI.Text"); } catch { } } StartCoroutine(Gez()); }
    void Update() { AudioListener.volume = 0f; if (Screen.fullScreen) Screen.SetResolution(1280, 720, false); }
    IEnumerator Bekle(float s) { float b = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - b < s) yield return null; }
    IEnumerator Gez()
    {
        yield return StartCoroutine(Bekle(_bekle + 3f)); yield return StartCoroutine(Sahne("baslangic")); int n = SceneManager.sceneCountInBuildSettings;
        for (int i = _bas; i < n && i <= _son; i++)
        {
            bool ok = true; try { Yaz("SAHNE", i.ToString()); SceneManager.LoadScene(i); } catch (Exception e) { Yaz("HATA", "Sahne", e.Message, e.StackTrace); ok = false; } if (!ok) continue;
            yield return StartCoroutine(Bekle(_bekle)); yield return StartCoroutine(Sahne(i.ToString("000")));
        }
        Yaz("BITTI", _gorulen.Count.ToString(), _hata.ToString()); _y.Close(); yield return null; System.Diagnostics.Process.GetCurrentProcess().Kill();
    }
    IEnumerator Sahne(string ad)
    {
        Yazilar(ad, true); yield return StartCoroutine(Cek(ad)); float b = Time.realtimeSinceStartup; int k = 0;
        while (Time.realtimeSinceStartup - b < _tikla)
        {
            if (!Tikla()) break; yield return StartCoroutine(Bekle(0.7f)); int yeni = Yazilar(ad, false); if (yeni > 0 && k < 6) { k++; yield return StartCoroutine(Cek(ad + "_" + k)); }
        }
    }
    IEnumerator Cek(string ad)
    {
        yield return new WaitForEndOfFrame(); Texture2D t = null; try { t = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0, false); t.Apply(); File.WriteAllBytes(Path.Combine(_k, (_no++).ToString("000") + "_" + ad + ".jpg"), ImageConversion.EncodeToJPG(t, 82)); } catch (Exception e) { Yaz("HATA", "Görüntü", e.Message, ""); } if (t != null) Destroy(t);
    }
    static string Yol(Transform t) { var s = t.name; while (t.parent != null) { t = t.parent; s = t.name + "/" + s; } return s; }
    static object Al(object o, string ad) { var p = o.GetType().GetProperty(ad, BindingFlags.Public | BindingFlags.Instance); return p == null ? null : p.GetValue(o, null); }
    static bool Tasiyor(Component c, bool tmp, string s, out string olcu)
    {
        olcu = ""; try
        {
            var r = c.GetComponent<RectTransform>(); if (r == null) return false; float w = r.rect.width, h = r.rect.height, pw, ph; if (w < 2 || h < 2) return false;
            if (tmp) { bool kay = (bool)(Al(c, "enableWordWrapping") ?? true); var m = c.GetType().GetMethod("GetPreferredValues", new[] { typeof(string), typeof(float), typeof(float) }); var v = (Vector2)m.Invoke(c, new object[] { s, kay ? w : 100000f, 100000f }); pw = v.x; ph = v.y; if (!kay && pw > w * 1.02f) { olcu = pw.ToString("0") + ">" + w.ToString("0") + " en"; return true; } var mr = Al(c, "margin"); if (mr is Vector4) { var q = (Vector4)mr; h -= q.y + q.w; } }
            else
            {
                var gen = Al(c, "cachedTextGeneratorForLayout"); var ay = (TextGenerationSettings)c.GetType().GetMethod("GetGenerationSettings").Invoke(c, new object[] { new Vector2(w, 0f) }); var tg = (TextGenerator)gen; float ppu = (float)(Al(c, "pixelsPerUnit") ?? 1f); if (ay.horizontalOverflow == HorizontalWrapMode.Overflow) { pw = tg.GetPreferredWidth(s, ay) / ppu; if (pw > w * 1.02f) { olcu = pw.ToString("0") + ">" + w.ToString("0") + " en"; return true; } }
                if (ay.resizeTextForBestFit) ay.fontSize = ay.resizeTextMinSize; ph = tg.GetPreferredHeight(s, ay) / ppu;
            }
            if (ph > h * 1.05f) { olcu = ph.ToString("0") + ">" + h.ToString("0") + " boy"; return true; }
        }
        catch (Exception e) { olcu = "?" + e.GetType().Name; } return false;
    }
    int Yazilar(string sahne, bool hepsi)
    {
        int yeni = 0; foreach (var tur in new[] { _tmp, _ui, typeof(TextMesh) })
        {
            if (tur == null) continue; foreach (var o in Resources.FindObjectsOfTypeAll(tur))
            {
                var c = o as Component; if (c == null || c.gameObject == null || !c.gameObject.scene.IsValid()) continue; bool acik = c.gameObject.activeInHierarchy; if (!hepsi && !acik) continue; string s = null; try { s = (string)Al(c, "text"); } catch { } if (string.IsNullOrEmpty(s) || s.Trim().Length < 2) continue;
                var yol = Yol(c.transform); if (!_gorulen.Add((acik ? "+" : "-") + yol + "|" + s)) continue; if (acik) yeni++; string olcu; bool t = Tasiyor(c, tur == _tmp, s, out olcu); string yt = ""; try { var fo = Al(c, "font") as UnityEngine.Object; if (fo != null) yt = fo.name; } catch { } Yaz(acik ? "YAZI" : "kapali", sahne, yol, s, t ? "TASMA " + olcu : "", yt);
            }
        }
        return yeni;
    }
    static readonly string[] Yasak = { "quit", "exit", "çık", "delete", "sil", "reset", "sıfırla", "steam", "discord", "twitter", "wishlist", "url", "link", "facebook", "youtube", "feedback", "web", "store", "online", "multiplayer", "host", "join", "server" };
    /** Görünen düğmelerden daha önce basılmamış birine basar (menüler, diyaloglar ilerlesin diye). */
    bool Tikla()
    {
        try
        {
            var l = new List<Component>(); foreach (var o in Resources.FindObjectsOfTypeAll(typeof(MonoBehaviour))) { var c = o as MonoBehaviour; if (c == null || !c.isActiveAndEnabled) continue; var t = c.GetType(); while (t != null && t.FullName != "UnityEngine.UI.Button") t = t.BaseType; if (t == null) continue; var y = Yol(c.transform).ToLowerInvariant(); bool yas = false; foreach (var x in Yasak) if (y.Contains(x)) yas = true; if (!yas && !_basilan.Contains(c.GetInstanceID())) l.Add(c); }
            if (l.Count == 0) return _basilan.Count > 0; var b = l[_r.Next(l.Count)]; _basilan.Add(b.GetInstanceID()); var ev = Al(b, "onClick"); Yaz("TIK", Yol(b.transform)); ev.GetType().GetMethod("Invoke", Type.EmptyTypes).Invoke(ev, null); return true;
        }
        catch (Exception e) { Yaz("HATA", "Tıklama", (e.InnerException ?? e).Message, (e.InnerException ?? e).StackTrace); return true; }
    }
}
