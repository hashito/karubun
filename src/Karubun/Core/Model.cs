using System.Text;

namespace Karubun.Core
{
    // 文書モデル。公開後のオブジェクトは変更しない（不変）。
    // 編集は新しいオブジェクトへの差し替えで行い、Undo は以前の Doc を参照し直すだけで済む。

    public sealed record Rev(string Author, DateTime Date);

    public sealed record Border(string Style, double Width, string Color, double Space = 1)
    {
        public bool Visible => Style != null && Style != "none" && Style != "nil";
        public static readonly Border Single = new("single", 0.5, "auto");
        public static readonly Border None = new("none", 0, "auto");
    }

    public sealed record Borders
    {
        public Border Top { get; init; }
        public Border Left { get; init; }
        public Border Bottom { get; init; }
        public Border Right { get; init; }
        public Border InsideH { get; init; }
        public Border InsideV { get; init; }
        public static Borders All(Border b) => new() { Top = b, Left = b, Bottom = b, Right = b, InsideH = b, InsideV = b };
        public static Borders Box(Border b) => new() { Top = b, Left = b, Bottom = b, Right = b };
        public Borders Over(Borders t) => t == null ? this : new Borders
        {
            Top = t.Top ?? Top,
            Left = t.Left ?? Left,
            Bottom = t.Bottom ?? Bottom,
            Right = t.Right ?? Right,
            InsideH = t.InsideH ?? InsideH,
            InsideV = t.InsideV ?? InsideV
        };
    }

    /// <summary>文字書式。null は「指定なし（継承）」。</summary>
    public sealed record CharFmt
    {
        public static readonly CharFmt Empty = new();
        public string Style { get; init; }
        public string Font { get; init; }
        public string FontEA { get; init; }
        public double? Size { get; init; }
        public bool? Bold { get; init; }
        public bool? Italic { get; init; }
        public string Underline { get; init; }
        public string UColor { get; init; }
        public bool? Strike { get; init; }
        public bool? DStrike { get; init; }
        public string VAlign { get; init; }      // superscript / subscript / baseline
        public string Color { get; init; }
        public string Highlight { get; init; }   // 16進
        public string Shade { get; init; }
        public Border Border { get; init; }
        public bool? Caps { get; init; }
        public bool? SmallCaps { get; init; }
        public bool? Hidden { get; init; }
        public bool? Outline { get; init; }
        public bool? Shadow { get; init; }
        public bool? Emboss { get; init; }
        public bool? Imprint { get; init; }
        public string Glow { get; init; }
        public string Emphasis { get; init; }    // dot / comma / circle / underDot
        public double? Spacing { get; init; }
        public double? Scale { get; init; }      // 1.0 = 100%
        public double? Raise { get; init; }
        public string Lang { get; init; }
        public bool? NoProof { get; init; }
        // 以下は範囲に付く情報（スタイルには使わない）
        public string Link { get; init; }        // URL または #ブックマーク
        public string Comments { get; init; }    // "1,3"
        public string Bookmarks { get; init; }   // "名前,名前"
        public Rev Ins { get; init; }
        public Rev Del { get; init; }
        public CharFmt Old { get; init; }        // 書式の変更履歴（変更前）
        public Rev OldRev { get; init; }

        public CharFmt Over(CharFmt t)
        {
            if (t == null || ReferenceEquals(t, Empty)) return this;
            if (ReferenceEquals(this, Empty)) return t;
            return new CharFmt
            {
                Style = t.Style ?? Style,
                Font = t.Font ?? Font,
                FontEA = t.FontEA ?? FontEA,
                Size = t.Size ?? Size,
                Bold = t.Bold ?? Bold,
                Italic = t.Italic ?? Italic,
                Underline = t.Underline ?? Underline,
                UColor = t.UColor ?? UColor,
                Strike = t.Strike ?? Strike,
                DStrike = t.DStrike ?? DStrike,
                VAlign = t.VAlign ?? VAlign,
                Color = t.Color ?? Color,
                Highlight = t.Highlight ?? Highlight,
                Shade = t.Shade ?? Shade,
                Border = t.Border ?? Border,
                Caps = t.Caps ?? Caps,
                SmallCaps = t.SmallCaps ?? SmallCaps,
                Hidden = t.Hidden ?? Hidden,
                Outline = t.Outline ?? Outline,
                Shadow = t.Shadow ?? Shadow,
                Emboss = t.Emboss ?? Emboss,
                Imprint = t.Imprint ?? Imprint,
                Glow = t.Glow ?? Glow,
                Emphasis = t.Emphasis ?? Emphasis,
                Spacing = t.Spacing ?? Spacing,
                Scale = t.Scale ?? Scale,
                Raise = t.Raise ?? Raise,
                Lang = t.Lang ?? Lang,
                NoProof = t.NoProof ?? NoProof,
                Link = t.Link ?? Link,
                Comments = t.Comments ?? Comments,
                Bookmarks = t.Bookmarks ?? Bookmarks,
                Ins = t.Ins ?? Ins,
                Del = t.Del ?? Del,
                Old = t.Old ?? Old,
                OldRev = t.OldRev ?? OldRev
            };
        }

        /// <summary>見た目の書式だけを消し、リンクや校閲情報は残す。</summary>
        public CharFmt ClearLook() => new() { Link = Link, Comments = Comments, Bookmarks = Bookmarks, Ins = Ins, Del = Del, Lang = Lang };
        /// <summary>範囲情報を消し、見た目の書式だけにする。</summary>
        public CharFmt LookOnly() => this with { Link = null, Comments = null, Bookmarks = null, Ins = null, Del = null, Old = null, OldRev = null };
        public CharFmt Meta(CharFmt from) => this with { Link = from.Link, Comments = from.Comments, Bookmarks = from.Bookmarks, Ins = from.Ins, Del = from.Del, Old = from.Old, OldRev = from.OldRev };
    }

    public sealed record TabStop(double Pos, string Kind = "left", string Leader = "none");

    /// <summary>段落書式。null は継承。長さの単位はすべてポイント。</summary>
    public sealed record ParaFmt
    {
        public static readonly ParaFmt Empty = new();
        public string Style { get; init; }
        public string Align { get; init; }       // left center right both distribute
        public double? IndL { get; init; }
        public double? IndR { get; init; }
        public double? First { get; init; }      // 負ならぶら下げ
        public double? Before { get; init; }
        public double? After { get; init; }
        public double? Line { get; init; }       // LineRule=auto なら倍率、それ以外は pt
        public string LineRule { get; init; }    // auto exact atLeast
        public bool? Contextual { get; init; }
        public bool? KeepNext { get; init; }
        public bool? KeepLines { get; init; }
        public bool? PageBreakBefore { get; init; }
        public bool? Widow { get; init; }
        public bool? SnapGrid { get; init; }
        public bool? NoLineNum { get; init; }
        public bool? Kinsoku { get; init; }
        public bool? AutoSpace { get; init; }
        public string Shade { get; init; }
        public Borders Borders { get; init; }
        public TabStop[] Tabs { get; init; }
        public int? Num { get; init; }           // 0 = 番号なし
        public int? Lvl { get; init; }
        public int? Outline { get; init; }       // 0..8, 9 = 本文
        public int? DropCap { get; init; }       // 行数
        public string Region { get; init; }      // 目次・索引など自動生成範囲のフィールドコード
        public string Marks { get; init; }       // 段落位置のブックマーク

        public ParaFmt Over(ParaFmt t)
        {
            if (t == null || ReferenceEquals(t, Empty)) return this;
            if (ReferenceEquals(this, Empty)) return t;
            return new ParaFmt
            {
                Style = t.Style ?? Style,
                Align = t.Align ?? Align,
                IndL = t.IndL ?? IndL,
                IndR = t.IndR ?? IndR,
                First = t.First ?? First,
                Before = t.Before ?? Before,
                After = t.After ?? After,
                Line = t.Line ?? Line,
                LineRule = t.LineRule ?? LineRule,
                Contextual = t.Contextual ?? Contextual,
                KeepNext = t.KeepNext ?? KeepNext,
                KeepLines = t.KeepLines ?? KeepLines,
                PageBreakBefore = t.PageBreakBefore ?? PageBreakBefore,
                Widow = t.Widow ?? Widow,
                SnapGrid = t.SnapGrid ?? SnapGrid,
                NoLineNum = t.NoLineNum ?? NoLineNum,
                Kinsoku = t.Kinsoku ?? Kinsoku,
                AutoSpace = t.AutoSpace ?? AutoSpace,
                Shade = t.Shade ?? Shade,
                Borders = t.Borders ?? Borders,
                Tabs = t.Tabs ?? Tabs,
                Num = t.Num ?? Num,
                Lvl = t.Lvl ?? Lvl,
                Outline = t.Outline ?? Outline,
                DropCap = t.DropCap ?? DropCap,
                Region = t.Region ?? Region,
                Marks = t.Marks ?? Marks
            };
        }
    }

    // ---- 行内オブジェクト（本文中では U+FFFC 1文字として扱う） ----
    public abstract record InlineObj;

    public sealed record Float
    {
        public string Wrap { get; init; } = "square";  // square tight topBottom behind front
        public string HRel { get; init; } = "column";  // page margin column
        public string VRel { get; init; } = "paragraph"; // page margin paragraph
        public double X { get; init; }
        public double Y { get; init; }
        public string HAlign { get; init; }            // left center right
        public string VAlign { get; init; }            // top center bottom
        public double Dist { get; init; } = 9;
        public int Z { get; init; }
    }

    public abstract record DrawObj : InlineObj
    {
        public double W { get; init; }
        public double H { get; init; }
        public double Rot { get; init; }
        public bool FlipH { get; init; }
        public bool FlipV { get; init; }
        public Float Float { get; init; }
        public string Alt { get; init; }
        public string Stroke { get; init; }
        public double StrokeW { get; init; } = 0.75;
        public string Dash { get; init; }
    }

    public sealed record ImageObj : DrawObj
    {
        public byte[] Data { get; init; }
        public string Ext { get; init; } = "png";
        public double CropL { get; init; }
        public double CropT { get; init; }
        public double CropR { get; init; }
        public double CropB { get; init; }
        public double Bright { get; init; }   // -1..1
        public double Contrast { get; init; } // -1..1
        public bool Gray { get; init; }
        public double Opacity { get; init; } = 1;
        public string Frame { get; init; }    // null rounded oval shadow
    }

    public sealed record ShapeObj : DrawObj
    {
        public string Kind { get; init; } = "rect";   // DrawingML の preset 名、ink は自由線
        public string Fill { get; init; }
        public double FillOpacity { get; init; } = 1;
        public string Story { get; init; }            // 文字を持つ場合のストーリーID
        public string Path { get; init; }             // ink: "M x,y L x,y ..."（0..W, 0..H）
        public string VAlign { get; init; } = "top";
        public bool Vertical { get; init; }
        public double Inset { get; init; } = 5;
        public bool Shadow { get; init; }
    }

    public sealed record ChartObj : DrawObj
    {
        public string Kind { get; init; } = "column"; // column bar line pie doughnut area scatter radar（散布図では Cats が X の値）
        public string Title { get; init; }
        public string[] Cats { get; init; } = new string[0];
        public string[] Names { get; init; } = new string[0];
        public double[][] Values { get; init; } = new double[0][];
    }

    public sealed record MathObj : InlineObj { public string Omml { get; init; } public string Src { get; init; } }
    public sealed record FieldObj : InlineObj { public string Code { get; init; } = ""; public string Result { get; init; } = ""; public bool Locked { get; init; } }
    public sealed record NoteRef : InlineObj { public string Id { get; init; } public bool End { get; init; } }
    public sealed record NoteNum : InlineObj { public bool End { get; init; } }
    /// <summary>ルビ・囲い文字・縦中横・組み文字・割注・入力コントロール。</summary>
    public sealed record StackObj : InlineObj { public string Kind { get; init; } public string Text { get; init; } public string Over { get; init; } }
    /// <summary>本文中のフォーム部品（チェックボックス・ドロップダウン・日付・テキスト）。</summary>
    public sealed record FormObj : InlineObj { public string Kind { get; init; } public string Value { get; init; } = ""; public string Title { get; init; } public string[] Items { get; init; } = new string[0]; }
    /// <summary>対応していない要素。元の XML と部品を保持し、保存時に書き戻す。</summary>
    public sealed record OpaqueObj : DrawObj { public string Xml { get; init; } public string Label { get; init; } public RawPart[] Parts { get; init; } = new RawPart[0]; }
    public sealed record RawPart(string RelId, string RelType, string Target, bool External, string ContentType, byte[] Data, RawPart[] Children);

    public sealed class Run
    {
        public const char ObjChar = '￼';
        public readonly string Text;
        public readonly CharFmt F;
        public readonly InlineObj Obj;
        public Run(string text, CharFmt f) { Text = text; F = f ?? CharFmt.Empty; }
        public Run(InlineObj obj, CharFmt f) { Text = "￼"; Obj = obj; F = f ?? CharFmt.Empty; }
        public Run With(CharFmt f) => Obj != null ? new Run(Obj, f) : new Run(Text, f);
        public Run Sub(int a, int b) => Obj != null || (a == 0 && b == Text.Length) ? this : new Run(Text.Substring(a, b - a), F);
    }

    public abstract class Block { }

    public sealed class Paragraph : Block
    {
        public static readonly Run[] NoRuns = new Run[0];
        public readonly Run[] Runs;
        public readonly ParaFmt F;
        public readonly CharFmt MarkF;
        public readonly SectProps Sect; // ここでセクションが終わる
        public readonly int Len;
        public readonly bool HasObj;
        private string _text;
        internal object LayoutCache;    // レイアウト結果（段落が差し替わるまで再利用）

        public Paragraph(Run[] runs = null, ParaFmt f = null, CharFmt mark = null, SectProps sect = null)
        {
            Runs = runs ?? NoRuns; F = f ?? ParaFmt.Empty; MarkF = mark ?? CharFmt.Empty; Sect = sect;
            foreach (var r in Runs) { Len += r.Text.Length; HasObj |= r.Obj != null; }
        }
        public Paragraph(string text, ParaFmt f = null, CharFmt c = null) : this(string.IsNullOrEmpty(text) ? null : new[] { new Run(text, c) }, f, c) { }

        public string Text => _text ??= Runs.Length == 0 ? "" : Runs.Length == 1 ? Runs[0].Text : string.Concat(Runs.Select(r => r.Text));
        public string PlainText
        {
            get
            {
                if (!HasObj) return Text;
                var sb = new StringBuilder();
                foreach (var r in Runs) sb.Append(r.Obj == null ? r.Text : ObjText(r.Obj));
                return sb.ToString();
            }
        }
        public static string ObjText(InlineObj o) => o switch { FieldObj f => f.Result, StackObj s => s.Text, FormObj f => f.Kind == "check" ? (f.Value == "1" ? "☑" : "☐") : f.Value, MathObj m => m.Src ?? "", _ => "" };

        public Paragraph With(Run[] runs) => new(runs, F, MarkF, Sect);
        public Paragraph With(ParaFmt f) => new(Runs, f, MarkF, Sect);
        public Paragraph With(CharFmt mark) => new(Runs, F, mark, Sect);
        public Paragraph With(SectProps s) => new(Runs, F, MarkF, s);

        /// <summary>[a,b) の範囲のランを取り出す。</summary>
        public List<Run> Slice(int a, int b)
        {
            var list = new List<Run>();
            int o = 0;
            foreach (var r in Runs)
            {
                int e = o + r.Text.Length;
                int s = Math.Max(a, o), t = Math.Min(b, e);
                if (s < t) list.Add(r.Sub(s - o, t - o));
                o = e;
                if (o >= b) break;
            }
            return list;
        }

        public static Run[] Merge(IEnumerable<Run> runs)
        {
            var list = new List<Run>();
            foreach (var r in runs)
            {
                if (r.Text.Length == 0) continue;
                if (list.Count > 0 && r.Obj == null && list[list.Count - 1].Obj == null && list[list.Count - 1].F.Equals(r.F))
                    list[list.Count - 1] = new Run(list[list.Count - 1].Text + r.Text, r.F);
                else list.Add(r);
            }
            return list.ToArray();
        }

        public Paragraph Splice(int a, int b, IEnumerable<Run> mid) => With(Merge(Slice(0, a).Concat(mid ?? NoRuns).Concat(Slice(b, Len))));

        public Paragraph MapRuns(int a, int b, Func<Run, Run> f) => a >= b ? this : With(Merge(Slice(0, a).Concat(Slice(a, b).Select(f).Where(r => r != null)).Concat(Slice(b, Len))));

        /// <summary>offset の直前の文字の書式（先頭なら直後）。</summary>
        public CharFmt FmtAt(int off)
        {
            if (Runs.Length == 0) return MarkF;
            int o = 0;
            foreach (var r in Runs) { o += r.Text.Length; if (off <= o) return r.F; }
            return Runs[Runs.Length - 1].F;
        }
        public Run RunAt(int off, out int start)
        {
            int o = 0; start = 0;
            foreach (var r in Runs) { if (off < o + r.Text.Length) { start = o; return r; } o += r.Text.Length; }
            return null;
        }
    }

    public sealed record TableFmt
    {
        public string Style { get; init; }
        public Borders Borders { get; init; }
        public string Align { get; init; }      // left center right
        public double Indent { get; init; }
        public string Layout { get; init; } = "autofit"; // autofit / fixed
        public double? WidthPct { get; init; }
        public double PadL { get; init; } = 5.4;
        public double PadR { get; init; } = 5.4;
        public double PadT { get; init; }
        public double PadB { get; init; }
        public double Spacing { get; init; }
        public bool FirstRow { get; init; } = true;
        public bool LastRow { get; init; }
        public bool FirstCol { get; init; } = true;
        public bool LastCol { get; init; }
        public bool BandH { get; init; } = true;
        public bool BandV { get; init; }
        public string Alt { get; init; }
    }

    public sealed record RowFmt
    {
        public double? Height { get; init; }
        public bool Exact { get; init; }
        public bool Header { get; init; }
        public bool CantSplit { get; init; }
        public Rev Ins { get; init; }
        public Rev Del { get; init; }
    }

    public sealed record CellFmt
    {
        public int Span { get; init; } = 1;
        public int VMerge { get; init; }         // 0 なし / 1 開始 / 2 継続
        public string Shade { get; init; }
        public Borders Borders { get; init; }
        public string VAlign { get; init; }      // top center bottom
        public bool Vertical { get; init; }
        public string Diag { get; init; }        // down / up
    }

    public sealed class Cell
    {
        public readonly CellFmt F; public readonly Block[] Blocks;
        public Cell(Block[] blocks, CellFmt f = null) { Blocks = blocks == null || blocks.Length == 0 ? new Block[] { new Paragraph() } : blocks; F = f ?? new CellFmt(); }
        public Cell With(Block[] b) => new(b, F);
        public Cell With(CellFmt f) => new(Blocks, f);
    }

    public sealed class Row
    {
        public readonly RowFmt F; public readonly Cell[] Cells;
        public Row(Cell[] cells, RowFmt f = null) { Cells = cells; F = f ?? new RowFmt(); }
        public Row With(Cell[] c) => new(c, F);
        public Row With(RowFmt f) => new(Cells, f);
    }

    public sealed class Table : Block
    {
        public readonly TableFmt F; public readonly double[] Grid; public readonly Row[] Rows;
        public Table(Row[] rows, double[] grid, TableFmt f = null) { Rows = rows; Grid = grid; F = f ?? new TableFmt(); }
        public Table With(Row[] r) => new(r, Grid, F);
        public Table With(double[] g) => new(Rows, g, F);
        public Table With(TableFmt f) => new(Rows, Grid, f);
        /// <summary>セル (r,c) の開始グリッド列。</summary>
        public int GridCol(int r, int c) { int g = 0; for (int i = 0; i < c; i++) g += Rows[r].Cells[i].F.Span; return g; }
        public int CellAtGrid(int r, int g) { int x = 0; var cs = Rows[r].Cells; for (int i = 0; i < cs.Length; i++) { if (g < x + cs[i].F.Span) return i; x += cs[i].F.Span; } return -1; }
    }

    public sealed record SectProps
    {
        public double W { get; init; } = 595.3;
        public double H { get; init; } = 841.9;
        public bool Landscape { get; init; }
        public double Top { get; init; } = 99.25;
        public double Bottom { get; init; } = 85.05;
        public double Left { get; init; } = 85.05;
        public double Right { get; init; } = 85.05;
        public double Gutter { get; init; }
        public double HeaderDist { get; init; } = 42.55;
        public double FooterDist { get; init; } = 49.6;
        public string Type { get; init; } = "nextPage"; // nextPage continuous evenPage oddPage nextColumn
        public int Cols { get; init; } = 1;
        public double ColGap { get; init; } = 21.25;
        public bool ColLine { get; init; }
        public double[] ColW { get; init; }
        public bool Vertical { get; init; }
        public double GridPitch { get; init; } = 18;   // 0 = 行グリッドなし
        public int GridChars { get; init; }            // 原稿用紙など 1行の字数（0 = 指定なし）
        public string Manuscript { get; init; }        // grid / lines / frame（原稿用紙）
        public bool TitlePg { get; init; }
        public string HdrDef { get; init; }
        public string HdrFirst { get; init; }
        public string HdrEven { get; init; }
        public string FtrDef { get; init; }
        public string FtrFirst { get; init; }
        public string FtrEven { get; init; }
        public int? PageStart { get; init; }
        public string PageFmt { get; init; } = "decimal";
        public Borders PageBorders { get; init; }
        public string VAlign { get; init; }            // top center bottom both
        public int LineNum { get; init; }              // 間隔（0 = なし）
        public string LineNumRestart { get; init; } = "newPage"; // newPage newSection continuous
        public string FnFmt { get; init; } = "decimal";
        public string EnFmt { get; init; } = "lowerRoman";
        public string FnRestart { get; init; } = "continuous"; // continuous eachPage eachSect
    }

    public sealed record Comment(string Id, string Author, DateTime Date, string Text, bool Done = false, string Parent = null);

    public sealed record Source
    {
        public string Tag { get; init; } = "";
        public string Type { get; init; } = "Book";
        public string Author { get; init; } = "";
        public string Title { get; init; } = "";
        public string Year { get; init; } = "";
        public string Publisher { get; init; } = "";
        public string City { get; init; } = "";
        public string Url { get; init; } = "";
    }

    public sealed record Theme
    {
        public string Name { get; init; } = "Office";
        public string MajorLatin { get; init; } = "游ゴシック Light";
        public string MajorEA { get; init; } = "游ゴシック Light";
        public string MinorLatin { get; init; } = "游明朝";
        public string MinorEA { get; init; } = "游明朝";
        // dk1 lt1 dk2 lt2 accent1..6 hlink folHlink
        public string Colors { get; init; } = "000000,FFFFFF,44546A,E7E6E6,4472C4,ED7D31,A5A5A5,FFC000,5B9BD5,70AD47,0563C1,954F72";
        public static readonly string[] Keys = { "dk1", "lt1", "dk2", "lt2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink" };

        public string FontName(string f) => f switch { "+majorL" => MajorLatin, "+majorE" => MajorEA, "+minorL" => MinorLatin, "+minorE" => MinorEA, _ => f };

        /// <summary>"accent1" "accent1:-25" "FF0000" を 16 進 6 桁にする。auto/null は null。</summary>
        public string Hex(string c)
        {
            if (string.IsNullOrEmpty(c) || c == "auto" || c == "none") return null;
            int colon = c.IndexOf(':');
            string key = colon > 0 ? c.Substring(0, colon) : c;
            int i = Array.IndexOf(Keys, key switch { "text1" or "tx1" or "dark1" => "dk1", "background1" or "bg1" or "light1" => "lt1", "text2" or "tx2" or "dark2" => "dk2", "background2" or "bg2" or "light2" => "lt2", "hyperlink" => "hlink", "followedHyperlink" => "folHlink", _ => key });
            if (i < 0) return key.Length == 6 ? key : null;
            string hex = Colors.Split(',')[i];
            return colon > 0 && double.TryParse(c.Substring(colon + 1), out double pct) ? Mix(hex, pct / 100) : hex;
        }
        /// <summary>pct &gt; 0 は白へ、&lt; 0 は黒へ寄せる。</summary>
        public static string Mix(string hex, double pct)
        {
            int v = Convert.ToInt32(hex, 16);
            int f(int x) => (int)Math.Round(pct >= 0 ? x + (255 - x) * pct : x * (1 + pct));
            return $"{f((v >> 16) & 255):X2}{f((v >> 8) & 255):X2}{f(v & 255):X2}";
        }
    }

    public sealed record DocSettings
    {
        public bool EvenOdd { get; init; }
        public double DefaultTab { get; init; } = 42;
        public string PageColor { get; init; }
        public string Watermark { get; init; }         // 文字の透かし
        public string WatermarkColor { get; init; } = "C0C0C0";
        public bool WatermarkDiag { get; init; } = true;
        public byte[] WatermarkImg { get; init; }
        public bool Track { get; init; }
        public string Protect { get; init; }           // readOnly comments trackedChanges forms
        public string ProtectHash { get; init; }       // パスワード照合用（salt:hash）
        public bool Hyphenate { get; init; }
        public bool MirrorMargins { get; init; }
        public string Title { get; init; } = "";
        public string Subject { get; init; } = "";
        public string Author { get; init; } = "";
        public string Keywords { get; init; } = "";
        public string Category { get; init; } = "";
        public string Notes { get; init; } = "";
        public string Company { get; init; } = "";
        public string LastBy { get; init; } = "";
        public int Revision { get; init; } = 1;
        public DateTime Created { get; init; } = DateTime.Now;
        public DateTime Modified { get; init; } = DateTime.Now;
        public string BibStyle { get; init; } = "APA";
    }

    public sealed class Doc
    {
        public const string Main = "main";
        public Dictionary<string, Story> Stories { get; private set; } = new();
        public StyleSheet Styles { get; private set; }
        public Numbering Nums { get; private set; }
        public SectProps LastSect { get; private set; } = new();
        public Theme Theme { get; private set; } = new();
        public DocSettings Set { get; private set; } = new();
        public Comment[] Comments { get; private set; } = new Comment[0];
        public Source[] Sources { get; private set; } = new Source[0];
        private SectProps[] _sects; private int[] _sectEnds;

        private Doc() { }
        public static Doc New()
        {
            var d = new Doc { Styles = StyleSheet.CreateDefault(), Nums = Numbering.Empty };
            d.Stories[Main] = new Story(new Block[] { new Paragraph() });
            return d;
        }
        private Doc Copy() { var d = (Doc)MemberwiseClone(); d._sects = null; return d; }
        public Doc With(string id, Story s)
        {
            var d = Copy(); d.Stories = new Dictionary<string, Story>(Stories);
            if (s == null) d.Stories.Remove(id); else d.Stories[id] = s;
            return d;
        }
        public Doc With(StyleSheet s) { var d = Copy(); d.Styles = s; return d; }
        public Doc With(Numbering n) { var d = Copy(); d.Nums = n; return d; }
        public Doc With(SectProps s) { var d = Copy(); d.LastSect = s; return d; }
        public Doc With(Theme t) { var d = Copy(); d.Theme = t; d.Styles = Styles.Fresh(); return d; }
        public Doc With(DocSettings s) { var d = Copy(); d.Set = s; return d; }
        public Doc With(Comment[] c) { var d = Copy(); d.Comments = c; return d; }
        public Doc With(Source[] s) { var d = Copy(); d.Sources = s; return d; }

        public Story Body => Stories[Main];
        public Story this[string id] => Stories.TryGetValue(id, out var s) ? s : null;
        public string NewId(string prefix) { int i = 1; while (Stories.ContainsKey(prefix + i)) i++; return prefix + i; }

        private void BuildSects()
        {
            if (_sects != null) return;
            var l = new List<SectProps>(); var e = new List<int>();
            var bl = Body.Blocks;
            for (int i = 0; i < bl.Length; i++) if (bl[i] is Paragraph { Sect: { } s }) { l.Add(s); e.Add(i); }
            l.Add(LastSect); e.Add(bl.Length - 1);
            _sectEnds = e.ToArray(); _sects = l.ToArray();
        }
        public SectProps[] Sects { get { BuildSects(); return _sects; } }
        /// <summary>各セクションの最後のブロック番号。</summary>
        public int[] SectEnds { get { BuildSects(); return _sectEnds; } }
        public int SectOfBlock(int b) { BuildSects(); for (int i = 0; i < _sectEnds.Length; i++) if (b <= _sectEnds[i]) return i; return _sects.Length - 1; }
        public Doc WithSect(int i, SectProps s)
        {
            BuildSects();
            if (i == _sects.Length - 1) return With(s);
            var b = (Block[])Body.Blocks.Clone();
            b[_sectEnds[i]] = ((Paragraph)b[_sectEnds[i]]).With(s);
            return With(Main, new Story(b));
        }
    }
}
