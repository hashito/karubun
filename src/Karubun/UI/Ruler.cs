using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Karubun.Core;
using Karubun.Layout;

namespace Karubun.UI
{
    /// <summary>余白・インデント・タブをドラッグで変えられるルーラー。</summary>
    public sealed class Ruler : FrameworkElement
    {
        private readonly MainWindow _w; private readonly bool _v; private string _drag; private double _val, _tab0; private TabStop[] _tabs;
        public Ruler(MainWindow w, bool vertical) { _w = w; _v = vertical; if (vertical) Width = 20; else Height = 22; ClipToBounds = true; ToolTip = vertical ? null : L.T("drag_to_change_margins_and_indents"); }
        private Editor Ed => _w.Ed;
        private bool Geo(out double k, out double o, out Karubun.Layout.Page p)
        {
            k = o = 0; p = null; var v = _w.V; if (v.Pages.Count == 0 || v.Fluid) return false; int i = Math.Min(v.CurPage, v.Pages.Count - 1); p = v.Pages[i]; var r = v.PageRect(i); k = v.Scale; o = _v ? r.Y : r.X; return true;
        }
        private double Left0(Karubun.Layout.Page p) { var h = _w.V.CaretRect() is { } ? _w.V.Find(Ed.StoryId, Ed.Caret, out int pg, out var l) && pg == p.Index ? l : null : null; if (h == null || Ed.StoryId != Doc.Main || p.S.Vertical) return p.S.Left + p.S.Gutter; foreach (var c in _w.V.Map(p.Index).Cells) if (c.C.Story == Ed.StoryId && Ed.Caret.P >= c.C.First && Ed.Caret.P <= c.C.Last) return c.C.X + 5.4; if (p.S.Cols > 1) { double x = p.S.Left, cw = (p.S.W - p.S.Left - p.S.Right - (p.S.Cols - 1) * p.S.ColGap) / p.S.Cols; for (int i = 0; i < p.S.Cols; i++) { double w = p.S.ColW != null && i < p.S.ColW.Length ? p.S.ColW[i] : cw; if (h.L.X < x + w + p.S.ColGap / 2) return x; x += w + p.S.ColGap; } } return p.S.Left + p.S.Gutter; }
        protected override void OnRender(DrawingContext dc)
        {
            double L = _v ? ActualHeight : ActualWidth, T = _v ? ActualWidth : ActualHeight; dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, ActualWidth, ActualHeight)); dc.DrawLine(Ui.Edge, _v ? new Point(T - 0.5, 0) : new Point(0, T - 0.5), _v ? new Point(T - 0.5, L) : new Point(L, T - 0.5)); if (!Geo(out double k, out double o, out var p)) return; double len = _v ? p.H : p.W, a = _v ? p.S.Top : Left0(p), b = _v ? p.H - p.S.Bottom : p.W - p.S.Right; if (_drag == "ml") a = _val; if (_drag == "mr") b = _val;
            void rect(double x0, double x1, Brush br) { double s = o + x0 * k, e = o + x1 * k; if (e > s) dc.DrawRectangle(br, null, _v ? new Rect(3, s, T - 8, e - s) : new Rect(s, 4, e - s, T - 10)); }
            rect(0, _v ? a : p.S.Left, Ui.Desk); rect(b, len, Ui.Desk); double cm = 72 / 2.54, step = k * cm < 22 ? 2 : 1; for (double i = -Math.Floor(a / cm); a + i * cm <= len; i += step / 2) { double x = o + (a + i * cm) * k; if (x < -20 || x > L + 20) continue; if (Math.Abs(i % step) < 0.01 && i != 0) { var t = Ui.Fmt(Math.Abs(i).ToString("0"), 9, Ui.Sub); if (_v) dc.DrawText(t, new Point((T - 4 - t.Width) / 2, x - t.Height / 2)); else dc.DrawText(t, new Point(x - t.Width / 2, (T - 2 - t.Height) / 2)); } else if (i != 0) dc.DrawLine(Ui.Edge, _v ? new Point(6, x) : new Point(x, 8), _v ? new Point(T - 8, x) : new Point(x, T - 9)); }
            if (_v || p.S.Vertical) return; var f = Ed.CurPara(); double il = _drag == "il" || _drag == "ib" ? _val : f.IndL ?? 0, fi = _drag == "fi" ? _val - il : _drag == "il" ? (f.IndL ?? 0) + (f.First ?? 0) - il : f.First ?? 0, ir = _drag == "ir" ? _val : f.IndR ?? 0; void tri(double x, bool down) { x = Math.Round(o + x * k) + 0.5; double y = down ? 1 : T - 2, s = down ? 1 : -1; var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new Point(x - 4, y), true, true); c.LineTo(new Point(x + 4, y), true, false); c.LineTo(new Point(x + 4, y + 3 * s), true, false); c.LineTo(new Point(x, y + 7 * s), true, false); c.LineTo(new Point(x - 4, y + 3 * s), true, false); } dc.DrawGeometry(Brushes.White, new Pen(Ui.Accent, 1), g); }
            tri(a + il + fi, true); tri(a + il, false); tri(b - ir, false);
            foreach (var t in _drag == "tab" ? _tabs : f.Tabs ?? new TabStop[0]) { double x = Math.Round(o + (a + t.Pos) * k) + 0.5; var pen = new Pen(Ui.Ink, 1.5); dc.DrawLine(pen, new Point(x, 9), new Point(x, T - 4)); if (t.Kind is "left") dc.DrawLine(pen, new Point(x, T - 4), new Point(x + 5, T - 4)); else if (t.Kind == "right") dc.DrawLine(pen, new Point(x - 5, T - 4), new Point(x, T - 4)); else if (t.Kind != "bar") dc.DrawLine(pen, new Point(x - 4, T - 4), new Point(x + 4, T - 4)); if (t.Kind == "decimal") dc.DrawEllipse(Ui.Ink, null, new Point(x + 4, T - 8), 1, 1); }
        }
        private string Hit(Point pt, out double at)
        {
            at = 0; if (!Geo(out double k, out double o, out var p)) return null; double m = _v ? pt.Y : pt.X, a = _v ? p.S.Top : Left0(p), b = _v ? p.H - p.S.Bottom : p.W - p.S.Right; at = (m - o) / k; bool near(double v) => Math.Abs(o + v * k - m) < 5; if (!_v && !p.S.Vertical) { var f = Ed.CurPara(); double il = a + (f.IndL ?? 0); if (pt.Y < 9 && near(il + (f.First ?? 0))) return "fi"; if (pt.Y > 11 && f.Tabs?.Any(t => near(a + t.Pos)) == true) return "tab"; if (pt.Y > 11 && near(il)) return "il"; if (pt.Y > 11 && near(b - (f.IndR ?? 0))) return "ir"; }
            if (near(_v ? a : p.S.Left)) return "ml"; if (near(b)) return "mr"; return !_v && at > a && at < b ? "new" : null;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            var pt = e.GetPosition(this); if (_drag == null) { var h = Hit(pt, out _); Cursor = h is "ml" or "mr" ? _v ? Cursors.SizeNS : Cursors.SizeWE : Cursors.Arrow; return; }
            if (!Geo(out double k, out double o, out var p)) return; double at = ((_v ? pt.Y : pt.X) - o) / k, g = (Keyboard.Modifiers & ModifierKeys.Alt) != 0 ? 0.1 : 72 / 25.4 * 2.5 / 2, a = _v ? p.S.Top : Left0(p), b = _v ? p.H - p.S.Bottom : p.W - p.S.Right; double sn(double v) => Math.Round(v / g) * g;
            if (_drag == "tab") { double v = sn(at - a); _tabs = _tabs.Select(t => Math.Abs(t.Pos - _tab0) < 0.01 ? t with { Pos = v } : t).ToArray(); _tab0 = v; } else _val = _drag switch { "ml" => Math.Max(0, Math.Min(b - 30, sn(at))), "mr" => Math.Min(_v ? p.H : p.W, Math.Max(a + 30, sn(at))), "ir" => Math.Max(0, sn(b - at)), _ => sn(at - a) }; InvalidateVisual();
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (Ed.ReadOnly) return; var h = Hit(e.GetPosition(this), out double at); if (h == null || !Geo(out double k, out _, out var p)) return; double a = _v ? p.S.Top : Left0(p); if (e.ClickCount == 2) { _w.Run(h is "ml" or "mr" ? "pagesetup" : h is "tab" or "new" ? "tabs" : "para"); return; }
            if (h == "new") { double v = Math.Round((at - a) / 7.0875) * 7.0875; Ed.ApplyPara(f => f with { Tabs = (f.Tabs ?? new TabStop[0]).Append(new TabStop(v)).OrderBy(t => t.Pos).ToArray() }, L.T("tab")); return; }
            _drag = h; var c = Ed.CurPara(); if (h == "tab") { _tabs = c.Tabs; _tab0 = _tabs.OrderBy(t => Math.Abs(a + t.Pos - at)).First().Pos; }
            _val = h switch { "ml" => _v ? p.S.Top : p.S.Left, "mr" => _v ? p.H - p.S.Bottom : p.W - p.S.Right, "ir" => c.IndR ?? 0, "fi" => (c.IndL ?? 0) + (c.First ?? 0), _ => c.IndL ?? 0 }; CaptureMouse();
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (_drag == null) return; var d = _drag; double y = e.GetPosition(this).Y; _drag = null; ReleaseMouseCapture(); if (!Geo(out _, out _, out var p)) return; double v = _val; switch (d) { case "ml": Ed.SetSect(s => _v ? s with { Top = v } : s with { Left = v }, "section", L.T("margins")); break; case "mr": Ed.SetSect(s => _v ? s with { Bottom = p.H - v } : s with { Right = p.W - v }, "section", L.T("margins")); break; case "ir": Ed.ApplyPara(f => f with { IndR = v }, L.T("right_indent_2")); break; case "fi": Ed.ApplyPara(f => f with { First = v - (f.IndL ?? 0) }, L.T("first_line_indent")); break; case "il": Ed.ApplyPara(f => f with { First = (f.IndL ?? 0) + (f.First ?? 0) - v, IndL = v }, L.T("hanging_indent_2")); break; case "tab": { var t = y > ActualHeight + 20 ? _tabs.Where(x => Math.Abs(x.Pos - _tab0) > 0.01).ToArray() : _tabs; Ed.ApplyPara(f => f with { Tabs = t }, L.T("tab")); break; } }
            InvalidateVisual(); _w.V.Focus();
        }
    }
}
