using System.IO;
using Karubun.Core;
using Karubun.IO;

namespace Karubun.UI
{
    /// <summary>新規文書のひな形。ファイルを持たず、開くときに組み立てる。</summary>
    public static class Templates
    {
        private static string Default => Path.Combine(Program.Data, "default.dotx");
        public static Doc Blank()
        {
            try { if (File.Exists(Default)) { var d = DocxReader.Load(Default); return d.With(Doc.Main, new Story(new Block[] { new Paragraph() })).With(d.Set with { Created = DateTime.Now, Modified = DateTime.Now, Title = "", Revision = 1 }); } }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Xml.XmlException) { Program.Log(e); }
            return Doc.New();
        }
        public static void SaveDefault(Doc d) { Directory.CreateDirectory(Program.Data); DocxWriter.Save(d.With(Doc.Main, new Story(new Block[] { new Paragraph() })).With(d.Set with { Title = "" }), Default, true); }
        public static void ClearDefault() { if (File.Exists(Default)) File.Delete(Default); }

        private static Paragraph P(string t, string style = null, string align = null, CharFmt c = null) => new(t, new ParaFmt { Style = style, Align = align }, c);
        private static Table Grid(double[] w, params string[][] rows) => new(rows.Select((r, i) => new Row(r.Select(c => new Cell(new Block[] { new Paragraph(c, null, i == 0 ? new CharFmt { Bold = true } : null) })).ToArray(), new RowFmt { Header = i == 0, Height = 20 })).ToArray(), w, new TableFmt { Style = "TableGrid" });
        private static string Today => DateTime.Now.ToString("yyyy年M月d日");

        public static readonly (string Name, string Desc, Func<Doc> Make)[] All =
        {
            (L.T("blank_document"), "", Blank),
            (L.T("business_documents"), L.T("cover_letter_notice"), () => Make(P(Today, null, "right"), P(L.T("company_name_department_recipient_name")), P(L.T("company_name_department_your_name"), null, "right"), P(""), P(L.T("notice_of"), "Title", null, new CharFmt { Size = 16 }), P(""), P(L.T("dear_sir_or_madam_i_hope")), P(L.T("we_will_hold_as_described_below")), P(L.T("sincerely"), null, "right"), P(L.T("details"), null, "center"), P(L.T("n1_date_and_time")), P(L.T("n2_venue")), P(L.T("n3_details")), P(L.T("that_is_all"), null, "right"))),
            (L.T("report_2"), L.T("with_headings_and_table_of_contents"), () => { var d = Make(P(L.T("report_title"), "Title"), P(L.T("author_3") + Today, "Subtitle"), P(L.T("introduction"), "Heading1"), P(L.T("describe_the_purpose_and_background")), P(L.T("content"), "Heading1"), P(L.T("what_was_done"), "Heading2"), P(L.T("write_the_main_text")), P(L.T("results"), "Heading2"), P(L.T("write_the_main_text")), P(L.T("summary"), "Heading1"), P(L.T("write_the_conclusion_and_next_actions"))); var e = new Editor(d); return e.Doc; }),
            (L.T("meeting_minutes"), L.T("with_table"), () => Make(P(L.T("meeting_minutes"), "Title"), Grid(new[] { 85.0, 340 }, new[] { L.T("meeting_name"), "" }, new[] { L.T("date_and_time_2"), Today }, new[] { L.T("location_2"), "" }, new[] { L.T("attendees"), "" }, new[] { L.T("recorder"), "" }), P(L.T("agenda"), "Heading2"), P(L.T("decisions"), "Heading2"), P(L.T("issues_and_owners"), "Heading2"), Grid(new[] { 225.0, 100, 100 }, new[] { L.T("content"), L.T("owner"), L.T("due_date") }, new[] { "", "", "" }, new[] { "", "", "" }), P(""))),
            (L.T("resume"), L.T("one_a4_page"), () => Make(P(L.T("r_e_s_u_m_e"), "Title", null, new CharFmt { Size = 20 }), P(Today + L.T("as_of"), null, "right"), Grid(new[] { 85.0, 340 }, new[] { L.T("name"), "" }, new[] { L.T("date_of_birth"), "" }, new[] { L.T("address"), "" }, new[] { L.T("phone_email"), "" }), P(""), Grid(new[] { 55.0, 35, 335 }, new[] { L.T("year"), L.T("moon"), L.T("education_and_work_history") }, new[] { "", "", "" }, new[] { "", "", "" }, new[] { "", "", "" }, new[] { "", "", "" }, new[] { "", "", "" }, new[] { "", "", "" }), P(""), Grid(new[] { 55.0, 35, 335 }, new[] { L.T("year"), L.T("moon"), L.T("licenses_and_certifications") }, new[] { "", "", "" }, new[] { "", "", "" }), P(""), Grid(new[] { 425.0 }, new[] { L.T("motivation_self_promotion") }, new[] { "\n\n\n" }), P(""))),
            (L.T("invoice"), L.T("calculates_totals"), () => { var t = Grid(new[] { 205.0, 60, 80, 80 }, new[] { L.T("item"), L.T("quantity"), L.T("unit_price"), L.T("amount") }, new[] { "", "1", "0", "0" }, new[] { "", "1", "0", "0" }, new[] { "", "1", "0", "0" }, new[] { L.T("total"), "", "", "" }); var rows = t.Rows.ToArray(); rows[4] = rows[4].With(rows[4].Cells.Take(3).Append(new Cell(new Block[] { new Paragraph(new[] { new Run(new FieldObj { Code = "=SUM(ABOVE) \\# \"#,##0\"", Result = "0" }, null) }, new ParaFmt { Align = "right" }) })).ToArray()); for (int i = 1; i < 4; i++) rows[i] = rows[i].With(rows[i].Cells.Select((c, k) => k < 3 ? c : new Cell(new Block[] { new Paragraph(new[] { new Run(new FieldObj { Code = $"=B{i + 1}*C{i + 1}", Result = "0" }, null) }, new ParaFmt { Align = "right" }) })).ToArray()); return Make(P(L.T("i_n_v_o_i_c"), "Title"), P(Today, null, "right"), P(L.T("to_co_ltd"), null, null, new CharFmt { Size = 14, Underline = "single" }), P(L.T("issuer_name_address_phone_number"), null, "right"), P(L.T("we_hereby_invoice_you_as_follows")), t.With(rows), P(""), P(L.T("enter_quantities_and_unit_prices_then")), P(L.T("bank_details"))); }),
            (L.T("papers_reports"), L.T("two_columns"), () => { var d = Make(P(L.T("paper_title"), "Title"), P(L.T("author_name_affiliation"), "Subtitle"), P(L.T("abstract"), null, null, null), P(L.T("n1_introduction"), "Heading1"), P(L.T("body_text_2")), P(L.T("n2_methods"), "Heading1"), P(L.T("body_text_2")), P(L.T("n3_results_and_discussion"), "Heading1"), P(L.T("body_text_2")), P(L.T("n4_conclusion"), "Heading1"), P(L.T("body_text_2"))); var b = d.Body.Blocks.ToArray(); var s = d.LastSect; b[2] = ((Paragraph)b[2]).With(s); return d.With(Doc.Main, new Story(b)).With(s with { Type = "continuous", Cols = 2 }); }),
            (L.T("manuscript_paper"), L.T("vertical_20_20"), () => Make(P("")).With(Genko(20, 20, true, "grid"))),
            (L.T("vertical_letter"), L.T("japanese_style_letter"), () => { var d = Make(P(L.T("dear_sir_or_madam")), P("　"), P(L.T("sincerely"), null, "right"), P(Today), P(L.T("name"), null, "right"), P(L.T("dear"))); return d.With(d.LastSect with { Vertical = true, W = 841.9, H = 595.3, Landscape = true }); }),
            (L.T("flyer"), L.T("large_heading"), () => Make(P(L.T("event_name"), "Title", null, new CharFmt { Size = 48, Bold = true, Color = "accent1" }), P(L.T("convey_the_appeal_in_one_line"), "Subtitle", null, new CharFmt { Size = 20 }), P(""), P(L.T("date_and_time_3"), null, "center", new CharFmt { Size = 24, Bold = true }), P(L.T("venue"), null, "center", new CharFmt { Size = 24, Bold = true }), P(""), P(L.T("contact"), null, "center", new CharFmt { Size = 14 })))
        };
        private static Doc Make(params Block[] b) { var d = Blank(); return d.With(Doc.Main, new Story(b)); }
        /// <summary>原稿用紙。マス目が紙に収まるよう文字間隔から余白を逆算する。</summary>
        public static SectProps Genko(int chars, int lines, bool vertical, string kind)
        {
            double w = vertical ? 841.9 : 595.3, h = vertical ? 595.3 : 841.9; double along = vertical ? h : w, across = vertical ? w : h; double cell = Math.Min((along - 100) / chars, (across - 100) / lines / 1.35), pitch = Math.Min((across - 100) / lines, cell * 1.7); double ma = (along - cell * chars) / 2, mb = (across - pitch * lines) / 2;
            return vertical ? new SectProps { W = w, H = h, Landscape = true, Vertical = true, Top = ma, Bottom = ma - 0.5, Left = mb, Right = mb - 0.5, GridPitch = pitch, GridChars = chars, Manuscript = kind } : new SectProps { W = w, H = h, Left = ma, Right = ma - 0.5, Top = mb, Bottom = mb - 0.5, GridPitch = pitch, GridChars = chars, Manuscript = kind };
        }
        public static readonly (string Name, string Desc, Func<string, string, string, Block[]> Make)[] Covers =
        {
            (L.T("simple"), L.T("title_centered"), (t, s, a) => Cover(260, P(t, "Title"), P(s, "Subtitle"), Gap(250), P(a, null, "center"), P(Today, null, "center"))),
            (L.T("line_3"), L.T("rules_above_and_below"), (t, s, a) => { var b = new Border("single", 3, "accent1", 12); return Cover(220, new Paragraph(t, new ParaFmt { Style = "Title", Borders = new Borders { Top = b, Bottom = b } }), P(s, "Subtitle"), Gap(280), P(a, null, "right"), P(Today, null, "right")); }),
            (L.T("left_aligned"), L.T("large_text"), (t, s, a) => Cover(120, P(t, null, "left", new CharFmt { Size = 40, Bold = true, Color = "accent1:-25", Font = "+majorL", FontEA = "+majorE" }), P(s, null, "left", new CharFmt { Size = 18, Color = "text1:35" }), Gap(380), P(a), P(Today))),
            (L.T("band"), L.T("color_band"), (t, s, a) => Cover(180, new Paragraph(t, new ParaFmt { Align = "center", Shade = "accent1:-25", Before = 0, After = 0 }, new CharFmt { Size = 34, Color = "lt1", Bold = true }), new Paragraph(s, new ParaFmt { Align = "center", Shade = "accent1:60" }, new CharFmt { Size = 16 }), Gap(300), P(a, null, "center"), P(Today, null, "center")))
        };
        private static Paragraph Gap(double h) => new("", new ParaFmt { Before = h });
        private static Block[] Cover(double top, params Paragraph[] b) => new Block[] { Gap(top) }.Concat(b).Append(new Paragraph("\f")).Select(x => (Block)((Paragraph)x).With(((Paragraph)x).F with { Region = "COVER", KeepNext = null })).ToArray();

        public static readonly Theme[] Themes =
        {
            new(), new() { Name = L.T("sans_serif"), MajorLatin = "游ゴシック", MajorEA = "游ゴシック", MinorLatin = "游ゴシック", MinorEA = "游ゴシック", Colors = "000000,FFFFFF,0E2841,E8E8E8,156082,E97132,196B24,0F9ED5,A02B93,4EA72E,467886,96607D" }, new() { Name = "メイリオ", MajorLatin = "メイリオ", MajorEA = "メイリオ", MinorLatin = "メイリオ", MinorEA = "メイリオ", Colors = "000000,FFFFFF,373545,CEDBE6,3494BA,58B6C0,75BDA7,7A8C8E,84ACB6,2683C6,6B9F25,9F6715" }, new() { Name = L.T("serif"), MajorLatin = "Times New Roman", MajorEA = "ＭＳ 明朝", MinorLatin = "Times New Roman", MinorEA = "ＭＳ 明朝", Colors = "000000,FFFFFF,323232,E3DED1,404040,7F7F7F,A5A5A5,595959,BFBFBF,262626,0563C1,954F72" }, new() { Name = L.T("green_2"), MajorLatin = "BIZ UDPゴシック", MajorEA = "BIZ UDPゴシック", MinorLatin = "BIZ UDP明朝", MinorEA = "BIZ UDP明朝", Colors = "000000,FFFFFF,455F51,E3DED1,549E39,8AB833,C0CF3A,029676,4AB5C4,0989B1,6B9F25,BA6906" }, new() { Name = L.T("warm"), MajorLatin = "游ゴシック", MajorEA = "游ゴシック", MinorLatin = "游明朝", MinorEA = "游明朝", Colors = "000000,FFFFFF,505046,EEECE1,E84C22,FFBD47,B64926,FF8427,CC9900,B22600,CC9900,666699" }
        };
        public static readonly (string N, string L, string E)[] FontSets = { ("游明朝・游ゴシック", "游明朝", "游ゴシック Light"), ("游ゴシック", "游ゴシック", "游ゴシック"), ("メイリオ", "メイリオ", "メイリオ"), ("ＭＳ 明朝・ＭＳ ゴシック", "ＭＳ 明朝", "ＭＳ ゴシック"), ("BIZ UD 明朝・ゴシック", "BIZ UDP明朝", "BIZ UDPゴシック"), ("Times New Roman・Arial", "Times New Roman", "Arial") };
    }
}
