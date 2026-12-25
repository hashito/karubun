using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;
using Karubun.Core;

namespace Karubun.Layout
{
    /// <summary>数式（OMML）の組版。箱を入れ子にして寸法と描画を求める。</summary>
    public sealed class MathBox
    {
        public static readonly XNamespace M = "http://schemas.openxmlformats.org/officeDocument/2006/math";
        public double W, Asc, Desc; private readonly List<(MathBox B, double X, double Y)> _kids = new(); private readonly List<(Seg S, double X, double Y)> _segs = new(); private readonly List<(double X1, double Y1, double X2, double Y2, double T)> _lines = new(); private string _color;
        private double H => Asc + Desc;

        public static MathBox Parse(string omml, Engine e, RChar f)
        {
            try { var x = XElement.Parse(omml ?? "<r/>"); var b = new Maker { E = e, F = f }.Row(x.Name.LocalName == "oMathPara" ? x.Elements(M + "oMath").SelectMany(q => q.Elements()) : x.Elements(), f.Size); b._color = f.Color; if (b.W < 1) { b.W = f.Size; b.Asc = f.Size * 0.8; b.Desc = f.Size * 0.2; b._lines.Add((1, b.Desc, f.Size - 1, b.Desc, 0.5)); } return b; }
            catch (System.Xml.XmlException) { return new MathBox { W = f.Size, Asc = f.Size * 0.8, Desc = f.Size * 0.2 }; }
        }
        public void Draw(DrawingContext dc, double x, double y, string color)
        {
            color ??= _color ?? "000000"; foreach (var (s, dx, dy) in _segs) Renderer.Glyphs(dc, s, x + dx, y + dy, Paint.Brush(color)); foreach (var l in _lines) dc.DrawLine(Paint.Pen(color, l.T), new Point(x + l.X1, y + l.Y1), new Point(x + l.X2, y + l.Y2)); foreach (var (b, dx, dy) in _kids) b.Draw(dc, x + dx, y + dy, color);
        }
        private void Add(MathBox b, double x, double y) { _kids.Add((b, x, y)); Asc = Math.Max(Asc, b.Asc - y); Desc = Math.Max(Desc, b.Desc + y); W = Math.Max(W, x + b.W); }

        private sealed class Maker
        {
            public Engine E; public RChar F; private FontFace _up, _it;
            private MathBox Text(string t, double sz, bool italic)
            {
                _up ??= Fonts.Get("Cambria Math", false, false); _it ??= Fonts.Get("Cambria", false, true); var b = new MathBox(); double x = 0; b.Asc = sz * 0.75; b.Desc = sz * 0.22;
                foreach (char c in t)
                {
                    bool op = "=+−-×÷±∓≤≥≠≈≡→⇒⇔∈∉⊂⊆∪∩∧∨<>∼∝·".IndexOf(c) >= 0; bool it = italic && char.IsLetter(c) && c < 0x3000; var face = Editor.IsCjk(c) ? F.E : Fonts.For(it ? _it : _up, c == '-' ? '−' : c, false, it, out _); ushort g = face.Glyph(c == '-' ? '−' : c); double a = face.Adv(g) * sz, pad = op ? sz * 0.22 : c == ',' ? 0 : 0; x += pad;
                    b._segs.Add((new Seg { F = F, Face = face, Size = sz, G = new[] { g }, A = new[] { (float)a }, Text = c.ToString(), Kind = 't', W = a }, x, 0)); x += a + pad + (c == ',' ? sz * 0.15 : 0);
                }
                b.W = x; return b;
            }
            public MathBox Row(IEnumerable<XElement> els, double sz) { var r = new MathBox { Asc = sz * 0.5, Desc = sz * 0.1 }; double x = 0; foreach (var e in els) { var b = El(e, sz); if (b == null) continue; r.Add(b, x, 0); x += b.W; } r.W = x; return r; }
            private MathBox Arg(XElement p, string n, double sz) { var e = p.Element(M + n); var b = Row(e?.Elements() ?? Enumerable.Empty<XElement>(), sz); if (b.W < 0.5) { b.W = sz * 0.55; b.Asc = sz * 0.7; b.Desc = sz * 0.05; b._lines.Add((1, -sz * 0.6, b.W - 1, -sz * 0.6, 0.4)); b._lines.Add((1, 0, b.W - 1, 0, 0.4)); b._lines.Add((1, -sz * 0.6, 1, 0, 0.4)); b._lines.Add((b.W - 1, -sz * 0.6, b.W - 1, 0, 0.4)); } return b; }
            private static string Pr(XElement e, string pr, string n) => (string)e.Element(M + pr)?.Element(M + n)?.Attribute(M + "val");
            private MathBox Delim(string c, MathBox inner, double sz)
            {
                if (string.IsNullOrEmpty(c)) return new MathBox(); var b = Text(c, sz, false); double h = Math.Max(inner.Asc - sz * 0.25, inner.Desc + sz * 0.25) * 2, k = Math.Max(1, h / (sz * 0.95)); if (k < 1.15) return b;
                var r = new MathBox(); double axis = -sz * 0.25, w = sz * 0.34; r.Asc = h / 2 - axis; r.Desc = h / 2 + axis; double t = axis - h / 2, bt = axis + h / 2; r.W = w; void L(double a, double q, double z, double v) => r._lines.Add((a, q, z, v, sz * 0.055));
                switch (c)
                {
                    case "[": L(w * .3, t, w * .3, bt); L(w * .3, t, w * .9, t); L(w * .3, bt, w * .9, bt); break;
                    case "]": L(w * .7, t, w * .7, bt); L(w * .1, t, w * .7, t); L(w * .1, bt, w * .7, bt); break;
                    case "|": L(w / 2, t, w / 2, bt); break;
                    case "‖": L(w * .3, t, w * .3, bt); L(w * .7, t, w * .7, bt); break;
                    case "⌊": L(w * .3, t, w * .3, bt); L(w * .3, bt, w * .9, bt); break;
                    case "⌈": L(w * .3, t, w * .3, bt); L(w * .3, t, w * .9, t); break;
                    case "⌋": L(w * .7, t, w * .7, bt); L(w * .1, bt, w * .7, bt); break;
                    case "⌉": L(w * .7, t, w * .7, bt); L(w * .1, t, w * .7, t); break;
                    case "{": case "}": { bool o = c == "{"; double a = o ? w * .9 : w * .1, m = w * .5, z = o ? w * .1 : w * .9; L(a, t, m, t + sz * .12); L(m, t + sz * .12, m, axis - sz * .1); L(m, axis - sz * .1, z, axis); L(z, axis, m, axis + sz * .1); L(m, axis + sz * .1, m, bt - sz * .12); L(m, bt - sz * .12, a, bt); break; }
                    default: { bool o = c == "("; int n = 12; double px = 0, py = 0; for (int i = 0; i <= n; i++) { double u = i / (double)n * 2 - 1, x = o ? w * .25 + w * .6 * u * u : w * .75 - w * .6 * u * u, y = axis + u * h / 2; if (i > 0) L(px, py, x, y); px = x; py = y; } break; }
                }
                return r;
            }
            private MathBox Script(MathBox b, MathBox sup, MathBox sub, double sz) { var r = new MathBox(); r.Add(b, 0, 0); double x = b.W + sz * 0.04; if (sup != null) r.Add(sup, x, -Math.Max(sz * 0.38, b.Asc - sz * 0.3)); if (sub != null) r.Add(sub, x, Math.Max(sz * 0.2, b.Desc)); r.W = x + Math.Max(sup?.W ?? 0, sub?.W ?? 0) + sz * 0.05; return r; }
            private MathBox El(XElement e, double sz)
            {
                double s2 = Math.Max(5, sz * 0.7);
                switch (e.Name.LocalName)
                {
                    case "r": { string t = string.Concat(e.Elements(M + "t").Select(q => q.Value)); return Text(t, sz, Pr(e, "rPr", "sty") is null or "i" && e.Element(M + "rPr")?.Element(M + "nor") == null); }
                    case "f": { var n = Arg(e, "num", sz * 0.92); var d = Arg(e, "den", sz * 0.92); var r = new MathBox(); string ty = Pr(e, "fPr", "type"); if (ty == "lin") { var sl = Text("/", sz, false); r.Add(n, 0, 0); r.Add(sl, n.W, 0); r.Add(d, n.W + sl.W, 0); return r; } double w = Math.Max(n.W, d.W) + sz * 0.2, ax = -sz * 0.25, g = sz * 0.1; r.Add(n, (w - n.W) / 2, ax - g - n.Desc); r.Add(d, (w - d.W) / 2, ax + g + d.Asc); if (ty != "noBar") r._lines.Add((0, ax, w, ax, sz * 0.05)); r.W = w + sz * 0.06; return r; }
                    case "rad": { var b = Arg(e, "e", sz); var deg = e.Element(M + "deg"); bool hide = Pr(e, "radPr", "degHide") is "1" or "on" || deg == null || !deg.Elements().Any(); var r = new MathBox(); double x = 0; if (!hide) { var d = Arg(e, "deg", sz * 0.55); r.Add(d, 0, -b.Asc * 0.5); x = Math.Max(0, d.W - sz * 0.15); } double top = -b.Asc - sz * 0.12, w = sz * 0.55, t = sz * 0.05; r._lines.Add((x, -sz * 0.25, x + w * .25, -sz * 0.32, t)); r._lines.Add((x + w * .25, -sz * 0.32, x + w * .55, b.Desc, t * 1.6)); r._lines.Add((x + w * .55, b.Desc, x + w, top, t)); r._lines.Add((x + w, top, x + w + b.W + 2, top, t)); r.Add(b, x + w + 1, 0); r.Asc = Math.Max(r.Asc, -top + t); r.W = x + w + b.W + 3; return r; }
                    case "sSup": return Script(Arg(e, "e", sz), Arg(e, "sup", s2), null, sz);
                    case "sSub": return Script(Arg(e, "e", sz), null, Arg(e, "sub", s2), sz);
                    case "sSubSup": return Script(Arg(e, "e", sz), Arg(e, "sup", s2), Arg(e, "sub", s2), sz);
                    case "sPre": { var b = Arg(e, "e", sz); var u = Arg(e, "sup", s2); var d = Arg(e, "sub", s2); var r = new MathBox(); double w = Math.Max(u.W, d.W); r.Add(u, w - u.W, -sz * 0.4); r.Add(d, w - d.W, sz * 0.2); r.Add(b, w + 1, 0); return r; }
                    case "nary": { string c = Pr(e, "naryPr", "chr") ?? "∫"; bool lim = (Pr(e, "naryPr", "limLoc") ?? (c is "∫" or "∬" or "∮" ? "subSup" : "undOvr")) == "undOvr"; var op = Text(c, sz * 1.5, false); var u = Pr(e, "naryPr", "supHide") is "1" or "on" ? null : Arg(e, "sup", s2); var d = Pr(e, "naryPr", "subHide") is "1" or "on" ? null : Arg(e, "sub", s2); var b = Arg(e, "e", sz); var r = new MathBox(); double oy = sz * 0.2, w; if (lim) { w = Math.Max(op.W, Math.Max(u?.W ?? 0, d?.W ?? 0)); r.Add(op, (w - op.W) / 2, oy); if (u != null) r.Add(u, (w - u.W) / 2, oy - sz * 1.25 - u.Desc); if (d != null) r.Add(d, (w - d.W) / 2, oy + sz * 0.45 + d.Asc); } else { r.Add(op, 0, oy); if (u != null) r.Add(u, op.W, -sz * 0.75); if (d != null) r.Add(d, op.W * 0.8, oy + sz * 0.4); w = op.W + Math.Max(u?.W ?? 0, d?.W ?? 0); } r.Add(b, w + sz * 0.12, 0); return r; }
                    case "d": { var pr = e.Element(M + "dPr"); string a = pr?.Element(M + "begChr") is { } q ? (string)q.Attribute(M + "val") ?? "" : "(", z = pr?.Element(M + "endChr") is { } k ? (string)k.Attribute(M + "val") ?? "" : ")", sep = pr?.Element(M + "sepChr") is { } v ? (string)v.Attribute(M + "val") ?? "" : "|"; var inn = new MathBox(); double x = 0; bool first = true; foreach (var el in e.Elements(M + "e")) { if (!first) { var sp = Text(sep, sz, false); inn.Add(sp, x, 0); x += sp.W; } var b = Row(el.Elements(), sz); inn.Add(b, x, 0); x += b.W; first = false; } var l = Delim(a, inn, sz); var rr = Delim(z, inn, sz); var r = new MathBox(); r.Add(l, 0, 0); r.Add(inn, l.W, 0); r.Add(rr, l.W + inn.W, 0); return r; }
                    case "m": case "eqArr": { var rows = e.Name.LocalName == "m" ? e.Elements(M + "mr").Select(m => m.Elements(M + "e").Select(c => Row(c.Elements(), sz)).ToList()).ToList() : e.Elements(M + "e").Select(c => new List<MathBox> { Row(c.Elements(), sz) }).ToList(); if (rows.Count == 0) return null; int nc = rows.Max(q => q.Count); var cw = Enumerable.Range(0, nc).Select(c => rows.Max(q => c < q.Count ? q[c].W : 0)).ToArray(); double gap = sz * 0.8, rg = sz * 0.3, tot = rows.Sum(q => q.Max(b => b.Asc) + q.Max(b => b.Desc)) + rg * (rows.Count - 1); var r = new MathBox(); double y = -sz * 0.25 - tot / 2; foreach (var q in rows) { double a = q.Max(b => b.Asc), x = 0; for (int c = 0; c < q.Count; c++) { r.Add(q[c], nc == 1 ? 0 : x + (cw[c] - q[c].W) / 2, y + a); x += cw[c] + gap; } y += a + q.Max(b => b.Desc) + rg; } return r; }
                    case "func": { var n = Arg(e, "fName", sz); var b = Arg(e, "e", sz); var r = new MathBox(); r.Add(n, 0, 0); r.Add(b, n.W + sz * 0.15, 0); return r; }
                    case "limLow": case "limUpp": { var b = Arg(e, "e", sz); var l = Arg(e, "lim", s2); var r = new MathBox(); double w = Math.Max(b.W, l.W); r.Add(b, (w - b.W) / 2, 0); r.Add(l, (w - l.W) / 2, e.Name.LocalName == "limLow" ? b.Desc + l.Asc : -b.Asc - l.Desc); return r; }
                    case "acc": { var b = Arg(e, "e", sz); string c = Pr(e, "accPr", "chr") ?? "̂"; var r = new MathBox(); r.Add(b, 0, 0); double y = -b.Asc - sz * 0.02, m = b.W / 2, t = sz * 0.05; switch (c) { case "̅": case "¯": case "‾": r._lines.Add((0, y, b.W, y, t)); break; case "⃗": r._lines.Add((0, y, b.W, y, t)); r._lines.Add((b.W - sz * .15, y - sz * .1, b.W, y, t)); r._lines.Add((b.W - sz * .15, y + sz * .1, b.W, y, t)); break; case "̇": r._lines.Add((m - 1, y, m + 1, y, 2)); break; case "̈": r._lines.Add((m - 3, y, m - 1, y, 2)); r._lines.Add((m + 1, y, m + 3, y, 2)); break; case "̃": r._lines.Add((m - sz * .2, y, m - sz * .05, y - sz * .06, t)); r._lines.Add((m - sz * .05, y - sz * .06, m + sz * .05, y, t)); r._lines.Add((m + sz * .05, y, m + sz * .2, y - sz * .06, t)); break; default: r._lines.Add((m - sz * .15, y + 1, m, y - sz * .12, t)); r._lines.Add((m, y - sz * .12, m + sz * .15, y + 1, t)); break; } r.Asc += sz * 0.18; return r; }
                    case "bar": { var b = Arg(e, "e", sz); var r = new MathBox(); r.Add(b, 0, 0); bool top = Pr(e, "barPr", "pos") == "top"; double y = top ? -b.Asc - 1 : b.Desc + 1; r._lines.Add((0, y, b.W, y, sz * 0.05)); r.Asc += 2; r.Desc += 2; return r; }
                    case "borderBox": { var b = Arg(e, "e", sz); var r = new MathBox(); r.Add(b, 3, 0); double t = -b.Asc - 2, d = b.Desc + 2, w = b.W + 6; r._lines.Add((0, t, w, t, .6)); r._lines.Add((0, d, w, d, .6)); r._lines.Add((0, t, 0, d, .6)); r._lines.Add((w, t, w, d, .6)); r.W = w + 1; r.Asc += 3; r.Desc += 3; return r; }
                    case "groupChr": case "box": case "phant": return Arg(e, "e", sz);
                    case "oMath": case "ins": case "e": return Row(e.Elements(), sz);
                    default: return e.Name.LocalName.EndsWith("Pr") ? null : Row(e.Elements(), sz);
                }
            }
        }
    }

    /// <summary>行形式（UnicodeMath / LaTeX 風）の入力を OMML にする。</summary>
    public sealed class MathInput
    {
        private static readonly Dictionary<string, string> Sym = new()
        {
            ["alpha"] = "α",
            ["beta"] = "β",
            ["gamma"] = "γ",
            ["delta"] = "δ",
            ["epsilon"] = "ε",
            ["zeta"] = "ζ",
            ["eta"] = "η",
            ["theta"] = "θ",
            ["iota"] = "ι",
            ["kappa"] = "κ",
            ["lambda"] = "λ",
            ["mu"] = "μ",
            ["nu"] = "ν",
            ["xi"] = "ξ",
            ["pi"] = "π",
            ["rho"] = "ρ",
            ["sigma"] = "σ",
            ["tau"] = "τ",
            ["phi"] = "φ",
            ["chi"] = "χ",
            ["psi"] = "ψ",
            ["omega"] = "ω",
            ["Gamma"] = "Γ",
            ["Delta"] = "Δ",
            ["Theta"] = "Θ",
            ["Lambda"] = "Λ",
            ["Xi"] = "Ξ",
            ["Pi"] = "Π",
            ["Sigma"] = "Σ",
            ["Phi"] = "Φ",
            ["Psi"] = "Ψ",
            ["Omega"] = "Ω",
            ["times"] = "×",
            ["div"] = "÷",
            ["cdot"] = "·",
            ["pm"] = "±",
            ["mp"] = "∓",
            ["le"] = "≤",
            ["leq"] = "≤",
            ["ge"] = "≥",
            ["geq"] = "≥",
            ["ne"] = "≠",
            ["neq"] = "≠",
            ["approx"] = "≈",
            ["equiv"] = "≡",
            ["infty"] = "∞",
            ["partial"] = "∂",
            ["nabla"] = "∇",
            ["in"] = "∈",
            ["notin"] = "∉",
            ["subset"] = "⊂",
            ["cup"] = "∪",
            ["cap"] = "∩",
            ["forall"] = "∀",
            ["exists"] = "∃",
            ["to"] = "→",
            ["rightarrow"] = "→",
            ["Rightarrow"] = "⇒",
            ["Leftrightarrow"] = "⇔",
            ["dots"] = "…",
            ["cdots"] = "⋯",
            ["angle"] = "∠",
            ["perp"] = "⊥",
            ["prime"] = "′",
            ["degree"] = "°",
            ["propto"] = "∝",
            ["sim"] = "∼",
            ["therefore"] = "∴",
            ["because"] = "∵",
            ["quad"] = " ",
            [","] = " ",
            ["ell"] = "ℓ",
            ["hbar"] = "ℏ"
        };
        private static readonly Dictionary<string, string> Nary = new() { ["sum"] = "∑", ["prod"] = "∏", ["int"] = "∫", ["iint"] = "∬", ["oint"] = "∮" };
        private static readonly HashSet<string> Func = new() { "sin", "cos", "tan", "log", "ln", "exp", "lim", "max", "min", "det", "sinh", "cosh", "tanh", "arcsin", "arccos", "arctan", "sec", "csc", "cot" };
        private readonly string _s; private int _i; private static readonly XNamespace M = MathBox.M;
        private MathInput(string s) { _s = s; }
        public static string ToOmml(string src) { var p = new MathInput(src ?? ""); var l = new List<XElement>(); while (p._i < p._s.Length) { int b = p._i; l.AddRange(p.Seq('\0')); if (p._i == b) p._i++; } return new XElement(M + "oMath", new XAttribute(XNamespace.Xmlns + "m", M), l).ToString(SaveOptions.DisableFormatting); }
        private static XElement R(string t, bool plain = false) => new(M + "r", plain ? new XElement(M + "rPr", new XElement(M + "sty", new XAttribute(M + "val", "p"))) : null, new XElement(M + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), t));
        private static XElement V(string n, string v) => new(M + n, new XAttribute(M + "val", v));
        private static XElement A(string n, IEnumerable<XElement> c) => new(M + n, Strip(c));
        private static IEnumerable<XElement> Strip(IEnumerable<XElement> c) { var l = c.ToList(); if (l.Count == 1 && l[0].Name == M + "d" && l[0].Attribute("paren") != null) return l[0].Element(M + "e").Elements(); return l; }
        private void Ws() { while (_i < _s.Length && _s[_i] == ' ') _i++; }
        private List<XElement> Seq(char end)
        {
            var l = new List<XElement>(); while (_i < _s.Length)
            {
                Ws(); if (_i >= _s.Length) break; char c = _s[_i]; if (c == end) break; if (end == '\0' && c is ')' or ']' or '}') { l.Add(R(c.ToString())); _i++; continue; }
                if (c is ')' or ']' or '}' or '&' || (c == '\\' && _i + 1 < _s.Length && _s[_i + 1] == '\\') || string.CompareOrdinal(_s, _i, "\\end", 0, 4) == 0 || string.CompareOrdinal(_s, _i, "\\right", 0, 6) == 0 && !char.IsLetter(_i + 6 < _s.Length ? _s[_i + 6] : ' ')) break;
                var a = Atom(); if (a == null) break; a = Scripts(a); Ws(); if (_i < _s.Length && _s[_i] == '/') { _i++; Ws(); var b = Atom(); if (b != null) { b = Scripts(b); a = new() { new XElement(M + "f", A("num", a), A("den", b)) }; } }
                l.AddRange(a);
            }
            foreach (var d in l) d.Attribute("paren")?.Remove(); foreach (var d in l.SelectMany(x => x.Descendants())) d.Attribute("paren")?.Remove(); return l;
        }
        private List<XElement> Scripts(List<XElement> a)
        {
            List<XElement> sub = null, sup = null; for (; ; ) { Ws(); if (_i < _s.Length && _s[_i] == '_' && sub == null) { _i++; sub = Atom() ?? new(); } else if (_i < _s.Length && _s[_i] == '^' && sup == null) { _i++; sup = Atom() ?? new(); } else if (_i < _s.Length && _s[_i] == '\'' && sup == null) { _i++; sup = new() { R("′") }; } else break; }
            if (a.Count == 1 && a[0].Name == M + "nary") { var n = a[0]; if (sub == null) n.Element(M + "naryPr").Add(V("subHide", "1")); if (sup == null) n.Element(M + "naryPr").Add(V("supHide", "1")); Ws(); var body = _i < _s.Length && _s[_i] != ')' && _s[_i] != '}' ? Atom() : null; if (body != null) body = Scripts(body); n.Add(A("sub", sub ?? new()), A("sup", sup ?? new()), new XElement(M + "e", body)); return a; }
            if (a.Count == 1 && (string)a[0].Attribute("fn") == "lim" && sub != null) { a[0].Attribute("fn").Remove(); return new() { new XElement(M + "limLow", A("e", a), A("lim", sub)), R(" ") }; }
            foreach (var x in a) x.Attribute("fn")?.Remove();
            if (sub != null && sup != null) return new() { new XElement(M + "sSubSup", new XElement(M + "e", a), A("sub", sub), A("sup", sup)) }; if (sub != null) return new() { new XElement(M + "sSub", new XElement(M + "e", a), A("sub", sub)) }; if (sup != null) return new() { new XElement(M + "sSup", new XElement(M + "e", a), A("sup", sup)) }; return a;
        }
        private List<XElement> Atom()
        {
            Ws(); if (_i >= _s.Length) return null; char c = _s[_i];
            if (c == '{') { _i++; var l = Seq('}'); if (_i < _s.Length) _i++; return l; }
            if (c is '(' or '[' or '|') { char e = c == '(' ? ')' : c == '[' ? ']' : '|'; int save = _i++; var l = Seq(e); if (_i < _s.Length && _s[_i] == e) { _i++; var d = new XElement(M + "d", new XElement(M + "dPr", V("begChr", c.ToString()), V("endChr", e.ToString())), new XElement(M + "e", l)); if (c == '(') d.Add(new XAttribute("paren", 1)); return new() { d }; } _i = save + 1; return new() { R(c.ToString()) }; }
            if (c == '\\')
            {
                int s = ++_i; while (_i < _s.Length && char.IsLetter(_s[_i])) _i++; if (_i == s && _i < _s.Length) _i++; string w = _s.Substring(s, _i - s);
                switch (w)
                {
                    case "frac": { var n = Atom(); var d = Atom(); return new() { new XElement(M + "f", A("num", n ?? new()), A("den", d ?? new())) }; }
                    case "binom": { var n = Atom(); var d = Atom(); return new() { new XElement(M + "d", new XElement(M + "e", new XElement(M + "f", new XElement(M + "fPr", V("type", "noBar")), A("num", n ?? new()), A("den", d ?? new())))) }; }
                    case "sqrt": { Ws(); List<XElement> deg = null; if (_i < _s.Length && _s[_i] == '[') { _i++; deg = Seq(']'); if (_i < _s.Length) _i++; } var b = Atom(); return new() { new XElement(M + "rad", new XElement(M + "radPr", deg == null ? V("degHide", "1") : null), new XElement(M + "deg", deg), A("e", b ?? new())) }; }
                    case "hat": case "bar": case "vec": case "dot": case "ddot": case "tilde": case "overline": { var b = Atom(); return new() { new XElement(M + "acc", new XElement(M + "accPr", V("chr", w switch { "bar" or "overline" => "̅", "vec" => "⃗", "dot" => "̇", "ddot" => "̈", "tilde" => "̃", _ => "̂" })), A("e", b ?? new())) }; }
                    case "text": case "mathrm": { Ws(); if (_i < _s.Length && _s[_i] == '{') { int e = _s.IndexOf('}', _i); if (e > 0) { var t = _s.Substring(_i + 1, e - _i - 1); _i = e + 1; return new() { R(t, true) }; } } return new(); }
                    case "boxed": { var b = Atom(); return new() { new XElement(M + "borderBox", A("e", b ?? new())) }; }
                    case "left": { string a = Ch(); var l = Seq('\x1'); string z = ""; if (string.CompareOrdinal(_s, _i, "\\right", 0, 6) == 0) { _i += 6; z = Ch(); } return new() { new XElement(M + "d", new XElement(M + "dPr", V("begChr", a), V("endChr", z)), new XElement(M + "e", l)) }; }
                    case "begin": { string env = Name(); var rows = new List<XElement>(); var row = new XElement(M + "mr"); int guard = 0; while (_i < _s.Length && guard++ < 500) { row.Add(new XElement(M + "e", Seq('\x1'))); if (_i >= _s.Length) break; if (_s[_i] == '&') { _i++; continue; } if (string.CompareOrdinal(_s, _i, "\\\\", 0, 2) == 0) { _i += 2; rows.Add(row); row = new XElement(M + "mr"); continue; } if (string.CompareOrdinal(_s, _i, "\\end", 0, 4) == 0) { _i += 4; Name(); break; } _i++; } rows.Add(row); var m = env == "cases" || env == "aligned" ? new XElement(M + "eqArr", rows.Select(r => new XElement(M + "e", r.Elements(M + "e").SelectMany((e, k) => (k > 0 && env == "cases" ? new[] { R(" ") } : new XElement[0]).Concat(e.Elements()))))) : new XElement(M + "m", rows); var (b0, b1) = env switch { "pmatrix" => ("(", ")"), "bmatrix" => ("[", "]"), "vmatrix" => ("|", "|"), "cases" => ("{", ""), _ => (null, null) }; return new() { b0 == null ? m : new XElement(M + "d", new XElement(M + "dPr", V("begChr", b0), V("endChr", b1)), new XElement(M + "e", m)) }; }
                }
                if (Nary.TryGetValue(w, out var ch)) return new() { new XElement(M + "nary", new XElement(M + "naryPr", V("chr", ch), V("limLoc", w.Contains("int") ? "subSup" : "undOvr"))) };
                if (Func.Contains(w)) { var r = R(w == "lim" ? w : w + " ", true); r.Add(new XAttribute("fn", w)); return new() { r }; }
                return new() { R(Sym.TryGetValue(w, out var sy) ? sy : w) };
            }
            if (c is '√') { _i++; var b = Atom(); return new() { new XElement(M + "rad", new XElement(M + "radPr", V("degHide", "1")), new XElement(M + "deg"), A("e", b ?? new())) }; }
            if (c is '∑' or '∏' or '∫' or '∮' or '∬') { _i++; return new() { new XElement(M + "nary", new XElement(M + "naryPr", V("chr", c.ToString()), V("limLoc", c is '∑' or '∏' ? "undOvr" : "subSup"))) }; }
            if (char.IsDigit(c)) { int s = _i; while (_i < _s.Length && (char.IsDigit(_s[_i]) || (_s[_i] == '.' && _i + 1 < _s.Length && char.IsDigit(_s[_i + 1])))) _i++; return new() { R(_s.Substring(s, _i - s)) }; }
            foreach (var fn in Func.OrderByDescending(f => f.Length)) if (string.CompareOrdinal(_s, _i, fn, 0, fn.Length) == 0 && (_i + fn.Length >= _s.Length || !char.IsLetter(_s[_i + fn.Length]))) { _i += fn.Length; var r = R(fn == "lim" ? fn : fn + " ", true); r.Add(new XAttribute("fn", fn)); return new() { r }; }
            _i++; return new() { R(c switch { '*' => "×", '-' => "−", _ => c.ToString() }) };
        }
        private string Ch() { Ws(); if (_i >= _s.Length) return ""; if (_s[_i] == '\\' && _i + 1 < _s.Length) { _i += 2; return _s[_i - 1].ToString(); } string r = _s[_i++].ToString(); return r == "." ? "" : r; }
        private string Name() { Ws(); if (_i < _s.Length && _s[_i] == '{') { int e = _s.IndexOf('}', _i); if (e > 0) { var n = _s.Substring(_i + 1, e - _i - 1); _i = e + 1; return n; } } return ""; }
        /// <summary>読み込んだ OMML を編集用の行形式に戻す。</summary>
        public static string FromOmml(string omml)
        {
            string arg(XElement e, string n) => string.Concat(e.Element(M + n)?.Elements().Select(f) ?? new string[0]); string g(string s) => "{" + s + "}";
            string f(XElement e) => e.Name.LocalName switch
            {
                "r" => string.Concat(e.Elements(M + "t").Select(t => t.Value)),
                "f" => "\\frac" + g(arg(e, "num")) + g(arg(e, "den")),
                "rad" => "\\sqrt" + (arg(e, "deg") is { Length: > 0 } d ? "[" + d + "]" : "") + g(arg(e, "e")),
                "sSup" => g(arg(e, "e")) + "^" + g(arg(e, "sup")),
                "sSub" => g(arg(e, "e")) + "_" + g(arg(e, "sub")),
                "sSubSup" => g(arg(e, "e")) + "_" + g(arg(e, "sub")) + "^" + g(arg(e, "sup")),
                "nary" => ((string)e.Element(M + "naryPr")?.Element(M + "chr")?.Attribute(M + "val") ?? "∫") + (arg(e, "sub") is { Length: > 0 } b ? "_" + g(b) : "") + (arg(e, "sup") is { Length: > 0 } p ? "^" + g(p) : "") + g(arg(e, "e")),
                "func" => arg(e, "fName") + g(arg(e, "e")),
                "limLow" => arg(e, "e") + "_" + g(arg(e, "lim")),
                "d" => ((string)e.Element(M + "dPr")?.Element(M + "begChr")?.Attribute(M + "val") ?? "(") is var o && ((string)e.Element(M + "dPr")?.Element(M + "endChr")?.Attribute(M + "val") ?? ")") is var c ? "\\left" + (o == "" ? "." : o == "{" ? "\\{" : o) + string.Concat(e.Elements(M + "e").SelectMany(x => x.Elements()).Select(f)) + "\\right" + (c == "" ? "." : c == "}" ? "\\}" : c) : "",
                "m" => "\\begin{matrix}" + string.Join("\\\\", e.Elements(M + "mr").Select(r => string.Join("&", r.Elements(M + "e").Select(x => string.Concat(x.Elements().Select(f)))))) + "\\end{matrix}",
                "eqArr" => "\\begin{aligned}" + string.Join("\\\\", e.Elements(M + "e").Select(x => string.Concat(x.Elements().Select(f)))) + "\\end{aligned}",
                "acc" => "\\hat" + g(arg(e, "e")),
                _ => e.Name.LocalName.EndsWith("Pr") ? "" : string.Concat(e.Elements().Select(f))
            };
            try { return f(XElement.Parse(omml)); } catch (System.Xml.XmlException) { return ""; }
        }
    }
}
