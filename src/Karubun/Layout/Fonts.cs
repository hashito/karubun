using System.IO;
using System.Windows;
using System.Windows.Media;

namespace Karubun.Layout
{
    /// <summary>1 書体のメトリクスとグリフ対応。幅は em 単位。</summary>
    public sealed class FontFace
    {
        public readonly GlyphTypeface GT;
        public readonly double Asc, Desc;      // 行の高さに使う上下（行間込み）
        public readonly bool SimItalic;
        private readonly ushort[][] _pages = new ushort[256][];
        private readonly Dictionary<int, ushort> _ext = new();
        private readonly Dictionary<ushort, float> _adv = new();
        private Dictionary<ushort, ushort> _vert;
        private readonly IDictionary<int, ushort> _map;

        public FontFace(GlyphTypeface gt)
        {
            GT = gt; _map = gt.CharacterToGlyphMap;
            // Word は日本語フォントの行を 3 割高く取る（上下に半分ずつ）。欧文フォントは行間の指定を足す
            double ex = Glyph(0x3042) != 0 ? gt.Height * 0.15 : Math.Max(0, LineGap(gt)) / 2; Asc = gt.Baseline + ex; Desc = Math.Max(0.1, gt.Height - gt.Baseline) + ex;
        }
        private static double LineGap(GlyphTypeface gt)
        {
            foreach (var n in gt.FamilyNames.Values) return new FontFamily(n).LineSpacing is var ls && ls > gt.Height && ls < gt.Height * 1.6 ? ls - gt.Height : 0; return 0;
        }
        public ushort Glyph(int cp)
        {
            if (cp > 0xFFFF) { if (!_ext.TryGetValue(cp, out var e)) { _map.TryGetValue(cp, out e); _ext[cp] = e; } return e; }
            var pg = _pages[cp >> 8];
            if (pg == null) { pg = new ushort[256]; int b = cp & 0xFF00; for (int i = 0; i < 256; i++) if (_map.TryGetValue(b + i, out var g)) pg[i] = g; _pages[cp >> 8] = pg; }
            return pg[cp & 255];
        }
        public float Adv(ushort g) { if (_adv.TryGetValue(g, out float a)) return a; a = (float)GT.AdvanceWidths[g]; _adv[g] = a; return a; }
        public ushort Vert(ushort g) { _vert ??= LoadVert(); return _vert.TryGetValue(g, out var v) ? v : g; }

        /// <summary>GSUB の vert / vrt2（単純置換）を読み、縦書き用の字形を得る。</summary>
        private Dictionary<ushort, ushort> LoadVert()
        {
            var res = new Dictionary<ushort, ushort>();
            try
            {
                byte[] d; using (var s = GT.GetFontStream()) using (var ms = new MemoryStream()) { s.CopyTo(ms); d = ms.ToArray(); }
                int U16(int o) => (d[o] << 8) | d[o + 1]; int U32(int o) => (U16(o) << 16) | U16(o + 2);
                int baseOff = 0; if (d[0] == 't' && d[1] == 't' && d[2] == 'c') { int idx = 0; var fr = GT.FontUri.Fragment; if (fr.Length > 1) int.TryParse(fr.Substring(1), out idx); baseOff = U32(12 + 4 * idx); }
                int n = U16(baseOff + 4), gsub = 0; for (int i = 0; i < n; i++) { int r = baseOff + 12 + 16 * i; if (d[r] == 'G' && d[r + 1] == 'S' && d[r + 2] == 'U' && d[r + 3] == 'B') gsub = U32(r + 8); }
                if (gsub == 0) return res;
                int feats = gsub + U16(gsub + 6), looks = gsub + U16(gsub + 8); var ids = new HashSet<int>();
                for (int i = 0; i < U16(feats); i++) { int r = feats + 2 + 6 * i; string tag = "" + (char)d[r] + (char)d[r + 1] + (char)d[r + 2] + (char)d[r + 3]; if (tag != "vert" && tag != "vrt2") continue; int f = feats + U16(r + 4); for (int k = 0; k < U16(f + 2); k++) ids.Add(U16(f + 4 + 2 * k)); }
                foreach (int id in ids)
                {
                    int lk = looks + U16(looks + 2 + 2 * id), type = U16(lk);
                    for (int k = 0; k < U16(lk + 4); k++)
                    {
                        int st = lk + U16(lk + 6 + 2 * k), t = type; if (t == 7) { t = U16(st + 2); st += U32(st + 4); }
                        if (t != 1) continue; int fmt = U16(st), cov = st + U16(st + 2), ci = 0;
                        void put(int g) { res[(ushort)g] = (ushort)(fmt == 1 ? g + (short)U16(st + 4) : U16(st + 6 + 2 * ci)); ci++; }
                        if (U16(cov) == 1) for (int q = 0; q < U16(cov + 2); q++) put(U16(cov + 4 + 2 * q)); else for (int q = 0; q < U16(cov + 2); q++) { int rr = cov + 4 + 6 * q; for (int g = U16(rr); g <= U16(rr + 2); g++) put(g); }
                    }
                }
            }
            catch (Exception e) when (e is IndexOutOfRangeException or IOException or NotSupportedException) { res.Clear(); }
            return res;
        }
    }

    public static class Fonts
    {
        private static readonly Dictionary<string, FontFace> Cache = new();
        private static readonly Dictionary<Uri, Dictionary<string, FontFace>> ByFile = new();
        private static readonly string[] Backup = { "Yu Gothic", "MS Gothic", "Segoe UI Symbol", "Segoe UI Emoji", "Cambria Math", "Malgun Gothic", "Microsoft YaHei", "Segoe UI Historic", "MingLiU-ExtB", "Arial Unicode MS" };
        private static string[] _families;

        public static FontFace Get(string family, bool bold, bool italic)
        {
            family = string.IsNullOrEmpty(family) ? "游明朝" : family; string key = family + (bold ? "|b" : "|") + (italic ? "i" : "");
            if (Cache.TryGetValue(key, out var f)) return f;
            var gt = Load(family, bold, italic) ?? Load("Yu Gothic", bold, italic) ?? Load("MS Gothic", bold, italic) ?? Load("Arial", bold, italic) ?? Load("Segoe UI", bold, italic);
            return Cache[key] = new FontFace(gt);
        }
        private static GlyphTypeface Load(string family, bool bold, bool italic)
        {
            try
            {
                // 「游ゴシック Light」のような太さ込みの名前は、書体名と太さに分ける
                var weight = bold ? FontWeights.Bold : FontWeights.Normal; string fam = family;
                foreach (var (suffix, w) in new[] { (" Light", FontWeights.Light), (" Semilight", FontWeight.FromOpenTypeWeight(350)), (" Demibold", FontWeights.DemiBold), (" Medium", FontWeights.Medium) })
                    if (family.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) { fam = family.Substring(0, family.Length - suffix.Length); if (!bold) weight = w; }
                var tf = new Typeface(new FontFamily(fam), italic ? FontStyles.Italic : FontStyles.Normal, weight, FontStretches.Normal);
                return tf.TryGetGlyphTypeface(out var gt) ? gt : null;
            }
            catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException) { return null; }
        }
        /// <summary>cp を持つ書体。優先書体になければ補助書体から探す。</summary>
        public static FontFace For(FontFace pref, int cp, bool bold, bool italic, out ushort g)
        {
            g = pref.Glyph(cp); if (g != 0 || cp < 32) return pref;
            foreach (var b in Backup) { var f = Get(b, bold, italic); g = f.Glyph(cp); if (g != 0) return f; }
            return pref;
        }
        /// <summary>日本語名を優先したフォント一覧。</summary>
        public static string[] Families
        {
            get
            {
                if (_families != null) return _families; var ja = System.Windows.Markup.XmlLanguage.GetLanguage("ja-jp"); var l = new List<(int, string)>();
                foreach (var f in System.Windows.Media.Fonts.SystemFontFamilies) { bool j = f.FamilyNames.TryGetValue(ja, out var n); l.Add((j ? 0 : 1, j ? n : f.Source)); }
                return _families = l.OrderBy(x => x.Item1).ThenBy(x => x.Item2, StringComparer.CurrentCulture).Select(x => x.Item2).Distinct().ToArray();
            }
        }
    }

    public static class Paint
    {
        private static readonly Dictionary<string, SolidColorBrush> Cache = new();
        public static SolidColorBrush Brush(string hex, double opacity = 1)
        {
            if (string.IsNullOrEmpty(hex) || hex.Length != 6) return null; string k = opacity >= 1 ? hex : hex + opacity.ToString("0.00");
            if (Cache.TryGetValue(k, out var b)) return b; int v; try { v = Convert.ToInt32(hex, 16); } catch (FormatException) { v = 0; }
            b = new SolidColorBrush(Color.FromArgb((byte)(255 * Math.Max(0, Math.Min(1, opacity))), (byte)(v >> 16), (byte)(v >> 8), (byte)v)); b.Freeze(); return Cache[k] = b;
        }
        public static Pen Pen(string hex, double w, string dash = null)
        {
            var p = new Pen(Brush(hex ?? "000000"), w);
            p.DashStyle = dash switch { "dotted" or "sysDot" or "dot" => new DashStyle(new double[] { 1, 1.5 }, 0), "dashed" or "dash" or "sysDash" or "dashSmallGap" => new DashStyle(new double[] { 4, 2.5 }, 0), "lgDash" or "dashLong" => new DashStyle(new double[] { 8, 3 }, 0), "dotDash" or "dashDot" => new DashStyle(new double[] { 4, 2, 1, 2 }, 0), "dotDotDash" or "lgDashDotDot" => new DashStyle(new double[] { 4, 2, 1, 2, 1, 2 }, 0), _ => DashStyles.Solid };
            p.DashCap = PenLineCap.Flat; p.Freeze(); return p;
        }
    }
}
