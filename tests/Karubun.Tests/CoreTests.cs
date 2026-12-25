using System.Linq;
using System.IO;
using System.IO.Compression;
using System.Xml.Linq;
using Karubun.Core;
using Karubun.IO;
using Karubun.Layout;
using static Karubun.Tests.Check;

namespace Karubun.Tests
{
    public static class T
    {
        public static Editor New(params string[] paras) { var e = new Editor(Doc.New()) { Author = "試験" }; e.Auto.Enabled = false; for (int i = 0; i < paras.Length; i++) { if (i > 0) e.NewPara(); e.InsertText(paras[i]); } return e; }
        public static string Text(Doc d) => string.Join("|", d.Body.Flat.Select(f => f.P.Text));
        public static string Text(this Editor e) => Text(e.Doc);
        public static void Sel(this Editor e, int p, int a, int q, int b) => e.Select(new Pos(p, a), new Pos(q, b));
        public static Doc Docx(Doc d) { var m = new MemoryStream(); DocxWriter.Save(d, m); return DocxReader.Load(new MemoryStream(m.ToArray())); }
        public static Dictionary<string, string> Parts(Doc d) { var m = new MemoryStream(); DocxWriter.Save(d, m); using var z = new ZipArchive(new MemoryStream(m.ToArray())); return z.Entries.Where(e => e.FullName.EndsWith(".xml")).ToDictionary(e => e.FullName, e => { using var r = new StreamReader(e.Open()); return r.ReadToEnd(); }); }
        public static int Count(Doc d, Func<Run, bool> f) => d.Stories.Values.SelectMany(s => s.Flat).SelectMany(p => p.P.Runs).Count(f);
    }

    public static class EditorTests
    {
        public static void 入力と改段落と削除() { var e = T.New("あいう", "えお"); Eq("あいう|えお", e.Text()); e.Sel(1, 0, 1, 0); e.Backspace(); Eq("あいうえお", e.Text()); e.Sel(0, 1, 0, 3); e.DeleteSel(); Eq("あえお", e.Text()); e.DeleteFwd(); Eq("あお", e.Text()); }
        public static void 段落をまたぐ置き換え() { var e = T.New("abc", "def", "ghi"); e.Sel(0, 1, 2, 1); e.InsertText("X"); Eq("aXhi", e.Text()); e.Undo(); Eq("abc|def|ghi", e.Text()); e.Redo(); Eq("aXhi", e.Text()); }
        public static void 元に戻すで初期状態まで戻る() { var e = T.New("一", "二"); e.SelectAll(); e.Toggle(f => f.Bold, (f, v) => f with { Bold = v }, "太字"); e.InsertTable(2, 2, 200); for (int i = 0; i < 100; i++) e.Undo(); Eq("", e.Text()); for (int i = 0; i < 100; i++) e.Redo(); Eq(5, e.Doc.Body.Flat.Length >= 5 ? 5 : e.Doc.Body.Flat.Length); }
        public static void 行区切りは段落を分けない() { var e = T.New("ab"); e.Sel(0, 1, 0, 1); e.InsertText2("\n"); Eq(1, e.Doc.Body.Count); Eq("a\nb", e.Para.Text); }
        public static void 絵文字は一文字として消える() { var e = T.New("a😀"); e.Backspace(); Eq("a", e.Text()); }
        public static void 太字の切り替え() { var e = T.New("あいうえお"); e.Sel(0, 1, 0, 3); e.Toggle(f => f.Bold, (f, v) => f with { Bold = v }, "太字"); Eq(3, e.Para.Runs.Length); True(e.Para.Runs[1].F.Bold == true); e.Toggle(f => f.Bold, (f, v) => f with { Bold = v }, "太字"); True(e.CurFmt().Bold != true); }
        public static void スタイルと次の段落() { var e = T.New(); e.SetStyle("Heading1"); e.InsertText("見出し"); e.NewPara(); True(e.Para.F.Style != "Heading1", "見出しの次は本文"); Eq(1, e.Headings().Count); }
        public static void 箇条書きの解除() { var e = T.New(); e.ToggleList(Numbering.Bullets("●")); e.InsertText("a"); e.NewPara(); True(e.Para.F.Num is > 0); e.NewPara(); True(e.Para.F.Num is null or 0); }
        public static void 自動の箇条書き() { var e = new Editor(Doc.New()); foreach (var c in "1. ") e.InsertText(c.ToString()); True(e.Para.F.Num is > 0, "番号"); }
        public static void 並べ替え() { var e = T.New("10", "9", "100"); e.SelectAll(); e.SortParas(false, "number", false); Eq("9|10|100", e.Text()); e.SelectAll(); e.SortParas(true, "number", false); Eq("100|10|9", e.Text()); }
        public static void 検索と置換() { var e = T.New("ねこ いぬ ねこ", "ＡＢＣ abc"); Eq(2, e.FindAll("ねこ", new FindOpt()).Count); Eq(2, e.FindAll("ABC", new FindOpt()).Count, "全角半角"); Eq(1, e.FindAll("abc", new FindOpt { Case = true, Width = true }).Count); Eq(2, e.ReplaceAll("ねこ", "とり", new FindOpt())); Eq("とり いぬ とり|ＡＢＣ abc", e.Text()); Eq(1, e.ReplaceAll("(い)(ぬ)", "$2$1", new FindOpt { Regex = true })); True(e.Text().Contains("ぬい")); }
        public static void 大文字小文字と全角() { var e = T.New("hello world"); e.SelectAll(); e.ChangeCase("upper"); Eq("HELLO WORLD", e.Text()); Eq("ＡＢ", Editor.Width("AB", true)); }
        public static void 文字数() { var c = Editor.Count("吾輩は cat である。"); Eq(10, c.Chars); Eq(12, c.CharsSp); }
        public static void コピーと貼り付け() { var e = T.New("あいう", "かき"); e.Sel(0, 1, 1, 1); var f = e.CopyFrag(); e.Select(e.Story.End, e.Story.End); e.Paste(f); Eq("あいう|かきいう|か", e.Text()); }
    }

    public static class TableTests
    {
        private static Editor Tbl(int r, int c) { var e = T.New(); e.InsertTable(r, c, 300); for (int i = 0; i < r * c; i++) { if (i > 0) e.TabCell(1); e.InsertText((i + 1).ToString()); } return e; }
        private static Table Get(Editor e) => e.Doc.Body.Blocks.OfType<Table>().FirstOrDefault();
        public static void 行と列の増減() { var e = Tbl(2, 2); e.InsertRows(true); Eq(3, Get(e).Rows.Length); e.InsertCols(true); Eq(3, Get(e).Grid.Length); e.DeleteRows(); e.DeleteCols(); Eq(2, Get(e).Rows.Length); Eq(2, Get(e).Grid.Length); e.DeleteTable(); True(Get(e) == null); }
        public static void 結合と分割() { var e = Tbl(2, 2); e.Sel(0, 0, 3, 1); e.MergeCells(); var t = Get(e); True(t.Rows.Sum(r => r.Cells.Length) < 4 || t.Rows.SelectMany(r => r.Cells).Any(c => c.F.Span > 1), "結合"); e.SplitCell(2, 2); Layout(e.Doc); }
        public static void 計算() { var e = Tbl(3, 1); e.InsertRows(true); e.Select(new Pos(3, 0), new Pos(3, 0)); Eq("6", Editor.Eval("SUM(ABOVE)", e.TableCell)); }
        public static void 表と文字列の変換() { var e = T.New("a\tb", "c\td"); e.SelectAll(); e.TextToTable("\t", 300); Eq(2, Get(e).Rows.Length); Eq(2, Get(e).Grid.Length); e.TableToText("\t"); True(e.Text().StartsWith("a\tb|c\td"), e.Text()); }
        public static void 表の並べ替え() { var e = Tbl(3, 1); e.Select(new Pos(0, 0), new Pos(0, 0)); e.SortTable(true, "number", false); Eq("3|2|1", string.Join("|", Get(e).Rows.Select(r => Editor.CellText(r.Cells[0])))); }
        public static void ページをまたぐ表() { var e = T.New(); e.InsertTable(80, 3, 400); var r = Program.Paginate(e.Doc, out _); True(r.Pages.Count >= 2, "ページ数 " + r.Pages.Count); }
        private static void Layout(Doc d) => Program.Paginate(d, out _);
    }

    public static class RefTests
    {
        public static void 脚注() { var e = T.New("本文"); e.InsertNote(false); e.InsertText("注の内容"); Eq(1, Editor.Notes(e.Doc).Count); e.Enter(Doc.Main, default); e.ConvertNotes(true); True(Editor.Notes(e.Doc)[0].End); var r = Program.Paginate(e.Doc, out _); True(r.Pages.Count == 1); }
        public static void 目次() { var e = T.New(); e.Paginate = d => p => "7"; e.SetStyle("Heading1"); e.InsertText("第一章"); e.NewPara(); e.InsertText("本文"); e.Select(default, default); e.InsertRegion("TOC \\o \"1-3\" \\h \\z \\u", "目次"); True(e.Text().Contains("第一章"), e.Text()); True(e.Doc.Body.Flat.Any(f => f.P.F.Region != null && f.P.PlainText.Contains("7")), "ページ番号 " + e.Text()); }
        public static void 図表番号と相互参照() { var e = T.New("絵"); e.InsertCaption("図", "ねこ", false); var t = e.RefTargets("図"); Eq(1, t.Count); e.Select(e.Story.End, e.Story.End); e.InsertRef(t[0], "label"); True(T.Count(e.Doc, r => r.Obj is FieldObj f && f.Code.Contains("REF")) >= 1); }
        public static void 差し込み() { var e = T.New("拝啓 "); e.InsertField("MERGEFIELD \"氏名\""); var d = e.MergeAll(new() { new() { ["氏名"] = "山田" }, new() { ["氏名"] = "佐藤" } }, false); string s = Files.PlainText(d); True(s.Contains("山田") && s.Contains("佐藤"), s); }
        public static void 和暦() { Eq("令和8年12月9日", Editor.Date(new DateTime(2026, 12, 9), "ggge年M月d日")); }
        public static void 索引() { var e = T.New("ねこ"); e.SelectAll(); e.MarkIndex("ねこ"); e.Select(e.Story.End, e.Story.End); e.NewPara(); e.Paginate = d => p => "1"; e.InsertRegion("INDEX", "索引"); True(e.Doc.Body.Flat.Any(f => f.P.F.Region?.StartsWith("INDEX") == true && f.P.PlainText.Contains("ねこ")), e.Text()); }
    }

    public static class ReviewTests
    {
        public static void 変更履歴の承諾と却下()
        {
            foreach (bool ok in new[] { true, false }) { var e = T.New("あいうえお"); e.SetTrack(true); e.Sel(0, 1, 0, 3); e.DeleteSel(); e.Sel(0, 5, 0, 5); e.InsertText("か"); Eq(2, e.Changes().Count, "件数"); Eq("あいうえおか", e.Text()); e.SettleAll(ok); Eq(ok ? "あえおか" : "あいうえお", e.Text()); Eq(0, e.Changes().Count); }
        }
        public static void 比較() { var a = T.New("今日は晴れです。", "同じ段落").Doc; var b = T.New("今日は雨です。", "同じ段落", "追加").Doc; var e = new Editor(Editor.Compare(a, b, "比較")); True(e.Changes().Count >= 2); e.SettleAll(true); Eq(T.Text(b), e.Text()); e = new Editor(Editor.Compare(a, b, "比較")); e.SettleAll(false); Eq(T.Text(a), e.Text()); }
        public static void コメント() { var e = T.New("本文の文字"); e.Sel(0, 0, 0, 2); var id = e.AddComment("なぜ"); e.ReplyComment(id, "理由"); Eq(2, e.Doc.Comments.Length); e.DeleteComment(id); Eq(0, e.Doc.Comments.Length); }
        public static void 編集の制限() { var e = T.New("本文"); e.Protect("readOnly", "pw"); e.InsertText("X"); Eq("本文", e.Text()); True(!e.Unprotect("ng")); True(e.Unprotect("pw")); e.InsertText("X"); True(e.Text().Contains("X")); }
    }

    public static class DocxTests
    {
        public static void 引用文献一覧に登録した判例が載る()
        {
            var e = T.New(); e.InsertText("本文で最判昭和48年を引用する。", null); e.Select(new Pos(0, 2), new Pos(0, 9)); e.MarkAuthority("最判昭和48年4月4日", 1); e.MarkAuthority("民法第90条", 2); e.Select(e.Story.End, e.Story.End); e.NewPara();
            e.InsertRegion("TOA \\h \\c \"1\" \\p", "判例"); var t = T.Text(e); True(t.Contains("最判昭和48年4月4日\t1"), t); True(!t.Contains("民法第90条\t"), "分類が混ざった: " + t);
            var ms = new MemoryStream(); DocxWriter.Save(e.Doc, ms); ms.Position = 0; var d = DocxReader.Load(ms); True(d.Body.Flat.Any(f => f.P.F.Region?.StartsWith("TOA") == true), "一覧が読み戻せない");
        }
        public static void 保存を繰り返しても範囲の印が重ならない()
        {
            var ms = new MemoryStream(); DocxWriter.Save(Sample.Rich(), ms);
            for (int i = 0; i < 3; i++) { ms.Position = 0; var d = DocxReader.Load(ms); ms = new MemoryStream(); DocxWriter.Save(d, ms); }
            ms.Position = 0; using var z = new ZipArchive(ms); var x = XDocument.Load(z.GetEntry("word/document.xml").Open()); XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
            foreach (var n in new[] { "commentRangeStart", "commentRangeEnd", "commentReference", "bookmarkStart" }) { var ids = x.Descendants(w + n).Select(e => (string)e.Attribute(w + "id")).ToList(); True(ids.Count == ids.Distinct().Count(), n + " が重複: " + string.Join(",", ids)); True(ids.Count > 0, n + " が無い"); }
        }
        public static void パスワード付きで保存して開き直せる()
        {
            string f = Path.Combine(Path.GetTempPath(), "karubun-pw.docx"); var d = Sample.Rich(); int asked = 0;
            try
            {
                DocxWriter.Save(d, f, false, "ひみつ pass"); var head = File.ReadAllBytes(f); True(head[0] == 0xD0 && head[1] == 0xCF, "複合ファイルになっていない");
                Locked.Ask = bad => ++asked == 1 ? "違う" : "ひみつ pass"; var e = DocxReader.Load(f); True(asked == 2, "パスワードの聞き直し " + asked); True(Locked.Last == "ひみつ pass", "パスワードが残らない");
                True(e.Body.Flat.Length == d.Body.Flat.Length, "段落数が違う"); True(T.Text(e) == T.Text(d), "本文が違う");
                Locked.Ask = _ => null; bool threw = false; try { DocxReader.Load(f); } catch (InvalidDataException) { threw = true; }
                True(threw, "取り消しで止まらない");
                DocxWriter.Save(d, f); True(File.ReadAllBytes(f)[0] == (byte)'P', "パスワードなしで保存しても暗号化されたまま");
            }
            finally { Locked.Ask = null; File.Delete(f); }
        }
        public static void 見本の往復で中身が変わらない()
        {
            var d = Sample.Rich(); var d1 = T.Docx(d); Eq(T.Text(d), T.Text(d1), "本文"); Eq(d.Sects.Length, d1.Sects.Length); Eq(d.Comments.Length, d1.Comments.Length); var a = T.Parts(d1); var b = T.Parts(T.Docx(d1)); Eq(string.Join(",", a.Keys.OrderBy(x => x)), string.Join(",", b.Keys.OrderBy(x => x)));
            foreach (var k in a.Keys) if (a[k] != b[k]) { int i = 0; while (i < a[k].Length && i < b[k].Length && a[k][i] == b[k][i]) i++; int s = Math.Max(0, i - 80); throw new Exception($"{k}: {a[k].Substring(s, Math.Min(200, a[k].Length - s))}\n => {b[k].Substring(s, Math.Min(200, b[k].Length - s))}"); }
        }
        public static void 文字書式の往復() { var f = new CharFmt { Bold = true, Italic = true, Underline = "wave", Strike = true, Color = "FF0000", Size = 14.5, Highlight = "FFFF00", Spacing = 1.5, Raise = 2, Scale = 0.9, SmallCaps = true, Emphasis = "dot", Font = "Arial", FontEA = "MS Mincho" }; var e = T.New("x"); e.SelectAll(); e.ApplyChar(_ => f); var g = T.Docx(e.Doc).Body[0].Runs[0].F; Eq(f.ToString(), g.ToString()); }
        public static void 段落書式の往復() { var f = new ParaFmt { Align = "right", IndL = 21, IndR = 10.5, First = 10.5, Before = 6, After = 12, Line = 1.5, LineRule = "auto", KeepNext = true, PageBreakBefore = true, Shade = "EEEEEE", Tabs = new[] { new TabStop(72), new TabStop(144, "right", "dot") }, Borders = new Borders { Bottom = new Border("single", 1, "FF0000") } }; var e = T.New("x"); e.ApplyPara(_ => f); var g = T.Docx(e.Doc).Body[0].F; Eq("right", g.Align); Eq(21.0, g.IndL); Eq(10.5, g.First); Eq(1.5, g.Line); Eq(2, g.Tabs.Length); Eq("dot", g.Tabs[1].Leader); True(g.PageBreakBefore == true && g.KeepNext == true); Eq("FF0000", g.Borders.Bottom.Color); }
        public static void XMLの爆弾を拒む() { var m = new MemoryStream(); using (var z = new ZipArchive(m, ZipArchiveMode.Create, true)) { using var w = new StreamWriter(z.CreateEntry("word/document.xml").Open()); w.Write("<!DOCTYPE a [<!ENTITY x \"y\">]><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body/></w:document>"); } try { DocxReader.Load(new MemoryStream(m.ToArray())); } catch (Exception e) when (e is System.Xml.XmlException or InvalidDataException) { return; } throw new Exception("DTD を受け入れた"); }
        public static void 壊れたファイルは例外の種類が決まっている() { try { DocxReader.Load(new MemoryStream(new byte[] { 1, 2, 3 })); } catch (InvalidDataException) { return; } throw new Exception("例外なし"); }
        public static void 全部品が整形式() { foreach (var kv in T.Parts(Sample.Rich())) XDocument.Parse(kv.Value); }
    }

    public static class FormatTests
    {
        private static string Plain(Block[] b) => string.Join("|", new Story(b).Flat.Select(f => f.P.Text));
        public static void HTML() { var b = Html.Parse("<h1>題</h1><p>a<b>太</b>&amp;<a href='https://x.jp/'>l</a></p><ul><li>い<li>ろ</ul><table><tr><td>1<td>2</table><script>alert(1)</script>"); string s = Plain(b); True(s.StartsWith("題|a太&l|い|ろ|1|2"), s); True(!s.Contains("alert")); var d = Files.FromBlocks(b, null); var h = Html.Write(d.Body.Blocks, d, true); True(h.Contains("<h1") && h.Contains("<table") && h.Contains("https://x.jp/"), h.Substring(0, Math.Min(400, h.Length))); }
        public static void RTF() { var e = T.New("日本語 and {braces} \\ back", "次の段落"); e.Sel(0, 0, 0, 3); e.Toggle(f => f.Bold, (f, v) => f with { Bold = v }, "太字"); var d = Rtf.Load(Rtf.Save(e.Doc.Body.Blocks, e.Doc)); Eq(e.Text(), T.Text(d).TrimEnd('|')); True(d.Body[0].Runs[0].F.Bold == true); }
        public static void RTFの表() { var e = T.New(); e.InsertTable(2, 2, 200); e.InsertText("セル"); var d = Rtf.Load(Rtf.Save(e.Doc.Body.Blocks, e.Doc)); var t = d.Body.Blocks.OfType<Table>().First(); Eq(2, t.Rows.Length); Eq("セル", Editor.CellText(t.Rows[0].Cells[0])); }
        public static void Markdown往復() { string src = "# 題\n\n本文 **太字** と *斜体*\n\n- い\n- ろ\n\n| a | b |\n| --- | --- |\n| 1 | 2 |\n"; var d = Markdown.Load(src); Eq(1, new Editor(d).Headings().Count); var s = Markdown.Save(d); foreach (var x in new[] { "# 題", "**太字**", "- い", "| 1 | 2 |" }) True(s.Contains(x), x + " がない: " + s); }
        public static void 文字コードの判定() { Eq("日本語テスト", Files.Decode(System.Text.Encoding.GetEncoding(932).GetBytes("日本語テスト"))); Eq("日本語", Files.Decode(System.Text.Encoding.UTF8.GetBytes("日本語"))); Eq("日本語", Files.Decode(System.Text.Encoding.Unicode.GetPreamble().Concat(System.Text.Encoding.Unicode.GetBytes("日本語")).ToArray())); }
        public static void PDF() { var d = Sample.Rich(); var r = Program.Paginate(d, out var e); Pdf.Save(d, r, e, "t.pdf"); var b = File.ReadAllBytes("t.pdf"); var s = System.Text.Encoding.GetEncoding(28591).GetString(b); True(s.StartsWith("%PDF-") && s.TrimEnd().EndsWith("%%EOF")); Eq(r.Pages.Count, System.Text.RegularExpressions.Regex.Matches(s, @"/Type\s*/Page\b").Count); }
        public static void 差し込み用CSV() { File.WriteAllText("t.csv", "氏名,住所\n\"山田, 太郎\",\"東京\n港区\"\n佐藤,\"a\"\"b\"\n"); var r = Karubun.UI.MainWindow.ReadTable("t.csv"); Eq(3, r.Count); Eq("山田, 太郎", r[1][0]); Eq("東京\n港区", r[1][1]); Eq("a\"b", r[2][1]); }
        public static void ページ範囲() { Eq("0,2,4,5", string.Join(",", Karubun.UI.MainWindow.Ranges("1,3,5-6", 10))); Eq("8,9", string.Join(",", Karubun.UI.MainWindow.Ranges("9-", 10))); }
    }

    public static class LayoutTests
    {
        private static string Sig(Engine.Result r) => string.Join("\n", r.Pages.Select(p => p.Label + ":" + string.Join(",", p.Items.OfType<PLine>().Select(l => $"{l.Story}/{l.Para}/{l.L}@{l.X:0.0},{l.Y:0.0}"))));
        public static void 禁則() { var e = T.New(string.Concat(Enumerable.Repeat("あ", 39)) + "。、」"); var r = Program.Paginate(e.Doc, out _); foreach (var l in r.Pages[0].Items.OfType<PLine>().Where(l => l.L > 0)) True("。、」".IndexOf(e.Para.Text[l.Line.Off]) < 0, "行頭に禁則文字"); }
        /// <summary>でたらめに編集し、差分の組版が最初からの組版と一致することを確かめる。</summary>
        public static void 差分組版は全体組版と一致()
        {
            var rnd = new Random(7); var e = new Editor(Sample.Rich()) { Author = "乱" }; e.Auto.Enabled = false; var eng = new Engine(); var r = new Engine.Result(); foreach (var _ in eng.Run(e.Doc, null, r)) { }
            for (int i = 0; i < 120; i++)
            {
                int n = e.Story.Count; Pos rp() { int p = rnd.Next(n); return new Pos(p, rnd.Next(e.Story[p].Len + 1)); }
                var a = rp(); var b = rnd.Next(3) == 0 ? e.Story.Clamp(new Pos(a.P, a.O + rnd.Next(30))) : a; e.Select(a, b); string op; switch (rnd.Next(11)) { case 0: op = "改段落"; e.NewPara(); break; case 1: op = "BS"; e.Backspace(); break; case 2: op = "Del"; e.DeleteFwd(); break; case 3: op = "大"; e.ApplyChar(f => f with { Size = 8 + rnd.Next(20) }); break; case 4: op = "改頁"; e.InsertText("\f", null); break; case 5: op = "戻す"; e.Undo(); break; case 6: op = "表"; if (!e.InTable) e.InsertTable(2, 2, 200); break; case 7: op = "注"; e.InsertNote(false); e.InsertText("注"); e.Enter(Doc.Main, e.Doc.Body.Clamp(a)); break; case 8: op = "見出し"; e.SetStyle("Heading2"); break; default: op = "入力"; e.InsertText(new string('漢', 1 + rnd.Next(60))); break; }
                if (e.StoryId != Doc.Main) e.Enter(Doc.Main, default); var r2 = new Engine.Result(); foreach (var _ in eng.Run(e.Doc, r, r2)) { }
                r = r2; if (i % 4 == 3) { string x = Sig(r), y = Sig(Program.Paginate(e.Doc, out _)); if (x != y) { var xs = x.Split('\n'); var ys = y.Split('\n'); int k = 0; while (k < xs.Length && k < ys.Length && xs[k] == ys[k]) k++; throw new Exception($"{i} 回目 {op}: {k} ページ目が違う ({xs.Length}/{ys.Length})\n 差分 {(k < xs.Length ? xs[k] : "").Substring(0, Math.Min(300, k < xs.Length ? xs[k].Length : 0))}\n 全体 {(k < ys.Length ? ys[k] : "").Substring(0, Math.Min(300, k < ys.Length ? ys[k].Length : 0))}"); } }
            }
        }
        public static void でたらめな編集でもdocxが往復する()
        {
            for (int seed = 0; seed < 6; seed++) { var rnd = new Random(seed); var e = new Editor(Sample.Rich()) { Author = "乱" }; e.SetTrack(seed % 2 == 1); for (int i = 0; i < 60; i++) { int p = rnd.Next(e.Story.Count), q = Math.Min(e.Story.Count - 1, p + rnd.Next(3)); e.Sel(p, rnd.Next(e.Story[p].Len + 1), q, rnd.Next(e.Story[q].Len + 1)); switch (rnd.Next(9)) { case 0: e.DeleteSel(); break; case 1: e.Paste(e.CopyFrag() ?? Frag.Text("x")); break; case 2: e.NewPara(); break; case 3: e.ToggleList(Numbering.Bullets("●")); break; case 4: e.InsertText("<&>\" 挿入"); break; case 5: if (e.InTable) e.InsertRows(true); break; case 6: if (e.InTable) e.MergeCells(); break; case 7: if (e.InTable) e.DeleteCols(); break; default: e.ApplyChar(f => f with { Bold = true }); break; } } var d = T.Docx(e.Doc); Eq(T.Text(e.Doc), T.Text(d), "seed " + seed); Program.Paginate(d, out _); }
        }
        public static void 展開しすぎる部品は読まない()
        {
            using var ok = new DocxReader.Capped(new MemoryStream(new byte[1000]), null, "a", 1000); ok.CopyTo(new MemoryStream());
            bool threw = false; try { using var big = new DocxReader.Capped(new MemoryStream(new byte[5000]), null, "b", 1000); big.CopyTo(new MemoryStream()); } catch (InvalidDataException) { threw = true; }
            True(threw, "上限を超えた展開で例外");
        }
        public static void ネットワーク上のリンクは開かない()
        {
            True(Karubun.UI.MainWindow.LocalTarget(@"\\evil.example\share\a.docx") == null, "UNC");
            True(Karubun.UI.MainWindow.LocalTarget(@"\\?\UNC\evil.example\share\a.docx") == null, "長い形式の UNC");
            True(Karubun.UI.MainWindow.LocalTarget("file://evil.example/share/a.pdf") == null, "file://server");
            True(Karubun.UI.MainWindow.LocalTarget("file:////evil.example/share/a.pdf") == null, "file:////server");
            string tmp = Path.Combine(Path.GetTempPath(), "k.docx"); True(Karubun.UI.MainWindow.LocalTarget(tmp) == Path.GetFullPath(tmp), "手元のファイル");
            True(Karubun.UI.MainWindow.LocalTarget("file:///" + tmp.Replace('\\', '/')) == Path.GetFullPath(tmp), "file:///手元");
        }
        public static void あいまい検索()
        {
            var e = T.New("コンピューターとこんぴゅーた、ｺﾝﾋﾟｭｰﾀ。キャッシュときやつしゆ");
            var o = new FindOpt { Fuzzy = true };
            Eq(3, e.FindAll("コンピュータ", o).Count, "長音とひらがなと半角");
            Eq(2, e.FindAll("きゃっしゅ", o).Count, "小さい文字");
            Eq(1, e.FindAll("コンピューター", new FindOpt()).Count, "あいまいでなければ 1 件");
        }
        public static void 簡体字と繁体字()
        {
            Eq("汉语", Editor.Chinese("漢語", true), "簡体字へ");
            Eq("漢語", Editor.Chinese("汉语", false), "繁体字へ");
            var e = T.New("漢語"); e.Select(new Pos(0, 0), new Pos(0, 2)); e.ChangeCase("simp"); Eq("汉语", T.Text(e.Doc), "選択範囲");
        }
        public static void 散布図がdocxで往復する()
        {
            var e = T.New("散布図"); e.InsertObj(new ChartObj { Kind = "scatter", W = 200, H = 120, Title = "身長と体重", Cats = new[] { "150", "160", "170.5" }, Names = new[] { "体重" }, Values = new[] { new[] { 45.0, 55, 66 } } }, "グラフ");
            var x = T.Parts(e.Doc).First(kv => kv.Key.Contains("charts/chart")).Value; True(x.Contains("scatterChart") && x.Contains("xVal") && x.Contains("yVal"), "散布図の XML"); using (var f = File.Create(Path.Combine(Path.GetTempPath(), "karubun-scatter.docx"))) DocxWriter.Save(e.Doc, f);
            var c = T.Docx(e.Doc).Body.Flat.SelectMany(f => f.P.Runs).Select(r => r.Obj).OfType<ChartObj>().Single();
            Eq("scatter", c.Kind, "種類"); Eq("170.5", c.Cats[2], "X の値"); Eq(66.0, c.Values[0][2], "Y の値");
        }
        public static void 罫線のペンと消しゴム()
        {
            var e = T.New(""); e.InsertTable(2, 3, 300); e.Select(new Pos(0, 0), new Pos(0, 0));
            e.EdgeBorders(new[] { (0, 0, "top"), (1, 2, "right") }, Border.None); var t = e.Doc.Body.Blocks.OfType<Table>().Single();
            True(!t.Rows[0].Cells[0].F.Borders.Top.Visible, "上の辺を消す"); True(!t.Rows[1].Cells[2].F.Borders.Right.Visible, "右の辺を消す"); Eq(null, t.Rows[0].Cells[1].F.Borders, "ほかのセルはそのまま");
            e.MergeRect(1, 1, 0, 1); t = e.Doc.Body.Blocks.OfType<Table>().Single(); Eq(2, t.Rows[1].Cells.Length, "間の線を消すと結合"); Eq(2, t.Rows[1].Cells[0].F.Span, "結合したセルの幅");
        }
        public static void レーダーとドーナツがdocxで往復する()
        {
            foreach (var (k, tag) in new[] { ("radar", "radarChart"), ("doughnut", "doughnutChart") })
            {
                var e = T.New("図"); e.InsertObj(new ChartObj { Kind = k, W = 200, H = 160, Cats = new[] { "国語", "数学", "英語", "理科" }, Names = new[] { "A" }, Values = new[] { new[] { 60.0, 80, 70, 90 } } }, "グラフ");
                var x = T.Parts(e.Doc).First(kv => kv.Key.Contains("charts/chart")).Value; True(x.Contains(tag), tag); using (var f = File.Create(Path.Combine(Path.GetTempPath(), $"karubun-{k}.docx"))) DocxWriter.Save(e.Doc, f);
                var c = T.Docx(e.Doc).Body.Flat.SelectMany(f => f.P.Runs).Select(r => r.Obj).OfType<ChartObj>().Single(); Eq(k, c.Kind, "種類"); Eq(90.0, c.Values[0][3], "値");
            }
        }
    }
}
