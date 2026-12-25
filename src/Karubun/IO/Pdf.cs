using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Karubun.Core;
using Karubun.Layout;

namespace Karubun.IO
{
    /// <summary>画面と同じ描画命令をたどって PDF にする。文字は選択・検索できる形で埋め込む。</summary>
    public sealed class Pdf
    {
        private readonly Stream _s; private readonly List<long> _off = new() { 0 }; private long _pos; private readonly Dictionary<GlyphTypeface, FontUse> _fonts = new(); private readonly Dictionary<ImageSource, int> _imgs = new(); private readonly Dictionary<int, string> _gs = new(); private StringBuilder _c; private HashSet<string> _useF, _useX; private HashSet<int> _useG;
        private sealed class FontUse { public string Name; public int Id; public SortedDictionary<ushort, string> Glyphs = new(); public bool Outline; }
        private Pdf(Stream s) { _s = s; }
        private static string N(double d) => Math.Abs(d) < 0.00005 ? "0" : d.ToString("0.####", CultureInfo.InvariantCulture);

        public static void Save(Doc d, Engine.Result r, Engine e, string path, int from = 1, int to = int.MaxValue) { string tmp = path + ".~tmp"; using (var fs = File.Create(tmp)) new Pdf(fs).Write(d, r.Pages.Where(p => p.Index + 1 >= from && p.Index + 1 <= to).ToList(), r.Pages.Count, e); if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path); }

        private int New() { _off.Add(0); return _off.Count - 1; }
        private void Raw(string s) { var b = Encoding.GetEncoding(28591).GetBytes(s); _s.Write(b, 0, b.Length); _pos += b.Length; }
        private void Obj(int id, string body) { _off[id] = _pos; Raw($"{id} 0 obj\n{body}\nendobj\n"); }
        private void StreamObj(int id, string dict, byte[] data, bool deflate = true) { if (deflate) { data = Zip(data); dict += "/Filter/FlateDecode"; } _off[id] = _pos; Raw($"{id} 0 obj\n<<{dict}/Length {data.Length}>>stream\n"); _s.Write(data, 0, data.Length); _pos += data.Length; Raw("\nendstream\nendobj\n"); }
        private static byte[] Zip(byte[] d) { using var ms = new MemoryStream(); ms.WriteByte(0x78); ms.WriteByte(0x9C); using (var z = new DeflateStream(ms, CompressionLevel.Optimal, true)) z.Write(d, 0, d.Length); uint a = 1, b = 0; foreach (var x in d) { a = (a + x) % 65521; b = (b + a) % 65521; } uint ad = b << 16 | a; foreach (int sh in new[] { 24, 16, 8, 0 }) ms.WriteByte((byte)(ad >> sh)); return ms.ToArray(); }
        private static string Str(string s) => "<FEFF" + string.Concat((s ?? "").Select(c => ((int)c).ToString("X4"))) + ">";

        private void Write(Doc d, List<Page> pages, int total, Engine e)
        {
            Raw("%PDF-1.7\n%âãÏÓ\n"); int cat = New(), tree = New(), info = New(), res = New(); var ids = pages.Select(_ => New()).ToList(); var rd = new Renderer { E = e, ForPrint = true, ShowTableGrid = false }; var marks = new Dictionary<string, (int Page, double Y)>(); var paraAt = new Dictionary<int, (int Page, double Y)>();
            for (int i = 0; i < pages.Count; i++) foreach (var l in pages[i].Items.OfType<PLine>()) if (l.Story == Doc.Main && l.L == 0 && !paraAt.ContainsKey(l.Para)) paraAt[l.Para] = (i, pages[i].S.Vertical ? pages[i].H : pages[i].H - l.Y); foreach (var m in Editor.Marks(d)) if (m.Story == Doc.Main && paraAt.TryGetValue(m.A.P, out var at)) marks[m.Name] = at;
            for (int i = 0; i < pages.Count; i++)
            {
                var p = pages[i]; var v = new DrawingVisual(); using (var dc = v.RenderOpen()) rd.Page(dc, p, total); _c = new StringBuilder(); _useF = new(); _useX = new(); _useG = new(); _c.Append($"1 0 0 -1 0 {N(p.H)} cm\n"); if (VisualTreeHelper.GetDrawing(v) is { } dg) Draw(dg, 1); int c = New(); StreamObj(c, "", Encoding.ASCII.GetBytes(_c.ToString()));
                var an = new List<string>(); foreach (var h in new UI.PageMap(p).Lines) foreach (var s in h.L.Line.Segs) if (s.F?.Link is { } lk && s.W > 0) { var r = new Rect(h.L.X + s.X, h.L.Y, s.W, h.L.Line.H); r.Transform(h.M); string box = $"[{N(r.Left)} {N(p.H - r.Bottom)} {N(r.Right)} {N(p.H - r.Top)}]"; if (lk.StartsWith("#")) { if (marks.TryGetValue(lk.Substring(1), out var t)) an.Add($"<</Type/Annot/Subtype/Link/Rect{box}/Border[0 0 0]/Dest[{ids[t.Page]} 0 R/XYZ 0 {N(t.Y + 10)} null]>>"); } else an.Add($"<</Type/Annot/Subtype/Link/Rect{box}/Border[0 0 0]/A<</S/URI/URI({Esc(Uri.EscapeUriString(lk))})>>>>"); }
                Obj(ids[i], $"<</Type/Page/Parent {tree} 0 R/MediaBox[0 0 {N(p.W)} {N(p.H)}]/Resources {res} 0 R/Contents {c} 0 R{(an.Count > 0 ? "/Annots[" + string.Concat(an) + "]" : "")}>>");
            }
            foreach (var kv in _fonts) Font(kv.Key, kv.Value); Obj(res, $"<</ProcSet[/PDF/Text/ImageC/ImageB]/Font<<{string.Concat(_fonts.Values.Where(f => !f.Outline).Select(f => $"/{f.Name} {f.Id} 0 R"))}>>/XObject<<{string.Concat(_imgs.Values.Where(v => v > 0).Select(v => $"/X{v} {v} 0 R"))}>>/ExtGState<<{string.Concat(_gs.Select(g => $"/{g.Value}<</ca {N(g.Key / 1000.0)}/CA {N(g.Key / 1000.0)}>>"))}>>>>"); Obj(tree, $"<</Type/Pages/Count {ids.Count}/Kids[{string.Join(" ", ids.Select(i => i + " 0 R"))}]>>");
            // しおり（見出し）
            int ol = 0; var hs = new Editor(d).Headings().Where(h => paraAt.ContainsKey(h.P)).ToList(); if (hs.Count > 0) { ol = New(); var oid = hs.Select(_ => New()).ToList(); var par = new int[hs.Count]; for (int i = 0; i < hs.Count; i++) { par[i] = -1; for (int k = i - 1; k >= 0; k--) if (hs[k].Lv < hs[i].Lv) { par[i] = k; break; } } for (int i = 0; i < hs.Count; i++) { var sib = Enumerable.Range(0, hs.Count).Where(k => par[k] == par[i]).ToList(); int at = sib.IndexOf(i); var kids = Enumerable.Range(0, hs.Count).Where(k => par[k] == i).ToList(); var t = paraAt[hs[i].P]; Obj(oid[i], $"<</Title{Str(hs[i].Text)}/Parent {(par[i] < 0 ? ol : oid[par[i]])} 0 R{(at > 0 ? $"/Prev {oid[sib[at - 1]]} 0 R" : "")}{(at < sib.Count - 1 ? $"/Next {oid[sib[at + 1]]} 0 R" : "")}{(kids.Count > 0 ? $"/First {oid[kids[0]]} 0 R/Last {oid[kids[kids.Count - 1]]} 0 R/Count {kids.Count}" : "")}/Dest[{ids[t.Page]} 0 R/XYZ 0 {N(t.Y + 10)} null]>>"); } var top = Enumerable.Range(0, hs.Count).Where(k => par[k] < 0).ToList(); Obj(ol, $"<</Type/Outlines/First {oid[top[0]]} 0 R/Last {oid[top[top.Count - 1]]} 0 R/Count {top.Count}>>"); }
            Obj(info, $"<</Title{Str(d.Set.Title)}/Author{Str(d.Set.Author)}/Subject{Str(d.Set.Subject)}/Keywords{Str(d.Set.Keywords)}/Producer(Karubun)/CreationDate(D:{DateTime.Now:yyyyMMddHHmmss})>>"); Obj(cat, $"<</Type/Catalog/Pages {tree} 0 R/Lang(ja-JP)/ViewerPreferences<</DisplayDocTitle {(d.Set.Title != "" ? "true" : "false")}>>{(ol > 0 ? $"/Outlines {ol} 0 R/PageMode/UseOutlines" : "")}>>");
            long x = _pos; Raw($"xref\n0 {_off.Count}\n0000000000 65535 f \n" + string.Concat(_off.Skip(1).Select(o => $"{o:0000000000} 00000 n \n")) + $"trailer\n<</Size {_off.Count}/Root {cat} 0 R/Info {info} 0 R>>\nstartxref\n{x}\n%%EOF");
        }
        private static string Esc(string s) => new string(s.Where(c => c is >= ' ' and < (char)127).ToArray()).Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");

        // ---- 描画命令 ----
        private void Cm(Matrix m) => _c.Append($"{N(m.M11)} {N(m.M12)} {N(m.M21)} {N(m.M22)} {N(m.OffsetX)} {N(m.OffsetY)} cm\n");
        private void Draw(Drawing d, double op)
        {
            switch (d)
            {
                case DrawingGroup g: { if (g.Children.Count == 0) return; bool q = g.Transform != null && !g.Transform.Value.IsIdentity || g.ClipGeometry != null; double o = op * g.Opacity; if (q) { _c.Append("q\n"); if (g.Transform != null && !g.Transform.Value.IsIdentity) Cm(g.Transform.Value); if (g.ClipGeometry != null) { Path(g.ClipGeometry); _c.Append("W n\n"); } } foreach (var k in g.Children) Draw(k, o); if (q) _c.Append("Q\n"); break; }
                case GeometryDrawing g: { var fill = g.Brush as SolidColorBrush; bool f = fill != null && fill.Color.A > 0, st = g.Pen is { Brush: SolidColorBrush } && g.Pen.Thickness > 0; if (g.Geometry == null || (!f && !st)) return; double fo = f ? fill.Color.A / 255.0 * fill.Opacity * op : 1, so = st ? ((SolidColorBrush)g.Pen.Brush).Color.A / 255.0 * g.Pen.Brush.Opacity * op : 1; _c.Append("q\n"); Alpha(f ? fo : so); if (f) Rgb(fill.Color, "rg"); if (st) SetPen(g.Pen); bool eo = Path(g.Geometry); _c.Append(f && st ? (eo ? "B*\n" : "B\n") : f ? (eo ? "f*\n" : "f\n") : "S\n"); _c.Append("Q\n"); break; }
                case GlyphRunDrawing g: if (g.ForegroundBrush is SolidColorBrush b && g.GlyphRun != null) Glyphs(g.GlyphRun, b, op); break;
                case ImageDrawing i: { int x = Image(i.ImageSource); if (x == 0) return; _c.Append("q\n"); Alpha(op); var r = i.Rect; Cm(new Matrix(r.Width, 0, 0, -r.Height, r.X, r.Bottom)); _c.Append($"/X{x} Do\nQ\n"); break; }
            }
        }
        private void Alpha(double a) { int k = (int)Math.Round(Math.Max(0, Math.Min(1, a)) * 1000); if (k >= 1000) return; if (!_gs.TryGetValue(k, out var n)) _gs[k] = n = "G" + k; _c.Append($"/{n} gs\n"); }
        private void Rgb(Color c, string op) => _c.Append($"{N(c.R / 255.0)} {N(c.G / 255.0)} {N(c.B / 255.0)} {op}\n");
        private void SetPen(Pen p) { Rgb(((SolidColorBrush)p.Brush).Color, "RG"); _c.Append($"{N(p.Thickness)} w {(p.StartLineCap == PenLineCap.Round ? 1 : 0)} J {(p.LineJoin == PenLineJoin.Round ? 1 : 0)} j\n"); if (p.DashStyle?.Dashes is { Count: > 0 } ds) _c.Append("[" + string.Join(" ", ds.Select(x => N(Math.Max(0.01, x * p.Thickness)))) + "] " + N(p.DashStyle.Offset * p.Thickness) + " d\n"); }
        private bool Path(Geometry g)
        {
            if (g is RectangleGeometry { RadiusX: 0 } rg && (rg.Transform == null || rg.Transform.Value.IsIdentity)) { _c.Append($"{N(rg.Rect.X)} {N(rg.Rect.Y)} {N(rg.Rect.Width)} {N(rg.Rect.Height)} re\n"); return false; }
            var pg = PathGeometry.CreateFromGeometry(g); if (pg.Figures.Any(f => f.Segments.Any(s => s is ArcSegment))) pg = g.GetFlattenedPathGeometry(0.05, ToleranceType.Absolute); var m = pg.Transform?.Value ?? Matrix.Identity; string pt(Point p) { p = m.Transform(p); return N(p.X) + " " + N(p.Y); }
            foreach (var f in pg.Figures) { var cur = f.StartPoint; _c.Append(pt(cur) + " m\n"); void q2(Point a, Point b) { var c1 = cur + (a - cur) * 2 / 3; var c2 = b + (a - b) * 2 / 3; _c.Append($"{pt(c1)} {pt(c2)} {pt(b)} c\n"); cur = b; } foreach (var s in f.Segments) switch (s) { case LineSegment l: _c.Append(pt(l.Point) + " l\n"); cur = l.Point; break; case PolyLineSegment l: foreach (var p in l.Points) { _c.Append(pt(p) + " l\n"); cur = p; } break; case BezierSegment b: _c.Append($"{pt(b.Point1)} {pt(b.Point2)} {pt(b.Point3)} c\n"); cur = b.Point3; break; case PolyBezierSegment b: for (int i = 0; i + 2 < b.Points.Count; i += 3) { _c.Append($"{pt(b.Points[i])} {pt(b.Points[i + 1])} {pt(b.Points[i + 2])} c\n"); cur = b.Points[i + 2]; } break; case QuadraticBezierSegment b: q2(b.Point1, b.Point2); break; case PolyQuadraticBezierSegment b: for (int i = 0; i + 1 < b.Points.Count; i += 2) q2(b.Points[i], b.Points[i + 1]); break; } if (f.IsClosed) _c.Append("h\n"); }
            return pg.FillRule == FillRule.EvenOdd;
        }
        private void Glyphs(GlyphRun r, SolidColorBrush br, double op)
        {
            var gt = r.GlyphTypeface; if (!_fonts.TryGetValue(gt, out var fu)) { _fonts[gt] = fu = new FontUse { Name = "F" + (_fonts.Count + 1), Outline = !CanEmbed(gt) }; if (!fu.Outline) fu.Id = New(); }
            double o = br.Color.A / 255.0 * br.Opacity * op; _c.Append("q\n"); Alpha(o); Rgb(br.Color, "rg");
            if (fu.Outline) { if (Path(r.BuildGeometry())) _c.Append("f*\nQ\n"); else _c.Append("f\nQ\n"); return; }
            var ch = r.Characters; for (int i = 0; i < r.GlyphIndices.Count; i++) if (!fu.Glyphs.ContainsKey(r.GlyphIndices[i]) && ch != null && i < ch.Count) { string u = ch[i].ToString(); if (char.IsHighSurrogate(ch[i]) && i + 1 < ch.Count) u += ch[i + 1]; else if (char.IsLowSurrogate(ch[i])) u = ""; fu.Glyphs[r.GlyphIndices[i]] = u; }
            double sz = r.FontRenderingEmSize, skew = (gt.StyleSimulations & StyleSimulations.ItalicSimulation) != 0 ? 0.34 : 0; if ((gt.StyleSimulations & StyleSimulations.BoldSimulation) != 0) { Rgb(br.Color, "RG"); _c.Append($"{N(sz * 0.03)} w 2 Tr\n"); }
            _c.Append($"BT /{fu.Name} {N(sz)} Tf 1 0 {N(skew)} -1 {N(r.BaselineOrigin.X)} {N(r.BaselineOrigin.Y)} Tm ["); var sb = new StringBuilder("<"); for (int i = 0; i < r.GlyphIndices.Count; i++) { sb.Append(r.GlyphIndices[i].ToString("X4")); double adj = (gt.AdvanceWidths[r.GlyphIndices[i]] - r.AdvanceWidths[i] / sz) * 1000; if (Math.Abs(adj) > 0.5 && i < r.GlyphIndices.Count - 1) sb.Append($">{N(Math.Round(adj, 1))}<"); }
            _c.Append(sb).Append(">] TJ ET\nQ\n");
        }
        private static bool CanEmbed(GlyphTypeface gt) { if (gt.EmbeddingRights is FontEmbeddingRight.RestrictedLicense) return false; try { using var s = gt.GetFontStream(); var b = new byte[4]; if (s.Read(b, 0, 4) < 4 || b[0] == (byte)'O') return false; var t = gt.ComputeSubset(new List<ushort> { 0, 3 }); return t != null && t.Length > 100 && !(t[0] == 'O'); } catch (Exception e) when (e is IOException or NotSupportedException or FileFormatException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { return false; } }
        private void Font(GlyphTypeface gt, FontUse f)
        {
            if (f.Outline) return; var used = f.Glyphs.Keys.ToList(); if (!used.Contains(0)) used.Insert(0, 0); var data = gt.ComputeSubset(used); string nm = new string((gt.FamilyNames.TryGetValue(CultureInfo.GetCultureInfo("en-us"), out var en) ? en : "Font").Where(c => c is > ' ' and < (char)127 && !"()<>[]{}/%#".Contains(c)).ToArray()); string tag = string.Concat(Enumerable.Range(0, 6).Select(i => (char)('A' + (f.Id * 7919 >> i * 3) % 26))) + "+" + nm; int ff = New(), fd = New(), cf = New(), tu = New();
            StreamObj(ff, $"/Length1 {data.Length}", data); double k = 1000; Obj(fd, $"<</Type/FontDescriptor/FontName/{tag}/Flags 4/FontBBox[-200 -300 1200 1100]/ItalicAngle 0/Ascent {N(gt.Baseline * k)}/Descent {N((gt.Baseline - gt.Height) * k)}/CapHeight {N(gt.CapsHeight * k)}/StemV 80/FontFile2 {ff} 0 R>>"); Obj(cf, $"<</Type/Font/Subtype/CIDFontType2/BaseFont/{tag}/CIDSystemInfo<</Registry(Adobe)/Ordering(Identity)/Supplement 0>>/FontDescriptor {fd} 0 R/DW 1000/CIDToGIDMap/Identity/W[{string.Concat(used.Select(g => $"{g}[{N(Math.Round(gt.AdvanceWidths[g] * k, 2))}]"))}]>>");
            var sb = new StringBuilder("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n/CMapName /Adobe-Identity-UCS def\n/CMapType 2 def\n1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n"); var l = f.Glyphs.Where(g => g.Value != "").ToList(); for (int i = 0; i < l.Count; i += 100) { var part = l.Skip(i).Take(100).ToList(); sb.Append(part.Count + " beginbfchar\n"); foreach (var g in part) sb.Append($"<{g.Key:X4}> <{string.Concat(g.Value.Select(c => ((int)c).ToString("X4")))}>\n"); sb.Append("endbfchar\n"); }
            sb.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend"); StreamObj(tu, "", Encoding.ASCII.GetBytes(sb.ToString()));
            Obj(f.Id, $"<</Type/Font/Subtype/Type0/BaseFont/{tag}/Encoding/Identity-H/DescendantFonts[{cf} 0 R]/ToUnicode {tu} 0 R>>");
        }
        private int Image(ImageSource src)
        {
            if (src == null) return 0; if (_imgs.TryGetValue(src, out int id)) return id; if (src is not BitmapSource b) return _imgs[src] = 0; var c = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0); int w = c.PixelWidth, h = c.PixelHeight; var px = new byte[w * h * 4]; c.CopyPixels(px, w * 4, 0); var rgb = new byte[w * h * 3]; var al = new byte[w * h]; bool a = false; for (int i = 0; i < w * h; i++) { rgb[i * 3] = px[i * 4 + 2]; rgb[i * 3 + 1] = px[i * 4 + 1]; rgb[i * 3 + 2] = px[i * 4]; al[i] = px[i * 4 + 3]; a |= al[i] != 255; }
            int sm = 0; if (a) { sm = New(); StreamObj(sm, $"/Type/XObject/Subtype/Image/Width {w}/Height {h}/ColorSpace/DeviceGray/BitsPerComponent 8", al); }
            id = New(); string dict = $"/Type/XObject/Subtype/Image/Width {w}/Height {h}/ColorSpace/DeviceRGB/BitsPerComponent 8{(a ? $"/SMask {sm} 0 R" : "")}"; if (w * h > 120000) { var en = new JpegBitmapEncoder { QualityLevel = 90 }; en.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, PixelFormats.Rgb24, null, rgb, w * 3))); using var ms = new MemoryStream(); en.Save(ms); StreamObj(id, dict + "/Filter/DCTDecode", ms.ToArray(), false); } else StreamObj(id, dict, rgb); return _imgs[src] = id;
        }
    }
}
