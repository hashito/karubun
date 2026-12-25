using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Karubun.Core;
using Block = Karubun.Core.Block;
using Paragraph = Karubun.Core.Paragraph;
using Run = Karubun.Core.Run;
using Table = Karubun.Core.Table;

namespace Karubun.IO
{
    /// <summary>拡張子ごとの読み書きの入口。</summary>
    public static class Files
    {
        public static string OpenFilter => L.T("all_supported_documents_docx_docm_dotx");
        public static string SaveFilter => L.T("document_docx_docx_template_dotx_dotx");
        public static Doc Load(string path)
        {
            Locked.Last = null;
            switch (System.IO.Path.GetExtension(path).ToLowerInvariant())
            {
                case ".docx": case ".docm": case ".dotx": case ".dotm": return DocxReader.Load(path);
                case ".doc": throw new InvalidDataException(L.T("the_old_doc_format_is_not"));
                case ".rtf": return Rtf.Load(File.ReadAllBytes(path));
                case ".html": case ".htm": return FromBlocks(Html.Parse(Decode(File.ReadAllBytes(path)), System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))), null);
                case ".md": return Markdown.Load(Decode(File.ReadAllBytes(path)));
                default: { var b = File.ReadAllBytes(path); if (b.Length > 3 && b[0] == 'P' && b[1] == 'K') return DocxReader.Load(path); if (b.Length > 5 && Encoding.ASCII.GetString(b, 0, 5) == "{\\rtf") return Rtf.Load(b); return FromText(Decode(b)); }
            }
        }
        public static Doc FromBlocks(Block[] b, Doc src) { var d = src ?? Doc.New(); return d.With(Doc.Main, new Story(b.Length == 0 ? new Block[] { new Paragraph() } : b)); }
        public static Doc FromText(string s) => FromBlocks(Frag.Text(s.TrimEnd('\n', '\r')).Blocks, null);
        /// <summary>BOM・UTF-8・Shift_JIS・EUC-JP を見分けて読む。</summary>
        public static string Decode(byte[] b)
        {
            if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) return Encoding.UTF8.GetString(b, 3, b.Length - 3); if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return Encoding.Unicode.GetString(b, 2, b.Length - 2); if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2);
            foreach (var e in new[] { new UTF8Encoding(false, true), Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback), Encoding.GetEncoding(51932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback) }) try { return e.GetString(b); } catch (DecoderFallbackException) { }
            return Encoding.UTF8.GetString(b);
        }
        public static void SaveText(Doc d, string path, string enc = "UTF-8") => File.WriteAllText(path, PlainText(d), enc == "Shift_JIS" ? Encoding.GetEncoding(932) : enc == "UTF-16" ? Encoding.Unicode : new UTF8Encoding(enc != "UTF-8N"));
        public static string PlainText(Doc d) { var lb = d.Nums.Labels(d.Body, d.Styles); var f = d.Body.Flat; var sb = new StringBuilder(); for (int i = 0; i < f.Length; i++) { if (!string.IsNullOrEmpty(lb[i])) sb.Append(lb[i]).Append(' '); sb.Append(f[i].P.PlainText.Replace("\f", "").Replace("\v", "").Replace("\n", "\r\n")); sb.Append(f[i].Cell != null && i + 1 < f.Length && f[i + 1].Cell is { } n && n.T == f[i].Cell.T && n.R == f[i].Cell.R && n.C != f[i].Cell.C ? "\t" : "\r\n"); } return sb.ToString(); }
    }

    /// <summary>HTML の読み書き（保存とクリップボードで共用）。</summary>
    public static class Html
    {
        private static string E(string s) => WebUtility.HtmlEncode(s); private static string N(double d) => d.ToString("0.##", CultureInfo.InvariantCulture);
        public static string Write(Block[] blocks, Doc d, bool full)
        {
            var sb = new StringBuilder(); if (full) sb.Append($"<!DOCTYPE html>\n<html lang=\"ja\"><head><meta charset=\"utf-8\"><title>{E(d.Set.Title)}</title><style>body{{max-width:46em;margin:2em auto;padding:0 1em;line-height:1.7;font-family:'{d.Theme.MinorEA}',serif}}table{{border-collapse:collapse}}td,th{{padding:2px 7px;vertical-align:top}}img{{max-width:100%}}</style></head><body>\n"); Body(sb, blocks, d); if (full) { var nt = Editor.Notes(d); if (nt.Count > 0) { sb.Append("<hr><ol>\n"); foreach (var n in nt) sb.Append($"<li id=\"{n.Id}\">{E(d[n.Id].Text(default, d[n.Id].End).Trim('￼', ' '))}</li>\n"); sb.Append("</ol>\n"); } sb.Append("</body></html>\n"); }
            return sb.ToString();
        }
        private static void Body(StringBuilder sb, Block[] blocks, Doc d)
        {
            var open = new Stack<string>(); void close(int n) { while (open.Count > n) sb.Append($"</{open.Pop()}>\n"); }
            foreach (var b in blocks)
            {
                if (b is Table t) { close(0); Tbl(sb, t, d); continue; }
                var p = (Paragraph)b; var (bc, bp) = d.Styles.Resolve(p.F.Style); var pf = bp.Over(p.F); int ol = d.Styles.Outline(p); string tag = ol < 6 && p.F.Style != null ? "h" + (ol + 1) : "p"; var lv = pf.Num is > 0 ? d.Nums.Level(pf.Num, pf.Lvl ?? 0) : null;
                if (lv != null && ol >= 9) { string k = lv.Fmt == "bullet" ? "ul" : "ol"; int depth = (pf.Lvl ?? 0) + 1; close(depth); if (open.Count == depth && open.Peek() != k) close(depth - 1); while (open.Count < depth) { sb.Append($"<{k}>\n"); open.Push(k); } sb.Append("<li>"); Runs(sb, p, d, bc); sb.Append("</li>\n"); continue; }
                close(0); var st = new StringBuilder(); if (pf.Align is "center" or "right") st.Append("text-align:" + pf.Align + ";"); if (pf.IndL is > 0) st.Append($"margin-left:{N(pf.IndL.Value)}pt;"); if (pf.First is > 0) st.Append($"text-indent:{N(pf.First.Value)}pt;"); if (d.Theme.Hex(pf.Shade) is { } sh) st.Append("background:#" + sh + ";"); if (pf.Borders?.Bottom?.Visible == true && p.Len == 0) { sb.Append("<hr>\n"); continue; }
                sb.Append($"<{tag}{(st.Length > 0 ? $" style=\"{st}\"" : "")}>"); if (p.Len == 0) sb.Append("&nbsp;"); else Runs(sb, p, d, bc); sb.Append($"</{tag}>\n");
            }
            close(0);
        }
        private static void Runs(StringBuilder sb, Paragraph p, Doc d, CharFmt bc)
        {
            foreach (var r in p.Runs)
            {
                if (r.F.Del != null) continue; var f = d.Styles.ResolveChar(r.F.Style).Over(r.F); string a = "", z = ""; void w(string t, string at = "") { a += $"<{t}{at}>"; z = $"</{t}>" + z; }
                if (f.Link != null) w("a", $" href=\"{E(f.Link)}\""); if (f.Bold == true) w("b"); if (f.Italic == true) w("i"); if (f.Underline is not (null or "none") && f.Link == null) w("u"); if (f.Strike == true || f.DStrike == true) w("s"); if (f.VAlign == "superscript") w("sup"); if (f.VAlign == "subscript") w("sub");
                var st = new StringBuilder(); if (d.Theme.Hex(f.Color) is { } c && f.Link == null) st.Append($"color:#{c};"); if (f.Highlight is { Length: 6 }) st.Append($"background-color:#{f.Highlight};"); if (f.Size is { } z1) st.Append($"font-size:{N(z1)}pt;"); if ((f.FontEA ?? f.Font) is { } fn) st.Append($"font-family:'{d.Theme.FontName(fn).Replace("'", "")}';"); if (f.Emphasis != null && f.Emphasis != "none") st.Append("text-emphasis:filled dot;"); if (st.Length > 0) w("span", $" style=\"{E(st.ToString())}\""); sb.Append(a);
                switch (r.Obj)
                {
                    case null: sb.Append(E(r.Text).Replace("\n", "<br>").Replace("\t", "&emsp;").Replace("\f", "").Replace("\v", "").Replace("  ", " &nbsp;")); break;
                    case ImageObj i: sb.Append($"<img alt=\"{E(i.Alt ?? "")}\" style=\"width:{N(i.W)}pt;height:{N(i.H)}pt\" src=\"data:image/{(i.Ext == "jpg" ? "jpeg" : i.Ext)};base64,{Convert.ToBase64String(i.Data)}\">"); break;
                    case StackObj { Kind: "ruby" } s: sb.Append($"<ruby>{E(s.Text)}<rt>{E(s.Over)}</rt></ruby>"); break;
                    case NoteRef n: sb.Append($"<sup><a href=\"#{n.Id}\">*</a></sup>"); break;
                    case ShapeObj { Story: { } q } when d[q] != null: sb.Append("<span style=\"border:1px solid;padding:4px\">" + E(d[q].Text(default, d[q].End)) + "</span>"); break;
                    default: sb.Append(E(Paragraph.ObjText(r.Obj))); break;
                }
                sb.Append(z);
            }
        }
        private static void Tbl(StringBuilder sb, Table t, Doc d)
        {
            var cs = d.Styles.TableConds(t.F.Style); var b = (cs != null && cs.TryGetValue("wholeTable", out var wc) ? wc.B : null)?.Over(t.F.Borders) ?? t.F.Borders; bool line = b?.Top?.Visible == true || b?.InsideH?.Visible == true || b?.Bottom?.Visible == true; sb.Append("<table>\n"); for (int r = 0; r < t.Rows.Length; r++) { sb.Append("<tr>"); for (int c = 0; c < t.Rows[r].Cells.Length; c++) { var x = t.Rows[r].Cells[c]; if (x.F.VMerge == 2) continue; int rs = 1, g = t.GridCol(r, c); if (x.F.VMerge == 1) for (int k = r + 1; k < t.Rows.Length; k++) { int q = t.CellAtGrid(k, g); if (q < 0 || t.Rows[k].Cells[q].F.VMerge != 2) break; rs++; } double w = t.Grid.Skip(g).Take(x.F.Span).Sum(); string st = (line ? "border:1px solid #000;" : "") + $"width:{N(w)}pt;" + (d.Theme.Hex(x.F.Shade) is { } sh ? $"background:#{sh};" : "") + (x.F.VAlign == "center" ? "vertical-align:middle;" : ""); string tg = t.Rows[r].F.Header ? "th" : "td"; sb.Append($"<{tg}{(x.F.Span > 1 ? $" colspan=\"{x.F.Span}\"" : "")}{(rs > 1 ? $" rowspan=\"{rs}\"" : "")} style=\"{st}\">"); Body(sb, x.Blocks, d); sb.Append($"</{tg}>"); } sb.Append("</tr>\n"); }
            sb.Append("</table>\n");
        }
        /// <summary>クリップボードの CF_HTML 形式にする。</summary>
        public static string Clip(Block[] b, Doc d) { string body = Write(b, d, false), pre = "<html><body>\r\n<!--StartFragment-->", post = "<!--EndFragment-->\r\n</body></html>"; const string h = "Version:0.9\r\nStartHTML:{0:00000000}\r\nEndHTML:{1:00000000}\r\nStartFragment:{2:00000000}\r\nEndFragment:{3:00000000}\r\n"; int hl = string.Format(h, 0, 0, 0, 0).Length, a = hl + pre.Length, z = a + Encoding.UTF8.GetByteCount(body); return string.Format(h, hl, z + post.Length, a, z) + pre + body + post; }

        // ---- 読み込み ----
        private sealed class St { public CharFmt C = CharFmt.Empty; public ParaFmt P = ParaFmt.Empty; public int List; public bool Ordered, Pre; public string Tag; }
        private static readonly HashSet<string> Void = new() { "br", "img", "hr", "meta", "link", "input", "col", "wbr", "source", "area", "base" }, BlockTags = new() { "p", "div", "h1", "h2", "h3", "h4", "h5", "h6", "li", "ul", "ol", "blockquote", "pre", "section", "article", "header", "footer", "main", "nav", "aside", "figure", "figcaption", "dl", "dt", "dd", "address", "form", "body", "html" };
        private sealed class Node { public string Tag, Text; public Dictionary<string, string> A = new(); public List<Node> K = new(); public Node Up; public string this[string k] => A.TryGetValue(k, out var v) ? v : null; }
        private static Node Tree(string s)
        {
            var root = new Node { Tag = "#" }; var cur = root; int i = 0, n = s.Length; while (i < n)
            {
                int lt = s.IndexOf('<', i); if (lt < 0) lt = n; if (lt > i) cur.K.Add(new Node { Text = WebUtility.HtmlDecode(s.Substring(i, lt - i)), Up = cur }); if (lt >= n) break; if (string.CompareOrdinal(s, lt, "<!--", 0, 4) == 0) { int e = s.IndexOf("-->", lt + 4, StringComparison.Ordinal); i = e < 0 ? n : e + 3; continue; }
                int gt = lt + 1; char q = '\0'; while (gt < n && (s[gt] != '>' || q != '\0')) { if (q != '\0') { if (s[gt] == q) q = '\0'; } else if (s[gt] is '"' or '\'' && s[gt - 1] is '=' or ' ') q = s[gt]; gt++; }
                string t = s.Substring(lt + 1, Math.Max(0, gt - lt - 1)); i = gt + 1; if (t.Length == 0 || t[0] is '!' or '?') continue;
                if (t[0] == '/') { string nm = t.Substring(1).Trim().ToLowerInvariant(); var x = cur; while (x != root && x.Tag != nm) x = x.Up; if (x != root) cur = x.Up; continue; }
                var m = Regex.Match(t, @"^([A-Za-z][\w:-]*)"); if (!m.Success) continue; string tag = m.Value.ToLowerInvariant(); var node = new Node { Tag = tag, Up = cur }; foreach (Match a in Regex.Matches(t.Substring(m.Length), @"([\w:-]+)\s*(?:=\s*(?:""([^""]*)""|'([^']*)'|([^\s""'>]+)))?")) node.A[a.Groups[1].Value.ToLowerInvariant()] = WebUtility.HtmlDecode(a.Groups[2].Success ? a.Groups[2].Value : a.Groups[3].Success ? a.Groups[3].Value : a.Groups[4].Value);
                if (tag is "script" or "style" or "title" or "head" && tag != "head") { int e = s.IndexOf("</" + tag, i, StringComparison.OrdinalIgnoreCase); i = e < 0 ? n : s.IndexOf('>', e) is var z && z >= 0 ? z + 1 : n; continue; }
                // 閉じタグの省略を補う
                if (tag == "p" || BlockTags.Contains(tag)) while (cur.Tag == "p") cur = cur.Up; if (tag == "li") { var x = cur; while (x != root && x.Tag is not ("li" or "ul" or "ol")) x = x.Up; if (x.Tag == "li") cur = x.Up; }
                if (tag is "td" or "th") { var x = cur; while (x != root && x.Tag is not ("td" or "th" or "tr" or "table")) x = x.Up; if (x.Tag is "td" or "th") cur = x.Up; }
                if (tag == "tr") { var x = cur; while (x != root && x.Tag is not ("tr" or "table" or "tbody" or "thead")) x = x.Up; if (x.Tag == "tr") cur = x.Up; }
                node.Up = cur; cur.K.Add(node); if (!Void.Contains(tag) && !t.EndsWith("/")) cur = node;
            }
            return root;
        }
        private sealed class Ctx { public List<Block> Out = new(); public List<Run> Cur = new(); public string Dir; public bool Space; public void End(St s, bool force = false) { while (Cur.Count > 0 && Cur[Cur.Count - 1].Obj == null && Cur[Cur.Count - 1].Text == " ") Cur.RemoveAt(Cur.Count - 1); if (Cur.Count > 0 || force) Out.Add(new Paragraph(Paragraph.Merge(Cur), s.P)); Cur = new(); Space = false; } }
        public static Block[] Parse(string html, string dir = null) { int a = html.IndexOf("<!--StartFragment", StringComparison.Ordinal), b = html.IndexOf("<!--EndFragment", StringComparison.Ordinal); if (a >= 0 && b > a) { a = html.IndexOf('>', a) + 1; html = html.Substring(a, b - a); } var c = new Ctx { Dir = dir }; var s = new St(); Walk(Tree(html), s, c); c.End(s); return c.Out.ToArray(); }
        private static readonly Dictionary<string, string> Named = new(StringComparer.OrdinalIgnoreCase) { ["black"] = "000000", ["white"] = "FFFFFF", ["red"] = "FF0000", ["green"] = "008000", ["blue"] = "0000FF", ["yellow"] = "FFFF00", ["gray"] = "808080", ["grey"] = "808080", ["orange"] = "FFA500", ["purple"] = "800080", ["navy"] = "000080", ["maroon"] = "800000", ["silver"] = "C0C0C0", ["aqua"] = "00FFFF", ["lime"] = "00FF00", ["teal"] = "008080" };
        private static string Col(string v) { v = v.Trim(); if (Named.TryGetValue(v, out var n)) return n; var m = Regex.Match(v, @"^#([0-9a-fA-F]{6})"); if (m.Success) return m.Groups[1].Value.ToUpperInvariant(); m = Regex.Match(v, @"^#([0-9a-fA-F])([0-9a-fA-F])([0-9a-fA-F])$"); if (m.Success) return string.Concat(new[] { 1, 2, 3 }.Select(i => m.Groups[i].Value + m.Groups[i].Value)).ToUpperInvariant(); m = Regex.Match(v, @"^rgba?\(\s*(\d+)\D+(\d+)\D+(\d+)(?:\D+([\d.]+))?"); return m.Success && !(m.Groups[4].Success && m.Groups[4].Value is "0" or "0.0") ? string.Concat(new[] { 1, 2, 3 }.Select(i => Math.Min(255, int.Parse(m.Groups[i].Value)).ToString("X2"))) : null; }
        private static double? Len(string v, double em = 10.5) { var m = Regex.Match(v.Trim(), @"^(-?[\d.]+)(px|pt|em|rem|cm|mm|in)?"); if (!m.Success || !double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double x)) return null; return x * (m.Groups[2].Value switch { "pt" => 1, "em" => em, "rem" => 12, "cm" => 28.35, "mm" => 2.835, "in" => 72, _ => 0.75 }); }
        private static Dictionary<string, string> Css(Node n) { var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); foreach (var p in (n["style"] ?? "").Split(';')) { int i = p.IndexOf(':'); if (i > 0) d[p.Substring(0, i).Trim()] = p.Substring(i + 1).Trim(); } return d; }
        private static void Walk(Node n, St s, Ctx c)
        {
            foreach (var k in n.K)
            {
                if (k.Text != null) { string t = k.Text; if (s.Pre) { c.Cur.Add(new Run(t.Replace("\r", ""), s.C)); continue; } t = Regex.Replace(t, @"[ \t\r\n]+", " "); if (c.Cur.Count == 0 || c.Cur[c.Cur.Count - 1].Text.EndsWith(" ") || c.Cur[c.Cur.Count - 1].Text.EndsWith("\n")) t = t.TrimStart(' '); t = t.Replace(' ', ' '); if (t.Length > 0) c.Cur.Add(new Run(t, s.C)); continue; }
                string g = k.Tag; var cf = s.C; var pf = s.P; var css = Css(k); if (css.TryGetValue("display", out var dsp) && dsp == "none") continue; if (g == "head") continue; bool block = BlockTags.Contains(g);
                switch (g)
                {
                    case "b": case "strong": cf = cf with { Bold = true }; break;
                    case "i": case "em": case "cite": cf = cf with { Italic = true }; break;
                    case "u": case "ins": cf = cf with { Underline = "single" }; break;
                    case "s": case "strike": case "del": cf = cf with { Strike = true }; break;
                    case "sup": cf = cf with { VAlign = "superscript" }; break;
                    case "sub": cf = cf with { VAlign = "subscript" }; break;
                    case "mark": cf = cf with { Highlight = "FFFF00" }; break;
                    case "code": case "kbd": case "tt": cf = cf with { Font = "Consolas", FontEA = "MS Gothic" }; break;
                    case "a": if (k["href"] is { Length: > 0 } hr && !hr.StartsWith("javascript", StringComparison.OrdinalIgnoreCase)) cf = cf with { Link = hr, Style = "Hyperlink" }; break;
                    case "font": if (k["color"] is { } fc) cf = cf with { Color = Col(fc) ?? cf.Color }; if (k["face"] is { } ff) cf = cf with { Font = ff.Split(',')[0].Trim(), FontEA = ff.Split(',')[0].Trim() }; break;
                    case "h1": case "h2": case "h3": case "h4": case "h5": case "h6": pf = new ParaFmt { Style = "Heading" + g[1] }; cf = CharFmt.Empty; break;
                    case "blockquote": pf = pf with { IndL = (pf.IndL ?? 0) + 21 }; break;
                    case "center": pf = pf with { Align = "center" }; block = true; break;
                    case "br": if (c.Cur.Count > 0 && c.Cur[c.Cur.Count - 1].Text == " ") c.Cur.RemoveAt(c.Cur.Count - 1); c.Cur.Add(new Run("\n", cf)); continue;
                    case "hr": c.End(s); c.Out.Add(new Paragraph(Paragraph.NoRuns, new ParaFmt { Borders = new Borders { Bottom = new Border("single", 0.75, "A0A0A0") } })); continue;
                    case "ruby": { string bt = string.Concat(k.K.Where(x => x.Text != null || x.Tag == "rb").Select(x => x.Text ?? Txt(x))).Trim(), rt = string.Concat(k.K.Where(x => x.Tag == "rt").Select(Txt)); c.Cur.Add(rt == "" ? new Run(bt, cf) : new Run(new StackObj { Kind = "ruby", Text = bt, Over = rt.Trim() }, cf)); continue; }
                    case "img": { if (Img(k["src"], c.Dir, out var data, out var ext, out double w, out double h)) { double? cw = css.TryGetValue("width", out var q) && !q.Contains("%") ? Len(q) : Len(k["width"] ?? ""), chh = css.TryGetValue("height", out q) && !q.Contains("%") ? Len(q) : Len(k["height"] ?? ""); if (cw > 0 && !(chh > 0)) chh = h * cw / w; if (chh > 0 && !(cw > 0)) cw = w * chh / h; w = cw > 0 ? cw.Value : w; h = chh > 0 ? chh.Value : h; if (w > 425) { h *= 425 / w; w = 425; } c.Cur.Add(new Run(new ImageObj { Data = data, Ext = ext, W = w, H = h, Alt = k["alt"] }, cf)); } else if (!string.IsNullOrEmpty(k["alt"])) c.Cur.Add(new Run("[" + k["alt"] + "]", cf)); continue; }
                    case "table": c.End(s); if (Tbl(k, s, c.Dir) is { } t) c.Out.Add(t); continue;
                    case "input": case "select": case "textarea": case "button": case "svg": case "video": case "audio": case "iframe": continue;
                }
                foreach (var p in css) switch (p.Key.ToLowerInvariant())
                    {
                        case "color": if (Col(p.Value) is { } co) cf = cf with { Color = co == "000000" ? cf.Color == null ? null : "000000" : co }; break;
                        case "background": case "background-color": if (Col(p.Value) is { } bg && bg != "FFFFFF") { if (block) pf = pf with { Shade = bg }; else cf = cf with { Highlight = bg }; } break;
                        case "font-size": if (Len(p.Value, cf.Size ?? 10.5) is { } fz and > 1) cf = cf with { Size = Math.Round(fz * 2) / 2 }; break;
                        case "font-family": { string f = p.Value.Split(',')[0].Trim(' ', '"', '\''); if (f.Length > 0 && !f.StartsWith("var(") && f is not ("serif" or "sans-serif" or "monospace" or "inherit" or "system-ui" or "-apple-system")) cf = cf with { Font = f, FontEA = f }; break; }
                        case "font-weight": cf = cf with { Bold = p.Value is "bold" or "bolder" || (int.TryParse(p.Value, out int wt) && wt >= 600) ? true : g is "b" or "strong" && p.Value is "normal" or "400" ? null : cf.Bold }; break;
                        case "font-style": if (p.Value is "italic" or "oblique") cf = cf with { Italic = true }; break;
                        case "text-decoration": case "text-decoration-line": if (p.Value.Contains("underline")) cf = cf with { Underline = "single" }; if (p.Value.Contains("line-through")) cf = cf with { Strike = true }; break;
                        case "vertical-align": if (p.Value == "super") cf = cf with { VAlign = "superscript" }; else if (p.Value == "sub") cf = cf with { VAlign = "subscript" }; break;
                        case "text-align": if (block) pf = pf with { Align = p.Value switch { "center" => "center", "right" or "end" => "right", "justify" => "both", _ => null } }; break;
                        case "margin-left": if (block && Len(p.Value) is { } ml && ml > 0 && g != "li") pf = pf with { IndL = ml }; break;
                        case "text-indent": if (block && Len(p.Value) is { } ti && Math.Abs(ti) < 200) pf = pf with { First = ti }; break;
                    }
                if (block && k["align"] is "center" or "right") pf = pf with { Align = k["align"] }; var ns = new St { C = cf, P = pf, List = s.List, Ordered = s.Ordered, Pre = s.Pre || g == "pre", Tag = g };
                if (g is "ul" or "ol") { c.End(s); ns.List++; ns.Ordered = g == "ol"; Walk(k, ns, c); c.End(ns); continue; }
                if (g == "li") { c.End(s); ns.P = ns.P with { Num = ns.Ordered ? -2 : -1, Lvl = Math.Max(0, ns.List - 1), Style = "ListParagraph" }; }
                if (block) c.End(s); Walk(k, ns, c); if (block) c.End(ns, g == "p" && k.K.All(x => x.Text != null && x.Text.Contains(' ')) && k.K.Count > 0);
            }
        }
        private static string Txt(Node n) => n.Text ?? string.Concat(n.K.Select(Txt));
        private static bool Img(string src, string dir, out byte[] data, out string ext, out double w, out double h)
        {
            data = null; ext = "png"; w = h = 0; if (string.IsNullOrEmpty(src)) return false; try { var m = Regex.Match(src, @"^data:image/([\w+]+);base64,(.+)$", RegexOptions.Singleline); if (m.Success) { data = Convert.FromBase64String(m.Groups[2].Value.Trim()); ext = m.Groups[1].Value == "jpeg" ? "jpg" : m.Groups[1].Value; } else if (dir != null && !src.Contains("://") && !src.StartsWith("//")) { string root = System.IO.Path.GetFullPath(dir).TrimEnd('\\') + "\\", f = System.IO.Path.GetFullPath(System.IO.Path.Combine(dir, Uri.UnescapeDataString(src))); if (!f.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(f)) return false; data = File.ReadAllBytes(f); ext = System.IO.Path.GetExtension(f).TrimStart('.').ToLowerInvariant(); } else return false; var b = Layout.Renderer.Image(data); if (b == null) return false; w = b.PixelWidth * 0.75; h = b.PixelHeight * 0.75; return true; }
            catch (Exception e) when (e is FormatException or IOException or ArgumentException or NotSupportedException or UnauthorizedAccessException) { return false; }
        }
        private static Table Tbl(Node n, St s, string dir)
        {
            var trs = new List<Node>(); void find(Node x) { foreach (var k in x.K) if (k.Tag == "tr") trs.Add(k); else if (k.Tag is "thead" or "tbody" or "tfoot") find(k); }
            find(n); if (trs.Count == 0) return null; var occ = new Dictionary<(int, int), (int Span, bool First)>(); var rows = new List<List<Cell>>(); int cols = 0; bool bd = n["border"] is { } b0 && b0 != "0"; var widths = new Dictionary<int, double>();
            for (int r = 0; r < trs.Count; r++) { var cells = new List<Cell>(); int g = 0; void fill() { while (occ.TryGetValue((r, g), out var o)) { cells.Add(new Cell(null, new CellFmt { Span = o.Span, VMerge = 2 })); g += o.Span; } } foreach (var td in trs[r].K.Where(k => k.Tag is "td" or "th")) { fill(); int cs = int.TryParse(td["colspan"], out int q) ? Math.Max(1, Math.Min(60, q)) : 1, rs = int.TryParse(td["rowspan"], out q) ? Math.Max(1, Math.Min(500, q)) : 1; var css = Css(td); bd |= css.Any(p => p.Key.StartsWith("border") && p.Value.Contains("solid")); var c = new Ctx { Dir = dir }; var st = new St { C = td.Tag == "th" ? new CharFmt { Bold = true } : CharFmt.Empty, P = new ParaFmt { Align = (css.TryGetValue("text-align", out var ta) ? ta : td["align"]) is "center" or "right" ? (ta ?? td["align"]) : null } }; Walk(td, st, c); c.End(st); string bg = css.TryGetValue("background", out var x) || css.TryGetValue("background-color", out x) ? Col(x) : td["bgcolor"] is { } bgc ? Col(bgc) : null; if (cs == 1 && (css.TryGetValue("width", out x) ? x : td["width"]) is { } ww && !ww.Contains("%") && Len(ww) is > 5 and double wv) widths[g] = wv; cells.Add(new Cell(c.Out.ToArray(), new CellFmt { Span = cs, VMerge = rs > 1 ? 1 : 0, Shade = bg == "FFFFFF" ? null : bg })); for (int k = 1; k < rs; k++) occ[(r + k, g)] = (cs, true); g += cs; } fill(); if (cells.Count == 0) cells.Add(new Cell(null)); cols = Math.Max(cols, g); rows.Add(cells); }
            cols = Math.Max(1, cols); double def = Math.Max(30, (425 - widths.Values.Sum()) / Math.Max(1, cols - widths.Count)); var grid = Enumerable.Range(0, cols).Select(i => widths.TryGetValue(i, out double w) ? w : def).ToArray(); double sum = grid.Sum(); if (sum > 425) grid = grid.Select(w => w * 425 / sum).ToArray(); foreach (var r in rows) { int g = r.Sum(c => c.F.Span); if (g < cols) r.Add(new Cell(null, new CellFmt { Span = cols - g })); }
            return new Table(rows.Select(r => new Row(r.ToArray())).ToArray(), grid, new TableFmt { Style = "TableGrid", Borders = bd ? null : Borders.All(new Border("single", 0.5, "BFBFBF")) });
        }
        /// <summary>仮の番号（-1 箇条書き / -2 番号）を文書の番号定義に割り当てる。</summary>
        public static (Doc D, Block[] B) Lists(Doc d, Block[] b) { int bu = 0, nu = 0; bool prev = false; b = new Story(b).MapParas(0, int.MaxValue, (p, _) => { if (p.F.Num is not (-1 or -2)) { if (p.Len > 0) prev = false; return p; } bool o = p.F.Num == -2; if (o && (nu == 0 || !prev)) d = d.With(d.Nums.Add(Numbering.Numbers("decimal", "%1."), out nu)); if (!o && bu == 0) d = d.With(d.Nums.Add(Numbering.Bullets("●", "○", "■"), out bu)); prev = true; return p.With(p.F with { Num = o ? nu : bu }); }).Blocks; return (d, b); }
    }

    /// <summary>RTF は WPF 標準の変換器を通して読み書きする（Word からの貼り付けにも使う）。</summary>
    public static class Rtf
    {
        public static Doc Load(byte[] b) { var fd = new FlowDocument(); using var ms = new MemoryStream(b); new TextRange(fd.ContentStart, fd.ContentEnd).Load(ms, DataFormats.Rtf); var (d, bl) = Html.Lists(Doc.New(), FromFlow(fd.Blocks, 0, false).ToArray()); return Files.FromBlocks(bl, d); }
        public static byte[] Save(Block[] b, Doc d) { var fd = ToFlow(b, d); using var ms = new MemoryStream(); new TextRange(fd.ContentStart, fd.ContentEnd).Save(ms, DataFormats.Rtf); return ms.ToArray(); }
        private static string Hex(Brush b) => b is SolidColorBrush { Color: { A: > 0 } c } ? $"{c.R:X2}{c.G:X2}{c.B:X2}" : null;
        private static IEnumerable<Block> FromFlow(BlockCollection bs, int lv, bool ord)
        {
            foreach (var b in bs) switch (b)
                {
                    case System.Windows.Documents.Paragraph p: { var l = new List<Run>(); Inl(p.Inlines, l, CharFmt.Empty, null); double ind = Math.Max(0, p.Margin.Left) * 0.75, fi = double.IsNaN(p.TextIndent) ? 0 : p.TextIndent * 0.75; yield return new Paragraph(Paragraph.Merge(l), new ParaFmt { Align = p.TextAlignment switch { TextAlignment.Center => "center", TextAlignment.Right => "right", TextAlignment.Justify => "both", _ => null }, IndL = lv == 0 && ind > 0.5 ? Math.Round(ind, 1) : null, First = lv == 0 && Math.Abs(fi) > 0.5 ? Math.Round(fi, 1) : null, Shade = Hex(p.Background), Num = lv > 0 ? ord ? -2 : -1 : null, Lvl = lv > 0 ? lv - 1 : null, Style = lv > 0 ? "ListParagraph" : null }); break; }
                    case System.Windows.Documents.List li: foreach (var i in li.ListItems) foreach (var q in FromFlow(i.Blocks, lv + 1, li.MarkerStyle is TextMarkerStyle.Decimal or TextMarkerStyle.LowerLatin or TextMarkerStyle.UpperLatin or TextMarkerStyle.LowerRoman or TextMarkerStyle.UpperRoman)) yield return q; break;
                    case Section s: foreach (var q in FromFlow(s.Blocks, lv, ord)) yield return q; break;
                    case System.Windows.Documents.Table t:
                        {
                            var rows = new List<Row>(); int cols = 1; bool line = false; var span = new Dictionary<(int, int), int>(); int r = 0; foreach (var tr in t.RowGroups.SelectMany(g => g.Rows)) { var cs = new List<Cell>(); int g = 0; void fill() { while (span.TryGetValue((r, g), out int w)) { cs.Add(new Cell(null, new CellFmt { Span = w, VMerge = 2 })); g += w; } } foreach (var c in tr.Cells) { fill(); line |= c.BorderThickness != default; for (int k = 1; k < c.RowSpan; k++) span[(r + k, g)] = c.ColumnSpan; cs.Add(new Cell(FromFlow(c.Blocks, 0, false).ToArray(), new CellFmt { Span = c.ColumnSpan, VMerge = c.RowSpan > 1 ? 1 : 0, Shade = Hex(c.Background) })); g += c.ColumnSpan; } fill(); cols = Math.Max(cols, g); if (cs.Count > 0) rows.Add(new Row(cs.ToArray())); r++; }
                            if (rows.Count == 0) break;
                            for (int i = 0; i < rows.Count; i++) { int g = rows[i].Cells.Sum(c => c.F.Span); if (g < cols) rows[i] = rows[i].With(rows[i].Cells.Append(new Cell(null, new CellFmt { Span = cols - g })).ToArray()); }
                            var grid = Enumerable.Range(0, cols).Select(i => i < t.Columns.Count && t.Columns[i].Width.IsAbsolute && t.Columns[i].Width.Value > 4 ? t.Columns[i].Width.Value * 0.75 : 425.0 / cols).ToArray(); yield return new Table(rows.ToArray(), grid, new TableFmt { Style = "TableGrid", Borders = line ? null : Borders.All(Border.None) }); break;
                        }
                }
        }
        private static void Inl(InlineCollection il, List<Run> l, CharFmt f, string link)
        {
            foreach (var i in il)
            {
                var g = f; object v(DependencyProperty p) => i.ReadLocalValue(p) is var x && x != DependencyProperty.UnsetValue ? i.GetValue(p) : null; if (v(TextElement.FontFamilyProperty) is FontFamily ff) g = g with { Font = ff.Source, FontEA = ff.Source }; if (v(TextElement.FontSizeProperty) is double z) g = g with { Size = Math.Round(z * 0.75 * 2) / 2 }; if (v(TextElement.FontWeightProperty) is FontWeight w) g = g with { Bold = w >= FontWeights.SemiBold ? true : null }; if (v(TextElement.FontStyleProperty) is FontStyle fs) g = g with { Italic = fs != FontStyles.Normal ? true : null }; if (v(TextElement.ForegroundProperty) is Brush fb && Hex(fb) is { } c && c != "000000") g = g with { Color = c }; if (v(TextElement.BackgroundProperty) is Brush bb && Hex(bb) is { } bc && bc != "FFFFFF") g = g with { Highlight = bc }; if (i.TextDecorations != null) foreach (var d in i.TextDecorations) g = d.Location == TextDecorationLocation.Underline ? g with { Underline = "single" } : d.Location == TextDecorationLocation.Strikethrough ? g with { Strike = true } : g; if (i.BaselineAlignment == BaselineAlignment.Superscript || Typography.GetVariants(i) == FontVariants.Superscript) g = g with { VAlign = "superscript" }; else if (i.BaselineAlignment == BaselineAlignment.Subscript || Typography.GetVariants(i) == FontVariants.Subscript) g = g with { VAlign = "subscript" };
                switch (i) { case Hyperlink h: Inl(h.Inlines, l, g with { Link = h.NavigateUri?.ToString(), Style = h.NavigateUri != null ? "Hyperlink" : g.Style, Color = null, Underline = null }, null); break; case Span s: Inl(s.Inlines, l, g, link); break; case System.Windows.Documents.Run r: if (r.Text.Length > 0) l.Add(new Run(r.Text.Replace("\r", "").Replace(Run.ObjChar.ToString(), ""), g)); break; case LineBreak: l.Add(new Run("\n", g)); break; case InlineUIContainer { Child: System.Windows.Controls.Image { Source: BitmapSource bs } im }: { var en = new PngBitmapEncoder(); en.Frames.Add(BitmapFrame.Create(bs)); using var ms = new MemoryStream(); en.Save(ms); double iw = (double.IsNaN(im.Width) ? bs.PixelWidth : im.Width) * 0.75, ih = (double.IsNaN(im.Height) ? bs.PixelHeight : im.Height) * 0.75; l.Add(new Run(new ImageObj { Data = ms.ToArray(), W = iw, H = ih }, null)); break; } }
            }
        }
        private static Brush Br(Doc d, string c) => d.Theme.Hex(c) is { } h ? Layout.Paint.Brush(h) : null;
        private static FlowDocument ToFlow(Block[] b, Doc d) { var fd = new FlowDocument { FontFamily = new FontFamily(d.Theme.MinorEA), FontSize = (d.Styles.DefC.Size ?? 10.5) / 0.75 }; var lb = new Story(b); var labels = d.Nums.Labels(lb, d.Styles); int n = 0; Put(fd.Blocks, b, d, labels, ref n); return fd; }
        private static void Put(BlockCollection o, Block[] bs, Doc d, string[] lb, ref int n)
        {
            foreach (var b in bs)
            {
                if (b is Table t) { var ft = new System.Windows.Documents.Table { CellSpacing = 0 }; foreach (var g in t.Grid) ft.Columns.Add(new TableColumn { Width = new GridLength(g / 0.75) }); var rg = new TableRowGroup(); ft.RowGroups.Add(rg); for (int r = 0; r < t.Rows.Length; r++) { var tr = new TableRow(); rg.Rows.Add(tr); for (int c = 0; c < t.Rows[r].Cells.Length; c++) { var x = t.Rows[r].Cells[c]; if (x.F.VMerge == 2) { n += Story.CountParas(x.Blocks); continue; } int rs = 1, g = t.GridCol(r, c); if (x.F.VMerge == 1) for (int k = r + 1; k < t.Rows.Length; k++) { int q = t.CellAtGrid(k, g); if (q < 0 || t.Rows[k].Cells[q].F.VMerge != 2) break; rs++; } var tc = new TableCell { ColumnSpan = x.F.Span, RowSpan = rs, BorderBrush = Brushes.Black, BorderThickness = new Thickness(0.7), Padding = new Thickness(6, 0, 6, 0), Background = Br(d, x.F.Shade) }; Put(tc.Blocks, x.Blocks, d, lb, ref n); tr.Cells.Add(tc); } } o.Add(ft); continue; }
                var p = (Paragraph)b; var (bc, bp) = d.Styles.Resolve(p.F.Style); var pf = bp.Over(p.F); var fp = new System.Windows.Documents.Paragraph { Margin = new Thickness(Math.Max(0, pf.IndL ?? 0) / 0.75, (pf.Before ?? 0) / 0.75, 0, (pf.After ?? 0) / 0.75), TextIndent = (pf.First ?? 0) / 0.75, TextAlignment = pf.Align switch { "center" => TextAlignment.Center, "right" => TextAlignment.Right, "both" => TextAlignment.Justify, _ => TextAlignment.Left } }; if (Br(d, pf.Shade) is { } sh) fp.Background = sh; if (n < lb.Length && !string.IsNullOrEmpty(lb[n])) fp.Inlines.Add(new System.Windows.Documents.Run(lb[n] + "\t")); n++;
                foreach (var r in p.Runs)
                {
                    if (r.F.Del != null) continue; var f = bc.Over(d.Styles.ResolveChar(r.F.Style)).Over(r.F); Inline il; if (r.Obj is ImageObj im && Layout.Renderer.Image(im.Data) is { } bs1) il = new InlineUIContainer(new System.Windows.Controls.Image { Source = bs1, Width = im.W / 0.75, Height = im.H / 0.75 }); else { string s = r.Obj == null ? r.Text.Replace("\f", "").Replace("\v", "") : Paragraph.ObjText(r.Obj); if (s.Length == 0) continue; var sp = new Span(); var parts = s.Split('\n'); for (int i = 0; i < parts.Length; i++) { if (i > 0) sp.Inlines.Add(new LineBreak()); sp.Inlines.Add(new System.Windows.Documents.Run(parts[i])); } il = sp; }
                    if (d.Theme.FontName(f.FontEA ?? f.Font) is { } fn) il.FontFamily = new FontFamily(fn); if (f.Size is { } z) il.FontSize = z / 0.75; if (f.Bold == true) il.FontWeight = FontWeights.Bold; if (f.Italic == true) il.FontStyle = FontStyles.Italic; if (Br(d, f.Color) is { } c) il.Foreground = c; if (Br(d, f.Highlight) is { } hb) il.Background = hb; var td = new TextDecorationCollection(); if (f.Underline is not (null or "none")) td.Add(TextDecorations.Underline); if (f.Strike == true) td.Add(TextDecorations.Strikethrough); if (td.Count > 0) il.TextDecorations = td; if (f.VAlign == "superscript") Typography.SetVariants(il, FontVariants.Superscript); else if (f.VAlign == "subscript") Typography.SetVariants(il, FontVariants.Subscript); if (f.Link != null && Uri.TryCreate(f.Link, UriKind.Absolute, out var u)) il = new Hyperlink(il) { NavigateUri = u }; fp.Inlines.Add(il);
                }
                o.Add(fp);
            }
        }
    }

    /// <summary>Markdown（見出し・箇条書き・表・強調・リンク・コード）。</summary>
    public static class Markdown
    {
        public static Doc Load(string s)
        {
            var o = new List<Block>(); var ls = s.Replace("\r", "").Split('\n'); for (int i = 0; i < ls.Length; i++)
            {
                string l = ls[i]; if (l.Trim() == "") continue; Match m; if (l.StartsWith("```")) { var c = new List<string>(); while (++i < ls.Length && !ls[i].StartsWith("```")) c.Add(ls[i]); o.Add(new Paragraph(string.Join("\n", c), new ParaFmt { Shade = "F2F2F2" }, new CharFmt { Font = "Consolas", FontEA = "MS Gothic" })); continue; }
                if ((m = Regex.Match(l, @"^(#{1,6})\s+(.*?)\s*#*$")).Success) { o.Add(new Paragraph(Inl(m.Groups[2].Value), new ParaFmt { Style = "Heading" + m.Groups[1].Length })); continue; }
                if (Regex.IsMatch(l, @"^\s*([-*_])(\s*\1){2,}\s*$")) { o.Add(new Paragraph(Paragraph.NoRuns, new ParaFmt { Borders = new Borders { Bottom = Border.Single } })); continue; }
                if ((m = Regex.Match(l, @"^(\s*)([-*+]|\d+[.)])\s+(.*)$")).Success) { o.Add(new Paragraph(Inl(m.Groups[3].Value), new ParaFmt { Num = char.IsDigit(m.Groups[2].Value[0]) ? -2 : -1, Lvl = Math.Min(8, m.Groups[1].Length / 2), Style = "ListParagraph" })); continue; }
                if (l.Contains("|") && i + 1 < ls.Length && Regex.IsMatch(ls[i + 1], @"^\s*\|?\s*:?-+:?\s*(\|\s*:?-+:?\s*)*\|?\s*$")) { string[] sp(string x) => Regex.Split(x.Trim().Trim('|'), @"(?<!\\)\|").Select(q => q.Trim().Replace("\\|", "|")).ToArray(); var h = sp(l); var rows = new List<Row> { new(h.Select(c => new Cell(new Block[] { new Paragraph(Inl(c).Select(r => r.With(r.F with { Bold = true })).ToArray()) })).ToArray(), new RowFmt { Header = true }) }; i++; while (i + 1 < ls.Length && ls[i + 1].Contains("|")) { var c = sp(ls[++i]); rows.Add(new Row(Enumerable.Range(0, h.Length).Select(k => new Cell(new Block[] { new Paragraph(Inl(k < c.Length ? c[k] : "")) })).ToArray())); } o.Add(new Table(rows.ToArray(), h.Select(_ => 425.0 / h.Length).ToArray(), new TableFmt { Style = "TableGrid" })); continue; }
                if (l.StartsWith(">")) { o.Add(new Paragraph(Inl(l.TrimStart('>', ' ')), new ParaFmt { IndL = 21, Borders = new Borders { Left = new Border("single", 2, "BFBFBF", 8) } })); continue; } while (i + 1 < ls.Length && ls[i + 1].Trim() != "" && !Regex.IsMatch(ls[i + 1], @"^(#{1,6}\s|\s*([-*+]|\d+[.)])\s|>|```|\|)")) { l = l.EndsWith("  ") ? l.TrimEnd() + "\n" + ls[++i] : l + (l.Length > 0 && Editor.IsCjk(l[l.Length - 1]) ? "" : " ") + ls[++i].TrimStart(); }
                o.Add(new Paragraph(Inl(l)));
            }
            var (d, b) = Html.Lists(Doc.New(), o.ToArray()); return Files.FromBlocks(b, d);
        }
        private static Run[] Inl(string s, CharFmt f = null) { f ??= CharFmt.Empty; var l = new List<Run>(); int p = 0; foreach (Match m in Regex.Matches(s, @"\*\*(.+?)\*\*|__(.+?)__|~~(.+?)~~|`(.+?)`|!?\[(.*?)\]\((\S+?)\)|\*(.+?)\*|(?<!\w)_(.+?)_(?!\w)")) { if (m.Index > p) l.Add(new Run(Un(s.Substring(p, m.Index - p)), f)); p = m.Index + m.Length; var g = m.Groups; if (g[1].Success || g[2].Success) l.AddRange(Inl(g[1].Success ? g[1].Value : g[2].Value, f with { Bold = true })); else if (g[3].Success) l.AddRange(Inl(g[3].Value, f with { Strike = true })); else if (g[4].Success) l.Add(new Run(g[4].Value, f with { Font = "Consolas", FontEA = "MS Gothic" })); else if (g[6].Success) l.Add(new Run(g[5].Value == "" ? g[6].Value : g[5].Value, f with { Link = g[6].Value, Style = "Hyperlink" })); else l.AddRange(Inl(g[7].Success ? g[7].Value : g[8].Value, f with { Italic = true })); } if (p < s.Length) l.Add(new Run(Un(s.Substring(p)), f)); return l.ToArray(); }
        private static string Un(string s) => Regex.Replace(s, @"\\([\\`*_{}\[\]()#+\-.!|~>])", "$1");
        public static string Save(Doc d)
        {
            var sb = new StringBuilder(); bool list = false; var lb = d.Nums.Labels(d.Body, d.Styles); int n = 0; foreach (var b in d.Body.Blocks) { if (b is Table t) { if (list) sb.Append('\n'); list = false; for (int r = 0; r < t.Rows.Length; r++) { sb.Append("| " + string.Join(" | ", t.Rows[r].Cells.SelectMany(c => Enumerable.Repeat(c, c.F.Span).Select((x, i) => i == 0 && c.F.VMerge != 2 ? string.Join("<br>", c.Blocks.OfType<Paragraph>().Select(p => Line(p, d).Replace("|", "\\|"))) : ""))) + " |\n"); if (r == 0) sb.Append("|" + string.Concat(t.Grid.Select(_ => " --- |")) + "\n"); } sb.Append('\n'); n += Story.CountParas(t); continue; } var q = (Paragraph)b; int i = n++; int ol = d.Styles.Outline(q); var pf = d.Styles.Resolve(q.F.Style).P.Over(q.F); string x = Line(q, d); if (ol < 6) { if (list) sb.Append('\n'); list = false; if (x.Trim() != "") sb.Append(new string('#', ol + 1) + " " + (string.IsNullOrEmpty(lb[i]) ? "" : lb[i] + " ") + x + "\n\n"); } else if (pf.Num is > 0) { bool bu = d.Nums.Level(pf.Num, pf.Lvl ?? 0)?.Fmt == "bullet"; sb.Append(new string(' ', 2 * (pf.Lvl ?? 0)) + (bu ? "- " : "1. ") + x + "\n"); list = true; } else { if (list) sb.Append('\n'); list = false; if (q.Len == 0 && pf.Borders?.Bottom?.Visible == true) sb.Append("---\n\n"); else if (x.Trim() != "") sb.Append(x + "\n\n"); } }
            return sb.ToString();
        }
        private static string Line(Paragraph p, Doc d) { var sb = new StringBuilder(); foreach (var r in p.Runs) { if (r.F.Del != null) continue; string t = r.Obj == null ? r.Text.Replace("\f", "").Replace("\v", "").Replace("\n", "  \n") : r.Obj is ImageObj im ? $"![{im.Alt}](image)" : Paragraph.ObjText(r.Obj); if (t.Trim() == "") { sb.Append(t); continue; } var f = d.Styles.ResolveChar(r.F.Style).Over(r.F); if (r.Obj == null) t = Regex.Replace(t, @"([\\`*\[\]])", "\\$1"); if (f.Bold == true) t = "**" + t.Trim() + "**"; if (f.Italic == true) t = "*" + t.Trim() + "*"; if (f.Strike == true) t = "~~" + t.Trim() + "~~"; if (f.Link != null && !f.Link.StartsWith("#")) t = $"[{t}]({f.Link})"; sb.Append(t); } return sb.ToString(); }
    }
}
