using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Karubun.Core
{
    public sealed record FindOpt
    {
        public bool Case { get; init; }
        public bool Word { get; init; }
        public bool Wild { get; init; }
        public bool Regex { get; init; }
        public bool Width { get; init; }          // 全角と半角を区別する
        public bool Fuzzy { get; init; }          // あいまい検索：ひらがなとカタカナ、小さい文字、長音の有無を同一視する
        public CharFmt Fmt { get; init; }         // 書式で絞り込む
        public string Style { get; init; }
    }

    public sealed partial class Editor
    {
        // ---- 検索と置換 ----
        private static string Special(string s, bool rx)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '^' && i + 1 < s.Length)
                {
                    char c = s[++i]; string r = c switch { 'p' => "\r", 't' => "\t", 'l' => "\n", 'm' => "\f", 'n' => "\v", 's' => "\u00A0", '~' => "\u2011", '-' => "\u00AD", '+' => "—", '=' => "–", '^' => rx ? "\\^" : "^", 'g' => "\uFFFC", _ => null };
                    if (r != null) sb.Append(r); else if (rx && c == '#') sb.Append("\\d"); else if (rx && c == '$') sb.Append("[A-Za-z]"); else if (rx && c == '?') sb.Append('.'); else if (rx && c == 'w') sb.Append("[ \\t　]+"); else sb.Append(rx ? Regex.Escape("^" + c) : "^" + c);
                }
                else sb.Append(rx ? Regex.Escape(s[i].ToString()) : s[i].ToString());
            }
            return sb.ToString();
        }
        private static string WildToRegex(string w)
        {
            var sb = new StringBuilder(); bool set = false;
            for (int i = 0; i < w.Length; i++)
            {
                char c = w[i];
                if (c == '\\' && i + 1 < w.Length) { sb.Append(Regex.Escape(w[++i].ToString())); continue; }
                if (set) { sb.Append(c == '!' && w[i - 1] == '[' ? "^" : c.ToString()); if (c == ']') set = false; continue; }
                switch (c) { case '?': sb.Append("[^\\r]"); break; case '*': sb.Append("[^\\r]*?"); break; case '@': sb.Append("+"); break; case '<': case '>': sb.Append("\\b"); break; case '[': set = true; sb.Append('['); break; case '(': case ')': case '{': case '}': sb.Append(c); break; case '^' when i + 1 < w.Length: sb.Append(Special("^" + w[++i], true)); break; default: sb.Append(Regex.Escape(c.ToString())); break; }
            }
            return sb.ToString();
        }
        public static Regex Pattern(string q, FindOpt o)
        {
            string p = o.Regex ? q : o.Wild ? WildToRegex(q) : o.Fuzzy && !q.Contains("^") ? FuzzyPattern(q) : Special(q, true); if (o.Word && !o.Wild) p = @"(?<![\p{L}\p{N}_])" + p + @"(?![\p{L}\p{N}_])";
            return new Regex(p, (o.Case || o.Wild ? RegexOptions.None : RegexOptions.IgnoreCase) | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(3));
        }
        // あいまい検索の読み替え。位置がずれないよう 1 文字を 1 文字に置き換える
        private const string SmallKana = "ぁぃぅぇぉっゃゅょゎゕゖ", BigKana = "あいうえおつやゆよわかけ";
        private const string HalfKana = "ｦｧｨｩｪｫｬｭｮｯｰｱｲｳｴｵｶｷｸｹｺｻｼｽｾｿﾀﾁﾂﾃﾄﾅﾆﾇﾈﾉﾊﾋﾌﾍﾎﾏﾐﾑﾒﾓﾔﾕﾖﾗﾘﾙﾚﾛﾜﾝ", HalfTo = "をあいうえおやゆよつーあいうえおかきくけこさしすせそたちつてとなにぬねのはひふへほまみむめもやゆよらりるれろわん";
        public static string Kana(string s)
        {
            var a = s.ToCharArray();
            for (int i = 0; i < a.Length; i++)
            {
                char c = a[i]; if (c is >= 'ァ' and <= 'ヶ') c = c == 'ヴ' ? 'ぶ' : c is 'ヵ' or 'ヶ' ? (c == 'ヵ' ? 'か' : 'け') : (char)(c - 0x60); int h = HalfKana.IndexOf(c); if (h >= 0) c = HalfTo[h]; int k = SmallKana.IndexOf(c); if (k >= 0) c = BigKana[k]; if (c is '－' or '‐' or '―' or '〜' or '～') c = 'ー'; a[i] = c;
            }
            return new string(a);
        }
        // 濁点・半濁点つきの字は、半角カナや結合文字のように 2 字で書かれていても当たるようにする
        private static string FuzzyPattern(string q)
        {
            var sb = new StringBuilder();
            foreach (char c in q.TrimEnd('ー'))
            {
                if (c == 'ー') { sb.Append("ー?"); continue; }
                string d = c.ToString().Normalize(NormalizationForm.FormD);
                if (d.Length == 2 && d[1] is '゙' or '゚') sb.Append("(?:").Append(Regex.Escape(c.ToString())).Append('|').Append(Regex.Escape(d[0].ToString())).Append(d[1] == '゙' ? "[ﾞ゛゙]" : "[ﾟ゜゚]").Append(')');
                else sb.Append(Regex.Escape(c.ToString()));
            }
            return sb.Append("ー?").ToString();
        }
        private static string Fold(string s) { var a = s.ToCharArray(); for (int i = 0; i < a.Length; i++) a[i] = a[i] is >= '！' and <= '～' ? (char)(a[i] - 0xFEE0) : a[i] == '　' ? ' ' : a[i]; return new string(a); }

        public List<(Pos A, Pos B, Match M)> FindAll(string q, FindOpt o, Story st = null)
        {
            st ??= Story; var res = new List<(Pos, Pos, Match)>(); var f = st.Flat; if (string.IsNullOrEmpty(q) && o.Fmt == null && o.Style == null) return res;
            var sb = new StringBuilder(); var start = new int[f.Length]; for (int i = 0; i < f.Length; i++) { start[i] = sb.Length; sb.Append(f[i].P.Text).Append('\r'); }
            Pos at(int x) { int i = Array.BinarySearch(start, x); if (i < 0) i = ~i - 1; return new Pos(i, Math.Min(x - start[i], f[i].P.Len)); }
            string text = sb.ToString(); if (!o.Width && !o.Wild && !o.Regex) { text = Fold(text); q = Fold(q ?? ""); }
            if (o.Fuzzy && !o.Wild && !o.Regex) { text = Kana(text); q = Kana(q ?? ""); }
            bool fmtOk(Pos a, Pos b) { if (o.Style != null && f[a.P].P.F.Style != o.Style && !f[a.P].P.Slice(a.O, b.O).All(r => r.F.Style == o.Style)) return false; if (o.Fmt == null) return true; var baseF = Doc.Styles.Resolve(f[a.P].P.F.Style).C; return f[a.P].P.Slice(a.O, Math.Max(a.O + 1, b.P == a.P ? b.O : f[a.P].P.Len)).All(r => { var x = baseF.Over(Doc.Styles.ResolveChar(r.F.Style)).Over(r.F); return (o.Fmt.Bold == null || o.Fmt.Bold == (x.Bold ?? false)) && (o.Fmt.Italic == null || o.Fmt.Italic == (x.Italic ?? false)) && (o.Fmt.Underline == null || o.Fmt.Underline == x.Underline) && (o.Fmt.Size == null || o.Fmt.Size == x.Size) && (o.Fmt.Color == null || o.Fmt.Color == x.Color) && (o.Fmt.Highlight == null || x.Highlight != null) && (o.Fmt.Font == null || o.Fmt.Font == x.Font || o.Fmt.Font == x.FontEA); }); }
            if (string.IsNullOrEmpty(q)) { for (int i = 0; i < f.Length; i++) { int k = 0; foreach (var r in f[i].P.Runs) { var a = new Pos(i, k); var b = new Pos(i, k + r.Text.Length); if (fmtOk(a, b)) { if (res.Count > 0 && res[res.Count - 1].Item2 == a) res[res.Count - 1] = (res[res.Count - 1].Item1, b, null); else res.Add((a, b, null)); } k += r.Text.Length; } } return res; }
            try { for (var m = Pattern(q, o).Match(text); m.Success; m = m.NextMatch()) { if (m.Length == 0) continue; int e = m.Index + m.Length; var a = at(m.Index); var b = e > 0 && text[e - 1] == '\r' && e < text.Length ? at(e) : at(e); if (fmtOk(a, b)) res.Add((a, b, m)); if (res.Count > 50000) break; } }
            catch (RegexMatchTimeoutException) { Warn(L.T("the_search_was_stopped_because_the")); }
            catch (ArgumentException) { }
            return res;
        }
        public bool FindNext(string q, FindOpt o, bool back = false)
        {
            var l = FindAll(q, o); if (l.Count == 0) return false;
            int i = back ? l.FindLastIndex(m => m.A < SelA) : l.FindIndex(m => m.A >= (HasSel && SelA == m.A ? SelB : SelA) && !(m.A == SelA && m.B == SelB)); if (i < 0) i = back ? l.Count - 1 : 0;
            Select(l[i].A, l[i].B); return true;
        }
        private static string Expand(string rep, Match m, FindOpt o) { rep = Special(rep, false); if (m == null) return rep; if (o.Regex) return m.Result(rep); rep = rep.Replace("^&", m.Value); return o.Wild ? Regex.Replace(rep, @"\\(\d)", g => m.Groups[int.Parse(g.Groups[1].Value)].Value) : rep; }
        private Story ReplaceOne(Story s, (Pos A, Pos B, Match M) m, string rep, FindOpt o, CharFmt fmt, string style)
        {
            var p = s[m.A.P]; var f = m.A.O < p.Len ? p.RunAt(m.A.O, out _).F : p.FmtAt(m.A.O); if (fmt != null) f = f.Over(fmt); string t = rep == null ? null : Expand(rep, m.M, o); Pos e = m.B;
            if (t != null)
            {
                var rv = NewRev();
                if (Track) { s = MarkDeleted(s, m.A, m.B, rv); if (t.Length > 0) s = s.Insert(s.Clamp(m.B), Pieces(t, s[m.B.P].F, f with { Ins = rv, Del = null }), out e); }
                else { s = s.Delete(m.A, m.B); if (t.Length > 0) s = s.Insert(m.A, Pieces(t, s[m.A.P].F, f), out e); else e = m.A; }
            }
            else if (fmt != null) s = s.MapParas(m.A.P, m.B.P, (q, i) => q.MapRuns(i == m.A.P ? m.A.O : 0, i == m.B.P ? m.B.O : q.Len, r => r.With(r.F.Over(fmt))));
            if (style != null) s = s.MapParas(m.A.P, m.A.P, (q, _) => q.With(q.F with { Style = style })); _repEnd = e; return s;
        }
        private Pos _repEnd;
        private static Block[] Pieces(string t, ParaFmt pf, CharFmt f) => t.Split('\r').Select(x => (Block)new Paragraph(x, pf, f)).ToArray();
        public bool ReplaceNext(string q, string rep, FindOpt o, CharFmt fmt = null, string style = null)
        {
            var hit = FindAll(q, o).FirstOrDefault(m => m.A == SelA && m.B == SelB);
            if (hit.B != hit.A) { var s = ReplaceOne(Story, hit, rep, o, fmt, style); var e = _repEnd; Commit(Doc.With(StoryId, s), e, L.T("replace")); }
            return FindNext(q, o);
        }
        public int ReplaceAll(string q, string rep, FindOpt o, CharFmt fmt = null, string style = null)
        {
            var d = Doc; int n = 0; bool sel = HasSel && SelA.P != SelB.P; var (a, b) = (SelA, SelB);
            foreach (var id in sel ? new List<string> { StoryId } : d.Stories.Keys.ToList()) { var st = d[id]; var l = FindAll(q, o, st); for (int i = l.Count - 1; i >= 0; i--) { if (sel && (l[i].A < a || l[i].B > b)) continue; st = ReplaceOne(st, l[i], rep, o, fmt, style); n++; } if (!ReferenceEquals(st, d[id])) d = d.With(id, st); }
            if (n > 0) Commit(d, Caret, L.T("replace_all")); return n;
        }

        // ---- 変更履歴 ----
        public sealed class Change { public string Story; public Pos A, B; public string Kind, Author, Text; public DateTime Date; }
        public List<Change> Changes(Doc d = null)
        {
            d ??= Doc; var res = new List<Change>();
            foreach (var kv in d.Stories.OrderBy(k => k.Key == Doc.Main ? 0 : 1))
            {
                var f = kv.Value.Flat; Change last = null;
                void add(string kind, Rev r, Pos a, Pos b, string t) { if (last != null && last.Kind == kind && last.Author == r.Author && last.B == a) { last.B = b; last.Text += t; } else res.Add(last = new Change { Story = kv.Key, A = a, B = b, Kind = kind, Author = r.Author, Date = r.Date, Text = t }); }
                for (int i = 0; i < f.Length; i++)
                {
                    int o = 0; foreach (var r in f[i].P.Runs) { var a = new Pos(i, o); var b = new Pos(i, o += r.Text.Length); string t = r.Obj == null ? r.Text : Paragraph.ObjText(r.Obj); if (r.F.Del != null) add(L.T("delete"), r.F.Del, a, b, t); else if (r.F.Ins != null) add(L.T("insert"), r.F.Ins, a, b, t); else if (r.F.OldRev != null) add(L.T("format"), r.F.OldRev, a, b, t); }
                    var m = f[i].P.MarkF; var rv = m.Del ?? m.Ins; if (rv != null && i + 1 < f.Length) add(m.Del != null ? L.T("delete") : L.T("insert"), rv, new Pos(i, f[i].P.Len), new Pos(i + 1, 0), "¶");
                }
            }
            return res;
        }
        /// <summary>範囲内の変更を確定（accept）または取り消す。</summary>
        public static Story Settle(Story s, Pos a, Pos b, bool accept)
        {
            s = s.MapParas(a.P, b.P, (p, i) => p.Runs.All(r => r.F.Ins == null && r.F.Del == null && r.F.OldRev == null) ? p : p.MapRuns(i == a.P ? a.O : 0, i == b.P ? b.O : p.Len, r =>
            {
                var f = r.F; if ((accept && f.Del != null) || (!accept && f.Ins != null)) return null;
                if (f.OldRev != null) f = accept ? f with { Old = null, OldRev = null } : (f.Old ?? CharFmt.Empty).Meta(f) with { Old = null, OldRev = null };
                return r.With(f with { Ins = null, Del = null });
            }));
            for (int i = Math.Min(b.P, s.Count - 1); i >= a.P; i--)
            {
                var p = s[i]; var m = p.MarkF; if ((m.Ins == null && m.Del == null && m.OldRev == null) || (i == b.P && a.P != b.P) || (i == b.P && b.O <= p.Len && a.P == b.P && b.O < p.Len)) continue;
                bool join = accept ? m.Del != null : m.Ins != null; s = s.SetPara(i, p.With(m with { Ins = null, Del = null, Old = null, OldRev = null }));
                if (join && i + 1 < s.Count && Story.SameCell(s.Flat[i].Cell, s.Flat[i + 1].Cell) && s.Flat[i + 1].Idx == s.Flat[i].Idx + 1) s = s.Delete(new Pos(i, s[i].Len), new Pos(i + 1, 0)); else if (join && i > 0 && i == s.Count - 1 && s[i].Len == 0 && s.Flat[i].Cell == null && s.Flat[i - 1].Cell == null) s = new Story(s.Blocks.Take(s.Blocks.Length - 1).ToArray());
            }
            return s;
        }
        private static Story SettleRows(Story s, bool accept)
        {
            Block m(Block b) => b is not Table t ? b : t.Rows.Where(r => accept ? r.F.Del == null : r.F.Ins == null).Select(r => new Row(r.Cells.Select(c => c.With(c.Blocks.Select(m).Where(x => x != null).ToArray())).ToArray(), r.F with { Ins = null, Del = null })).ToArray() is { Length: > 0 } rows ? t.With(rows) : null;
            return s.Blocks.Any(b => b is Table) ? new Story(s.Blocks.Select(m).Where(b => b != null).ToArray()) : s;
        }
        public void SettleAll(bool accept) { var d = Doc; foreach (var k in d.Stories.Keys.ToList()) d = d.With(k, SettleRows(Settle(d[k], default, new Pos(int.MaxValue - 1, 0), accept), accept)); var tr = Doc.Set.Track; Commit(d, Caret, accept ? L.T("accept_all") : L.T("undo_all")); }
        public void SettleSel(bool accept)
        {
            var c = HasSel ? null : ChangeAt(Caret); if (!HasSel && c == null) { JumpChange(1); return; }
            var (a, b) = HasSel ? (SelA, SelB) : (c.A, c.B); Commit(Doc.With(StoryId, Settle(Story, a, b, accept)), a, accept ? L.T("accept") : L.T("undo")); JumpChange(1);
        }
        public Change ChangeAt(Pos p) => Changes().FirstOrDefault(c => c.Story == StoryId && c.A <= p && p <= c.B);
        public bool JumpChange(int dir) { var l = Changes(); if (l.Count == 0) return false; Change c = null; var here = l.Where(x => x.Story == StoryId).ToList(); c = dir > 0 ? here.FirstOrDefault(x => x.A >= SelB && !(x.A == SelA && x.B == SelB)) : here.LastOrDefault(x => x.B <= SelA); c ??= dir > 0 ? l[0] : l[l.Count - 1]; if (c.Story != StoryId) Enter(c.Story, c.A); Select(c.A, c.B); return true; }
        public void SetTrack(bool on) => Commit(Doc.With(Doc.Set with { Track = on }), Caret, L.T("track_changes"), null, Anchor);

        // ---- コメント ----
        public string AddComment(string text)
        {
            if (!HasSel) { var (a, b) = WordAt(Caret); if (a == b) { if (Para.Len == 0) { Warn(L.T("there_is_no_text_to_comment")); return null; } a = new Pos(Caret.P, 0); b = new Pos(Caret.P, Para.Len); } Select(a, b); }
            string id = (Doc.Comments.Select(c => int.TryParse(c.Id, out int n) ? n : 0).DefaultIfEmpty(0).Max() + 1).ToString();
            var d = Doc.With(Doc.Comments.Append(new Comment(id, Author, DateTime.Now, text)).ToArray());
            Commit(d.With(StoryId, MapSel(Story, r => r.With(r.F with { Comments = AddId(r.F.Comments, id) }), false)), Caret, L.T("comment"), null, Anchor, null, Doc.Set.Protect == "comments"); return id;
        }
        public void ReplyComment(string parent, string text) { string id = (Doc.Comments.Select(c => int.TryParse(c.Id, out int n) ? n : 0).Max() + 1).ToString(); Commit(Doc.With(Doc.Comments.Append(new Comment(id, Author, DateTime.Now, text, false, parent)).ToArray()), Caret, L.T("reply"), null, Anchor, null, Doc.Set.Protect == "comments"); }
        public void EditComment(string id, Func<Comment, Comment> f) => Commit(Doc.With(Doc.Comments.Select(c => c.Id == id ? f(c) : c).ToArray()), Caret, L.T("edit_comment"), null, Anchor, null, Doc.Set.Protect == "comments");
        public void DeleteComment(string id)
        {
            var d = Doc.With(id == null ? new Comment[0] : Doc.Comments.Where(c => c.Id != id && c.Parent != id).ToArray());
            foreach (var k in d.Stories.Keys.ToList()) d = d.With(k, d[k].MapParas(0, int.MaxValue, (p, _) => p.Runs.Any(r => r.F.Comments != null) ? p.MapRuns(0, p.Len, r => r.F.Comments == null ? r : r.With(r.F with { Comments = id == null ? null : DelId(r.F.Comments, id) })) : p));
            Commit(d, Caret, L.T("delete_comment"), null, Anchor, null, Doc.Set.Protect == "comments");
        }
        public List<(Comment C, string Story, Pos A, Pos B)> CommentPlaces()
        {
            var l = new Dictionary<string, (string, Pos, Pos)>();
            foreach (var kv in Doc.Stories) { var f = kv.Value.Flat; for (int i = 0; i < f.Length; i++) { int o = 0; foreach (var r in f[i].P.Runs) { if (r.F.Comments != null) foreach (var id in Split(r.F.Comments)) l[id] = l.TryGetValue(id, out var x) ? (x.Item1, x.Item2, new Pos(i, o + r.Text.Length)) : (kv.Key, new Pos(i, o), new Pos(i, o + r.Text.Length)); o += r.Text.Length; } } }
            return Doc.Comments.Where(c => c.Parent == null && l.ContainsKey(c.Id)).Select(c => (c, l[c.Id].Item1, l[c.Id].Item2, l[c.Id].Item3)).OrderBy(x => x.Item2 == Doc.Main ? 0 : 1).ThenBy(x => x.Item3).ToList();
        }
        public void JumpComment(int dir) { var l = CommentPlaces().Where(x => x.Story == StoryId).ToList(); if (l.Count == 0) return; int i = dir > 0 ? l.FindIndex(x => x.A > SelA) : l.FindLastIndex(x => x.A < SelA); if (i < 0) i = dir > 0 ? 0 : l.Count - 1; Select(l[i].A, l[i].B); }

        // ---- 文書の比較 ----
        private static List<(char Op, int A, int B)> Diff<T>(IList<T> a, IList<T> b, IEqualityComparer<T> eq)
        {
            int s = 0, ea = a.Count, eb = b.Count; while (s < ea && s < eb && eq.Equals(a[s], b[s])) s++; while (ea > s && eb > s && eq.Equals(a[ea - 1], b[eb - 1])) { ea--; eb--; }
            var res = new List<(char, int, int)>(); for (int i = 0; i < s; i++) res.Add(('=', i, i)); int n = ea - s, m = eb - s;
            if ((long)n * m > 16_000_000) { for (int i = s; i < ea; i++) res.Add(('-', i, -1)); for (int j = s; j < eb; j++) res.Add(('+', -1, j)); }
            else
            {
                var L = new int[n + 1, m + 1]; for (int i = n - 1; i >= 0; i--) for (int j = m - 1; j >= 0; j--) L[i, j] = eq.Equals(a[s + i], b[s + j]) ? L[i + 1, j + 1] + 1 : Math.Max(L[i + 1, j], L[i, j + 1]);
                int x = 0, y = 0; while (x < n || y < m) { if (x < n && y < m && eq.Equals(a[s + x], b[s + y])) { res.Add(('=', s + x++, s + y++)); } else if (x < n && (y >= m || L[x + 1, y] >= L[x, y + 1])) res.Add(('-', s + x++, -1)); else res.Add(('+', -1, s + y++)); }
            }
            for (int i = 0; i < a.Count - ea; i++) res.Add(('=', ea + i, eb + i)); return res;
        }
        private static string Key(Block b) => b is Paragraph p ? p.Text : b is Table t ? "\u0001" + string.Join("\u0002", t.Rows.SelectMany(r => r.Cells).Select(CellText)) : "";
        /// <summary>元の文書と変更後の文書を比べ、違いを変更履歴にした文書を作る。</summary>
        public static Doc Compare(Doc old, Doc nw, string author)
        {
            var rev = new Rev(author, DateTime.Now); var a = old.Body.Blocks; var b = nw.Body.Blocks; var ops = Diff(a.Select(Key).ToList(), b.Select(Key).ToList(), StringComparer.Ordinal); var d = nw; var res = new List<Block>();
            for (int i = 0; i < ops.Count;)
            {
                if (ops[i].Op == '=') { res.Add(b[ops[i].B]); i++; continue; }
                var del = new List<Block>(); var ins = new List<Block>(); for (; i < ops.Count && ops[i].Op != '='; i++) if (ops[i].Op == '-') del.Add(a[ops[i].A]); else ins.Add(b[ops[i].B]);
                int k = 0; while (k < del.Count && k < ins.Count && del[k] is Paragraph x && ins[k] is Paragraph y && Similar(x.Text, y.Text)) { res.Add(DiffPara(x, y, rev)); k++; }
                foreach (var q in Import(ref d, new Frag { Blocks = del.Skip(k).ToArray(), Src = old })) res.Add(Mark(q, rev, true)); foreach (var q in ins.Skip(k)) res.Add(Mark(q, rev, false));
            }
            return d.With(Doc.Main, new Story(res.ToArray()));
        }
        private static bool Similar(string a, string b) { if (a.Length == 0 || b.Length == 0) return false; var s = new HashSet<char>(a); return b.Count(s.Contains) * 2 > b.Length && Math.Min(a.Length, b.Length) * 4 > Math.Max(a.Length, b.Length); }
        private static Block Mark(Block b, Rev r, bool del)
        {
            CharFmt f(CharFmt c) => del ? c with { Del = r } : c with { Ins = r };
            return b is Paragraph p ? new Paragraph(p.Runs.Select(x => x.With(f(x.F))).ToArray(), p.F, f(p.MarkF), del ? null : p.Sect) : b is Table t ? t.With(t.Rows.Select(x => new Row(x.Cells.Select(c => c.With(c.Blocks.Select(q => Mark(q, r, del)).ToArray())).ToArray(), del ? x.F with { Del = r } : x.F with { Ins = r })).ToArray()) : b;
        }
        private static List<string> Words(string t) { var l = new List<string>(); for (int i = 0; i < t.Length;) { int j = IsCjk(t[i]) || !IsWord(t[i]) ? i + 1 : WordRight(t, i, false); if (j <= i) j = i + 1; l.Add(t.Substring(i, j - i)); i = j; } return l; }
        private static Paragraph DiffPara(Paragraph a, Paragraph b, Rev rev)
        {
            var wa = Words(a.Text); var wb = Words(b.Text); int oa = 0, ob = 0; var runs = new List<Run>();
            foreach (var (op, i, j) in Diff(wa, wb, StringComparer.Ordinal)) { if (op == '-') { runs.AddRange(a.Slice(oa, oa + wa[i].Length).Select(r => r.With(r.F with { Del = rev }))); oa += wa[i].Length; } else { var s = b.Slice(ob, ob + wb[j].Length); ob += wb[j].Length; if (op == '=') { oa += wa[i].Length; runs.AddRange(s); } else runs.AddRange(s.Select(r => r.With(r.F with { Ins = rev }))); } }
            return b.With(Paragraph.Merge(runs));
        }

        // ---- 保護 ----
        public void Protect(string mode, string password)
        {
            string hash = null; if (!string.IsNullOrEmpty(password)) { var salt = new byte[16]; using (var g = RandomNumberGenerator.Create()) g.GetBytes(salt); hash = Convert.ToBase64String(salt) + ":" + Hash(password, salt); }
            Commit(Doc.With(Doc.Set with { Protect = mode, ProtectHash = hash }), Caret, L.T("restrict_editing"), null, null, null, true);
        }
        public bool Unprotect(string password)
        {
            var h = Doc.Set.ProtectHash; if (h != null) { var p = h.Split(':'); if (p.Length != 2 || Hash(password ?? "", Convert.FromBase64String(p[0])) != p[1]) return false; }
            Commit(Doc.With(Doc.Set with { Protect = null, ProtectHash = null }), Caret, L.T("stop_protection"), null, null, null, true); return true;
        }
        /// <summary>Word と同じ SHA-512・10 万回反復（ISO/IEC 29500 の documentProtection）。</summary>
        public static string Hash(string pw, byte[] salt)
        {
            using var sha = SHA512.Create(); var h = sha.ComputeHash(salt.Concat(Encoding.Unicode.GetBytes(pw)).ToArray()); var buf = new byte[68];
            for (int i = 0; i < 100000; i++) { Buffer.BlockCopy(h, 0, buf, 0, 64); buf[64] = (byte)i; buf[65] = (byte)(i >> 8); buf[66] = (byte)(i >> 16); buf[67] = (byte)(i >> 24); h = sha.ComputeHash(buf); }
            return Convert.ToBase64String(h);
        }
        public void SetForm(Pos at, string value) { var p = Story[at.P]; Commit(Doc.With(StoryId, Story.SetPara(at.P, p.MapRuns(at.O, at.O + 1, r => r.Obj is FormObj f ? new Run(f with { Value = value }, r.F) : r))), new Pos(at.P, at.O + 1), L.T("fill_in_form"), null, null, null, Doc.Set.Protect == "forms"); }
    }
}
