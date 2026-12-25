using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Karubun.Core;

namespace Karubun.Layout
{
    /// <summary>ページを DrawingContext に描く。画面・印刷・PDF で同じコードを使う。座標はポイント。</summary>
    public sealed class Renderer
    {
        public Engine E; public bool ForPrint; public bool ShowGrid; public bool Dark; private List<(Rect R, string C)> _fills; public string DimBody; // DimBody: ヘッダー編集中など薄く描く対象（body / hf）
        public HashSet<(string, int, int)> Misspelled;
        private Theme T => E.D.Theme;
        private bool Night => Dark && !ForPrint && E.D.Set.PageColor == null;
        private bool All => E.Opt.Markup == "all";
        private static readonly string[] Authors = { "C00000", "2E75B6", "548235", "7030A0", "C55A11", "008080" };
        public static string AuthorColor(string a) => Authors[(a ?? "").Aggregate(0, (h, c) => (h * 31 + c) & 0xFFFF) % Authors.Length];

        public void Page(DrawingContext dc, Page p, int pages)
        {
            var set = E.D.Set; string pc = T.Hex(set.PageColor); dc.DrawRectangle(pc != null ? Paint.Brush(pc) : Night ? Paint.Brush("212327") : Brushes.White, null, new Rect(0, 0, p.W, p.H)); if (p.Blank) return;
            if (E.Opt.Mode == "print") { Watermark(dc, p); if (p.S.PageBorders != null) Edges(dc, new Rect(24, 24, p.W - 48, p.H - 48), p.S.PageBorders); if (!E.Opt.NoHF) { E.EnsureHF(p, pages); bool dim = DimBody != "body" && !ForPrint; if (dim) dc.PushOpacity(0.5); Items(dc, p.HF, false); if (dim) dc.Pop(); } }
            bool v = p.S.Vertical; if (v) dc.PushTransform(new MatrixTransform(0, 1, -1, 0, p.W, 0)); if (DimBody == "body" && !ForPrint) dc.PushOpacity(0.5);
            if (p.S.Manuscript != null) Manuscript(dc, p); else if (ShowGrid && !ForPrint) { double g = p.S.GridPitch > 0 ? p.S.GridPitch : 18; var pen = Paint.Pen("D6E4F0", 0.4); for (double y = p.BodyTop; y <= p.BodyBottom + 0.5; y += g) dc.DrawLine(pen, new Point(p.BodyLeft, y), new Point(p.BodyRight, y)); }
            Items(dc, p.Items, v); if (DimBody == "body" && !ForPrint) dc.Pop(); if (v) dc.Pop();
            if (!ForPrint && All && E.Opt.Mode == "print") foreach (var l in p.Items.OfType<PLine>()) if (l.Line.Segs.Any(s => s.F != null && (s.F.Ins != null || s.F.Del != null || s.F.FmtChanged))) { if (v) continue; dc.DrawRectangle(Paint.Brush("C00000"), null, new Rect(p.BodyLeft - 14, l.Y, 1, l.Line.H)); }
        }
        private void Manuscript(DrawingContext dc, Page p)
        {
            var s = p.S; int nc = Math.Max(1, s.GridChars); double cw = (p.BodyRight - p.BodyLeft) / nc, lh = s.GridPitch; var pen = Paint.Pen("7FB77E", 0.5); int nl = (int)Math.Floor((p.BodyBottom - p.BodyTop) / lh + 0.01);
            for (int i = 0; i < nl; i++) { double y = p.BodyTop + i * lh + (lh - cw) / 2; if (s.Manuscript == "lines") { dc.DrawLine(pen, new Point(p.BodyLeft, p.BodyTop + (i + 1) * lh), new Point(p.BodyRight, p.BodyTop + (i + 1) * lh)); continue; } if (s.Manuscript == "frame") continue; dc.DrawRectangle(null, pen, new Rect(p.BodyLeft, y, cw * nc, cw)); for (int c = 1; c < nc; c++) dc.DrawLine(pen, new Point(p.BodyLeft + c * cw, y), new Point(p.BodyLeft + c * cw, y + cw)); }
            dc.DrawRectangle(null, Paint.Pen("7FB77E", 1), new Rect(p.BodyLeft - 1, p.BodyTop - 1, cw * nc + 2, nl * lh + 2));
        }
        private void Watermark(DrawingContext dc, Page p)
        {
            var s = E.D.Set; if (s.WatermarkImg != null && Image(s.WatermarkImg) is { } im) { double w = p.W * 0.7, h = w * im.PixelHeight / im.PixelWidth; dc.PushOpacity(0.2); dc.DrawImage(im, new Rect((p.W - w) / 2, (p.H - h) / 2, w, h)); dc.Pop(); }
            if (string.IsNullOrEmpty(s.Watermark)) return; var f = E.Resolve(E.D.Styles.DefC, new CharFmt { Font = "游ゴシック", FontEA = "游ゴシック", Size = 100 }); var l = E.Shape(s.Watermark, f); double tw = l.Sum(x => x.W), k = Math.Min(460, s.Watermark.Length * 115) / tw;
            dc.PushTransform(new TranslateTransform(p.W / 2, p.H / 2)); if (s.WatermarkDiag) dc.PushTransform(new RotateTransform(-45)); dc.PushTransform(new ScaleTransform(k, k)); foreach (var g in l) Glyphs(dc, g, g.X - tw / 2, 35, Paint.Brush(T.Hex(s.WatermarkColor) ?? "C0C0C0", 0.5)); dc.Pop(); if (s.WatermarkDiag) dc.Pop(); dc.Pop();
        }

        /// <summary>ダーク表示では、暗い色の文字や線を読める明るさまで上げる。</summary>
        private string Lit(string c) { if (!Night || c == null) return c; int v = Convert.ToInt32(c, 16), r = v >> 16 & 255, g = v >> 8 & 255, b = v & 255; int y = (r * 299 + g * 587 + b * 114) / 1000; if (y >= 120) return c; if (Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) < 24) return "E6E6E6"; double k = (150 - y) / (255.0 - y); int m(int q) => (int)(q + (255 - q) * k); return $"{m(r):X2}{m(g):X2}{m(b):X2}"; }
        public void Items(DrawingContext dc, List<PItem> items, bool vertical)
        {
            var was = _fills; _fills = null; foreach (var i in items) if (i is PRect { Fill: { } fc } q) (_fills ??= new()).Add((new Rect(q.X, q.Y, Math.Max(0, q.W), Math.Max(0, q.H)), fc));
            foreach (var o in items.OfType<PObj>().Where(o => o.O.Float?.Wrap == "behind").OrderBy(o => o.O.Float.Z)) Obj(dc, o.O, o.X, o.Y, o.Inner, vertical);
            foreach (var i in items) if (i is PRect r) { string fill = i is PCell { Deleted: true } && All ? "F8D7DA" : i is PCell { Inserted: true } && All ? "DDEBF7" : r.Fill; if (fill != null) dc.DrawRectangle(Paint.Brush(fill), null, new Rect(r.X, r.Y, r.W, r.H)); }
            foreach (var i in items) if (i is PRect r) { if (r.B != null) Edges(dc, new Rect(r.X, r.Y, r.W, r.H), r.B); if (r is PCell && ShowTableGrid && !ForPrint && r.B?.Top?.Visible != true && r.B?.Bottom?.Visible != true) dc.DrawRectangle(null, GridPen, new Rect(r.X, r.Y, r.W, r.H)); if (r.Diag != null) dc.DrawLine(Paint.Pen("000000", 0.5), new Point(r.X, r.Diag == "down" ? r.Y : r.Y + r.H), new Point(r.X + r.W, r.Diag == "down" ? r.Y + r.H : r.Y)); }
            foreach (var i in items) switch (i) { case PLine l: Text(dc, l, vertical); break; case PRule r: dc.DrawLine(BPen(r.B), new Point(r.X, r.Y), new Point(r.X2, r.Y2)); break; case PText t: foreach (var s in t.S) Glyphs(dc, s, t.X + s.X, t.Y, Paint.Brush(s.F.Color ?? "000000")); break; case PRot t: dc.PushTransform(new MatrixTransform(0, 1, -1, 0, t.X, t.Y)); Items(dc, t.Items, true); dc.Pop(); break; }
            foreach (var o in items.OfType<PObj>().Where(o => o.O.Float?.Wrap != "behind").OrderBy(o => o.O.Float?.Z ?? 0)) Obj(dc, o.O, o.X, o.Y, o.Inner, vertical); _fills = was;
        }
        public bool ShowTableGrid = true; private static readonly Pen GridPen = Paint.Pen("B8CCE4", 0.4, "dash");
        private Pen BPen(Border b) => Paint.Pen(Lit(T.Hex(b.Color) ?? "000000"), Math.Max(0.25, b.Width), b.Style);
        private void Edges(DrawingContext dc, Rect r, Borders b)
        {
            void e(Border x, Point p, Point q, Vector n) { if (x == null || !x.Visible) return; var pen = BPen(x); if (x.Style is "double" or "triple") { dc.DrawLine(pen, p - n * x.Width, q - n * x.Width); dc.DrawLine(pen, p + n * x.Width, q + n * x.Width); if (x.Style == "triple") dc.DrawLine(pen, p, q); } else if (x.Style == "wave") Wave(dc, pen, p, q); else dc.DrawLine(pen, p, q); }
            e(b.Top, r.TopLeft, r.TopRight, new Vector(0, 1)); e(b.Bottom, r.BottomLeft, r.BottomRight, new Vector(0, 1)); e(b.Left, r.TopLeft, r.BottomLeft, new Vector(1, 0)); e(b.Right, r.TopRight, r.BottomRight, new Vector(1, 0));
        }
        private static void Wave(DrawingContext dc, Pen pen, Point a, Point b) { var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(a, false, false); var v = b - a; double len = v.Length; if (len < 1) return; v /= len; var n = new Vector(-v.Y, v.X); int i = 0; for (double d = 1.5; d < len; d += 1.5) c.LineTo(a + v * d + n * (i++ % 2 == 0 ? 0.9 : -0.9), true, false); } g.Freeze(); dc.DrawGeometry(null, pen, g); }

        // ---- 文字 ----
        public static void Glyphs(DrawingContext dc, Seg s, double x, double y, Brush b, double scale = 1)
        {
            if (s.G == null || s.G.Length == 0 || b == null || s.Size < 0.1) return; bool any = false; foreach (var c in s.Text) if (c != ' ' && c != '​' && c != '‍' && c != '　') { any = true; break; }
            if (!any) return;
            var adv = new double[s.A.Length]; for (int i = 0; i < adv.Length; i++) adv[i] = s.A[i] / scale;
            var run = new GlyphRun(s.Face.GT, 0, false, s.Size, 1.25f, s.G, new Point(0, 0), adv, null, s.Text.ToCharArray(), null, null, null, null); if (scale != 1) { dc.PushTransform(new MatrixTransform(scale, 0, 0, 1, x, y)); dc.DrawGlyphRun(b, run); dc.Pop(); } else { dc.PushTransform(new TranslateTransform(x, y)); dc.DrawGlyphRun(b, run); dc.Pop(); }
        }
        private static void Upright(DrawingContext dc, Seg s, double x, double cy, Brush b)
        {
            for (int i = 0; i < s.G.Length; i++) { if (s.Text[i] is not (' ' or '　' or '‍' or '​') && s.A[i] > 0) { double w = s.Face.Adv(s.G[i]) * s.Size; var one = new Seg { Face = s.Face, Size = s.Size, G = new[] { s.G[i] }, A = new[] { (float)w }, Text = s.Text[i].ToString() }; dc.PushTransform(new MatrixTransform(0, -1, 1, 0, x + s.Size * 0.5, cy)); Glyphs(dc, one, -w / 2, s.Size * 0.38, b); dc.Pop(); } x += s.A[i]; }
        }
        private string Auto(string back) { if (back == null) return Night ? "E6E6E6" : "000000"; int v = Convert.ToInt32(back, 16); return ((v >> 16 & 255) * 299 + (v >> 8 & 255) * 587 + (v & 255) * 114) / 1000 < 100 ? "FFFFFF" : "000000"; }

        private void Text(DrawingContext dc, PLine pl, bool vertical)
        {
            var l = pl.Line; double by = pl.Y + l.Base; bool marks = E.Opt.Marks && !ForPrint; string back = T.Hex(pl.PL.F.Shade); if (back == null && _fills != null) foreach (var (r, c) in _fills) if (r.Contains(pl.X + 1, pl.Y + l.H / 2)) back = c;
            foreach (var s in l.Segs)
            {
                var f = s.F; if (f == null) continue; double x = pl.X + s.X, top = by - f.L.Asc * s.Size * 0.95 - f.Raise, hh = (f.L.Asc + f.L.Desc) * s.Size; if (hh > l.H) { top = pl.Y; hh = l.H; }
                string bg = f.Highlight ?? f.Shade; if (bg != null) dc.DrawRectangle(Paint.Brush(bg), null, new Rect(x, top, s.W, hh)); if (f.Comments != null && All && !ForPrint && s.W > 0) dc.DrawRectangle(Paint.Brush("FFE699", 0.45), null, new Rect(x, pl.Y, s.W, l.H));
                string col = f.Color == null ? Auto(bg ?? back) : (bg ?? back) == null ? Lit(f.Color) : f.Color; if (All) { if (f.Del != null) col = AuthorColor(f.Del.Author); else if (f.Ins != null) col = AuthorColor(f.Ins.Author); }
                var br = Paint.Brush(col); double y = by - f.Raise;
                if (s.Kind == 'b') { Box(dc, s.Box, x, y, col, vertical); if (marks && s.Box is MathBoxRef) { } }
                else if (s.Kind == 't')
                {
                    if (s.Upright) Upright(dc, s, x, pl.Y + l.H / 2 - f.Raise, br);
                    else
                    {
                        if (f.Glow != null) foreach (var d in new[] { -1.2, 0, 1.2 }) foreach (var q in new[] { -1.2, 0, 1.2 }) Glyphs(dc, s, x + d, y + q, Paint.Brush(f.Glow, 0.3), f.Scale); if (f.Shadow) Glyphs(dc, s, x + s.Size * 0.05, y + s.Size * 0.05, Paint.Brush("808080", 0.6), f.Scale); if (f.Emboss || f.Imprint) { Glyphs(dc, s, x + (f.Emboss ? 0.5 : -0.5), y + (f.Emboss ? 0.5 : -0.5), Paint.Brush("808080"), f.Scale); br = Paint.Brush(f.Color ?? "D9D9D9"); }
                        if (f.Outline) { var g = new GeometryGroup(); double cx = x; for (int i = 0; i < s.G.Length; i++) { var o = s.Face.GT.GetGlyphOutline(s.G[i], s.Size, s.Size).Clone(); o.Transform = new TranslateTransform(cx, y); g.Children.Add(o); cx += s.A[i]; } dc.DrawGeometry(Brushes.White, Paint.Pen(col, Math.Max(0.3, s.Size * 0.025)), g); } else Glyphs(dc, s, x, y, br, f.Scale);
                    }
                    if (f.Emphasis != null) { double cx = x; for (int i = 0; i < s.A.Length; i++) { if (!char.IsWhiteSpace(s.Text[i]) && s.A[i] > 0) { var c = new Point(cx + s.A[i] / 2, f.Emphasis == "underDot" ? y + s.Size * 0.3 : y - s.Size * 0.95); double r = s.Size * 0.07; if (f.Emphasis == "circle") dc.DrawEllipse(null, Paint.Pen(col, 0.4), c, r, r); else if (f.Emphasis == "comma") dc.DrawLine(Paint.Pen(col, r * 1.3), c + new Vector(-r, -r), c + new Vector(r, r)); else dc.DrawEllipse(br, null, c, r, r); } cx += s.A[i]; } }
                }
                else if (s.Kind == '\t') { if (s.Leader != null && s.W > 4) { string ch = s.Leader switch { "dot" => ".", "hyphen" => "-", "underscore" => "_", "middleDot" => "·", _ => "." }; ushort g = f.L.Glyph(ch[0]); double a = f.L.Adv(g) * s.Size; if (ch == ".") a *= 1.15; int n = (int)((s.W - 3) / a); if (n > 0) Glyphs(dc, new Seg { Face = f.L, Size = s.Size, G = Enumerable.Repeat(g, n).ToArray(), A = Enumerable.Repeat((float)a, n).ToArray(), Text = new string(ch[0], n) }, x + s.W - n * a - 1, y, br); } if (marks) Arrow(dc, x + 2, y - s.Size * 0.3, Math.Max(4, Math.Min(s.W - 3, 14))); }
                if (marks) Marks(dc, s, x, y);
                double ux = x, uw = s.W; if (f.Underline != null && uw > 0 && (f.Underline != "words" || s.Text?.Trim().Length > 0)) Under(dc, f.Underline, f.UColor ?? col, ux, vertical ? pl.Y + l.H / 2 + s.Size * 0.62 : y + s.Size * 0.13, uw, s.Size);
                if (All && f.Del != null) dc.DrawLine(Paint.Pen(col, 0.7), new Point(x, y - s.Size * 0.28), new Point(x + s.W, y - s.Size * 0.28)); else if (All && f.Ins != null && s.W > 0) dc.DrawLine(Paint.Pen(col, 0.6), new Point(x, y + s.Size * 0.14), new Point(x + s.W, y + s.Size * 0.14));
                if (f.Strike) dc.DrawLine(Paint.Pen(col, Math.Max(0.4, s.Size * 0.05)), new Point(x, y - s.Size * 0.28), new Point(x + s.W, y - s.Size * 0.28)); if (f.DStrike) { dc.DrawLine(Paint.Pen(col, 0.5), new Point(x, y - s.Size * 0.33), new Point(x + s.W, y - s.Size * 0.33)); dc.DrawLine(Paint.Pen(col, 0.5), new Point(x, y - s.Size * 0.22), new Point(x + s.W, y - s.Size * 0.22)); }
                if (f.Border != null) dc.DrawRectangle(null, BPen(f.Border), new Rect(x, top, s.W, hh));
                if (f.Hidden) Under(dc, "dotted", "808080", x, y + s.Size * 0.15, s.W, s.Size);
                if (Misspelled != null && s.Kind == 't' && !s.Atom && pl.Story != null && !ForPrint) Spell(dc, pl, s, x, y);
            }
            if (pl.L == 0) { if (pl.PL.Label is { } lb) { if (lb.F.E == lb.Face && vertical && !char.IsDigit(lb.Text[0])) Upright(dc, lb, pl.X + pl.PL.LabelX, pl.Y + l.H / 2, Paint.Brush(lb.F.Color ?? Auto(back))); else Glyphs(dc, lb, pl.X + pl.PL.LabelX, by, Paint.Brush(lb.F.Color ?? Auto(back))); } if (pl.PL.Drop is { } d) Glyphs(dc, d, pl.X + (pl.PL.F.IndL ?? 0), pl.Y + pl.PL.DropY, Paint.Brush(d.F.Color ?? "000000")); }
            if (marks && pl.L == pl.PL.Lines.Length - 1 && pl.Story != null) { double x = pl.X + (l.Segs.Length > 0 ? l.Segs[l.Segs.Length - 1].X + l.Segs[l.Segs.Length - 1].W : l.X); Sym(dc, "↵", x + 1, by, 9, pl.PL.P.MarkF.Del != null ? "C00000" : "4A90D9"); if (pl.PL.P.Sect != null) Sym(dc, L.T("section_break_2"), x + 14, by, 8, "4A90D9"); }
        }
        private void Spell(DrawingContext dc, PLine pl, Seg s, double x, double y) { foreach (var (st, p, o) in Misspelled) { if (p != pl.Para || st != pl.Story) continue; int len = o & 0xFF, off = o >> 8; int a = Math.Max(off, s.Off), b = Math.Min(off + len, s.Off + s.Len); if (a >= b) continue; double x0 = x, w = 0; for (int i = 0; i < s.A.Length; i++) { if (s.Off + i < a) x0 += s.A[i]; else if (s.Off + i < b) w += s.A[i]; } Wave(dc, Paint.Pen("E03C31", 0.6), new Point(x0, y + s.Size * 0.16), new Point(x0 + w, y + s.Size * 0.16)); } }
        private static void Arrow(DrawingContext dc, double x, double y, double w) { var p = Paint.Pen("4A90D9", 0.6); dc.DrawLine(p, new Point(x, y), new Point(x + w, y)); dc.DrawLine(p, new Point(x + w - 2.5, y - 2), new Point(x + w, y)); dc.DrawLine(p, new Point(x + w - 2.5, y + 2), new Point(x + w, y)); }
        private void Sym(DrawingContext dc, string t, double x, double y, double size, string color) { var f = E.Resolve(E.D.Styles.DefC, size == 9 ? MarkF : SmallF); foreach (var s in E.Shape(t, f)) Glyphs(dc, s, x + s.X, y, Paint.Brush(color)); }
        private static readonly CharFmt MarkF = new() { Font = "Segoe UI Symbol", FontEA = "Yu Gothic", Size = 9 }, SmallF = new() { Font = "Segoe UI Symbol", FontEA = "Yu Gothic", Size = 8 };
        private void Marks(DrawingContext dc, Seg s, double x, double y)
        {
            if (s.Kind == 't' && !s.Atom) { double cx = x; for (int i = 0; i < s.A.Length; i++) { if (s.Text[i] == ' ') dc.DrawEllipse(Paint.Brush("4A90D9"), null, new Point(cx + s.A[i] / 2, y - s.Size * 0.28), 0.6, 0.6); else if (s.Text[i] == '　') dc.DrawRectangle(null, Paint.Pen("4A90D9", 0.4), new Rect(cx + s.A[i] * 0.15, y - s.Size * 0.65, s.A[i] * 0.7, s.Size * 0.6)); cx += s.A[i]; } }
            else if (s.Kind == '\n') Sym(dc, "↓", x + 1, y, 9, "4A90D9"); else if (s.Kind == '\f') Sym(dc, L.T("page_break"), x + 2, y, 8, "4A90D9"); else if (s.Kind == '\v') Sym(dc, L.T("column_break"), x + 2, y, 8, "4A90D9");
        }
        private static void Under(DrawingContext dc, string k, string col, double x, double y, double w, double size)
        {
            double t = Math.Max(0.4, size * 0.05); var a = new Point(x, y); var b = new Point(x + w, y);
            switch (k) { case "double": dc.DrawLine(Paint.Pen(col, t * 0.8), a, b); dc.DrawLine(Paint.Pen(col, t * 0.8), a + new Vector(0, t * 2.2), b + new Vector(0, t * 2.2)); break; case "thick": dc.DrawLine(Paint.Pen(col, t * 2), a, b); break; case "wave": case "wavyHeavy": Wave(dc, Paint.Pen(col, k == "wave" ? 0.5 : 1), a, b); break; case "wavyDouble": Wave(dc, Paint.Pen(col, 0.4), a, b); Wave(dc, Paint.Pen(col, 0.4), a + new Vector(0, 2), b + new Vector(0, 2)); break; case "dottedHeavy": dc.DrawLine(Paint.Pen(col, t * 2, "dotted"), a, b); break; case "dashedHeavy": case "dashDotHeavy": dc.DrawLine(Paint.Pen(col, t * 2, "dash"), a, b); break; case "single": case "words": dc.DrawLine(Paint.Pen(col, t), a, b); break; default: dc.DrawLine(Paint.Pen(col, t, k == "dash" ? "dashed" : k), a, b); break; }
        }

        // ---- 箱と図形 ----
        private void Box(DrawingContext dc, Box b, double x, double y, string col, bool vertical)
        {
            switch (b)
            {
                case StackBox s:
                    {
                        if (s.Frame != null) { double r = s.W * 0.46; var c = new Point(x + s.W / 2, y - s.Asc * 0.36); var pen = Paint.Pen(col, 0.6); if (s.Frame == "circle") dc.DrawEllipse(null, pen, c, r, r); else if (s.Frame == "square") dc.DrawRectangle(null, pen, new Rect(c.X - r, c.Y - r, 2 * r, 2 * r)); else { var g = new StreamGeometry(); using (var q = g.Open()) { if (s.Frame == "triangle") { q.BeginFigure(new Point(c.X, c.Y - r * 1.1), false, true); q.LineTo(new Point(c.X + r * 1.1, c.Y + r), true, false); q.LineTo(new Point(c.X - r * 1.1, c.Y + r), true, false); } else { q.BeginFigure(new Point(c.X, c.Y - r * 1.2), false, true); q.LineTo(new Point(c.X + r * 1.2, c.Y), true, false); q.LineTo(new Point(c.X, c.Y + r * 1.2), true, false); q.LineTo(new Point(c.X - r * 1.2, c.Y), true, false); } } dc.DrawGeometry(null, pen, g); } }
                        bool up = vertical && ((StackObj)s.Obj).Kind != "ruby"; if (up) dc.PushTransform(new MatrixTransform(0, -1, 1, 0, x + s.W / 2, y - s.Asc * 0.3)); foreach (var (g, dx, dy) in s.Parts) { if (g.Upright) Upright(dc, g, x + dx + g.X, y + dy - g.Size * 0.38, Paint.Brush(col)); else Glyphs(dc, g, (up ? -s.W / 2 : x) + dx + g.X, (up ? s.Asc * 0.3 : y) + dy, Paint.Brush(col)); }
                        if (up) dc.Pop(); break;
                    }
                case MathBoxRef m: m.M.Draw(dc, x, y, col); break;
                case DrawBox d: { var o = (DrawObj)d.Obj; Obj(dc, o, x + (d.W - o.W) / 2, y - d.Asc + (d.Asc - o.H) / 2, d.Inner, false); break; }
            }
        }
        private static readonly Dictionary<byte[], BitmapSource> Imgs = new(); private static readonly Dictionary<(byte[], double, double, bool), BitmapSource> Adj = new();
        public static BitmapSource Image(byte[] data)
        {
            if (data == null) return null; if (Imgs.TryGetValue(data, out var im)) return im; if (Imgs.Count > 200) Imgs.Clear();
            try { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; b.StreamSource = new MemoryStream(data); b.EndInit(); b.Freeze(); im = b; }
            catch (Exception e) when (e is NotSupportedException or FileFormatException or ArgumentException or IOException or InvalidOperationException or System.Runtime.InteropServices.COMException or OverflowException) { im = null; try { using var bmp = new System.Drawing.Bitmap(new MemoryStream(data)); using var ms = new MemoryStream(); bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png); var d = BitmapDecoder.Create(new MemoryStream(ms.ToArray()), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0]; d.Freeze(); im = d; } catch (Exception e2) when (e2 is ArgumentException or System.Runtime.InteropServices.ExternalException) { } }
            return Imgs[data] = im;
        }
        public static BitmapSource Adjusted(ImageObj o)
        {
            var src = Image(o.Data); if (src == null || (o.Bright == 0 && o.Contrast == 0 && !o.Gray)) return src; var k = (o.Data, o.Bright, o.Contrast, o.Gray); if (Adj.TryGetValue(k, out var r)) return r; if (Adj.Count > 40) Adj.Clear();
            var f = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0); int w = f.PixelWidth, h = f.PixelHeight; var px = new byte[w * h * 4]; f.CopyPixels(px, w * 4, 0); double c = o.Contrast >= 0 ? 1 / Math.Max(0.01, 1 - o.Contrast) : 1 + o.Contrast; var lut = new byte[256]; for (int i = 0; i < 256; i++) lut[i] = (byte)Math.Max(0, Math.Min(255, (i - 128) * c + 128 + o.Bright * 255));
            for (int i = 0; i < px.Length; i += 4) { if (o.Gray) { byte g = (byte)((px[i] * 114 + px[i + 1] * 587 + px[i + 2] * 299) / 1000); px[i] = px[i + 1] = px[i + 2] = g; } px[i] = lut[px[i]]; px[i + 1] = lut[px[i + 1]]; px[i + 2] = lut[px[i + 2]]; }
            r = BitmapSource.Create(w, h, src.DpiX, src.DpiY, PixelFormats.Bgra32, null, px, w * 4); r.Freeze(); return Adj[k] = r;
        }
        public void Obj(DrawingContext dc, DrawObj o, double x, double y, List<PItem> inner, bool vertical)
        {
            int pops = 0; if (vertical) { dc.PushTransform(new MatrixTransform(0, -1, 1, 0, x, y + o.H)); pops++; x = 0; y = 0; if (Math.Abs(o.W - o.H) > 0.1) { double k = Math.Min(o.H / o.W, o.W / o.H); x = (o.H - o.W) / 2; y = (o.W - o.H) / 2; } }
            if (o.Rot != 0) { dc.PushTransform(new RotateTransform(o.Rot, x + o.W / 2, y + o.H / 2)); pops++; }
            var r = new Rect(x, y, Math.Max(0.1, o.W), Math.Max(0.1, o.H)); bool flip = o.FlipH || o.FlipV; if (flip) dc.PushTransform(new ScaleTransform(o.FlipH ? -1 : 1, o.FlipV ? -1 : 1, x + o.W / 2, y + o.H / 2)); var pen = T.Hex(o.Stroke) is { } sc && o.StrokeW > 0 ? Paint.Pen(sc, o.StrokeW, o.Dash) : null;
            switch (o)
            {
                case ImageObj im:
                    {
                        var b = Adjusted(im); if (b == null) { dc.DrawRectangle(Paint.Brush("F2F2F2"), Paint.Pen("BFBFBF", 0.5), r); break; }
                        if (im.Frame == "shadow") dc.DrawRectangle(Paint.Brush("000000", 0.18), null, new Rect(x + 3, y + 3, o.W, o.H)); Geometry clip = im.Frame == "oval" ? new EllipseGeometry(r) : im.Frame == "rounded" ? new RectangleGeometry(r, o.W * 0.06, o.W * 0.06) : im.CropL != 0 || im.CropR != 0 || im.CropT != 0 || im.CropB != 0 ? new RectangleGeometry(r) : null; if (clip != null) dc.PushClip(clip); if (im.Opacity < 1) dc.PushOpacity(im.Opacity);
                        double fw = o.W / Math.Max(0.01, 1 - im.CropL - im.CropR), fh = o.H / Math.Max(0.01, 1 - im.CropT - im.CropB); dc.DrawImage(b, new Rect(x - fw * im.CropL, y - fh * im.CropT, fw, fh)); if (im.Opacity < 1) dc.Pop(); if (clip != null) dc.Pop(); if (pen != null) { if (im.Frame == "oval") dc.DrawEllipse(null, pen, new Point(x + o.W / 2, y + o.H / 2), o.W / 2, o.H / 2); else dc.DrawRectangle(null, pen, r); }
                        break;
                    }
                case ShapeObj s: { var g = Shapes.Get(s); if (s.Kind == "ink" && s.Fill == null) { var ip = new Pen(Paint.Brush(T.Hex(s.Stroke) ?? "000000", s.FillOpacity), s.StrokeW) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; dc.PushTransform(new TranslateTransform(x, y)); dc.DrawGeometry(null, ip, g); dc.Pop(); break; } dc.PushTransform(new TranslateTransform(x, y)); if (s.Shadow) { dc.PushTransform(new TranslateTransform(2.5, 2.5)); dc.DrawGeometry(Paint.Brush("000000", 0.2), null, g); dc.Pop(); } bool open = Shapes.IsLine(s.Kind); dc.DrawGeometry(open ? null : Paint.Brush(T.Hex(s.Fill), s.FillOpacity), pen, g); if (open && pen != null) Shapes.Heads(dc, s, pen); dc.Pop(); break; }
                case ChartObj c: Chart(dc, c, r); break;
                case OpaqueObj q: dc.DrawRectangle(Paint.Brush("F7F7F7"), Paint.Pen("BFBFBF", 0.6, "dash"), r); foreach (var g in E.Shape(q.Label ?? L.T("object"), E.Resolve(E.D.Styles.DefC, MarkF))) Glyphs(dc, g, x + 6 + g.X, y + Math.Min(o.H - 2, 14), Paint.Brush("808080")); break;
            }
            if (flip) dc.Pop(); if (inner != null && o is ShapeObj so) { dc.PushTransform(so.Vertical ? new MatrixTransform(0, 1, -1, 0, x + o.W, y) : new TranslateTransform(x, y)); Items(dc, inner, so.Vertical); dc.Pop(); } while (pops-- > 0) dc.Pop();
        }

        // ---- グラフ ----
        private void Chart(DrawingContext dc, ChartObj c, Rect r)
        {
            dc.DrawRectangle(Brushes.White, Paint.Pen("D9D9D9", 0.6), r); var f = E.Resolve(E.D.Styles.DefC, ChF); double tw(string t) => E.Shape(t, f).Sum(s => s.W); void txt(string t, double x, double y, int al = 0, string col = "595959") { var l = E.Shape(t ?? "", f); double w = l.Sum(s => s.W); foreach (var s in l) Glyphs(dc, s, x + s.X - (al == 1 ? w / 2 : al == 2 ? w : 0), y, Paint.Brush(col)); }
            string color(int i) => T.Hex("accent" + (i % 6 + 1)); double top = r.Y + 10; if (!string.IsNullOrEmpty(c.Title)) { var tf = E.Resolve(E.D.Styles.DefC, ChT); var l = E.Shape(c.Title, tf); double w = l.Sum(s => s.W); foreach (var s in l) Glyphs(dc, s, r.X + (r.Width - w) / 2 + s.X, r.Y + 18, Paint.Brush("404040")); top += 18; }
            int ns = c.Values.Length, nc = c.Cats.Length; if (ns == 0 || nc == 0) return; double val(int s, int i) => i < c.Values[s].Length ? c.Values[s][i] : 0;
            bool round = c.Kind is "pie" or "doughnut"; var legend = round ? c.Cats : c.Names; double lw = legend.Sum(n => tw(n) + 20), lx = r.X + Math.Max(4, (r.Width - lw) / 2); for (int i = 0; i < legend.Length; i++) { dc.DrawRectangle(Paint.Brush(color(i)), null, new Rect(lx, r.Bottom - 14, 7, 7)); txt(legend[i], lx + 10, r.Bottom - 7); lx += tw(legend[i]) + 20; }
            double bottom = r.Bottom - 22;
            if (round) { double tot = Enumerable.Range(0, nc).Sum(i => Math.Max(0, val(0, i))), a = -Math.PI / 2, R = Math.Min(r.Width - 20, bottom - top) / 2 - 2; if (tot <= 0 || R < 4) return; var ct = new Point(r.X + r.Width / 2, (top + bottom) / 2); for (int i = 0; i < nc; i++) { double d = Math.Max(0, val(0, i)) / tot * Math.PI * 2; if (d <= 0) continue; if (d > 6.28) { dc.DrawEllipse(Paint.Brush(color(i)), null, ct, R, R); break; } var g = new StreamGeometry(); using (var q = g.Open()) { q.BeginFigure(ct, true, true); q.LineTo(ct + new Vector(Math.Cos(a), Math.Sin(a)) * R, true, false); q.ArcTo(ct + new Vector(Math.Cos(a + d), Math.Sin(a + d)) * R, new Size(R, R), 0, d > Math.PI, SweepDirection.Clockwise, true, false); } dc.DrawGeometry(Paint.Brush(color(i)), Paint.Pen("FFFFFF", 1), g); a += d; } if (c.Kind == "doughnut") dc.DrawEllipse(Brushes.White, null, ct, R / 2, R / 2); return; }
            if (c.Kind == "scatter") { Scatter(dc, c, r, top, bottom, txt, color); return; }
            if (c.Kind == "radar") { Radar(dc, c, r, top, bottom, txt, color); return; }
            double mx = Math.Max(0, c.Values.SelectMany(v => v).DefaultIfEmpty(1).Max()), mn = Math.Min(0, c.Values.SelectMany(v => v).DefaultIfEmpty(0).Min()); if (mx - mn < 1e-9) mx = mn + 1; double st = Math.Pow(10, Math.Floor(Math.Log10((mx - mn) / 5))); foreach (var m in new[] { 1, 2, 5, 10.0 }) if ((mx - mn) / (st * m) <= 6) { st *= m; break; }
            mx = Math.Ceiling(mx / st - 1e-9) * st; mn = Math.Floor(mn / st + 1e-9) * st; bool bar = c.Kind == "bar"; var gp = Paint.Pen("E3E3E3", 0.5);
            double left = r.X + 10 + (bar ? c.Cats.Max(tw) : Math.Max(tw(mx.ToString("0.##")), tw(mn.ToString("0.##")))), right = r.Right - 10; bottom -= 12; double W = right - left, H = bottom - top; if (W < 10 || H < 10) return; double py(double v) => bottom - (v - mn) / (mx - mn) * H; double pxv(double v) => left + (v - mn) / (mx - mn) * W;
            for (double v = mn; v <= mx + st / 2; v += st) if (bar) { dc.DrawLine(gp, new Point(pxv(v), top), new Point(pxv(v), bottom)); txt(v.ToString("0.##"), pxv(v), bottom + 10, 1); } else { dc.DrawLine(gp, new Point(left, py(v)), new Point(right, py(v))); txt(v.ToString("0.##"), left - 4, py(v) + 2.5, 2); }
            double cell = (bar ? H : W) / nc; for (int i = 0; i < nc; i++) if (bar) txt(c.Cats[i], left - 4, bottom - (i + 0.5) * cell + 3, 2); else txt(c.Cats[i], left + (i + 0.5) * cell, bottom + 10, 1);
            for (int s = 0; s < ns; s++) { var br = Paint.Brush(color(s)); if (c.Kind is "line" or "area") { var g = new StreamGeometry(); using (var q = g.Open()) { if (c.Kind == "area") { q.BeginFigure(new Point(left + 0.5 * cell, py(0)), true, true); for (int i = 0; i < nc; i++) q.LineTo(new Point(left + (i + 0.5) * cell, py(val(s, i))), true, false); q.LineTo(new Point(left + (nc - 0.5) * cell, py(0)), true, false); } else { q.BeginFigure(new Point(left + 0.5 * cell, py(val(s, 0))), false, false); for (int i = 1; i < nc; i++) q.LineTo(new Point(left + (i + 0.5) * cell, py(val(s, i))), true, true); } } if (c.Kind == "area") dc.DrawGeometry(Paint.Brush(color(s), 0.7), null, g); else dc.DrawGeometry(null, Paint.Pen(color(s), 2), g); continue; } double bw = cell * 0.7 / ns; for (int i = 0; i < nc; i++) { double v = val(s, i); if (bar) { double a = Math.Min(pxv(0), pxv(v)), y = bottom - (i + 0.15) * cell - (s + 1) * bw; dc.DrawRectangle(br, null, new Rect(a, y, Math.Abs(pxv(v) - pxv(0)), bw * 0.95)); } else { double a = Math.Min(py(0), py(v)); dc.DrawRectangle(br, null, new Rect(left + (i + 0.15) * cell + s * bw, a, bw * 0.95, Math.Abs(py(v) - py(0)))); } } }
        }
        /// <summary>散布図。X も Y も数値の軸にして、点を丸で打つ。</summary>
        private static void Scatter(DrawingContext dc, ChartObj c, Rect r, double top, double bottom, Action<string, double, double, int, string> txt, Func<int, string> color)
        {
            var xs = c.Cats.Select(s => double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : double.NaN).ToArray(); var ys = c.Values.SelectMany(v => v).ToList(); var okx = xs.Where(v => !double.IsNaN(v)).ToList(); if (okx.Count == 0 || ys.Count == 0) return;
            (double lo, double hi, double st) axis(IEnumerable<double> vals, bool zero) { double a = zero ? Math.Min(0, vals.Min()) : vals.Min(), b = zero ? Math.Max(0, vals.Max()) : vals.Max(); if (!zero && b - a < 1e-9) { a -= 1; b += 1; } if (b - a < 1e-9) b = a + 1; double s = Math.Pow(10, Math.Floor(Math.Log10((b - a) / 5))); foreach (var m in new[] { 1, 2, 5, 10.0 }) if ((b - a) / (s * m) <= 6) { s *= m; break; } return (Math.Floor(a / s + 1e-9) * s, Math.Ceiling(b / s - 1e-9) * s, s); }
            var (x0, x1, xst) = axis(okx, false); var (y0, y1, yst) = axis(ys, true); double left = r.X + 40, right = r.Right - 12; bottom -= 12; double W = right - left, H = bottom - top; if (W < 10 || H < 10) return;
            double px(double v) => left + (v - x0) / (x1 - x0) * W; double py(double v) => bottom - (v - y0) / (y1 - y0) * H; var gp = Paint.Pen("E3E3E3", 0.5);
            for (double v = y0; v <= y1 + yst / 2; v += yst) { dc.DrawLine(gp, new Point(left, py(v)), new Point(right, py(v))); txt(v.ToString("0.##"), left - 4, py(v) + 2.5, 2, "595959"); }
            for (double v = x0; v <= x1 + xst / 2; v += xst) txt(v.ToString("0.##"), px(v), bottom + 10, 1, "595959");
            dc.DrawLine(Paint.Pen("BFBFBF", 0.6), new Point(left, bottom), new Point(right, bottom));
            for (int s = 0; s < c.Values.Length; s++) { var br = Paint.Brush(color(s)); for (int i = 0; i < Math.Min(xs.Length, c.Values[s].Length); i++) if (!double.IsNaN(xs[i])) dc.DrawEllipse(br, null, new Point(px(xs[i]), py(c.Values[s][i])), 3, 3); }
        }
        /// <summary>レーダーチャート。項目を円周に並べ、中心を 0 にした目盛りの多角形に系列の線を引く。</summary>
        private static void Radar(DrawingContext dc, ChartObj c, Rect r, double top, double bottom, Action<string, double, double, int, string> txt, Func<int, string> color)
        {
            int nc = c.Cats.Length; if (nc < 3) return; double mx = Math.Max(0, c.Values.SelectMany(v => v).DefaultIfEmpty(1).Max()); if (mx < 1e-9) mx = 1; double st = Math.Pow(10, Math.Floor(Math.Log10(mx / 5))); foreach (var m in new[] { 1, 2, 5, 10.0 }) if (mx / (st * m) <= 5) { st *= m; break; }
            mx = Math.Ceiling(mx / st - 1e-9) * st; double R = Math.Min(r.Width - 80, bottom - top - 24) / 2; if (R < 8) return; var ct = new Point(r.X + r.Width / 2, (top + bottom) / 2);
            Point at(int i, double v) { double a = -Math.PI / 2 + i * 2 * Math.PI / nc, k = Math.Max(0, v) / mx * R; return new Point(ct.X + Math.Cos(a) * k, ct.Y + Math.Sin(a) * k); }
            var gp = Paint.Pen("D9D9D9", 0.6); for (double v = st; v <= mx + st / 2; v += st) { var g = new StreamGeometry(); using (var q = g.Open()) { q.BeginFigure(at(0, v), false, true); for (int i = 1; i < nc; i++) q.LineTo(at(i, v), true, false); } dc.DrawGeometry(null, gp, g); txt(v.ToString("0.##"), ct.X - 3, at(0, v).Y + 3, 2, "8C8C8C"); }
            for (int i = 0; i < nc; i++) { dc.DrawLine(gp, ct, at(i, mx)); var p = at(i, mx * 1.12); double dx = p.X - ct.X; txt(c.Cats[i], p.X, p.Y + 3, Math.Abs(dx) < 4 ? 1 : dx > 0 ? 0 : 2, "595959"); }
            for (int s = 0; s < c.Values.Length; s++) { double val(int i) => i < c.Values[s].Length ? c.Values[s][i] : 0; var g = new StreamGeometry(); using (var q = g.Open()) { q.BeginFigure(at(0, val(0)), false, true); for (int i = 1; i < nc; i++) q.LineTo(at(i, val(i)), true, true); } dc.DrawGeometry(null, Paint.Pen(color(s), 2), g); var br = Paint.Brush(color(s)); for (int i = 0; i < nc; i++) dc.DrawEllipse(br, null, at(i, val(i)), 2.5, 2.5); }
        }
        private static readonly CharFmt ChF = new() { Font = "Yu Gothic", FontEA = "Yu Gothic", Size = 8 }, ChT = new() { Font = "Yu Gothic", FontEA = "Yu Gothic", Size = 12 };
    }

    /// <summary>図形の輪郭。名前は DrawingML の preset に合わせる。</summary>
    public static class Shapes
    {
        public static readonly (string Kind, string Name)[] List =
        {
            ("line", L.T("line")), ("straightConnector1", L.T("arrow")), ("leftRightArrowLine", L.T("double_arrow")), ("rect", L.T("rectangle")), ("roundRect", L.T("rounded_rectangle")), ("ellipse", L.T("ellipse")), ("triangle", L.T("triangle")), ("rtTriangle", L.T("right_triangle")), ("diamond", L.T("diamond")), ("parallelogram", L.T("parallelogram")), ("trapezoid", L.T("trapezoid")), ("pentagon", L.T("pentagon")), ("hexagon", L.T("hexagon")), ("octagon", L.T("octagon")),
            ("rightArrow", L.T("right_arrow")), ("leftArrow", L.T("left_arrow")), ("upArrow", L.T("up_arrow")), ("downArrow", L.T("down_arrow")), ("leftRightArrow", L.T("left_right_arrow")), ("chevron", L.T("chevron")), ("homePlate", L.T("home_plate")), ("star5", L.T("n5_point_star")), ("star8", L.T("n8_point_star")), ("heart", L.T("heart")), ("cloud", L.T("cloud")), ("sun", L.T("sun")), ("moon", L.T("moon")), ("lightningBolt", L.T("lightning_bolt")), ("plus", L.T("cross")), ("donut", L.T("donut")), ("cube", L.T("cuboid")), ("can", L.T("cylinder")),
            ("wedgeRectCallout", L.T("callout")), ("wedgeRoundRectCallout", L.T("rounded_callout")), ("wedgeEllipseCallout", L.T("oval_callout")), ("bracePair", L.T("brace")), ("bracketPair", L.T("bracket")), ("flowChartProcess", L.T("process")), ("flowChartDecision", L.T("decision")), ("flowChartTerminator", L.T("terminator")), ("flowChartDocument", L.T("document")), ("flowChartInputOutput", L.T("data"))
        };
        public static bool IsLine(string k) => k is "line" or "straightConnector1" or "leftRightArrowLine" or "bracePair" or "bracketPair" or "ink";
        public static Geometry Get(ShapeObj s)
        {
            double w = Math.Max(0.1, s.W), h = Math.Max(0.1, s.H); Geometry poly(params double[] p) { var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new Point(p[0] * w, p[1] * h), true, true); for (int i = 2; i < p.Length; i += 2) c.LineTo(new Point(p[i] * w, p[i + 1] * h), true, true); } g.Freeze(); return g; }
            Geometry path(string d) { try { return Geometry.Parse(d); } catch (FormatException) { return new RectangleGeometry(new Rect(0, 0, w, h)); } }
            Geometry ngon(int n, double rot = -90, double inner = 0) { var p = new List<double>(); int m = inner > 0 ? n * 2 : n; for (int i = 0; i < m; i++) { double a = (rot + i * 360.0 / m) * Math.PI / 180, r = inner > 0 && i % 2 == 1 ? inner : 1; p.Add(0.5 + 0.5 * r * Math.Cos(a)); p.Add(0.5 + 0.5 * r * Math.Sin(a)); } return poly(p.ToArray()); }
            string F(FormattableString f) => FormattableString.Invariant(f); double m = Math.Min(w, h);
            switch (s.Kind)
            {
                case "ink": return path(s.Path ?? "M 0,0");
                case "line": case "straightConnector1": case "leftRightArrowLine": return new LineGeometry(new Point(0, 0), new Point(s.W, s.H));
                case "roundRect": return new RectangleGeometry(new Rect(0, 0, w, h), m * 0.1667, m * 0.1667);
                case "ellipse": return new EllipseGeometry(new Rect(0, 0, w, h));
                case "triangle": return poly(.5, 0, 1, 1, 0, 1);
                case "rtTriangle": return poly(0, 0, 1, 1, 0, 1);
                case "diamond": case "flowChartDecision": return poly(.5, 0, 1, .5, .5, 1, 0, .5);
                case "parallelogram": case "flowChartInputOutput": return poly(.22, 0, 1, 0, .78, 1, 0, 1);
                case "trapezoid": return poly(.22, 0, .78, 0, 1, 1, 0, 1);
                case "pentagon": return ngon(5);
                case "hexagon": return poly(.22, 0, .78, 0, 1, .5, .78, 1, .22, 1, 0, .5);
                case "octagon": return poly(.3, 0, .7, 0, 1, .3, 1, .7, .7, 1, .3, 1, 0, .7, 0, .3);
                case "rightArrow": return poly(0, .25, .65, .25, .65, 0, 1, .5, .65, 1, .65, .75, 0, .75);
                case "leftArrow": return poly(1, .25, .35, .25, .35, 0, 0, .5, .35, 1, .35, .75, 1, .75);
                case "upArrow": return poly(.25, 1, .25, .35, 0, .35, .5, 0, 1, .35, .75, .35, .75, 1);
                case "downArrow": return poly(.25, 0, .25, .65, 0, .65, .5, 1, 1, .65, .75, .65, .75, 0);
                case "leftRightArrow": return poly(0, .5, .25, 0, .25, .25, .75, .25, .75, 0, 1, .5, .75, 1, .75, .75, .25, .75, .25, 1);
                case "chevron": return poly(0, 0, .7, 0, 1, .5, .7, 1, 0, 1, .3, .5);
                case "homePlate": return poly(0, 0, .75, 0, 1, .5, .75, 1, 0, 1);
                case "star5": return ngon(5, -90, 0.4);
                case "star8": return ngon(8, -90, 0.7);
                case "sun": return ngon(12, -90, 0.65);
                case "plus": return poly(.3, 0, .7, 0, .7, .3, 1, .3, 1, .7, .7, .7, .7, 1, .3, 1, .3, .7, 0, .7, 0, .3, .3, .3);
                case "lightningBolt": return poly(.39, 0, .6, .28, .51, .32, .77, .55, .68, .6, 1, 1, .47, .69, .56, .64, .24, .45, .35, .39, 0, .18);
                case "heart": return path(F($"M {w * .5},{h * .25} C {w * .6},{-h * .1} {w * 1.1},{h * .1} {w * .97},{h * .42} C {w * .88},{h * .65} {w * .6},{h * .85} {w * .5},{h} C {w * .4},{h * .85} {w * .12},{h * .65} {w * .03},{h * .42} C {-w * .1},{h * .1} {w * .4},{-h * .1} {w * .5},{h * .25} Z"));
                case "moon": return path(F($"M {w},0 C {-w * .33},0 {-w * .33},{h} {w},{h} C {w * .33},{h * .75} {w * .33},{h * .25} {w},0 Z"));
                case "donut": return new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(new Rect(0, 0, w, h)), new EllipseGeometry(new Rect(w * .25, h * .25, w * .5, h * .5)));
                case "cloud": return path(F($"M {w * .1},{h * .65} C {-w * .06},{h * .55} {w * .0},{h * .3} {w * .14},{h * .33} C {w * .14},{h * .08} {w * .38},{h * .02} {w * .46},{h * .16} C {w * .56},{-h * .04} {w * .8},{h * .04} {w * .8},{h * .24} C {w * 1.0},{h * .22} {w * 1.06},{h * .52} {w * .9},{h * .6} C {w * .96},{h * .85} {w * .72},{h * .92} {w * .64},{h * .82} C {w * .56},{h * 1.04} {w * .34},{h * 1.02} {w * .32},{h * .84} C {w * .18},{h * .94} {w * .04},{h * .84} {w * .1},{h * .65} Z"));
                case "cube": return path(F($"M 0,{h * .25} L {w * .25},0 L {w},0 L {w},{h * .75} L {w * .75},{h} L 0,{h} Z M 0,{h * .25} L {w * .75},{h * .25} L {w * .75},{h} M {w * .75},{h * .25} L {w},0"));
                case "can": return path(F($"M 0,{h * .12} A {w / 2},{h * .12} 0 0 1 {w},{h * .12} L {w},{h * .88} A {w / 2},{h * .12} 0 0 1 0,{h * .88} Z M 0,{h * .12} A {w / 2},{h * .12} 0 0 0 {w},{h * .12}"));
                case "wedgeRectCallout": return poly(0, 0, 1, 0, 1, .8, .45, .8, .25, 1, .22, .8, 0, .8);
                case "wedgeRoundRectCallout": return new CombinedGeometry(GeometryCombineMode.Union, new RectangleGeometry(new Rect(0, 0, w, h * .8), m * .13, m * .13), poly(.2, .75, .45, .75, .25, 1));
                case "wedgeEllipseCallout": return new CombinedGeometry(GeometryCombineMode.Union, new EllipseGeometry(new Rect(0, 0, w, h * .85)), poly(.2, .7, .45, .8, .2, 1));
                case "flowChartTerminator": return new RectangleGeometry(new Rect(0, 0, w, h), h / 2, h / 2);
                case "flowChartDocument": return path(F($"M 0,0 L {w},0 L {w},{h * .85} C {w * .5},{h * .75} {w * .5},{h * 1.15} 0,{h * .92} Z"));
                case "bracketPair": { double q = m * .15; return path(F($"M {q},0 Q 0,0 0,{q} L 0,{h - q} Q 0,{h} {q},{h} M {w - q},0 Q {w},0 {w},{q} L {w},{h - q} Q {w},{h} {w - q},{h}")); }
                case "bracePair": { double q = m * .1; return path(F($"M {2 * q},0 Q {q},0 {q},{q} L {q},{h / 2 - q} Q {q},{h / 2} 0,{h / 2} Q {q},{h / 2} {q},{h / 2 + q} L {q},{h - q} Q {q},{h} {2 * q},{h} M {w - 2 * q},0 Q {w - q},0 {w - q},{q} L {w - q},{h / 2 - q} Q {w - q},{h / 2} {w},{h / 2} Q {w - q},{h / 2} {w - q},{h / 2 + q} L {w - q},{h - q} Q {w - q},{h} {w - 2 * q},{h}")); }
                default: return new RectangleGeometry(new Rect(0, 0, w, h));
            }
        }
        public static void Heads(DrawingContext dc, ShapeObj s, Pen pen)
        {
            if (s.Kind is not ("straightConnector1" or "leftRightArrowLine")) return; var a = new Point(0, 0); var b = new Point(s.W, s.H); var v = b - a; if (v.Length < 1) return; v.Normalize(); double L = 5 + pen.Thickness * 2; var n = new Vector(-v.Y, v.X); void head(Point p, Vector d) { var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(p, true, true); c.LineTo(p - d * L + n * L * 0.4, true, false); c.LineTo(p - d * L - n * L * 0.4, true, false); } dc.DrawGeometry(pen.Brush, null, g); }
            head(b, v); if (s.Kind == "leftRightArrowLine") head(a, -v);
        }
    }
}
