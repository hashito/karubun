namespace Karubun.Core
{
    /// <summary>ストーリー内の位置。P は文書順に数えた段落番号、O は段落内の文字位置。</summary>
    public readonly struct Pos : IComparable<Pos>, IEquatable<Pos>
    {
        public readonly int P, O;
        public Pos(int p, int o) { P = p; O = o; }
        public int CompareTo(Pos b) => P != b.P ? P.CompareTo(b.P) : O.CompareTo(b.O);
        public bool Equals(Pos b) => P == b.P && O == b.O;
        public override bool Equals(object o) => o is Pos p && Equals(p);
        public override int GetHashCode() => P * 397 ^ O;
        public static bool operator <(Pos a, Pos b) => a.CompareTo(b) < 0;
        public static bool operator >(Pos a, Pos b) => a.CompareTo(b) > 0;
        public static bool operator <=(Pos a, Pos b) => a.CompareTo(b) <= 0;
        public static bool operator >=(Pos a, Pos b) => a.CompareTo(b) >= 0;
        public static bool operator ==(Pos a, Pos b) => a.Equals(b);
        public static bool operator !=(Pos a, Pos b) => !a.Equals(b);
        public override string ToString() => $"{P}:{O}";
    }

    public sealed class CellRef
    {
        public Table T; public int R, C, BlockIdx; public CellRef Parent; public int First, Last; // 段落番号の範囲
        public int Depth => Parent == null ? 1 : Parent.Depth + 1;
        public Cell Cell => T.Rows[R].Cells[C];
    }

    public readonly struct ParaRef
    {
        public readonly Paragraph P; public readonly CellRef Cell; public readonly int Idx;
        public ParaRef(Paragraph p, CellRef c, int i) { P = p; Cell = c; Idx = i; }
    }

    public sealed class Story
    {
        public readonly Block[] Blocks;
        private ParaRef[] _flat;
        public Story(Block[] b) { Blocks = b.Length > 0 && b[b.Length - 1] is Paragraph ? b : b.Append(new Paragraph()).ToArray(); }

        public ParaRef[] Flat
        {
            get
            {
                if (_flat != null) return _flat;
                var l = new List<ParaRef>(Blocks.Length + 16);
                Fill(Blocks, null, l);
                return _flat = l.ToArray();
            }
        }
        private static void Fill(Block[] bl, CellRef cell, List<ParaRef> l)
        {
            for (int i = 0; i < bl.Length; i++)
            {
                if (bl[i] is Paragraph p) l.Add(new ParaRef(p, cell, i));
                else if (bl[i] is Table t)
                    for (int r = 0; r < t.Rows.Length; r++)
                        for (int c = 0; c < t.Rows[r].Cells.Length; c++)
                        {
                            var cr = new CellRef { T = t, R = r, C = c, BlockIdx = i, Parent = cell, First = l.Count };
                            Fill(t.Rows[r].Cells[c].Blocks, cr, l);
                            cr.Last = l.Count - 1;
                        }
            }
        }

        public int Count => Flat.Length;
        public Paragraph this[int p] => Flat[p].P;
        public Pos End => new(Count - 1, Flat[Count - 1].P.Len);
        public Pos Clamp(Pos p) { int i = Math.Max(0, Math.Min(p.P, Count - 1)); return new Pos(i, Math.Max(0, Math.Min(p.O, Flat[i].P.Len))); }

        public static int CountParas(Block b) => b is Table t ? t.Rows.Sum(r => r.Cells.Sum(c => c.Blocks.Sum(CountParas))) : 1;
        public static int CountParas(IEnumerable<Block> b) => b.Sum(CountParas);

        /// <summary>トップレベルのブロック番号（段落 p が表の中なら外側の表）。</summary>
        public int TopBlock(int p) { var f = Flat[p]; var c = f.Cell; if (c == null) return f.Idx; while (c.Parent != null) c = c.Parent; return c.BlockIdx; }
        public int FirstParaOfBlock(int b) { int n = 0; for (int i = 0; i < b; i++) n += CountParas(Blocks[i]); return n; }

        /// <summary>セル（null なら本文）のブロック列を差し替える。</summary>
        public Story Update(CellRef c, Func<Block[], Block[]> f)
        {
            if (c == null) return new Story(f(Blocks));
            return Update(c.Parent, bl => Replace(bl, c.BlockIdx, SetCell(c.T, c.R, c.C, EndPara(f(c.Cell.Blocks)))));
        }
        private static Cell EndPara(Block[] b) => new(b.Length > 0 && b[b.Length - 1] is Paragraph ? b : b.Append(new Paragraph()).ToArray());
        public static Table SetCell(Table t, int r, int c, Cell cell)
        {
            var rows = (Row[])t.Rows.Clone(); var cells = (Cell[])rows[r].Cells.Clone();
            cells[c] = new Cell(cell.Blocks, cells[c].F);
            rows[r] = rows[r].With(cells);
            return t.With(rows);
        }
        public Story UpdateTable(CellRef c, Func<Table, Block> f) => Update(c.Parent, bl => { var b = f(c.T); return b == null ? bl.Where((_, i) => i != c.BlockIdx).ToArray() : Replace(bl, c.BlockIdx, b); });
        public static Block[] Replace(Block[] a, int i, Block b) { var r = (Block[])a.Clone(); r[i] = b; return r; }
        public static Block[] Splice(Block[] a, int i, int n, IEnumerable<Block> mid) => a.Take(i).Concat(mid).Concat(a.Skip(i + n)).ToArray();

        /// <summary>段落 p0..p1 を変換する。変わらない枝は共有したままにする。</summary>
        public Story MapParas(int p0, int p1, Func<Paragraph, int, Paragraph> f)
        {
            int n = 0;
            var b = Map(Blocks, ref n, p0, p1, f);
            return ReferenceEquals(b, Blocks) ? this : new Story(b);
        }
        private static Block[] Map(Block[] bl, ref int n, int p0, int p1, Func<Paragraph, int, Paragraph> f)
        {
            Block[] res = bl;
            for (int i = 0; i < bl.Length && n <= p1; i++)
            {
                Block nb = bl[i];
                if (bl[i] is Paragraph p) { if (n >= p0) nb = f(p, n); n++; }
                else if (bl[i] is Table t)
                {
                    Row[] rows = t.Rows;
                    for (int r = 0; r < t.Rows.Length; r++)
                    {
                        Cell[] cells = t.Rows[r].Cells;
                        for (int c = 0; c < t.Rows[r].Cells.Length; c++)
                        {
                            var old = t.Rows[r].Cells[c].Blocks;
                            var nw = Map(old, ref n, p0, p1, f);
                            if (!ReferenceEquals(old, nw)) { if (ReferenceEquals(cells, t.Rows[r].Cells)) cells = (Cell[])cells.Clone(); cells[c] = cells[c].With(nw); }
                        }
                        if (!ReferenceEquals(cells, t.Rows[r].Cells)) { if (ReferenceEquals(rows, t.Rows)) rows = (Row[])rows.Clone(); rows[r] = rows[r].With(cells); }
                    }
                    if (!ReferenceEquals(rows, t.Rows)) nb = t.With(rows);
                }
                if (!ReferenceEquals(nb, bl[i])) { if (ReferenceEquals(res, bl)) res = (Block[])bl.Clone(); res[i] = nb; }
            }
            return res;
        }
        public Story SetPara(int p, Paragraph np) => MapParas(p, p, (_, _) => np);

        private static List<CellRef> Chain(CellRef c) { var l = new List<CellRef>(); for (; c != null; c = c.Parent) l.Insert(0, c); return l; }

        /// <summary>a と b が同じ表の別セルにあるとき、その表での両端セルを返す。</summary>
        public bool CommonTable(Pos a, Pos b, out CellRef ca, out CellRef cb)
        {
            var x = Chain(Flat[a.P].Cell); var y = Chain(Flat[b.P].Cell); ca = cb = null;
            for (int i = 0; i < Math.Min(x.Count, y.Count); i++)
            {
                if (x[i].T != y[i].T) return false;
                if (x[i].R != y[i].R || x[i].C != y[i].C) { ca = x[i]; cb = y[i]; return true; }
            }
            return false;
        }

        /// <summary>範囲を削除する。表をまたぐ場合、途中の表は丸ごと、端の表はセル内容だけを消す。</summary>
        public Story Delete(Pos a, Pos b)
        {
            if (b <= a) return this;
            var fa = Flat[a.P]; var fb = Flat[b.P];
            if (a.P == b.P) return SetPara(a.P, fa.P.Splice(a.O, b.O, null));
            if (SameCell(fa.Cell, fb.Cell))
                return Update(fa.Cell, bl => Splice(bl, fa.Idx, fb.Idx - fa.Idx + 1, new Block[] { Join(fa.P, a.O, fb.P, b.O) }));
            // 共通の入れ物を探す
            var x = Chain(fa.Cell); var y = Chain(fb.Cell); int k = 0;
            while (k < x.Count && k < y.Count && x[k].T == y[k].T && x[k].R == y[k].R && x[k].C == y[k].C) k++;
            CellRef common = k == 0 ? null : x[k - 1];
            int ia = k < x.Count ? x[k].BlockIdx : fa.Idx, ib = k < y.Count ? y[k].BlockIdx : fb.Idx;
            Paragraph clear(Paragraph p, int i) => i < a.P || i > b.P ? p : p.Splice(i == a.P ? a.O : 0, i == b.P ? b.O : p.Len, null);
            var s = MapParas(a.P, b.P, clear);
            if (ib - ia > 1) s = s.Update(common == null ? null : s.Flat[common.First].Cell is { } c0 ? Lift(c0, common.Depth) : null, bl => Splice(bl, ia + 1, ib - ia - 1, new Block[0]));
            return s;
        }
        private static CellRef Lift(CellRef c, int depth) { while (c.Depth > depth) c = c.Parent; return c; }
        public static bool SameCell(CellRef a, CellRef b) => ReferenceEquals(a, b) || (a != null && b != null && a.T == b.T && a.R == b.R && a.C == b.C);

        private static Paragraph Join(Paragraph a, int oa, Paragraph b, int ob)
        {
            var runs = Paragraph.Merge(a.Slice(0, oa).Concat(b.Slice(ob, b.Len)));
            bool useB = oa == 0 && a.Len >= 0 && b.Len > ob && a.Len == 0;
            return new Paragraph(runs, useB ? b.F : a.F, useB ? b.MarkF : a.MarkF, b.Sect);
        }

        /// <summary>位置 at にブロック列を挿入する。最初と最後の段落は前後の文とつなぐ。</summary>
        public Story Insert(Pos at, Block[] frag, out Pos end)
        {
            end = at;
            if (frag == null || frag.Length == 0) return this;
            var f = Flat[at.P];
            if (frag.Length == 1 && frag[0] is Paragraph one)
            {
                end = new Pos(at.P, at.O + one.Len);
                return SetPara(at.P, f.P.Splice(at.O, at.O, one.Runs));
            }
            var list = frag.ToList();
            bool startsPara = list[0] is Paragraph;
            var head = f.P.Slice(0, at.O); var tail = f.P.Slice(at.O, f.P.Len);
            if (startsPara)
            {
                var p0 = (Paragraph)list[0];
                list[0] = new Paragraph(Paragraph.Merge(head.Concat(p0.Runs)), at.O == 0 ? p0.F : f.P.F, at.O == 0 ? p0.MarkF : f.P.MarkF, p0.Sect);
            }
            else if (at.O > 0) list.Insert(0, new Paragraph(Paragraph.Merge(head), f.P.F, f.P.MarkF));
            int lastLen;
            if (list[list.Count - 1] is Paragraph pl && list.Count > 1)
            {
                lastLen = pl.Len;
                list[list.Count - 1] = new Paragraph(Paragraph.Merge(pl.Runs.Concat(tail)), f.P.F, f.P.MarkF, f.P.Sect);
            }
            else { lastLen = 0; list.Add(new Paragraph(Paragraph.Merge(tail), f.P.F, f.P.MarkF, f.P.Sect)); }
            end = new Pos(at.P + CountParas(list) - 1, lastLen);
            return Update(f.Cell, bl => Splice(bl, f.Idx, 1, list));
        }

        /// <summary>範囲のコピーを取り出す。</summary>
        public Block[] Extract(Pos a, Pos b)
        {
            var fa = Flat[a.P]; var fb = Flat[b.P];
            if (a.P == b.P) return new Block[] { new Paragraph(fa.P.Slice(a.O, b.O).ToArray(), fa.P.F, fa.P.MarkF) };
            if (CommonTable(a, b, out var ca, out var cb))
            {
                Rect(ca, cb, out int r0, out int r1, out int g0, out int g1);
                var t = ca.T;
                var rows = new List<Row>();
                for (int r = r0; r <= r1; r++)
                {
                    var cells = new List<Cell>();
                    for (int c = 0; c < t.Rows[r].Cells.Length; c++) { int g = t.GridCol(r, c); if (g >= g0 && g <= g1) cells.Add(t.Rows[r].Cells[c]); }
                    if (cells.Count > 0) rows.Add(t.Rows[r].With(cells.ToArray()));
                }
                return new Block[] { new Table(rows.ToArray(), t.Grid.Skip(g0).Take(g1 - g0 + 1).ToArray(), t.F), };
            }
            var x = Chain(fa.Cell); var y = Chain(fb.Cell); int k = 0;
            while (k < x.Count && k < y.Count && x[k].T == y[k].T && x[k].R == y[k].R && x[k].C == y[k].C) k++;
            var bl = k == 0 ? Blocks : x[k - 1].Cell.Blocks;
            int ia = k < x.Count ? x[k].BlockIdx : fa.Idx, ib = k < y.Count ? y[k].BlockIdx : fb.Idx;
            var res = bl.Skip(ia).Take(ib - ia + 1).ToArray();
            if (res[0] is Paragraph p0) res[0] = p0.With(p0.Slice(a.O, p0.Len).ToArray()).With((SectProps)null);
            if (res[res.Length - 1] is Paragraph p1) res[res.Length - 1] = p1.With(p1.Slice(0, b.O).ToArray()).With((SectProps)null);
            return res;
        }

        /// <summary>2 セルを対角とする矩形（グリッド列単位）。結合セルの幅も含める。</summary>
        public static void Rect(CellRef a, CellRef b, out int r0, out int r1, out int g0, out int g1)
        {
            r0 = Math.Min(a.R, b.R); r1 = Math.Max(a.R, b.R);
            int ga = a.T.GridCol(a.R, a.C), gb = a.T.GridCol(b.R, b.C);
            g0 = Math.Min(ga, gb); g1 = Math.Max(ga + a.Cell.F.Span - 1, gb + a.T.Rows[b.R].Cells[b.C].F.Span - 1);
        }

        public string Text(Pos a, Pos b)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = a.P; i <= b.P; i++)
            {
                var p = this[i]; int s = i == a.P ? a.O : 0, e = i == b.P ? b.O : p.Len;
                foreach (var r in p.Slice(s, e)) sb.Append(r.Obj == null ? r.Text : Paragraph.ObjText(r.Obj));
                if (i < b.P) sb.Append(Flat[i].Cell != null && Flat[i + 1].Cell != null && Flat[i].Cell.T == Flat[i + 1].Cell.T && Flat[i].Cell.R == Flat[i + 1].Cell.R && Flat[i].Cell.C != Flat[i + 1].Cell.C ? "\t" : "\r\n");
            }
            return sb.ToString();
        }
    }
}
