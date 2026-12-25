using System.Windows;
using Karubun.Core;

namespace Karubun.Layout
{
    public abstract class PItem { public double X, Y; }
    public sealed class PLine : PItem { public string Story; public int Para; public ParaLayout PL; public int L; public double W; public Line Line => PL.Lines[L]; }
    public class PRect : PItem { public double W, H; public string Fill; public Borders B; public string Diag; }
    public sealed class PCell : PRect { public Table T; public int R, C, First, Last, Depth; public string Story; public double[] ColX; public bool Deleted, Inserted; }
    public sealed class PObj : PItem { public DrawObj O; public string Story; public int Para, Off; public List<PItem> Inner; public double AX, AY; }
    public sealed class PRule : PItem { public double X2, Y2; public Border B; }
    public sealed class PText : PItem { public List<Seg> S; }

    public sealed class Page
    {
        public int Index, Number, Sect, First = int.MaxValue, Last = -1; public string Label; public SectProps S; public double W, H; public bool Blank;
        public List<PItem> Items = new(); public List<PItem> HF; public string Hdr, Ftr; public double HdrBottom, FtrTop; internal Check Start;
        public double BodyTop, BodyBottom, BodyLeft, BodyRight; // レイアウト座標（縦書きでは 90 度回した座標）
    }
    internal sealed class Check { public int Sect, Block, Line, Row, Para, PageNo, LineNo; public bool Ok, Hard; }

    public sealed partial class Engine
    {
        private string[] _labels; private readonly Dictionary<string, string[]> _labelCache = new(); private Doc _labelDoc;
        private string[] Labels(string story) { if (!ReferenceEquals(_labelDoc, D)) { _labelCache.Clear(); _labelDoc = D; } if (!_labelCache.TryGetValue(story, out var l)) _labelCache[story] = l = D.Nums.Labels(D[story], D.Styles); return l; }

        public void Prepare(Doc d)
        {
            D = d; _labels = Labels(Doc.Main); NoteNo = new(); int fn = 0, en = 0, sect = 0;
            foreach (var n in Editor.Notes(d)) { int s = d.Sects.Length > 1 ? d.SectOfBlock(d.Body.TopBlock(n.P)) : 0; if (s != sect && d.Sects[s].FnRestart == "eachSect") fn = 0; sect = s; NoteNo[n.Id] = n.End ? Numbering.Fmt(++en, d.Sects[s].EnFmt) : Numbering.Fmt(++fn, d.Sects[s].FnFmt); }
        }

        // ---- 箱の中の流し込み（セル・ヘッダー・脚注・テキストボックス） ----
        public double FlowBox(Block[] blocks, int para, string story, double w, Cond cond, SectProps sect, List<PItem> o, double x0, double y0, int depth = 0)
        {
            double y = y0; var labels = Labels(story); Paragraph prev = null;
            for (int bi = 0; bi < blocks.Length; bi++)
            {
                if (blocks[bi] is Paragraph p)
                {
                    if (Skip(p)) { para++; continue; }
                    // 表の直後にある空段落は、セルの最後では高さを取らない
                    var pl = Layout(p, w, labels[para], cond, sect); if (bi > 0 && !(pl.F.Contextual == true && prev?.F.Style == p.F.Style)) y += pl.Before; else if (bi == 0) y += pl.Before;
                    double top = y; foreach (var (_, i) in pl.Lines.Select((l, i) => (l, i))) { o.Add(new PLine { X = x0, Y = y, Story = story, Para = para, PL = pl, L = i, W = w }); y += pl.Lines[i].H * (i + 1 < pl.Lines.Length && pl.Lines[i + 1].Y == pl.Lines[i].Y ? 0 : 1); }
                    Decor(o, pl, x0, top, w, y, prev, bi + 1 < blocks.Length ? blocks[bi + 1] as Paragraph : null, true, true);
                    if (pl.Floats != null) foreach (var f in pl.Floats) o.Add(Place(f.O, story, para, f.Off, x0, top + pl.Lines[f.Line].Y, w, sect, x0, y0, w, 0, null));
                    y += pl.After; if (pl.F.Contextual == true && bi + 1 < blocks.Length && blocks[bi + 1] is Paragraph nx && nx.F.Style == p.F.Style) y -= pl.After; prev = p; para++;
                }
                else if (blocks[bi] is Table t)
                {
                    var rows = LayoutTable(t, para, story, w, sect, depth + 1); double tx = x0 + TableX(t, w);
                    foreach (var r in rows) { EmitRow(r, o, tx, y, 0, double.MaxValue); y += r.H; }
                    para += Story.CountParas(t); prev = null;
                }
            }
            return y - y0;
        }
        private bool Skip(Paragraph p) => p.MarkF.Hidden == true && !Opt.Marks && p.Len == 0;
        private static double TableX(Table t, double w) { double tw = t.Grid.Sum(); return t.F.Align == "center" ? (w - tw) / 2 : t.F.Align == "right" ? w - tw : t.F.Indent; }

        private void Decor(List<PItem> o, ParaLayout pl, double x, double y0, double w, double y1, Paragraph prev, Paragraph next, bool first, bool last)
        {
            var f = pl.F; string sh = D.Theme.Hex(f.Shade); var b = f.Borders; if (sh == null && b == null) return; double l = x + Math.Min(f.IndL ?? 0, (f.IndL ?? 0) + Math.Min(0, f.First ?? 0)), r = x + w - (f.IndR ?? 0);
            if (b != null) { bool sp = prev != null && Equals(Base(prev.F.Style, null).P.Over(prev.F).Borders, b), sn = next != null && Equals(Base(next.F.Style, null).P.Over(next.F).Borders, b); double L = b.Left?.Space ?? 0, R = b.Right?.Space ?? 0; l -= L; r += R; if (b.Top != null && !sp) y0 -= b.Top.Space; if (b.Bottom != null && !sn) y1 += b.Bottom.Space; b = b with { Top = first ? sp ? b.InsideH : b.Top : null, Bottom = last && !sn ? b.Bottom : null, InsideH = null }; if (sn && last) y1 += pl.After; }
            o.Insert(FirstLineIdx(o, y0), new PRect { X = l, Y = y0, W = Math.Max(1, r - l), H = y1 - y0, Fill = sh, B = b });
        }
        private static int FirstLineIdx(List<PItem> o, double y) { int i = o.Count; while (i > 0 && o[i - 1] is PLine p && p.Y >= y - 0.01) i--; return i; }

        public List<PItem> ShapeText(ShapeObj s)
        {
            if (s.Story == null || D[s.Story] == null) return null; var (it, n, note) = (_it, _n, CurNote); _it = new It[128]; _n = 0;
            try
            {
                var o = new List<PItem>(); var sect = new SectProps { Vertical = s.Vertical, GridPitch = 0 }; double w = Math.Max(10, (s.Vertical ? s.H : s.W) - 2 * s.Inset), hh = (s.Vertical ? s.W : s.H) - 2 * s.Inset; var b = InsetOf(s); w -= b.X * 2;
                double h = FlowBox(D[s.Story].Blocks, 0, s.Story, Math.Max(10, w), null, sect, o, s.Inset + b.X, s.Inset); double dy = s.VAlign == "center" ? (hh - h) / 2 : s.VAlign == "bottom" ? hh - h : 0; if (dy != 0) foreach (var i in o) i.Y += dy; return o;
            }
            finally { _it = it; _n = n; CurNote = note; }
        }
        private static Vector InsetOf(ShapeObj s) => s.Kind is "ellipse" or "cloud" ? new Vector(s.W * 0.12, 0) : s.Kind is "diamond" or "triangle" ? new Vector(s.W * 0.2, 0) : default;
        public double ShapeTextHeight(ShapeObj s) { var l = ShapeText(s with { VAlign = "top" }); return l == null ? 0 : l.OfType<PLine>().Select(p => p.Y + p.Line.H).DefaultIfEmpty(0).Max() + s.Inset; }

        // ---- 浮動オブジェクトの位置 ----
        private PObj Place(DrawObj d, string story, int para, int off, double colX, double paraY, double colW, SectProps s, double mx, double my, double mw, double mh, Page pg)
        {
            var f = d.Float; bool sw = s.Vertical; double pw = pg == null ? mw : sw ? pg.H : pg.W, ph = pg == null ? mh : sw ? pg.W : pg.H;
            double bx = f.HRel == "page" && pg != null ? 0 : f.HRel == "margin" ? mx : colX, bw = f.HRel == "page" && pg != null ? pw : f.HRel == "margin" ? mw : colW, by = f.VRel == "page" && pg != null ? 0 : f.VRel == "margin" ? my : paraY, bh = f.VRel == "page" ? ph : mh;
            double x = f.HAlign switch { "center" => bx + (bw - d.W) / 2, "right" => bx + bw - d.W, "left" => bx, _ => bx + f.X }, y = f.VAlign switch { "center" => by + (bh - d.H) / 2, "bottom" => by + bh - d.H, "top" => by, _ => by + f.Y };
            if (pg != null && f.VRel == "paragraph") y = Math.Max(0, Math.Min(y, ph - Math.Min(d.H, ph)));
            return new PObj { X = x, Y = y, O = d, Story = story, Para = para, Off = off, AX = bx, AY = by, Inner = d is ShapeObj so ? ShapeText(so) : null };
        }

        // ---- 表 ----
        private sealed class CellL { public Cell C; public int Ci, First, Rows = 1; public double X, W, H; public List<PItem> Items; public Cond Cd; public Borders B; public bool Rot; }
        private sealed class RowL { public Table T; public int R; public double H; public List<CellL> Cells = new(); public string Story; public double[] ColX; public int Depth; }
        private readonly Dictionary<(string, int), Cond> _cond = new(); private object _condKey;
        private Cond CondOf(Table t, int r, int g, int span)
        {
            if (!ReferenceEquals(_condKey, D.Styles)) { _cond.Clear(); _condKey = D.Styles; }
            var f = t.F; int nr = t.Rows.Length, ng = t.Grid.Length; if (f.Style == null) return null;
            bool fr = f.FirstRow && r == 0, lr = f.LastRow && r == nr - 1 && r > 0, fc = f.FirstCol && g == 0, lc = f.LastCol && g + span >= ng; int band = f.BandH && !fr && !lr ? ((r - (f.FirstRow ? 1 : 0)) % 2 == 0 ? 1 : 2) : 0, bv = f.BandV && !fc && !lc ? ((g - (f.FirstCol ? 1 : 0)) % 2 == 0 ? 1 : 2) : 0;
            int mask = (fr ? 1 : 0) | (lr ? 2 : 0) | (fc ? 4 : 0) | (lc ? 8 : 0) | band << 4 | bv << 6; if (_cond.TryGetValue((f.Style, mask), out var c)) return c;
            var d = D.Styles.TableConds(f.Style); c = new Cond { C = CharFmt.Empty, P = new ParaFmt { Align = "left" } }; foreach (var k in new[] { "wholeTable", bv == 1 ? "band1Vert" : bv == 2 ? "band2Vert" : null, band == 1 ? "band1Horz" : band == 2 ? "band2Horz" : null, fc ? "firstCol" : null, lc ? "lastCol" : null, fr ? "firstRow" : null, lr ? "lastRow" : null, fr && fc ? "nwCell" : null, fr && lc ? "neCell" : null })
                if (k != null && d.TryGetValue(k, out var x)) c = new Cond { C = c.C.Over(x.C), P = c.P.Over(x.P), Shade = x.Shade ?? c.Shade, B = k == "wholeTable" ? x.B : (c.B ?? new Borders()).Over(x.B == null ? null : x.B with { InsideH = x.B.InsideH ?? c.B?.InsideH }) };
            return _cond[(f.Style, mask)] = c;
        }
        private Borders EdgeOf(Table t, int r, int g, int span, Cell c, Cond cd)
        {
            bool T = r == 0, B = r + 1 >= t.Rows.Length, L = g == 0, R = g + span >= t.Grid.Length; var b = new Borders(); void ap(Borders s, bool whole) { if (s == null) return; b = b.Over(new Borders { Top = whole && !T ? s.InsideH : s.Top, Bottom = whole && !B ? s.InsideH : s.Bottom, Left = whole && !L ? s.InsideV : s.Left, Right = whole && !R ? s.InsideV : s.Right }); }
            if (t.F.Style != null) { var tc = D.Styles.TableConds(t.F.Style); if (tc.TryGetValue("wholeTable", out var w)) ap(w.B, true); if (cd?.B != null && !ReferenceEquals(cd.B, w?.B)) b = b.Over(Diff(cd.B, w?.B, T, B, L, R)); }
            ap(t.F.Borders, true); return b.Over(c.F.Borders);
        }
        private static Borders Diff(Borders c, Borders w, bool T, bool B, bool L, bool R) => new() { Top = Equals(c.Top, w?.Top) ? null : c.Top, Bottom = Equals(c.Bottom, w?.Bottom) ? null : c.Bottom, Left = Equals(c.Left, w?.Left) ? null : c.Left, Right = Equals(c.Right, w?.Right) ? null : c.Right };

        private List<RowL> LayoutTable(Table t, int para, string story, double availW, SectProps sect, int depth = 1)
        {
            var res = new List<RowL>(); var cx = new double[t.Grid.Length + 1]; for (int i = 0; i < t.Grid.Length; i++) cx[i + 1] = cx[i] + t.Grid[i]; var f = t.F;
            for (int r = 0; r < t.Rows.Length; r++)
            {
                var row = t.Rows[r]; var rl = new RowL { T = t, R = r, Story = story, ColX = cx, Depth = depth }; int g = 0; double h = 0;
                if (Opt.Markup == "final" && row.F.Del != null || Opt.Markup == "original" && row.F.Ins != null) { para += row.Cells.Sum(c => Story.CountParas(c.Blocks)); continue; }
                for (int c = 0; c < row.Cells.Length; c++)
                {
                    var cell = row.Cells[c]; int g1 = Math.Min(g + cell.F.Span, t.Grid.Length); var cd = CondOf(t, r, g, cell.F.Span); double x = cx[Math.Min(g, t.Grid.Length)], w = cx[g1] - x; if (w <= 0) w = 40;
                    var cl = new CellL { C = cell, Ci = c, First = para, X = x, W = w, Cd = cd, Items = new(), B = EdgeOf(t, r, g, cell.F.Span, cell, cd), Rot = cell.F.Vertical };
                    if (cell.F.VMerge == 1) { int k = r + 1; while (k < t.Rows.Length) { int cc = t.CellAtGrid(k, g); if (cc < 0 || t.Rows[k].Cells[cc].F.VMerge != 2) break; k++; } cl.Rows = k - r; }
                    if (cell.F.VMerge != 2)
                    {
                        var cs = cell.F.Vertical ? sect with { Vertical = true } : sect.Vertical && false ? sect : sect; double iw = Math.Max(6, (cl.Rot ? Math.Max(row.F.Height ?? 100, 40) : w) - f.PadL - f.PadR); cl.H = FlowBox(cell.Blocks, para, story, iw, cd, cs, cl.Items, 0, 0, depth) + f.PadT + f.PadB;
                        double need = cl.Rot ? Math.Max(row.F.Height ?? 100, 40) : cl.H; if (cl.Rows == 1) h = Math.Max(h, need);
                    }
                    rl.Cells.Add(cl); para += Story.CountParas(cell.Blocks); g += cell.F.Span;
                }
                rl.H = row.F.Exact && row.F.Height != null ? row.F.Height.Value : Math.Max(h, Math.Max(row.F.Height ?? 0, 4)); res.Add(rl);
            }
            for (int r = 0; r < res.Count; r++) foreach (var c in res[r].Cells) if (c.Rows > 1) { double sum = 0; int e = Math.Min(r + c.Rows, res.Count); for (int k = r; k < e; k++) sum += res[k].H; if (c.H > sum) res[e - 1].H += c.H - sum; }
            return res;
        }
        /// <summary>行を描画項目にする。from..to はセル内容の表示範囲（ページをまたぐ行の分割用）。</summary>
        private void EmitRow(RowL r, List<PItem> o, double x, double y, double from, double to, double hOver = -1, List<RowL> all = null)
        {
            var f = r.T.F; var rf = r.T.Rows[r.R].F; double h = hOver >= 0 ? hOver : r.H;
            foreach (var c in r.Cells)
            {
                double ch = h; if (c.Rows > 1 && all != null) { int i = all.IndexOf(r); for (int k = i + 1; k < Math.Min(i + c.Rows, all.Count); k++) ch += all[k].H; }
                string fill = D.Theme.Hex(c.C.F.Shade) ?? (c.C.F.Shade is "auto" or "none" ? null : D.Theme.Hex(c.Cd?.Shade)); bool cont = c.C.F.VMerge == 2;
                o.Add(new PCell { X = x + c.X, Y = y, W = c.W, H = h, Fill = cont ? null : fill, B = cont ? c.B with { Top = null, Bottom = LastMerge(r, c) ? c.B.Bottom : null } : c.Rows > 1 ? c.B with { Bottom = null } : c.B, Diag = c.C.F.Diag, T = r.T, R = r.R, C = c.Ci, First = c.First, Last = c.First + Story.CountParas(c.C.Blocks) - 1, Story = r.Story, ColX = r.ColX, Depth = r.Depth, Deleted = rf.Del != null, Inserted = rf.Ins != null });
                if (c.Items == null || cont) continue; double ih = c.H, dy = from > 0 || to < double.MaxValue ? 0 : c.C.F.VAlign == "center" ? Math.Max(0, (ch - ih) / 2) : c.C.F.VAlign == "bottom" ? Math.Max(0, ch - ih) : 0;
                if (c.Rot) { o.Add(new PRot { X = x + c.X + c.W - f.PadT - 2, Y = y + f.PadL, Items = c.Items }); continue; }
                foreach (var it in c.Items) { double b = it is PLine pl ? it.Y + pl.Line.H : it is PRect pr ? it.Y + pr.H : it.Y + 1; if (it is PLine ? it.Y < from - 0.01 || b > to + 0.01 : b <= from || it.Y >= to) continue; Shift(it, x + c.X + f.PadL, y + f.PadT + dy - from, o); }
            }
        }
        private static bool LastMerge(RowL r, CellL c) { if (r.R + 1 >= r.T.Rows.Length) return true; int g = r.T.GridCol(r.R, c.Ci), n = r.T.CellAtGrid(r.R + 1, g); return n < 0 || r.T.Rows[r.R + 1].Cells[n].F.VMerge != 2; }
        private static void Shift(PItem it, double dx, double dy, List<PItem> o)
        {
            PItem n = it switch { PLine l => new PLine { Story = l.Story, Para = l.Para, PL = l.PL, L = l.L, W = l.W }, PCell c => new PCell { W = c.W, H = c.H, Fill = c.Fill, B = c.B, Diag = c.Diag, T = c.T, R = c.R, C = c.C, First = c.First, Last = c.Last, Story = c.Story, ColX = c.ColX, Depth = c.Depth }, PRect r => new PRect { W = r.W, H = r.H, Fill = r.Fill, B = r.B }, PObj b => new PObj { O = b.O, Story = b.Story, Para = b.Para, Off = b.Off, Inner = b.Inner, AX = b.AX + dx, AY = b.AY + dy }, PRot t => new PRot { Items = t.Items }, _ => it }; n.X = it.X + dx; n.Y = it.Y + dy; o.Add(n);
        }

        // ---- ページ割り ----
        public sealed class Result { public List<Page> Pages = new(); public Doc D; public bool Done; public string[] Labels; public int OptHash; public LayoutOpt Opt; }

        private Result _r; private Result _old; private Page _pg; private int _si, _col, _pageNo, _lineNo; private double _y, _top, _bottom, _colW, _x; private double[] _colX, _colWs; private double _regionTop, _maxY; private SectProps _s; private bool _empty, _hardTop;
        private readonly List<Rect> _excl = new(); private readonly List<(string Id, List<PItem> It, double H)> _fn = new(); private double _fnH; private double _limit = double.MaxValue; private Check _here = new(); private Queue<Page> _ready = new(); private int _tailFrom; private bool _spliced; private bool _dry;

        private SectProps Eff(SectProps s)
        {
            if (Opt.Mode is "web" or "draft" or "outline") return s with { W = Opt.WebWidth, H = 3000, Top = 8, Bottom = 8, Left = 36, Right = 36, Gutter = 0, Cols = 1, Vertical = false, GridPitch = 0, Type = "continuous", PageBorders = null, Manuscript = null, GridChars = 0, LineNum = 0 };
            return s;
        }
        public IEnumerable<Page> Run(Doc d, Result old, Result res)
        {
            Prepare(d); _r = res; _old = null; res.D = d; res.Labels = _labels; res.Opt = Opt; res.OptHash = Opt.Hash ^ Opt.Mode.GetHashCode() ^ (int)Opt.WebWidth ^ (Opt.OutlineLevel << 20); _ready = new(); _spliced = false; _limit = double.MaxValue; _dry = false;
            var body = d.Body.Blocks; int sect = 0, block = 0, para = 0, line = 0, row = 0; _pageNo = 0; _lineNo = 0; _pg = null; _tailFrom = int.MaxValue; Check resume = null;
            if (old is { Done: true } && old.OptHash == res.OptHash && ReferenceEquals(old.D.Styles, d.Styles) && ReferenceEquals(old.D.Nums, d.Nums) && ReferenceEquals(old.D.Theme, d.Theme) && ReferenceEquals(old.D.Set, d.Set) && SameSects(old.D, d) && NotesSame(old.D, d))
            {
                var ob = old.D.Body.Blocks; int a = 0; while (a < body.Length && a < ob.Length && ReferenceEquals(body[a], ob[a])) a++; int z = 0; while (z < body.Length - a && z < ob.Length - a && ReferenceEquals(body[body.Length - 1 - z], ob[ob.Length - 1 - z])) z++;
                bool sameLab = old.Labels.Length == _labels.Length && old.Labels.SequenceEqual(_labels); if (!sameLab) { int k = 0; while (k < old.Labels.Length && k < _labels.Length && old.Labels[k] == _labels[k]) k++; if (k < _labels.Length) a = Math.Min(a, d.Body.TopBlock(k)); }
                int pi = 0; for (int i = 0; i < old.Pages.Count; i++) if (old.Pages[i].Start is { Ok: true } c && c.Block < a - 1) pi = i;
                if (pi > 0) { resume = old.Pages[pi].Start; res.Pages.AddRange(old.Pages.Take(pi)); for (int i = 0; i < pi; i++) yield return res.Pages[i]; }
                if (sameLab && ob.Length == body.Length && z > 0 && old.D.Body.Count == d.Body.Count) { _old = old; _tailFrom = body.Length - z; }
            }
            if (resume != null) { sect = resume.Sect; block = resume.Block; para = resume.Para; line = resume.Line; row = resume.Row; _pageNo = resume.PageNo - 1; _lineNo = resume.LineNo; }
            var sects = d.Sects; var ends = d.SectEnds;
            for (_si = sect; _si < sects.Length; _si++)
            {
                _s = Eff(sects[_si]); bool cont = _pg != null && (_s.Type == "continuous") && _pg.W == _s.W && _pg.H == _s.H && _pg.S.Vertical == _s.Vertical; _here = new Check { Sect = _si, Block = block, Para = para, Line = line, Row = row, Ok = true };
                if (_s.PageStart != null && resume == null) { if (!cont) _pageNo = _s.PageStart.Value - 1; }
                if (_s.LineNumRestart != "continuous" && resume == null) _lineNo = 0;
                if (cont) { _maxY = Math.Max(_maxY, _y); ColRule(); _regionTop = _maxY; Columns(); _col = 0; SetCol(); }
                else { if (_pg != null) { FinishPage(); if (_s.Type is "evenPage" or "oddPage" && (_pageNo + 1) % 2 != (_s.Type == "oddPage" ? 1 : 0)) { NewPage(); _pg.Blank = true; FinishPage(); } } NewPage(); _pg.Start.Hard = _hardTop = resume?.Hard ?? true; }
                resume = null; bool balance = _s.Cols > 1 && _si + 1 < sects.Length && sects[_si + 1].Type == "continuous" && Opt.Mode == "print"; var snap = balance ? Snap() : null; int b0 = block, p0 = para, l0 = line, r0 = row;
                for (; block <= ends[_si] && block < body.Length; block++) { PlaceBlock(Doc.Main, body, block, para, ref line, ref row); para += Story.CountParas(body[block]); line = row = 0; while (_ready.Count > 0) yield return _ready.Dequeue(); if (_spliced) yield break; if (snap != null && _pg != snap.Pg) { snap = null; } }
                if (snap != null && _col >= 0)
                {
                    // 段の高さをそろえる: 収まる最小の高さを探して組み直す
                    double total = _col * (_bottom - _regionTop) + (_y - _regionTop), lim = _regionTop + total / _s.Cols; int eb = block, ep = para;
                    for (int tr = 0; tr < 60; tr++, lim += 6) { Back(snap); _limit = lim; block = b0; para = p0; line = l0; row = r0; _dry = true; var pg = _pg; bool ok = true; for (; block < eb; block++) { PlaceBlock(Doc.Main, body, block, para, ref line, ref row); para += Story.CountParas(body[block]); line = row = 0; if (_pg != pg || _over) { ok = false; break; } } _dry = false; _over = false; if (ok) break; if (tr == 59) { Back(snap); _limit = double.MaxValue; block = b0; para = p0; for (; block < eb; block++) { PlaceBlock(Doc.Main, body, block, para, ref line, ref row); para += Story.CountParas(body[block]); line = row = 0; } } }
                    _limit = double.MaxValue;
                }
            }
            // 文末脚注
            var en = Editor.Notes(d).Where(n => n.End).ToList();
            if (en.Count > 0 && _pg != null)
            {
                _si = sects.Length - 1; _here = new Check(); if (_y + 30 > _bottom) NextCol(); _pg.Items.Add(new PRule { X = _x, Y = _y + 6, X2 = _x + Math.Min(144, _colW), Y2 = _y + 6, B = Border.Single }); _y += 12;
                foreach (var n in en) { CurNote = n.Id; var bl = d[n.Id].Blocks; int q = 0, li = 0, rw = 0; for (int b = 0; b < bl.Length; b++) { PlaceBlock(n.Id, bl, b, q, ref li, ref rw); q += Story.CountParas(bl[b]); li = rw = 0; } while (_ready.Count > 0) yield return _ready.Dequeue(); }
                CurNote = null;
            }
            FinishPage(); while (_ready.Count > 0) yield return _ready.Dequeue(); res.Done = true; Pages = res.Pages.Count;
        }
        private static bool SameSects(Doc a, Doc b) { if (!ReferenceEquals(a.LastSect, b.LastSect) || a.Sects.Length != b.Sects.Length) return false; for (int i = 0; i < a.Sects.Length; i++) if (!ReferenceEquals(a.Sects[i], b.Sects[i])) return false; foreach (var k in a.Stories) if (k.Key.StartsWith("hf") && !ReferenceEquals(k.Value, b[k.Key])) return false; return a.Stories.Count == b.Stories.Count; }
        private static bool NotesSame(Doc a, Doc b) { foreach (var k in a.Stories) if (k.Key != Doc.Main && !ReferenceEquals(k.Value, b[k.Key])) return false; return true; }

        private sealed class SnapS { public Page Pg; public int Items, Col, LineNo, Fn; public double Y, MaxY, FnH; public bool Empty; public int Ex; public int First, Last; }
        private SnapS Snap() => new() { Pg = _pg, Items = _pg.Items.Count, Col = _col, Y = _y, MaxY = _maxY, LineNo = _lineNo, Empty = _empty, Fn = _fn.Count, FnH = _fnH, Ex = _excl.Count, First = _pg.First, Last = _pg.Last };
        private void Back(SnapS s) { _pg = s.Pg; _pg.Items.RemoveRange(s.Items, _pg.Items.Count - s.Items); _col = s.Col; SetCol(); _y = s.Y; _maxY = s.MaxY; _lineNo = s.LineNo; _empty = s.Empty; _fn.RemoveRange(s.Fn, _fn.Count - s.Fn); _fnH = s.FnH; _excl.RemoveRange(s.Ex, _excl.Count - s.Ex); _pg.First = s.First; _pg.Last = s.Last; }
        private bool _over;

        private void NewPage()
        {
            _pageNo++; var s = _s; int idx = _r.Pages.Count; var pg = new Page { Index = idx, Number = _pageNo, Sect = _si, S = s, W = s.W, H = s.H, Label = Numbering.Fmt(_pageNo, s.PageFmt) }; bool first = s.TitlePg && (idx == 0 || _r.Pages[idx - 1].Sect != _si), even = D.Set.EvenOdd && _pageNo % 2 == 0;
            double hb = 0, ft = 0; if (Opt.Mode == "print" && !Opt.NoHF) { pg.Hdr = Editor.HF(D, _si, first ? "HdrFirst" : even ? "HdrEven" : "HdrDef"); pg.Ftr = Editor.HF(D, _si, first ? "FtrFirst" : even ? "FtrEven" : "FtrDef"); hb = HFHeight(pg.Hdr, s); ft = HFHeight(pg.Ftr, s); }
            bool mir = D.Set.MirrorMargins && _pageNo % 2 == 0; double L = mir ? s.Right : s.Left + s.Gutter, R = mir ? s.Left + s.Gutter : s.Right, T = Math.Max(Math.Abs(s.Top), hb > 0 && s.Top >= 0 ? s.HeaderDist + hb : 0), B = Math.Max(Math.Abs(s.Bottom), ft > 0 && s.Bottom >= 0 ? s.FooterDist + ft : 0); pg.HdrBottom = T; pg.FtrTop = s.H - B;
            if (s.Vertical) { pg.BodyLeft = T; pg.BodyRight = s.H - B; pg.BodyTop = R; pg.BodyBottom = s.W - L; } else { pg.BodyLeft = L; pg.BodyRight = s.W - R; pg.BodyTop = T; pg.BodyBottom = s.H - B; }
            pg.Start = new Check { Sect = _here.Sect, Block = _here.Block, Line = _here.Line, Row = _here.Row, Para = _here.Para, Ok = _here.Ok, PageNo = _pageNo, LineNo = _lineNo }; _pg = pg; _excl.Clear(); _fn.Clear(); _fnH = 0; _regionTop = pg.BodyTop; _maxY = _regionTop; if (s.LineNumRestart == "newPage") _lineNo = 0; Columns(); _col = 0; SetCol(); _hardTop = _hardTop || _r.Pages.Count == 0;
        }
        private readonly Dictionary<(string, double), double> _hfH = new(); private Doc _hfDoc;
        private double HFHeight(string id, SectProps s) { if (id == null) return 0; if (!ReferenceEquals(_hfDoc, D)) { _hfH.Clear(); _hfDoc = D; } double w = s.W - s.Left - s.Right; if (_hfH.TryGetValue((id, w), out double h)) return h; return _hfH[(id, w)] = FlowBox(D[id].Blocks, 0, id, w, null, s with { Vertical = false, GridPitch = 0 }, new List<PItem>(), 0, 0); }
        private SectProps _cs; // いま組んでいる段の設定（_s は先に次のセクションへ進む）
        private void Columns() { _cs = _s; var p = _pg; double w = p.BodyRight - p.BodyLeft; int n = Math.Max(1, _s.Cols); _colX = new double[n]; _colWs = new double[n]; double x = p.BodyLeft; if (_s.ColW != null && _s.ColW.Length == n) { double k = (w - _s.ColGap * (n - 1)) / _s.ColW.Sum(); for (int i = 0; i < n; i++) { _colX[i] = x; _colWs[i] = _s.ColW[i] * k; x += _colWs[i] + _s.ColGap; } } else { double cw = (w - _s.ColGap * (n - 1)) / n; for (int i = 0; i < n; i++) { _colX[i] = x; _colWs[i] = cw; x += cw + _s.ColGap; } } }
        private void SetCol() { _x = _colX[_col]; _colW = _colWs[_col]; _y = _regionTop; _top = _y; _bottom = Math.Min(_pg.BodyBottom, _limit); _empty = true; }
        private void NextCol(bool hard = false)
        {
            if (_spliced) return; _maxY = Math.Max(_maxY, _y); if (_col + 1 < _s.Cols) { _col++; SetCol(); return; }
            if (_dry) { _over = true; SetCol(); _bottom = double.MaxValue; return; }
            FinishPage(); if (_old != null && _here.Ok && _here.Block >= _tailFrom) { foreach (var op in _old.Pages) if (op.Index == _r.Pages.Count && op.Start is { Ok: true } c && c.Block == _here.Block && c.Line == _here.Line && c.Row == _here.Row && c.Sect == _here.Sect && c.Hard == hard && c.PageNo == _pageNo + 1 && c.LineNo == (_s.LineNumRestart == "newPage" ? c.LineNo : _lineNo)) { foreach (var q in _old.Pages.Skip(op.Index)) { _r.Pages.Add(q); _ready.Enqueue(q); } _spliced = true; _r.Done = true; Pages = _r.Pages.Count; return; } }
            NewPage(); _pg.Start.Hard = hard;
        }
        private void ColRule() { if (_cs.ColLine && !_dry) for (int i = 1; i < _colX.Length; i++) { double lx = (_colX[i - 1] + _colWs[i - 1] + _colX[i]) / 2; _pg.Items.Add(new PRule { X = lx, X2 = lx, Y = _regionTop, Y2 = Math.Max(_maxY, _regionTop + 10), B = Border.Single }); } }
        private void FinishPage()
        {
            if (_pg == null || _spliced) return; var p = _pg; _maxY = Math.Max(_maxY, _y);
            if (_fn.Count > 0) { double fy = p.BodyBottom - _fnH; p.Items.Add(new PRule { X = p.BodyLeft, Y = fy + 4, X2 = p.BodyLeft + Math.Min(144, p.BodyRight - p.BodyLeft), Y2 = fy + 4, B = Border.Single }); fy += 8; foreach (var n in _fn) { foreach (var i in n.It) Shift(i, p.BodyLeft, fy, p.Items); fy += n.H; } }
            ColRule();
            if (_cs.VAlign is "center" or "bottom" && _maxY < p.BodyBottom) { double dy = (p.BodyBottom - _fnH - _maxY) / (_cs.VAlign == "center" ? 2 : 1); foreach (var i in p.Items) if (i is not PObj { O: { Float: { VRel: not "paragraph" } } }) { i.Y += dy; if (i is PRule r) r.Y2 += dy; } }
            _r.Pages.Add(p); _ready.Enqueue(p); _pg = null; _hardTop = false;
        }

        private List<(double, double)> Free(double y, double h) { var l = new List<(double, double)> { (0, _colW) }; foreach (var r in _excl) { if (r.Bottom <= y + 0.1 || r.Top >= y + h - 0.1 || r.Right <= _x || r.Left >= _x + _colW) continue; double a = r.Left - _x, b = r.Right - _x; l = l.SelectMany(s => new[] { (s.Item1, Math.Min(s.Item2, a)), (Math.Max(s.Item1, b), s.Item2) }).Where(s => s.Item2 - s.Item1 > 18).ToList(); } return l; }
        private ParaLayout LayoutHere(string story, Paragraph p, int para, double y) { string lb = story == Doc.Main ? _labels[para] : Labels(story)[para]; var pl = Layout(p, _colW, lb, null, _s); if (_excl.Count == 0 || !_excl.Any(r => r.Bottom > y && r.Top < y + pl.H + 60 && r.Right > _x && r.Left < _x + _colW)) return pl; return Layout(p, _colW, lb, null, _s, false, (ly, h) => Free(y + ly, h)); }
        private double NoteH(Line l, out List<(string, List<PItem>, double)> add)
        {
            add = null; double h = 0; if (l.Notes == null) return 0; foreach (var id in l.Notes) { if (id.StartsWith("en") || D[id] == null || _fn.Any(f => f.Id == id)) continue; var o = new List<PItem>(); var (save, sn, it) = (CurNote, _n, _it); _it = new It[64]; CurNote = id; double nh = FlowBox(D[id].Blocks, 0, id, _pg.BodyRight - _pg.BodyLeft, null, _s with { GridPitch = 0 }, o, 0, 0); CurNote = save; _n = sn; _it = it; (add ??= new()).Add((id, o, nh)); h += nh; }
            return h > 0 && _fn.Count == 0 ? h + 8 : h;
        }

        private void PlaceBlock(string story, Block[] bl, int bi, int para, ref int line, ref int row)
        {
            if (_spliced) return; bool main = story == Doc.Main; void here(int l, int r, bool ok = true) { if (main) _here = new Check { Sect = _si, Block = bi, Para = para, Line = l, Row = r, Ok = ok && !_dry }; else _here = new Check(); }
            here(line, row);
            if (bl[bi] is Table t) { PlaceTable(story, t, para, ref row, here); return; }
            var p = (Paragraph)bl[bi]; if (Skip(p)) return; if (Opt.Mode == "outline" && main && D.Styles.Outline(p) >= Opt.OutlineLevel) return; var prev = bi > 0 ? bl[bi - 1] as Paragraph : null; var next = bi + 1 < bl.Length ? bl[bi + 1] as Paragraph : null;
            var pl = LayoutHere(story, p, para, _y); var f = pl.F; bool flow = Opt.Mode != "print";
            if (f.PageBreakBefore == true && !flow && line == 0 && !(_empty && _col == 0 && _regionTop == _pg.BodyTop)) { _col = _s.Cols - 1; NextCol(true); if (_spliced) return; _hardTop = true; pl = LayoutHere(story, p, para, _y); }
            double before = line > 0 ? 0 : pl.Before; if (f.Contextual == true && prev != null && prev.F.Style == p.F.Style) before = 0; if (_empty && !_hardTop && _y == _pg.BodyTop) before = 0; double avail() => _bottom - _y - _fnH;
            if (line == 0 && !_empty && !flow)
            {
                double need = 0; if (f.KeepLines == true || f.KeepNext == true) need = before + pl.H; if (f.KeepNext == true) { int k = bi + 1; int pa = para + 1; for (; k < bl.Length && k < bi + 12; k++) { if (bl[k] is Paragraph q) { var ql = Layout(q, _colW, story == Doc.Main ? _labels[pa] : null, null, _s); if (ql.F.KeepNext == true) { need += ql.Before + ql.H + ql.After; pa++; continue; } need += pl.After + ql.Before + ql.Lines.Take(2).Sum(l => l.H); } else if (bl[k] is Table tt) need += 20; break; } }
                if (need > avail() && need < _pg.BodyBottom - _pg.BodyTop) { NextCol(); if (_spliced) return; pl = LayoutHere(story, p, para, _y); before = 0; }
            }
            _y += before; int i = line; double paraTop = _y; _hardTop = false;
            if (pl.Floats != null && line == 0)
            {
                bool re = false; foreach (var fl in pl.Floats)
                {
                    double ly = pl.Lines[fl.Line].Y; if (_y + ly > _bottom) ly = 0; if (fl.O.Float.VRel == "paragraph" && !_empty && !flow && fl.O.Float.Wrap is "square" or "tight" or "topBottom" && _y + ly + fl.O.Float.Y + fl.O.H > _bottom + 2 && fl.O.H < _pg.BodyBottom - _pg.BodyTop && !re && fl.O.Float.VRel == "paragraph") { NextCol(); if (_spliced) return; paraTop = _y; pl = LayoutHere(story, p, para, _y); ly = 0; }
                    var po = Place(fl.O, story, para, fl.Off, _x, _y + (fl.O.Float.VRel == "paragraph" ? 0 : ly), _colW, _s, _pg.BodyLeft, _pg.BodyTop, _pg.BodyRight - _pg.BodyLeft, _pg.BodyBottom - _pg.BodyTop, _pg); _pg.Items.Add(po); string wr = fl.O.Float.Wrap;
                    if (wr is "square" or "tight" or "topBottom") { double ds = fl.O.Float.Dist; _excl.Add(wr == "topBottom" ? new Rect(0, po.Y - ds / 2, 5000, fl.O.H + ds) : new Rect(po.X - ds, po.Y, fl.O.W + 2 * ds, fl.O.H + 1)); re = true; }
                }
                if (re) pl = LayoutHere(story, p, para, _y);
            }
            if (pl.Drop != null && line == 0) { }
            while (i < pl.Lines.Length)
            {
                // この段に入る行数を決める
                double used = 0; int k = i; double yb = pl.Lines[i].Y; double nh = 0; var notes = new List<(string, List<PItem>, double)>(); char brk = '\0'; int fnc = _fn.Count;
                for (; k < pl.Lines.Length; k++) { var l = pl.Lines[k]; double nn = NoteH(l, out var add); if (notes.Count > 0 && nn > 0 && fnc == 0) nn -= 8; if (!flow && l.Y - yb + l.H + nh + nn > avail() + 0.5 && !(k == i && _empty)) break; used = l.Y - yb + l.H; nh += nn; if (add != null) notes.AddRange(add); if (l.Break is '\f' or '\v' && !flow) { brk = l.Break; k++; break; } }
                int n = pl.Lines.Length; if (brk == '\0' && k < n && f.Widow != false && !flow && n > 1) { if (f.KeepLines == true && i == 0 && !_empty) k = 0; else if (n - k == 1 && k - i > (i == 0 ? 2 : 1)) k--; else if (n - k == 1 && k - i == 2 && i == 0 && !_empty) k = i; if (k - i == 1 && i == 0 && !_empty) k = i; }
                if (k <= i) { here(i, 0); NextCol(); if (_spliced) return; if (_over) return; if (_excl.Count > 0 || pl.KeyW != _colW) { var np = LayoutHere(story, p, para, _y - (i > 0 ? yb : 0)); if (i < np.Lines.Length) pl = np; } paraTop = _y; continue; }
                var added = notes.Where(a => true).ToList(); if (k < n || true) { added = new(); nh = 0; for (int q = i; q < k; q++) { double nn = NoteH(pl.Lines[q], out var add); if (add != null) { foreach (var a in add) if (_fn.All(z => z.Id != a.Item1)) { _fn.Add(a); } _fnH += nn; } } }
                double y0 = _y; for (int q = i; q < k; q++)
                {
                    _pg.Items.Add(new PLine { X = _x, Y = y0 + pl.Lines[q].Y - yb, Story = story, Para = para, PL = pl, L = q, W = _colW });
                    if (_s.LineNum > 0 && main && f.NoLineNum != true && !(q > 0 && pl.Lines[q].Y == pl.Lines[q - 1].Y)) { _lineNo++; if (_lineNo % _s.LineNum == 0) { var rc = Resolve(D.Styles.Resolve(null).C, LineNumF); var sg = Shape(_lineNo.ToString(), rc); _pg.Items.Add(new PText { X = _x - 12 - sg.Sum(z => z.W), Y = y0 + pl.Lines[q].Y - yb + pl.Lines[q].Base, S = sg }); } }
                }
                double ye = _y + pl.Lines[k - 1].Y + pl.Lines[k - 1].H - yb; Decor(_pg.Items, pl, _x, _y, _colW, ye, i == 0 ? prev : null, k == n ? next : null, i == 0, k == n); _y = ye; _empty = false; if (main) { _pg.First = Math.Min(_pg.First, para); _pg.Last = Math.Max(_pg.Last, para); }
                i = k; if (brk != '\0' && (i < n || bi + 1 < bl.Length)) { here(i, 0, i < n); if (i >= n) _here = main ? new Check { Sect = _si, Block = bi + 1, Para = para + 1, Ok = !_dry } : new Check(); if (i >= n && main && bi + 1 > D.SectEnds[_si]) break; if (brk == '\f') { _col = _s.Cols - 1; } NextCol(true); if (_spliced) return; _hardTop = true; paraTop = _y; if (_over) return; if (i >= n) return; }
                else if (i < n) { here(i, 0); NextCol(); if (_spliced || _over) return; if (_excl.Count > 0 || pl.KeyW != _colW) { var np = LayoutHere(story, p, para, _y); if (i < np.Lines.Length) pl = np; } }
            }
            double after = pl.After; if (f.Contextual == true && next != null && next.F.Style == p.F.Style) after = 0; _y += after; _maxY = Math.Max(_maxY, Math.Min(_y, _pg.BodyBottom));
        }
        private static readonly CharFmt LineNumF = new() { Size = 9, Color = "808080" };

        private void PlaceTable(string story, Table t, int para, ref int row, Action<int, int, bool> here)
        {
            bool flow = Opt.Mode != "print"; var rows = LayoutTable(t, para, story, _colW, _s); double tx = _x + TableX(t, _colW); int hdr = 0; while (hdr < rows.Count && rows[hdr].T.Rows[rows[hdr].R].F.Header) hdr++; if (hdr >= rows.Count) hdr = 0; if (story == Doc.Main) _pg.First = Math.Min(_pg.First, para); int last = para + Story.CountParas(t) - 1;
            if (row > 0) Heads();
            for (int r = row; r < rows.Count; r++)
            {
                var rl = rows[r]; double av = _bottom - _y - _fnH; double nh = 0; var nl = rl.Cells.SelectMany(c => c.Items.OfType<PLine>()).Select(q => q.Line).Where(l => l.Notes != null).ToList(); foreach (var l in nl) nh += NoteH(l, out _); av -= nh;
                if (rl.H <= av + 0.5 || flow) { Put(rl, 0, double.MaxValue, rl.H, r); Notes(); continue; }
                bool can = !t.Rows[rl.R].F.CantSplit && !t.Rows[rl.R].F.Exact && rl.Cells.All(c => !c.Rot); double minLine = rl.Cells.SelectMany(c => c.Items.OfType<PLine>()).Select(q => q.Line.H).DefaultIfEmpty(12).Max();
                if (!_empty && (!can || av < minLine * 2 + t.F.PadT || rl.H <= _pg.BodyBottom - _pg.BodyTop && rl.H < minLine * 3)) { here(0, r, r > 0 || true); NextCol(); if (_spliced || _over) return; tx = _x + TableX(t, _colW); Heads(); r--; _empty = r + 1 == 0 && _empty; if (_bottom - _y < rl.H && !can) { Put(rl, 0, double.MaxValue, rl.H, r + 1); r++; } continue; }
                // 行の途中で改ページする
                double from = 0, pad = t.F.PadT + t.F.PadB; int guard = 0; while (guard++ < 500)
                {
                    double room = Math.Max(minLine, _bottom - _y - _fnH - pad), cut = from; foreach (var q in rl.Cells.Where(c => c.Rows == 1).SelectMany(c => c.Items.OfType<PLine>())) { double b = q.Y + q.Line.H; if (b <= from + room + 0.5) cut = Math.Max(cut, b); }
                    double rest = rl.Cells.Where(c => c.Rows == 1).Select(c => c.H - pad).DefaultIfEmpty(rl.H).Max() - from; if (rest <= room + 0.5) { Put(rl, from, double.MaxValue, rest + pad, r); break; }
                    if (cut <= from) cut = from + room; Put(rl, from, cut, _bottom - _y - _fnH, r); from = cut; _here = new Check(); NextCol(); if (_spliced || _over) return; tx = _x + TableX(t, _colW); Heads();
                }
                Notes();
                void Notes() { foreach (var l in nl) { _fnH += NoteH(l, out var add); if (add != null) foreach (var a in add) if (_fn.All(z => z.Id != a.Item1)) _fn.Add(a); } }
            }
            void Heads() { if (story == Doc.Main) _pg.First = Math.Min(_pg.First, para); for (int i = 0; i < hdr; i++) { EmitRow(rows[i], _pg.Items, tx, _y, 0, double.MaxValue, -1, rows); _y += rows[i].H; } }
            void Put(RowL rl, double a, double b, double h, int r) { EmitRow(rl, _pg.Items, tx, _y, a, b, h, rows); _y += h; _empty = false; _maxY = Math.Max(_maxY, _y); if (story == Doc.Main) _pg.Last = Math.Max(_pg.Last, Math.Min(last, rl.Cells.Max(c => c.First + Story.CountParas(c.C.Blocks) - 1))); if (story == Doc.Main) _pg.First = Math.Min(_pg.First, rl.Cells[0].First); }
        }

        /// <summary>ページのヘッダー・フッターを必要になったときに組む。</summary>
        public void EnsureHF(Page p, int pages)
        {
            if (p.HF != null) return; p.HF = new List<PItem>(); if (p.Blank) return; Pages = pages; PageNo = p.Number; PageText = p.Label; SectPages = _r?.Pages.Count(q => q.Sect == p.Sect) ?? 1; var s = p.S with { Vertical = false, GridPitch = 0 }; bool mir = D.Set.MirrorMargins && p.Number % 2 == 0; double x = mir ? s.Right : s.Left + s.Gutter, w = s.W - s.Left - s.Right - s.Gutter;
            if (p.Hdr != null && D[p.Hdr] != null) FlowBox(D[p.Hdr].Blocks, 0, p.Hdr, w, null, s, p.HF, x, s.HeaderDist); if (p.Ftr != null && D[p.Ftr] != null) { var l = new List<PItem>(); double h = FlowBox(D[p.Ftr].Blocks, 0, p.Ftr, w, null, s, l, 0, 0); foreach (var i in l) Shift(i, x, s.H - s.FooterDist - h, p.HF); }
        }
    }
    /// <summary>縦書きセル: 中身を 90 度回して描く。</summary>
    public sealed class PRot : PItem { public List<PItem> Items; }
}
