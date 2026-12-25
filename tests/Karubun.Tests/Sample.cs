using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Karubun.Core;
using Karubun.Layout;

namespace Karubun.Tests
{
    /// <summary>ほぼ全機能を 1 回ずつ使った文書を、画面と同じ編集操作で組み立てる。</summary>
    public static class Sample
    {
        public static byte[] Png() { var v = new DrawingVisual(); using (var dc = v.RenderOpen()) { dc.DrawRectangle(new LinearGradientBrush(Colors.SkyBlue, Colors.SeaGreen, 45), null, new System.Windows.Rect(0, 0, 160, 100)); dc.DrawEllipse(Brushes.White, null, new System.Windows.Point(110, 30), 14, 14); } var b = new RenderTargetBitmap(160, 100, 96, 96, PixelFormats.Pbgra32); b.Render(v); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using var ms = new MemoryStream(); e.Save(ms); return ms.ToArray(); }
        public static void Line(Editor e, string t, string style = null) { if (style != null) e.SetStyle(style); e.InsertText(t); e.NewPara(); }
        public static Doc Rich()
        {
            var e = new Editor(Doc.New()) { Author = "テスト" }; e.Auto.Enabled = false; e.Paginate = d => { var r = Program.Paginate(d, out _); return p => (r.Pages.FirstOrDefault(q => q.First <= p && p <= q.Last)?.Number ?? 1).ToString(); };
            Line(e, "Karubun 機能サンプル", "Title"); e.SetStyle("a"); e.InsertRegion("TOC \\o \"1-3\" \\h \\z \\u", "目次"); e.Select(e.Story.End, e.Story.End);
            Line(e, "文字の書式", "Heading1"); e.SetStyle("a");
            void ch(string t, Func<CharFmt, CharFmt> f) { e.ApplyChar(f); e.InsertText(t); e.ApplyChar(_ => CharFmt.Empty); e.InsertText(" "); }
            ch("太字", c => c with { Bold = true }); ch("斜体", c => c with { Italic = true }); ch("下線", c => c with { Underline = "single" }); ch("波線", c => c with { Underline = "wave", UColor = "FF0000" }); ch("取り消し", c => c with { Strike = true }); ch("赤", c => c with { Color = "FF0000" }); ch("蛍光", c => c with { Highlight = "FFFF00" }); ch("大", c => c with { Size = 20 }); ch("上付き", c => c with { VAlign = "superscript" }); ch("傍点", c => c with { Emphasis = "dot" }); ch("囲み", c => c with { Border = Border.Single }); ch("small caps", c => c with { SmallCaps = true });
            e.InsertObj(new StackObj { Kind = "ruby", Text = "漢字", Over = "かんじ" }, "ルビ"); e.InsertObj(new StackObj { Kind = "circle", Text = "秘" }, "囲い文字"); e.InsertNote(false); e.InsertText("脚注の本文です。"); e.Enter(Doc.Main, e.Doc.Body.End); e.NewPara();
            Line(e, string.Concat(Enumerable.Repeat("吾輩は猫である。名前はまだ無い。どこで生れたかとんと見当がつかぬ。「Lightweight word processor」は軽い。", 4))); e.ApplyPara(p => p with { First = 10.5, Align = "both" });
            Line(e, "箇条書きと番号", "Heading2"); e.SetStyle("a"); e.ToggleList(Numbering.Bullets("●", "○", "■")); Line(e, "項目A"); Line(e, "項目B"); e.Indent(1); Line(e, "子の項目"); e.Indent(-1); e.ToggleList(Numbering.Bullets("●", "○", "■"));
            e.ToggleList(Numbering.Numbers("decimal", "%1.")); Line(e, "一番"); Line(e, "二番"); e.InsertText("三番"); e.NewPara(); e.NewPara();
            Line(e, "表", "Heading2"); e.SetStyle("a"); e.InsertTable(3, 3, 425); foreach (var t in new[] { "品目", "数量", "金額", "りんご", "3", "450", "みかん", "5" }) { e.InsertText(t); e.TabCell(1); }
            e.InsertField("=SUM(ABOVE)"); e.Select(e.Story.End, e.Story.End); e.NewPara();
            Line(e, "図と数式", "Heading1"); e.SetStyle("a"); e.InsertObj(new ImageObj { Data = Png(), W = 120, H = 75, Alt = "風景" }, "図"); e.InsertObj(new ShapeObj { Kind = "star5", W = 60, H = 60, Fill = "accent4", Stroke = "accent2" }, "図形"); e.InsertObj(new ChartObj { W = 200, H = 120, Title = "売上", Cats = new[] { "1月", "2月", "3月" }, Names = new[] { "東", "西" }, Values = new[] { new double[] { 3, 5, 4 }, new double[] { 2, 4, 6 } } }, "グラフ"); e.NewPara();
            e.InsertObj(new MathObj { Omml = MathInput.ToOmml("x=(-b±√(b^2-4ac))/(2a)"), Src = "x=(-b±√(b^2-4ac))/(2a)" }, "数式"); e.NewPara(); e.InsertObj(new FormObj { Kind = "check", Value = "1" }, "チェック"); e.InsertText(" 確認済み "); e.InsertObj(new FormObj { Kind = "drop", Value = "東京", Items = new[] { "東京", "大阪" } }, "選択"); e.NewPara();
            string tb = e.Doc.NewId("tb"); e.InsertObj(new ShapeObj { Kind = "rect", W = 140, H = 60, Fill = "FFFFFF", Stroke = "000000", Story = tb, Float = new Float { X = 280, Y = 4 } }, "テキストボックス", null, d => d.With(tb, new Story(new Block[] { new Paragraph("テキストボックスの文字") })));
            Line(e, string.Concat(Enumerable.Repeat("回り込みの確認のための文章です。", 12)));
            e.InsertText("コメント対象"); int cp = e.Caret.P; e.Select(new Pos(cp, 0), new Pos(cp, 6)); string cid = e.AddComment("確認してください"); e.ReplyComment(cid, "確認しました"); e.Select(new Pos(cp, 6), new Pos(cp, 6)); e.SetTrack(true); e.InsertText("（追加された文）"); e.Select(new Pos(cp, 0), new Pos(cp, 2)); e.DeleteSel(); e.SetTrack(false); e.Select(e.Story.End, e.Story.End); e.NewPara();
            e.InsertText("公式サイト"); int lp = e.Caret.P; e.Select(new Pos(lp, 0), new Pos(lp, 5)); e.SetLink("https://example.com/?a=1&b=2", "公式サイト"); e.Select(e.Story.End, e.Story.End);
            e.InsertSection("nextPage"); e.SetSect(s => s with { Cols = 2, ColLine = true }); Line(e, "二段組", "Heading1"); e.SetStyle("a"); for (int i = 0; i < 6; i++) Line(e, string.Concat(Enumerable.Repeat("段組みの文章を流し込みます。", 8)));
            e.Select(e.Story.End, e.Story.End); e.InsertSection("nextPage"); e.SetSect(s => s with { Cols = 1, Vertical = true }); Line(e, "縦書きの章", "Heading1"); e.SetStyle("a"); Line(e, "縦書きでは、句読点や「かぎ括弧」ー（長音）の向きが変わる。ABC と 12 は横倒しになる。" + string.Concat(Enumerable.Repeat("親譲りの無鉄砲で小供の時から損ばかりしている。", 8)));
            var dd = Editor.EnsureHF(e.Doc, 0, "HdrDef", out _, new Block[] { new Paragraph("ヘッダー") }); dd = Editor.EnsureHF(dd, 0, "FtrDef", out _, new Block[] { new Paragraph(new[] { new Run(new FieldObj { Code = "PAGE" }, null), new Run(" / ", null), new Run(new FieldObj { Code = "NUMPAGES" }, null) }, new ParaFmt { Align = "center" }) }); dd = dd.With(dd.Set with { Watermark = "社外秘", Title = "サンプル", Author = "テスト" }); e.Commit(dd, e.Caret, "ヘッダー"); e.UpdateFields(); return e.Doc;
        }
    }
}
