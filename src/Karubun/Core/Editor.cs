using System.Text.RegularExpressions;

namespace Karubun.Core
{
    /// <summary>コピーや差し込みで持ち運ぶ文書の断片。</summary>
    public sealed class Frag
    {
        public Block[] Blocks; public Doc Src;
        public static Frag Text(string s, ParaFmt pf = null, CharFmt cf = null) => new() { Blocks = (s ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(l => (Block)new Paragraph(l, pf, cf)).ToArray() };
    }

    /// <summary>画面に依存しない編集エンジン。すべての操作は 1 回の Commit で Undo 1 段になる。</summary>
    public sealed partial class Editor
    {
        private sealed class Snap { public Doc D; public string S; public Pos A, C; public string Key; public DateTime T; }
        private readonly List<Snap> _undo = new(), _redo = new();
        private Doc _saved;
        public Doc Doc { get; private set; }
        public string StoryId { get; private set; } = Doc.Main;
        public Pos Anchor { get; private set; }
        public Pos Caret { get; private set; }
        /// <summary>Ctrl 選択や矩形選択で増えた範囲。</summary>
        public List<(Pos A, Pos B)> Extra { get; private set; } = new();
        public CharFmt Pending { get; private set; }
        public bool ReadOnly { get; set; }
        public bool Overtype { get; set; }
        public string Author { get; set; } = Environment.UserName;
        public AutoFormat Auto { get; set; } = new();
        public Action<string> Warn = _ => { };
        public event Action Changed, SelChanged;
        public string LastAction { get; private set; } = "";
        public Action Repeat;
        public List<(string S, Pos P)> EditPlaces { get; } = new();

        public Editor(Doc d) { Doc = d; _saved = d; }
        public Story Story => Doc[StoryId] ?? Doc.Body;
        public Paragraph Para => Story[Caret.P];
        public ParaRef Ref => Story.Flat[Math.Min(Caret.P, Story.Count - 1)];
        public bool HasSel => Anchor != Caret || Extra.Count > 0;
        public Pos SelA => Anchor < Caret ? Anchor : Caret;
        public Pos SelB => Anchor < Caret ? Caret : Anchor;
        public bool Dirty => !ReferenceEquals(Doc, _saved);
        public void MarkSaved() => _saved = Doc;
        public void MarkDirty() => _saved = null;
        public bool Track => Doc.Set.Track || Doc.Set.Protect == "trackedChanges";
        private Rev NewRev() => new(Author, DateTime.Now);

        // ---- 状態の差し替え ----
        public void Load(Doc d) { Doc = d; _saved = d; _undo.Clear(); _redo.Clear(); StoryId = Doc.Main; Anchor = Caret = default; Extra = new(); Pending = null; EditPlaces.Clear(); Changed?.Invoke(); SelChanged?.Invoke(); }

        /// <param name="key">同じキーが続く間は 1 つの Undo にまとめる。</param>
        public bool Commit(Doc d, Pos caret, string action, string key = null, Pos? anchor = null, string story = null, bool force = false)
        {
            if (ReadOnly && !force) { Warn(L.T("editing_is_restricted_in_this_document")); return false; }
            if (Doc.Set.Protect is "readOnly" or "comments" or "forms" && !force) { Warn(L.T("the_document_is_protected_you_can")); return false; }
            var last = _undo.Count > 0 ? _undo[_undo.Count - 1] : null;
            bool merge = key != null && last != null && last.Key == key && (DateTime.Now - last.T).TotalSeconds < 3 && _redo.Count == 0;
            if (!merge) { _undo.Add(new Snap { D = Doc, S = StoryId, A = Anchor, C = Caret, Key = key, T = DateTime.Now }); if (_undo.Count > 300) _undo.RemoveAt(0); }
            else last.T = DateTime.Now;
            _redo.Clear();
            SetState(d, story ?? StoryId, anchor ?? caret, caret);
            LastAction = action;
            if (EditPlaces.Count == 0 || EditPlaces[0].P.P != caret.P || EditPlaces[0].S != StoryId) { EditPlaces.Insert(0, (StoryId, caret)); if (EditPlaces.Count > 4) EditPlaces.RemoveAt(4); }
            return true;
        }
        private void SetState(Doc d, string story, Pos a, Pos c)
        {
            Doc = d; StoryId = d[story] == null ? Doc.Main : story;
            Anchor = Story.Clamp(a); Caret = Story.Clamp(c); Extra = new(); Pending = null;
            Changed?.Invoke(); SelChanged?.Invoke();
        }
        /// <summary>中で行った編集をまとめて 1 回の「元に戻す」にする（AI の write など）。</summary>
        public void Group(string action, Action a) { int n = _undo.Count; try { a(); } finally { if (_undo.Count > n + 1) _undo.RemoveRange(n + 1, _undo.Count - n - 1); if (_undo.Count > n) { LastAction = action; _undo[_undo.Count - 1].Key = null; } } }
        public bool CanUndo => _undo.Count > 0;
        public bool CanRedo => _redo.Count > 0;
        public void Undo() => Step(_undo, _redo);
        public void Redo() => Step(_redo, _undo);
        private void Step(List<Snap> from, List<Snap> to)
        {
            if (from.Count == 0) return;
            var s = from[from.Count - 1]; from.RemoveAt(from.Count - 1);
            to.Add(new Snap { D = Doc, S = StoryId, A = Anchor, C = Caret, T = DateTime.Now });
            SetState(s.D, s.S, s.A, s.C);
        }

        /// <summary>IME の変換中表示など、Undo に残さない一時的な差し替え。</summary>
        public void Preview(Doc d, Pos caret) { Doc = d; Anchor = Caret = Story.Clamp(caret); Extra = new(); Changed?.Invoke(); SelChanged?.Invoke(); }

        public void Select(Pos a, Pos c, bool keepExtra = false) { if (_undo.Count > 0) _undo[_undo.Count - 1].Key = null; Anchor = Story.Clamp(a); Caret = Story.Clamp(c); if (!keepExtra) Extra = new(); Pending = null; SelChanged?.Invoke(); }
        public void AddRange(Pos a, Pos b) { if (Anchor != Caret) Extra.Add((SelA, SelB)); Select(a, b, true); }
        public void SetExtra(List<(Pos, Pos)> l) { Extra = l; SelChanged?.Invoke(); }
        public void Enter(string story, Pos p) { if (Doc[story] == null) return; StoryId = story; Select(p, p); }
        public void SelectAll() => Select(new Pos(0, 0), Story.End);

        // ---- 選択範囲の展開 ----
        public bool CellSel(out CellRef a, out CellRef b) { a = b = null; return Extra.Count == 0 && Anchor != Caret && Story.CommonTable(Anchor, Caret, out a, out b); }
        public IEnumerable<CellRef> SelCells()
        {
            if (CellSel(out var a, out var b))
            {
                Story.Rect(a, b, out int r0, out int r1, out int g0, out int g1);
                var seen = new HashSet<(int, int)>();
                foreach (var f in Story.Flat)
                {
                    var c = f.Cell; while (c != null && c.T != a.T) c = c.Parent;
                    if (c == null || c.R < r0 || c.R > r1 || !seen.Add((c.R, c.C))) continue;
                    int g = c.T.GridCol(c.R, c.C); if (g + c.Cell.F.Span - 1 >= g0 && g <= g1) yield return c;
                }
            }
            else if (Ref.Cell != null) yield return Ref.Cell;
        }
        public List<(Pos A, Pos B)> Ranges()
        {
            if (Extra.Count > 0) { var l = new List<(Pos, Pos)>(Extra); if (Anchor != Caret) l.Add((SelA, SelB)); return l.OrderBy(x => x.Item1).ToList(); }
            if (CellSel(out _, out _)) return SelCells().Select(c => (new Pos(c.First, 0), new Pos(c.Last, Story[c.Last].Len))).ToList();
            return new() { (SelA, SelB) };
        }
        public string SelText => string.Join("\r\n", Ranges().Select(r => Story.Text(r.A, r.B)));

        private Story MapSel(Story s, Func<Run, Run> f, bool marks = true)
        {
            foreach (var (a, b) in Ranges())
                s = s.MapParas(a.P, b.P, (p, i) =>
                {
                    int x = i == a.P ? a.O : 0, y = i == b.P ? b.O : p.Len;
                    var np = p.MapRuns(x, y, f);
                    if (marks && y == p.Len && (i < b.P || x == 0)) np = np.With(f(new Run("x", p.MarkF)).F);
                    return np;
                });
            return s;
        }
        private Story MapSelParas(Func<Paragraph, int, Paragraph> f) { var s = Story; foreach (var (a, b) in Ranges()) s = s.MapParas(a.P, b.P, f); return s; }

        // ---- 文字書式 ----
        /// <summary>キャレット位置・選択先頭の、継承を解決した書式。</summary>
        public CharFmt CurFmt()
        {
            var r = Story.Clamp(SelA); var p = Story[r.P];
            var direct = Pending ?? (HasSel && r.O < p.Len ? p.RunAt(r.O, out _).F : p.FmtAt(r.O));
            return Doc.Styles.Resolve(p.F.Style).C.Over(Doc.Styles.ResolveChar(direct.Style)).Over(direct);
        }
        public ParaFmt CurPara() => Doc.Styles.Resolve(Para.F.Style).P.Over(Para.F);
        public CharFmt TypingFmt()
        {
            if (Pending != null) return Track ? Pending with { Ins = NewRev() } : Pending;
            var p = Para; var f = p.FmtAt(Caret.O);
            var next = Caret.O < p.Len ? p.RunAt(Caret.O, out _).F : null;
            if (f.Link != null && next?.Link != f.Link) f = f with { Link = null, Style = f.Style == "Hyperlink" ? null : f.Style };
            if (f.Comments != null && next?.Comments != f.Comments) f = f with { Comments = null };
            if (f.Bookmarks != null && next?.Bookmarks != f.Bookmarks) f = f with { Bookmarks = null };
            if (f.Style is "FootnoteReference" or "EndnoteReference") f = f with { Style = null };
            return f with { Del = null, Ins = Track ? NewRev() : null, Old = null, OldRev = null };
        }
        public void ApplyChar(Func<CharFmt, CharFmt> f, string action = null, string key = null)
        {
            action ??= L.T("format");
            Repeat = () => ApplyChar(f, action);
            if (!HasSel)
            {
                // Word と同じく、単語の途中なら単語全体に適用する
                var p = Para; int a = WordLeft(p.Text, Caret.O, false), b = WordRight(p.Text, Caret.O, false);
                if (a < Caret.O && b > Caret.O && p.Len > 0 && IsWord(p.Text[Caret.O]) && IsWord(p.Text[Caret.O - 1]) && !IsCjk(p.Text[Caret.O]))
                {
                    Commit(Doc.With(StoryId, Story.SetPara(Caret.P, p.MapRuns(a, b, r => r.With(Tracked(r.F, f))))), Caret, action, key); return;
                }
                if (p.Len == 0) { Commit(Doc.With(StoryId, Story.SetPara(Caret.P, p.With(f(p.MarkF)))), Caret, action, key); return; }
                Pending = f(TypingFmt()) with { Ins = null }; SelChanged?.Invoke(); return;
            }
            var (an, ca, ex) = (Anchor, Caret, Extra);
            if (Commit(Doc.With(StoryId, MapSel(Story, r => r.With(Tracked(r.F, f)))), ca, action, key, an) && ex.Count > 0) SetExtra(ex);
        }
        private CharFmt Tracked(CharFmt o, Func<CharFmt, CharFmt> f)
        {
            var n = f(o);
            return Track && o.Ins == null && !n.Equals(o) ? n with { Old = o.Old ?? o.LookOnly(), OldRev = NewRev() } : n;
        }
        public void Toggle(Func<CharFmt, bool?> get, Func<CharFmt, bool?, CharFmt> set, string action) { bool on = get(CurFmt()) == true; ApplyChar(c => set(c, !on), action); }
        public void ToggleUnderline(string kind) { bool on = CurFmt().Underline == kind; ApplyChar(c => c with { Underline = on ? "none" : kind }, L.T("underline")); }
        public void ToggleVAlign(string kind) { bool on = CurFmt().VAlign == kind; ApplyChar(c => c with { VAlign = on ? "baseline" : kind }, kind == "superscript" ? L.T("superscript") : L.T("subscript")); }
        public static readonly double[] Sizes = { 8, 9, 10, 10.5, 11, 12, 14, 16, 18, 20, 22, 24, 26, 28, 36, 48, 72 };
        public void StepSize(int d)
        {
            double cur(CharFmt c) => c.Size ?? CurFmt().Size ?? 10.5;
            ApplyChar(c => { double s = cur(c); double n = d > 0 ? (s >= 72 ? Math.Floor(s / 10) * 10 + 10 : Sizes.First(x => x > s)) : s > 80 ? Math.Ceiling(s / 10) * 10 - 10 : s <= 8 ? Math.Max(1, s - 1) : Sizes.Last(x => x < s); return c with { Size = n }; }, L.T("size"));
        }
        public void AddSize(double d) => ApplyChar(c => c with { Size = Math.Max(1, Math.Min(1638, (c.Size ?? CurFmt().Size ?? 10.5) + d)) }, L.T("size"));
        public void ClearFmt()
        {
            if (HasSel) { var s = MapSel(Story, r => r.With(r.F.ClearLook())); s = new Func<Story>(() => { foreach (var (a, b) in Ranges()) s = s.MapParas(a.P, b.P, (p, i) => a.P != b.P || (a.O == 0 && b.O == p.Len) ? p.With(new ParaFmt { Region = p.F.Region, Marks = p.F.Marks }) : p); return s; })(); Commit(Doc.With(StoryId, s), Caret, L.T("clear_formatting"), null, Anchor); }
            else Commit(Doc.With(StoryId, Story.SetPara(Caret.P, Para.With(new ParaFmt { Region = Para.F.Region, Marks = Para.F.Marks }))), Caret, L.T("clear_formatting"));
        }
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int LCMapStringEx(string locale, uint flags, string src, int srcLen, [System.Runtime.InteropServices.Out] char[] dest, int destLen, IntPtr ver, IntPtr res, IntPtr param);
        /// <summary>中国語の簡体字と繁体字を Windows の変換表で入れ替える。字数は変わらない。</summary>
        public static string Chinese(string t, bool toSimplified)
        {
            if (string.IsNullOrEmpty(t)) return t; uint fl = toSimplified ? 0x02000000u : 0x04000000u; var buf = new char[t.Length];
            int n = LCMapStringEx("zh-CN", fl, t, t.Length, buf, buf.Length, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); return n == t.Length ? new string(buf, 0, n) : t;
        }
        public void ChangeCase(string mode)
        {
            if (!HasSel) { var p = Para; int a = WordLeft(p.Text, Caret.O, false), b = WordRight(p.Text, Caret.O, false); if (a == b) return; Select(new Pos(Caret.P, a), new Pos(Caret.P, b)); }
            if (mode == "cycle") { var t = SelText; mode = t == t.ToUpperInvariant() && t.Any(char.IsLetter) ? "lower" : t == t.ToLowerInvariant() ? "title" : "upper"; }
            bool startW = true;
            string conv(string t) => mode switch
            {
                "upper" => t.ToUpperInvariant(),
                "lower" => t.ToLowerInvariant(),
                "toggle" => string.Concat(t.Select(c => char.IsUpper(c) ? char.ToLowerInvariant(c) : char.ToUpperInvariant(c))),
                "title" => string.Concat(t.Select(c => { var r = startW ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c); startW = !char.IsLetterOrDigit(c) && c != '\''; return r; })),
                "sentence" => string.Concat(t.Select(c => { var r = startW && char.IsLetter(c) ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c); if (char.IsLetter(c)) startW = false; else if (c is '.' or '!' or '?' or '。') startW = true; return r; })),
                "full" => Width(t, true),
                "half" => Width(t, false),
                "hira" => string.Concat(t.Select(c => c is >= 'ァ' and <= 'ヶ' ? (char)(c - 0x60) : c)),
                "kata" => string.Concat(t.Select(c => c is >= 'ぁ' and <= 'ゖ' ? (char)(c + 0x60) : c)),
                "simp" => Chinese(t, true),
                "trad" => Chinese(t, false),
                _ => t
            };
            var d = Doc; int delta = 0; var rs = Ranges();
            var s = Story;
            foreach (var (a, b) in rs) s = s.MapParas(a.P, b.P, (p, i) => { startW = true; int x = i == a.P ? a.O : 0, y = i == b.P ? b.O : p.Len; int before = p.Len; var np = p.MapRuns(x, y, r => r.Obj != null ? r : new Run(conv(r.Text), r.F)); if (i == b.P) delta = np.Len - before; return np; });
            bool fwd = Anchor <= Caret; var end = new Pos(SelB.P, SelB.O + delta); var st = SelA;
            Commit(d.With(StoryId, s), fwd ? end : st, L.T("change_case"), null, fwd ? st : end);
        }
        public static string Width(string t, bool full) => Microsoft.VisualBasic.Strings.StrConv(t, full ? Microsoft.VisualBasic.VbStrConv.Wide : Microsoft.VisualBasic.VbStrConv.Narrow, 0x411);

        // ---- 段落書式 ----
        public void ApplyPara(Func<ParaFmt, ParaFmt> f, string action = null) { action ??= L.T("paragraph_format"); Repeat = () => ApplyPara(f, action); Commit(Doc.With(StoryId, MapSelParas((p, _) => p.With(f(p.F)))), Caret, action, null, Anchor); }
        public void SetStyle(string id)
        {
            var st = Doc.Styles[id]; if (st == null) return;
            Repeat = () => SetStyle(id);
            if (st.Type == "character") { ApplyChar(c => new CharFmt { Style = id }.Meta(c), L.T("style")); return; }
            Commit(Doc.With(StoryId, MapSelParas((p, _) =>
            {
                var keep = new ParaFmt { Style = id == Doc.Styles.DefaultPara ? null : id, Region = p.F.Region, Marks = p.F.Marks, Num = st.P.Num == null && id == "ListParagraph" ? p.F.Num : null, Lvl = id == "ListParagraph" ? p.F.Lvl : null };
                return p.With(keep);
            })), Caret, L.T("style"), null, Anchor);
        }
        public void UpdateStyleFromSel(string id)
        {
            var st = Doc.Styles[id]; if (st == null) return; var p = Para; var f = (HasSel ? p.RunAt(Math.Min(SelA.O, Math.Max(0, p.Len - 1)), out _)?.F : p.FmtAt(Caret.O)) ?? p.MarkF;
            var ns = st with { C = st.C.Over(f.LookOnly() with { Style = null }), P = st.Type == "paragraph" ? st.P.Over(p.F with { Style = null, Region = null, Marks = null, Num = null, Lvl = null }) : st.P };
            Commit(Doc.With(Doc.Styles.With(ns)), Caret, L.T("update_style"), null, Anchor);
        }
        public void Indent(int dir)
        {
            double step = 21;
            Commit(Doc.With(StoryId, MapSelParas((p, i) =>
            {
                int? num = p.F.Num ?? Doc.Styles.Resolve(p.F.Style).P.Num;
                if (num is > 0) { int lv = Math.Max(0, Math.Min(8, (p.F.Lvl ?? 0) + dir)); return p.With(p.F with { Lvl = lv, IndL = null, First = null }); }
                double cur = p.F.IndL ?? Doc.Styles.Resolve(p.F.Style).P.IndL ?? 0;
                return p.With(p.F with { IndL = Math.Max(0, (dir > 0 ? Math.Floor(cur / step + 0.01) + 1 : Math.Ceiling(cur / step - 0.01) - 1) * step) });
            })), Caret, L.T("indent"), null, Anchor);
        }
        public void Hanging(int dir) => ApplyPara(f => { double l = f.IndL ?? 0, h = f.First ?? 0; double nl = Math.Max(0, l + 21 * dir); return f with { IndL = nl, First = nl == 0 ? 0 : Math.Min(0, h - 21 * dir) }; }, L.T("hanging_indent"));
        public void SetList(NumLevel[] lv)
        {
            if (lv == null) { Commit(Doc.With(StoryId, MapSelParas((p, _) => p.With(p.F with { Num = Doc.Styles.Resolve(p.F.Style).P.Num is > 0 ? 0 : null, Lvl = null, IndL = null, First = null, Style = p.F.Style == "ListParagraph" ? null : p.F.Style }))), Caret, L.T("remove_bullets"), null, Anchor); return; }
            // 直前の段落が同じ種類のリストなら番号を続ける
            int id = 0; var nums = Doc.Nums; int first = SelA.P;
            for (int i = first - 1; i >= Math.Max(0, first - 1); i--) if (Story[i].F.Num is > 0 and int n && Same(nums[n]?.Levels, lv)) id = n;
            if (id == 0) nums = nums.Add(lv, out id);
            bool heads = lv.Any(l => l.PStyle != null);
            var d = Doc.With(nums);
            if (heads)
            {
                var st = d.Styles; for (int i = 0; i < 9; i++) if (st[lv[i].PStyle] is { } s) st = st.With(s with { P = s.P with { Num = id, Lvl = i, IndL = lv[i].IndL, First = -lv[i].Hang } });
                d = d.With(st); Commit(d, Caret, L.T("outline_numbering"), null, Anchor); return;
            }
            Commit(d.With(StoryId, MapSelParas((p, _) => p.With(p.F with { Num = id, Lvl = p.F.Lvl ?? 0, IndL = null, First = null, Style = p.F.Style ?? "ListParagraph" }))), Caret, L.T("list"), null, Anchor);
        }
        private static bool Same(NumLevel[] a, NumLevel[] b) => a != null && b != null && a.Length > 0 && b.Length > 0 && a[0].Fmt == b[0].Fmt && a[0].Text == b[0].Text;
        public void ToggleList(NumLevel[] lv)
        {
            var cur = Doc.Nums.Level(CurPara().Num, 0);
            SetList(CurPara().Num is > 0 && cur != null && (cur.Fmt == "bullet") == (lv[0].Fmt == "bullet") ? null : lv);
        }
        public void RestartList(int? at)
        {
            if (CurPara().Num is not > 0) return; int old = CurPara().Num.Value; int from = Caret.P;
            if (at is int v) { var nums = Doc.Nums.Continue(old, v, out int id); Commit(Doc.With(nums).With(StoryId, Story.MapParas(from, Story.Count - 1, (p, _) => p.F.Num == old ? p.With(p.F with { Num = id }) : p)), Caret, L.T("restart_numbering")); }
            else { int prev = 0; for (int i = from - 1; i >= 0 && prev == 0; i--) if (Story[i].F.Num is > 0 and int n && n != old && Same(Doc.Nums[n]?.Levels, Doc.Nums[old]?.Levels)) prev = n; if (prev > 0) Commit(Doc.With(StoryId, Story.MapParas(from, Story.Count - 1, (p, _) => p.F.Num == old ? p.With(p.F with { Num = prev }) : p)), Caret, L.T("number_automatically")); }
        }
        public void MoveParas(int dir)
        {
            if (Story.Flat[SelA.P].Cell is { } cr && Story.SameCell(cr, Story.Flat[SelB.P].Cell)) { MoveRow(dir); return; }
            var a = Story.Flat[SelA.P]; var b = Story.Flat[SelB.P]; if (a.Cell != null || b.Cell != null) return;
            var bl = Story.Blocks; int i0 = a.Idx, i1 = b.Idx; int other = dir < 0 ? i0 - 1 : i1 + 1; if (other < 0 || other >= bl.Length) return;
            var l = bl.ToList(); var o = l[other]; l.RemoveAt(other); l.Insert(dir < 0 ? i1 : i0, o);
            int n = Story.CountParas(o) * dir; Commit(Doc.With(StoryId, new Story(l.ToArray())), new Pos(Caret.P + n, Caret.O), L.T("move_paragraph"), null, new Pos(Anchor.P + n, Anchor.O));
        }
        public void SortParas(bool desc, string kind, bool header)
        {
            if (CellSel(out _, out _) || Ref.Cell != null) { SortTable(desc, kind, header); return; }
            int a = SelA.P, b = SelB.P; if (a == b) { a = 0; b = Story.Count - 1; while (b > a && Story[b].Len == 0) b--; }
            if (Story.Flat.Skip(a).Take(b - a + 1).Any(f => f.Cell != null)) return; if (header) a++;
            int i0 = Story.Flat[a].Idx, n = b - a + 1;
            var l = Story.Blocks.Skip(i0).Take(n).Cast<Paragraph>(); var sorted = SortBy(l, p => p.PlainText, desc, kind).Cast<Block>();
            Commit(Doc.With(StoryId, new Story(Story.Splice(Story.Blocks, i0, n, sorted))), new Pos(b, 0), L.T("sort"), null, new Pos(a, 0));
        }
        internal static IEnumerable<T> SortBy<T>(IEnumerable<T> l, Func<T, string> key, bool desc, string kind)
        {
            static double num(string s) => double.TryParse(Regex.Match(Width(s, false).Replace(",", ""), @"-?\d+(\.\d+)?").Value, out double d) ? d : double.MaxValue;
            static DateTime date(string s) => DateTime.TryParse(s, out var d) ? d : DateTime.MaxValue;
            if (kind == "number") return desc ? l.OrderByDescending(x => num(key(x))) : l.OrderBy(x => num(key(x)));
            if (kind == "date") return desc ? l.OrderByDescending(x => date(key(x))) : l.OrderBy(x => date(key(x)));
            var cmp = StringComparer.Create(new System.Globalization.CultureInfo(kind == "stroke" ? "ja-JP_unihan" : "ja-JP"), true);
            return desc ? l.OrderByDescending(key, cmp) : l.OrderBy(key, cmp);
        }

        // ---- 入力 ----
        private (Doc D, Pos P) Deleted()
        {
            if (!HasSel) return (Doc, Caret);
            var s = Story; var rs = Ranges(); bool cells = CellSel(out _, out _);
            if (Track) { foreach (var (a, b) in rs) s = MarkDeleted(s, a, b, NewRev()); return (Doc.With(StoryId, s), rs[0].A); }
            for (int i = rs.Count - 1; i >= 0; i--) s = s.Delete(rs[i].A, rs[i].B);
            return (Doc.With(StoryId, s), cells ? s.Clamp(rs[0].A) : rs[0].A);
        }
        internal static Story MarkDeleted(Story s, Pos a, Pos b, Rev rev) => s.MapParas(a.P, b.P, (p, i) =>
        {
            int x = i == a.P ? a.O : 0, y = i == b.P ? b.O : p.Len;
            var np = p.MapRuns(x, y, r => r.F.Ins?.Author == rev.Author ? null : r.F.Del != null ? r : r.With(r.F with { Del = rev }));
            return i < b.P && np.MarkF.Del == null ? np.With(np.MarkF with { Del = rev }) : np;
        });

        /// <summary>マクロの記録用。打った文字を受け取る。</summary>
        public static Action<string> Typed;
        /// <summary>改行文字で段落を分けずに入れる（任意指定の行区切り）。</summary>
        public void InsertText2(string t) => InsertText(t, null, true);
        public void InsertText(string t, string key = "type", bool raw = false)
        {
            if (string.IsNullOrEmpty(t)) return; if (key == "type") Typed?.Invoke(t);
            var f = TypingFmt();
            if (HasSel) { var r = Story[SelA.P]; f = (SelA.O < r.Len ? r.RunAt(SelA.O, out _).F : f) with { Del = null, Ins = Track ? NewRev() : null, Old = null, OldRev = null }; }
            var (d, p) = Deleted(); var st = d[StoryId];
            if (!raw && (t.IndexOf('\n') >= 0 || t.IndexOf('\r') >= 0))
            {
                var pf = st[p.P].F; var ns = st.Insert(p, Frag.Text(t, pf, f).Blocks, out var e);
                Commit(d.With(StoryId, ns), e, L.T("typing")); return;
            }
            var para = st[p.P];
            // 変更履歴で消した文字の後ろに入れる
            if (Track) while (p.O < para.Len && para.RunAt(p.O, out _).F.Del != null && HasSel) p = new Pos(p.P, p.O + 1);
            int over = Overtype && !HasSel ? Math.Min(t.Length, para.Len - p.O) : 0;
            para = para.Splice(p.O, p.O + over, new[] { new Run(t, f) });
            Commit(d.With(StoryId, st.SetPara(p.P, para)), new Pos(p.P, p.O + t.Length), L.T("typing"), key);
            if (key == "type") Auto.AfterType(this, t);
        }
        public void InsertObj(InlineObj o, string action, CharFmt f = null, Func<Doc, Doc> more = null)
        {
            var tf = f != null ? (Track ? f with { Ins = NewRev() } : f) : TypingFmt(); var (d, p) = Deleted(); if (more != null) d = more(d); var st = d[StoryId];
            Commit(d.With(StoryId, st.SetPara(p.P, st[p.P].Splice(p.O, p.O, new[] { new Run(o, tf) }))), new Pos(p.P, p.O + 1), action);
        }
        public void InsertBlocks(Block[] b, string action, Func<Doc, Doc> more = null)
        {
            var (d, p) = Deleted(); if (more != null) d = more(d);
            var ns = d[StoryId].Insert(p, b, out var e); Commit(d.With(StoryId, ns), e, action);
        }
        public void NewPara()
        {
            if (!HasSel && Auto.BeforeEnter(this)) return;
            var tf = TypingFmt(); var (d, p) = Deleted(); var st = d[StoryId]; var para = st[p.P];
            if (para.Len == 0 && !HasSel && para.F.Num is > 0)
            {
                if (para.F.Lvl is > 0) { Indent(-1); return; }
                SetList(null); return;
            }
            var style = d.Styles[para.F.Style]; bool atEnd = p.O == para.Len && p.O > 0;
            var f2 = para.F with { PageBreakBefore = null, DropCap = null, Marks = null }; var m2 = para.MarkF;
            if (atEnd && style?.Next != null && style.Next != style.Id) { f2 = new ParaFmt { Style = style.Next == d.Styles.DefaultPara ? null : style.Next }; m2 = CharFmt.Empty; }
            else if (atEnd) m2 = tf with { Ins = null };
            m2 = m2 with { Del = null, Ins = null, Link = null, Comments = null, Bookmarks = null };
            var mark1 = Track ? m2 with { Ins = NewRev() } : para.MarkF;
            var p1 = new Paragraph(para.Slice(0, p.O).ToArray(), para.F, mark1);
            var p2 = new Paragraph(para.Slice(p.O, para.Len).ToArray(), f2, p.O == para.Len ? m2 : para.MarkF, para.Sect);
            var fr = st.Flat[p.P];
            Commit(d.With(StoryId, st.Update(fr.Cell, bl => Story.Splice(bl, fr.Idx, 1, new Block[] { p1, p2 }))), new Pos(p.P + 1, 0), L.T("new_paragraph"), "enter");
        }

        public void Backspace(bool word = false)
        {
            if (HasSel) { DeleteSel(); return; }
            var p = Para;
            if (Caret.O == 0)
            {
                if (p.F.Num is > 0 || (CurPara().Num is > 0)) { SetList(null); return; }
                if ((p.F.First ?? 0) > 0) { ApplyPara(f => f with { First = null }); return; }
                if ((p.F.IndL ?? 0) > 0 && p.F.Style != "ListParagraph") { Indent(-1); return; }
                if (Caret.P == 0 || !Story.SameCell(Story.Flat[Caret.P - 1].Cell, Ref.Cell)) return;
                Range(new Pos(Caret.P - 1, Story[Caret.P - 1].Len), Caret, "back"); return;
            }
            int o = word ? WordLeft(p.Text, Caret.O) : Prev(p.Text, Caret.O);
            Range(new Pos(Caret.P, o), Caret, "back");
        }
        public void DeleteFwd(bool word = false)
        {
            if (HasSel) { DeleteSel(); return; }
            var p = Para;
            if (Caret.O == p.Len)
            {
                if (Caret.P + 1 >= Story.Count || !Story.SameCell(Story.Flat[Caret.P + 1].Cell, Ref.Cell)) return;
                Range(Caret, new Pos(Caret.P + 1, 0), "del"); return;
            }
            Range(Caret, new Pos(Caret.P, word ? WordRight(p.Text, Caret.O) : Next(p.Text, Caret.O)), "del");
        }
        private void Range(Pos a, Pos b, string key)
        {
            bool sameLevel = Story.SameCell(Story.Flat[a.P].Cell, Story.Flat[b.P].Cell) && Story.Flat[b.P].Idx - Story.Flat[a.P].Idx == b.P - a.P; if (!sameLevel) return;
            var s = Track ? MarkDeleted(Story, a, b, NewRev()) : Story.Delete(a, b);
            var at = Track && key == "del" ? b : a;
            Commit(Doc.With(StoryId, s), at, L.T("delete"), key);
        }
        public void DeleteSel() { if (!HasSel) return; var (d, p) = Deleted(); Commit(d, p, L.T("delete")); }
        public void Replace(Pos a, Pos b, string t)
        {
            var f = a.O < Story[a.P].Len ? Story[a.P].RunAt(a.O, out _).F : Story[a.P].FmtAt(a.O); Select(a, b);
            if (t.Length == 0) { DeleteSel(); return; }
            Pending = f; InsertText(t, null);
        }

        // ---- 断片の出し入れ ----
        public Frag CopyFrag()
        {
            if (!HasSel) return null;
            var l = new List<Block>(); if (Extra.Count == 0) l.AddRange(Story.Extract(SelA, SelB)); else foreach (var (a, b) in Ranges()) l.AddRange(Story.Extract(a, b));
            return new Frag { Blocks = l.ToArray(), Src = Doc };
        }
        public void Paste(Frag f, string mode = "source", string action = null)
        {
            action ??= L.T("paste");
            if (f == null || f.Blocks.Length == 0) return;
            if (mode == "text") { var s = new Story(f.Blocks); InsertText(s.Text(default, s.End).TrimEnd('\r', '\n'), null); return; }
            var b = f.Blocks; var (d, p) = Deleted();
            // 表のセル範囲 → 表の中への貼り付け
            if (b.Length == 1 && b[0] is Table src && d[StoryId].Flat[p.P].Cell is { } cr && Story.SameCell(cr, Ref.Cell)) { b = Import(ref d, f); var nt = OverlayCells(cr.T, cr.R, cr.C, (Table)b[0]); Commit(d.With(StoryId, d[StoryId].UpdateTable(cr, _ => nt)), p, action); return; }
            b = Import(ref d, f);
            if (mode == "merge") { var tf = TypingFmt(); b = MapRuns(b, r => r.With(new CharFmt { Bold = r.F.Bold, Italic = r.F.Italic, Underline = r.F.Underline, Link = r.F.Link, VAlign = r.F.VAlign }.Over(null) is var k ? tf.Over(k) : tf)); b = new Story(b).MapParas(0, int.MaxValue, (q, _) => q.With(new ParaFmt { Num = q.F.Num, Lvl = q.F.Lvl, Style = q.F.Num is > 0 ? "ListParagraph" : null })).Blocks.Take(b.Length).ToArray(); }
            if (Track) { var rv = NewRev(); b = MapRuns(b, r => r.With(r.F with { Ins = rv, Del = null })); }
            var ns = d[StoryId].Insert(p, b, out var e); Commit(d.With(StoryId, ns), e, action);
        }
        public static Block[] MapRuns(Block[] b, Func<Run, Run> f)
        {
            Block m(Block x) => x is Paragraph p ? new Paragraph(p.Runs.Select(f).Where(r => r != null).ToArray(), p.F, p.MarkF, p.Sect) : x is Table t ? t.With(t.Rows.Select(r => r.With(r.Cells.Select(c => c.With(c.Blocks.Select(m).ToArray())).ToArray())).ToArray()) : x;
            return b.Select(m).ToArray();
        }
        /// <summary>別の場所の断片を取り込み、脚注・テキストボックス・番号・スタイルの参照を付け替える。</summary>
        public static Block[] Import(ref Doc d, Frag f)
        {
            if (f.Src == null) return f.Blocks;
            var doc = d; var nmap = new Dictionary<int, int>(); bool other = f.Src.Styles != d.Styles;
            string story(string id, string prefix) { if (id == null || f.Src[id] == null) return id; string nid = doc.NewId(prefix); doc = doc.With(nid, f.Src[id]); var inner = fix(f.Src[id].Blocks); doc = doc.With(nid, new Story(inner)); return nid; }
            Block[] fix(Block[] b)
            {
                b = MapRuns(b, r =>
                {
                    var cf = r.F.Comments != null && f.Src != null && other ? r.F with { Comments = null } : r.F;
                    if (cf.Style != null && doc.Styles[cf.Style] == null && f.Src.Styles[cf.Style] is { } cs) doc = doc.With(doc.Styles.With(cs));
                    return r.Obj switch { NoteRef n => new Run(n with { Id = story(n.Id, n.End ? "en" : "fn") }, cf), ShapeObj { Story: { } } s => new Run(s with { Story = story(s.Story, "tb") }, cf), _ => ReferenceEquals(cf, r.F) ? r : r.With(cf) };
                });
                int n0 = b.Length;
                return new Story(b).MapParas(0, int.MaxValue, (p, _) =>
                {
                    var pf = p.F;
                    if (pf.Style != null && doc.Styles[pf.Style] == null) { if (f.Src.Styles[pf.Style] is { } ps) doc = doc.With(doc.Styles.With(ps)); else pf = pf with { Style = null }; }
                    if (pf.Num is > 0 and int n && !ReferenceEquals(f.Src.Nums, doc.Nums))
                    {
                        if (!nmap.TryGetValue(n, out int nn)) { var def = f.Src.Nums[n]; if (def == null) nn = 0; else if (!other && doc.Nums[n] != null) nn = n; else doc = doc.With(doc.Nums.Add(def.Levels, out nn)); nmap[n] = nn; }
                        pf = pf with { Num = nn == 0 ? null : nn };
                    }
                    if (pf.Marks != null) pf = pf with { Marks = null };
                    return ReferenceEquals(pf, p.F) ? p : p.With(pf);
                }).Blocks.Take(n0).ToArray();
            }
            var res = fix(f.Blocks); d = doc; return res;
        }

        // ---- 単語境界 ----
        public static bool IsCjk(char c) => c >= 0x2E80 && c <= 0x9FFF || c >= 0xF900 && c <= 0xFAFF || c >= 0xFF00 && c <= 0xFFEF || c >= 0xD840 && c <= 0xD87F || c >= 0x3000 && c <= 0x30FF;
        public static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '_' || char.IsSurrogate(c) || c == '々' || c == 'ー';
        private static int Kind(char c) => char.IsWhiteSpace(c) ? 0 : c is >= 'ぁ' and <= 'ゖ' ? 2 : c is >= 'ァ' and <= 'ヺ' or 'ー' ? 3 : c is >= '㐀' and <= '鿿' or '々' ? 4 : char.IsLetterOrDigit(c) || c == '_' || c == '\'' ? 1 : c == Run.ObjChar ? 6 : 5;
        public static int WordRight(string t, int o, bool spaces = true) { if (o >= t.Length) return t.Length; int k = Kind(t[o]); while (o < t.Length && Kind(t[o]) == k) o++; if (spaces) while (o < t.Length && t[o] == ' ') o++; return o; }
        public static int WordLeft(string t, int o, bool spaces = true) { if (spaces) while (o > 0 && t[o - 1] == ' ') o--; if (o == 0) return 0; int k = Kind(t[o - 1]); while (o > 0 && Kind(t[o - 1]) == k) o--; return o; }
        public static int Next(string t, int o) { if (o >= t.Length) return t.Length; o++; if (o < t.Length && char.IsLowSurrogate(t[o])) o++; while (o < t.Length && (char.GetUnicodeCategory(t[o]) is System.Globalization.UnicodeCategory.NonSpacingMark || t[o] == '️')) o++; return o; }
        public static int Prev(string t, int o) { if (o <= 0) return 0; o--; while (o > 0 && (char.GetUnicodeCategory(t[o]) is System.Globalization.UnicodeCategory.NonSpacingMark || t[o] == '️')) o--; if (o > 0 && char.IsLowSurrogate(t[o])) o--; return o; }

        public (Pos, Pos) WordAt(Pos p) { var t = Story[p.P].Text; if (t.Length == 0) return (p, p); int o = Math.Min(p.O, t.Length - 1); int k = Kind(t[o]); int a = o, b = o; while (a > 0 && Kind(t[a - 1]) == k) a--; while (b < t.Length && Kind(t[b]) == k) b++; return (new Pos(p.P, a), new Pos(p.P, b)); }
        public (Pos, Pos) SentenceAt(Pos p)
        {
            var t = Story[p.P].Text; int a = Math.Min(p.O, t.Length), b = a;
            static bool end(string s, int i) => s[i] is '。' or '！' or '？' || (s[i] is '.' or '!' or '?' && (i + 1 >= s.Length || s[i + 1] == ' '));
            while (a > 0 && !end(t, a - 1)) a--; while (b < t.Length && !end(t, b)) b++; if (b < t.Length) b++; while (b < t.Length && t[b] == ' ') b++;
            return (new Pos(p.P, a), new Pos(p.P, b));
        }
    }

    /// <summary>入力オートフォーマットとオートコレクト。</summary>
    public sealed class AutoFormat
    {
        public bool Lists = true, Links = true, Quotes = true, Rules = true, Capital = false, Enabled = true;
        public Dictionary<string, string> Words = new() { ["(c)"] = "©", ["(r)"] = "®", ["(tm)"] = "™", ["..."] = "…", ["-->"] = "→", ["<--"] = "←", ["==>"] = "⇒", ["teh"] = "the", ["recieve"] = "receive", ["adn"] = "and" };

        public void AfterType(Editor e, string t)
        {
            if (!Enabled || t.Length != 1) return; char c = t[0]; var p = e.Para; int o = e.Caret.O; string s = p.Text;
            if (Quotes && c is '"' or '\'' && Quotes)
            {
                bool open = o < 2 || char.IsWhiteSpace(s[o - 2]) || s[o - 2] is '(' or '[' or '{' or '「';
                Swap(e, o - 1, o, c == '"' ? (open ? "“" : "”") : open ? "‘" : "’"); return;
            }
            foreach (var kv in Words) if (!char.IsLetter(kv.Key[kv.Key.Length - 1]) && o >= kv.Key.Length && string.CompareOrdinal(s, o - kv.Key.Length, kv.Key, 0, kv.Key.Length) == 0) { Swap(e, o - kv.Key.Length, o, kv.Value); return; }
            if (c != ' ' && c != '　') return;
            string head = s.Substring(0, o - 1);
            if (Lists && p.F.Num is null or 0 && head.Length is > 0 and <= 4)
            {
                NumLevel[] lv = head switch
                {
                    "*" or "・" or "●" => Numbering.Bullets("●", "○", "■"),
                    "-" => Numbering.Bullets("–"),
                    ">" => Numbering.Bullets("➢"),
                    "1." or "１．" => Numbering.Numbers("decimal", "%1."),
                    "1)" => Numbering.Numbers("decimal", "%1)"),
                    "(1)" => Numbering.Numbers("decimal", "(%1)"),
                    "①" => Numbering.Numbers("decimalEnclosedCircle", "%1"),
                    "a." => Numbering.Numbers("lowerLetter", "%1."),
                    "a)" => Numbering.Numbers("lowerLetter", "%1)"),
                    "A." => Numbering.Numbers("upperLetter", "%1."),
                    "i." => Numbering.Numbers("lowerRoman", "%1."),
                    "I." => Numbering.Numbers("upperRoman", "%1."),
                    "ア." => Numbering.Numbers("aiueo", "%1."),
                    _ => null
                };
                if (lv != null) { e.Select(new Pos(e.Caret.P, 0), e.Caret); e.DeleteSel(); e.SetList(lv); return; }
            }
            int w = head.LastIndexOfAny(new[] { ' ', '　', '\t' }) + 1; string word = head.Substring(w);
            if (Words.TryGetValue(word, out var rep)) { Swap(e, w, o - 1, rep); return; }
            if (Links) Link(e, w, word);
            if (Capital && w == 0 && word.Length > 0 && char.IsLower(word[0])) Swap(e, 0, 1, char.ToUpperInvariant(word[0]).ToString());
        }
        private static void Link(Editor e, int w, string word)
        {
            if (!Regex.IsMatch(word, @"^(https?://|www\.)\S{3,}$|^[\w.+-]+@[\w-]+\.[\w.-]+$")) return;
            string url = word.Contains("://") ? word : word.Contains("@") && !word.StartsWith("www.") ? "mailto:" + word : "http://" + word;
            var p = e.Para; if (p.RunAt(w, out _)?.F.Link != null) return; var c = e.Caret;
            e.Commit(e.Doc.With(e.StoryId, e.Story.SetPara(c.P, p.MapRuns(w, w + word.Length, r => r.With(r.F with { Link = url, Style = "Hyperlink" })))), c, L.T("hyperlink"));
        }
        private static void Swap(Editor e, int a, int b, string t)
        {
            var c = e.Caret; var f = e.Para.RunAt(a, out _).F;
            e.Commit(e.Doc.With(e.StoryId, e.Story.SetPara(c.P, e.Para.Splice(a, b, new[] { new Run(t, f) }))), new Pos(c.P, c.O + t.Length - (b - a)), L.T("autocorrect"));
        }
        /// <summary>Enter 直前の自動処理。true なら通常の改段落をしない。</summary>
        public bool BeforeEnter(Editor e)
        {
            if (!Enabled) return false; var p = e.Para; string s = p.Text;
            if (Links && e.Caret.O == p.Len && p.Len > 0) { int w = s.LastIndexOfAny(new[] { ' ', '　', '\t' }) + 1; Link(e, w, s.Substring(w)); }
            if (Rules && e.Caret.O == p.Len && e.Caret.P > 0 is var _ && s is "---" or "===" or "***" or "___")
            {
                var b = new Border(s == "===" ? "double" : s == "***" ? "dotted" : "single", s == "___" ? 1.5 : 0.75, "auto");
                var fr = e.Ref; var np = new Paragraph(Paragraph.NoRuns, p.F with { Borders = new Borders { Bottom = b } }, p.MarkF);
                e.Commit(e.Doc.With(e.StoryId, e.Story.Update(fr.Cell, bl => Story.Splice(bl, fr.Idx, 1, new Block[] { np, new Paragraph(Paragraph.NoRuns, p.F, p.MarkF, p.Sect) }))), new Pos(e.Caret.P + 1, 0), L.T("borders")); return true;
            }
            return false;
        }
    }
}
