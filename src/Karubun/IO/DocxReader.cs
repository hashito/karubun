using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Karubun.Core;
using static Karubun.IO.Ns;

namespace Karubun.IO
{
    /// <summary>Word 形式（.docx / .docm / .dotx）を読み込む。マクロは読み込まない。</summary>
    public sealed class DocxReader
    {
        private const long MaxPart = 512L << 20; // 圧縮爆弾よけ
        private sealed class Part { public string Path; public XElement X; public Dictionary<string, (string Type, string Target, bool Ext)> Rels = new(); }
        private ZipArchive _z; private Doc _d; private Part _cur; private readonly Dictionary<string, string> _ct = new(), _ctExt = new(); private readonly Dictionary<string, string> _noteMap = new(), _hfMap = new(); private readonly Dictionary<string, byte[]> _bin = new(); private readonly Dictionary<string, string> _styleNames = new();
        public static Doc Load(string path) { Locked.Last = null; if (IsCompound(path)) { using var ms = Locked.Open(path); return Load(ms); } using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); return Load(fs); }
        private static bool IsCompound(string path) { using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); return f.ReadByte() == 0xD0 && f.ReadByte() == 0xCF; }
        public static Doc Load(Stream s)
        {
            var head = new byte[8]; int n = s.Read(head, 0, 8); s.Position = 0; if (n >= 4 && head[0] == 0xD0 && head[1] == 0xCF) throw new InvalidDataException(L.T("this_file_is_password_encrypted_or"));
            using var z = new ZipArchive(s, ZipArchiveMode.Read, true); return new DocxReader { _z = z }.Read();
        }

        // ---- 部品 ----
        private ZipArchiveEntry Entry(string p) { p = p.TrimStart('/'); return _z.GetEntry(p) ?? _z.Entries.FirstOrDefault(e => string.Equals(e.FullName.Replace('\\', '/'), p, StringComparison.OrdinalIgnoreCase)); }
        private byte[] Bytes(string p) { if (_bin.TryGetValue(p, out var b)) return b; var e = Entry(p); if (e == null) return null; if (e.Length > MaxPart) throw new InvalidDataException(L.T("part_too_large") + p); using var s = new Capped(e.Open(), this, p); using var ms = new MemoryStream(); s.CopyTo(ms); return _bin[p] = ms.ToArray(); }
        private XElement Xml(string p) { var e = Entry(p); if (e == null) return null; if (e.Length > MaxPart) throw new InvalidDataException(L.T("part_too_large") + p); using var s = new Capped(e.Open(), this, p); using var r = XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }); return Strict(XDocument.Load(r, LoadOptions.PreserveWhitespace).Root); }
        private const long MaxTotal = 512L << 20; private long _total;
        /// <summary>zip の見出しにある大きさは偽れるので、実際に展開したバイト数で部品ごとと文書全体の両方で 512 MB の上限を見る。</summary>
        internal sealed class Capped : Stream
        {
            private readonly Stream _s; private readonly DocxReader _r; private readonly string _p; private readonly long _max; private readonly long[] _b; private long _n;
            public Capped(Stream s, DocxReader r, string p, long max = MaxPart, long[] budget = null) { _s = s; _r = r; _p = p; _max = max; _b = budget; }
            public override int Read(byte[] buffer, int offset, int count)
            {
                int k = _s.Read(buffer, offset, count); _n += k; if (_r != null) _r._total += k; if (_b != null) _b[0] += k;
                if (_n > _max || _r?._total > MaxTotal || _b?[0] > MaxTotal) throw new InvalidDataException(L.T("some_parts_are_too_large_when") + _p); return k;
            }
            public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false; public override long Length => throw new NotSupportedException();
            public override long Position { get => _n; set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            protected override void Dispose(bool disposing) { if (disposing) _s.Dispose(); base.Dispose(disposing); }
        }
        /// <summary>ISO 厳密形式（Strict）の名前空間を通常形式に読み替える。</summary>
        private static XElement Strict(XElement x) { if (!x.Attributes().Any(a => a.IsNamespaceDeclaration && a.Value.StartsWith("http://purl.oclc.org/ooxml/"))) return x; var s = x.ToString(SaveOptions.DisableFormatting); s = s.Replace("http://purl.oclc.org/ooxml/officeDocument/relationships", R.NamespaceName).Replace("http://purl.oclc.org/ooxml/wordprocessingml/main", W.NamespaceName).Replace("http://purl.oclc.org/ooxml/officeDocument/math", M.NamespaceName).Replace("http://purl.oclc.org/ooxml/drawingml/", "http://schemas.openxmlformats.org/drawingml/2006/"); return XElement.Parse(s, LoadOptions.PreserveWhitespace); }
        private static string Join(string basePart, string t) { if (t.StartsWith("/")) return t.TrimStart('/'); var l = basePart.Split('/').ToList(); l.RemoveAt(l.Count - 1); foreach (var s in t.Split('/')) if (s == "..") { if (l.Count > 0) l.RemoveAt(l.Count - 1); } else if (s != ".") l.Add(s); return string.Join("/", l); }
        private Dictionary<string, (string, string, bool)> Rels(string p) { var d = new Dictionary<string, (string, string, bool)>(); int i = p.LastIndexOf('/'); var x = Xml(p.Substring(0, i + 1) + "_rels/" + p.Substring(i + 1) + ".rels"); if (x != null) foreach (var r in x.Elements(PR + "Relationship")) { bool ext = (string)r.Attribute("TargetMode") == "External"; d[(string)r.Attribute("Id")] = (((string)r.Attribute("Type")).Replace("http://purl.oclc.org/ooxml/officeDocument/relationships/", RT), ext ? (string)r.Attribute("Target") : Join(p, (string)r.Attribute("Target")), ext); } return d; }
        private Part Open(string p) { var x = Xml(p); return x == null ? null : new Part { Path = p, X = x, Rels = Rels(p) }; }
        private static string V(XElement e, string n) => (string)e?.Element(W + n)?.Attribute(W + "val"); private static string At(XElement e, string n) => (string)e?.Attribute(W + n);
        private static bool? On(XElement e, string n) { var x = e?.Element(W + n); if (x == null) return null; return (string)x.Attribute(W + "val") is not ("0" or "false" or "off" or "none"); }
        private static double? D(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : s != null && Regex.Match(s, @"^(-?[\d.]+)(pt|cm|mm|in)$") is { Success: true } m ? double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 20 * (m.Groups[2].Value switch { "cm" => 28.3465, "mm" => 2.83465, "in" => 72, _ => 1 }) : null;
        private static double? Tw(XElement e, string n) => D(At(e, n)) / 20; private static double Emu(string s) => (D(s) ?? 0) / 12700;

        private Doc Read()
        {
            foreach (var e in Xml("[Content_Types].xml")?.Elements() ?? throw new InvalidDataException(L.T("this_is_not_a_docx_document"))) if (e.Name.LocalName == "Override") _ct[((string)e.Attribute("PartName")).TrimStart('/').ToLowerInvariant()] = (string)e.Attribute("ContentType"); else _ctExt[((string)e.Attribute("Extension")).ToLowerInvariant()] = (string)e.Attribute("ContentType");
            string main = "word/document.xml"; var root = Xml("_rels/.rels"); var rel = root?.Elements().FirstOrDefault(r => ((string)r.Attribute("Type")).EndsWith("/officeDocument")); if (rel != null) main = ((string)rel.Attribute("Target")).TrimStart('/'); var doc = Open(main); if (doc == null || doc.X.Name != W + "document") throw new InvalidDataException(L.T("the_document_body_was_not_found"));
            _d = Doc.New(); string find(string t) => doc.Rels.Values.Where(r => r.Type == RT + t && !r.Ext).Select(r => r.Target).FirstOrDefault(); XElement part(string t) => find(t) is { } p ? Xml(p) : null;
            ReadTheme(part("theme")); ReadStyles(part("styles")); ReadNums(part("numbering")); ReadSettings(part("settings")); ReadProps(root);
            // 先にヘッダーと脚注を読み、本文から参照できるようにする
            foreach (var r in doc.Rels.Where(r => r.Value.Type is RT + "header" or RT + "footer")) { var p = Open(r.Value.Target); if (p == null) continue; string id = _d.NewId("hf"); _d = _d.With(id, new Story(new Block[] { new Paragraph() })); var st = ReadStory(p, p.X.Elements()); _d = _d.With(id, st); _hfMap[r.Key] = id; }
            foreach (var t in new[] { "footnote", "endnote" }) if (find(t + "s") is { } np && Open(np) is { } pt) foreach (var n in pt.X.Elements(W + t)) { if (At(n, "type") is not (null or "normal")) continue; string id = _d.NewId(t == "footnote" ? "fn" : "en"); _d = _d.With(id, new Story(new Block[] { new Paragraph() })); _noteMap[t[0] + At(n, "id")] = id; _d = _d.With(id, ReadStory(pt, n.Elements())); }
            ReadComments(part("comments"), doc.Rels.Values.Where(r => r.Type.EndsWith("/commentsExtended")).Select(r => Xml(r.Target)).FirstOrDefault()); foreach (var r in doc.Rels.Values.Where(r => r.Type == RT + "customXml")) { var x = Xml(r.Target); if (x?.Name == B + "Sources") ReadSources(x); }
            var bg = doc.X.Element(W + "background"); if (bg != null && At(bg, "color") is { Length: 6 } bc) _d = _d.With(_d.Set with { PageColor = bc }); var body = doc.X.Element(W + "body"); var story = ReadStory(doc, body.Elements()); _d = _d.With(Doc.Main, story); _cur = doc; var ls = body.Element(W + "sectPr"); _d = _d.With(ls != null ? Sect(ls) : new SectProps()); return _d;
        }

        // ---- 書式 ----
        private static string Color(XElement e, string attr = "val", string theme = "themeColor")
        {
            if (e == null) return null; string t = At(e, theme); if (t != null && t != "none") { string k = t switch { "text1" or "dark1" => "dk1", "background1" or "light1" => "lt1", "text2" or "dark2" => "dk2", "background2" or "light2" => "lt2", "hyperlink" => "hlink", "followedHyperlink" => "folHlink", _ => t }; string pre = theme == "themeColor" ? "theme" : "themeFill"; double h(string s) => int.TryParse(s, NumberStyles.HexNumber, null, out int v) ? v / 255.0 : 1; if (At(e, pre + "Tint") is { } ti) return k + ":" + Math.Round((1 - h(ti)) * 100); if (At(e, pre + "Shade") is { } sh) return k + ":" + Math.Round((h(sh) - 1) * 100); return k; }
            string c = At(e, attr); return c == null ? null : c.Length == 6 && Regex.IsMatch(c, "^[0-9A-Fa-f]{6}$") ? c.ToUpperInvariant() : "auto";
        }
        private static string Shade(XElement p) { var s = p?.Element(W + "shd"); if (s == null) return null; string v = At(s, "val"); if (v == "solid") return Color(s, "color"); var f = Color(s, "fill", "themeFill"); if (v != null && v.StartsWith("pct") && f is "auto" or null && int.TryParse(v?.Substring(3) ?? "", out int n)) { int g = 255 - n * 255 / 100; return $"{g:X2}{g:X2}{g:X2}"; } return f; }
        private static Border Bd(XElement p, params string[] names) { foreach (var n in names) if (p?.Element(W + n) is { } b) { string v = At(b, "val"); return v is "nil" or "none" or null ? Border.None : new Border(v, (D(At(b, "sz")) ?? 4) / 8, Color(b, "color") ?? "auto", D(At(b, "space")) ?? 0); } return null; }
        private static Borders Bds(XElement b) => b == null ? null : new Borders { Top = Bd(b, "top"), Left = Bd(b, "left", "start"), Bottom = Bd(b, "bottom"), Right = Bd(b, "right", "end"), InsideH = Bd(b, "insideH", "between"), InsideV = Bd(b, "insideV") };
        private string Sid(string id) => id != null && _styleNames.TryGetValue(id, out var n) ? n : id;
        private CharFmt RPr(XElement p)
        {
            if (p == null) return CharFmt.Empty; var rf = p.Element(W + "rFonts"); static string th(string t) => t switch { null => null, "majorHAnsi" or "majorAscii" => "+majorL", "minorHAnsi" or "minorAscii" => "+minorL", "majorEastAsia" => "+majorE", "minorEastAsia" => "+minorE", _ => null }; var u = p.Element(W + "u"); var lang = p.Element(W + "lang"); string hl = V(p, "highlight"); var old = p.Element(W + "rPrChange"); var g = p.Element(W14 + "glow");
            return new CharFmt { Style = Sid(V(p, "rStyle")), Font = th(At(rf, "asciiTheme") ?? At(rf, "hAnsiTheme")) ?? At(rf, "ascii") ?? At(rf, "hAnsi"), FontEA = th(At(rf, "eastAsiaTheme")) ?? At(rf, "eastAsia"), Size = D(V(p, "sz")) / 2, Bold = On(p, "b"), Italic = On(p, "i"), Underline = u == null ? null : At(u, "val") ?? "single", UColor = u != null && At(u, "color") != null ? Color(u, "color") : null, Strike = On(p, "strike"), DStrike = On(p, "dstrike"), VAlign = V(p, "vertAlign"), Color = Color(p.Element(W + "color")), Highlight = hl == null ? null : hl == "none" ? "none" : Highlights.FirstOrDefault(h => h.Name == hl).Hex, Shade = Shade(p), Border = Bd(p, "bdr"), Caps = On(p, "caps"), SmallCaps = On(p, "smallCaps"), Hidden = On(p, "vanish"), Outline = On(p, "outline"), Shadow = On(p, "shadow"), Emboss = On(p, "emboss"), Imprint = On(p, "imprint"), NoProof = On(p, "noProof"), Emphasis = V(p, "em"), Spacing = D(V(p, "spacing")) / 20, Scale = D(V(p, "w")?.TrimEnd('%')) / 100, Raise = D(V(p, "position")) / 2, Lang = At(lang, "eastAsia") ?? At(lang, "val"), Glow = (string)g?.Element(W14 + "srgbClr")?.Attribute(W14 + "val"), OldRev = old == null ? null : RevOf(old), Old = old == null ? null : RPr(old.Element(W + "rPr")) };
        }
        private static Rev RevOf(XElement e) => new(At(e, "author") ?? L.T("unknown"), DateTime.TryParse(At(e, "date"), null, DateTimeStyles.RoundtripKind, out var d) ? d.ToLocalTime() : DateTime.Now);
        private ParaFmt PPr(XElement p)
        {
            if (p == null) return ParaFmt.Empty; var sp = p.Element(W + "spacing"); var ind = p.Element(W + "ind"); var num = p.Element(W + "numPr"); string lr = At(sp, "lineRule"); double? ln = D(At(sp, "line")); double ch(string n) => (D(At(ind, n)) ?? 0) / 100 * 10.5; double? tx(string a, string b, string chars) => At(ind, chars) is { } c && c != "0" && At(ind, a) == null && At(ind, b) == null ? ch(chars) : Tw(ind, a) ?? Tw(ind, b); string jc = V(p, "jc");
            return new ParaFmt
            {
                Style = Sid(V(p, "pStyle")),
                Align = jc switch { "start" => "left", "end" => "right", null => null, "center" or "left" or "right" or "both" or "distribute" => jc, _ => "both" },
                IndL = tx("left", "start", "leftChars"),
                IndR = tx("right", "end", "rightChars"),
                First = ind == null ? null : Tw(ind, "hanging") is { } h ? -h : Tw(ind, "firstLine") ?? (At(ind, "firstLineChars") != null ? ch("firstLineChars") : null),
                Before = sp == null ? null : On1(sp, "beforeAutospacing") ? 14 : Tw(sp, "before"),
                After = sp == null ? null : On1(sp, "afterAutospacing") ? 14 : Tw(sp, "after"),
                Line = ln == null ? null : lr is "exact" or "atLeast" ? ln / 20 : ln / 240,
                LineRule = ln == null ? null : lr ?? "auto",
                Contextual = On(p, "contextualSpacing"),
                KeepNext = On(p, "keepNext"),
                KeepLines = On(p, "keepLines"),
                PageBreakBefore = On(p, "pageBreakBefore"),
                Widow = On(p, "widowControl"),
                SnapGrid = On(p, "snapToGrid"),
                NoLineNum = On(p, "suppressLineNumbers"),
                Kinsoku = On(p, "kinsoku"),
                AutoSpace = On(p, "autoSpaceDE"),
                Shade = Shade(p),
                Borders = Bds(p.Element(W + "pBdr")),
                Tabs = p.Element(W + "tabs")?.Elements(W + "tab").Select(t => new TabStop(Tw(t, "pos") ?? 0, At(t, "val") switch { "num" or "start" => "left", "end" => "right", var k => k ?? "left" }, At(t, "leader") ?? "none")).ToArray(),
                Num = (int?)D(V(num, "numId")),
                Lvl = (int?)D(V(num, "ilvl")),
                Outline = (int?)D(V(p, "outlineLvl"))
            };
        }
        private static bool On1(XElement e, string n) => At(e, n) is "1" or "true" or "on";
        private SectProps Sect(XElement s)
        {
            var sz = s.Element(W + "pgSz"); var m = s.Element(W + "pgMar"); var c = s.Element(W + "cols"); var g = s.Element(W + "docGrid"); var ln = s.Element(W + "lnNumType"); var pn = s.Element(W + "pgNumType"); string gt = At(g, "type"); double w = Tw(sz, "w") ?? 595.3, h = Tw(sz, "h") ?? 841.9, l = Tw(m, "left") ?? 85, r = Tw(m, "right") ?? 85, t = Tw(m, "top") ?? 99, b = Tw(m, "bottom") ?? 85; bool v = V(s, "textDirection") is "tbRl" or "tbRlV" or "rl"; int chars = 0; if (gt is "linesAndChars" or "snapToChars" && D(At(g, "charSpace")) is { } cs) { double p = (_d.Styles.Resolve(null).C.Size ?? 10.5) + cs / 4096; if (p > 1) chars = (int)Math.Round((v ? h - t - b : w - l - r) / p); }
            var res = new SectProps { W = w, H = h, Landscape = w > h, Top = t, Bottom = b, Left = l, Right = r, Gutter = Tw(m, "gutter") ?? 0, HeaderDist = Tw(m, "header") ?? 42.5, FooterDist = Tw(m, "footer") ?? 49.6, Type = V(s, "type") ?? "nextPage", Cols = Math.Max(1, (int)(D(At(c, "num")) ?? 1)), ColGap = Tw(c, "space") ?? 21.25, ColLine = c != null && On1(c, "sep"), ColW = c != null && At(c, "equalWidth") is "0" or "false" && c.Elements(W + "col").Any() ? c.Elements(W + "col").Select(q => Tw(q, "w") ?? 100).ToArray() : null, Vertical = v, GridPitch = gt is "lines" or "linesAndChars" or "snapToChars" ? Tw(g, "linePitch") ?? 18 : 0, GridChars = chars, TitlePg = On(s, "titlePg") == true, PageStart = (int?)D(At(pn, "start")), PageFmt = At(pn, "fmt") ?? "decimal", PageBorders = Bds(s.Element(W + "pgBorders")), VAlign = V(s, "vAlign"), LineNum = ln == null ? 0 : (int)(D(At(ln, "countBy")) ?? 1), LineNumRestart = At(ln, "restart") ?? "newPage", FnFmt = V(s.Element(W + "footnotePr"), "numFmt") ?? "decimal", EnFmt = V(s.Element(W + "endnotePr"), "numFmt") ?? "lowerRoman", FnRestart = V(s.Element(W + "footnotePr"), "numRestart") ?? "continuous" };
            foreach (var e in s.Elements().Where(e => e.Name.LocalName is "headerReference" or "footerReference")) if (_hfMap.TryGetValue((string)e.Attribute(R + "id") ?? "", out var id)) res = Editor.SetHF(res, (e.Name.LocalName[0] == 'h' ? "Hdr" : "Ftr") + (At(e, "type") switch { "first" => "First", "even" => "Even", _ => "Def" }), id); return res;
        }

        // ---- 本文 ----
        private sealed class Fld { public StringBuilder Code = new(); public bool InResult; public List<Run> Res = new(); public CharFmt F; public bool Locked; public bool Multi; }
        private sealed class Ctx { public List<Fld> Flds = new(); public List<string> Comments = new(); public Dictionary<string, string> Marks = new(); public List<string> Pending = new(); public HashSet<string> Used = new(); public string Region; public List<string> ParaMarks = new(); public List<Run> Out; public string Link; public Rev Ins, Del; }
        private Ctx _c;
        private Story ReadStory(Part p, IEnumerable<XElement> els) { var (oc, cc) = (_cur, _c); _cur = p; _c = new Ctx(); var b = Blocks(els); _cur = oc; _c = cc; return new Story(b.ToArray()); }
        private List<Block> Blocks(IEnumerable<XElement> els)
        {
            var l = new List<Block>(); Paragraph drop = null; int dropN = 0; foreach (var e in els) switch (e.Name.LocalName)
                {
                    case "p": { var p = Para(e); var fp = e.Element(W + "pPr")?.Element(W + "framePr"); if (fp != null && At(fp, "dropCap") is "drop" or "margin" && p.Len > 0 && fp != null) { drop = p; dropN = (int)(D(At(fp, "lines")) ?? 3); break; } if (drop != null) { var f0 = drop.Runs[0].F with { Size = p.Runs.Length > 0 ? p.Runs[0].F.Size : null, Raise = null }; p = new Paragraph(Paragraph.Merge(new[] { new Run(drop.Text, f0) }.Concat(p.Runs)), p.F with { DropCap = dropN }, p.MarkF, p.Sect); drop = null; } l.Add(p); break; }
                    case "tbl": l.Add(Tbl(e)); break;
                    case "sdt": { var inner = Blocks(e.Element(W + "sdtContent")?.Elements() ?? Enumerable.Empty<XElement>()); int i = inner.FindIndex(b => b is Paragraph { F: { Region: { } } }); if (i > 0) { string rg = ((Paragraph)inner[i]).F.Region; for (int k = 0; k < i; k++) if (inner[k] is Paragraph q && q.F.Region == null) inner[k] = q.With(q.F with { Region = rg, Style = "TOCHeading" }); } l.AddRange(inner); break; }
                    case "ins": case "del": case "customXml": case "smartTag": case "moveTo": case "moveFrom": l.AddRange(Blocks(e.Elements())); break;
                    case "AlternateContent": l.AddRange(Blocks((e.Element(MC + "Choice") ?? e.Element(MC + "Fallback"))?.Elements() ?? Enumerable.Empty<XElement>())); break;
                    case "bookmarkStart": case "bookmarkEnd": case "commentRangeStart": case "commentRangeEnd": _c.Out ??= new(); Inline(e); break;
                    case "oMathPara": l.Add(new Paragraph(new[] { new Run(new MathObj { Omml = e.ToString(SaveOptions.DisableFormatting) }, null) }, new ParaFmt { Align = "center" })); break;
                }
            if (drop != null) l.Add(drop); return l;
        }
        private Paragraph Para(XElement e)
        {
            var pp = e.Element(W + "pPr"); var f = PPr(pp); var rp = pp?.Element(W + "rPr"); var mark = RPr(rp); if (rp?.Element(W + "ins") is { } mi) mark = mark with { Ins = RevOf(mi) }; if (rp?.Element(W + "del") is { } md) mark = mark with { Del = RevOf(md) }; var save = _c.Out; _c.Out = new(); string reg = _c.Region; _c.ParaMarks.Clear();
            foreach (var x in e.Elements()) if (x.Name != W + "pPr") Inline(x); reg ??= _c.Region ?? _regOnce; _regOnce = null; var runs = _c.Out; _c.Out = save;
            var fl = _c.Flds.LastOrDefault(); if (fl != null && fl.InResult) { string k = Editor.Tokens(fl.Code.ToString()).FirstOrDefault()?.ToUpperInvariant(); if (k is "TOC" or "INDEX" or "TOA" or "BIBLIOGRAPHY") { } else if (fl.Res.Count > 0) fl.Res.Add(new Run("\n", fl.F)); }
            if (_c.Pending.Count > 0) { _c.ParaMarks.AddRange(_c.Pending.Where(m => !_c.Used.Contains(m))); }
            if (reg != null) f = f with { Region = reg }; if (_c.ParaMarks.Count > 0) f = f with { Marks = string.Join(",", _c.ParaMarks.Distinct()) }; var s = pp?.Element(W + "sectPr"); if (_c.Pending.Count > 0) { foreach (var m in _c.ParaMarks) { foreach (var kv in _c.Marks.Where(q => q.Value == m).ToList()) _c.Marks.Remove(kv.Key); } _c.Pending.Clear(); }
            return new Paragraph(Paragraph.Merge(runs), f, mark, s == null ? null : Sect(s));
        }
        private string _regOnce;
        private void Add(Run r)
        {
            var f = r.F; if (_c.Link != null) f = f with { Link = _c.Link }; if (_c.Ins != null) f = f with { Ins = _c.Ins }; if (_c.Del != null) f = f with { Del = _c.Del }; if (_c.Comments.Count > 0) f = f with { Comments = string.Join(",", _c.Comments) }; if (_c.Marks.Count > 0) { var bm = _c.Marks.Values.Where(m => !_c.ParaMarks.Contains(m)).ToList(); foreach (var m in bm) _c.Used.Add(m); if (bm.Count > 0) f = f with { Bookmarks = string.Join(",", bm) }; }
            if (!ReferenceEquals(f, r.F)) r = r.With(f);
            for (int i = _c.Flds.Count - 1; i >= 0; i--) { var fl = _c.Flds[i]; if (fl.Multi) continue; if (fl.InResult) { fl.Res.Add(r); if (fl.Res.Count == 1) fl.F = r.F; } else fl.Code.Append(r.Text); return; }
            _c.Out.Add(r);
        }
        private void Inline(XElement e)
        {
            switch (e.Name.LocalName)
            {
                case "r": ReadRun(e); break;
                case "ins": case "moveTo": { var o = _c.Ins; _c.Ins = RevOf(e); foreach (var x in e.Elements()) Inline(x); _c.Ins = o; break; }
                case "del": case "moveFrom": { var o = _c.Del; _c.Del = RevOf(e); foreach (var x in e.Elements()) Inline(x); _c.Del = o; break; }
                case "hyperlink": { var o = _c.Link; string id = (string)e.Attribute(R + "id"), an = At(e, "anchor"); if (id != null && _cur.Rels.TryGetValue(id, out var r)) _c.Link = Uri.UnescapeDataString(r.Target) + (an != null ? "#" + an : ""); else if (an != null) _c.Link = "#" + an; foreach (var x in e.Elements()) Inline(x); _c.Link = o; break; }
                case "fldSimple": { var f = new Fld(); f.Code.Append(At(e, "instr")); f.InResult = true; _c.Flds.Add(f); foreach (var x in e.Elements()) Inline(x); EndFld(); break; }
                case "bookmarkStart": { string n = At(e, "name"); if (n is null or "_GoBack" || n.Contains(",")) break; _c.Marks[At(e, "id") ?? ""] = n; if (n.StartsWith("_Toc") || (n.StartsWith("_Ref") && _c.Out?.Count == 0 && CoversPara(e))) { _c.ParaMarks.Add(n); } else _c.Pending.Add(n); break; }
                case "bookmarkEnd": { string id = At(e, "id") ?? ""; if (_c.Marks.TryGetValue(id, out var n)) { if (!_c.Used.Contains(n) && !_c.ParaMarks.Contains(n)) _c.ParaMarks.Add(n); _c.Marks.Remove(id); _c.Pending.Remove(n); } break; }
                case "commentRangeStart": _c.Comments.Add(At(e, "id")); break;
                case "commentRangeEnd": _c.Comments.Remove(At(e, "id")); break;
                case "oMath": Add(new Run(new MathObj { Omml = e.ToString(SaveOptions.DisableFormatting) }, null)); break;
                case "oMathPara": foreach (var m in e.Elements(M + "oMath")) Inline(m); break;
                case "sdt": Sdt(e); break;
                case "smartTag": case "customXml": case "dir": case "bdo": case "sdtContent": foreach (var x in e.Elements()) Inline(x); break;
                case "AlternateContent": foreach (var x in (e.Element(MC + "Choice") ?? e.Element(MC + "Fallback"))?.Elements() ?? Enumerable.Empty<XElement>()) Inline(x); break;
            }
        }
        private static bool CoversPara(XElement s) { string id = At(s, "id"); bool end = false; foreach (var x in s.ElementsAfterSelf()) { if (x.Name == W + "bookmarkEnd" && At(x, "id") == id) end = true; else if (end && x.Name == W + "r") return false; } return end; }
        private void Sdt(XElement e)
        {
            var pr = e.Element(W + "sdtPr"); var ct = e.Element(W + "sdtContent"); string title = V(pr, "alias"), text = string.Concat(ct?.Descendants(W + "t").Select(t => t.Value) ?? new string[0]); bool ph = pr?.Element(W + "showingPlcHdr") != null; var rf = RPr(ct?.Descendants(W + "rPr").FirstOrDefault()); FormObj f = null;
            if (pr?.Element(W14 + "checkbox") is { } cb) f = new FormObj { Kind = "check", Value = (string)cb.Element(W14 + "checked")?.Attribute(W14 + "val") is "1" or "true" ? "1" : "0" }; else if ((pr?.Element(W + "dropDownList") ?? pr?.Element(W + "comboBox")) is { } dd) f = new FormObj { Kind = "drop", Value = ph ? "" : text, Items = dd.Elements(W + "listItem").Select(i => At(i, "displayText") ?? At(i, "value")).Where(i => i != null).ToArray() }; else if (pr?.Element(W + "date") != null) f = new FormObj { Kind = "date", Value = ph ? "" : text }; else if (pr?.Element(W + "text") != null && ct != null && !ct.Descendants(W + "drawing").Any()) f = new FormObj { Kind = "text", Value = ph ? "" : text };
            if (f != null) { Add(new Run(f with { Title = title ?? (ph ? text : null) }, rf)); return; }
            foreach (var x in ct?.Elements() ?? Enumerable.Empty<XElement>()) Inline(x);
        }
        private void ReadRun(XElement r)
        {
            var rp = r.Element(W + "rPr"); var f = RPr(rp); var ea = rp?.Element(W + "eastAsianLayout"); if (ea != null && (On1(ea, "vert") || On1(ea, "combine"))) { string t = string.Concat(r.Elements(W + "t").Select(x => x.Value)); if (t.Length > 0) { Add(new Run(new StackObj { Kind = On1(ea, "vert") ? "tcy" : At(ea, "combineBrackets") is null or "none" ? "kumi" : "warichu", Text = t }, f)); return; } }
            var sb = new StringBuilder(); void flush() { if (sb.Length > 0) { Add(new Run(sb.ToString(), f)); sb.Clear(); } }
            foreach (var e in r.Elements())
                switch (e.Name.LocalName)
                {
                    case "t": case "delText": sb.Append(e.Value.Replace("\r", "").Replace('\n', ' ').Replace(Run.ObjChar.ToString(), "")); break;
                    case "tab": case "ptab": sb.Append('\t'); break;
                    case "br": sb.Append(At(e, "type") switch { "page" => '\f', "column" => '\v', _ => '\n' }); break;
                    case "cr": sb.Append('\n'); break;
                    case "noBreakHyphen": sb.Append('‑'); break;
                    case "softHyphen": sb.Append('­'); break;
                    case "sym": { if (int.TryParse(At(e, "char"), NumberStyles.HexNumber, null, out int c)) { flush(); string fn = At(e, "font"); Add(new Run(((char)c).ToString(), f with { Font = fn, FontEA = fn })); } break; }
                    case "fldChar": { flush(); string t = At(e, "fldCharType"); if (t == "begin") _c.Flds.Add(new Fld { F = f, Locked = On1(e, "fldLock") }); else if (t == "separate") { if (_c.Flds.LastOrDefault() is { } q) { q.InResult = true; string k = Editor.Tokens(q.Code.ToString()).FirstOrDefault()?.ToUpperInvariant(); if (k is "TOC" or "INDEX" or "TOA" or "BIBLIOGRAPHY") { q.Multi = true; _c.Region = Regex.Replace(q.Code.ToString().Trim(), @"\s+", " "); } } } else if (t == "end") EndFld(); break; }
                    case "instrText": case "delInstrText": if (_c.Flds.Count > 0 && !_c.Flds[_c.Flds.Count - 1].InResult) _c.Flds[_c.Flds.Count - 1].Code.Append(e.Value); break;
                    case "footnoteReference": case "endnoteReference": { flush(); bool en = e.Name.LocalName[0] == 'e'; if (_noteMap.TryGetValue((en ? "e" : "f") + At(e, "id"), out var id)) Add(new Run(new NoteRef { Id = id, End = en }, f)); break; }
                    case "footnoteRef": case "endnoteRef": flush(); Add(new Run(new NoteNum { End = e.Name.LocalName[0] == 'e' }, f)); break;
                    case "ruby": { flush(); string bt = string.Concat(e.Element(W + "rubyBase")?.Descendants(W + "t").Select(x => x.Value) ?? new string[0]), rt = string.Concat(e.Element(W + "rt")?.Descendants(W + "t").Select(x => x.Value) ?? new string[0]); var bf = RPr(e.Element(W + "rubyBase")?.Descendants(W + "rPr").FirstOrDefault()); Add(new Run(new StackObj { Kind = "ruby", Text = bt, Over = rt }, f.Over(bf))); break; }
                    case "drawing": flush(); Draw(e, f); break;
                    case "pict": case "object": flush(); Pict(e, f); break;
                    case "AlternateContent": { flush(); var ch = e.Elements(MC + "Choice").FirstOrDefault(c => (string)c.Attribute("Requires") is "wps" or "wp14" or "w14" or "cx1" or "cx" or "wpg" or "wpc" or "wpi" or "am3d" or "aink") ?? e.Element(MC + "Fallback"); foreach (var x in ch?.Elements() ?? Enumerable.Empty<XElement>()) if (x.Name == W + "drawing") Draw(x, f, e); else if (x.Name == W + "pict") Pict(x, f); break; }
                }
            flush();
        }
        private void EndFld()
        {
            if (_c.Flds.Count == 0) return; var f = _c.Flds[_c.Flds.Count - 1]; _c.Flds.RemoveAt(_c.Flds.Count - 1); string code = Regex.Replace(f.Code.ToString().Trim(), @"\s+", " "); var t = Editor.Tokens(code); string k = t.FirstOrDefault()?.ToUpperInvariant() ?? ""; if (f.Multi) { _regOnce = _c.Region; _c.Region = null; return; }
            if (k == "") { foreach (var r in f.Res) Add(r); return; }
            if (k == "HYPERLINK") { int li = t.IndexOf("\\l"); string a = t.Count > 1 && !t[1].StartsWith("\\") ? t[1] : "", l = li >= 0 && li + 1 < t.Count ? "#" + t[li + 1] : ""; foreach (var r in f.Res) Add(r.With(r.F with { Link = a + l })); return; }
            if (k is "EQ") { var m = Regex.Match(code, @"\\o\\ac\(\s*([○□△◇])\s*,\s*(.+)\)$"); if (m.Success) { Add(new Run(new StackObj { Kind = m.Groups[1].Value switch { "○" => "circle", "□" => "square", "△" => "triangle", _ => "diamond" }, Text = m.Groups[2].Value.Trim() }, f.F)); return; } m = Regex.Match(code, @"\\o\\a[dlcr]\(\\s\\up [\d.]+\((.+?)\),\s*(.+)\)$"); if (m.Success) { Add(new Run(new StackObj { Kind = "ruby", Text = m.Groups[2].Value.Trim(), Over = m.Groups[1].Value }, f.F)); return; } }
            if (k is "INCLUDEPICTURE" or "EMBED" or "SHAPE" or "LINK" or "ADDIN" or "MACROBUTTON" or "FORMTEXT" or "FORMCHECKBOX" or "FORMDROPDOWN" || f.Res.Any(r => r.Obj is DrawObj or MathObj)) { foreach (var r in f.Res) Add(r); return; }
            string txt = string.Concat(f.Res.Select(r => r.Obj == null ? r.Text : Paragraph.ObjText(r.Obj))); Add(new Run(new FieldObj { Code = code, Result = txt, Locked = f.Locked }, (f.Res.Count > 0 ? f.Res[0].F : f.F) ?? CharFmt.Empty));
        }

        // ---- 表 ----
        private Table Tbl(XElement e)
        {
            var p = e.Element(W + "tblPr"); var mar = p?.Element(W + "tblCellMar"); var look = p?.Element(W + "tblLook"); int lv = int.TryParse(At(look, "val"), NumberStyles.HexNumber, null, out int q) ? q : 0x4A0; bool lk(string n, int bit) => At(look, n) is { } v ? v is "1" or "true" : (lv & bit) != 0; double mg(double d, params string[] ns) { foreach (var n in ns) if (mar?.Element(W + n) is { } m) return Tw(m, "w") ?? d; return d; }
            var tw = p?.Element(W + "tblW"); var ti = p?.Element(W + "tblInd");
            var f = new TableFmt { Style = Sid(V(p, "tblStyle")), Borders = Bds(p?.Element(W + "tblBorders")), Align = V(p, "jc") is "center" or "right" ? V(p, "jc") : V(p, "jc") == "end" ? "right" : null, Indent = Tw(ti, "w") ?? 0, Layout = At(p?.Element(W + "tblLayout"), "type") ?? "autofit", WidthPct = At(tw, "type") == "pct" ? (At(tw, "w")?.EndsWith("%") == true ? D(At(tw, "w").TrimEnd('%')) : D(At(tw, "w")) / 50) : null, PadL = mg(5.4, "left", "start"), PadR = mg(5.4, "right", "end"), PadT = mg(0, "top"), PadB = mg(0, "bottom"), FirstRow = lk("firstRow", 0x20), LastRow = lk("lastRow", 0x40), FirstCol = lk("firstColumn", 0x80), LastCol = lk("lastColumn", 0x100), BandH = At(look, "noHBand") is { } nh ? nh is "0" or "false" : (lv & 0x200) == 0, BandV = At(look, "noVBand") is { } nv ? nv is "0" or "false" : (lv & 0x400) == 0, Alt = V(p, "tblDescription") };
            var grid = e.Element(W + "tblGrid")?.Elements(W + "gridCol").Select(g => Tw(g, "w") ?? 0).ToList() ?? new(); var rows = new List<Row>(); var measured = new Dictionary<int, double>();
            foreach (var tr in e.Elements().SelectMany(x => x.Name == W + "sdt" ? x.Element(W + "sdtContent")?.Elements() ?? Enumerable.Empty<XElement>() : new[] { x }).Where(x => x.Name == W + "tr"))
            {
                var rp = tr.Element(W + "trPr"); var h = rp?.Element(W + "trHeight"); var cells = new List<Cell>(); int gi = (int)(D(V(rp, "gridBefore")) ?? 0); if (gi > 0) cells.Add(new Cell(null, new CellFmt { Span = gi, Borders = Borders.Box(Border.None) with { Right = null } }));
                foreach (var tc in tr.Elements().SelectMany(x => x.Name == W + "sdt" ? x.Element(W + "sdtContent")?.Elements() ?? Enumerable.Empty<XElement>() : new[] { x }).Where(x => x.Name == W + "tc")) { var cp = tc.Element(W + "tcPr"); var vm = cp?.Element(W + "vMerge"); var b = cp?.Element(W + "tcBorders"); int span = Math.Max(1, (int)(D(V(cp, "gridSpan")) ?? 1)); var w = cp?.Element(W + "tcW"); if (span == 1 && At(w, "type") is null or "dxa" && Tw(w, "w") is > 0 and double ww && !measured.ContainsKey(gi)) measured[gi] = ww; cells.Add(new Cell(Blocks(tc.Elements().Where(x => x.Name != W + "tcPr")).ToArray(), new CellFmt { Span = span, VMerge = vm == null ? 0 : At(vm, "val") == "restart" ? 1 : 2, Shade = Shade(cp), Borders = Bds(b), VAlign = V(cp, "vAlign"), Vertical = V(cp, "textDirection") is "tbRl" or "tbRlV", Diag = Bd(b, "tl2br")?.Visible == true ? "down" : Bd(b, "tr2bl")?.Visible == true ? "up" : null })); gi += span; }
                int ga = (int)(D(V(rp, "gridAfter")) ?? 0); if (ga > 0) { cells.Add(new Cell(null, new CellFmt { Span = ga, Borders = Borders.Box(Border.None) with { Left = null } })); gi += ga; } while (grid.Count < gi) grid.Add(measured.TryGetValue(grid.Count, out double mw) ? mw : 60); if (cells.Count == 0) continue;
                rows.Add(new Row(cells.ToArray(), new RowFmt { Height = Tw(h, "val"), Exact = At(h, "hRule") == "exact", Header = On(rp, "tblHeader") == true, CantSplit = On(rp, "cantSplit") == true, Ins = rp?.Element(W + "ins") is { } i1 ? RevOf(i1) : null, Del = rp?.Element(W + "del") is { } d1 ? RevOf(d1) : null }));
            }
            for (int i = 0; i < grid.Count; i++) if (grid[i] < 1) grid[i] = measured.TryGetValue(i, out double mw) ? mw : 60; if (rows.Count == 0) rows.Add(new Row(new[] { new Cell(null) })); if (grid.Count == 0) grid.Add(100); return new Table(rows.ToArray(), grid.ToArray(), f);
        }

        // ---- 図 ----
        private string AColor(XElement fill) { var c = fill?.Elements().FirstOrDefault(); if (c == null) return null; string v = (string)c.Attribute("val"); if (c.Name.LocalName == "srgbClr") return v?.ToUpperInvariant(); if (c.Name.LocalName == "sysClr") return (string)c.Attribute("lastClr"); if (c.Name.LocalName == "prstClr") return v switch { "white" => "FFFFFF", "red" => "FF0000", _ => "000000" }; if (c.Name.LocalName != "schemeClr") return "000000"; string k = v switch { "tx1" => "dk1", "bg1" => "lt1", "tx2" => "dk2", "bg2" => "lt2", _ => v }; double? m(string n) => D((string)c.Element(A + n)?.Attribute("val")) / 100000; if (m("lumOff") is { } off) return k + ":" + Math.Round(off * 100); if (m("tint") is { } ti) return k + ":" + Math.Round((1 - ti) * 100); if ((m("lumMod") ?? m("shade")) is { } lm) return k + ":" + Math.Round((lm - 1) * 100); return k; }
        private void Draw(XElement dr, CharFmt f, XElement whole = null)
        {
            var x = dr.Elements().FirstOrDefault(); if (x == null) return; var gd = x.Element(A + "graphic")?.Element(A + "graphicData"); var ext = x.Element(WP + "extent"); double w = Emu((string)ext?.Attribute("cx")), h = Emu((string)ext?.Attribute("cy")); var pr = x.Element(WP + "docPr"); string alt = (string)pr?.Attribute("descr"); Float fl = null;
            if (x.Name == WP + "anchor") { var ph = x.Element(WP + "positionH"); var pv = x.Element(WP + "positionV"); string wr = x.Element(WP + "wrapSquare") != null ? "square" : x.Element(WP + "wrapTight") != null || x.Element(WP + "wrapThrough") != null ? "tight" : x.Element(WP + "wrapTopAndBottom") != null ? "topBottom" : (string)x.Attribute("behindDoc") is "1" or "true" ? "behind" : "front"; static string rel(string s, bool v) => s switch { "page" => "page", "margin" or "topMargin" or "bottomMargin" or "leftMargin" or "rightMargin" or "insideMargin" or "outsideMargin" => "margin", _ => v ? "paragraph" : "column" }; long z = long.TryParse((string)x.Attribute("relativeHeight"), out long zz) ? zz : 0; fl = new Float { Wrap = wr, HRel = rel((string)ph?.Attribute("relativeFrom"), false), VRel = rel((string)pv?.Attribute("relativeFrom"), true), X = Emu(ph?.Element(WP + "posOffset")?.Value), Y = Emu(pv?.Element(WP + "posOffset")?.Value), HAlign = ph?.Element(WP + "align")?.Value switch { "inside" => "left", "outside" => "right", var q => q }, VAlign = pv?.Element(WP + "align")?.Value, Dist = Emu((string)x.Attribute("distL")), Z = (int)((z - 251658240) / 1024) }; }
            var pic = gd?.Element(PIC + "pic"); var sp = gd?.Element(WPS + "wsp"); var ch = gd?.Element(C + "chart"); DrawObj o = null;
            if (pic != null)
            {
                var blip = pic.Element(PIC + "blipFill")?.Element(A + "blip"); string id = (string)blip?.Attribute(R + "embed"); if (id != null && _cur.Rels.TryGetValue(id, out var r) && !r.Ext && Bytes(r.Target) is { } data) { var cr = pic.Element(PIC + "blipFill").Element(A + "srcRect"); double c(string n) => (D((string)cr?.Attribute(n)) ?? 0) / 100000; var pp = pic.Element(PIC + "spPr"); var lum = blip.Element(A + "lum"); string g = (string)pp?.Element(A + "prstGeom")?.Attribute("prst"); var (st, sw, ds) = Line(pp, null); o = new ImageObj { Data = data, Ext = Path.GetExtension(r.Target).TrimStart('.').ToLowerInvariant(), W = w, H = h, Alt = alt, Float = fl, CropL = c("l"), CropT = c("t"), CropR = c("r"), CropB = c("b"), Bright = (D((string)lum?.Attribute("bright")) ?? 0) / 100000, Contrast = (D((string)lum?.Attribute("contrast")) ?? 0) / 100000, Gray = blip.Element(A + "grayscl") != null, Opacity = (D((string)blip.Element(A + "alphaModFix")?.Attribute("amt")) ?? 100000) / 100000, Frame = g == "ellipse" ? "oval" : g == "roundRect" ? "rounded" : pp?.Element(A + "effectLst")?.Element(A + "outerShdw") != null ? "shadow" : null, Stroke = st, StrokeW = sw, Dash = ds }; o = Xf(o, pp); }
            }
            else if (sp != null)
            {
                var pp = sp.Element(WPS + "spPr"); var sty = sp.Element(WPS + "style"); var bp = sp.Element(WPS + "bodyPr"); var tx = sp.Element(WPS + "txbx")?.Element(W + "txbxContent"); string kind = (string)pp?.Element(A + "prstGeom")?.Attribute("prst") ?? "rect"; string path = null; var cg = pp?.Element(A + "custGeom"); if (cg != null) { kind = "ink"; path = CustPath(cg, w, h); }
                var ln = pp?.Element(A + "ln"); bool hd = ln?.Element(A + "headEnd") is { } he && (string)he.Attribute("type") is not (null or "none"), tl = ln?.Element(A + "tailEnd") is { } te && (string)te.Attribute("type") is not (null or "none"); if (kind is "line" or "straightConnector1") kind = hd && tl ? "leftRightArrowLine" : hd || tl ? "straightConnector1" : "line";
                var sf = pp?.Element(A + "solidFill"); string fill = pp?.Element(A + "noFill") != null ? null : sf != null ? AColor(sf) : pp?.Element(A + "gradFill") is { } gf ? AColor(gf.Descendants(A + "gs").FirstOrDefault()) : (string)sty?.Element(A + "fillRef")?.Attribute("idx") is not (null or "0") ? AColor(sty.Element(A + "fillRef")) : null; var (st, sw, ds) = Line(pp, sty); string story = null; if (tx != null) { story = _d.NewId("tb"); _d = _d.With(story, new Story(new Block[] { new Paragraph() })); _d = _d.With(story, ReadStory(_cur, tx.Elements())); if (sty?.Element(A + "fontRef") is { } fr && AColor(fr) is { } fc && fill != null && fc != "dk1") { var dc = fc; _d = _d.With(story, _d[story].MapParas(0, int.MaxValue, (p, _) => p.MapRuns(0, p.Len, r => r.F.Color == null ? r.With(r.F with { Color = dc }) : r))); } }
                double al = (D((string)sf?.Descendants(A + "alpha").FirstOrDefault()?.Attribute("val")) ?? (cg != null ? D((string)ln?.Descendants(A + "alpha").FirstOrDefault()?.Attribute("val")) : null) ?? 100000) / 100000; o = Xf(new ShapeObj { Kind = kind, Path = path, W = w, H = h, Alt = alt, Float = fl, Fill = fill, FillOpacity = al, Stroke = st, StrokeW = sw, Dash = ds, Story = story, VAlign = (string)bp?.Attribute("anchor") switch { "ctr" => "center", "b" => "bottom", _ => "top" }, Vertical = (string)bp?.Attribute("vert") is "eaVert" or "vert", Inset = bp?.Attribute("lIns") != null ? Emu((string)bp.Attribute("lIns")) : 5, Shadow = pp?.Element(A + "effectLst")?.Element(A + "outerShdw") != null }, pp);
            }
            else if (ch != null && _cur.Rels.TryGetValue((string)ch.Attribute(R + "id") ?? "", out var cr) && !cr.Ext && !HasEmbedded(cr.Target)) { var c = Chart(Xml(cr.Target)); if (c != null) o = c with { W = w, H = h, Float = fl, Alt = alt }; }
            o ??= Raw(whole ?? dr, gd, w, h, fl, alt); if (o != null) Add(new Run(o, f));
        }
        private bool HasEmbedded(string p) => Rels(p).Values.Any(r => r.Item1.EndsWith("/package") || r.Item1.EndsWith("/oleObject"));
        private static DrawObj Xf(DrawObj o, XElement pp) { var x = pp?.Element(A + "xfrm"); if (x == null) return o; double rot = (D((string)x.Attribute("rot")) ?? 0) / 60000; var e = x.Element(A + "ext"); double w = Emu((string)e?.Attribute("cx")), h = Emu((string)e?.Attribute("cy")); return o with { Rot = rot, FlipH = (string)x.Attribute("flipH") is "1" or "true", FlipV = (string)x.Attribute("flipV") is "1" or "true", W = w > 0 ? w : o.W, H = h > 0 || o is ShapeObj { Kind: "line" } ? h : o.H }; }
        private (string, double, string) Line(XElement pp, XElement sty) { var ln = pp?.Element(A + "ln"); if (ln?.Element(A + "noFill") != null) return (null, 0, null); string c = AColor(ln?.Element(A + "solidFill")) ?? ((string)sty?.Element(A + "lnRef")?.Attribute("idx") is not (null or "0") ? AColor(sty.Element(A + "lnRef")) : null); double w = ln?.Attribute("w") != null ? Emu((string)ln.Attribute("w")) : sty != null ? 1 : 0.75; return (c, c == null ? 0 : w, (string)ln?.Element(A + "prstDash")?.Attribute("val") is { } d && d != "solid" ? d : null); }
        private static string CustPath(XElement cg, double w, double h)
        {
            var sb = new StringBuilder(); foreach (var p in cg.Element(A + "pathLst")?.Elements(A + "path") ?? Enumerable.Empty<XElement>()) { double pw = D((string)p.Attribute("w")) ?? 0, ph = D((string)p.Attribute("h")) ?? 0; double sx = pw > 0 ? w / pw : 1 / 12700.0, sy = ph > 0 ? h / ph : 1 / 12700.0; string pt(XElement q) => FormattableString.Invariant($"{(D((string)q.Attribute("x")) ?? 0) * sx:0.##},{(D((string)q.Attribute("y")) ?? 0) * sy:0.##}"); foreach (var c in p.Elements()) { var ps = c.Elements(A + "pt").Select(pt).ToList(); switch (c.Name.LocalName) { case "moveTo": sb.Append(" M ").Append(ps[0]); break; case "lnTo": sb.Append(" L ").Append(ps[0]); break; case "cubicBezTo" when ps.Count >= 3: sb.Append(" C ").Append(string.Join(" ", ps)); break; case "quadBezTo" when ps.Count >= 2: sb.Append(" C ").Append(ps[0] + " " + ps[0] + " " + ps[1]); break; case "close": sb.Append(" Z"); break; } } }
            return sb.ToString().Trim();
        }
        private static ChartObj Chart(XElement x)
        {
            var pa = x?.Element(C + "chart")?.Element(C + "plotArea"); var pl = pa?.Elements().Where(e => e.Name.LocalName.EndsWith("Chart")).ToList(); if (pl == null || pl.Count != 1) return null; var p = pl[0]; string k = p.Name.LocalName switch { "barChart" => (string)p.Element(C + "barDir")?.Attribute("val") == "bar" ? "bar" : "column", "lineChart" => "line", "pieChart" => "pie", "areaChart" => "area", "scatterChart" => "scatter", "radarChart" => "radar", "doughnutChart" => "doughnut", _ => null }; if (k == null) return null; static string[] pts(XElement e) => e?.Descendants(C + "pt").OrderBy(q => (int)q.Attribute("idx")).Select(q => (string)q.Element(C + "v") ?? "").ToArray() ?? new string[0]; var ser = p.Elements(C + "ser").ToList(); if (ser.Count == 0) return null;
            return new ChartObj { Kind = k, Title = string.Concat(x.Element(C + "chart").Element(C + "title")?.Descendants(A + "t").Select(t => t.Value) ?? new string[0]), Cats = pts(ser[0].Element(C + (k == "scatter" ? "xVal" : "cat"))), Names = ser.Select(s => pts(s.Element(C + "tx")).FirstOrDefault() ?? "").ToArray(), Values = ser.Select(s => pts(s.Element(C + (k == "scatter" ? "yVal" : "val"))).Select(v => D(v) ?? 0).ToArray()).ToArray() };
        }
        /// <summary>対応しない図は元の XML と参照先の部品ごと保持する。</summary>
        private OpaqueObj Raw(XElement e, XElement gd, double w, double h, Float fl, string alt)
        {
            string uri = (string)gd?.Attribute("uri") ?? ""; string label = uri.Contains("diagram") ? "å³è¡¨" : uri.Contains("chart") ? L.T("chart") : uri.Contains("Group") ? L.T("grouped_shapes") : uri.Contains("Canvas") ? L.T("drawing_canvas") : e.Name.LocalName == "object" ? L.T("embedded_object") : L.T("picture"); var ids = e.DescendantsAndSelf().SelectMany(q => q.Attributes()).Where(a => a.Name.Namespace == R).Select(a => a.Value).Distinct(); var seen = new HashSet<string>(); var parts = ids.Where(i => _cur.Rels.ContainsKey(i)).Select(i => RawOf(i, _cur.Rels[i], seen, 0)).Where(p => p != null).ToArray(); if (w <= 0) { w = 200; h = 120; }
            return new OpaqueObj { Xml = e.ToString(SaveOptions.DisableFormatting), Label = label + L.T("shown_when_opened_in_the_app"), Parts = parts, W = w, H = h, Float = fl, Alt = alt };
        }
        private RawPart RawOf(string id, (string Type, string Target, bool Ext) r, HashSet<string> seen, int depth) { if (r.Ext) return new RawPart(id, r.Type, r.Target, true, null, null, new RawPart[0]); var b = Bytes(r.Target); if (b == null || depth > 5) return null; _ct.TryGetValue(r.Target.ToLowerInvariant(), out var ct); if (ct == null) _ctExt.TryGetValue(Path.GetExtension(r.Target).TrimStart('.').ToLowerInvariant(), out ct); return new RawPart(id, r.Type, Path.GetFileName(r.Target), false, ct, b, Rels(r.Target).Select(k => RawOf(k.Key, k.Value, seen, depth + 1)).Where(k => k != null).ToArray()); }
        private void Pict(XElement e, CharFmt f)
        {
            var sh = e.Descendants().FirstOrDefault(x => x.Name.Namespace == Ns.V && x.Name.LocalName is "shape" or "rect" or "oval" or "roundrect" or "line"); if (sh == null) return; string id = (string)sh.Attribute("id") ?? "", style = (string)sh.Attribute("style") ?? ""; double sz(string n) { var m = Regex.Match(style, $@"(?:^|;)\s*{n}:(-?[\d.]+)(pt|in|cm|mm|px)?"); return m.Success ? double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * (m.Groups[2].Value switch { "in" => 72, "cm" => 28.35, "mm" => 2.835, "px" => 0.75, _ => 1 }) : 0; }
            if (id.IndexOf("WaterMark", StringComparison.OrdinalIgnoreCase) >= 0) { var tp = sh.Element(Ns.V + "textpath"); if (tp != null) _d = _d.With(_d.Set with { Watermark = (string)tp.Attribute("string"), WatermarkDiag = style.Contains("rotation"), WatermarkColor = Regex.Match((string)sh.Attribute("fillcolor") ?? "", "^#([0-9A-Fa-f]{6})").Groups[1].Value is { Length: 6 } c ? c.ToUpperInvariant() : "C0C0C0" }); else if (sh.Element(Ns.V + "imagedata") is { } wi && _cur.Rels.TryGetValue((string)wi.Attribute(R + "id") ?? "", out var wr)) _d = _d.With(_d.Set with { WatermarkImg = Bytes(wr.Target) }); return; }
            double w = sz("width"), h = sz("height"); var im = sh.Element(Ns.V + "imagedata"); Float fl = style.Contains("position:absolute") ? new Float { Wrap = "front", X = sz("margin-left"), Y = sz("margin-top") } : null; if (e.Name.LocalName == "pict" && im != null && _cur.Rels.TryGetValue((string)im.Attribute(R + "id") ?? "", out var r) && !r.Ext && Bytes(r.Target) is { } data) { Add(new Run(new ImageObj { Data = data, Ext = Path.GetExtension(r.Target).TrimStart('.'), W = w > 0 ? w : 100, H = h > 0 ? h : 100, Float = fl }, f)); return; }
            var tb = sh.Descendants(W + "txbxContent").FirstOrDefault(); if (e.Name.LocalName == "pict" && tb != null) { string st = _d.NewId("tb"); _d = _d.With(st, new Story(new Block[] { new Paragraph() })); _d = _d.With(st, ReadStory(_cur, tb.Elements())); Add(new Run(new ShapeObj { Kind = "rect", W = w, H = h, Float = fl, Story = st, Fill = (string)sh.Attribute("filled") is "f" ? null : "FFFFFF", Stroke = (string)sh.Attribute("stroked") is "f" ? null : "000000" }, f)); return; }
            Add(new Run(Raw(e, null, w, h, fl, null), f));
        }

        // ---- スタイル・番号・設定 ----
        private void ReadTheme(XElement x)
        {
            var te = x?.Element(A + "themeElements"); if (te == null) return; var cs = te.Element(A + "clrScheme"); var fs = te.Element(A + "fontScheme"); string col(string k) { var c = cs?.Element(A + k)?.Elements().FirstOrDefault(); return ((string)c?.Attribute("lastClr") ?? (string)c?.Attribute("val") ?? "000000").ToUpperInvariant(); }
            string ft(string n, bool ea) { var f = fs?.Element(A + n); string l = (string)f?.Element(A + "latin")?.Attribute("typeface"); if (!ea) return l; string e = (string)f?.Element(A + "ea")?.Attribute("typeface"); return !string.IsNullOrEmpty(e) ? e : f?.Elements(A + "font").Where(q => (string)q.Attribute("script") == "Jpan").Select(q => (string)q.Attribute("typeface")).FirstOrDefault(); }
            var d = new Theme();
            _d = _d.With(new Theme { Name = (string)x.Attribute("name") ?? "Office", Colors = string.Join(",", Theme.Keys.Select(col).Select(c => c.Length == 6 ? c : "000000")), MajorLatin = ft("majorFont", false) ?? d.MajorLatin, MajorEA = ft("majorFont", true) ?? d.MajorEA, MinorLatin = ft("minorFont", false) ?? d.MinorLatin, MinorEA = ft("minorFont", true) ?? d.MinorEA });
        }
        private void ReadStyles(XElement x)
        {
            if (x == null) return; var dd = x.Element(W + "docDefaults"); var dc = RPr(dd?.Element(W + "rPrDefault")?.Element(W + "rPr")); var dp = PPr(dd?.Element(W + "pPrDefault")?.Element(W + "pPr")); var l = new List<Style>(); string defP = null;
            foreach (var s in x.Elements(W + "style"))
            {
                string type = At(s, "type") ?? "paragraph", id = At(s, "styleId"); if (id == null || type == "numbering") continue; Dictionary<string, Cond> cd = null; if (At(s, "default") is "1" or "true" && type == "paragraph") defP = id;
                if (type == "table") { cd = new(); Cond c(XElement e) { var tb = e.Element(W + "tblPr"); var tc = e.Element(W + "tcPr"); var b = Bds(tb?.Element(W + "tblBorders")); var b2 = Bds(tc?.Element(W + "tcBorders")); return new Cond { C = e.Element(W + "rPr") is { } r ? RPr(r) : null, P = e.Element(W + "pPr") is { } p ? PPr(p) : null, B = b == null ? b2 : b.Over(b2), Shade = Shade(tc) ?? Shade(tb) }; } var whole = c(s); if (whole.B != null || whole.C != null || whole.P != null || whole.Shade != null) cd["wholeTable"] = whole; foreach (var t in s.Elements(W + "tblStylePr")) cd[At(t, "type") switch { "firstCol" => "firstCol", "lastCol" => "lastCol", var k => k ?? "wholeTable" }] = c(t); }
                l.Add(new Style { Id = id, Name = V(s, "name") ?? id, Type = type, BasedOn = V(s, "basedOn"), Next = V(s, "next"), C = type == "table" ? CharFmt.Empty : RPr(s.Element(W + "rPr")), P = type == "table" ? ParaFmt.Empty : PPr(s.Element(W + "pPr")) with { Style = null }, Quick = s.Element(W + "qFormat") != null && s.Element(W + "semiHidden") == null, Custom = On1(s, "customStyle"), Conds = cd });
            }
            dp = new ParaFmt { Align = "left", Before = 0, After = 0, Line = 1, LineRule = "auto", Widow = true }.Over(dp); dc = new CharFmt { Font = "Times New Roman", FontEA = "ＭＳ 明朝", Size = 10 }.Over(dc);
            // この文書に無い組み込みスタイルを補い、見出しや目次をすぐ使えるようにする
            var def = StyleSheet.CreateDefault(); string Def = defP ?? l.FirstOrDefault(s => s.Type == "paragraph")?.Id ?? StyleSheet.Normal;
            var names = new HashSet<string>(l.Select(s => s.Name.ToLowerInvariant())); var ids = new HashSet<string>(l.Select(s => s.Id)); foreach (var s in def.Items.Values) if (!names.Contains(s.Name.ToLowerInvariant()) && !ids.Contains(s.Id)) l.Add(s with { BasedOn = s.BasedOn == StyleSheet.Normal ? Def : s.BasedOn, Next = s.Next == StyleSheet.Normal ? Def : s.Next });
            // 組み込みスタイルの ID が違う文書（日本語版の "1" など）は、内部で使う ID に読み替える
            foreach (var s in def.Items.Values) { var same = l.FirstOrDefault(q => string.Equals(q.Name, s.Name, StringComparison.OrdinalIgnoreCase)); if (same != null && same.Id != s.Id && l.All(q => q.Id != s.Id)) _styleNames[same.Id] = s.Id; }
            if (_styleNames.Count > 0) { string m(string i) => i != null && _styleNames.TryGetValue(i, out var n) ? n : i; l = l.Select(s => s with { Id = m(s.Id), BasedOn = m(s.BasedOn), Next = m(s.Next) }).ToList(); }
            _d = _d.With(new StyleSheet(l, dc, dp));
        }
        private void ReadNums(XElement x)
        {
            if (x == null) return; var ab = new Dictionary<string, NumLevel[]>(); var links = new Dictionary<string, string>(); foreach (var a in x.Elements(W + "abstractNum")) { var lv = new NumLevel[9]; for (int i = 0; i < 9; i++) lv[i] = new NumLevel { Fmt = "none", Text = "" }; foreach (var l in a.Elements(W + "lvl")) { int i = (int)(D(At(l, "ilvl")) ?? 0); if (i is < 0 or > 8) continue; lv[i] = Lvl(l); } ab[At(a, "abstractNumId") ?? ""] = lv; if (V(a, "styleLink") is { } sl) links[sl] = At(a, "abstractNumId"); if (V(a, "numStyleLink") is { } nl) links["@" + At(a, "abstractNumId")] = nl; }
            foreach (var k in links.Where(k => k.Key[0] == '@').ToList()) if (links.TryGetValue(k.Value, out var src)) ab[k.Key.Substring(1)] = ab[src]; var defs = new List<NumDef>(); foreach (var n in x.Elements(W + "num")) { int id = (int)(D(At(n, "numId")) ?? 0); string aid = V(n, "abstractNumId") ?? ""; if (id == 0 || !ab.TryGetValue(aid, out var lv)) continue; Dictionary<int, int> rs = null; foreach (var o in n.Elements(W + "lvlOverride")) { int il = (int)(D(At(o, "ilvl")) ?? 0); if (D(V(o, "startOverride")) is { } so) (rs ??= new())[il] = (int)so; if (o.Element(W + "lvl") is { } ol && il is >= 0 and < 9) { lv = (NumLevel[])lv.Clone(); lv[il] = Lvl(ol); } } defs.Add(new NumDef(id, lv, rs, 1 + (int)(D(aid) ?? 0))); }
            _d = _d.With(new Numbering(defs));
            NumLevel Lvl(XElement l) { var p = PPr(l.Element(W + "pPr")); var f = RPr(l.Element(W + "rPr")); string t = V(l, "lvlText") ?? "", fmt = V(l, "numFmt") ?? "decimal"; if (fmt == "bullet" && t.Length > 0) { string fn = f.Font ?? ""; string u = string.Concat(t.Select(c => Bullet(c, fn))); if (u != t) { t = u; f = f with { Font = "Segoe UI Symbol", FontEA = "Segoe UI Symbol" }; } } return new NumLevel { Fmt = fmt, Text = t, Start = (int)(D(V(l, "start")) ?? 1), IndL = p.IndL ?? 0, Hang = -(p.First ?? 0), Align = V(l, "lvlJc") switch { "right" or "end" => "right", "center" => "center", _ => "left" }, Suffix = V(l, "suff") ?? "tab", C = f, PStyle = Sid(V(l, "pStyle")) }; }
        }
        private static char Bullet(char c, string font) { int k = c >= 0xF000 && c <= 0xF0FF ? c - 0xF000 : c; if (font.StartsWith("Wingdings")) return k switch { 0x6C => '●', 0x6E => '■', 0x75 => '◆', 0xA7 => '▪', 0xB2 => '◇', 0xD8 => '➢', 0xFC => '✓', 0x71 => '❑', 0x76 => '❖', 0xE8 => '➔', _ => c >= 0xF000 ? '●' : c }; if (font == "Symbol") return k == 0xB7 ? '●' : c >= 0xF000 ? '•' : c; return c >= 0xF000 && c <= 0xF0FF ? '●' : c; }
        private void ReadSettings(XElement x)
        {
            if (x == null) return; var p = x.Element(W + "documentProtection"); string h = At(p, "hashValue") is { } hv && At(p, "algorithmName") == "SHA-512" ? At(p, "saltValue") + ":" + hv : null; bool enf = p != null && At(p, "enforcement") is "1" or "true" or "on" && p != null; string ed = At(p, "edit"); if (enf && h == null && (At(p, "hash") ?? At(p, "hashValue")) != null) h = "AA==:unsupported"; _d = _d.With(_d.Set with { EvenOdd = On(x, "evenAndOddHeaders") == true, MirrorMargins = On(x, "mirrorMargins") == true, Track = On(x, "trackRevisions") == true, Hyphenate = On(x, "autoHyphenation") == true, DefaultTab = D(V(x, "defaultTabStop")) / 20 ?? 36, Protect = enf && ed != "none" ? ed : null, ProtectHash = enf ? h : null });
        }
        private void ReadProps(XElement rels)
        {
            string find(string t) => rels?.Elements().Where(r => ((string)r.Attribute("Type")).EndsWith(t)).Select(r => ((string)r.Attribute("Target")).TrimStart('/')).FirstOrDefault(); var c = find("/core-properties") is { } p ? Xml(p) : null; var a = find("/extended-properties") is { } q ? Xml(q) : null; if (c == null) return; DateTime dt(string n) => DateTime.TryParse((string)c.Element(DCT + n), null, DateTimeStyles.RoundtripKind, out var d) ? d.ToLocalTime() : DateTime.Now; string s(XNamespace n, string k) => (string)c.Element(n + k) ?? "";
            _d = _d.With(_d.Set with { Title = s(DC, "title"), Subject = s(DC, "subject"), Author = s(DC, "creator"), Notes = s(DC, "description"), Keywords = s(CP, "keywords"), Category = s(CP, "category"), LastBy = s(CP, "lastModifiedBy"), Revision = int.TryParse(s(CP, "revision"), out int r) ? r : 1, Created = dt("created"), Modified = dt("modified"), Company = (string)a?.Element(EP + "Company") ?? "" });
        }
        private void ReadComments(XElement x, XElement ex)
        {
            if (x == null) return; var l = new List<Comment>(); var pid = new Dictionary<string, string>(); foreach (var c in x.Elements(W + "comment")) { string id = At(c, "id"); var r = RevOf(c); l.Add(new Comment(id, r.Author, r.Date, string.Join("\n", c.Elements(W + "p").Select(p => string.Concat(p.Descendants(W + "t").Select(t => t.Value)))))); if (c.Elements(W + "p").LastOrDefault()?.Attribute(W14 + "paraId") is { } a) pid[a.Value] = id; }
            if (ex != null) foreach (var e in ex.Elements(W15 + "commentEx")) { string me = (string)e.Attribute(W15 + "paraId") ?? "", pa = (string)e.Attribute(W15 + "paraIdParent"); if (!pid.TryGetValue(me, out var id)) continue; int i = l.FindIndex(c => c.Id == id); l[i] = l[i] with { Done = (string)e.Attribute(W15 + "done") is "1" or "true", Parent = pa != null && pid.TryGetValue(pa, out var pp) ? pp : null }; }
            _d = _d.With(l.ToArray());
        }
        private void ReadSources(XElement x)
        {
            static string a(XElement s) { var e = s.Element(B + "Author")?.Elements().FirstOrDefault(); if (e == null) return ""; if (e.Element(B + "Corporate") is { } c) return c.Value; return string.Join("・", e.Descendants(B + "Person").Select(p => string.Concat(new[] { "Last", "First", "Middle" }.Select(n => (string)p.Element(B + n) ?? "")))); }
            static string g(XElement s, string n) => (string)s.Element(B + n) ?? ""; _d = _d.With(x.Elements(B + "Source").Select(s => new Source { Tag = g(s, "Tag"), Type = g(s, "SourceType"), Author = a(s), Title = g(s, "Title"), Year = g(s, "Year"), City = g(s, "City"), Publisher = g(s, "Publisher"), Url = g(s, "URL") }).ToArray()); string st = (string)x.Attribute("StyleName") ?? ""; foreach (var b in Editor.BibStyles) if (st.StartsWith(b, StringComparison.OrdinalIgnoreCase)) _d = _d.With(_d.Set with { BibStyle = b });
        }
    }
}
