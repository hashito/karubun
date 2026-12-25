using System.Windows;
using System.Windows.Media;
using Karubun.Core;
using Karubun.Layout;

namespace Karubun.UI
{
    /// <summary>表の「罫線を引く」ペンと「罫線の削除」消しゴム。ドラッグした線を縦か横にそろえて、表の辺やセルに当てる。</summary>
    public sealed partial class EditorView
    {
        public bool TablePen => Tool is "tpen" or "terase";

        /// <summary>ドラッグの線を縦か横にそろえた終点。</summary>
        private Point TableEnd() => Math.Abs(_p.X - _p0.X) >= Math.Abs(_p.Y - _p0.Y) ? new Point(_p.X, _p0.Y) : new Point(_p0.X, _p.Y);

        private void DrawTableLine(DrawingContext dc)
        {
            var end = TableEnd(); var pen = Tool == "tpen" ? new Pen(Brushes.Black, 1.2) : new Pen(Ui.Accent, 3) { DashStyle = DashStyles.Dot };
            dc.DrawLine(pen, _p0, end);
        }

        /// <summary>試験用：表のセル (行, セル番号) の中の割合の位置を、画面の座標にする。</summary>
        internal Point? CellPoint(int row, int col, double fx, double fy)
        {
            for (int i = FirstVisible(); i <= LastVisible() && i < Pages.Count; i++) foreach (var h in Map(i).Cells) if (h.C.R == row && h.C.C == col && h.C.Depth == 1) return (h.M * PageMatrix(i)).Transform(new Point(h.C.X + fx * h.C.W, h.C.Y + fy * h.C.H));
            return null;
        }
        /// <summary>試験用：a から b へ線を引いたのと同じ処理をする。</summary>
        internal void Stroke(Point a, Point b) { _p0 = a; _p = b; TableLineDone(); }

        /// <summary>辺の一覧。外側の辺は罫線の有無を変え、セルとセルの間の辺を消すと 2 つのセルを結合する。</summary>
        private void TableLineDone()
        {
            var a = _p0; var b = TableEnd(); bool erase = Tool == "terase", horiz = Math.Abs(b.X - a.X) >= Math.Abs(b.Y - a.Y), click = (b - a).Length < 4;
            for (int i = FirstVisible(); i <= LastVisible() && i < Pages.Count; i++)
            {
                if (!PageRect(i).Contains(a)) continue; var pm = PageMatrix(i);
                var edges = new List<(PCell C, string Side)>(); var inner = new List<PCell>();
                foreach (var h in Map(i).Cells)
                {
                    if (h.C.Story != Ed.StoryId && !(h.C.Story == Doc.Main && !Ed.StoryId.StartsWith("hf"))) continue; if (Math.Abs(h.M.M12) > 0.1) continue;
                    if (!Local(h.M * pm, a, out var qa) || !Local(h.M * pm, b, out var qb)) continue; var r = h.C; double t = 4 / Scale;
                    if (horiz || click)
                    {
                        double y = qa.Y, x0 = Math.Min(qa.X, qb.X), x1 = Math.Max(qa.X, qb.X); bool cover = click ? qa.X > r.X && qa.X < r.X + r.W : Math.Min(x1, r.X + r.W) - Math.Max(x0, r.X) > r.W * 0.5;
                        if (cover && Math.Abs(y - r.Y) < t) edges.Add((r, "top")); else if (cover && Math.Abs(y - r.Y - r.H) < t) edges.Add((r, "bottom")); else if (!click && cover && y > r.Y && y < r.Y + r.H && Math.Min(x1, r.X + r.W) - Math.Max(x0, r.X) > r.W * 0.6) inner.Add(r);
                    }
                    if (!horiz || click)
                    {
                        double x = qa.X, y0 = Math.Min(qa.Y, qb.Y), y1 = Math.Max(qa.Y, qb.Y); bool cover = click ? qa.Y > r.Y && qa.Y < r.Y + r.H : Math.Min(y1, r.Y + r.H) - Math.Max(y0, r.Y) > r.H * 0.5;
                        if (cover && Math.Abs(x - r.X) < t) edges.Add((r, "left")); else if (cover && Math.Abs(x - r.X - r.W) < t) edges.Add((r, "right")); else if (!click && cover && x > r.X && x < r.X + r.W && Math.Min(y1, r.Y + r.H) - Math.Max(y0, r.Y) > r.H * 0.6) inner.Add(r);
                    }
                }
                if (edges.Count == 0 && inner.Count == 0) return;
                var any = edges.Count > 0 ? edges[0].C : inner[0]; if (Ed.StoryId != any.Story) Ed.Enter(any.Story, new Pos(any.First, 0)); Ed.Select(new Pos(any.First, 0), new Pos(any.First, 0));
                if (!erase)
                {
                    if (edges.Count > 0) { Ed.EdgeBorders(edges.Where(e => e.C.T == any.T).Select(e => (e.C.R, e.C.C, e.Side)), Border.Single); return; }
                    // セルの中に線を引いたら、そのセルを 2 つに分ける
                    var c = inner[0]; Ed.Select(new Pos(c.First, 0), new Pos(c.First, 0)); Ed.SplitCell(horiz ? 2 : 1, horiz ? 1 : 2); return;
                }
                // 消しゴム：向かい合う辺があればセルを結合、なければ罫線を消す
                var outer = new List<(int R, int C, string Side)>(); var pairs = new List<(int R0, int R1, int G0, int G1)>();
                foreach (var (c, side) in edges.Where(e => e.C.T == any.T))
                {
                    string opp = side switch { "top" => "bottom", "bottom" => "top", "left" => "right", _ => "left" };
                    var n = edges.FirstOrDefault(e => e.C.T == c.T && e.Side == opp && (side is "top" or "bottom" ? e.C.R != c.R : e.C.C != c.C || e.C.R != c.R)).C;
                    if (n == null) { outer.Add((c.R, c.C, side)); continue; }
                    int g = c.T.GridCol(c.R, c.C), gn = c.T.GridCol(n.R, n.C), sp = c.T.Rows[c.R].Cells[c.C].F.Span, spn = n.T.Rows[n.R].Cells[n.C].F.Span;
                    var pr = (Math.Min(c.R, n.R), Math.Max(c.R, n.R), Math.Min(g, gn), Math.Max(g + sp, gn + spn) - 1); if (!pairs.Contains(pr)) pairs.Add(pr);
                }
                if (outer.Count > 0) Ed.EdgeBorders(outer, Border.None);
                // 下の行・右の列から結合すると、まだ結合していないセルの位置がずれない
                foreach (var (r0, r1, g0, g1) in pairs.OrderByDescending(p => p.R0).ThenByDescending(p => p.G0)) if (Ed.InTable) Ed.MergeRect(r0, r1, g0, g1);
                return;
            }
        }
    }
}
