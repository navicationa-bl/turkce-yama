using System.Text;
using System.Text.Json;
using UndertaleModLib;
using UndertaleModLib.Compiler;
using UndertaleModLib.Models;
using TurkceYama.Motorlar.GameMaker;

namespace TyTest;

/// <summary>
/// Geliştirme: Heartbound'un deneme kopyasına, kurulu bütün diyalogları oyunun kendi metin kutusunda sırayla oynatan bir sürücü ekler. Oyun çökerse
/// son oynatılan satır günlükte görünür. Yalnız deneme kopyasında kullanılır.
/// </summary>
static class HbGezi
{
    static UndertaleData Oku(string y) { using var f = new FileStream(y, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20); return UndertaleIO.Read(f); }
    public static int Bilgi(string y)
    {
        var d = Oku(y); Console.WriteLine($"{d.GeneralInfo.Major}.{d.GeneralInfo.Minor}.{d.GeneralInfo.Release}"); foreach (var r in d.Rooms.Take(6)) { Console.WriteLine($"oda {r.Name.Content} {r.Width}x{r.Height} hız {r.Speed}"); foreach (var o in r.GameObjects.Select(g => g.ObjectDefinition).Distinct()) Console.WriteLine($"   {o?.Name.Content} kalıcı {o?.Persistent}: {string.Join(" ", o?.Events.SelectMany((e, i) => e.Select(x => (EventType)i + "/" + x.EventSubtype)) ?? Array.Empty<string>())}"); } return 0;
    }
    /// <summary>İki sürümün diyaloglarını yan yana yazar: aynı kalanlar çevrilmemiştir.</summary>
    public static int Liste(string asil, string yamali)
    {
        List<(string y, string m)> L(string y) { var d = Oku(y); var an = new GmlAnaliz(d); an.Calis(default); return an.Sabitler.Where(s => s.Kod.Name.Content.Contains("_ENUS") && s.Metin.Any(char.IsLetter)).Select(s => (s.Kod.Name.Content + "|" + s.Sira, s.Metin)).ToList(); } var a = L(asil); var b = L(yamali); Console.WriteLine($"{a.Count} / {b.Count}"); if (a.Count != b.Count) return 1; int n = 0; for (int i = 0; i < a.Count; i++) if (a[i].m == b[i].m) { n++; Console.WriteLine(a[i].y + " | " + a[i].m); } Console.WriteLine($"{n} aynı"); return 0;
    }
    /// <param name="a">hbgez &lt;asıl data.win&gt; &lt;yazılacak data.win&gt; &lt;nesne&gt; [süzgeç] [yavaş]</param>
    public static int Kur(string[] a)
    {
        var d = Oku(a[1]); var an = new GmlAnaliz(d); an.Calis(default); var l = an.Sabitler.Where(s => s.Kod.Name.Content.Contains("_ENUS") && s.Satir != null && s.Satir.ContainsKey(2) && s.Metin.Length > 0 && s.Kisitlar.Any(x => x.Tur == TurkceYama.Motorlar.Kod.KisitTur.Harf)).Select(s => (s.Metin, kim: s.Satir[2])).Distinct().ToList(); if (a.Length > 4 && a[4] != "-") l = l.Where(x => System.Text.RegularExpressions.Regex.IsMatch(x.Metin, a[4])).ToList(); bool yavas = a.Length > 5;
        File.WriteAllLines(Path.Combine(Path.GetDirectoryName(a[2]), "ty_liste.txt"), l.Select(x => x.kim + "|" + x.Metin), new UTF8Encoding(false)); Console.WriteLine($"{l.Count} diyalog"); int K = yavas ? 4 : 5;
        var g = new CodeImportGroup(d); g.QueueReplace("gml_GlobalScript_ty_gezi", $$"""
            function ty_gezi()
            {
                if (room != menu_language || !variable_global_exists("talky_list") || !variable_global_exists("letter_map")) exit;
                if (!variable_global_exists("ty_n"))
                {
                    global.ty_n = 0; global.ty_kare = 0; global.ty_tk = []; global.ty_kutu = []; global.ty_no = []; global.ty_d = file_text_open_read("ty_liste.txt"); show_debug_message("TY basla"); {{(yavas ? "" : "display_reset(0, false); game_set_speed(3000, gamespeed_fps);")}}
                    for (var i = 0; i < {{K}}; i++) { global.ty_tk[i] = noone; global.ty_kutu[i] = noone; global.ty_no[i] = 0; }
                }
                global.ty_kare++; if (global.ty_kare < 30) exit;
                for (var i = 0; i < {{K}}; i++)
                {
                    var bitti = true; if (global.ty_kutu[i] != noone) { if (instance_exists(global.ty_kutu[i])) { var kt = global.ty_kutu[i]; bitti = kt.count > string_length(kt.message_text) && kt.message_text != ""; global.ty_no[i]++; if (!bitti || global.ty_no[i] < {{(yavas ? 100000 : 0)}}) continue; with (kt) instance_destroy(); } global.ty_kutu[i] = noone; }
                    if (file_text_eof(global.ty_d)) { if (i == 0) { var kalan = false; for (var j = 1; j < {{K}}; j++) if (global.ty_kutu[j] != noone) kalan = true; if (!kalan) { show_debug_message("TY bitti " + string(global.ty_n)); game_end(); } } continue; }
                    var s = file_text_read_string(global.ty_d); file_text_readln(global.ty_d); var p = string_pos("|", s); var kim = real(string_copy(s, 1, p - 1)); var m = string_delete(s, 1, p); global.ty_n++; show_debug_message("TY " + string(global.ty_n));
                    if (global.ty_tk[i] == noone) global.ty_tk[i] = instance_create_depth(320, 60 + i * 75, 0, obj_textbox_border);
                    global.dialog_array[1][1] = m; global.dialog_array[1][2] = kim; global.current_talker = -12;
                    with (global.ty_tk[i]) { visible = false; x = 330; y = 45 + i * 80; cur_message = 1; text_flipped = 0; text_border = 1; text_skip = 1; text_fade = 0; text_timer = 0; text_timer_type = 0; text_location = 10; text_move = 1; message_text = ""; altmessage_text = ""; message_language_list = 0; message_speed_list = 0; message_voice_list = 0; message_emotion_list = 0; message_color_list = 0; message_spinning_list = 0; message_flying_list = 0; base_message = ""; talking_state = 0; character_index = 0; activate_dialog(); }
                    global.ty_kutu[i] = noone; with (obj_textbox) if (stored_talker == global.ty_tk[i]) global.ty_kutu[i] = id; global.ty_no[i] = 0;
                }
            }
            """); var nesne = d.GameObjects.ByName(a[3]) ?? throw new Exception("nesne yok"); var kod = nesne.EventHandlerFor(EventType.Step, EventSubtypeStep.Step, d); g.QueueAppend(kod, "ty_gezi();"); var sonuc = g.Import(false); if (!sonuc.Successful) { Console.WriteLine(sonuc.PrintAllErrors(true)); return 1; }
        using (var f = new FileStream(a[2], FileMode.Create)) UndertaleIO.Write(f, d); Console.WriteLine("yazıldı"); return 0;
    }
}
