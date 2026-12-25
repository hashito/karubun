using System.Globalization;
using System.Web.Script.Serialization;
using System.Windows.Controls;

namespace Karubun.UI
{
    /// <summary>AI からの実行で返す失敗。code は missing_args・invalid_args・not_supported など。need は足りない値の説明。</summary>
    public sealed class AiError : Exception
    {
        public readonly string Code; public readonly object Need;
        public AiError(string code, string message, object need = null) : base(message) { Code = code; Need = need; }
    }

    /// <summary>引数の説明を集めるためだけの実行（probe）で、最初のダイアログ・メニューに来たら投げて止める。</summary>
    public sealed class AiProbe : Exception
    {
        public readonly List<Dictionary<string, object>> Fields;
        public AiProbe(List<Dictionary<string, object>> f) : base("probe") { Fields = f; }
    }

    /// <summary>
    /// AI からのコマンド実行の状態（かる AI 操作・プロトコル 1）。Args が null でないあいだは AI からの実行中で、
    /// ダイアログ（Form）・メニュー（Ui.Pop）・色・確認・ファイル選択は画面に出さず、Args の値を使う。
    /// </summary>
    public static class Ai
    {
        public static Dictionary<string, object> Args; public static bool Probe;
        public static List<string> Messages = new(), Blocked = new(); public static List<object> Dialogs = new();
        public static bool Active => Args != null;
        public static readonly JavaScriptSerializer Json = new() { MaxJsonLength = int.MaxValue, RecursionLimit = 64 };

        public static void Begin(Dictionary<string, object> a, bool probe = false) { Args = a ?? new(); Probe = probe; Messages = new(); Blocked = new(); Dialogs = new(); }
        /// <summary>AI の実行中に作ったダイアログの窓（画面には出さない）。作っただけの窓も閉じないとアプリが終われないので、終わりに閉じる。</summary>
        public static readonly List<System.Windows.Window> Made = new();
        public static void End() { Args = null; Probe = false; foreach (var w in Made) try { w.Close(); } catch (InvalidOperationException) { } Made.Clear(); }
        public static bool Has(string k) => Args != null && Args.ContainsKey(k);
        public static object Get(string k) => Args != null && Args.TryGetValue(k, out var v) ? v : null;
        public static string Str(string k) => Get(k) is { } v ? Convert.ToString(v, CultureInfo.InvariantCulture) : null;
        public static bool? Bool(string k) => Get(k) switch { bool b => b, string s when bool.TryParse(s, out var b2) => b2, int i => i != 0, _ => null };
        public static double? Num(string k) => ToNum(Get(k));
        public static double? ToNum(object v) => v switch { int i => i, long l => l, double d => d, decimal m => (double)m, float f => f, string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d2) => d2, _ => null };

        /// <summary>引数 1 つの説明。</summary>
        public static Dictionary<string, object> Field(string name, string type, bool required, object def = null, IEnumerable<string> choices = null)
        {
            var d = new Dictionary<string, object> { ["name"] = name, ["type"] = type, ["required"] = required }; if (def != null && !(def is string s && s == "")) d["default"] = def; if (choices != null) d["choices"] = choices.ToArray(); return d;
        }
        public static AiError Missing(params Dictionary<string, object>[] need) => new("missing_args", L.T("missing_value") + string.Join(L.T("s_3"), need.Select(n => n["name"])), need);

        /// <summary>一覧から選ぶ。完全一致 → 「…」や空白・大文字小文字を無視した一致 → 前方一致 → 番号の順で探す。</summary>
        public static int Choose(string v, IList<string> names)
        {
            if (v == null) return -1; var alts = names.Select(Variants).ToList();
            for (int i = 0; i < names.Count; i++) if (alts[i].Contains(v)) return i;
            string n(string s) => MainWindow.Norm((s ?? "").Replace("…", "").Replace("...", "")); string q = n(v);
            for (int i = 0; i < names.Count; i++) if (alts[i].Any(a => n(a) == q)) return i;
            // 「親/子」の子だけで指定してもよい
            var tail = Enumerable.Range(0, names.Count).Where(i => alts[i].Any(a => a.Contains('/') && n(a.Substring(a.LastIndexOf('/') + 1)) == q)).ToList(); if (tail.Count == 1) return tail[0];
            var pre = Enumerable.Range(0, names.Count).Where(i => q.Length > 0 && alts[i].Any(a => n(a).StartsWith(q))).ToList(); if (pre.Count == 1) return pre[0];
            return int.TryParse(v, out int k) && k >= 0 && k < names.Count ? k : -1;
        }
        /// <summary>項目名をすべての言語にしたもの（「親/子」は区切りごとに置き換える）。</summary>
        public static List<string> Variants(string name)
        {
            name ??= ""; var l = new List<string> { name }; var seg = name.Split('/');
            foreach (var (code, _) in L.Langs) l.Add(string.Join("/", seg.Select(x => L.To(code, x))));
            return l.Distinct().ToList();
        }

        /// <summary>メニューの項目を「親/子」の名前で平らにする（押せる項目だけ）。</summary>
        public static List<(string Name, Action Act)> MenuChoices(IEnumerable<object> items, string pre = "")
        {
            var l = new List<(string, Action)>();
            foreach (var o in items)
            {
                if (o is not MenuItem m || !m.IsEnabled) continue; string h = (Convert.ToString(m.Header) ?? "").Replace("__", "_");
                if (m.Items.Count > 0) { l.AddRange(MenuChoices(m.Items.Cast<object>(), pre + h + "/")); continue; }
                var mm = m; l.Add((pre + h, () => mm.RaiseEvent(new System.Windows.RoutedEventArgs(MenuItem.ClickEvent, mm))));
            }
            return l;
        }

        public static string ToJson(object o) => Json.Serialize(o);
        public static Dictionary<string, object> Obj(object o) => o as Dictionary<string, object> ?? new();
    }
}
