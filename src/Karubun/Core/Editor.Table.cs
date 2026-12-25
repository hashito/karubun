using System.Globalization;

namespace Karubun.Core
{
    public sealed partial class Editor
    {
        public CellRef TableCell => CellSel(out var a, out _) ? a : Ref.Cell;
        public bool InTable => Ref.Cell != null;

        public static Table MakeTable(int rows, int cols, double width, string style = "TableGrid")
        {
            var g = Enumerable.Repeat(width / cols, cols).ToArray();
            return new Table(Enumerable.Range(0, rows).Select(_ => new Row(Enumerable.Range(0, cols).Select(_ => new Cell(null)).ToArray())).ToArray(), g, new TableFmt { Style = style });
        }
        public void InsertTable(int rows, int cols, double width)
        {
            var (d, p) = Deleted(); var st = d[StoryId]; var t = MakeTable(rows, cols, width);
            var f = st.Flat[p.P]; var list = new List<Block>();
            if (p.O > 0) list.Add(new Paragraph(f.P.Slice(0, p.O).ToArray(), f.P.F, f.P.MarkF));
            int first = p.P + list.Count; list.Add(t); list.Add(new Paragraph(f.P.Slice(p.O, f.P.Len).ToArray(), f.P.F, f.P.MarkF, f.P.Sect));
            Commit(d.With(StoryId, st.Update(f.Cell, bl => Story.Splice(bl, f.Idx, 1, list))), new Pos(first, 0), L.T("insert_table"));
        }

        private void EditTable(Func<Table, Table> f, string action, int? r = null, int? g = null, Pos? keep = null)
        {
            var c = TableCell; if (c == null) return; var nt = f(c.T);
            var ns = Story.UpdateTable(c, _ => nt == null || nt.Rows.Length == 0 ? null : nt);
            if (nt == null || nt.Rows.Length == 0) { Commit(Doc.With(StoryId, ns), ns.Clamp(new Pos(FirstOf(c), 0)), action); return; }
            if (keep != null) { Commit(Doc.With(StoryId, ns), Caret, action, null, Anchor); return; }
            int rr = Math.Min(r ?? c.R, nt.Rows.Length - 1); int cc = Math.Max(0, nt.CellAtGrid(rr, Math.Min(g ?? c.T.GridCol(c.R, c.C), nt.Grid.Length - 1)));
            int n = FirstOf(c); for (int i = 0; i < rr; i++) n += nt.Rows[i].Cells.Sum(x => Story.CountParas(x.Blocks)); for (int i = 0; i < cc; i++) n += Story.CountParas(nt.Rows[rr].Cells[i].Blocks);
            Commit(Doc.With(StoryId, ns), new Pos(n, 0), action);
        }
        private int FirstOf(CellRef c) { var f = Story.Flat; int i = c.First; while (i > 0) { var x = f[i - 1].Cell; while (x != null && x.T != c.T) x = x.Parent; if (x == null) break; i--; } return i; }
        private int LastOf(CellRef c) { var f = Story.Flat; int i = c.Last; while (i + 1 < f.Length) { var x = f[i + 1].Cell; while (x != null && x.T != c.T) x = x.Parent; if (x == null) break; i++; } return i; }
        private void SelRect(out int r0, out int r1, out int g0, out int g1)
        {
            if (CellSel(out var a, out var b)) { Story.Rect(a, b, out r0, out r1, out g0, out g1); return; }
            var c = Ref.Cell; r0 = r1 = c.R; g0 = c.T.GridCol(c.R, c.C); g1 = g0 + c.Cell.F.Span - 1;
        }

        public void InsertRows(bool below)
        {
            if (!InTable) return; SelRect(out int r0, out int r1, out _, out _); int n = r1 - r0 + 1, at = below ? r1 + 1 : r0;
            EditTable(t =>
            {
                var src = t.Rows[below ? r1 : r0];
                var nr = new Row(src.Cells.Select((c, i) => new Cell(new Block[] { Blank(c) }, c.F with { VMerge = Continues(t, at, t.GridCol(below ? r1 : r0, i)) ? 2 : 0 })).ToArray(), src.F with { Header = false, Ins = Track ? NewRev() : null });
                var l = t.Rows.ToList(); for (int i = 0; i < n; i++) l.Insert(at, nr); return t.With(l.ToArray());
            }, L.T("insert_row"), at);
        }
        private static Paragraph Blank(Cell c) { var p = c.Blocks.OfType<Paragraph>().First(); return new Paragraph(Paragraph.NoRuns, p.F with { Marks = null }, p.Len > 0 ? p.Runs[0].F.LookOnly() : p.MarkF); }
        private static bool Continues(Table t, int at, int g) { if (at >= t.Rows.Length) return false; int c = t.CellAtGrid(at, g); return c >= 0 && t.Rows[at].Cells[c].F.VMerge == 2; }
        public void InsertCols(bool right)
        {
            if (!InTable) return; SelRect(out _, out _, out int g0, out int g1); int n = g1 - g0 + 1, at = right ? g1 + 1 : g0;
            EditTable(t =>
            {
                double total = t.Grid.Sum(); var g = t.Grid.ToList(); double w = t.Grid[right ? g1 : g0]; for (int i = 0; i < n; i++) g.Insert(at, w); double k = total / g.Sum();
                var rows = t.Rows.Select((r, ri) =>
                {
                    var cells = new List<Cell>(); int x = 0; bool done = false;
                    foreach (var c in r.Cells)
                    {
                        if (!done && x == at) { add(c); done = true; }
                        if (!done && x < at && at < x + c.F.Span) { cells.Add(c.With(c.F with { Span = c.F.Span + n })); done = true; } else cells.Add(c);
                        x += c.F.Span;
                    }
                    if (!done) add(r.Cells[r.Cells.Length - 1]);
                    void add(Cell like) { for (int i = 0; i < n; i++) cells.Add(new Cell(new Block[] { Blank(like) }, like.F with { Span = 1, VMerge = 0 })); }
                    return r.With(cells.ToArray());
                }).ToArray();
                return new Table(rows, g.Select(v => v * k).ToArray(), t.F);
            }, L.T("insert_column"), null, at);
        }
        public void DeleteRows()
        {
            if (!InTable) return; SelRect(out int r0, out int r1, out _, out _);
            if (Track) { var rv = NewRev(); EditTable(t => t.With(t.Rows.Select((r, i) => i >= r0 && i <= r1 ? r.With(r.F with { Del = rv }) : r).ToArray()), L.T("delete_row")); return; }
            EditTable(t =>
            {
                var l = t.Rows.Where((_, i) => i < r0 || i > r1).ToArray();
                // 縦結合の先頭を消したら次の行を先頭にする
                if (r0 < l.Length) l[r0] = l[r0].With(l[r0].Cells.Select((c, i) => c.F.VMerge == 2 && !(r0 > 0 && t.CellAtGrid(r0 - 1, t.GridCol(r1 + 1, i)) is >= 0 and int u && t.Rows[r0 - 1].Cells[u].F.VMerge > 0) ? c.With(c.F with { VMerge = 1 }) : c).ToArray());
                return t.With(l);
            }, L.T("delete_row"), r0);
        }
        public void DeleteCols()
        {
            if (!InTable) return; SelRect(out _, out _, out int g0, out int g1);
            EditTable(t =>
            {
                if (g1 - g0 + 1 >= t.Grid.Length) return null;
                var rows = t.Rows.Select(r => { int x = 0; var l = new List<Cell>(); foreach (var c in r.Cells) { int cut = Math.Max(0, Math.Min(x + c.F.Span - 1, g1) - Math.Max(x, g0) + 1); if (cut < c.F.Span) l.Add(cut == 0 ? c : c.With(c.F with { Span = c.F.Span - cut })); x += c.F.Span; } return r.With(l.ToArray()); }).Where(r => r.Cells.Length > 0).ToArray();
                return new Table(rows, t.Grid.Where((_, i) => i < g0 || i > g1).ToArray(), t.F);
            }, L.T("delete_column"), null, g0);
        }
        public void DeleteTable() { var c = TableCell; if (c == null) return; int first = FirstOf(c); var s = Story.UpdateTable(c, _ => null); Commit(Doc.With(StoryId, s), s.Clamp(new Pos(first, 0)), L.T("delete_table")); }
        public void DeleteCells(bool up)
        {
            if (!InTable) return; SelRect(out int r0, out int r1, out int g0, out int g1);
            EditTable(t =>
            {
                if (up)
                {
                    var rows = t.Rows.Select(r => (Cell[])r.Cells.Clone()).ToArray(); int n = r1 - r0 + 1;
                    for (int r = r0; r < rows.Length; r++) for (int c = 0; c < rows[r].Length; c++) { int g = t.GridCol(r, c); if (g < g0 || g > g1) continue; int src = r + n; int sc = src < t.Rows.Length ? t.CellAtGrid(src, g) : -1; rows[r][c] = sc >= 0 ? t.Rows[src].Cells[sc] : new Cell(new Block[] { Blank(rows[r][c]) }, rows[r][c].F with { VMerge = 0 }); }
                    return t.With(rows.Select((c, i) => t.Rows[i].With(c)).ToArray());
                }
                return t.With(t.Rows.Select((r, i) => i < r0 || i > r1 ? r : r.With(r.Cells.Where((_, c) => { int g = t.GridCol(i, c); return g < g0 || g > g1; }).ToArray())).Where(r => r.Cells.Length > 0).ToArray());
            }, L.T("delete_cell"));
        }
        public void InsertCells(bool down)
        {
            if (!InTable) return; SelRect(out int r0, out int r1, out int g0, out int g1);
            EditTable(t =>
            {
                if (!down) return t.With(t.Rows.Select((r, i) => { if (i < r0 || i > r1) return r; int c = t.CellAtGrid(i, g0); var l = r.Cells.ToList(); for (int k = g0; k <= g1; k++) l.Insert(c, new Cell(new Block[] { Blank(r.Cells[c]) })); return r.With(l.ToArray()); }).ToArray()).With(t.Grid.Concat(Enumerable.Repeat(t.Grid[g0], g1 - g0 + 1)).ToArray());
                int n = r1 - r0 + 1; var rows = t.Rows.Concat(Enumerable.Range(0, n).Select(_ => new Row(t.Rows[t.Rows.Length - 1].Cells.Select(c => new Cell(new Block[] { Blank(c) }, c.F with { VMerge = 0 })).ToArray()))).ToArray(); var src = t.With(rows);
                return t.With(rows.Select((r, i) => i < r0 ? r : r.With(r.Cells.Select((c, k) => { int g = src.GridCol(i, k); if (g < g0 || g > g1) return c; if (i < r0 + n) return new Cell(new Block[] { Blank(c) }, c.F with { VMerge = 0 }); int sc = src.CellAtGrid(i - n, g); return sc < 0 ? c : src.Rows[i - n].Cells[sc]; }).ToArray())).ToArray());
            }, L.T("insert_cell"));
        }

        public void MergeCells()
        {
            if (!CellSel(out _, out _)) return; SelRect(out int r0, out int r1, out int g0, out int g1); MergeRect(r0, r1, g0, g1);
        }
        /// <summary>カーソルのある表で、行 r0..r1・グリッド列 g0..g1 のセルを 1 つにまとめる。</summary>
        public void MergeRect(int r0, int r1, int g0, int g1)
        {
            if (!InTable) return;
            EditTable(t =>
            {
                var blocks = new List<Block>(); var rows = (Row[])t.Rows.Clone(); int span = 0;
                for (int r = r0; r <= r1; r++) foreach (var (c, i) in t.Rows[r].Cells.Select((c, i) => (c, i))) { int g = t.GridCol(r, i); if (g < g0 || g > g1) continue; if (c.F.VMerge != 2 && !(c.Blocks.Length == 1 && c.Blocks[0] is Paragraph { Len: 0 })) blocks.AddRange(c.Blocks); }
                for (int r = r0; r <= r1; r++)
                {
                    var l = new List<Cell>(); CellFmt first = null; span = 0; int at = -1;
                    for (int i = 0; i < t.Rows[r].Cells.Length; i++) { int g = t.GridCol(r, i); var c = t.Rows[r].Cells[i]; if (g >= g0 && g <= g1) { if (first == null) { first = c.F; at = l.Count; } span += c.F.Span; } else l.Add(c); }
                    if (first == null) continue;
                    l.Insert(at, new Cell(r == r0 ? blocks.ToArray() : null, first with { Span = span, VMerge = r1 == r0 ? 0 : r == r0 ? 1 : 2 })); rows[r] = rows[r].With(l.ToArray());
                }
                return t.With(rows);
            }, L.T("merge_cells"), r0, g0);
        }
        /// <summary>カーソルのある表で、セル (行, セル番号) の指定した辺に罫線を付ける（罫線を引くペン）。</summary>
        public void EdgeBorders(IEnumerable<(int R, int C, string Side)> edges, Border b)
        {
            var l = edges.ToList(); if (!InTable || l.Count == 0) return;
            EditTable(t => t.With(t.Rows.Select((r, i) => r.With(r.Cells.Select((c, k) =>
            {
                var o = c.F.Borders ?? new Borders(); bool hit = false; foreach (var e in l.Where(e => e.R == i && e.C == k)) { hit = true; o = e.Side switch { "top" => o with { Top = b }, "bottom" => o with { Bottom = b }, "left" => o with { Left = b }, _ => o with { Right = b } }; }
                return hit ? c.With(c.F with { Borders = o }) : c;
            }).ToArray())).ToArray()), b.Visible ? L.T("draw_border") : L.T("delete_border"), null, null, Caret);
        }
        public void SplitCell(int rows, int cols)
        {
            if (!InTable) return; var cr = Ref.Cell; int r0 = cr.R; int g0 = cr.T.GridCol(cr.R, cr.C); var cell = cr.Cell;
            EditTable(t =>
            {
                // 縦結合の解除
                if (cell.F.VMerge == 1 && rows > 1 && cols == 1)
                    return t.With(t.Rows.Select((r, i) => i < r0 ? r : r.With(r.Cells.Select((c, k) => t.GridCol(i, k) == g0 && Contig(t, r0, i, g0) ? c.With(c.F with { VMerge = 0 }) : c).ToArray())).ToArray());
                int span = cell.F.Span; var grid = t.Grid.ToList(); var tr = t.Rows.Select(r => r.Cells.ToList()).ToList();
                if (cols > 1 && span < cols)
                {
                    int add = cols - span; double w = t.Grid.Skip(g0).Take(span).Sum();
                    for (int r = 0; r < tr.Count; r++) { int c = t.CellAtGrid(r, g0); if (c >= 0) tr[r][c] = tr[r][c].With(tr[r][c].F with { Span = tr[r][c].F.Span + add }); }
                    grid.RemoveRange(g0, span); grid.InsertRange(g0, Enumerable.Repeat(w / cols, cols)); span = cols;
                }
                var target = tr[r0][cr.C]; int each = span / Math.Max(1, cols);
                tr[r0].RemoveAt(cr.C);
                for (int i = 0; i < cols; i++) tr[r0].Insert(cr.C + i, new Cell(i == 0 ? target.Blocks : new Block[] { Blank(target) }, target.F with { Span = i == cols - 1 ? span - each * (cols - 1) : each }));
                var outRows = tr.Select((c, i) => t.Rows[i].With(c.ToArray())).ToList();
                for (int k = 1; k < rows; k++)
                    outRows.Insert(r0 + k, new Row(tr[r0].Select((c, i) => i >= cr.C && i < cr.C + cols ? new Cell(new Block[] { Blank(c) }, c.F with { VMerge = 0 }) : new Cell(null, c.F with { VMerge = 2 })).ToArray(), t.Rows[r0].F));
                if (rows > 1) outRows[r0] = outRows[r0].With(outRows[r0].Cells.Select((c, i) => i >= cr.C && i < cr.C + cols ? c : c.With(c.F with { VMerge = c.F.VMerge == 2 ? 2 : 1 })).ToArray());
                return new Table(outRows.ToArray(), grid.ToArray(), t.F);
            }, L.T("split_cells"));
        }
        private static bool Contig(Table t, int r0, int r, int g) { for (int i = r0 + 1; i <= r; i++) { int c = t.CellAtGrid(i, g); if (c < 0 || t.Rows[i].Cells[c].F.VMerge != 2) return false; } return true; }

        public void SplitTable()
        {
            var c = TableCell; if (c == null || c.R == 0) return; int first = FirstOf(c); var t = c.T; int at = c.R;
            var s = Story.Update(c.Parent, bl => Story.Splice(bl, c.BlockIdx, 1, new Block[] { t.With(t.Rows.Take(at).ToArray()), new Paragraph(), t.With(t.Rows.Skip(at).ToArray()) }));
            Commit(Doc.With(StoryId, s), new Pos(first + t.Rows.Take(at).Sum(r => r.Cells.Sum(x => Story.CountParas(x.Blocks))), 0), L.T("split_table"));
        }
        public void MoveRow(int dir)
        {
            SelRect(out int r0, out int r1, out _, out _); var c = TableCell; if (dir < 0 ? r0 == 0 : r1 >= c.T.Rows.Length - 1) return;
            EditTable(t => { var l = t.Rows.ToList(); int o = dir < 0 ? r0 - 1 : r1 + 1; var x = l[o]; l.RemoveAt(o); l.Insert(dir < 0 ? r1 : r0, x); return t.With(l.ToArray()); }, L.T("move_row"), r0 + dir);
        }

        public void CellFmtSel(Func<CellFmt, CellFmt> f, string action = null)
        {
            action ??= L.T("cell_format");
            if (!InTable) return; var sel = new HashSet<(int, int)>(SelCells().Select(c => (c.R, c.C)));
            EditTable(t => t.With(t.Rows.Select((r, i) => r.With(r.Cells.Select((c, k) => sel.Contains((i, k)) ? c.With(f(c.F)) : c).ToArray())).ToArray()), action, null, null, Caret);
        }
        public void RowFmtSel(Func<RowFmt, RowFmt> f, string action = null) { action ??= L.T("row_format"); if (!InTable) return; SelRect(out int r0, out int r1, out _, out _); EditTable(t => t.With(t.Rows.Select((r, i) => i >= r0 && i <= r1 ? r.With(f(r.F)) : r).ToArray()), action, null, null, Caret); }
        public void TableFmtSet(Func<TableFmt, TableFmt> f, string action = null) { action ??= L.T("table_format"); EditTable(t => t.With(f(t.F)), action, null, null, Caret); }
        /// <summary>選択セルの罫線。which: all box inside top bottom left right none insideH insideV</summary>
        public void CellBorders(string which, Border b)
        {
            if (!InTable) return; SelRect(out int r0, out int r1, out int g0, out int g1); var sel = new HashSet<(int, int)>(SelCells().Select(c => (c.R, c.C)));
            EditTable(t => t.With(t.Rows.Select((r, i) => r.With(r.Cells.Select((c, k) =>
            {
                if (!sel.Contains((i, k))) return c; int g = t.GridCol(i, k); bool T = i == r0, B = i == r1, L = g <= g0, R = g + c.F.Span - 1 >= g1; var o = c.F.Borders ?? new Borders(); var bb = which == "none" ? Border.None : b;
                bool all = which is "all" or "none", box = which == "box", ins = which == "inside";
                if (all || (box && T) || (which == "top" && T) || ((ins || which == "insideH") && !T)) o = o with { Top = bb };
                if (all || (box && B) || (which == "bottom" && B) || ((ins || which == "insideH") && !B)) o = o with { Bottom = bb };
                if (all || (box && L) || (which == "left" && L) || ((ins || which == "insideV") && !L)) o = o with { Left = bb };
                if (all || (box && R) || (which == "right" && R) || ((ins || which == "insideV") && !R)) o = o with { Right = bb };
                return c.With(c.F with { Borders = o });
            }).ToArray())).ToArray()), L.T("borders"), null, null, Caret);
        }
        public void SetColWidth(double w) { if (!InTable) return; SelRect(out _, out _, out int g0, out int g1); EditTable(t => t.With(t.Grid.Select((x, i) => i >= g0 && i <= g1 ? Math.Max(8, w) : x).ToArray()), L.T("column_width"), null, null, Caret); }
        public void SetGrid(CellRef c, double[] g, string key = null) { var s = Story.UpdateTable(c, t => ((Table)t).With(g)); Commit(Doc.With(StoryId, s), Caret, L.T("column_width"), key, Anchor); }
        public void SetRowHeight(CellRef c, int r, double h) { var s = Story.UpdateTable(c, t => ((Table)t).With(t.Rows.Select((x, i) => i == r ? x.With(x.F with { Height = h }) : x).ToArray())); Commit(Doc.With(StoryId, s), Caret, L.T("row_height"), null, Anchor); }
        public void Distribute(bool rows, double h = 0)
        {
            if (!InTable) return; SelRect(out int r0, out int r1, out int g0, out int g1); if (!CellSel(out _, out _)) { r0 = g0 = 0; r1 = TableCell.T.Rows.Length - 1; g1 = TableCell.T.Grid.Length - 1; }
            if (rows) EditTable(t => t.With(t.Rows.Select((r, i) => i >= r0 && i <= r1 ? r.With(r.F with { Height = h }) : r).ToArray()), L.T("distribute_heights"), null, null, Caret);
            else EditTable(t => { double avg = t.Grid.Skip(g0).Take(g1 - g0 + 1).Average(); return t.With(t.Grid.Select((x, i) => i >= g0 && i <= g1 ? avg : x).ToArray()); }, L.T("distribute_widths"), null, null, Caret);
        }
        public void FitTable(double width) => EditTable(t => { double k = width / t.Grid.Sum(); return t.With(t.Grid.Select(x => x * k).ToArray()); }, L.T("fit_to_window"), null, null, Caret);

        public void SortTable(bool desc, string kind, bool header)
        {
            var c = TableCell; if (c == null) return; int g = c.T.GridCol(c.R, c.C); SelRect(out int r0, out int r1, out _, out _); if (r0 == r1) { r0 = 0; r1 = c.T.Rows.Length - 1; }
            if (header && r0 == 0) r0 = 1;
            EditTable(t => { string key(Row r) { int x = 0; foreach (var cell in r.Cells) { if (g < x + cell.F.Span) return CellText(cell); x += cell.F.Span; } return ""; } return t.With(t.Rows.Take(r0).Concat(SortBy(t.Rows.Skip(r0).Take(r1 - r0 + 1), key, desc, kind)).Concat(t.Rows.Skip(r1 + 1)).ToArray()); }, L.T("sort"));
        }
        public static string CellText(Cell c) => string.Join("\n", c.Blocks.OfType<Paragraph>().Select(p => p.PlainText));

        /// <summary>表の計算式。例: =SUM(ABOVE) =AVERAGE(LEFT) =A1*B2 =SUM(A1:B3)</summary>
        public static string Eval(string expr, CellRef cr)
        {
            var t = cr.T; expr = expr.Trim().TrimStart('=');
            string fmt = null; int hash = expr.IndexOf("\\#", StringComparison.Ordinal); if (hash >= 0) { fmt = expr.Substring(hash + 2).Trim().Trim('"'); expr = expr.Substring(0, hash).Trim(); }
            double? val(int r, int g) { if (r < 0 || r >= t.Rows.Length) return null; int c = t.CellAtGrid(r, g); if (c < 0) return null; var s = Width(CellText(t.Rows[r].Cells[c]), false).Replace(",", "").Trim('\\', '¥', '$', ' ', '%'); return double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out double v) ? v : null; }
            int gr = t.GridCol(cr.R, cr.C); int i = 0;
            List<double> range(string a)
            {
                var l = new List<double>(); void add(double? v) { if (v != null) l.Add(v.Value); }
                switch (a.ToUpperInvariant())
                {
                    case "ABOVE": for (int r = 0; r < cr.R; r++) add(val(r, gr)); return l;
                    case "BELOW": for (int r = cr.R + 1; r < t.Rows.Length; r++) add(val(r, gr)); return l;
                    case "LEFT": for (int g = 0; g < gr; g++) add(val(cr.R, g)); return l;
                    case "RIGHT": for (int g = gr + 1; g < t.Grid.Length; g++) add(val(cr.R, g)); return l;
                }
                var m = System.Text.RegularExpressions.Regex.Match(a.ToUpperInvariant(), @"^([A-Z])(\d+)(?::([A-Z])(\d+))?$"); if (!m.Success) throw new FormatException();
                int c0 = m.Groups[1].Value[0] - 'A', r0 = int.Parse(m.Groups[2].Value) - 1, c1 = m.Groups[3].Success ? m.Groups[3].Value[0] - 'A' : c0, r1 = m.Groups[4].Success ? int.Parse(m.Groups[4].Value) - 1 : r0;
                for (int r = Math.Min(r0, r1); r <= Math.Max(r0, r1); r++) for (int c = Math.Min(c0, c1); c <= Math.Max(c0, c1); c++) add(val(r, c)); return l;
            }
            void ws() { while (i < expr.Length && char.IsWhiteSpace(expr[i])) i++; }
            double cmp() { double a = sum(); ws(); if (i < expr.Length && "<>=".IndexOf(expr[i]) >= 0) { string op = expr[i++].ToString(); if (i < expr.Length && (expr[i] == '=' || expr[i] == '>')) op += expr[i++]; double b = sum(); return op switch { "<" => a < b, ">" => a > b, "=" => a == b, "<=" => a <= b, ">=" => a >= b, "<>" => a != b, _ => false } ? 1 : 0; } return a; }
            double sum() { double v = mul(); for (; ; ) { ws(); if (i < expr.Length && expr[i] == '+') { i++; v += mul(); } else if (i < expr.Length && expr[i] == '-') { i++; v -= mul(); } else return v; } }
            double mul() { double v = pow(); for (; ; ) { ws(); if (i < expr.Length && expr[i] == '*') { i++; v *= pow(); } else if (i < expr.Length && expr[i] == '/') { i++; v /= pow(); } else return v; } }
            double pow() { double v = atom(); ws(); if (i < expr.Length && expr[i] == '^') { i++; v = Math.Pow(v, pow()); } while (i < expr.Length && expr[i] == '%') { i++; v /= 100; } return v; }
            double atom()
            {
                ws(); if (i >= expr.Length) throw new FormatException(); if (expr[i] == '(') { i++; double v = cmp(); ws(); if (i >= expr.Length || expr[i++] != ')') throw new FormatException(); return v; }
                if (expr[i] == '-') { i++; return -atom(); }
                int s = i; while (i < expr.Length && (char.IsLetterOrDigit(expr[i]) || expr[i] == '.')) i++; string w = expr.Substring(s, i - s);
                if (double.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out double n)) return n; ws();
                if (i < expr.Length && expr[i] == '(')
                {
                    i++; var args = new List<double>(); string fn = w.ToUpperInvariant();
                    for (; ; ) { ws(); int q = i; while (i < expr.Length && (char.IsLetterOrDigit(expr[i]) || expr[i] == ':')) i++; string a = expr.Substring(q, i - q); ws(); bool isRange = a.Length > 0 && i < expr.Length && (expr[i] == ',' || expr[i] == ')') && !double.TryParse(a, out _); if (isRange) args.AddRange(range(a)); else { i = q; args.Add(cmp()); } ws(); if (i >= expr.Length) throw new FormatException(); if (expr[i++] == ')') break; }
                    return fn switch { "SUM" => args.Sum(), "AVERAGE" => args.Count == 0 ? 0 : args.Average(), "COUNT" => args.Count, "MAX" => args.Count == 0 ? 0 : args.Max(), "MIN" => args.Count == 0 ? 0 : args.Min(), "PRODUCT" => args.Aggregate(1.0, (a, b) => a * b), "ABS" => Math.Abs(args[0]), "INT" => Math.Floor(args[0]), "ROUND" => Math.Round(args[0], (int)args[1], MidpointRounding.AwayFromZero), "MOD" => args[0] % args[1], "IF" => args[0] != 0 ? args[1] : args[2], "AND" => args.All(x => x != 0) ? 1 : 0, "OR" => args.Any(x => x != 0) ? 1 : 0, "NOT" => args[0] == 0 ? 1 : 0, "SIGN" => Math.Sign(args[0]), _ => throw new FormatException() };
                }
                var l = range(w); return l.Count > 0 ? l[0] : 0;
            }
            try { double v = cmp(); ws(); if (i < expr.Length || double.IsNaN(v) || double.IsInfinity(v)) return L.T("syntax_error"); return string.IsNullOrEmpty(fmt) ? Math.Round(v, 10).ToString(CultureInfo.InvariantCulture) : v.ToString(fmt, CultureInfo.InvariantCulture); }
            catch (Exception e) when (e is FormatException or ArgumentOutOfRangeException or OverflowException) { return L.T("syntax_error"); }
        }

        public void TextToTable(string sep, double width)
        {
            int a = SelA.P, b = SelB.P; if (b > a && SelB.O == 0) b--; var f = Story.Flat; if (!Story.SameCell(f[a].Cell, f[b].Cell) || f[b].Idx - f[a].Idx != b - a) return;
            var rows = Enumerable.Range(a, b - a + 1).Select(i => SplitRuns(Story[i], sep)).ToList(); int cols = rows.Max(r => r.Count);
            var t = new Table(rows.Select(r => new Row(Enumerable.Range(0, cols).Select(c => new Cell(new Block[] { c < r.Count ? r[c] : new Paragraph() })).ToArray())).ToArray(), Enumerable.Repeat(width / cols, cols).ToArray(), new TableFmt { Style = "TableGrid" });
            var s = Story.Update(f[a].Cell, bl => { var l = Story.Splice(bl, f[a].Idx, b - a + 1, new Block[] { t }); return f[a].Idx + 1 >= l.Length ? l.Append(new Paragraph()).ToArray() : l; });
            Commit(Doc.With(StoryId, s), new Pos(a, 0), L.T("convert_text_to_table"));
        }
        private static List<Paragraph> SplitRuns(Paragraph p, string sep)
        {
            var l = new List<Paragraph>(); int o = 0; string t = p.Text;
            if (sep != "\r") for (int i; (i = t.IndexOf(sep, o, StringComparison.Ordinal)) >= 0; o = i + sep.Length) l.Add(new Paragraph(p.Slice(o, i).ToArray(), p.F, p.MarkF));
            l.Add(new Paragraph(p.Slice(o, p.Len).ToArray(), p.F, p.MarkF)); return l;
        }
        public void TableToText(string sep)
        {
            var c = TableCell; if (c == null) return; int first = FirstOf(c);
            var ps = c.T.Rows.SelectMany(r => sep == "\r" ? r.Cells.SelectMany(x => x.Blocks) : new Block[] { new Paragraph(Paragraph.Merge(r.Cells.SelectMany((x, i) => (i > 0 ? new[] { new Run(sep, null) } : Paragraph.NoRuns).Concat(x.Blocks.OfType<Paragraph>().SelectMany((p, k) => (k > 0 ? new[] { new Run(" ", null) } : Paragraph.NoRuns).Concat(p.Runs)))))) });
            var s = Story.Update(c.Parent, bl => Story.Splice(bl, c.BlockIdx, 1, ps)); Commit(Doc.With(StoryId, s), new Pos(first, 0), L.T("convert_table_to_text"));
        }
        private static Table OverlayCells(Table t, int r0, int c0, Table src)
        {
            int g0 = t.GridCol(r0, c0); var rows = t.Rows.ToList(); var grid = t.Grid.ToList();
            while (rows.Count < r0 + src.Rows.Length) rows.Add(new Row(rows[rows.Count - 1].Cells.Select(c => new Cell(null, c.F with { VMerge = 0 })).ToArray()));
            for (int r = 0; r < src.Rows.Length; r++)
            {
                var cells = rows[r0 + r].Cells.ToList(); int c = new Table(rows.ToArray(), t.Grid).CellAtGrid(r0 + r, g0); if (c < 0) continue;
                foreach (var sc in src.Rows[r].Cells) { if (c >= cells.Count) { cells.Add(new Cell(null)); if (cells.Sum(x => x.F.Span) > grid.Count) grid.Add(grid[grid.Count - 1]); } cells[c] = new Cell(sc.Blocks, cells[c].F with { Shade = sc.F.Shade ?? cells[c].F.Shade }); c++; }
                rows[r0 + r] = rows[r0 + r].With(cells.ToArray());
            }
            return new Table(rows.ToArray(), grid.ToArray(), t.F);
        }

        // ---- 表の中の移動と選択 ----
        public bool TabCell(int dir)
        {
            var c = Ref.Cell; if (c == null) return false; var f = Story.Flat; int i = dir > 0 ? c.Last + 1 : c.First - 1;
            bool same(int k) { if (k < 0 || k >= f.Length) return false; var x = f[k].Cell; while (x != null && x.T != c.T) x = x.Parent; return x != null; }
            if (!same(i)) { if (dir > 0) { int r = c.R; InsertRows(true); } return true; }
            var n = f[i].Cell; while (n.T != c.T) n = n.Parent; Select(new Pos(n.First, 0), new Pos(n.Last, Story[n.Last].Len)); return true;
        }
        public void SelectCells(string what)
        {
            var c = TableCell; if (c == null) return; SelRect(out int r0, out int r1, out int g0, out int g1); var all = Story.Flat.Select(f => { var x = f.Cell; while (x != null && x.T != c.T) x = x.Parent; return x; }).Where(x => x != null).ToList();
            var hit = what switch { "row" => all.Where(x => x.R >= r0 && x.R <= r1), "col" => all.Where(x => { int g = x.T.GridCol(x.R, x.C); return g <= g1 && g + x.Cell.F.Span - 1 >= g0; }), "cell" => all.Where(x => x.R == c.R && x.C == c.C), _ => all };
            var l = hit.ToList(); Select(new Pos(l[0].First, 0), new Pos(l[l.Count - 1].Last, Story[l[l.Count - 1].Last].Len));
        }
    }
}
