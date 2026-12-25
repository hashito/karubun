using System.Globalization;
using System.IO;
using System.Text;

namespace Karubun
{
    /// <summary>
    /// 画面の文言（多言語）。文言は i18n/&lt;言語&gt;.txt（key=文言）に 1 か所でまとめ、exe に埋め込む。英語が既定、日本語は ja。
    /// 言語を足すときは i18n/&lt;言語&gt;.txt を足して Langs に名前を足す（キーは en.txt とそろえる）。
    /// </summary>
    public static class L
    {
        /// <summary>選べる言語（コード, その言語での名前）。</summary>
        public static readonly (string Code, string Name)[] Langs = { ("ja", "日本語"), ("en", "English") };
        private static readonly Dictionary<string, Dictionary<string, string>> Tables = new();
        private static Dictionary<string, string> _cur; private static Dictionary<string, string> _rev;
        public static string Lang { get; private set; } = "";

        /// <summary>設定の値（"ja" / "en" / "auto" か空）から言語を決める。auto は Windows の表示言語（日本語なら日本語、それ以外は英語）。</summary>
        public static string Resolve(string setting) => Langs.Any(l => l.Code == setting) ? setting : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ja" ? "ja" : "en";
        public static void Init(string setting) { Lang = Resolve(setting); _cur = Table(Lang); }
        public static Dictionary<string, string> Table(string lang)
        {
            if (Tables.TryGetValue(lang, out var t)) return t; t = new Dictionary<string, string>();
            using (var s = typeof(L).Assembly.GetManifestResourceStream("i18n." + lang + ".txt"))
                if (s != null) using (var r = new StreamReader(s, Encoding.UTF8)) { string line; while ((line = r.ReadLine()) != null) { if (line.Length == 0 || line[0] == '#') continue; int i = line.IndexOf('='); if (i > 0) t[line.Substring(0, i)] = Unescape(line.Substring(i + 1)); } }
            Tables[lang] = t; return t;
        }
        private static string Unescape(string s)
        {
            if (s.IndexOf('\\') < 0) return s; var b = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++) { char c = s[i]; if (c == '\\' && i + 1 < s.Length) { char n = s[++i]; b.Append(n switch { 'n' => '\n', 'r' => '\r', 't' => '\t', '0' => '\0', _ => n }); } else b.Append(c); }
            return b.ToString();
        }
        private static Dictionary<string, string> Cur => _cur ??= Table(Lang = Lang == "" ? Resolve("auto") : Lang);

        /// <summary>キーの文言（今の言語。無ければ英語、それも無ければキー）。</summary>
        public static string T(string key) => Cur.TryGetValue(key, out var v) ? v : Table("en").TryGetValue(key, out v) ? v : key;
        /// <summary>キーの文言に値を差し込む（{0}・{1}…）。</summary>
        public static string F(string key, params object[] a) => string.Format(CultureInfo.CurrentCulture, T(key), a);
        /// <summary>指定した言語での文言。</summary>
        public static string In(string lang, string key) => Table(lang).TryGetValue(key, out var v) ? v : T(key);

        /// <summary>文言からキーを探す（どの言語の文言でもよい）。見つからなければ null。</summary>
        public static string KeyOf(string text)
        {
            if (text == null) return null;
            if (_rev == null) { var r = new Dictionary<string, string>(); foreach (var (code, _) in Langs) foreach (var kv in Table(code)) if (!r.ContainsKey(kv.Value)) r[kv.Value] = kv.Key; _rev = r; }
            return _rev.TryGetValue(text, out var k) ? k : null;
        }
        /// <summary>文言をほかの言語にしたもの（やりたいこと検索で両方の言語の名前を探すため）。</summary>
        public static IEnumerable<string> AllLangs(string text) { var k = KeyOf(text); if (k == null) { yield return text; yield break; } foreach (var (code, _) in Langs) yield return In(code, k); }
        /// <summary>文言を別の言語に置き換える（キーが分かるときだけ）。</summary>
        public static string To(string lang, string text) => KeyOf(text) is { } k ? In(lang, k) : text;

        private static readonly Dictionary<(string, string), string> _toText = new();
        /// <summary>
        /// 文言を別の言語に置き換える。To と違い、組み立てた文言（「文字」＋「のパネル」のようなつなぎ合わせや、
        /// 「行間 {0:0.0}」のような差し込み）も分けて置き換える（commands の lang 指定で、今の画面と違う言語の名前を返すため）。
        /// 分けられなければそのまま返す。
        /// </summary>
        public static string ToText(string lang, string text)
        {
            if (string.IsNullOrEmpty(text)) return text; if (KeyOf(text) is { } k) return In(lang, k);
            lock (_toText) if (_toText.TryGetValue((lang, text), out var hit)) return hit;
            string r = Compose(lang, text) ?? text;
            lock (_toText) _toText[(lang, text)] = r; return r;
        }
        private static string Compose(string lang, string text)
        {
            // 2 つの文言のつなぎ合わせ
            for (int i = 1; i < text.Length; i++) if (KeyOf(text.Substring(0, i)) is { } a && KeyOf(text.Substring(i)) is { } b) return In(lang, a) + In(lang, b);
            // 差し込みのある文言（{0}・{0:0.0} など）
            foreach (var (code, _) in Langs)
                foreach (var kv in Table(code))
                {
                    if (kv.Value.IndexOf('{') < 0) continue; var nums = new List<int>();
                    string pat = System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Escape(kv.Value), @"\\\{(\d+)(?::[^}]*)?\}", m => { nums.Add(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)); return "(.+?)"; });
                    if (nums.Count == 0 || System.Text.RegularExpressions.Regex.Replace(kv.Value, @"\{\d+(?::[^}]*)?\}", "").Trim().Length == 0) continue; var mt = System.Text.RegularExpressions.Regex.Match(text, "^" + pat + "$", System.Text.RegularExpressions.RegexOptions.Singleline); if (!mt.Success) continue;
                    var args = new object[nums.Max() + 1]; for (int j = 0; j < args.Length; j++) args[j] = ""; for (int j = 0; j < nums.Count; j++) args[nums[j]] = ToText(lang, mt.Groups[j + 1].Value);
                    string tpl = System.Text.RegularExpressions.Regex.Replace(In(lang, kv.Key), @"\{(\d+):[^}]*\}", "{$1}");
                    try { return string.Format(CultureInfo.InvariantCulture, tpl, args); } catch (FormatException) { continue; }
                }
            return null;
        }

        /// <summary>AI の args の名前にする英語の識別子（項目の見出しから。言語に関係なく同じ）。例: "Font size" → fontSize。</summary>
        public static string ArgId(string label)
        {
            if (string.IsNullOrEmpty(label)) return label; string en = To("en", label.Replace("__", "_"));
            var w = System.Text.RegularExpressions.Regex.Matches(en, "[A-Za-z0-9]+").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Value.ToLowerInvariant()).Take(5).ToList();
            if (w.Count == 0) return label; var s = w[0] + string.Concat(w.Skip(1).Select(x => char.ToUpperInvariant(x[0]) + x.Substring(1))); return char.IsDigit(s[0]) ? "n" + s : s;
        }
    }
}
