using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using Karubun.Core;

namespace Karubun.UI
{
    /// <summary>Windows 標準のスペルチェッカー。辞書を同梱しない。</summary>
    internal sealed class Speller
    {
        [ComImport, Guid("8E018A9D-2415-4677-BF08-794EA61F94BB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] private interface IFactory { void L(out IntPtr v); [PreserveSig] int IsSupported([MarshalAs(UnmanagedType.LPWStr)] string l, out int v); [PreserveSig] int Create([MarshalAs(UnmanagedType.LPWStr)] string l, [MarshalAs(UnmanagedType.Interface)] out IChecker c); }
        [ComImport, Guid("B6FD0B71-E2BC-4653-8D05-F197E412770B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] private interface IChecker { void Lang([MarshalAs(UnmanagedType.LPWStr)] out string v); [PreserveSig] int Check([MarshalAs(UnmanagedType.LPWStr)] string t, out IErrors e); [PreserveSig] int Suggest([MarshalAs(UnmanagedType.LPWStr)] string w, out System.Runtime.InteropServices.ComTypes.IEnumString e); [PreserveSig] int Add([MarshalAs(UnmanagedType.LPWStr)] string w); [PreserveSig] int Ignore([MarshalAs(UnmanagedType.LPWStr)] string w); }
        [ComImport, Guid("803E3BD4-2828-4410-8290-418D1D73C762"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] private interface IErrors { [PreserveSig] int Next([MarshalAs(UnmanagedType.Interface)] out IError e); }
        [ComImport, Guid("B7C82D61-FBE8-4B47-9B27-6C0D2E0DE0A3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] private interface IError { void Start(out uint v); void Len(out uint v); void Act(out int v); void Rep([MarshalAs(UnmanagedType.LPWStr)] out string v); }
        private static IFactory _f; private static bool _bad; private readonly IChecker _c; private Speller(IChecker c) { _c = c; }
        private static readonly Dictionary<string, Speller> All = new();
        public static Speller For(string lang)
        {
            if (_bad) return null; if (All.TryGetValue(lang, out var s)) return s;
            try { _f ??= (IFactory)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("7AB36653-1796-484B-BDFA-E74F1DB7C1DC"))); s = _f.IsSupported(lang, out int ok) == 0 && ok != 0 && _f.Create(lang, out var c) == 0 ? new Speller(c) : null; } catch (Exception e) when (e is COMException or InvalidCastException) { _bad = true; return null; }
            return All[lang] = s;
        }
        public List<(int O, int L)> Check(string t) { var l = new List<(int, int)>(); if (_c.Check(t, out var e) != 0 || e == null) return l; while (e.Next(out var x) == 0 && x != null) { x.Start(out uint s); x.Len(out uint n); l.Add(((int)s, (int)n)); Marshal.ReleaseComObject(x); } Marshal.ReleaseComObject(e); return l; }
        public List<string> Suggest(string w) { var l = new List<string>(); if (_c.Suggest(w, out var e) < 0 || e == null) return l; var b = new string[1]; while (e.Next(1, b, IntPtr.Zero) == 0) l.Add(b[0]); Marshal.ReleaseComObject(e); return l; }
        public void Add(string w) => _c.Add(w);
    }

    public sealed partial class MainWindow
    {
        private static readonly HashSet<string> Ignored = new(); private bool _spellDirty = true; private DispatcherTimer _spellT; private (string S, int P) _spellAt; private readonly Dictionary<Paragraph, List<(int O, int L, string Fix)>> _spellCache = new();
        private static readonly (string P, string Fix)[] Proof = { ("まず最初に", "最初に"), ("一番最後", "最後"), ("後で後悔", "後悔"), ("頭痛が痛い", "頭が痛い"), ("必ず必要", "必要"), ("各々それぞれ", "それぞれ"), ("従来から", "従来"), ("返事を返す", "返事をする"), ("違和感を感じ", "違和感を覚え"), ("被害を被", "被害を受け"), ("過半数を超え", "半数を超え"), ("約(\\d+)(人|個|件|円)(ほど|くらい)", "約$1$2"), ("(.{1})をを", "$1を"), ("はは(?!は|、)", null), ("にに(?!に)", "に"), ("食べれ(る|ない|ます)", "食べられ$1"), ("見れ(る|ない|ます)", "見られ$1"), ("来れ(る|ない|ます)", "来られ$1"), ("とゆう", "という"), ("すいません", "すみません"), ("こんにちわ", "こんにちは"), ("ずつ(?!)", null), ("少しづつ", "少しずつ"), ("ひとつづつ", "ひとつずつ"), ("シュミレーション", "シミュレーション"), ("コミニュケーション", "コミュニケーション"), ("ふいんき", "ふんいき"), ("。。(?!。)", "。"), ("、、(?!、)", L.T("s_3")) };
        private List<(int O, int L, string Fix)> CheckPara(Paragraph p)
        {
            if (_spellCache.TryGetValue(p, out var r)) return r; r = new(); if (p.Len > 0 && p.F.Region == null)
            {
                string def = Ed.Doc.Styles.DefC.Lang; if (p.Text.Any(c => c is >= 'A' and <= 'z')) { string lang = p.Runs.Select(x => x.F.Lang).FirstOrDefault(x => x != null && !x.StartsWith("ja")) ?? (def != null && !def.StartsWith("ja") ? def : "en-US"); var sp = Speller.For(lang); if (sp != null) foreach (Match m in Regex.Matches(p.Text, @"[A-Za-zÀ-ÿ][A-Za-zÀ-ÿ'’]+")) { var run = p.RunAt(m.Index, out _); if (m.Length > 40 || run.F.NoProof == true || run.F.Link != null || run.F.Del != null || m.Value.Skip(1).Any(char.IsUpper) || (m.Index > 0 && (char.IsDigit(p.Text[m.Index - 1]) || p.Text[m.Index - 1] is '.' or '/' or '@' or '_' or '\\')) || (m.Index + m.Length < p.Len && (char.IsDigit(p.Text[m.Index + m.Length]) || p.Text[m.Index + m.Length] is '@' or '_' or '\\')) || Ignored.Contains(m.Value)) continue; if (sp.Check(m.Value).Count > 0) r.Add((m.Index, m.Length, null)); } }
                foreach (Match m in Regex.Matches(p.Text, @"\b([A-Za-z]+) \1\b")) r.Add((m.Index, m.Length, m.Groups[1].Value));
                if (Settings.On("proof")) foreach (var (pt, fx) in Proof) if (fx != null) foreach (Match m in Regex.Matches(p.Text, pt)) if (!Ignored.Contains(m.Value)) r.Add((m.Index, m.Length, m.Result(fx)));
            }
            if (_spellCache.Count > 20000) _spellCache.Clear(); return _spellCache[p] = r;
        }
        /// <summary>空き時間に少しずつ調べる。編集中の単語は離れるまで印を付けない。</summary>
        private void SpellTick()
        {
            if (!Settings.On("spell") || !_spellDirty || V.Composing || V.Busy || _master != null) return; var w = System.Diagnostics.Stopwatch.StartNew(); var d = Ed.Doc; if (!ReferenceEquals(_spellDoc, d)) { _spellDoc = d; _spellAt = (null, 0); _spellNew = new(); }
            bool started = _spellAt.S == null; foreach (var kv in d.Stories) { if (!started && kv.Key != _spellAt.S) continue; int from = started ? 0 : _spellAt.P; started = true; var f = kv.Value.Flat; for (int i = from; i < f.Length; i++) { if (w.ElapsedMilliseconds > 15) { _spellAt = (kv.Key, i); Dispatcher.BeginInvoke(new Action(SpellTick), DispatcherPriority.ApplicationIdle); return; } foreach (var (o, l, _) in CheckPara(f[i].P)) if (!(kv.Key == Ed.StoryId && i == Ed.Caret.P && Ed.Caret.O == o + l)) _spellNew.Add((kv.Key, i, o << 8 | Math.Min(255, l))); } }
            _spellDirty = false; _spellDoc = null; if (!_spellNew.SetEquals(_v1.Rd.Misspelled ?? new())) foreach (var v in Views) { v.Rd.Misspelled = _spellNew; v.Repaint(); }
        }
        private Doc _spellDoc; private HashSet<(string, int, int)> _spellNew = new(); private void ClearSpell() { foreach (var v in Views) { v.Rd.Misspelled = null; v.Repaint(); } }
        private (Pos A, Pos B, string Word)? SpellAt(Pos c) { if (c.P >= Ed.Story.Count) return null; foreach (var (o, l, _) in CheckPara(Ed.Para)) if (c.O >= o && c.O <= o + l) return (new Pos(c.P, o), new Pos(c.P, o + l), Ed.Para.Text.Substring(o, l)); return null; }
        private List<string> Suggest(string w) { foreach (var (o, l, f) in CheckPara(Ed.Para)) if (f != null && Ed.Para.Text.Substring(o, l) == w) return new() { f }; return Speller.For("en-US")?.Suggest(w) ?? new(); }
        private void AddWord(string w) { Speller.For("en-US")?.Add(w); Ignored.Add(w); _spellCache.Clear(); _spellDirty = true; }
        private void SpellDlg()
        {
            var f = new Form(L.T("spelling_and_grammar"), 460); var ctx = f.Note(""); ctx.Foreground = Ui.Ink; var t = f.Text(L.T("after_correction"), ""); var l = f.List(L.T("suggestion"), new string[0], 120); l.SelectionChanged += (_, _) => { if (l.SelectedItem is string s) t.Text = s; }; (string S, Pos A, Pos B, string W) cur = default; var from = (S: Ed.StoryId, P: new Pos(Ed.SelA.P, Ed.SelA.O)); bool wrapped = false;
            bool next()
            {
                for (int pass = 0; pass < 2; pass++) { for (int i = from.P.P; i < Ed.Doc[from.S].Count; i++) foreach (var (o, n, fx) in CheckPara(Ed.Doc[from.S][i]).OrderBy(x => x.O)) { if (i == from.P.P && o < from.P.O) continue; string p = Ed.Doc[from.S][i].Text, w = p.Substring(o, n); if (Ignored.Contains(w)) continue; cur = (from.S, new Pos(i, o), new Pos(i, o + n), w); if (Ed.StoryId != from.S) Ed.Enter(from.S, cur.A); Ed.Select(cur.A, cur.B); V.ShowCaret(); int a = Math.Max(0, o - 25); ctx.Text = "…" + p.Substring(a, o - a) + "【" + w + "】" + p.Substring(o + n, Math.Min(25, p.Length - o - n)) + "…"; var sg = fx != null ? new List<string> { fx } : Speller.For("en-US")?.Suggest(w) ?? new(); l.ItemsSource = sg; t.Text = sg.FirstOrDefault() ?? w; return true; } if (wrapped) break; wrapped = true; from = (from.S, default); }
                f.W.Close(); Ui.Msg(L.T("check_complete")); return false;
            }
            void step(Action a) { a(); from = (cur.S, Ed.SelB > cur.A ? Ed.SelB : cur.B); next(); }
            var b1 = f.Btn(L.T("fix"), () => step(() => Ed.Replace(cur.A, cur.B, t.Text))); var b2 = f.Btn(L.T("fix_all"), () => step(() => { Ed.ReplaceAll(cur.W, t.Text, new FindOpt { Case = true, Word = cur.W[0] < 128 }); Ed.Select(Ed.Story.Clamp(cur.A), Ed.Story.Clamp(cur.A)); })); var b3 = f.Btn(L.T("ignore"), () => step(() => { })); var b4 = f.Btn(L.T("ignore_all"), () => step(() => { Ignored.Add(cur.W); _spellCache.Clear(); })); var b5 = f.Btn(L.T("add_to_dictionary"), () => step(() => AddWord(cur.W))); f.Row(b1, b2, b3, b4, b5); f.W.Loaded += (_, _) => Dispatcher.BeginInvoke(new Action(() => next())); f.Show(); _spellDirty = true;
        }
    }
}
