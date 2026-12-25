using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Karubun.Core;
using Karubun.Layout;
using Page = Karubun.Layout.Page;

namespace Karubun.UI
{
    /// <summary>ページ上の要素を、ページ座標への変換行列つきで平らにしたもの。</summary>
    public sealed class PageMap
    {
        public sealed class LineHit { public PLine L; public Matrix M; public bool HF; public double Top => L.Y; public double Bottom => L.Y + L.Line.H; }
        public sealed class CellHit { public PCell C; public Matrix M; }
        public sealed class ObjHit { public DrawObj O; public string Story; public int Para, Off; public Matrix M; public bool Inline; public double AX, AY; }
        public readonly List<LineHit> Lines = new(); public readonly List<CellHit> Cells = new(); public readonly List<ObjHit> Objs = new(); public readonly List<PItem> Src;

        public PageMap(Page p)
        {
            Src = p.HF; Walk(p.Items, p.S.Vertical ? new Matrix(0, 1, -1, 0, p.W, 0) : Matrix.Identity, false, p.S.Vertical); if (p.HF != null) Walk(p.HF, Matrix.Identity, true, false);
        }
        private void Walk(List<PItem> items, Matrix m, bool hf, bool vert)
        {
            foreach (var i in items)
                switch (i)
                {
                    case PLine l:
                        Lines.Add(new LineHit { L = l, M = m, HF = hf });
                        foreach (var s in l.Line.Segs) if (s.Box is DrawBox d) { var o = (DrawObj)d.Obj; Obj(o, l.Story, l.Para, s.Off, l.X + s.X + (d.W - o.W) / 2, l.Y + l.Line.Base - (s.F?.Raise ?? 0) - d.Asc + (d.Asc - o.H) / 2, d.Inner, m, hf, false, true, 0, 0); }
                        break;
                    case PCell c: Cells.Add(new CellHit { C = c, M = m }); break;
                    case PObj o: Obj(o.O, o.Story, o.Para, o.Off, o.X, o.Y, o.Inner, m, hf, vert, false, o.AX, o.AY); break;
                    case PRot t: { var r = new Matrix(0, 1, -1, 0, t.X, t.Y); r.Append(m); Walk(t.Items, r, hf, true); break; }
                }
        }
        private void Obj(DrawObj o, string story, int para, int off, double x, double y, List<PItem> inner, Matrix m, bool hf, bool vert, bool inline, double ax, double ay)
        {
            var k = Matrix.Identity; if (o.Rot != 0) k.RotateAt(o.Rot, o.W / 2, o.H / 2);
            if (vert) { k.Translate((o.H - o.W) / 2, (o.W - o.H) / 2); k.Append(new Matrix(0, -1, 1, 0, x, y + o.H)); } else k.Translate(x, y);
            k.Append(m); Objs.Add(new ObjHit { O = o, Story = story, Para = para, Off = off, M = k, Inline = inline, AX = ax, AY = ay });
            if (inner != null && o is ShapeObj s) { if (s.Vertical) { var v = new Matrix(0, 1, -1, 0, o.W, 0); v.Append(k); Walk(inner, v, hf, true); } else Walk(inner, k, hf, false); }
        }
    }

    /// <summary>文書の表示と直接操作（選択・入力・ドラッグ）。</summary>
    public sealed partial class EditorView : Grid
    {
        public readonly Editor Ed; public readonly Engine Eng = new(); public readonly Renderer Rd; private readonly Surface _sf; public readonly ScrollBar VS = new() { Orientation = Orientation.Vertical }, HS = new() { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed };
        private Engine.Result _done, _res; private IEnumerator<Page> _it; private readonly DispatcherTimer _blink; private bool _pumping;
        public List<Page> Pages { get; private set; } = new(); private Rect[] _rects = new Rect[0]; private double _cw, _ch;
        private double _zoom = 1; public int PerRow = 1; public bool Adjoin; /// <summary>ページを横 1 列に並べて、左右にめくる表示。</summary>
        public bool Side; private double _goal = double.NaN; private bool _eol; private bool _extend; public bool ExtendMode => _extend;
        public Action ViewChanged, LayoutDone, Painted; public string Tool; public Brush Desk = Ui.Desk;
        public List<(Pos A, Pos B)> Finds; public string FindStory = Doc.Main; public bool Fluid => Eng.Opt.Mode != "print"; public int CurPage { get; private set; }

        public EditorView(Editor ed)
        {
            Ed = ed; Rd = new Renderer { E = Eng }; _sf = new Surface(this); ColumnDefinitions.Add(new ColumnDefinition()); ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); RowDefinitions.Add(new RowDefinition()); RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Children.Add(_sf); Children.Add(VS); Children.Add(HS); SetColumn(VS, 1); SetRow(HS, 1); ClipToBounds = true; Background = Desk; Ui.Thin(VS); Ui.Thin(HS);
            VS.ValueChanged += (_, _) => Scrolled(); HS.ValueChanged += (_, _) => Scrolled(); _sf.SizeChanged += (_, _) => { if (Fluid) Relayout(); Place(); Scrolled(); };
            _blink = new DispatcherTimer(TimeSpan.FromMilliseconds(530), DispatcherPriority.Background, (_, _) => _sf.Blink(), Dispatcher) { IsEnabled = false };
            ed.Changed += Relayout; ed.SelChanged += SelMoved; Loaded += (_, _) => { if (_res == null) Relayout(); Attach(); }; Unloaded += (_, _) => _blink.Stop();
        }
        public void Detach() { Ed.Changed -= Relayout; Ed.SelChanged -= SelMoved; _blink.Stop(); Unhook(); }
        public new bool Focus() => _sf.Focus(); public bool HasFocus => _sf.IsKeyboardFocused; public FrameworkElement Area => _sf;
        public double Scale => _zoom * 96 / 72; public double Zoom { get => _zoom; set { SetZoom(value); } }
        public void SetZoom(double z, Point? at = null)
        {
            z = Math.Max(0.1, Math.Min(5, z)); if (Math.Abs(z - _zoom) < 0.0005) return; var c = at ?? new Point(_sf.ActualWidth / 2, _sf.ActualHeight / 2); double k = z / _zoom, oy = VS.Value + c.Y, ox = HS.Value + c.X - _cw / 2; _zoom = z; if (Fluid) Relayout(); Place(); VS.Value = oy * k - c.Y; HS.Value = ox * k + _cw / 2 - c.X; Scrolled(); ViewChanged?.Invoke();
        }
        public void Fit(string how) { if (Pages.Count == 0) return; var p = Pages[Math.Min(CurPage, Pages.Count - 1)]; double w = Math.Max(50, _sf.ActualWidth - 40), h = Math.Max(50, _sf.ActualHeight - 28), k = 72.0 / 96; double tw = p.S.W - p.S.Left - p.S.Right + 24; PerRow = how == "two" ? 2 : 1; Side = how == "side" && !Fluid; if (Side) _hs0 = false; SetZoom(how switch { "width" => w * k / p.W, "text" => w * k / tw, "two" or "side" => Math.Min((w - 14) * k / (p.W * 2), h * k / p.H), _ => Math.Min(w * k / p.W, h * k / p.H) }); Place(); Scrolled(); ShowCaret(); }

        // ---- 組版の進行 ----
        public void SetDark(bool on) { Rd.Dark = on; Desk = on ? Paint.Brush("17181B") : Ui.Desk; Background = Desk; Repaint(); }
        public void SetOpt(Action<LayoutOpt> f) { var o = Eng.Opt; var n = new LayoutOpt { Marks = o.Marks, FieldCodes = o.FieldCodes, MergeHi = o.MergeHi, Markup = o.Markup, Mode = o.Mode, WebWidth = o.WebWidth, OutlineLevel = o.OutlineLevel, NoHF = o.NoHF }; f(n); Eng.Opt = n; _sf.Purge(); Relayout(); ShowCaret(); ViewChanged?.Invoke(); }
        public void Repaint() { _sf.Purge(); _sf.Draw(); }
        private void Relayout()
        {
            if (_sf.ActualWidth < 10 && _res == null) return; if (Fluid) { double w = Math.Max(200, Math.Min(Eng.Opt.Mode == "web" ? 4000 : 900, _sf.ActualWidth / Scale - 2)); if (Math.Abs(w - Eng.Opt.WebWidth) > 0.5) { var o = Eng.Opt; Eng.Opt = new LayoutOpt { Marks = o.Marks, FieldCodes = o.FieldCodes, MergeHi = o.MergeHi, Markup = o.Markup, Mode = o.Mode, WebWidth = w, OutlineLevel = o.OutlineLevel, NoHF = o.NoHF }; } }
            _it?.Dispose(); _res = new Engine.Result(); _it = Eng.Run(Ed.Doc, _done, _res).GetEnumerator(); var old = Pages; int vis = LastVisible() + 1; var w0 = System.Diagnostics.Stopwatch.StartNew(); bool more = true;
            // 画面に見えている範囲とカーソルのあるページまでは待ち、残りは空き時間に組む
            while (more && (_res.Pages.Count <= vis && w0.ElapsedMilliseconds < 400 || _res.Pages.Count == 0 || (Ed.StoryId == Doc.Main && _res.Pages[_res.Pages.Count - 1].Last <= Ed.Caret.P && w0.ElapsedMilliseconds < 4000))) more = _it.MoveNext();
            if (!more) Finish(); else { Pages = _res.Pages.Concat(old.Skip(_res.Pages.Count)).ToList(); if (!_pumping) { _pumping = true; Dispatcher.BeginInvoke(new Action(Pump), DispatcherPriority.Background); } }
            Place(); _sf.Draw();
        }
        private void Pump() { _pumping = false; if (_it == null) return; var w = System.Diagnostics.Stopwatch.StartNew(); bool more = true; while (w.ElapsedMilliseconds < 12 && (more = _it.MoveNext())) { } if (!more) { Finish(); Place(); _sf.Draw(); } else { _pumping = true; Dispatcher.BeginInvoke(new Action(Pump), DispatcherPriority.ApplicationIdle); } }
        private void Finish() { _it = null; _res.Done = true; bool n = _done == null || _done.Pages.Count != _res.Pages.Count; if (n) foreach (var p in _res.Pages) p.HF = null; _done = _res; Pages = _res.Pages; if (n) _sf.Purge(); LayoutDone?.Invoke(); }
        public bool Busy => _it != null;
        /// <summary>印刷や書き出しの前に最後のページまで組む。</summary>
        public void Complete() { if (_res == null) Relayout(); if (_it == null) return; while (_it.MoveNext()) { } Finish(); Place(); _sf.Draw(); }

        private void Place()
        {
            double s = Scale, gap = Fluid || Adjoin ? 0 : 14, aw = _sf.ActualWidth, y = Fluid ? 0 : 12, x = 0, rowH = 0; int per = Side ? Math.Max(1, Pages.Count) : Math.Max(1, PerRow); if (!Side && PerRow == 0 && Pages.Count > 0) per = Math.Max(1, (int)((aw - 20) / (Pages[0].W * s + gap))); if (_rects.Length != Pages.Count) _rects = new Rect[Pages.Count]; double maxW = 0;
            for (int i = 0; i < Pages.Count; i += per) { double w = 0; for (int k = i; k < Math.Min(Pages.Count, i + per); k++) w += Pages[k].W * s + (k > i ? gap : 0); maxW = Math.Max(maxW, w); }
            _cw = Math.Max(aw, maxW + (Fluid ? 0 : 24)); for (int i = 0; i < Pages.Count; i += per) { double w = 0; rowH = 0; for (int k = i; k < Math.Min(Pages.Count, i + per); k++) w += Pages[k].W * s + (k > i ? gap : 0); x = (_cw - w) / 2; for (int k = i; k < Math.Min(Pages.Count, i + per); k++) { _rects[k] = new Rect(Math.Round(x), Math.Round(y), Pages[k].W * s, Pages[k].H * s); x += Pages[k].W * s + gap; rowH = Math.Max(rowH, Pages[k].H * s); } y += rowH + gap; }
            _ch = y + (Fluid ? 40 : 12); double vh = _sf.ActualHeight; VS.Maximum = Math.Max(0, _ch - vh); VS.ViewportSize = vh; VS.LargeChange = Math.Max(1, vh * 0.9); VS.SmallChange = 48; HS.Maximum = Math.Max(0, _cw - aw); HS.ViewportSize = aw; HS.LargeChange = aw; HS.SmallChange = 48; HS.Visibility = HS.Maximum > 1 ? Visibility.Visible : Visibility.Collapsed; if (HS.Maximum > 1 && _hs0 && !Side) { _hs0 = false; HS.Value = HS.Maximum / 2; }
            if (HS.Maximum <= 1) _hs0 = true;
        }
        private bool _hs0 = true;
        private void Scrolled() { int f = FirstVisible(); if (Pages.Count > 0) { int c = f; double best = -1; for (int i = f; i <= LastVisible() && i < Pages.Count; i++) { double h = Side ? Math.Min(_rects[i].Right, HS.Value + _sf.ActualWidth) - Math.Max(_rects[i].Left, HS.Value) : Math.Min(_rects[i].Bottom, VS.Value + _sf.ActualHeight) - Math.Max(_rects[i].Top, VS.Value); if (h > best + 1) { best = h; c = i; } } CurPage = c; } _sf.Draw(); ViewChanged?.Invoke(); }
        private int FirstVisible() { if (Side) { int f = 0; while (f + 1 < Math.Min(Pages.Count, _rects.Length) && _rects[f].Right < HS.Value) f++; return f; } int lo = 0, hi = Pages.Count - 1; while (lo < hi) { int m = (lo + hi) / 2; if (_rects[m].Bottom < VS.Value) lo = m + 1; else hi = m; } return Math.Max(0, lo); }
        private int LastVisible() { int i = FirstVisible(); while (i + 1 < Math.Min(Pages.Count, _rects.Length) && (Side ? _rects[i + 1].Left < HS.Value + _sf.ActualWidth : _rects[i + 1].Top < VS.Value + _sf.ActualHeight)) i++; return i; }
        /// <summary>横めくりで、左端のページを dir ページぶん送る。</summary>
        public void Flip(int dir) { if (!Side || Pages.Count == 0) return; int i = Math.Max(0, Math.Min(Pages.Count - 1, FirstVisible() + (_rects[FirstVisible()].Left < HS.Value - 2 && dir < 0 ? 0 : dir))); HS.Value = Math.Max(0, Math.Min(HS.Maximum, _rects[i].Left - 12)); }
        public Rect PageRect(int i) { if (i >= _rects.Length) return default; var r = _rects[i]; r.Offset(-HS.Value, -VS.Value); return r; }
        public Matrix PageMatrix(int i) { var r = PageRect(i); return new Matrix(Scale, 0, 0, Scale, r.X, r.Y); }

        // ---- 位置 ⇔ 座標 ----
        private static readonly ConditionalWeakTable<Page, PageMap> Maps = new();
        public PageMap Map(int i) { var p = Pages[i]; if (p.HF == null && Eng.Opt.Mode == "print") Eng.EnsureHF(p, Pages.Count); if (Maps.TryGetValue(p, out var m)) { if (ReferenceEquals(m.Src, p.HF)) return m; Maps.Remove(p); } m = new PageMap(p); Maps.Add(p, m); return m; }
        public bool Find(string story, Pos pos, out int page, out PageMap.LineHit hit)
        {
            hit = null; page = -1; IEnumerable<int> order; int n = Pages.Count;
            if (story == Doc.Main) { int lo = 0, hi = n - 1; while (lo < hi) { int m = (lo + hi) / 2; if (Pages[m].Last < pos.P) lo = m + 1; else hi = m; } order = Enumerable.Range(Math.Max(0, lo - 1), Math.Max(0, Math.Min(n, lo + 60) - Math.Max(0, lo - 1))); }
            else order = Enumerable.Range(0, n * 2 + 1).Select(k => _storyPage + (k % 2 == 0 ? k / 2 : -(k + 1) / 2)).Where(k => k >= 0 && k < n);
            bool any = false; int far = 0; foreach (int i in order) { if (any && ++far > 2) break; foreach (var h in Map(i).Lines) { if (h.L.Para != pos.P || h.L.Story != story) continue; any = true; var l = h.L.Line; bool last = h.L.L == h.L.PL.Lines.Length - 1; if (pos.O < l.Off || pos.O > l.End) continue; if (pos.O == l.End && !last && !(_eol && story == Ed.StoryId && pos == Ed.Caret && l.Off < l.End)) { if (hit == null) { hit = h; page = i; } continue; } hit = h; page = i; if (story != Doc.Main) _storyPage = i; return true; } if (hit != null && story != Doc.Main) break; }
            return hit != null;
        }
        private int _storyPage;
        private static (double X, double Y, double H) CaretBox(PageMap.LineHit h, int off)
        {
            var l = h.L.Line; double x = h.L.X + Engine.XOf(l, off), size = 0; foreach (var s in l.Segs) if (s.F != null && (s.Off < off || size == 0)) size = s.Kind == 'b' ? Math.Max(size, 10.5) : s.F.Size; if (size <= 0) size = Math.Min(l.H * 0.7, 24); double a = h.L.Y + l.Base - size * 0.92, b = h.L.Y + l.Base + size * 0.22; a = Math.Max(a, h.L.Y - 1); return (x, a, Math.Max(4, b - a));
        }
        public Rect? CaretRect(Pos? at = null) { if (Pages.Count == 0 || !Find(Ed.StoryId, at ?? Ed.Caret, out int pi, out var h)) return null; var (x, y, hh) = CaretBox(h, (at ?? Ed.Caret).O); var m = h.M; m.Append(PageMatrix(pi)); var r = new Rect(x, y, 0.01, hh); r.Transform(m); return r; }

        /// <summary>画面座標に最も近い文字位置。story を指定するとその中だけを探す。</summary>
        public bool HitTest(Point pt, string only, out string story, out Pos pos, out int page, bool inner = true)
        {
            story = null; pos = default; page = -1; if (Pages.Count == 0) return false; double bd = double.MaxValue; for (int i = FirstVisible(); i <= LastVisible(); i++) { var r = PageRect(i); double dx = Math.Max(0, Math.Max(r.Left - pt.X, pt.X - r.Right)), dy = Math.Max(0, Math.Max(r.Top - pt.Y, pt.Y - r.Bottom)), d = dx + dy; if (d < bd) { bd = d; page = i; } }
            var pm = PageMatrix(page); pm.Invert(); var pp = pm.Transform(pt); var map = Map(page); string st = only;
            if (st == null) { st = Ed.StoryId.StartsWith("hf") ? Ed.StoryId : Doc.Main; if (inner) for (int k = map.Objs.Count - 1; k >= 0; k--) { var o = map.Objs[k]; if (o.O is ShapeObj { Story: { } sid } && Local(o.M, pp, out var q) && q.X >= 4 && q.Y >= 4 && q.X <= o.O.W - 4 && q.Y <= o.O.H - 4) { st = sid; break; } } if (st == Doc.Main) { var fn = map.Lines.Where(h => h.L.Story != null && (h.L.Story.StartsWith("fn") || h.L.Story.StartsWith("en"))).ToList(); if (fn.Count > 0) { var hit = fn.FirstOrDefault(h => Local(h.M, pp, out var q) && q.Y >= h.Top - 1 && q.Y <= h.Bottom + 1); if (hit != null) st = hit.L.Story; } } }
            PageMap.LineHit best = null; double b1 = double.MaxValue, b2 = double.MaxValue, bx = 0; PageMap.CellHit cell = null; foreach (var c in map.Cells) if (c.C.Story == st && Local(c.M, pp, out var q) && q.X >= c.C.X && q.X <= c.C.X + c.C.W && q.Y >= c.C.Y && q.Y <= c.C.Y + c.C.H && (cell == null || c.C.Depth >= cell.C.Depth)) cell = c;
            foreach (var h in map.Lines) { if (h.L.Story != st || (cell != null && (h.L.Para < cell.C.First || h.L.Para > cell.C.Last))) continue; if (!Local(h.M, pp, out var q)) continue; double dy = q.Y < h.Top ? h.Top - q.Y : q.Y > h.Bottom ? q.Y - h.Bottom : 0, w = h.L.W, dx = q.X < h.L.X ? h.L.X - q.X : q.X > h.L.X + w ? q.X - h.L.X - w : 0; if (dx > 0 && dy < 1) dx *= 0.5; double d1 = dx > 12 && dy > 0 ? dy + dx : dy + dx * 0.2; if (d1 < b1 - 0.01 || (d1 < b1 + 0.01 && dx < b2)) { b1 = d1; b2 = dx; best = h; bx = q.X; } }
            if (best == null) { if (st == Doc.Main || only != null) return false; return HitTest(pt, Doc.Main, out story, out pos, out page); }
            var ln = best.L.Line; int off = Engine.OffAt(ln, bx - best.L.X, best.L.PL.P.Text); _hitEol = off == ln.End && off > ln.Off && best.L.L < best.L.PL.Lines.Length - 1; story = st; pos = new Pos(best.L.Para, off); if (st != Doc.Main) _storyPage = page; _hitLine = best; return true;
        }
        private bool _hitEol; private PageMap.LineHit _hitLine;
        private static bool Local(Matrix m, Point p, out Point q) { q = p; if (!m.HasInverse) return false; m.Invert(); q = m.Transform(p); return true; }

        // ---- 選択とスクロール ----
        public Pos? ObjPos() { if (Ed.Extra.Count > 0 || Ed.Anchor.P != Ed.Caret.P || Math.Abs(Ed.Anchor.O - Ed.Caret.O) != 1) return null; var r = Ed.Story[Ed.SelA.P].RunAt(Ed.SelA.O, out _); return r?.Obj is DrawObj ? Ed.SelA : null; }
        public DrawObj SelObj => ObjPos() is { } p ? Ed.Story[p.P].RunAt(p.O, out _).Obj as DrawObj : null;
        public void SetObj(Func<DrawObj, DrawObj> f, string action, string key = null, Func<Doc, Doc> more = null) { if (ObjPos() is not { } p) return; var para = Ed.Story[p.P]; var d = Ed.Doc.With(Ed.StoryId, Ed.Story.SetPara(p.P, para.MapRuns(p.O, p.O + 1, r => r.Obj is DrawObj o ? new Run(f(o), r.F) : r))); Ed.Commit(more == null ? d : more(d), new Pos(p.P, p.O + 1), action, key, p); }
        public PageMap.ObjHit ObjHit(out int page) { page = -1; if (ObjPos() is not { } p || Pages.Count == 0) return null; var (a, b) = (Math.Max(0, FirstVisible() - 1), Math.Min(Pages.Count - 1, LastVisible() + 1)); for (int i = a; i <= b; i++) foreach (var o in Map(i).Objs) if (o.Story == Ed.StoryId && o.Para == p.P && o.Off == p.O) { page = i; return o; } return null; }

        public Func<bool> Follow = () => true; private bool _selQ; private void SelMoved() { if (_keepGoal) _keepGoal = false; else _goal = double.NaN; _sf.ResetBlink(); Rd.DimBody = Ed.StoryId.StartsWith("hf") ? "body" : null; if (_dim != Rd.DimBody) { _dim = Rd.DimBody; _sf.Purge(); _sf.Draw(); } if (!_selQ) { _selQ = true; Dispatcher.BeginInvoke(new Action(() => { _selQ = false; if (!_mouse && Follow()) ShowCaret(); _sf.DrawOver(); }), DispatcherPriority.Render); } }
        private string _dim; private bool _keepGoal;
        public void ShowCaret(bool center = false)
        {
            if (Pages.Count == 0 || CaretRect() is not { } r) return; double h = _sf.ActualHeight, w = _sf.ActualWidth; double m = Math.Min(30, h / 6); if (center) VS.Value += r.Y - h / 3; else if (r.Top < m) VS.Value += r.Top - m; else if (r.Bottom > h - m) VS.Value += r.Bottom - h + m; if (HS.Visibility == Visibility.Visible) { if (r.Left < 10) HS.Value += r.Left - 60; else if (r.Right > w - 10) HS.Value += r.Right - w + 60; }
            if (Find(Ed.StoryId, Ed.Caret, out int pi, out _)) { int old = CurPage; CurPage = pi; Ed.CurSect = Pages[pi].Sect; if (old != pi) ViewChanged?.Invoke(); }
        }
        public void GoPage(int n) { if (Pages.Count == 0) return; if (Busy && n > _res.Pages.Count) Complete(); n = Math.Max(1, Math.Min(n, Pages.Count)); var p = Pages[n - 1]; if (Ed.StoryId != Doc.Main) Ed.Enter(Doc.Main, default); int para = p.First == int.MaxValue ? 0 : p.First; var l = p.Items.OfType<PLine>().FirstOrDefault(x => x.Story == Doc.Main); var q = l != null ? new Pos(l.Para, l.Line.Off) : new Pos(para, 0); Ed.Select(q, q); VS.Value = _rects[n - 1].Top - 10; }

        // ---- キー移動 ----
        private void Move(Pos p, bool shift, bool eol = false) { _eol = eol; if (shift || _extend) Ed.Select(Ed.Anchor, p); else Ed.Select(p, p); }
        private bool Vert => Pages.Count > 0 && Find(Ed.StoryId, Ed.Caret, out int pi, out var h) && Math.Abs(h.M.M12) > 0.5;
        private Pos Step(Pos p, int d, bool word) { var s = Ed.Story; string t = s[p.P].Text; if (d > 0) { if (p.O >= t.Length) return p.P + 1 < s.Count ? new Pos(p.P + 1, 0) : p; return new Pos(p.P, word ? Editor.WordRight(t, p.O) : Editor.Next(t, p.O)); } if (p.O == 0) return p.P > 0 ? new Pos(p.P - 1, s[p.P - 1].Len) : p; return new Pos(p.P, word ? Editor.WordLeft(t, p.O) : Editor.Prev(t, p.O)); }
        private bool LineStep(int d, bool shift)
        {
            if (!Find(Ed.StoryId, Ed.Caret, out int pi, out var h)) return false; double x = double.IsNaN(_goal) ? h.L.X + Engine.XOf(h.L.Line, Ed.Caret.O) : _goal; var st = Ed.Story; PageMap.LineHit t = null; bool cell = st.Flat[h.L.Para].Cell != null; int q = pi;
            // 同じ行が左右に分かれている（回り込み）場合は、上下に離れた行を探す
            bool next(PageMap.LineHit o) => d > 0 ? o.Top >= h.Bottom - 1 : o.Bottom <= h.Top + 1; double colL = h.L.X - 2, colR = h.L.X + h.L.W + 2; var c0 = Map(pi).Lines.Where(o => o.L.Story == Ed.StoryId && o != h && o.M == h.M && next(o) && (cell || o.L.X < colR && o.L.X + o.L.W > colL || st.Flat[o.L.Para].Cell != null)).ToList();
            if (c0.Count > 0) { double y = d > 0 ? c0.Min(o => o.Top) : c0.Max(o => o.Bottom); t = c0.Where(o => Math.Abs((d > 0 ? o.Top : o.Bottom) - y) < 6).OrderBy(o => x < o.L.X ? o.L.X - x : x > o.L.X + o.L.W ? x - o.L.X - o.L.W : 0).First(); if (Math.Abs(y - (d > 0 ? h.Bottom : h.Top)) > 200 && !cell) t = null; }
            if (t == null) { var ps = d > 0 ? h.L.L + 1 < h.L.PL.Lines.Length ? new Pos(h.L.Para, h.L.PL.Lines[h.L.L + 1].Off) : h.L.Para + 1 < st.Count ? new Pos(h.L.Para + 1, 0) : new Pos(-1, 0) : h.L.L > 0 ? new Pos(h.L.Para, h.L.PL.Lines[h.L.L - 1].Off) : h.L.Para > 0 ? new Pos(h.L.Para - 1, st[h.L.Para - 1].Len) : new Pos(-1, 0); if (ps.P < 0) { Move(d > 0 ? st.End : default, shift); return true; } _eol = false; if (!Find(Ed.StoryId, ps, out q, out t)) return false; x = x - h.L.X + t.L.X; }
            int off = Engine.OffAt(t.L.Line, x - t.L.X, t.L.PL.P.Text); bool e = off == t.L.Line.End && off > t.L.Line.Off && t.L.L < t.L.PL.Lines.Length - 1; if (Ed.StoryId != Doc.Main) _storyPage = q; _keepGoal = true; _goal = x; Move(new Pos(t.L.Para, off), shift, e); _goal = x; return true;
        }
        public bool HandleNav(Key k, ModifierKeys mod)
        {
            bool ctrl = (mod & ModifierKeys.Control) != 0, sh = (mod & ModifierKeys.Shift) != 0, alt = (mod & ModifierKeys.Alt) != 0; if (alt) return false; var c = Ed.Caret; bool v = k is Key.Left or Key.Right or Key.Up or Key.Down && Vert; if (v) k = k switch { Key.Left => Key.Down, Key.Right => Key.Up, Key.Up => Key.Left, _ => Key.Right };
            if (SelObj is { Float: { } } && !sh && k is Key.Left or Key.Right or Key.Up or Key.Down) { if (SelObj is { Float: { } f }) { double s = ctrl ? 0.75 : 6, dx = k == Key.Left ? -s : k == Key.Right ? s : 0, dy = k == Key.Up ? -s : k == Key.Down ? s : 0; var o = ObjHit(out int pg); SetObj(q => q with { Float = Moved(f, o, dx, dy) }, L.T("move"), "nudge"); return true; } }
            switch (k)
            {
                case Key.Left: if (Ed.HasSel && !sh && !_extend) { Move(Ed.SelA, false); return true; } Move(Step(c, -1, ctrl), sh); return true;
                case Key.Right: if (Ed.HasSel && !sh && !_extend) { Move(Ed.SelB, false); return true; } Move(Step(c, 1, ctrl), sh); return true;
                case Key.Up: if (ctrl) Move(c.O > 0 ? new Pos(c.P, 0) : new Pos(Math.Max(0, c.P - 1), 0), sh); else LineStep(-1, sh); return true;
                case Key.Down: if (ctrl) Move(c.P + 1 < Ed.Story.Count ? new Pos(c.P + 1, 0) : Ed.Story.End, sh); else LineStep(1, sh); return true;
                case Key.Home: if (ctrl) Move(default, sh); else if (Find(Ed.StoryId, c, out _, out var h)) Move(new Pos(c.P, h.L.Line.Off), sh); return true;
                case Key.End: if (ctrl) Move(Ed.Story.End, sh); else if (Find(Ed.StoryId, c, out _, out var g)) { var l = g.L.Line; int e = l.End; if (l.Break != '\0' && e > l.Off && l.Segs.Length > 0 && l.Segs[l.Segs.Length - 1].Kind is '\n' or '\f' or '\v') e = l.Segs[l.Segs.Length - 1].Off; Move(new Pos(c.P, e), sh, e == l.End && g.L.L < g.L.PL.Lines.Length - 1); } return true;
                case Key.PageUp: case Key.PageDown: if (ctrl) { GoPage(CurPage + 1 + (k == Key.PageUp ? -1 : 1)); return true; } { double d = _sf.ActualHeight * 0.9 * (k == Key.PageUp ? -1 : 1); var r = CaretRect() ?? new Rect(_sf.ActualWidth / 2, 40, 0, 0); double was = VS.Value; VS.Value += d; double moved = VS.Value - was; var pt = new Point(r.X, Math.Abs(moved) < 1 ? (d < 0 ? 0 : _sf.ActualHeight) : Math.Max(20, Math.Min(_sf.ActualHeight - 20, r.Y + r.Height / 2))); if (HitTest(pt, Ed.StoryId, out _, out var p, out _)) Move(p, sh); } return true;
                case Key.F8: if (sh) Shrink(); else Grow(); return true;
                case Key.Escape: if (_extend || _grow > 0) { _extend = false; _grow = 0; ViewChanged?.Invoke(); return true; } return false;
            }
            return false;
        }
        private int _grow; private void Grow() { if (!_extend) { _extend = true; _grow = 0; ViewChanged?.Invoke(); return; } _grow++; var c = Ed.Caret; if (_grow == 1) { var (a, b) = Ed.WordAt(c); Ed.Select(a, b); } else if (_grow == 2) { var (a, b) = Ed.SentenceAt(Ed.SelA); Ed.Select(a, b); } else if (_grow == 3) Ed.Select(new Pos(Ed.SelA.P, 0), new Pos(Ed.SelB.P, Ed.Story[Ed.SelB.P].Len)); else Ed.SelectAll(); }
        private void Shrink() { if (_grow <= 0) return; _grow -= 2; if (_grow < 0) { _grow = 0; Ed.Select(Ed.SelA, Ed.SelA); } else Grow(); }
        public void SelectLine(int dir) { if (!Find(Ed.StoryId, Ed.Caret, out _, out var h)) return; Ed.Select(new Pos(h.L.Para, h.L.Line.Off), new Pos(h.L.Para, h.L.Line.End)); }
        internal static Float Moved(Float f, PageMap.ObjHit o, double dx, double dy)
        {
            double x = f.HAlign != null && o != null ? o.M.OffsetX - o.AX : f.X, y = f.VAlign != null && o != null ? o.M.OffsetY - o.AY : f.Y; return f with { X = dx != 0 || f.HAlign == null ? x + dx : f.X, Y = dy != 0 || f.VAlign == null ? y + dy : f.Y, HAlign = dx != 0 ? null : f.HAlign, VAlign = dy != 0 ? null : f.VAlign };
        }
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
        private sealed class Peer : FrameworkElementAutomationPeer, IValueProvider
        {
            private readonly EditorView _v; public Peer(EditorView v) : base(v) { _v = v; }
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Document; protected override string GetNameCore() => L.T("document_2"); public override object GetPattern(PatternInterface p) => p == PatternInterface.Value ? this : base.GetPattern(p);
            public bool IsReadOnly => _v.Ed.ReadOnly; public string Value => _v.Ed.Story.Text(default, _v.Ed.Story.End); public void SetValue(string s) { _v.Ed.SelectAll(); _v.Ed.InsertText(s, null); }
        }

        /// <summary>見えているページだけを描く面。</summary>
        private sealed class Surface : FrameworkElement
        {
            private readonly EditorView _v; private readonly VisualCollection _kids; private readonly Dictionary<Page, DrawingVisual> _pg = new(); private readonly DrawingVisual _back = new(), _over = new(), _caret = new(); private bool _on = true;
            public Surface(EditorView v) { _v = v; _kids = new VisualCollection(this) { _back, _over, _caret }; Focusable = true; FocusVisualStyle = null; ClipToBounds = true; Cursor = Cursors.IBeam; AllowDrop = true; InputMethod.SetIsInputMethodSuspended(this, true); }
            protected override int VisualChildrenCount => _kids.Count; protected override Visual GetVisualChild(int i) => _kids[i]; protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint); protected override Size MeasureOverride(Size s) => new(0, 0);
            public void Purge() { foreach (var v in _pg.Values) _kids.Remove(v); _pg.Clear(); }
            public void Draw()
            {
                if (_v.Pages.Count == 0 || ActualWidth < 1) return; int a = _v.FirstVisible(), b = _v.LastVisible(); var keep = new HashSet<Page>(); using (var dc = _back.RenderOpen()) { dc.DrawRectangle(_v.Fluid ? _v.Rd.Dark ? Paint.Brush("212327") : Brushes.White : _v.Desk, null, new Rect(0, 0, ActualWidth, ActualHeight)); if (!_v.Fluid && _v.Rd.Dark) for (int i = a; i <= b; i++) { var r = _v.PageRect(i); dc.DrawRectangle(null, Ui.Edge, new Rect(r.X - 0.5, r.Y - 0.5, r.Width + 1, r.Height + 1)); } }
                for (int i = a; i <= b; i++) { var p = _v.Pages[i]; keep.Add(p); if (!_pg.TryGetValue(p, out var v)) { v = new DrawingVisual(); using (var dc = v.RenderOpen()) _v.Rd.Page(dc, p, _v.Pages.Count); _pg[p] = v; _kids.Insert(1, v); } var m = _v.PageMatrix(i); if (v.Transform is not MatrixTransform t || t.Matrix != m) v.Transform = new MatrixTransform(m); }
                foreach (var k in _pg.Keys.Where(k => !keep.Contains(k)).ToList()) { _kids.Remove(_pg[k]); _pg.Remove(k); }
                DrawOver(); _v.Painted?.Invoke();
            }
            public void DrawOver()
            {
                using (var dc = _over.RenderOpen()) if (_v.Pages.Count > 0) _v.Overlay(dc); using (var dc = _caret.RenderOpen()) if (_v.Pages.Count > 0 && _v.SelObj == null && !(_v.Ed.CellSel(out _, out _)) && _v.CaretRect() is { } r) { double w = Math.Max(1, SystemParameters.CaretWidth); bool hz = r.Width > r.Height; if (_v.Ed.Overtype && !_v.Ed.HasSel) dc.DrawRectangle(Paint.Brush("000000", 0.35), null, hz ? new Rect(r.X, r.Y, r.Width, 8) : new Rect(r.X, r.Y, 8, r.Height)); else dc.DrawRectangle(_v.Rd.Dark ? Brushes.White : Brushes.Black, null, hz ? new Rect(r.X, Math.Round(r.Y), r.Width, w) : new Rect(Math.Round(r.X), r.Y, w, r.Height)); }
                _caret.Opacity = _on && IsKeyboardFocused ? 1 : 0;
            }
            public void Blink() { _on = !_on; _caret.Opacity = _on && IsKeyboardFocused ? 1 : 0; }
            public void ResetBlink() { _on = true; _v._blink.Stop(); if (IsKeyboardFocused) _v._blink.Start(); }
            protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { ResetBlink(); DrawOver(); _v.ImeOn(); }
            protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { _v._blink.Stop(); DrawOver(); _v.ImeOff(); }
            protected override void OnMouseDown(MouseButtonEventArgs e) { Focus(); _v.Down(e); e.Handled = true; }
            protected override void OnMouseMove(MouseEventArgs e) => _v.MoveM(e); protected override void OnMouseUp(MouseButtonEventArgs e) { _v.Up(e); }
            protected override void OnLostMouseCapture(MouseEventArgs e) => _v.Cancel();
            protected override void OnMouseWheel(MouseWheelEventArgs e) { if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) _v.SetZoom(Math.Round(_v._zoom * 10 + Math.Sign(e.Delta)) / 10, e.GetPosition(this)); else if (_v.Side && _v.Pages.Count > 0) _v.Flip(-Math.Sign(e.Delta)); else if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) _v.HS.Value -= e.Delta; else _v.VS.Value -= e.Delta * SystemParameters.WheelScrollLines / 3.0; e.Handled = true; }
            protected override void OnTextInput(TextCompositionEventArgs e) { if (!string.IsNullOrEmpty(e.Text) && e.Text[0] >= 32 && e.Text[0] != 127) { _v.Ed.InsertText(e.Text); e.Handled = true; } }
            protected override void OnDragOver(DragEventArgs e) => _v.Over(e); protected override void OnDragLeave(DragEventArgs e) => _v.DropAt = null; protected override void OnDrop(DragEventArgs e) => _v.Dropped(e);
        }

        // ---- 選択範囲などの重ね描き ----
        public Pos? DropAt; private static readonly Brush SelBrush = Paint.Brush("2B7CD3", 0.28), FindBrush = Paint.Brush("FFD54A", 0.45);
        private void Overlay(DrawingContext dc)
        {
            int a = FirstVisible(), b = LastVisible(); var ranges = Ed.HasSel ? Ed.Ranges() : null; bool cells = Ed.CellSel(out var ca, out _); var set = cells ? new HashSet<(Table, int, int)>(Ed.SelCells().Select(c => (c.T, c.R, c.C))) : null; var obj = ObjPos();
            for (int i = a; i <= b; i++)
            {
                var pm = PageMatrix(i); var map = Map(i); if (Finds != null && FindStory != null) Ranges(dc, map, pm, FindStory, Finds, FindBrush, false);
                if (cells) { foreach (var c in map.Cells) if (c.C.Story == Ed.StoryId && set.Contains((c.C.T, c.C.R, c.C.C))) { dc.PushTransform(new MatrixTransform(c.M * pm)); dc.DrawRectangle(SelBrush, null, new Rect(c.C.X, c.C.Y, c.C.W, c.C.H)); dc.Pop(); } } else if (ranges != null && obj == null) Ranges(dc, map, pm, Ed.StoryId, ranges, SelBrush, true);
                if (Ed.StoryId.StartsWith("hf") && !Fluid) { var r = PageRect(i); var p = Pages[i]; double y1 = r.Y + p.HdrBottom * Scale, y2 = r.Y + p.FtrTop * Scale; dc.DrawLine(HfPen, new Point(r.X, y1), new Point(r.Right, y1)); dc.DrawLine(HfPen, new Point(r.X, y2), new Point(r.Right, y2)); Ui.Text(dc, L.T("header") + (p.Hdr == null ? L.T("double_click_to_add") : ""), new Point(r.X + 8, y1 + 2), 11, Ui.Accent); Ui.Text(dc, L.T("footer"), new Point(r.X + 8, y2 - 17), 11, Ui.Accent); }
            }
            if (ObjHit(out int pg) is { } o) Handles(dc, o, PageMatrix(pg)); if (Ed.StoryId.StartsWith("tb")) for (int i = a; i <= b; i++) foreach (var t in Map(i).Objs) if (t.O is ShapeObj s && s.Story == Ed.StoryId) { dc.PushTransform(new MatrixTransform(t.M * PageMatrix(i))); dc.DrawRectangle(null, new Pen(Ui.Accent, 1 / Scale) { DashStyle = DashStyles.Dash }, new Rect(0, 0, t.O.W, t.O.H)); dc.Pop(); }
            if (DropAt is { } d && CaretRect(d) is { } cr) dc.DrawRectangle(Ui.Accent, null, new Rect(cr.X, cr.Y, 2, cr.Height)); DragOverlay(dc);
        }
        private static readonly Pen HfPen = Ui.Dash("2B7CD3");
        private void Ranges(DrawingContext dc, PageMap map, Matrix pm, string story, List<(Pos A, Pos B)> rs, Brush br, bool tail)
        {
            foreach (var h in map.Lines)
            {
                if (h.L.Story != story) continue; var l = h.L.Line; foreach (var (A, B) in rs) { if (h.L.Para < A.P || h.L.Para > B.P) continue; int x = h.L.Para == A.P ? Math.Max(A.O, l.Off) : l.Off, y = h.L.Para == B.P ? Math.Min(B.O, l.End) : l.End; bool last = h.L.L == h.L.PL.Lines.Length - 1, more = tail && last && h.L.Para < B.P && !(h.L.Para == A.P && A.O > l.End); if (x > y || (x == y && !more)) continue; double x0 = h.L.X + Engine.XOf(l, x), x1 = h.L.X + XEnd(l, y) + (more ? 5 : 0); if (x1 - x0 < 0.5) continue; dc.PushTransform(new MatrixTransform(h.M * pm)); dc.DrawRectangle(br, null, new Rect(x0, h.L.Y, x1 - x0, l.H)); dc.Pop(); }
            }
        }
        private static double XEnd(Line l, int off) { if (off >= l.End && l.Segs.Length > 0) { var s = l.Segs[l.Segs.Length - 1]; return s.X + s.W; } return Engine.XOf(l, off); }
    }
}
