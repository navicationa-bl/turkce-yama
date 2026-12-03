using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace TurkceYama
{
    /// <summary>
    /// "Kaynakta çeviri": yalnızca yapılandırmada adı verilen, SADECE GÖRÜNTÜLEME amaçlı alanları
    /// (açıklamalar, diyalog cümleleri) oyun varlıklarında BELLEKTE çevirir.
    /// Neden: oyun bu metinleri ekrana basmadan önce işler ($DMG gibi değerleri doldurur, harf harf yazar);
    /// ekran katmanında birebir eşleşme mümkün olmaz. Dosyalar değişmez, F10 ile bellekteki orijinal geri yüklenir.
    /// İsim alanları (eşya/görev adı vb.) kayıt ve ağ anahtarı olarak kullanılabildiği için buraya EKLENMEMELİDİR.
    /// </summary>
    internal static class KaynakCeviri
    {
        static HashSet<string> _alanlar = new HashSet<string>();
        sealed class Degisim { public object Hedef; public FieldInfo Alan; public IList Liste; public int Indeks; public string Orijinal; public string Ceviri; }
        static readonly List<Degisim> Degisimler = new List<Degisim>();
        // Unity, boşaltılıp yeniden yüklenen varlığa aynı InstanceID'yi verir; yerel (native) adres ise değişir.
        // Bu yüzden işlenmiş nesne InstanceID + yerel adres çiftiyle tanınır.
        static readonly Dictionary<int, IntPtr> Islenen = new Dictionary<int, IntPtr>();
        static readonly FieldInfo YerelAdres = typeof(UnityEngine.Object).GetField("m_CachedPtr", BindingFlags.Instance | BindingFlags.NonPublic);
        static IntPtr Adres(UnityEngine.Object o) { try { return YerelAdres != null ? (IntPtr)YerelAdres.GetValue(o) : IntPtr.Zero; } catch { return IntPtr.Zero; } }
        static readonly Dictionary<Type, FieldInfo[]> AlanOnbellek = new Dictionary<Type, FieldInfo[]>();

        public static void Ayarla(string liste)
        {
            _alanlar = new HashSet<string>(StringComparer.Ordinal);
            foreach (var a in liste.Split(',')) { var t = a.Trim(); if (t.Length > 0) _alanlar.Add(t); }
        }

        public static bool Etkin => _alanlar.Count > 0;

        /// <summary>Henüz işlenmemiş varlıkları tarar.</summary>
        public static void Uygula()
        {
            if (!Etkin || !Plugin.Aktif) return;
            int n = 0;
            UnityEngine.Object[] hepsi;
            try { hepsi = Resources.FindObjectsOfTypeAll(typeof(ScriptableObject)); } catch { return; }
            foreach (var o in hepsi) n += Isle(o);
            try { hepsi = Resources.FindObjectsOfTypeAll(typeof(MonoBehaviour)); } catch { hepsi = new UnityEngine.Object[0]; }
            foreach (var o in hepsi) n += Isle(o);
            if (n > 0) Plugin.Log.LogInfo($"Kaynakta {n} metin çevrildi.");
        }

        static int Isle(UnityEngine.Object o)
        {
            if (o == null) return 0;
            int id = o.GetInstanceID();
            var adres = Adres(o);
            if (Islenen.TryGetValue(id, out var eski) && eski == adres) return 0;
            Islenen[id] = adres;
            var t = o.GetType();
            var asm = t.Assembly.GetName().Name;
            if (asm.StartsWith("UnityEngine") || asm.StartsWith("Unity.") || asm.StartsWith("TurkceYama") || asm.StartsWith("BepInEx")) return 0;
            int n = 0;
            try { n = Gez(o, 0, new HashSet<object>()); }
            catch (Exception e) { Plugin.Log.LogWarning($"Kaynak çeviri hatası ({t.Name} '{o.name}'): {e.GetType().Name}: {e.Message}"); }
            return n;
        }

        static FieldInfo[] Alanlar(Type t)
        {
            if (AlanOnbellek.TryGetValue(t, out var a)) return a;
            var l = new List<FieldInfo>();
            for (var tt = t; tt != null && tt != typeof(object) && tt != typeof(MonoBehaviour) && tt != typeof(ScriptableObject); tt = tt.BaseType)
                foreach (var f in tt.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (f.IsNotSerialized || f.IsInitOnly) continue;
                    if (!f.IsPublic && f.GetCustomAttributes(typeof(SerializeField), true).Length == 0) continue;
                    var ft = f.FieldType;
                    if (ft == typeof(string) ? _alanlar.Contains(f.Name) : !ft.IsPrimitive && !ft.IsEnum && !typeof(UnityEngine.Object).IsAssignableFrom(ft))
                        l.Add(f);
                }
            return AlanOnbellek[t] = l.ToArray();
        }

        static int Gez(object o, int derinlik, HashSet<object> ziyaret)
        {
            if (o == null || derinlik > 6) return 0;
            var t = o.GetType();
            if (!t.IsValueType && !ziyaret.Add(o)) return 0;
            int n = 0;
            foreach (var f in Alanlar(t))
            {
                object v;
                try { v = f.GetValue(o); } catch { continue; }
                if (v == null) continue;
                if (v is string s)
                {
                    var tr = Ceviri.Cevir(s);
                    if (tr != null && !t.IsValueType) { f.SetValue(o, tr); Degisimler.Add(new Degisim { Hedef = o, Alan = f, Orijinal = s, Ceviri = tr }); n++; }
                    continue;
                }
                if (v is IList liste)
                {
                    bool metinListesi = _alanlar.Contains(f.Name);
                    for (int i = 0; i < liste.Count && i < 5000; i++)
                    {
                        var e = liste[i];
                        if (e == null) continue;
                        if (e is string es)
                        {
                            if (!metinListesi) continue;
                            var tr = Ceviri.Cevir(es);
                            if (tr != null && !liste.IsReadOnly) { liste[i] = tr; Degisimler.Add(new Degisim { Liste = liste, Indeks = i, Orijinal = es, Ceviri = tr }); n++; }
                        }
                        else if (Gezilebilir(e.GetType())) n += Gez(e, derinlik + 1, ziyaret);
                    }
                    continue;
                }
                if (Gezilebilir(v.GetType()) && !v.GetType().IsValueType) n += Gez(v, derinlik + 1, ziyaret);
            }
            return n;
        }

        static bool Gezilebilir(Type t) =>
            !t.IsPrimitive && !t.IsEnum && t != typeof(string) && !typeof(UnityEngine.Object).IsAssignableFrom(t)
            && t.Namespace?.StartsWith("UnityEngine") != true && t.Namespace?.StartsWith("System") != true
            && t.GetCustomAttributes(typeof(SerializableAttribute), false).Length > 0;

        /// <summary>Bellekteki tüm değişiklikleri orijinaline döndürür (F10 / yeniden yükleme).</summary>
        public static void GeriAl()
        {
            for (int i = Degisimler.Count - 1; i >= 0; i--)
            {
                var d = Degisimler[i];
                try
                {
                    if (d.Liste != null) { if (d.Indeks < d.Liste.Count && Equals(d.Liste[d.Indeks], d.Ceviri)) d.Liste[d.Indeks] = d.Orijinal; }
                    else if (d.Hedef != null && (d.Hedef as UnityEngine.Object) != null && Equals(d.Alan.GetValue(d.Hedef), d.Ceviri)) d.Alan.SetValue(d.Hedef, d.Orijinal);
                }
                catch { }
            }
            Degisimler.Clear();
            Islenen.Clear();
        }
    }
}
