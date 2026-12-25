using System.Text;

namespace Karubun.Core
{
    public sealed record Cond
    {
        public CharFmt C { get; init; }
        public ParaFmt P { get; init; }
        public string Shade { get; init; }
        public Borders B { get; init; }
    }

    public sealed record Style
    {
        public string Id { get; init; }
        public string Name { get; init; }
        public string Type { get; init; } = "paragraph"; // paragraph character table
        public string BasedOn { get; init; }
        public string Next { get; init; }
        public CharFmt C { get; init; } = CharFmt.Empty;
        public ParaFmt P { get; init; } = ParaFmt.Empty;
        public bool Quick { get; init; }
        public bool Custom { get; init; }
        public Dictionary<string, Cond> Conds { get; init; } // 表スタイル: wholeTable firstRow lastRow firstCol lastCol band1Horz band2Horz band1Vert
    }

    public sealed class StyleSheet
    {
        public CharFmt DefC { get; private set; }
        public ParaFmt DefP { get; private set; }
        public Dictionary<string, Style> Items { get; private set; }
        private readonly Dictionary<string, (CharFmt, ParaFmt)> _cache = new();

        public StyleSheet(IEnumerable<Style> items, CharFmt c, ParaFmt p) { Items = new Dictionary<string, Style>(); foreach (var s in items) Items[s.Id] = s; DefC = c; DefP = p; }
        public StyleSheet Fresh() => new(Items.Values, DefC, DefP);
        public StyleSheet With(Style s) { var n = new StyleSheet(Items.Values.Where(x => x.Id != s.Id).Append(s), DefC, DefP); return n; }
        public StyleSheet Without(string id) => new(Items.Values.Where(x => x.Id != id), DefC, DefP);
        public StyleSheet WithDefaults(CharFmt c, ParaFmt p) => new(Items.Values, c, p);

        public Style this[string id] => id != null && Items.TryGetValue(id, out var s) ? s : null;
        public Style ByName(string name) => Items.Values.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
        public const string Normal = "a";
        public string DefaultPara => Items.ContainsKey(Normal) ? Normal : Items.ContainsKey("Normal") ? "Normal" : Items.Values.FirstOrDefault(s => s.Type == "paragraph")?.Id;

        /// <summary>段落スタイルを継承込みで解決する。</summary>
        public (CharFmt C, ParaFmt P) Resolve(string id)
        {
            id ??= DefaultPara ?? "";
            if (_cache.TryGetValue(id, out var r)) return r;
            var c = DefC; var p = DefP;
            foreach (var s in ChainOf(id)) { c = c.Over(s.C); p = p.Over(s.P); }
            return _cache[id] = (c, p);
        }
        public CharFmt ResolveChar(string id)
        {
            if (id == null) return CharFmt.Empty;
            if (_cache.TryGetValue("c:" + id, out var r)) return r.Item1;
            var c = CharFmt.Empty;
            foreach (var s in ChainOf(id)) c = c.Over(s.C);
            _cache["c:" + id] = (c, null);
            return c;
        }
        public List<Style> ChainOf(string id)
        {
            var l = new List<Style>();
            for (var s = this[id]; s != null && l.Count < 20 && !l.Contains(s); s = this[s.BasedOn]) l.Insert(0, s);
            return l;
        }
        public Dictionary<string, Cond> TableConds(string id)
        {
            var d = new Dictionary<string, Cond>();
            foreach (var s in ChainOf(id ?? ""))
                if (s.Conds != null) foreach (var kv in s.Conds)
                    d[kv.Key] = d.TryGetValue(kv.Key, out var o) ? new Cond { C = (o.C ?? CharFmt.Empty).Over(kv.Value.C), P = (o.P ?? ParaFmt.Empty).Over(kv.Value.P), Shade = kv.Value.Shade ?? o.Shade, B = (o.B ?? new Borders()).Over(kv.Value.B) } : kv.Value;
            return d;
        }
        public string HeadingId(int level) => Items.Values.FirstOrDefault(s => s.Type == "paragraph" && string.Equals(s.Name, "heading " + level, StringComparison.OrdinalIgnoreCase))?.Id;

        public int Outline(Paragraph p) { var o = p.F.Outline ?? Resolve(p.F.Style).P.Outline ?? 9; return o; }

        /// <summary>表示名（英語の組み込み名を日本語にする）。</summary>
        public static string Display(Style s)
        {
            string n = s.Name ?? s.Id;
            if (n.StartsWith("heading ", StringComparison.OrdinalIgnoreCase)) return L.T("heading_4") + n.Substring(8);
            if (n.StartsWith("toc ", StringComparison.OrdinalIgnoreCase)) return L.T("toc") + n.Substring(4);
            return n.ToLowerInvariant() switch
            {
                "normal" => L.T("normal"),
                "title" => L.T("title_3"),
                "subtitle" => L.T("subtitle_2"),
                "strong" => L.T("strong"),
                "emphasis" => L.T("emphasis"),
                "quote" => L.T("quote"),
                "intense quote" => L.T("intense_quote"),
                "intense emphasis" => L.T("intense_emphasis"),
                "subtle emphasis" => L.T("subtle_emphasis"),
                "no spacing" => L.T("no_spacing"),
                "list paragraph" => L.T("list_paragraph"),
                "caption" => L.T("caption"),
                "header" => L.T("header"),
                "footer" => L.T("footer"),
                "footnote text" => L.T("footnote_text"),
                "footnote reference" => L.T("footnote_reference"),
                "endnote text" => L.T("endnote_text"),
                "endnote reference" => L.T("endnote_reference"),
                "hyperlink" => L.T("hyperlink"),
                "toc heading" => L.T("toc_heading"),
                "book title" => L.T("book_title"),
                "intense reference" => L.T("intense_reference"),
                "subtle reference" => L.T("references_2"),
                "table grid" => L.T("table_grid"),
                "index 1" => L.T("index_1"),
                "bibliography" => L.T("bibliography_2"),
                "table of figures" => L.T("table_of_figures"),
                "normal table" => L.T("normal_table"),
                _ => n
            };
        }

        public static StyleSheet CreateDefault()
        {
            var l = new List<Style>();
            void P(string id, string name, string based, string next, CharFmt c, ParaFmt p, bool q = false) => l.Add(new Style { Id = id, Name = name, BasedOn = based, Next = next, C = c ?? CharFmt.Empty, P = p ?? ParaFmt.Empty, Quick = q });
            void C(string id, string name, CharFmt c, bool q = false) => l.Add(new Style { Id = id, Name = name, Type = "character", C = c, Quick = q });
            const string H = "+majorL", HE = "+majorE", N = Normal;
            P(N, "Normal", null, null, null, null, true);
            P("NoSpacing", "No Spacing", N, null, null, new ParaFmt { Before = 0, After = 0, Line = 1, LineRule = "auto" }, true);
            double[] hs = { 16, 14, 12, 11, 10.5, 10.5, 10.5, 10.5, 10.5 };
            for (int i = 1; i <= 9; i++)
                P("Heading" + i, "heading " + i, N, N, new CharFmt { Font = H, FontEA = HE, Size = hs[i - 1], Bold = i is 4 or 6 ? true : null, Color = i <= 3 ? "accent1:-25" : "text1:35" },
                    new ParaFmt { KeepNext = true, KeepLines = true, Before = i == 1 ? 14 : i <= 3 ? 8 : 4, After = i <= 2 ? 4 : 2, Outline = i - 1 }, i <= 4);
            P("Title", "Title", N, N, new CharFmt { Font = H, FontEA = HE, Size = 28, Spacing = -0.5 }, new ParaFmt { Align = "center", Before = 4, After = 6, Contextual = true }, true);
            P("Subtitle", "Subtitle", N, N, new CharFmt { Font = H, FontEA = HE, Size = 14, Color = "text1:35", Spacing = 0.75 }, new ParaFmt { Align = "center", After = 8 }, true);
            C("Strong", "Strong", new CharFmt { Bold = true }, true);
            C("Emphasis", "Emphasis", new CharFmt { Italic = true }, true);
            C("SubtleEmphasis", "Subtle Emphasis", new CharFmt { Italic = true, Color = "text1:25" }, true);
            C("IntenseEmphasis", "Intense Emphasis", new CharFmt { Italic = true, Color = "accent1:-25" }, true);
            P("Quote", "Quote", N, N, new CharFmt { Italic = true, Color = "text1:25" }, new ParaFmt { Align = "center", Before = 8, After = 8 }, true);
            P("IntenseQuote", "Intense Quote", N, N, new CharFmt { Italic = true, Color = "accent1:-25" },
                new ParaFmt { Align = "center", Before = 18, After = 18, IndL = 43.2, IndR = 43.2, Borders = new Borders { Top = new Border("single", 0.5, "accent1:-25", 10), Bottom = new Border("single", 0.5, "accent1:-25", 10) } }, true);
            C("SubtleReference", "Subtle Reference", new CharFmt { SmallCaps = true, Color = "text1:35" }, true);
            C("IntenseReference", "Intense Reference", new CharFmt { SmallCaps = true, Bold = true, Color = "accent1:-25", Spacing = 0.25 }, true);
            C("BookTitle", "Book Title", new CharFmt { Bold = true, Italic = true, Spacing = 0.25 }, true);
            P("ListParagraph", "List Paragraph", N, null, null, new ParaFmt { IndL = 42, Contextual = true }, true);
            P("Caption", "caption", N, N, new CharFmt { Bold = true, Size = 10.5 }, null, true);
            P("Header", "header", N, null, null, new ParaFmt { Tabs = new[] { new TabStop(212.6, "center"), new TabStop(425.2, "right") } });
            P("Footer", "footer", N, null, null, new ParaFmt { Tabs = new[] { new TabStop(212.6, "center"), new TabStop(425.2, "right") } });
            P("FootnoteText", "footnote text", N, null, new CharFmt { Size = 9 }, new ParaFmt { Align = "left" });
            C("FootnoteReference", "footnote reference", new CharFmt { VAlign = "superscript" });
            P("EndnoteText", "endnote text", N, null, new CharFmt { Size = 9 }, new ParaFmt { Align = "left" });
            C("EndnoteReference", "endnote reference", new CharFmt { VAlign = "superscript" });
            C("Hyperlink", "Hyperlink", new CharFmt { Color = "hlink", Underline = "single" });
            P("TOCHeading", "TOC Heading", "Heading1", N, null, new ParaFmt { Outline = 9, Before = 12 });
            for (int i = 1; i <= 9; i++) P("TOC" + i, "toc " + i, N, N, null, new ParaFmt { IndL = (i - 1) * 10.5 });
            P("TableofFigures", "table of figures", N, N, null, null);
            P("Index1", "index 1", N, N, null, new ParaFmt { IndL = 10.5, First = -10.5 });
            P("Bibliography", "Bibliography", N, N, null, new ParaFmt { IndL = 21, First = -21 });
            l.Add(new Style { Id = "TableNormal", Name = "Normal Table", Type = "table", Conds = new() });
            var g = Border.Single;
            l.Add(new Style { Id = "TableGrid", Name = "Table Grid", Type = "table", BasedOn = "TableNormal", Conds = new() { ["wholeTable"] = new Cond { B = Borders.All(g) } } });
            l.AddRange(TableStyles());
            return new StyleSheet(l, new CharFmt { Font = "+minorL", FontEA = "+minorE", Size = 10.5, Lang = "ja-JP" },
                new ParaFmt { Align = "both", Before = 0, After = 0, Line = 1, LineRule = "auto", Widow = true });
        }

        public static IEnumerable<Style> TableStyles()
        {
            var bold = new CharFmt { Bold = true };
            for (int i = 0; i <= 6; i++)
            {
                string a = i == 0 ? "dk1" : "accent" + i, nm = i == 0 ? "" : " Accent " + i, id = i == 0 ? "" : "-Accent" + i;
                string lt = i == 0 ? "lt1:-5" : a + ":80", md = i == 0 ? "lt1:-25" : a + ":40";
                var thin = new Border("single", 0.5, md); var line = new Border("single", 0.5, a);
                yield return new Style { Id = "GridTable1Light" + id, Name = "Grid Table 1 Light" + nm, Type = "table", BasedOn = "TableNormal", Conds = new() { ["wholeTable"] = new Cond { B = Borders.All(thin) }, ["firstRow"] = new Cond { C = bold, B = new Borders { Bottom = new Border("single", 1.5, md) } }, ["lastRow"] = new Cond { C = bold }, ["firstCol"] = new Cond { C = bold }, ["lastCol"] = new Cond { C = bold } } };
                yield return new Style { Id = "GridTable4" + id, Name = "Grid Table 4" + nm, Type = "table", BasedOn = "TableNormal", Conds = new() { ["wholeTable"] = new Cond { B = Borders.All(thin) }, ["firstRow"] = new Cond { C = new CharFmt { Bold = true, Color = "lt1" }, Shade = a, B = Borders.Box(line) }, ["lastRow"] = new Cond { C = bold, B = new Borders { Top = new Border("double", 0.5, a) } }, ["firstCol"] = new Cond { C = bold }, ["lastCol"] = new Cond { C = bold }, ["band1Horz"] = new Cond { Shade = lt } } };
                yield return new Style { Id = "ListTable3" + id, Name = "List Table 3" + nm, Type = "table", BasedOn = "TableNormal", Conds = new() { ["wholeTable"] = new Cond { B = Borders.Box(line) }, ["firstRow"] = new Cond { C = new CharFmt { Bold = true, Color = "lt1" }, Shade = a }, ["lastRow"] = new Cond { C = bold, B = new Borders { Top = new Border("double", 0.5, a) } }, ["firstCol"] = new Cond { C = bold }, ["lastCol"] = new Cond { C = bold }, ["band1Horz"] = new Cond { B = new Borders { Top = line, Bottom = line } } } };
                yield return new Style { Id = "PlainTable2" + id, Name = i == 0 ? "Plain Table 2" : "Plain Table 2" + nm, Type = "table", BasedOn = "TableNormal", Conds = new() { ["wholeTable"] = new Cond { B = new Borders { Top = thin, Bottom = thin } }, ["firstRow"] = new Cond { C = bold, B = new Borders { Bottom = thin } }, ["lastRow"] = new Cond { C = bold }, ["firstCol"] = new Cond { C = bold }, ["lastCol"] = new Cond { C = bold }, ["band1Horz"] = new Cond { B = new Borders { Top = thin, Bottom = thin } } } };
            }
        }
    }

    public sealed record NumLevel
    {
        public string Fmt { get; init; } = "decimal";
        public string Text { get; init; } = "%1.";
        public int Start { get; init; } = 1;
        public double IndL { get; init; } = 22;
        public double Hang { get; init; } = 22;
        public string Align { get; init; } = "left";
        public string Suffix { get; init; } = "tab"; // tab space nothing
        public CharFmt C { get; init; } = CharFmt.Empty;
        public string PStyle { get; init; }
    }
    public sealed record NumDef(int Id, NumLevel[] Levels, Dictionary<int, int> Restart = null, int Abstract = 0);

    public sealed class Numbering
    {
        public static readonly Numbering Empty = new(new NumDef[0]);
        public readonly NumDef[] Defs;
        private readonly Dictionary<int, NumDef> _map;
        public Numbering(IEnumerable<NumDef> d) { Defs = d.ToArray(); _map = new(); foreach (var x in Defs) _map[x.Id] = x; }
        public NumDef this[int? id] => id is int i && _map.TryGetValue(i, out var d) ? d : null;
        public NumLevel Level(int? id, int lvl) { var d = this[id]; return d == null || d.Levels.Length == 0 ? null : d.Levels[Math.Min(Math.Max(lvl, 0), d.Levels.Length - 1)]; }
        public Numbering Add(NumLevel[] lv, out int id) { id = Defs.Length == 0 ? 1 : Defs.Max(d => d.Id) + 1; return new Numbering(Defs.Append(new NumDef(id, lv, null, id))); }
        public Numbering Continue(int src, int restartAt, out int id)
        {
            var s = this[src]; id = Defs.Max(d => d.Id) + 1;
            return new Numbering(Defs.Append(new NumDef(id, s.Levels, new Dictionary<int, int> { [0] = restartAt }, id)));
        }
        public Numbering Replace(int id, NumLevel[] lv) => new(Defs.Select(d => d.Id == id ? d with { Levels = lv } : d));

        private static readonly CharFmt Sym = new() { Font = "Segoe UI Symbol", FontEA = "Segoe UI Symbol" };
        public static NumLevel[] Bullets(params string[] marks) => Enumerable.Range(0, 9).Select(i => new NumLevel { Fmt = "bullet", Text = marks[i % marks.Length], IndL = 22 * (i + 1), Hang = 22, C = Sym }).ToArray();
        public static NumLevel[] Numbers(string fmt, string pattern)
        {
            string[] alt = { fmt, "lowerLetter", "lowerRoman" };
            return Enumerable.Range(0, 9).Select(i => new NumLevel { Fmt = alt[i % 3], Text = i == 0 ? pattern : i % 3 == 1 ? $"({"%" + (i + 1)})" : $"%{i + 1}.", IndL = 22 * (i + 1), Hang = 22 }).ToArray();
        }
        public static NumLevel[] Outline(string kind) => Enumerable.Range(0, 9).Select(i => kind switch
        {
            "legal" => new NumLevel { Text = string.Join(".", Enumerable.Range(1, i + 1).Select(n => "%" + n)), IndL = 21.25 + 7 * i, Hang = 21.25 + 7 * i },
            "chapter" => i == 0 ? new NumLevel { Text = "第%1章", IndL = 0, Hang = 0, Suffix = "space", PStyle = "Heading1" } : new NumLevel { Text = string.Join(".", Enumerable.Range(1, i + 1).Select(n => "%" + n)), IndL = 0, Hang = 0, Suffix = "space", PStyle = "Heading" + (i + 1) },
            "heading" => new NumLevel { Text = string.Join(".", Enumerable.Range(1, i + 1).Select(n => "%" + n)) + (i == 0 ? "." : ""), IndL = 0, Hang = 0, Suffix = "space", PStyle = "Heading" + (i + 1) },
            _ => new NumLevel { Fmt = new[] { "decimal", "decimalEnclosedCircle", "lowerLetter" }[i % 3], Text = i % 3 == 0 ? $"%{i + 1})" : "%" + (i + 1), IndL = 22 * (i + 1), Hang = 22 }
        }).ToArray();

        /// <summary>ストーリー内の全段落の番号ラベルを計算する。</summary>
        public string[] Labels(Story s, StyleSheet st)
        {
            var flat = s.Flat; var res = new string[flat.Length];
            if (Defs.Length == 0) return res;
            var counters = new Dictionary<int, int[]>();
            for (int i = 0; i < flat.Length; i++)
            {
                var p = flat[i].P;
                var sp = p.F.Num == null ? st.Resolve(p.F.Style).P : p.F;
                int? num = p.F.Num ?? sp.Num;
                if (num is null or 0 || p.MarkF.Hidden == true) continue;
                var d = this[num]; if (d == null) continue;
                int lv = Math.Min(p.F.Lvl ?? sp.Lvl ?? 0, d.Levels.Length - 1);
                int key = d.Restart != null || d.Abstract == 0 ? 100000 + d.Id : d.Abstract;
                if (!counters.TryGetValue(key, out var c)) { c = Enumerable.Repeat(int.MinValue, 9).ToArray(); counters[key] = c; }
                for (int k = 0; k < lv; k++) if (c[k] == int.MinValue) c[k] = StartOf(d, k);
                c[lv] = c[lv] == int.MinValue ? StartOf(d, lv) : c[lv] + 1;
                for (int k = lv + 1; k < 9; k++) c[k] = int.MinValue;
                res[i] = Format(d, lv, c);
            }
            return res;
        }
        private static int StartOf(NumDef d, int l) => d.Restart != null && d.Restart.TryGetValue(l, out int v) ? v : l < d.Levels.Length ? d.Levels[l].Start : 1;
        private static string Format(NumDef d, int lv, int[] c)
        {
            var L = d.Levels[lv];
            if (L.Fmt == "bullet") return L.Text;
            if (L.Fmt == "none") return "";
            var sb = new StringBuilder();
            for (int i = 0; i < L.Text.Length; i++)
            {
                if (L.Text[i] == '%' && i + 1 < L.Text.Length && L.Text[i + 1] >= '1' && L.Text[i + 1] <= '9') { int k = L.Text[++i] - '1'; if (k < d.Levels.Length) sb.Append(Fmt(c[k] == int.MinValue ? 1 : c[k], d.Levels[k].Fmt)); }
                else sb.Append(L.Text[i]);
            }
            return sb.ToString();
        }

        public static string Fmt(int n, string f)
        {
            switch (f)
            {
                case "lowerLetter": return Letters(n).ToLowerInvariant();
                case "upperLetter": return Letters(n);
                case "lowerRoman": return Roman(n).ToLowerInvariant();
                case "upperRoman": return Roman(n);
                case "decimalZero": return n.ToString("00");
                case "decimalFullWidth": return string.Concat(n.ToString().Select(ch => (char)(ch - '0' + '０')));
                case "decimalEnclosedCircle": return n == 0 ? "⓪" : n is >= 1 and <= 20 ? ((char)(0x2460 + n - 1)).ToString() : n is >= 21 and <= 35 ? ((char)(0x3251 + n - 21)).ToString() : n is >= 36 and <= 50 ? ((char)(0x32B1 + n - 36)).ToString() : n.ToString();
                case "decimalEnclosedParen": return n is >= 1 and <= 20 ? ((char)(0x2474 + n - 1)).ToString() : $"({n})";
                case "aiueo": case "aiueoFullWidth": return Pick("アイウエオカキクケコサシスセソタチツテトナニヌネノハヒフヘホマミムメモヤユヨラリルレロワヲン", n);
                case "iroha": case "irohaFullWidth": return Pick("イロハニホヘトチリヌルヲワカヨタレソツネナラムウヰノオクヤマケフコエテアサキユメミシヱヒモセスン", n);
                case "japaneseCounting": case "ideographDigital": case "japaneseDigitalTenThousand": case "chineseCounting": return Kanji(n);
                case "ordinal": return n + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });
                case "numberInDash": return $"- {n} -";
                case "chicago": return new string("*†‡§"[(n - 1) % 4], (n - 1) / 4 + 1);
                case "none": return "";
                default: return n.ToString();
            }
        }
        private static string Pick(string s, int n) => n < 1 ? n.ToString() : s[(n - 1) % s.Length].ToString();
        private static string Letters(int n) { if (n < 1) return n.ToString(); return new string((char)('A' + (n - 1) % 26), (n - 1) / 26 + 1); }
        private static string Roman(int n)
        {
            if (n < 1 || n > 3999) return n.ToString();
            int[] v = { 1000, 900, 500, 400, 100, 90, 50, 40, 10, 9, 5, 4, 1 }; string[] s = { "M", "CM", "D", "CD", "C", "XC", "L", "XL", "X", "IX", "V", "IV", "I" };
            var sb = new StringBuilder(); for (int i = 0; i < v.Length; i++) while (n >= v[i]) { sb.Append(s[i]); n -= v[i]; }
            return sb.ToString();
        }
        public static string Kanji(int n)
        {
            if (n == 0) return "〇"; if (n < 0 || n > 9999) return n.ToString();
            const string d = "〇一二三四五六七八九"; string[] u = { "千", "百", "十", "" }; int[] m = { 1000, 100, 10, 1 };
            var sb = new StringBuilder(); for (int i = 0; i < 4; i++) { int q = n / m[i] % 10; if (q > 0) { if (q > 1 || i == 3) sb.Append(d[q]); sb.Append(u[i]); } }
            return sb.ToString();
        }
    }
}
