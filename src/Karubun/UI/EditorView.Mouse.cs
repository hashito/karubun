using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Karubun.Core;
using Karubun.Layout;

namespace Karubun.UI
{
    /// <summary>マウス操作: 選択、図形の移動・拡大・回転、表の列幅、描画ツール、ドラッグ アンド ドロップ。</summary>
    public sealed partial class EditorView
    {
        private bool _mouse; private string _mode; private Point _p0, _p; private Pos _a0, _b0; private int _clicks; private PageMap.ObjHit _obj; private int _objPage, _handle; private double _w0, _h0, _rot0; private DrawObj _o0; private CellRef _cell; private PCell _pc; private int _edge; private double[] _grid0; private List<Point> _ink; private DispatcherTimer _auto; private double _live; private Vector _delta;
        public Action<Point> Menu; public Action<string> OpenLink, OpenFile; public Action<string[]> DropFiles; public Action AfterSelect, ToolDone; public Func<string, string> Tip; public string PenColor = "E03C31"; public double PenWidth = 1.5; public bool Locked; private System.Windows.Controls.ToolTip _tip; private string _tipText;

        private static readonly (double X, double Y)[] Hs = { (0, 0), (0.5, 0), (1, 0), (1, 0.5), (1, 1), (0.5, 1), (0, 1), (0, 0.5) };
        private void Handles(DrawingContext dc, PageMap.ObjHit o, Matrix pm)
        {
            var m = o.M * pm; if (_mode is "size" or "rot" or "move") return; var pen = new Pen(Ui.Accent, 1); Point t(double x, double y) => m.Transform(new Point(x * o.O.W, y * o.O.H)); dc.DrawLine(pen, t(0, 0), t(1, 0)); dc.DrawLine(pen, t(1, 0), t(1, 1)); dc.DrawLine(pen, t(1, 1), t(0, 1)); dc.DrawLine(pen, t(0, 1), t(0, 0));
            var r = RotHandle(m, o.O); dc.DrawLine(pen, t(0.5, 0), r); dc.DrawEllipse(Brushes.White, pen, r, 5, 5); foreach (var (x, y) in Hs) dc.DrawEllipse(Brushes.White, pen, t(x, y), 4.5, 4.5);
        }
        private static Point RotHandle(Matrix m, DrawObj o) { var a = m.Transform(new Point(o.W / 2, 0)); var v = a - m.Transform(new Point(o.W / 2, o.H)); if (v.Length < 1) v = new Vector(0, -1); v.Normalize(); return a + v * 22; }
        private void DragOverlay(DrawingContext dc)
        {
            var pen = new Pen(Ui.Accent, 1) { DashStyle = DashStyles.Dash };
            switch (_mode)
            {
                case "size": case "rot": case "move": { var m = _obj.M * PageMatrix(_objPage); if (_mode == "move") m.Translate(_delta.X, _delta.Y); if (_mode == "rot") { var c = m.Transform(new Point(_obj.O.W / 2, _obj.O.H / 2)); m.RotateAt(_live, c.X, c.Y); } var (x, y, w, h) = _mode == "size" ? NewBox() : (0, 0, _obj.O.W, _obj.O.H); dc.PushTransform(new MatrixTransform(m)); dc.DrawRectangle(Paint.Brush("2B7CD3", 0.08), new Pen(Ui.Accent, 1 / Scale), new Rect(x, y, Math.Max(1, w), Math.Max(1, h))); dc.Pop(); if (_mode == "size") Ui.Text(dc, $"{w / 72 * 25.4:0.#} × {h / 72 * 25.4:0.#} mm", _p + new Vector(14, 14), 11, Ui.Ink); break; }
                case "col": dc.DrawLine(pen, new Point(_p.X, 0), new Point(_p.X, ActualHeight)); break;
                case "row": dc.DrawLine(pen, new Point(0, _p.Y), new Point(ActualWidth, _p.Y)); break;
                case "draw": { if (Tool == "shape:line" || Tool == "shape:straightConnector1" || Tool == "shape:leftRightArrowLine") dc.DrawLine(new Pen(Ui.Accent, 1.5), _p0, _p); else dc.DrawRectangle(Paint.Brush("2B7CD3", 0.08), pen, new Rect(_p0, _p)); break; }
                case "ink": if (_ink.Count > 1) { var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(_ink[0], false, false); c.PolyLineTo(_ink.Skip(1).ToList(), true, true); } dc.DrawGeometry(null, new Pen(Paint.Brush(PenColor, Tool == "marker" ? 0.45 : 1), PenWidth * Scale) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, g); } break;
                case "lasso": dc.DrawRectangle(null, pen, new Rect(_p0, _p)); break;
                case "tline": DrawTableLine(dc); break;
            }
        }
        private (double X, double Y, double W, double H) NewBox()
        {
            var m = _obj.M * PageMatrix(_objPage); m.Invert(); var d = m.Transform(_p) - m.Transform(_p0); var (hx, hy) = Hs[_handle]; double w = _w0 + (hx == 1 ? d.X : hx == 0 ? -d.X : 0), h = _h0 + (hy == 1 ? d.Y : hy == 0 ? -d.Y : 0); bool corner = hx != 0.5 && hy != 0.5, keep = corner && (_o0 is ImageObj or OpaqueObj) != ((Keyboard.Modifiers & ModifierKeys.Shift) != 0); w = Math.Max(4, w); h = Math.Max(_o0 is ShapeObj { Kind: "line" or "straightConnector1" or "leftRightArrowLine" } ? 0 : 4, h);
            if (keep && _h0 > 0 && _w0 > 0) { double k = Math.Max(w / _w0, h / _h0); w = _w0 * k; h = _h0 * k; }
            return (hx == 0 ? _w0 - w : 0, hy == 0 ? _h0 - h : 0, w, h);
        }

        private PageMap.ObjHit ObjAt(Point pt, out int page)
        {
            page = -1; for (int i = FirstVisible(); i <= LastVisible() && i < Pages.Count; i++) { var r = PageRect(i); if (!r.Contains(pt)) continue; var m = Map(i); foreach (bool front in new[] { true, false }) for (int k = m.Objs.Count - 1; k >= 0; k--) { var o = m.Objs[k]; bool behind = o.O.Float?.Wrap == "behind"; if (behind == front || (o.Story != null && o.Story.StartsWith("hf")) != Ed.StoryId.StartsWith("hf")) continue; if (!Local(o.M * PageMatrix(i), pt, out var q)) continue; double t = 5 / Scale; if (q.X < -t || q.Y < -t || q.X > o.O.W + t || q.Y > o.O.H + t) continue; if (o.O is ShapeObj s && s.Fill == null && s.Story == null && s.Kind != "ink" && !Shapes.IsLine(s.Kind) && q.X > t && q.Y > t && q.X < o.O.W - t && q.Y < o.O.H - t) continue; page = i; return o; } }
            return null;
        }
        private bool EdgeAt(Point pt, out PCell c, out int page, out bool col, out int edge)
        {
            c = null; page = -1; col = false; edge = 0; for (int i = FirstVisible(); i <= LastVisible() && i < Pages.Count; i++) { if (!PageRect(i).Contains(pt)) continue; double t = 3.5 / Scale; foreach (var h in Enumerable.Reverse(Map(i).Cells)) { if (h.C.Story != Ed.StoryId && !(h.C.Story == Doc.Main && !Ed.StoryId.StartsWith("hf"))) continue; if (!Local(h.M * PageMatrix(i), pt, out var q)) continue; if (Math.Abs(h.M.M12) > 0.1) continue; var r = h.C; bool iny = q.Y >= r.Y && q.Y <= r.Y + r.H, inx = q.X >= r.X && q.X <= r.X + r.W; if (iny && Math.Abs(q.X - r.X - r.W) < t) { c = r; page = i; col = true; edge = r.T.GridCol(r.R, r.C) + r.T.Rows[r.R].Cells[r.C].F.Span; return true; } if (iny && r.C == 0 && Math.Abs(q.X - r.X) < t) { c = r; page = i; col = true; edge = 0; return true; } if (inx && Math.Abs(q.Y - r.Y - r.H) < t * 0.7) { c = r; page = i; return true; } } }
            return false;
        }
        private CellRef RefOf(PCell c) { var f = Ed.Doc[c.Story]?.Flat; if (f == null || c.First >= f.Length) return null; var r = f[c.First].Cell; while (r != null && (r.R != c.R || r.C != c.C || r.T != c.T)) r = r.Parent; return r; }
        private bool InMargin(Point pt, out int page) { page = -1; for (int i = FirstVisible(); i <= LastVisible() && i < Pages.Count; i++) { var r = PageRect(i); if (pt.Y >= r.Top && pt.Y <= r.Bottom && !Pages[i].S.Vertical) { double l = r.X + Pages[i].BodyLeft * Scale - 14; page = i; return pt.X < l && pt.X > r.X - 20; } } return false; }

        private void Down(MouseButtonEventArgs e)
        {
            var pt = e.GetPosition(_sf); _p0 = _p = pt; _delta = default; var mod = Keyboard.Modifiers; bool sh = (mod & ModifierKeys.Shift) != 0, ctrl = (mod & ModifierKeys.Control) != 0, alt = (mod & ModifierKeys.Alt) != 0; if (Pages.Count == 0) return; HideTip(); EndIme();
            if (e.ChangedButton == MouseButton.Right) { if (ObjAt(pt, out int op) is { } ro) { if (!(ro.O is ShapeObj { Story: { } } && Inner(ro, op, pt))) SelectObj(ro, op); else if (HitTest(pt, null, out var s2, out var p2, out _) && s2 != Ed.StoryId) Ed.Enter(s2, p2); } else if (HitTest(pt, null, out var st, out var ps, out _)) { bool inside = st == Ed.StoryId && Ed.HasSel && Ed.Ranges().Any(r => r.A <= ps && ps <= r.B); if (!inside) { if (st != Ed.StoryId) Ed.Enter(st, ps); else Ed.Select(ps, ps); } } Menu?.Invoke(pt); return; }
            if (e.ChangedButton != MouseButton.Left) return; _clicks = e.ClickCount; _sf.CaptureMouse(); _mouse = true;
            if (TablePen) { _mode = "tline"; return; }
            if (Tool != null && Tool != "painter") { if (Tool is "pen" or "marker") { _mode = "ink"; _ink = new() { pt }; } else if (Tool == "eraser") { _mode = "erase"; Erase(pt); } else if (Tool == "lasso") _mode = "lasso"; else _mode = "draw"; return; }
            // 選択中の図形のハンドル
            if (ObjHit(out int hp) is { } ho && !Locked) { var m = ho.M * PageMatrix(hp); _obj = ho; _objPage = hp; _o0 = ho.O; _w0 = ho.O.W; _h0 = ho.O.H; if ((RotHandle(m, ho.O) - pt).Length < 9) { _mode = "rot"; _rot0 = ho.O.Rot; _live = 0; return; } for (int i = 0; i < 8; i++) if ((m.Transform(new Point(Hs[i].X * ho.O.W, Hs[i].Y * ho.O.H)) - pt).Length < 8) { _mode = "size"; _handle = i; return; } }
            if (ObjAt(pt, out int pg) is { } o)
            {
                bool inner = o.O is ShapeObj { Story: { } } && Inner(o, pg, pt); if (_clicks == 2 && !inner) { Cancel(); SelectObj(o, pg); ObjDouble?.Invoke(o.O); return; }
                if (!inner) { SelectObj(o, pg); _obj = o; _objPage = pg; _o0 = o.O; _w0 = o.O.W; _h0 = o.O.H; _mode = Locked ? null : o.O.Float != null ? "move" : "dragtext?"; return; }
            }
            if (!Locked && EdgeAt(pt, out var pc, out _, out bool col, out int edge) && RefOf(pc) is { } cr) { if (Ed.StoryId != pc.Story) Ed.Enter(pc.Story, new Pos(pc.First, 0)); _pc = pc; _cell = cr; _edge = edge; _grid0 = cr.T.Grid; _mode = col ? "col" : "row"; return; }
            if (InMargin(pt, out int mp) && HitTest(pt, null, out var ms, out var mpz, out _)) { if (ms != Ed.StoryId) Ed.Enter(ms, mpz); var l = _hitLine.L; if (_clicks >= 3 || ctrl) { Ed.SelectAll(); Cancel(); return; } if (Ed.Story.Flat[l.Para].Cell != null) { Ed.Select(new Pos(l.Para, 0), new Pos(l.Para, 0)); Ed.SelectCells("row"); Cancel(); return; } _a0 = new Pos(l.Para, _clicks == 2 ? 0 : l.Line.Off); _b0 = LineEnd(l, _clicks == 2); Ed.Select(_a0, _b0); _mode = "lines"; return; }
            if (TopOfTable(pt, out var tc)) { Ed.Select(new Pos(tc.First, 0), new Pos(tc.First, 0)); Ed.SelectCells("col"); Cancel(); return; }
            // ヘッダー・フッター領域のダブルクリック
            if (_clicks == 2 && !Fluid && !Locked) { for (int i = FirstVisible(); i <= LastVisible(); i++) { var r = PageRect(i); if (!r.Contains(pt)) continue; double y = (pt.Y - r.Y) / Scale; bool h = y < Pages[i].HdrBottom - 2, f = y > Pages[i].FtrTop + 2; if (Ed.StoryId.StartsWith("hf")) { if (!h && !f) { Cancel(); Ed.Enter(Doc.Main, default); if (HitTest(pt, Doc.Main, out _, out var bp, out _)) Ed.Select(bp, bp); return; } } else if (h || f) { Cancel(); EditHF(i, h); return; } } }
            if (!HitTest(pt, null, out var story, out var pos, out int page)) { Cancel(); return; }
            if (Ed.StoryId.StartsWith("hf")) { var l = Map(page).Lines.Where(x => x.HF).Select(x => x.L.Story).Distinct().ToList(); var r = PageRect(page); string want = (pt.Y - r.Y) / Scale > Pages[page].H / 2 ? Pages[page].Ftr : Pages[page].Hdr; if (want != null && want != Ed.StoryId && l.Contains(want) && HitTest(pt, want, out _, out pos, out _)) story = want; }
            if (ctrl && _clicks == 1) { var lk = story == Ed.StoryId || Ed.Doc[story] != null ? Ed.Doc[story][pos.P].RunAt(Math.Min(pos.O, Math.Max(0, Ed.Doc[story][pos.P].Len - 1)), out _)?.F.Link : null; if (lk != null) { Cancel(); OpenLink?.Invoke(lk); return; } }
            var run = Ed.Doc[story][pos.P].RunAt(pos.O, out int rs0) is { Obj: FormObj } fr ? fr : pos.O > 0 ? Ed.Doc[story][pos.P].RunAt(pos.O - 1, out rs0) : null; if (_clicks == 1 && run?.Obj is FormObj fo && !sh && OverObj(pt, pos, rs0)) { if (story != Ed.StoryId) Ed.Enter(story, pos); Cancel(); FormClick?.Invoke(fo, new Pos(pos.P, rs0), pt); return; }
            if (Locked && Ed.Doc.Body.Flat.Length > 0 && Ed.LinkAt(pos) is { } lk2 && _clicks == 1 && story == Ed.StoryId) { Cancel(); OpenLink?.Invoke(lk2); return; }
            if (story != Ed.StoryId) Ed.Enter(story, pos); _eol = _hitEol;
            if (_clicks == 1 && !sh && !ctrl && !alt && !Locked && Ed.HasSel && Ed.Ranges().Any(r => r.A <= pos && pos < r.B) && !Ed.CellSel(out _, out _)) { _mode = "dragtext?"; _a0 = pos; return; }
            if (alt) { _mode = "block"; _a0 = pos; Ed.Select(pos, pos); return; }
            if (_clicks == 2) { if (Ed.Story[pos.P].RunAt(pos.O, out _)?.Obj is NoteRef nr) { Cancel(); _storyPage = page; Ed.Enter(nr.Id, default); return; } if (Ed.Story[pos.P].RunAt(pos.O, out _)?.Obj is MathObj && ObjDouble2 != null) { Cancel(); Ed.Select(pos, new Pos(pos.P, pos.O + 1)); ObjDouble2(); return; } (_a0, _b0) = Ed.WordAt(pos); _mode = "words"; Ed.Select(_a0, _b0); return; }
            if (_clicks >= 3) { _a0 = new Pos(pos.P, 0); _b0 = pos.P + 1 < Ed.Story.Count && Ed.Story.Flat[pos.P].Cell == null && Ed.Story.Flat[pos.P + 1].Cell == null ? new Pos(pos.P + 1, 0) : new Pos(pos.P, Ed.Story[pos.P].Len); _mode = "paras"; Ed.Select(_a0, _b0); return; }
            if (ctrl) { Ed.AddRange(pos, pos); _a0 = pos; _mode = "add"; return; }
            if (sh || _extend) { _a0 = Ed.Anchor; Ed.Select(_a0, pos); } else { _a0 = pos; Ed.Select(pos, pos); }
            _mode = "text";
        }
        public Action<DrawObj> ObjDouble; public Action ObjDouble2; public Action<FormObj, Pos, Point> FormClick;
        private bool OverObj(Point pt, Pos pos, int off) { var a = CaretRect(new Pos(pos.P, off)); var b = CaretRect(new Pos(pos.P, off + 1)); return a is { } x && b is { } y && pt.X >= x.X - 2 && pt.X <= y.X + 2; }
        private bool Inner(PageMap.ObjHit o, int pg, Point pt) { Local(o.M * PageMatrix(pg), pt, out var q); double t = 5 / Scale; return q.X > t && q.Y > t && q.X < o.O.W - t && q.Y < o.O.H - t; }
        private void SelectObj(PageMap.ObjHit o, int pg) { if (o.Story != Ed.StoryId) { _storyPage = pg; Ed.Enter(o.Story, new Pos(o.Para, o.Off)); } Ed.Select(new Pos(o.Para, o.Off), new Pos(o.Para, o.Off + 1)); }
        private Pos LineEnd(PLine l, bool para) { var s = Ed.Story; int p = l.Para; if (para || l.L == l.PL.Lines.Length - 1) return p + 1 < s.Count && s.Flat[p + 1].Cell == null ? new Pos(p + 1, 0) : new Pos(p, s[p].Len); return new Pos(p, l.Line.End); }
        private bool TopOfTable(Point pt, out CellRef c) { c = null; for (int i = FirstVisible(); i <= LastVisible() && i < Pages.Count; i++) foreach (var h in Map(i).Cells) if (h.C.R == 0 && h.C.Story == Ed.StoryId && Local(h.M * PageMatrix(i), pt, out var q) && q.X > h.C.X + 2 && q.X < h.C.X + h.C.W - 2 && q.Y < h.C.Y && q.Y > h.C.Y - 7 / Scale) { c = RefOf(h.C); return c != null; } return false; }
        /// <summary>ページ i のヘッダー（またはフッター）の編集に入る。なければ作る。</summary>
        public void EditHF(int i, bool header)
        {
            if (Pages.Count == 0) return; i = Math.Max(0, Math.Min(i, Pages.Count - 1)); var p = Pages[i]; string id = header ? p.Hdr : p.Ftr; Ed.CurSect = p.Sect; _storyPage = i;
            if (id == null) { bool first = p.S.TitlePg && (i == 0 || Pages[i - 1].Sect != p.Sect), even = Ed.Doc.Set.EvenOdd && p.Number % 2 == 0; var d = Editor.EnsureHF(Ed.Doc, p.Sect, (header ? "Hdr" : "Ftr") + (first ? "First" : even ? "Even" : "Def"), out id); if (!Ed.Commit(d, Ed.Caret, L.T("header_and_footer"))) return; }
            Ed.Enter(id, Ed.Doc[id].End); _storyPage = i; ViewChanged?.Invoke();
        }

        private void MoveM(MouseEventArgs e)
        {
            var pt = e.GetPosition(_sf); if (!_mouse) { Hover(pt); return; }
            _p = pt; if (_mode == null) return; AutoScroll(pt);
            switch (_mode)
            {
                case "text": case "add": if (HitTest(pt, Ed.StoryId, out _, out var p, out _)) { _eol = _hitEol; Ed.Select(_a0, Smart(p), _mode == "add"); } return;
                case "words": if (HitTest(pt, Ed.StoryId, out _, out p, out _)) { var (a, b) = Ed.WordAt(p); if (p < _a0) Ed.Select(_b0, a); else Ed.Select(_a0, b > _b0 ? b : _b0); } return;
                case "paras": if (HitTest(pt, Ed.StoryId, out _, out p, out _)) { if (p < _a0) Ed.Select(_b0, new Pos(p.P, 0)); else Ed.Select(_a0, p.P >= _b0.P ? p.P + 1 < Ed.Story.Count ? new Pos(p.P + 1, 0) : Ed.Story.End : _b0); } return;
                case "lines": if (HitTest(pt, Ed.StoryId, out _, out p, out _)) { var l = _hitLine.L; if (p < _a0) Ed.Select(_b0, new Pos(l.Para, l.Line.Off)); else Ed.Select(_a0, LineEnd(l, false)); } return;
                case "block": Block(); return;
                case "dragtext?": if ((pt - _p0).Length > 5) { _mode = null; _mouse = false; _sf.ReleaseMouseCapture(); DragText(); } return;
                case "move": _delta = (pt - _p0).Length < 3 ? default : pt - _p0; break;
                case "rot": { var c = (_obj.M * PageMatrix(_objPage)).Transform(new Point(_w0 / 2, _h0 / 2)); double a = Vector.AngleBetween(_p0 - c, pt - c); if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) a = Math.Round((_rot0 + a) / 15) * 15 - _rot0; _live = a; break; }
                case "ink": _ink.Add(pt); break;
                case "erase": Erase(pt); return;
                case "tline": break;
            }
            _sf.DrawOver();
        }
        private Pos Smart(Pos p) => p;
        /// <summary>Alt+ドラッグの矩形選択。</summary>
        private void Block()
        {
            var r = new Rect(_p0, _p); var l = new List<(Pos, Pos)>(); for (int i = FirstVisible(); i <= LastVisible() && i < Pages.Count; i++) { var pm = PageMatrix(i); foreach (var h in Map(i).Lines) { if (h.L.Story != Ed.StoryId) continue; var m = h.M * pm; var b = new Rect(h.L.X, h.L.Y + h.L.Line.H * 0.3, h.L.W, h.L.Line.H * 0.4); b.Transform(m); if (b.Bottom < r.Top || b.Top > r.Bottom) continue; Local(m, r.TopLeft, out var q0); Local(m, r.BottomRight, out var q1); if (q0.X > q1.X) (q0, q1) = (q1, q0); int a = Engine.OffAt(h.L.Line, q0.X - h.L.X, h.L.PL.P.Text), z = Engine.OffAt(h.L.Line, q1.X - h.L.X, h.L.PL.P.Text); if (z > a) l.Add((new Pos(h.L.Para, a), new Pos(h.L.Para, z))); } }
            if (l.Count == 0) return; var last = l[l.Count - 1]; l.RemoveAt(l.Count - 1); Ed.Select(last.Item1, last.Item2); Ed.SetExtra(l);
        }
        private void AutoScroll(Point pt)
        {
            double d = pt.Y < 0 ? pt.Y : pt.Y > _sf.ActualHeight ? pt.Y - _sf.ActualHeight : 0; if (d == 0 || _mode is "col" or "row" or "ink") { _auto?.Stop(); return; }
            if (_auto == null) { _auto = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) }; _auto.Tick += (_, _) => { if (!_mouse) { _auto.Stop(); return; } double k = _p.Y < 0 ? _p.Y : _p.Y - _sf.ActualHeight; VS.Value += Math.Max(-80, Math.Min(80, k)); if (_mode is "text" or "add" or "words" or "lines" && HitTest(new Point(_p.X, Math.Max(2, Math.Min(_sf.ActualHeight - 2, _p.Y))), Ed.StoryId, out _, out var p, out _)) Ed.Select(_a0, p, _mode == "add"); }; }
            _auto.Start();
        }
        private void Up(MouseButtonEventArgs e)
        {
            if (!_mouse || e.ChangedButton != MouseButton.Left) return; _p = e.GetPosition(_sf); string m = _mode; var o = _obj; _mode = null; _mouse = false; _auto?.Stop(); _sf.ReleaseMouseCapture(); bool moved = (_p - _p0).Length > 2;
            switch (m)
            {
                case "dragtext?": if (o == null || ObjPos() == null) Ed.Select(_a0, _a0); break;
                case "size": if (moved) { _mode = "size"; var (x, y, w, h) = NewBox(); _mode = null; SetObj(q => { var n = q with { W = w, H = h }; if (q.Float != null && (x != 0 || y != 0)) n = n with { Float = Moved(q.Float, o, x, y) }; if (q is ShapeObj { Kind: "ink", Path: { } path } s && _w0 > 0 && _h0 > 0) n = ((ShapeObj)n) with { Path = ScalePath(path, w / _w0, h / _h0) }; return n; }, L.T("resize")); } break;
                case "rot": if (Math.Abs(_live) > 0.5) SetObj(q => q with { Rot = ((q.Rot + _live) % 360 + 360) % 360 }, L.T("rotate")); break;
                case "move": if (_delta != default) { var d = _delta / Scale; if (Pages[_objPage].S.Vertical) d = new Vector(d.Y, -d.X); if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) { var f = Ed.CopyFrag(); Ed.Select(Ed.SelB, Ed.SelB); Ed.Paste(f); Ed.Select(new Pos(Ed.Caret.P, Math.Max(0, Ed.Caret.O - 1)), Ed.Caret); } SetObj(q => q with { Float = Moved(q.Float, o, d.X, d.Y) }, L.T("move")); } _delta = default; break;
                case "col": if (moved && Math.Abs(_p.X - _p0.X) > 1) { double d = (_p.X - _p0.X) / Scale; var g = (double[])_grid0.Clone(); if (_edge == 0) { var c = _cell; var s = Ed.Story.UpdateTable(c, t => t.With(t.F with { Indent = t.F.Indent + d, Align = null })); Ed.Commit(Ed.Doc.With(Ed.StoryId, s), Ed.Caret, L.T("move_table")); break; } g[_edge - 1] = Math.Max(10, g[_edge - 1] + d); if (_edge < g.Length && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { double used = g[_edge - 1] - _grid0[_edge - 1]; g[_edge] = Math.Max(10, g[_edge] - used); } Ed.SetGrid(_cell, g); } break;
                case "row": if (moved) Ed.SetRowHeight(_cell, _cell.R, Math.Max(6, _pc.H + (_p.Y - _p0.Y) / Scale)); break;
                case "draw": Drawn(); break;
                case "ink": InkDone(); break;
                case "lasso": Lasso(); break;
                case "tline": TableLineDone(); break;
            }
            _sf.DrawOver(); if (Ed.HasSel || Tool == "painter") AfterSelect?.Invoke();
        }
        private void Cancel() { if (_mode is "size" or "move" or "rot" or "col" or "row" or "draw" or "ink") { _mode = null; _sf.DrawOver(); } _mouse = false; _mode = null; _auto?.Stop(); if (_sf.IsMouseCaptured) _sf.ReleaseMouseCapture(); }
        private static string ScalePath(string p, double kx, double ky) => System.Text.RegularExpressions.Regex.Replace(p, @"(-?[\d.]+),(-?[\d.]+)", m => FormattableString.Invariant($"{double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) * kx:0.##},{double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture) * ky:0.##}"));

        // ---- 描画ツール ----
        private bool ToPage(Point a, out int page, out Point q) { page = -1; q = default; if (Pages.Count == 0) return false; double bd = double.MaxValue; for (int i = FirstVisible(); i <= LastVisible(); i++) { var r = PageRect(i); double d = Math.Max(0, Math.Max(r.Left - a.X, a.X - r.Right)) + Math.Max(0, Math.Max(r.Top - a.Y, a.Y - r.Bottom)); if (d < bd) { bd = d; page = i; } } var m = PageMatrix(page); m.Invert(); q = m.Transform(a); return true; }
        /// <summary>ページ上の位置 q に浮動オブジェクトを置く。近くの段落をアンカーにする。</summary>
        /// <summary>AI から図形を入れる（ドラッグの代わりに位置と大きさを pt で指定）。</summary>
        public void AiShape(string k, double x, double y, double w, double h, int page) { Complete(); page = Math.Max(0, Math.Min(Pages.Count - 1, page)); bool line = k is "line" or "straightConnector1" or "leftRightArrowLine" || Shapes.IsLine(k); PlaceFloat(new ShapeObj { Kind = k, W = Math.Max(line ? 0 : 4, w), H = Math.Max(line ? 0 : 4, h), Fill = line ? null : "accent1", Stroke = line ? "accent1" : "accent1:-50", StrokeW = 1, VAlign = "center" }, page, new Point(x, y), L.T("shape_2")); }
        public void PlaceFloat(DrawObj o, int page, Point q, string action, Func<Doc, Doc> more = null, string wrap = "front")
        {
            var m = PageMatrix(page); if (!HitTest(m.Transform(q), Doc.Main, out _, out var pos, out _)) pos = Ed.Doc.Body.End; if (Ed.StoryId != Doc.Main) Ed.Enter(Doc.Main, pos); while (Ed.Story.Flat[pos.P].Cell != null && pos.P > 0) pos = new Pos(pos.P - 1, 0); pos = new Pos(pos.P, 0); double y = q.Y; string vr = "page"; _eol = false; if (Find(Doc.Main, pos, out int pp, out var h) && pp == page && !Pages[page].S.Vertical) { vr = "paragraph"; y = q.Y - h.L.Y; }
            Ed.Select(pos, pos); Ed.InsertObj(o with { Float = new Float { Wrap = wrap, HRel = "page", VRel = vr, X = q.X, Y = y, Z = Ed.Doc.Body.Flat.SelectMany(f => f.P.Runs).Select(r => (r.Obj as DrawObj)?.Float?.Z ?? 0).DefaultIfEmpty(0).Max() + 1 } }, action, null, more); Ed.Select(new Pos(Ed.Caret.P, Ed.Caret.O - 1), Ed.Caret);
        }
        private void Drawn()
        {
            string t = Tool; bool small = (_p - _p0).Length < 6; if (!ToPage(_p0, out int pg, out var a)) return; var m = PageMatrix(pg); m.Invert(); var b = m.Transform(_p); if (small) b = a + (t == "textbox" || t == "vtextbox" ? new Vector(150, 60) : new Vector(90, 60)); bool line = t is "shape:line" or "shape:straightConnector1" or "shape:leftRightArrowLine"; double w = Math.Abs(b.X - a.X), h = Math.Abs(b.Y - a.Y); if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) { if (line) { if (w > h * 2) h = 0; else if (h > w * 2) w = 0; else h = w; } else w = h = Math.Max(w, h); }
            var at = new Point(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)); Tool = null; ToolDone?.Invoke();
            if (t is "textbox" or "vtextbox") { string id = Ed.Doc.NewId("tb"); PlaceFloat(new ShapeObj { Kind = "rect", W = Math.Max(20, w), H = Math.Max(16, h), Fill = "FFFFFF", Stroke = "000000", StrokeW = 0.5, Story = id, Vertical = t == "vtextbox" }, pg, at, L.T("text_box"), d => d.With(id, new Story(new Core.Block[] { new Paragraph() }))); _storyPage = pg; Ed.Enter(id, default); return; }
            if (t.StartsWith("shape:")) { string k = t.Substring(6); PlaceFloat(new ShapeObj { Kind = k, W = Math.Max(line ? 0 : 4, w), H = Math.Max(line ? 0 : 4, h), FlipH = line && b.X < a.X, FlipV = line && b.Y < a.Y, Fill = line || Shapes.IsLine(k) ? null : "accent1", Stroke = line || Shapes.IsLine(k) ? "accent1" : "accent1:-50", StrokeW = 1, VAlign = "center" }, pg, at, L.T("shape_2")); }
        }
        private void InkDone()
        {
            if (_ink.Count < 2) { _ink = null; return; }
            if (!ToPage(_ink[0], out int pg, out _)) return; var m = PageMatrix(pg); m.Invert(); var ps = _ink.Select(p => m.Transform(p)).ToList(); _ink = null; var l = new List<Point> { ps[0] }; foreach (var p in ps) if ((p - l[l.Count - 1]).Length > 0.8) l.Add(p); if (l.Count < 2) return; double x0 = l.Min(p => p.X), y0 = l.Min(p => p.Y), w = Math.Max(0.5, l.Max(p => p.X) - x0), h = Math.Max(0.5, l.Max(p => p.Y) - y0); var sb = new System.Text.StringBuilder(); for (int i = 0; i < l.Count; i++) sb.Append(FormattableString.Invariant($"{(i == 0 ? "M" : " L")} {l[i].X - x0:0.#},{l[i].Y - y0:0.#}")); var (an, st) = (Ed.Caret, Ed.StoryId);
            PlaceFloat(new ShapeObj { Kind = "ink", Path = sb.ToString(), W = w, H = h, Stroke = PenColor, StrokeW = PenWidth, FillOpacity = Tool == "marker" ? 0.45 : 1 }, pg, new Point(x0, y0), L.T("pen")); Ed.Select(Ed.SelB, Ed.SelB);
        }
        private void Erase(Point pt)
        {
            for (int i = FirstVisible(); i <= LastVisible() && i < Pages.Count; i++) foreach (var o in Map(i).Objs) if (o.O is ShapeObj { Kind: "ink" } s && o.Story == Doc.Main && Local(o.M * PageMatrix(i), pt, out var q)) { if (q.X < -4 || q.Y < -4 || q.X > s.W + 4 || q.Y > s.H + 4) continue; if (!Shapes.Get(s).StrokeContains(new Pen(Brushes.Black, Math.Max(8 / Scale, s.StrokeW + 4)), q)) continue; if (Ed.StoryId != Doc.Main) Ed.Enter(Doc.Main, default); Ed.Select(new Pos(o.Para, o.Off), new Pos(o.Para, o.Off + 1)); Ed.DeleteSel(); return; }
        }
        private void Lasso() { var r = new Rect(_p0, _p); var l = new List<(Pos, Pos)>(); for (int i = FirstVisible(); i <= LastVisible() && i < Pages.Count; i++) foreach (var o in Map(i).Objs) { var b = new Rect(0, 0, o.O.W, o.O.H); b.Transform(o.M * PageMatrix(i)); if (r.Contains(b) && o.Story == Doc.Main) l.Add((new Pos(o.Para, o.Off), new Pos(o.Para, o.Off + 1))); } Tool = null; ToolDone?.Invoke(); if (l.Count == 0) return; if (Ed.StoryId != Doc.Main) Ed.Enter(Doc.Main, default); var z = l[l.Count - 1]; l.RemoveAt(l.Count - 1); Ed.Select(z.Item1, z.Item2); if (l.Count > 0) Ed.SetExtra(l); }

        // ---- カーソル形とヒント ----
        private void Hover(Point pt)
        {
            Cursor c = Cursors.IBeam; string tip = null; if (Pages.Count == 0) return; if (Tool != null) c = Tool == "painter" ? Cursors.Pen : Tool is "eraser" or "terase" ? Cursors.Hand : Tool == "tpen" ? Cursors.Pen : Tool is "pen" or "marker" ? Cursors.Pen : Cursors.Cross;
            else if (ObjHit(out int hp) is { } ho && !Locked && HandleCur(ho, hp, pt) is { } hc) c = hc;
            else if (ObjAt(pt, out int pg) is { } o && !(o.O is ShapeObj { Story: { } } && Inner(o, pg, pt))) { c = Locked ? Cursors.Arrow : Cursors.SizeAll; tip = o.O.Alt; }
            else if (!Locked && EdgeAt(pt, out _, out _, out bool col, out _)) c = col ? Cursors.SizeWE : Cursors.SizeNS;
            else if (InMargin(pt, out _)) c = Cursors.Arrow;
            else if (TopOfTable(pt, out _)) c = Cursors.ScrollS;
            else { bool over = false; for (int i = FirstVisible(); i <= LastVisible() && i < Pages.Count; i++) over |= PageRect(i).Contains(pt); if (!over) c = Cursors.Arrow; else if (HitTest(pt, null, out var st, out var p, out _)) { var r = Ed.Doc[st][p.P].RunAt(Math.Min(p.O, Math.Max(0, Ed.Doc[st][p.P].Len - 1)), out int rs); if (r != null && _hitLine != null && pt.X <= (CaretOf(st, new Pos(p.P, rs + r.Text.Length))?.X ?? 1e9) + 400) { if (r.F.Link != null) { tip = (r.F.Link.StartsWith("#") ? L.T("in_this_document") + r.F.Link.Substring(1) : r.F.Link) + L.T("ctrl_click_to_open"); if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 || Locked) c = Cursors.Hand; } else if (r.F.Comments != null && Eng.Opt.Markup == "all") tip = string.Join("\n", Editor.Split(r.F.Comments).Select(id => Ed.Doc.Comments.FirstOrDefault(q => q.Id == id)).Where(q => q != null).Select(q => q.Author + ": " + q.Text)); else if (r.F.Ins != null && Eng.Opt.Markup == "all") tip = L.F("inserted_at", r.F.Ins.Author, r.F.Ins.Date); else if (r.F.Del != null && Eng.Opt.Markup == "all") tip = L.F("deleted_at", r.F.Del.Author, r.F.Del.Date); else if (r.Obj is NoteRef n && Ed.Doc[n.Id] is { } ns) tip = ns.Text(default, ns.End).Trim('￼', ' '); else if (r.Obj is FormObj) c = Cursors.Hand; } } }
            _sf.Cursor = c; if (tip != _tipText) { HideTip(); _tipText = tip; if (!string.IsNullOrWhiteSpace(tip)) { _tip ??= new System.Windows.Controls.ToolTip { PlacementTarget = _sf, Placement = System.Windows.Controls.Primitives.PlacementMode.Mouse, MaxWidth = 420 }; _tip.Content = new System.Windows.Controls.TextBlock { Text = tip, TextWrapping = TextWrapping.Wrap }; _tip.IsOpen = true; } }
        }
        private Rect? CaretOf(string st, Pos p) { if (!Find(st, p, out int pi, out var h)) return null; var (x, y, hh) = CaretBox(h, p.O); var r = new Rect(x, y, 0.01, hh); r.Transform(h.M * PageMatrix(pi)); return r; }
        private void HideTip() { if (_tip != null) _tip.IsOpen = false; _tipText = null; }
        private Cursor HandleCur(PageMap.ObjHit o, int pg, Point pt) { var m = o.M * PageMatrix(pg); if ((RotHandle(m, o.O) - pt).Length < 9) return Cursors.Hand; for (int i = 0; i < 8; i++) if ((m.Transform(new Point(Hs[i].X * o.O.W, Hs[i].Y * o.O.H)) - pt).Length < 8) return (i % 4) switch { 0 => Cursors.SizeNWSE, 1 => Cursors.SizeNS, 2 => Cursors.SizeNESW, _ => Cursors.SizeWE }; return null; }

        // ---- ドラッグ アンド ドロップ ----
        private Frag _drag; private (string S, Pos A, Pos B) _from;
        private void DragText()
        {
            _drag = Ed.CopyFrag(); if (_drag == null) return; _from = (Ed.StoryId, Ed.SelA, Ed.SelB); var d = new DataObject(); d.SetText(Ed.SelText); try { DragDrop.DoDragDrop(_sf, d, DragDropEffects.Copy | DragDropEffects.Move); } catch (System.Runtime.InteropServices.COMException) { }
            _drag = null; DropAt = null; _sf.DrawOver();
        }
        private void Over(DragEventArgs e)
        {
            e.Handled = true; if (Locked) { e.Effects = DragDropEffects.None; return; }
            var pt = e.GetPosition(_sf); if (e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effects = DragDropEffects.Copy; return; }
            e.Effects = _drag != null && (e.KeyStates & DragDropKeyStates.ControlKey) == 0 ? DragDropEffects.Move : DragDropEffects.Copy; if (pt.Y < 20) VS.Value -= 20; else if (pt.Y > _sf.ActualHeight - 20) VS.Value += 20; if (HitTest(pt, Ed.StoryId, out _, out var p, out _)) { DropAt = p; _sf.DrawOver(); }
        }
        private void Dropped(DragEventArgs e)
        {
            e.Handled = true; DropAt = null; if (Locked) return; var pt = e.GetPosition(_sf); if (e.Data.GetData(DataFormats.FileDrop) is string[] fs) { if (HitTest(pt, Ed.StoryId, out _, out var q, out _)) Ed.Select(q, q); DropFiles?.Invoke(fs); return; }
            if (!HitTest(pt, null, out var st, out var p, out _)) return;
            if (_drag != null) { bool copy = (e.KeyStates & DragDropKeyStates.ControlKey) != 0; var (fs0, a, b) = _from; if (st == fs0 && p >= a && p <= b) return; if (copy) { Ed.Enter(st, p); Ed.Paste(_drag, "source", L.T("drag")); } else if (st == fs0 && p < a) { Ed.DeleteSel(); Ed.Select(p, p); Ed.Paste(_drag, "source", L.T("move")); } else { Ed.Enter(st, p); Ed.Paste(_drag, "source", L.T("move")); var (c, s) = (Ed.Caret, Ed.StoryId); Ed.Enter(fs0, a); Ed.Select(a, b); Ed.DeleteSel(); if (s != fs0) Ed.Enter(s, c); } }
            else if (e.Data.GetData(DataFormats.UnicodeText) is string t) { Ed.Enter(st, p); Ed.InsertText(t, null); }
        }
    }
}
