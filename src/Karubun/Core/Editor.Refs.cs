using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Karubun.Core
{
    public sealed partial class Editor
    {
        /// <summary>文書をページ割りし、本文段落番号 → ページ番号表記 を返す関数を作る（画面側が設定）。</summary>
        public Func<Doc, Func<int, string>> Paginate = _ => _ => "1";
        public Func<int> PageCount = () => 1;
        public string FilePath = "";
        public Dictionary<string, string> MergeRow;   // 差し込みのプレビュー中のレコード

        // ---- 脚注・文末脚注 ----
        public void InsertNote(bool end)
        {
            if (StoryId != Doc.Main) { Warn(L.T("footnotes_can_only_be_inserted_in")); return; }
            string id = Doc.NewId(end ? "en" : "fn"), rs = end ? "EndnoteReference" : "FootnoteReference", ts = end ? "EndnoteText" : "FootnoteText";
            var note = new Paragraph(new[] { new Run(new NoteNum { End = end }, new CharFmt { Style = rs }), new Run(" ", null) }, new ParaFmt { Style = ts });
            if (HasSel) Select(SelB, SelB);
            InsertObj(new NoteRef { Id = id, End = end }, end ? L.T("endnote") : L.T("footnote"), new CharFmt { Style = rs }, d => d.With(id, new Story(new Block[] { note })));
            if (Doc[id] != null) Enter(id, new Pos(0, 2));
        }
        public static List<(string Id, bool End, int P, int O)> Notes(Doc d)
        {
            var l = new List<(string, bool, int, int)>(); var f = d.Body.Flat;
            for (int i = 0; i < f.Length; i++) if (f[i].P.HasObj) { int o = 0; foreach (var r in f[i].P.Runs) { if (r.Obj is NoteRef n) l.Add((n.Id, n.End, i, o)); o += r.Text.Length; } }
            return l;
        }
        public void ConvertNotes(bool toEnd)
        {
            var d = Doc; foreach (var n in Notes(d).Where(n => n.End != toEnd))
            {
                string nid = d.NewId(toEnd ? "en" : "fn"); string ts = toEnd ? "EndnoteText" : "FootnoteText", rs = toEnd ? "EndnoteReference" : "FootnoteReference";
                var st = new Story(MapRuns(d[n.Id].Blocks, r => r.Obj is NoteNum ? new Run(new NoteNum { End = toEnd }, new CharFmt { Style = rs }) : r)).MapParas(0, int.MaxValue, (p, _) => p.With(p.F with { Style = ts }));
                d = d.With(nid, st).With(n.Id, null); d = d.With(Doc.Main, d.Body.MapParas(n.P, n.P, (p, _) => p.MapRuns(n.O, n.O + 1, r => new Run(new NoteRef { Id = nid, End = toEnd }, r.F with { Style = rs }))));
            }
            Commit(d, Caret, L.T("convert_footnotes"), null, null, Doc.Main);
        }
        public void JumpNote(int dir) { var l = Notes(Doc); var p = StoryId == Doc.Main ? Caret : default; var hit = dir > 0 ? l.Where(n => new Pos(n.P, n.O) > p) : l.Where(n => new Pos(n.P, n.O + 1) < p).Reverse(); foreach (var n in hit) { Enter(Doc.Main, new Pos(n.P, n.O + 1)); return; } }

        // ---- ブックマーク・リンク ----
        public static IEnumerable<(string Name, string Story, Pos A, Pos B)> Marks(Doc d)
        {
            foreach (var kv in d.Stories)
            {
                var f = kv.Value.Flat; var open = new Dictionary<string, (Pos, Pos)>(); var order = new List<string>();
                for (int i = 0; i < f.Length; i++)
                {
                    foreach (var m in Split(f[i].P.F.Marks)) yield return (m, kv.Key, new Pos(i, 0), new Pos(i, f[i].P.Len));
                    int o = 0; foreach (var r in f[i].P.Runs) { foreach (var m in Split(r.F.Bookmarks)) { var s = new Pos(i, o); var e = new Pos(i, o + r.Text.Length); if (open.TryGetValue(m, out var x)) open[m] = (x.Item1, e); else { open[m] = (s, e); order.Add(m); } } o += r.Text.Length; }
                }
                foreach (var m in order) yield return (m, kv.Key, open[m].Item1, open[m].Item2);
            }
        }
        public static string[] Split(string s) => string.IsNullOrEmpty(s) ? new string[0] : s.Split(',');
        public static string AddId(string s, string id) => Split(s).Contains(id) ? s : string.IsNullOrEmpty(s) ? id : s + "," + id;
        public static string DelId(string s, string id) { var r = string.Join(",", Split(s).Where(x => x != id)); return r == "" ? null : r; }
        private static Doc DropMark(Doc d, string name) { foreach (var k in d.Stories.Keys.ToList()) d = d.With(k, d[k].MapParas(0, int.MaxValue, (p, _) => { if (Split(p.F.Marks).Contains(name)) p = p.With(p.F with { Marks = DelId(p.F.Marks, name) }); return p.Runs.Any(r => Split(r.F.Bookmarks).Contains(name)) ? p.MapRuns(0, p.Len, r => r.With(r.F with { Bookmarks = DelId(r.F.Bookmarks, name) })) : p; })); return d; }
        public void AddBookmark(string name)
        {
            var d = DropMark(Doc, name); var s = d[StoryId];
            if (HasSel) s = MapSel(s, r => r.With(r.F with { Bookmarks = AddId(r.F.Bookmarks, name) }), false); else s = s.MapParas(Caret.P, Caret.P, (p, _) => p.With(p.F with { Marks = AddId(p.F.Marks, name) }));
            Commit(d.With(StoryId, s), Caret, L.T("bookmark"), null, Anchor);
        }
        public void DelBookmark(string name) => Commit(DropMark(Doc, name), Caret, L.T("delete_bookmark"), null, Anchor);
        public bool GoMark(string name) { foreach (var m in Marks(Doc)) if (m.Name == name) { if (StoryId != m.Story) Enter(m.Story, m.A); Select(m.A, name.StartsWith("_") ? m.A : m.B); return true; } return false; }
        public void SetLink(string url, string text)
        {
            if (!HasSel || (text != null && text != SelText)) { if (string.IsNullOrEmpty(text)) text = url; var f = TypingFmt() with { Link = url, Style = "Hyperlink" }; Pending = f; var keep = f; var (d, p) = Deleted(); var st = d[StoryId]; Commit(d.With(StoryId, st.SetPara(p.P, st[p.P].Splice(p.O, p.O, new[] { new Run(text, keep) }))), new Pos(p.P, p.O + text.Length), L.T("hyperlink")); return; }
            Commit(Doc.With(StoryId, MapSel(Story, r => r.With(r.F with { Link = url, Style = "Hyperlink" }), false)), Caret, L.T("hyperlink"), null, Anchor);
        }
        public void RemoveLink()
        {
            var p = Para; string l = LinkAt(Caret); if (l == null && !HasSel) return;
            Run f(Run r) => r.F.Link == null ? r : r.With(r.F with { Link = null, Style = r.F.Style == "Hyperlink" ? null : r.F.Style });
            Commit(Doc.With(StoryId, HasSel ? MapSel(Story, f, false) : Story.SetPara(Caret.P, p.MapRuns(0, p.Len, r => r.F.Link == l ? f(r) : r))), Caret, L.T("delete_hyperlink"), null, Anchor);
        }
        public string LinkAt(Pos c) { var p = Story[c.P]; return p.RunAt(c.O, out _)?.F.Link ?? (c.O > 0 ? p.RunAt(c.O - 1, out _)?.F.Link : null); }

        // ---- フィールド ----
        public static string Date(DateTime d, string fmt)
        {
            if (string.IsNullOrEmpty(fmt)) fmt = "yyyy/MM/dd"; var c = new CultureInfo(L.Lang == "ja" || Regex.IsMatch(fmt, "[年月日]|ggg|aaa") ? "ja-JP" : "en-US");
            fmt = fmt.Replace("'", "").Replace("am/pm", "tt").Replace("AM/PM", "tt").Replace("aaaa", "dddd").Replace("aaa", "ddd");
            if (Regex.IsMatch(fmt, "ggg|e")) { c.DateTimeFormat.Calendar = new JapaneseCalendar(); fmt = fmt.Replace("ggg", "gg").Replace("ee", "yy").Replace("e", "y"); if (d.Year < 1868) return d.ToShortDateString(); if (fmt.Length == 1) fmt = "%" + fmt; }
            try { return d.ToString(fmt.Length == 1 ? "%" + fmt : fmt, c); } catch (FormatException) { return d.ToString("yyyy/MM/dd"); }
        }
        internal static List<string> Tokens(string code) => Regex.Matches(code ?? "", "\"([^\"]*)\"|(\\\\\\S+)|(\\S+)").Cast<Match>().Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Value).ToList();
        private static string Switch(List<string> t, string sw) { int i = t.IndexOf(sw); return i >= 0 && i + 1 < t.Count ? t[i + 1] : null; }

        private sealed class FieldCtx { public Doc D; public Dictionary<string, int> Seq = new(); public Func<int, string> Page; public Dictionary<string, (string S, Pos A, Pos B)> Marks; public string[] Labels; }
        private string EvalField(FieldObj fo, FieldCtx x, string story, int para, CellRef cell)
        {
            var t = Tokens(fo.Code.Trim()); if (t.Count == 0) return fo.Result; var d = x.D; var s = d.Set; string a1 = t.Count > 1 ? t[1] : "";
            if (t[0].StartsWith("=")) return cell == null ? fo.Result : Eval(fo.Code.Trim(), cell);
            switch (t[0].ToUpperInvariant())
            {
                case "DATE": case "TIME": return Date(DateTime.Now, Switch(t, "\\@") ?? (t[0].ToUpperInvariant() == "TIME" ? "H:mm" : "yyyy/MM/dd"));
                case "CREATEDATE": return Date(s.Created, Switch(t, "\\@"));
                case "SAVEDATE": return Date(s.Modified, Switch(t, "\\@"));
                case "PRINTDATE": return Date(DateTime.Now, Switch(t, "\\@"));
                case "AUTHOR": return s.Author;
                case "TITLE": return s.Title;
                case "SUBJECT": return s.Subject;
                case "KEYWORDS": return s.Keywords;
                case "COMMENTS": return s.Notes;
                case "LASTSAVEDBY": return s.LastBy;
                case "USERNAME": return Author;
                case "REVNUM": return s.Revision.ToString();
                case "DOCPROPERTY": return a1.ToLowerInvariant() switch { "title" => s.Title, "author" => s.Author, "subject" => s.Subject, "company" => s.Company, "category" => s.Category, "keywords" => s.Keywords, _ => fo.Result };
                case "FILENAME": return string.IsNullOrEmpty(FilePath) ? L.T("document1") : t.Contains("\\p") ? FilePath : System.IO.Path.GetFileName(FilePath);
                case "NUMWORDS": return Count(d).Words.ToString();
                case "NUMCHARS": return Count(d).Chars.ToString();
                case "NUMPAGES": return PageCount().ToString();
                case "SEQ": { x.Seq.TryGetValue(a1, out int n); n = Switch(t, "\\r") is { } r && int.TryParse(r, out int rv) ? rv : t.Contains("\\c") ? Math.Max(1, n) : n + 1; x.Seq[a1] = n; return Numbering.Fmt(n, FmtSwitch(t)); }
                case "REF":
                    { if (!x.Marks.TryGetValue(a1, out var m)) return L.T("error_reference_source_not_found"); if (t.Contains("\\r") || t.Contains("\\n") || t.Contains("\\w")) return m.S == Doc.Main && x.Labels[m.A.P] is { } lb ? lb.TrimEnd('.') : "0"; if (t.Contains("\\p")) return m.S == story && m.A.P > para ? L.T("below") : L.T("above"); return d[m.S].Text(m.A, m.B); }
                case "PAGEREF": return x.Marks.TryGetValue(a1, out var pm) && pm.S == Doc.Main ? x.Page(pm.A.P) : L.T("error_bookmark_not_defined");
                case "STYLEREF": { var st = d.Styles.ByName(a1) ?? d.Styles.Items.Values.FirstOrDefault(q => StyleSheet.Display(q) == a1); if (st == null) return fo.Result; int lim = story == Doc.Main ? para : 0; var f = d.Body.Flat; for (int i = Math.Min(lim, f.Length - 1); i >= 0; i--) if (f[i].P.F.Style == st.Id) return f[i].P.PlainText; return f.FirstOrDefault(q => q.P.F.Style == st.Id).P?.PlainText ?? ""; }
                case "MERGEFIELD": return MergeRow != null ? (MergeRow.TryGetValue(a1, out var v) ? v : "") : "«" + a1 + "»";
                case "IF": { var q = Regex.Match(fo.Code, "IF\\s+(\"[^\"]*\"|\\S+)\\s*(<>|<=|>=|=|<|>)\\s*(\"[^\"]*\"|\\S+)\\s+\"([^\"]*)\"(?:\\s+\"([^\"]*)\")?", RegexOptions.IgnoreCase); if (!q.Success) return fo.Result; string l = val(q.Groups[1].Value), r = val(q.Groups[3].Value); int c = double.TryParse(l, out double ld) && double.TryParse(r, out double rd) ? ld.CompareTo(rd) : string.Compare(l, r, StringComparison.CurrentCultureIgnoreCase); bool ok = q.Groups[2].Value switch { "=" => c == 0, "<>" => c != 0, "<" => c < 0, ">" => c > 0, "<=" => c <= 0, _ => c >= 0 }; return MergeRow == null && q.Groups[1].Value.Contains("MERGEFIELD") ? fo.Result : ok ? q.Groups[4].Value : q.Groups[5].Value; }
                case "QUOTE": return a1;
                case "CITATION": return Cite(d, t.Where((q, i) => i > 0 && !q.StartsWith("\\") && (i == 1 || t[i - 1] == "\\m")).ToArray());
                case "SECTION": return (d.SectOfBlock(d.Body.TopBlock(Math.Min(para, d.Body.Count - 1))) + 1).ToString();
                case "ADDRESSBLOCK": return MergeRow == null ? L.T("address_block") : string.Join("\n", new[] { L.T("postal_code"), L.T("address"), L.T("company_name"), L.T("name") }.Select(k => MergeRow.TryGetValue(k, out var q) ? q : "").Where(q => q != ""));
                case "GREETINGLINE": return MergeRow == null ? L.T("greeting_line") : (MergeRow.TryGetValue(L.T("name"), out var nm) ? nm + " 様" : L.T("to_whom_it_may_concern"));
                case "MERGEREC": return MergeRow != null && MergeRow.TryGetValue("#", out var rec) ? rec : L.T("record_number");
            }
            return fo.Result;
            string val(string v) { v = v.Trim('"'); if (v.StartsWith("MERGEFIELD:", StringComparison.OrdinalIgnoreCase)) { v = v.Substring(11); return MergeRow != null && MergeRow.TryGetValue(v, out var z) ? z : ""; } return v; }
        }
        private static string FmtSwitch(List<string> t) => (Switch(t, "\\*") ?? "").ToLowerInvariant() switch { "roman" => "lowerRoman", "alphabetic" => "lowerLetter", "dbchar" => "decimalFullWidth", "circlenum" => "decimalEnclosedCircle", _ => Switch(t, "\\*") == "ROMAN" ? "upperRoman" : "decimal" };

        public Doc Refreshed(Doc d, bool regions = true, Func<FieldObj, bool> only = null)
        {
            Func<int, string> page = null;
            var x = new FieldCtx { D = d, Page = p => (page ??= Paginate(x_d()))(p), Marks = new() }; Doc x_d() => d;
            foreach (var m in Marks(d)) if (!x.Marks.ContainsKey(m.Name)) x.Marks[m.Name] = (m.Story, m.A, m.B);
            x.Labels = d.Nums.Labels(d.Body, d.Styles);
            Story run(string id, Story st) { var fl = st.Flat; return st.MapParas(0, int.MaxValue, (p, i) => { if (!p.HasObj || !p.Runs.Any(r => r.Obj is FieldObj)) return p; bool ch = false; var rs = p.Runs.Select(r => { if (r.Obj is not FieldObj { Locked: false } f || (only != null && !only(f))) return r; var v = EvalField(f, x, id, i, fl[i].Cell); if (v == f.Result) return r; ch = true; return new Run(f with { Result = v }, r.F); }).ToArray(); return ch ? p.With(rs) : p; }); }
            d = d.With(Doc.Main, run(Doc.Main, d.Body)); x.D = d; page = null;
            foreach (var k in d.Stories.Keys.Where(k => k != Doc.Main).ToList()) { var ns = run(k, d[k]); if (!ReferenceEquals(ns, d[k])) d = d.With(k, ns); }
            if (regions) foreach (var r in Regions(d)) d = Regenerate(d, r);
            return d;
        }
        public void UpdateFields() => Commit(Refreshed(Doc), Caret, L.T("update_field"), null, Anchor);
        public void InsertField(string code)
        {
            InsertObj(new FieldObj { Code = code, Result = "" }, L.T("field")); var c = Caret; string k = Tokens(code).FirstOrDefault()?.ToUpperInvariant();
            if (k is not ("PAGE" or "XE" or "TC" or "TA")) { var d = Refreshed(Doc, false, f => f.Code == code || k == "SEQ"); Doc = d; Changed?.Invoke(); SelChanged?.Invoke(); }
        }
        public void UnlinkFields() => Commit(Doc.With(StoryId, MapSel(Story, r => r.Obj is FieldObj f ? new Run(f.Result, r.F) : r, false)), SelA, L.T("unlink"));
        public void LockFields(bool on) => Commit(Doc.With(StoryId, MapSel(Story, r => r.Obj is FieldObj f ? new Run(f with { Locked = on }, r.F) : r, false)), Caret, L.T("lock_field"), null, Anchor);
        public void JumpField(int dir) { var f = Story.Flat; var l = new List<Pos>(); for (int i = 0; i < f.Length; i++) { int o = 0; foreach (var r in f[i].P.Runs) { if (r.Obj is FieldObj) l.Add(new Pos(i, o)); o += r.Text.Length; } } if (l.Count == 0) return; var cur = SelA; var n = dir > 0 ? l.Where(p => p > cur).DefaultIfEmpty(l[0]).First() : l.Where(p => p < cur).DefaultIfEmpty(l[l.Count - 1]).Last(); Select(n, new Pos(n.P, n.O + 1)); }

        // ---- 自動生成範囲（目次・図表目次・索引・文献目録） ----
        private static List<string> Regions(Doc d) => d.Body.Flat.Select(f => f.P.F.Region).Where(r => r != null).Distinct().ToList();
        public void InsertRegion(string code, string heading = null)
        {
            var blocks = new List<Block>(); if (heading != null) blocks.Add(new Paragraph(heading, new ParaFmt { Style = "TOCHeading", Region = code }));
            blocks.Add(new Paragraph("…", new ParaFmt { Region = code }));
            var fr = Ref; if (StoryId != Doc.Main || fr.Cell != null) { Warn(L.T("place_the_cursor_in_a_body")); return; }
            var d = Doc; if (d.Body.Flat.Any(f => f.P.F.Region == code)) { d = Regenerate(d, code); Commit(d, Caret, L.T("update")); return; }
            int at = Caret.O == 0 ? fr.Idx : fr.Idx + 1; d = d.With(Doc.Main, new Story(Story.Splice(d.Body.Blocks, at, 0, blocks)));
            Commit(Regenerate(d, code), new Pos(Caret.P, 0), L.T("auto_generated"));
        }
        public void RemoveRegion(string prefix) => Commit(Doc.With(Doc.Main, new Story(Doc.Body.Blocks.Where(b => !(b is Paragraph p && p.F.Region != null && p.F.Region.StartsWith(prefix))).ToArray())), default, L.T("delete"), null, null, Doc.Main);

        public Doc Regenerate(Doc d, string code)
        {
            var bl = d.Body.Blocks; int s = Array.FindIndex(bl, b => b is Paragraph p && p.F.Region == code); if (s < 0) return d; int e = s; while (e < bl.Length && bl[e] is Paragraph q && q.F.Region == code) e++;
            var head = bl.Skip(s).Take(e - s).Cast<Paragraph>().Where(p => p.F.Style == "TOCHeading").Cast<Block>().ToList();
            var t = Tokens(code); string kind = t[0].ToUpperInvariant(); var sect = d.Sects[d.SectOfBlock(s)]; double w = (sect.W - sect.Left - sect.Right - sect.ColGap * (sect.Cols - 1)) / sect.Cols; if (sect.Vertical) w = sect.H - sect.Top - sect.Bottom;
            Doc put(Doc dd, IEnumerable<Block> items) { var l = head.Concat(items).ToList(); if (l.Count == head.Count) l.Add(new Paragraph(kind == "TOC" ? L.T("no_entries_found_apply_heading_styles") : L.T("no_entries_found"), new ParaFmt { Region = code })); var cur = dd.Body.Blocks; int a = Array.FindIndex(cur, b => b is Paragraph p && p.F.Region == code), z = a; while (z < cur.Length && cur[z] is Paragraph q && q.F.Region == code) z++; return dd.With(Doc.Main, new Story(Story.Splice(cur, a, z - a, l))); }
            if (kind == "BIBLIOGRAPHY") return put(d, Bibliography(d).Select(b => (Block)new Paragraph(b, new ParaFmt { Style = "Bibliography", Region = code })));
            string cat = kind == "TOA" ? Switch(t, "\\c") ?? "1" : null;
            if (kind is "INDEX" or "TOA")
            {
                List<Block> make(Doc dd)
                {
                    var pg = Paginate(dd); var ent = new SortedDictionary<string, List<string>>(StringComparer.Create(new CultureInfo("ja-JP"), false)); var f = dd.Body.Flat;
                    for (int i = 0; i < f.Length; i++) foreach (var r in f[i].P.Runs) if (r.Obj is FieldObj fo && Tokens(fo.Code) is { Count: > 1 } k && k[0].ToUpperInvariant() == (cat == null ? "XE" : "TA") && (cat == null || (Switch(k, "\\c") ?? "1") == cat)) { string en = cat == null ? k[1] : Switch(k, "\\l") ?? Switch(k, "\\s") ?? ""; if (en == "") continue; if (!ent.TryGetValue(en, out var l)) ent[en] = l = new(); string n = Switch(k, "\\t") is { } see ? "→ " + see : pg(i); if (!l.Contains(n)) l.Add(n); }
                    var res = new List<Block>(); string main = null;
                    foreach (var kv in ent) { int c = cat == null ? kv.Key.IndexOf(':') : -1; string m = c > 0 ? kv.Key.Substring(0, c) : kv.Key; if (c > 0 && m != main) res.Add(new Paragraph(m, new ParaFmt { Style = "Index1", Region = code })); main = m; res.Add(new Paragraph((c > 0 ? kv.Key.Substring(c + 1) : kv.Key) + "\t" + string.Join(", ", kv.Value), new ParaFmt { Style = "Index1", Region = code, IndL = c > 0 ? 21 : null, Tabs = new[] { new TabStop(w, "right", "dot") } })); }
                    return res;
                }
                d = put(d, make(d)); return put(d, make(d));
            }
            // TOC: \o "1-3" は見出し、\c "図" は図表番号
            string seq = Switch(t, "\\c"); int lo = 1, hi = 3; var mm = Regex.Match(Switch(t, "\\o") ?? "1-3", @"(\d)-(\d)"); if (mm.Success) { lo = int.Parse(mm.Groups[1].Value); hi = int.Parse(mm.Groups[2].Value); }
            string leader = Switch(t, "\\hl") ?? "dot"; bool noPage = t.Contains("\\n");
            int serial = 1; var used = new HashSet<string>(Marks(d).Select(m => m.Name)); var entries = new List<(int Lv, string Mark)>();
            var st = d.Styles;
            d = d.With(Doc.Main, d.Body.MapParas(0, int.MaxValue, (p, _) =>
            {
                if (p.F.Region != null || p.MarkF.Hidden == true) return p; int lv;
                if (seq != null) { if (!p.Runs.Any(r => r.Obj is FieldObj f && Tokens(f.Code) is { Count: > 1 } k && k[0] == "SEQ" && k[1] == seq)) return p; lv = 1; } else { lv = st.Outline(p) + 1; if (lv < lo || lv > hi || string.IsNullOrWhiteSpace(p.PlainText)) return p; }
                string mk = Split(p.F.Marks).FirstOrDefault(m => m.StartsWith("_Toc")); if (mk == null) { while (used.Contains("_Toc" + (210000000 + serial))) serial++; mk = "_Toc" + (210000000 + serial); used.Add(mk); p = p.With(p.F with { Marks = AddId(p.F.Marks, mk) }); }
                entries.Add((lv, mk)); return p;
            }));
            List<Block> lines(Doc dd)
            {
                var pg = Paginate(dd); var lb = dd.Nums.Labels(dd.Body, dd.Styles); var pos = new Dictionary<string, int>(); var f = dd.Body.Flat; for (int i = 0; i < f.Length; i++) foreach (var m in Split(f[i].P.F.Marks)) pos[m] = i;
                return entries.Select(en => { int i = pos[en.Mark]; string txt = (string.IsNullOrEmpty(lb[i]) ? "" : lb[i] + " ") + f[i].P.PlainText.Replace('\n', ' ').Replace("\f", "") + (noPage ? "" : "\t" + pg(i)); return (Block)new Paragraph(txt, new ParaFmt { Style = seq != null ? "TableofFigures" : "TOC" + en.Lv, Region = code, Tabs = new[] { new TabStop(w, "right", leader) } }, new CharFmt { Link = "#" + en.Mark }); }).ToList();
            }
            d = put(d, lines(d)); return put(d, lines(d));
        }
        /// <summary>引用文献一覧（判例・法令など）に載せる箇所の登録。</summary>
        public void MarkAuthority(string text, int cat) { var sel = SelB; Select(sel, sel); InsertObj(new FieldObj { Code = $"TA \\l \"{text.Replace("\"", "”")}\" \\c {cat}" }, L.T("mark_citation")); }
        public void MarkIndex(string entry, string see = null) { var sel = SelB; Select(sel, sel); InsertObj(new FieldObj { Code = $"XE \"{entry}\"" + (string.IsNullOrEmpty(see) ? "" : $" \\t \"{see}\"") }, L.T("mark_index_entry")); }

        // ---- 図表番号・相互参照 ----
        public void InsertCaption(string label, string text, bool above)
        {
            var fr = Ref; var runs = new List<Run> { new(label + " ", null), new(new FieldObj { Code = $"SEQ {label} \\* ARABIC", Result = "1" }, null) }; if (!string.IsNullOrEmpty(text)) runs.Add(new Run("　" + text, null));
            var cap = new Paragraph(runs.ToArray(), new ParaFmt { Style = "Caption", KeepNext = above ? true : null }); var c = fr.Cell; int para;
            Story s; if (c != null) { var top = c; while (top.Parent != null) top = top.Parent; s = Story.Update(null, bl => Story.Splice(bl, above ? top.BlockIdx : top.BlockIdx + 1, 0, new Block[] { cap })); para = above ? FirstOf(top) : LastOf(top) + 1; }
            else { s = Story.Update(null, bl => Story.Splice(bl, above ? fr.Idx : fr.Idx + 1, 0, new Block[] { cap })); para = above ? Caret.P : Caret.P + 1; }
            Commit(Refreshed(Doc.With(StoryId, s), false, f => f.Code.StartsWith("SEQ") || f.Code.StartsWith("REF")), new Pos(para, cap.Len), L.T("caption"));
        }
        /// <summary>相互参照の候補。kind: heading bookmark note num 図 表 …</summary>
        public List<(string Text, string Story, int P, string Mark, string NoteId)> RefTargets(string kind)
        {
            var l = new List<(string, string, int, string, string)>(); var f = Doc.Body.Flat; var lb = Doc.Nums.Labels(Doc.Body, Doc.Styles);
            if (kind == "bookmark") { foreach (var m in Marks(Doc)) if (!m.Name.StartsWith("_")) l.Add((m.Name, m.Story, m.A.P, m.Name, null)); return l; }
            if (kind is "footnote" or "endnote") { int n = 0; foreach (var x in Notes(Doc).Where(x => x.End == (kind == "endnote"))) l.Add(($"{++n} {Doc[x.Id].Text(default, Doc[x.Id].End).Trim()}", Doc.Main, x.P, null, x.Id)); return l; }
            for (int i = 0; i < f.Length; i++)
            {
                var p = f[i].P; if (p.F.Region != null) continue;
                bool ok = kind switch { "heading" => Doc.Styles.Outline(p) < 9, "num" => !string.IsNullOrEmpty(lb[i]), _ => p.Runs.Any(r => r.Obj is FieldObj q && Tokens(q.Code) is { Count: > 1 } k && k[0] == "SEQ" && k[1] == kind) };
                if (ok) l.Add(((lb[i] == null ? "" : lb[i] + " ") + p.PlainText, Doc.Main, i, null, null));
            }
            return l;
        }
        /// <param name="what">text page num label position</param>
        public void InsertRef((string Text, string Story, int P, string Mark, string NoteId) t, string what)
        {
            var d = Doc; string mark = t.Mark;
            if (t.NoteId != null) { var nt = Notes(d).First(n => n.Id == t.NoteId); int no = Notes(d).Where(n => n.End == nt.End).ToList().FindIndex(n => n.Id == t.NoteId) + 1; InsertText(no.ToString(), null); return; }
            if (mark == null)
            {
                int n = 1; var used = new HashSet<string>(Marks(d).Select(m => m.Name)); while (used.Contains("_Ref" + (310000000 + n))) n++; mark = "_Ref" + (310000000 + n);
                d = d.With(t.Story, d[t.Story].MapParas(t.P, t.P, (p, _) => { if (what != "label") return p.With(p.F with { Marks = AddId(p.F.Marks, mark) }); int e = 0, o = 0; foreach (var r in p.Runs) { o += r.Text.Length; if (r.Obj is FieldObj) { e = o; break; } } return p.MapRuns(0, e, r => r.With(r.F with { Bookmarks = AddId(r.F.Bookmarks, mark) })); }));
            }
            string code = what switch { "page" => $"PAGEREF {mark} \\h", "num" => $"REF {mark} \\r \\h", "position" => $"REF {mark} \\p \\h", _ => $"REF {mark} \\h" };
            InsertObj(new FieldObj { Code = code }, L.T("cross_reference"), null, _ => d); var c = Caret; Doc = Refreshed(Doc, false, f => f.Code == code); Changed?.Invoke(); SelChanged?.Invoke();
        }

        // ---- 引用文献 ----
        public static readonly string[] BibStyles = { "APA", "MLA", "Chicago", "IEEE", "ISO 690", "SIST02" };
        private static bool Numeric(Doc d) => d.Set.BibStyle is "IEEE" or "ISO 690" or "SIST02";
        private static List<Source> Cited(Doc d) { var o = new List<string>(); foreach (var st in d.Stories.Values) foreach (var f in st.Flat) foreach (var r in f.P.Runs) if (r.Obj is FieldObj q && q.Code.StartsWith("CITATION")) o.AddRange(Tokens(q.Code).Skip(1).Where(x => !x.StartsWith("\\"))); return o.Distinct().Select(t => d.Sources.FirstOrDefault(s => s.Tag == t)).Where(s => s != null).ToList(); }
        private static string Cite(Doc d, string[] tags)
        {
            if (Numeric(d)) { var c = Cited(d); return "[" + string.Join(", ", tags.Select(t => c.FindIndex(s => s.Tag == t) + 1)) + "]"; }
            return "(" + string.Join("; ", tags.Select(t => d.Sources.FirstOrDefault(s => s.Tag == t) is { } s ? d.Set.BibStyle == "MLA" ? s.Author : d.Set.BibStyle == "Chicago" ? $"{s.Author} {s.Year}" : $"{s.Author}, {s.Year}" : L.T("source_unknown"))) + ")";
        }
        private static IEnumerable<string> Bibliography(Doc d)
        {
            var l = Numeric(d) ? Cited(d).Concat(d.Sources).Distinct().ToList() : d.Sources.OrderBy(s => s.Author, StringComparer.Create(new CultureInfo("ja-JP"), true)).ToList();
            static string j(string sep, params string[] p) => string.Join(sep, p.Where(x => !string.IsNullOrWhiteSpace(x)));
            return l.Select((s, i) => d.Set.BibStyle switch
            {
                "MLA" => j(". ", s.Author, s.Title, j(", ", s.Publisher, s.Year), s.Url) + ".",
                "Chicago" => j(". ", s.Author, s.Year, s.Title, j(": ", s.City, s.Publisher), s.Url) + ".",
                "IEEE" => $"[{i + 1}]\t" + j(", ", s.Author, s.Title, j(": ", s.City, s.Publisher), s.Year, s.Url) + ".",
                "ISO 690" or "SIST02" => $"{i + 1}. " + j(". ", s.Author, s.Title, j(", ", s.City, s.Publisher, s.Year), s.Url) + ".",
                _ => j(". ", $"{s.Author} ({s.Year})", s.Title, j(": ", s.City, s.Publisher), s.Url) + "."
            });
        }
        public void SetSources(Source[] s, string style = null) { var d = Doc.With(s); if (style != null) d = d.With(d.Set with { BibStyle = style }); Commit(Refreshed(d, false, f => f.Code.StartsWith("CITATION")) is var r && Regions(r).Contains("BIBLIOGRAPHY") ? Regenerate(r, "BIBLIOGRAPHY") : r, Caret, L.T("manage_sources")); }

        // ---- ヘッダー・フッター ----
        public static string GetHF(SectProps s, string k) => k switch { "HdrDef" => s.HdrDef, "HdrFirst" => s.HdrFirst, "HdrEven" => s.HdrEven, "FtrDef" => s.FtrDef, "FtrFirst" => s.FtrFirst, _ => s.FtrEven };
        public static SectProps SetHF(SectProps s, string k, string id) => k switch { "HdrDef" => s with { HdrDef = id }, "HdrFirst" => s with { HdrFirst = id }, "HdrEven" => s with { HdrEven = id }, "FtrDef" => s with { FtrDef = id }, "FtrFirst" => s with { FtrFirst = id }, _ => s with { FtrEven = id } };
        /// <summary>継承（前と同じ）を解決したヘッダー/フッターのストーリー ID。</summary>
        public static string HF(Doc d, int sect, string k) { for (int i = sect; i >= 0; i--) { var id = GetHF(d.Sects[i], k); if (id != null && d[id] != null) return id; } return null; }
        public static Doc EnsureHF(Doc d, int sect, string k, out string id, Block[] content = null, bool own = false)
        {
            id = own ? GetHF(d.Sects[sect], k) : HF(d, sect, k); string style = k.StartsWith("Hdr") ? "Header" : "Footer"; if (id != null && d[id] != null) return content == null ? d : d.With(id, new Story(content));
            id = d.NewId("hf"); return d.With(id, new Story(content ?? new Block[] { new Paragraph(Paragraph.NoRuns, new ParaFmt { Style = style }) })).WithSect(sect, SetHF(d.Sects[sect], k, id));
        }
        public int CurSect { get; set; }
        public int SectHere() => StoryId == Doc.Main ? Doc.SectOfBlock(Story.TopBlock(Caret.P)) : Math.Min(CurSect, Doc.Sects.Length - 1);
        public void SetSect(Func<SectProps, SectProps> f, string scope = "section", string action = null)
        {
            action ??= L.T("page_setup");
            var d = Doc; int cur = SectHere();
            if (scope == "here" && StoryId == Doc.Main) { InsertSection("nextPage"); d = Doc; cur = SectHere(); }
            for (int i = 0; i < d.Sects.Length; i++) if (scope == "all" || i == cur) d = d.WithSect(i, f(d.Sects[i]));
            Commit(d, Caret, action, null, Anchor);
        }
        public void InsertSection(string type)
        {
            if (StoryId != Doc.Main || Ref.Cell != null) { Warn(L.T("section_breaks_can_only_be_inserted")); return; }
            int si = SectHere(); var cur = Doc.Sects[si]; var d = Doc; var p = Para; var fr = Ref;
            var p1 = new Paragraph(p.Slice(0, Caret.O).ToArray(), p.F, p.MarkF, cur); var p2 = new Paragraph(p.Slice(Caret.O, p.Len).ToArray(), p.F with { Marks = null }, p.MarkF, p.Sect);
            d = d.With(Doc.Main, new Story(Story.Splice(d.Body.Blocks, fr.Idx, 1, new Block[] { p1, p2 })));
            d = d.WithSect(si + 1, d.Sects[si + 1] with { Type = type, HdrDef = null, HdrEven = null, HdrFirst = null, FtrDef = null, FtrEven = null, FtrFirst = null, PageStart = null });
            Commit(d, new Pos(Caret.P + 1, 0), L.T("section_break"));
        }

        // ---- 文書構造 ----
        public List<(int P, int Lv, string Text)> Headings() { var l = new List<(int, int, string)>(); var f = Doc.Body.Flat; for (int i = 0; i < f.Length; i++) { if (f[i].P.Len == 0 || f[i].P.F.Region != null) continue; int o = Doc.Styles.Outline(f[i].P); if (o < 9) l.Add((i, o, f[i].P.PlainText)); } return l; }
        public void Promote(int dir)
        {
            Commit(Doc.With(StoryId, MapSelParas((p, _) => { int o = Doc.Styles.Outline(p); int n = o == 9 ? (dir < 0 ? 0 : 9) : Math.Max(0, o + dir); string id = n >= 9 ? null : Doc.Styles.HeadingId(n + 1); return p.With(p.F with { Style = id, Outline = null }); })), Caret, L.T("outline_level"), null, Anchor);
        }
        /// <summary>見出し配下をまとめて別の見出しの前へ移動する。</summary>
        public void MoveSection(int from, int before)
        {
            var h = Headings(); int i = h.FindIndex(x => x.P == from); if (i < 0) return; int j = i + 1; while (j < h.Count && h[j].Lv > h[i].Lv) j++;
            var s = Doc.Body; int b0 = s.TopBlock(from), b1 = j < h.Count ? s.TopBlock(h[j].P) : s.Blocks.Length; int dst = before < 0 ? s.Blocks.Length : s.TopBlock(before); if (dst >= b0 && dst <= b1) return;
            var part = s.Blocks.Skip(b0).Take(b1 - b0).ToArray(); var rest = s.Blocks.Take(b0).Concat(s.Blocks.Skip(b1)).ToList(); int at = dst > b0 ? dst - part.Length : dst; rest.InsertRange(at, part); var ns = new Story(rest.ToArray());
            Commit(Doc.With(Doc.Main, ns), new Pos(ns.FirstParaOfBlock(at), 0), L.T("move_heading"), null, null, Doc.Main);
        }

        // ---- 差し込み印刷 ----
        public static List<string> MergeFields(Doc d) => d.Stories.Values.SelectMany(s => s.Flat).SelectMany(f => f.P.Runs).Select(r => r.Obj as FieldObj).Where(f => f != null && f.Code.StartsWith("MERGEFIELD")).Select(f => Tokens(f.Code).Skip(1).FirstOrDefault()).Where(x => x != null).Distinct().ToList();
        public Doc MergeAll(List<Dictionary<string, string>> rows, bool directory)
        {
            var res = Doc.With(Doc.Main, new Story(new Block[0])); var all = new List<Block>(); var src = Doc; var keep = MergeRow;
            for (int i = 0; i < rows.Count; i++)
            {
                MergeRow = rows[i]; MergeRow["#"] = (i + 1).ToString();
                var d = Refreshed(src, false, f => Regex.IsMatch(f.Code, @"^\s*(MERGEFIELD|IF|ADDRESSBLOCK|GREETINGLINE|MERGEREC)"));
                d = NextRecords(d, rows, ref i);
                foreach (var k in d.Stories.Keys.ToList()) d = d.With(k, new Story(MapRuns(d[k].Blocks, r => r.Obj is FieldObj f && Regex.IsMatch(f.Code, @"^\s*(MERGEFIELD|IF|ADDRESSBLOCK|GREETINGLINE|MERGEREC)") ? f.Result == "" ? null : new Run(f.Result, r.F) : r)));
                var b = Import(ref res, new Frag { Blocks = d.Body.Blocks, Src = d }).ToList();
                if (!directory && i < rows.Count - 1) { if (b[b.Count - 1] is Paragraph p) b[b.Count - 1] = p.With(d.LastSect); }
                all.AddRange(b);
            }
            MergeRow = keep; return res.With(Doc.Main, new Story(all.ToArray()));
        }
        /// <summary>宛名ラベル用: NEXT フィールドより後ろの差し込みを次のレコードにする。</summary>
        private Doc NextRecords(Doc d, List<Dictionary<string, string>> rows, ref int i)
        {
            if (!d.Body.Flat.Any(f => f.P.Runs.Any(r => r.Obj is FieldObj { Code: "NEXT" }))) return d; int cur = i;
            var s = d.Body.MapParas(0, int.MaxValue, (p, _) => !p.HasObj ? p : p.With(p.Runs.Select(r => { if (r.Obj is not FieldObj f) return r; if (f.Code == "NEXT") { cur++; return null; } if (f.Code.StartsWith("MERGEFIELD")) { var k = Tokens(f.Code)[1]; return new Run(f with { Result = cur < rows.Count && rows[cur].TryGetValue(k, out var v) ? v : "" }, r.F); } return r; }).Where(r => r != null).ToArray()));
            i = Math.Min(cur, rows.Count - 1); return d.With(Doc.Main, s);
        }

        // ---- 文字カウント ----
        public sealed class Stats { public int Words, Chars, CharsSp, Paras, Cjk, Latin, Lines; }
        public static Stats Count(Doc d, bool notes = false) { var s = new Stats(); foreach (var kv in d.Stories) if (kv.Key == Doc.Main || kv.Key.StartsWith("tb") || (notes && (kv.Key.StartsWith("fn") || kv.Key.StartsWith("en")))) foreach (var f in kv.Value.Flat) Add(s, f.P.PlainText); return s; }
        public static Stats Count(string t) { var s = new Stats(); foreach (var l in t.Split('\n')) Add(s, l.TrimEnd('\r')); return s; }
        private static void Add(Stats s, string t)
        {
            bool any = false, inW = false;
            foreach (char c in t)
            {
                if (c is '\n' or '\f' or '\v' || char.IsLowSurrogate(c)) { inW = false; continue; }
                if (char.IsWhiteSpace(c)) { s.CharsSp++; inW = false; continue; }
                any = true; s.Chars++; s.CharsSp++; if (IsCjk(c) || c is >= '\uD800' and <= '\uDBFF') { s.Cjk++; s.Words++; inW = false; } else if (!inW) { inW = true; s.Words++; s.Latin++; }
            }
            if (any) s.Paras++;
        }
    }
}
