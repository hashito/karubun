using Karubun.Core;

namespace Karubun.Layout
{
    /// <summary>継承・テーマを解決済みの文字書式。</summary>
    public sealed class RChar
    {
        public FontFace L, E; public bool Bold, Italic; public double Size, Draw, Raise, Spacing, Scale = 1; // Draw = 実際の描画サイズ
        public string Color, Highlight, Shade, Underline, UColor, Emphasis, Glow; public bool Strike, DStrike, Caps, SmallCaps, Hidden, Outline, Shadow, Emboss, Imprint; public Border Border;
        public CharFmt Src; public Rev Ins, Del; public string Comments, Link; public bool FmtChanged;
    }

    /// <summary>行の中の一続き。文字か、幅を持つ箱（画像・数式など）。</summary>
    public sealed class Seg
    {
        public int Off, Len; public bool Atom;             // Atom: 複数グリフが 1 文字（フィールドなど）に対応
        public RChar F; public FontFace Face; public double Size, X, W; public ushort[] G; public float[] A; public string Text; public Box Box; public char Kind; // t=文字 b=箱 '\t' '\n' '\f' '\v'
        public string Leader; public bool Upright;         // Upright: 縦書きで正立させる
    }
    public abstract class Box { public double W, Asc, Desc; public InlineObj Obj; }
    public sealed class DrawBox : Box { public List<PItem> Inner; }
    public sealed class StackBox : Box { public List<(Seg S, double Dx, double Dy)> Parts = new(); public string Frame; public bool Upright; }
    public sealed class MathBoxRef : Box { public MathBox M; }
    public sealed class FormBox : Box { public Seg S; }

    public sealed class Line { public int Off, End; public double X, Y, H, Base, W; public Seg[] Segs; public char Break; public List<string> Notes; }

    public sealed class ParaLayout
    {
        public Line[] Lines; public double H; public Seg Label; public double LabelX; public ParaFmt F; public double Before, After; public List<(DrawObj O, int Off, int Line)> Floats; public Seg Drop; public double DropY;
        public Paragraph P; internal double KeyW; internal string KeyLabel; internal object KeyStyle, KeyCond; internal int KeyOpt; public bool Vertical;
    }

    public sealed class LayoutOpt
    {
        public bool Marks, FieldCodes, MergeHi; public string Markup = "all"; // all final original
        public string Mode = "print";                                  // print web draft outline
        public double WebWidth = 700; public int OutlineLevel = 9; public bool NoHF;
        public int Hash => (Marks ? 1 : 0) | (FieldCodes ? 2 : 0) | (Markup == "all" ? 4 : Markup == "final" ? 8 : 16);
    }

    /// <summary>段落を行に割る。</summary>
    public sealed partial class Engine
    {
        public Doc D; public LayoutOpt Opt = new(); public Dictionary<string, string> NoteNo = new(); public int PageNo = 1, Pages = 1, SectPages = 1; public string PageText = "1"; public string CurNote;
        private sealed class RefEq : IEqualityComparer<(object, object)> { public bool Equals((object, object) a, (object, object) b) => ReferenceEquals(a.Item1, b.Item1) && ReferenceEquals(a.Item2, b.Item2); public int GetHashCode((object, object) a) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(a.Item1) * 31 ^ System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(a.Item2); }
        private readonly Dictionary<(object, object), RChar> _rc = new(new RefEq());
        private readonly Dictionary<(object, object), (CharFmt C, ParaFmt P)> _base = new(new RefEq());
        private object _styleKey;

        private struct It { public int Off; public char Kind, Ch; public ushort G; public FontFace Face; public float Size, Adv; public RChar F; public Box Box; public bool Atom, Cjk; public DrawObj Float; public string Note; }
        private It[] _it = new It[256]; private int _n;

        public (CharFmt C, ParaFmt P) Base(string style, Cond cond)
        {
            if (cond == null || (cond.C == null && cond.P == null)) return D.Styles.Resolve(style);
            var st = (object)D.Styles[style] ?? D.Styles; if (_base.TryGetValue((st, cond), out var r)) return r;
            var c = D.Styles.DefC.Over(cond.C); var p = D.Styles.DefP.Over(cond.P); foreach (var s in D.Styles.ChainOf(style ?? D.Styles.DefaultPara)) { c = c.Over(s.C); p = p.Over(s.P); }
            return _base[(st, cond)] = (c, p);
        }
        private void CheckStyles() { if (!ReferenceEquals(_styleKey, D.Styles) || _rc.Count > 60000) { _rc.Clear(); _base.Clear(); _styleKey = D.Styles; } }

        public RChar Resolve(CharFmt bas, CharFmt direct)
        {
            if (_rc.TryGetValue((bas, direct), out var r)) return r;
            var f = bas.Over(D.Styles.ResolveChar(direct.Style)).Over(direct); var t = D.Theme; bool b = f.Bold == true, i = f.Italic == true;
            r = new RChar
            {
                Src = f,
                Bold = b,
                Italic = i,
                L = Fonts.Get(t.FontName(f.Font), b, i),
                E = Fonts.Get(t.FontName(f.FontEA ?? f.Font), b, i),
                Size = f.Size ?? 10.5,
                Spacing = f.Spacing ?? 0,
                Scale = f.Scale ?? 1,
                Raise = f.Raise ?? 0,
                Color = t.Hex(f.Color),
                Highlight = f.Highlight is "none" ? null : t.Hex(f.Highlight),
                Shade = t.Hex(f.Shade),
                Underline = f.Underline is null or "none" ? null : f.Underline,
                UColor = t.Hex(f.UColor),
                Emphasis = f.Emphasis is null or "none" ? null : f.Emphasis,
                Glow = t.Hex(f.Glow),
                Strike = f.Strike == true,
                DStrike = f.DStrike == true,
                Caps = f.Caps == true,
                SmallCaps = f.SmallCaps == true,
                Hidden = f.Hidden == true,
                Outline = f.Outline == true,
                Shadow = f.Shadow == true,
                Emboss = f.Emboss == true,
                Imprint = f.Imprint == true,
                Border = f.Border?.Visible == true ? f.Border : null,
                Ins = f.Ins,
                Del = f.Del,
                Comments = f.Comments,
                Link = f.Link,
                FmtChanged = f.OldRev != null
            };
            r.Draw = r.Size; if (f.VAlign == "superscript") { r.Draw *= 0.65; r.Raise += r.Size * 0.35; } else if (f.VAlign == "subscript") { r.Draw *= 0.65; r.Raise -= r.Size * 0.14; }
            return _rc[(bas, direct)] = r;
        }

        // ---- 文字 → グリフ ----
        private void Push(It it) { if (_n == _it.Length) Array.Resize(ref _it, _n * 2); _it[_n++] = it; }
        private static bool Ambig(char c) => c is '“' or '”' or '‘' or '’' or '…' or '‥' or '—' or '―' or '●' or '○' or '■' or '□' or '※' or '×' or '÷' or '→' or '←' or '↑' or '↓' or '①' or '°' or '±' || c is >= '①' and <= '➿';
        private void PushText(string s, RChar f, int off, bool atom, bool vertical, double pitch)
        {
            bool prevC = _n > 0 && _it[_n - 1].Cjk;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i]; int cp = c; bool sur = char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]); if (sur) cp = char.ConvertToUtf32(c, s[i + 1]);
                bool cjk = Editor.IsCjk(c) || (Ambig(c) && (prevC || (i + 1 < s.Length && Editor.IsCjk(s[i + 1])) || s.Length == 1)); double size = f.Draw;
                if (f.Caps) cp = cp < 0xFFFF ? char.ToUpperInvariant((char)cp) : cp; else if (f.SmallCaps && char.IsLower(c)) { cp = char.ToUpperInvariant(c); size *= 0.8; }
                if (c == ' ') cp = ' '; else if (c == '‑') cp = '-'; else if (c is '️' or '​' or '‍' or '­') { Push(new It { Off = atom ? off : off + i, Kind = 't', Ch = c, F = f, Face = f.L, Size = (float)size, Atom = atom, G = f.L.Glyph(' ') }); continue; }
                var face = Fonts.For(cjk ? f.E : f.L, cp, f.Bold, f.Italic, out ushort g); if (g == 0 && cp == 0x3000) g = face.Glyph(' ');
                double adv = cp == 0x3000 && g == face.Glyph(' ') ? size : face.Adv(g) * size; if (vertical && cjk) { g = face.Vert(g); adv = size * (face.Adv(g) < 0.6 ? face.Adv(g) < 0.01 ? 0 : 1 : 1); }
                adv = adv * f.Scale + f.Spacing; if (pitch > 0 && cjk) adv = Math.Max(adv, pitch * (adv > size * 0.75 ? 1 : 0.5));
                Push(new It { Off = atom ? off : off + i, Kind = 't', Ch = c, G = g, F = f, Face = face, Size = (float)size, Adv = (float)adv, Atom = atom, Cjk = cjk });
                if (sur) { i++; Push(new It { Off = atom ? off : off + i, Kind = 't', Ch = '‍', G = face.Glyph(' '), F = f, Face = face, Size = (float)size, Atom = atom, Cjk = cjk }); }
                prevC = cjk;
            }
        }
        /// <summary>1 行の単純な文字列を 1 つ以上の Seg にする（ラベル・ルビ・数式などに使う）。</summary>
        public List<Seg> Shape(string s, RChar f, double sizeMul = 1, bool vertical = false)
        {
            int save = _n; PushText(s, f, 0, false, vertical, 0); var l = MakeSegs(save, _n, 0, vertical); _n = save;
            if (sizeMul != 1) { double x = 0; foreach (var g in l) { g.Size *= sizeMul; for (int i = 0; i < g.A.Length; i++) g.A[i] *= (float)sizeMul; g.X = x; g.W *= sizeMul; x += g.W; } }
            return l;
        }
        private List<Seg> MakeSegs(int a, int b, double x, bool vertical)
        {
            var l = new List<Seg>();
            for (int i = a; i < b;)
            {
                var t = _it[i]; if (t.Float != null) { i++; continue; }
                if (t.Kind != 't') { l.Add(new Seg { Off = t.Off, Len = 1, F = t.F, Face = t.Face, Size = t.Size, X = x, W = t.Adv, Kind = t.Kind, Box = t.Box, Leader = t.Kind == '\t' ? t.Note : null }); x += t.Adv; i++; continue; }
                int j = i; while (j < b && _it[j].Kind == 't' && _it[j].Float == null && ReferenceEquals(_it[j].F, t.F) && ReferenceEquals(_it[j].Face, t.Face) && _it[j].Size == t.Size && _it[j].Atom == t.Atom && (!t.Atom || _it[j].Off == t.Off) && (!vertical || _it[j].Cjk == t.Cjk)) j++;
                var g = new ushort[j - i]; var ad = new float[j - i]; var ch = new char[j - i]; double w = 0; for (int k = i; k < j; k++) { g[k - i] = _it[k].G; ad[k - i] = _it[k].Adv; ch[k - i] = _it[k].Ch; w += _it[k].Adv; }
                l.Add(new Seg { Off = t.Off, Len = t.Atom ? 1 : j - i, Atom = t.Atom, F = t.F, Face = t.Face, Size = t.Size, X = x, W = w, G = g, A = ad, Text = new string(ch), Kind = 't', Upright = vertical && t.Cjk }); x += w; i = j;
            }
            return l;
        }

        public static string FieldText(Engine e, FieldObj f)
        {
            string c = f.Code.TrimStart(); int sp = c.IndexOf(' '); string k = (sp < 0 ? c : c.Substring(0, sp)).ToUpperInvariant();
            if (e.Opt.FieldCodes) return "{ " + c + " }";
            return k switch { "PAGE" => c.IndexOf("\\*", StringComparison.Ordinal) > 0 && c.Contains("roman") ? Numbering.Fmt(e.PageNo, "lowerRoman") : e.PageText, "NUMPAGES" => e.Pages.ToString(), "SECTIONPAGES" => e.SectPages.ToString(), "XE" or "TC" or "TA" or "NEXT" => e.Opt.Marks ? "{ " + c + " }" : "", _ => f.Result ?? "" };
        }
        private void Build(Paragraph p, CharFmt bas, double width, bool vertical, double pitch, ref bool vol, List<(DrawObj, int)> floats)
        {
            _n = 0; int off = 0;
            foreach (var r in p.Runs)
            {
                int o0 = off; off += r.Text.Length; var f = Resolve(bas, r.F);
                if ((f.Hidden && !Opt.Marks) || (Opt.Markup == "final" && f.Del != null) || (Opt.Markup == "original" && f.Ins != null)) continue;
                if (r.Obj == null)
                {
                    int s = 0; string t = r.Text;
                    for (int i = 0; i <= t.Length; i++)
                    {
                        char c = i < t.Length ? t[i] : '\0'; if (i < t.Length && c != '\t' && c != '\n' && c != '\f' && c != '\v') continue;
                        if (i > s) PushText(s == 0 && i == t.Length ? t : t.Substring(s, i - s), f, o0 + s, false, vertical, pitch);
                        if (i < t.Length) Push(new It { Off = o0 + i, Kind = c, Ch = c, F = f, Face = f.L, Size = (float)f.Draw });
                        s = i + 1;
                    }
                    continue;
                }
                switch (r.Obj)
                {
                    case FieldObj fo: { if (Opt.MergeHi && fo.Code.TrimStart().StartsWith("MERGEFIELD", StringComparison.OrdinalIgnoreCase)) f = Resolve(bas, (r.F ?? new CharFmt()) with { Highlight = "D6E4F5" }); if (fo.Code.IndexOf("PAGE", StringComparison.OrdinalIgnoreCase) >= 0) vol = true; string t = FieldText(this, fo); if (t.Length == 0) { Push(new It { Off = o0, Kind = 't', Ch = '​', F = f, Face = f.L, G = f.L.Glyph(' '), Size = (float)f.Draw, Atom = true }); break; } foreach (var (ln, i) in t.Split('\n').Select((x, i) => (x, i))) { if (i > 0) Push(new It { Off = o0, Kind = '\n', Ch = '\n', F = f, Face = f.L, Size = (float)f.Draw, Atom = true }); PushText(ln.Replace('\t', ' '), f, o0, true, vertical, 0); } break; }
                    case NoteRef nr: { vol = true; int st = _n; PushText(NoteNo.TryGetValue(nr.Id, out var no) ? no : "*", f, o0, true, vertical, 0); if (_n > st) _it[st].Note = nr.Id; break; }
                    case NoteNum: vol = true; PushText(CurNote != null && NoteNo.TryGetValue(CurNote, out var nn) ? nn : "*", f, o0, true, vertical, 0); break;
                    case DrawObj { Float: { } } d: floats.Add((d, o0)); Push(new It { Off = o0, Kind = 'a', Ch = '​', F = f, Float = d }); break;
                    case DrawObj d: { var bx = new DrawBox { Obj = d }; double a = Math.Abs(d.Rot % 180) * Math.PI / 180, w = d.W * Math.Abs(Math.Cos(a)) + d.H * Math.Abs(Math.Sin(a)), h = d.W * Math.Abs(Math.Sin(a)) + d.H * Math.Abs(Math.Cos(a)); bx.W = w; bx.Asc = h; if (d is ShapeObj so) { bx.Inner = ShapeText(so); vol = true; } Push(new It { Off = o0, Kind = 'b', Ch = Core.Run.ObjChar, F = f, Face = f.L, Size = (float)f.Draw, Adv = (float)w, Box = bx }); break; }
                    case StackObj so: { var bx = Stack(so, f, vertical); Push(new It { Off = o0, Kind = 'b', Ch = Core.Run.ObjChar, F = f, Face = f.E, Size = (float)f.Draw, Adv = (float)bx.W, Box = bx, Cjk = true }); break; }
                    case MathObj mo: { var m = MathBox.Parse(mo.Omml, this, f); Push(new It { Off = o0, Kind = 'b', Ch = Core.Run.ObjChar, F = f, Face = f.L, Size = (float)f.Draw, Adv = (float)m.W, Box = new MathBoxRef { M = m, W = m.W, Asc = m.Asc, Desc = m.Desc, Obj = mo } }); break; }
                    case FormObj fo: { string t = fo.Kind == "check" ? (fo.Value == "1" ? "☑" : "☐") : string.IsNullOrEmpty(fo.Value) ? (fo.Title ?? (fo.Kind == "drop" ? L.T("select") : fo.Kind == "date" ? L.T("select_a_date") : L.T("type_here"))) : fo.Value; PushText(t, fo.Kind != "check" && string.IsNullOrEmpty(fo.Value) ? Resolve(bas, GrayOf(r.F)) : f, o0, true, vertical, 0); break; }
                }
            }
        }
        private readonly Dictionary<CharFmt, CharFmt> _gray = new(); private CharFmt GrayOf(CharFmt f) { if (!_gray.TryGetValue(f, out var g)) _gray[f] = g = f with { Color = "808080" }; return g; }

        private StackBox Stack(StackObj so, RChar f, bool vertical)
        {
            var b = new StackBox { Obj = so, Upright = vertical }; List<Seg> m; double w(List<Seg> l) => l.Sum(s => s.W); void put(List<Seg> l, double dx, double dy) { foreach (var s in l) b.Parts.Add((s, dx, dy)); }
            double asc = f.E.Asc * f.Draw, desc = f.E.Desc * f.Draw;
            switch (so.Kind)
            {
                case "ruby": { m = Shape(so.Text, f, 1, vertical); var r = Shape(so.Over ?? "", f, 0.5, vertical); double mw = w(m), rw = w(r); b.W = Math.Max(mw, rw); if (rw < mw && r.Count == 1 && r[0].A.Length > 1) { double sp = (mw - rw) / r[0].A.Length; for (int i = 0; i < r[0].A.Length; i++) r[0].A[i] += (float)sp; r[0].W += sp * r[0].A.Length; put(r, sp / 2, -f.Draw * 0.92); } else put(r, (b.W - rw) / 2, -f.Draw * 0.92); put(m, (b.W - mw) / 2, 0); b.Asc = f.Draw * 0.92 + f.Draw * 0.5; b.Desc = desc; break; }
                case "circle": case "square": case "triangle": case "diamond": m = Shape(so.Text, f, so.Text.Length > 1 ? 0.5 : 0.7); b.W = f.Draw * 1.15; put(m, (b.W - w(m)) / 2, -f.Draw * (so.Text.Length > 1 ? 0.16 : 0.09)); b.Frame = so.Kind; b.Asc = asc; b.Desc = desc; break;
                case "tcy": m = Shape(so.Text, f); if (vertical) { double k = Math.Min(1, f.Draw / Math.Max(1, w(m))); if (k < 1) m = Shape(so.Text, f, k); b.W = f.Draw; } else b.W = w(m); put(m, vertical ? (b.W - w(m)) / 2 : 0, 0); b.Asc = asc; b.Desc = desc; break;
                default: { string a = so.Text, c = so.Over ?? ""; if (so.Over == null) { int h = (a.Length + 1) / 2; c = a.Substring(h); a = a.Substring(0, h); } var x = Shape(a, f, 0.5); var y = Shape(c, f, 0.5); string br = so.Kind == "warichu" ? "(" : null; double pad = br != null ? f.Draw * 0.35 : 0; b.W = Math.Max(w(x), w(y)) + pad * 2; put(x, pad, -f.Draw * 0.42); put(y, pad, f.Draw * 0.08); if (br != null) { put(Shape("(", f), 0, 0); put(Shape(")", f), b.W - pad, 0); } b.Asc = asc; b.Desc = desc; break; }
            }
            return b;
        }

        // ---- 改行位置 ----
        private const string NoStart = "、。，．・：；？！゛゜´｀¨＾ヽヾゝゞ々ー―‐／＼～∥｜…‥’”）〕］｝〉》」』】°′″℃¢％‰ぁぃぅぇぉっゃゅょゎァィゥェォッャュョヮヵヶ!%),.:;?]}｡｣､･ｧｨｩｪｫｬｭｮｯｰﾞﾟ", NoEnd = "‘“（〔［｛〈《「『【¥＄￡([{｢£$\\";
        private static readonly HashSet<char> HStart = new(NoStart), HEnd = new(NoEnd);
        private bool CanBreak(int i, bool kinsoku)
        {
            // i の後ろで改行できるか
            var a = _it[i]; if (i + 1 >= _n) return true; var b = _it[i + 1]; if (a.Kind is '\t') return true; if (b.Kind is '\n' or '\f' or '\v') return false;
            if (a.Ch is '‍' && a.Kind == 't' && a.Adv == 0 && i > 0) a.Ch = _it[i - 1].Ch; if (b.Ch is '‍' or '️') return false; if (a.Ch == '​' && a.Kind == 't') return !a.Atom; if (a.Ch == '­') return true;
            if (a.Ch is ' ' or '‑' || b.Ch is ' ' or '‑') return false; if (b.Ch == ' ') return false; if (a.Ch == ' ') return true; if (b.Kind == 'a') return false;
            if (kinsoku && (HStart.Contains(b.Ch) && (b.Cjk || a.Cjk || b.Ch < 128) || HEnd.Contains(a.Ch))) return false;
            if (a.Cjk || b.Cjk || a.Kind == 'b' || b.Kind == 'b') return true; return a.Ch is '-' or '–' && char.IsLetter(b.Ch);
        }

        public ParaLayout Layout(Paragraph p, double width, string label, Cond cond, SectProps sect, bool cache = true, Func<double, double, List<(double A, double B)>> avail = null)
        {
            CheckStyles(); bool vertical = sect.Vertical; int opt = Opt.Hash | (vertical ? 64 : 0) | ((int)(sect.GridPitch * 10) << 8);
            if (avail == null && cache && p.LayoutCache is ParaLayout c && c.KeyW == width && c.KeyLabel == label && ReferenceEquals(c.KeyStyle, D.Styles) && ReferenceEquals(c.KeyCond, cond) && c.KeyOpt == opt) return c;
            var (bc, bp) = Base(p.F.Style, cond); var num = p.F.Num ?? bp.Num; NumLevel lv = label == null ? null : D.Nums.Level(num, p.F.Lvl ?? bp.Lvl ?? 0);
            if (lv != null && p.F.Num != null) bp = bp with { IndL = lv.IndL, First = -lv.Hang }; var pf = bp.Over(p.F); var pl = new ParaLayout { P = p, F = pf, KeyW = width, KeyLabel = label, KeyStyle = D.Styles, KeyCond = cond, KeyOpt = opt, Before = pf.Before ?? 0, After = pf.After ?? 0, Vertical = vertical };
            double pitch = sect.GridChars > 0 ? width / sect.GridChars : 0; bool vol = false; var floats = new List<(DrawObj, int)>(); Build(p, bc, width, vertical, pitch, ref vol, floats);
            if (pf.AutoSpace != false && pitch == 0) for (int i = 0; i + 1 < _n; i++) { var a = _it[i]; var b = _it[i + 1]; if (a.Kind == 't' && b.Kind == 't' && a.Cjk != b.Cjk && a.Adv > 0 && (a.Cjk ? char.IsLetterOrDigit(a.Ch) && char.IsLetterOrDigit(b.Ch) : char.IsLetterOrDigit(b.Ch) && char.IsLetterOrDigit(a.Ch))) _it[i].Adv += a.Size * 0.25f; }

            var mark = Resolve(bc, p.Len > 0 && p.MarkF.Size == null && p.Runs[p.Runs.Length - 1].Obj == null ? p.Runs[p.Runs.Length - 1].F : p.MarkF);
            double indL = pf.IndL ?? 0, indR = pf.IndR ?? 0, first = pf.First ?? 0, grid = pf.SnapGrid == false ? 0 : sect.GridPitch; bool kin = pf.Kinsoku != false; string al = p.Runs.Length == 1 && p.Runs[0].Obj is MathObj ? "center" : pf.Align ?? "both"; int i0 = 0; double textStart = indL + first;
            if (lv != null && !string.IsNullOrEmpty(label))
            {
                var lf = Resolve(bc, LabelFmt(p, lv)); var ls = Shape(label, lf); pl.Label = Combine(ls); double lw = ls.Sum(s => s.W); pl.LabelX = indL + first - (lv.Align == "right" ? lw : lv.Align == "center" ? lw / 2 : 0); double e = pl.LabelX + lw;
                textStart = lv.Suffix == "nothing" ? e : lv.Suffix == "space" ? e + lf.L.Adv(lf.L.Glyph(' ')) * lf.Draw : e <= indL + 0.1 && first < 0 ? indL : NextTab(pf, e, indL).Pos;
            }
            double dropW = 0; int dropN = 0;
            if (pf.DropCap is > 1 and int dn && _n > 0 && _it[0].Kind == 't' && avail == null)
            {
                var f0 = _it[0].F; double lh = Math.Max((f0.E.Asc + f0.E.Desc) * f0.Size, grid), k = (lh * (dn - 1) + f0.Size * 0.95) / f0.Size; int save = _n; var d = MakeSegs(0, 1, 0, vertical)[0]; d.Size *= k; d.A[0] *= (float)k; d.W *= k; pl.Drop = d; dropW = d.W + 4; dropN = dn; i0 = 1; pl.DropY = lh * (dn - 1) + (lh - (f0.E.Asc + f0.E.Desc) * f0.Size) / 2 + f0.E.Asc * f0.Size;
            }
            var lines = new List<Line>(); double y = 0; int at = i0, guard = 0; bool firstLine = true; List<(double, double)> full = new() { (0, width) };
            while (at < _n || lines.Count == 0 || (_n > 0 && _it[_n - 1].Kind == '\n' && lines[lines.Count - 1].Break == _it[_n - 1].Kind && lines[lines.Count - 1].End == p.Len && at == _n && guard < 1000000))
            {
                bool tail = at >= _n && lines.Count > 0; var fm = at < _n ? _it[at].F : mark; double h0 = Math.Max((fm.E.Asc + fm.E.Desc) * fm.Size, grid); var iv = avail?.Invoke(y, h0) ?? full; double rowH = 0; bool any = false; int rowStart = lines.Count;
                foreach (var (A, B) in iv)
                {
                    double ls = Math.Max(A > 0.5 ? A : 0, firstLine ? textStart : indL); if (lines.Count < dropN) ls = Math.Max(ls, dropW + indL); double le = Math.Min(B, width - indR); if (le - ls < Math.Min(fm.Size * 1.2, width * 0.9) && avail != null) continue; if (le <= ls) le = ls + fm.Size;
                    var ln = Fit(ref at, ls, le, al, pf, indL, kin, width, mark, p.Len, grid, vertical); ln.Y = y; lines.Add(ln); any = true; rowH = Math.Max(rowH, ln.H); firstLine = false; if (at >= _n || ln.Break != '\0') break;
                }
                if (!any) { y += 4; if (++guard > 2000) { avail = null; } continue; }
                for (int k = rowStart; k < lines.Count; k++) if (lines[k].H < rowH) { lines[k].Base += rowH - lines[k].H; lines[k].H = rowH; }
                y += rowH; if (tail) break; if (lines.Count > 200000) break;
            }
            pl.Lines = lines.ToArray(); pl.H = y;
            if (floats.Count > 0) pl.Floats = floats.Select(f => (f.Item1, f.Item2, Math.Max(0, Array.FindIndex(pl.Lines, l => f.Item2 < l.End || l == pl.Lines[pl.Lines.Length - 1])))).ToList();
            if (avail == null && cache && !vol) p.LayoutCache = pl; return pl;
        }
        private readonly Dictionary<(object, object), CharFmt> _lf = new(new RefEq());
        private CharFmt LabelFmt(Paragraph p, NumLevel lv) { if (_lf.Count > 5000) _lf.Clear(); if (!_lf.TryGetValue((p.MarkF, lv), out var f)) _lf[(p.MarkF, lv)] = f = (p.MarkF with { Underline = null, Style = null, Link = null }).Over(lv.C); return f; }
        private static Seg Combine(List<Seg> l) { if (l.Count == 1) return l[0]; var s = new Seg { F = l[0].F, Face = l[0].Face, Size = l[0].Size, Kind = 't', G = l.SelectMany(x => ReferenceEquals(x.Face, l[0].Face) ? x.G : x.G.Select((_, i) => l[0].Face.Glyph(x.Text[i])).ToArray()).ToArray(), A = l.SelectMany(x => x.A).ToArray(), Text = string.Concat(l.Select(x => x.Text)) }; s.W = l.Sum(x => x.W); return s; }
        private TabStop NextTab(ParaFmt pf, double x, double indL)
        {
            TabStop best = null; if (pf.Tabs != null) foreach (var t in pf.Tabs) if (t.Kind != "clear" && t.Kind != "bar" && t.Pos > x + 0.5 && (best == null || t.Pos < best.Pos)) best = t;
            if (best == null && (pf.First ?? 0) < 0 && indL > x + 0.5) return new TabStop(indL); if (best != null) return best; double d = D.Set.DefaultTab; return new TabStop((Math.Floor(x / d + 0.001) + 1) * d);
        }

        private double Squeeze(int i) { ref var t = ref _it[i]; return t.Kind == 't' && !t.Atom && t.Ch is '、' or '。' or '，' or '．' or '「' or '」' or '『' or '』' or '（' or '）' or '〔' or '〕' or '［' or '］' or '〈' or '〉' or '《' or '》' or '【' or '】' && t.Float == null && t.Size > 0 ? t.Size * 0.5 : 0; }
        private Line Fit(ref int at, double xs, double xe, string al, ParaFmt pf, double indL, bool kin, double width, RChar mark, int plen, double grid, bool vertical)
        {
            int i = at, last = -1, end = _n, lastTab = -1; double x = xs, sq = 0; bool hang = false; char brk = '\0';
            for (; i < _n; i++)
            {
                ref var t = ref _it[i];
                if (t.Kind is '\n' or '\f' or '\v') { t.Adv = 0; brk = t.Kind; end = i + 1; break; }
                if (t.Kind == '\t')
                {
                    var ts = NextTab(pf, x, indL); double stop = ts.Kind == "right" && ts.Pos > xe ? Math.Max(xe, x) : ts.Pos; if (stop > xe && ts.Kind == "left" && i > at && x > xe - 1) { end = i; break; }
                    if (ts.Kind is "right" or "center" or "decimal") { double w = 0; for (int k = i + 1; k < _n && _it[k].Kind is 't' or 'b' && k < _n; k++) { if (ts.Kind == "decimal" && _it[k].Ch == '.') break; w += _it[k].Adv; } t.Adv = (float)Math.Max(ts.Kind == "right" && w > stop - x ? 2 : 0, stop - x - (ts.Kind == "center" ? w / 2 : w)); }
                    else t.Adv = (float)Math.Max(0, Math.Min(stop, Math.Max(xe, x + 1)) - x);
                    t.Note = ts.Leader == "none" ? null : ts.Leader; x += t.Adv; last = i + 1; lastTab = i; continue;
                }
                double z = i > at && kin ? Squeeze(i) : 0;
                if (x + t.Adv > xe + 0.05 + sq + z && !(t.Ch is ' ' && t.Kind == 't') && i > at && t.Adv > 0 && !(lastTab >= 0 && x + t.Adv <= width + 0.6 && pf.Tabs != null))
                {
                    // 行末の句読点はぶら下げる
                    if (kin && t.Ch is '、' or '。' or '，' or '．' && x <= xe + 0.05 && al != "left" && CanBreak(i, kin)) { x += t.Adv; end = i + 1; i++; hang = true; break; }
                    end = last > at ? last : i; break;
                }
                x += t.Adv; sq += z; if (CanBreak(i, kin)) last = i + 1;
            }
            if (brk == '\0' && i >= _n) end = _n; if (end <= at && at < _n) end = at + 1; bool isLast = end >= _n || brk != '\0';
            if (end > at && _it[end - 1].Ch == '­' && !isLast) { var hy = _it[end - 1]; _it[end - 1].G = hy.F.L.Glyph('-'); _it[end - 1].Adv = hy.F.L.Adv(_it[end - 1].G) * hy.Size; _it[end - 1].Ch = '-'; }
            int trim = end; while (trim > at && (_it[trim - 1].Ch is ' ' && _it[trim - 1].Kind == 't' || _it[trim - 1].Kind is '\n' or '\f' or '\v')) trim--;
            double used = xs; for (int k = at; k < trim; k++) used += _it[k].Adv; double slack = xe - used, dx = 0;
            // 句読点と括弧の余白を、はみ出す分だけ詰める（1 文字につき半角まで）
            if (slack < -0.05 && sq > 0 && !hang) { double all = 0; for (int k = at + 1; k < trim; k++) all += Squeeze(k); if (all > 0) { double r = Math.Min(1, -slack / all); for (int k = at + 1; k < trim; k++) { double z = Squeeze(k); if (z > 0) _it[HEnd.Contains(_it[k].Ch) ? k - 1 : k].Adv -= (float)(z * r); } used += slack < 0 ? -Math.Min(-slack, all) : 0; slack = xe - used; } }
            if (al == "center") dx = slack / 2;
            else if (al == "right") dx = slack;
            else if (slack > 0.01 && (al == "distribute" || (al == "both" && !isLast)) && trim - at > 1)
            {
                int gaps = 0; bool gap(int k) => _it[k].Float == null && _it[k].Adv > 0 && (al == "distribute" || _it[k].Ch is ' ' or '　' || _it[k].Cjk || _it[k + 1].Cjk); for (int k = Math.Max(at, lastTab + 1); k < trim - 1; k++) if (gap(k)) gaps++;
                if (gaps > 0 && (al == "distribute" || slack < (xe - xs) * 0.5)) { float add = (float)(slack / gaps); for (int k = Math.Max(at, lastTab + 1); k < trim - 1; k++) if (gap(k)) _it[k].Adv += add; }
            }
            if (dx < 0) dx = 0;
            // 行の高さ
            double asc = 0, desc = 0; List<string> notes = null; void ext(RChar f, FontFace face, double sz) { asc = Math.Max(asc, face.Asc * sz + Math.Max(0, f.Raise)); desc = Math.Max(desc, face.Desc * sz + Math.Max(0, -f.Raise)); }
            RChar pf0 = null; FontFace pfc = null; for (int k = at; k < end; k++) { ref var t = ref _it[k]; if (t.Note != null && t.Kind == 't') (notes ??= new()).Add(t.Note); if (t.Box != null) { asc = Math.Max(asc, t.Box.Asc + t.F.Raise); desc = Math.Max(desc, t.Box.Desc - t.F.Raise); continue; } if (t.Float != null || (ReferenceEquals(t.F, pf0) && ReferenceEquals(t.Face, pfc))) continue; pf0 = t.F; pfc = t.Face; ext(t.F, t.Face, t.F.Draw < t.F.Size ? t.F.Draw : t.Size); }
            if (asc == 0) ext(mark, mark.E, mark.Size); double h = asc + desc, H, rule = pf.Line ?? 1, bas;
            if (pf.LineRule == "exact") { H = rule; bas = H - desc - Math.Max(0, (H - h) / 2) * (H > h ? 1 : 0); if (H < h) bas = asc - (h - H) * 0.8; }
            else if (pf.LineRule == "atLeast") { H = Math.Max(rule, grid > 0 ? Math.Ceiling(h / grid - 0.02) * grid : h); bas = (H - h) + asc; if (grid > 0) bas = (H - h) / 2 + asc; }
            else if (grid > 0) { H = Math.Max(Math.Ceiling(h / grid - 0.02) * grid * rule, h * Math.Min(1, rule)); bas = (Math.Min(H, Math.Ceiling(h / grid - 0.02) * grid) - h) / 2 + asc; if (rule > 1) bas += H - Math.Ceiling(h / grid - 0.02) * grid; }
            else { H = h * rule; bas = asc + (rule > 1 ? 0 : (H - h)); }
            var segs = MakeSegs(at, end, xs + dx, vertical); int o0 = at < _n ? _it[at].Off : plen, o1 = end < _n ? _it[end].Off : plen; if (end < _n && end > at && _it[end].Off == _it[end - 1].Off) o1 = _it[end].Off;
            var line = new Line { Off = lines0(at, o0), End = o1, X = xs + dx, H = H, Base = bas, W = used - xs, Segs = segs.ToArray(), Break = brk, Notes = notes }; at = end; return line;
            int lines0(int a, int o) => a == 0 ? 0 : o;
        }

        // ---- 位置 ⇔ 座標（行内） ----
        public static double XOf(Line l, int off)
        {
            double x = l.X; foreach (var s in l.Segs) { if (off <= s.Off) return s.X; if (off < s.Off + s.Len) { if (s.Atom || s.G == null) return s.X; double w = s.X; for (int i = 0; i < off - s.Off; i++) w += s.A[i]; return w; } x = s.X + s.W; }
            return x;
        }
        public static int OffAt(Line l, double x, string text)
        {
            foreach (var s in l.Segs)
            {
                if (s.Kind is '\n' or '\f' or '\v') return s.Off; if (x < s.X) return s.Off; if (x >= s.X + s.W) continue;
                if (s.Atom || s.G == null) return x < s.X + s.W / 2 ? s.Off : s.Off + s.Len; double w = s.X; for (int i = 0; i < s.A.Length; i++) { if (x < w + s.A[i] / 2) return Snap(text, s.Off + i); w += s.A[i]; }
                return Snap(text, s.Off + s.Len);
            }
            if (l.Segs.Length == 0) return l.Off; var q = l.Segs[l.Segs.Length - 1]; return q.Kind is '\n' or '\f' or '\v' ? q.Off : Math.Max(q.Off + q.Len, Math.Min(l.End, q.Off + q.Len));
        }
        private static int Snap(string t, int o) => o > 0 && o < t.Length && char.IsLowSurrogate(t[o]) ? o - 1 : o;
    }
}
