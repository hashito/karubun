using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Karubun.Core;
using Karubun.IO;
using Path = System.IO.Path;

namespace Karubun.UI
{
    /// <summary>
    /// AI からのリクエスト（かる AI 操作・プロトコル 1）を受けて実行する。UI のスレッドで呼ぶ。
    /// 画面ありでは最後に前面に出た窓が相手。画面なし（--headless）では文書のモデルを直接いじり、コマンドの実行と画面の写しのときだけ画面の外に窓を作る。
    /// </summary>
    public static class AiHost
    {
        public const int Protocol = 1;
        public static bool Headless; private static Editor _hed; private static string _hpath; private static MainWindow _hwin; private static int _shots;
        public static readonly string[] Methods = { "hello", "help", "commands", "run", "state", "select", "read", "write", "open", "save", "saveAs", "export", "undo", "redo", "screenshot", "close" };
        private static readonly Dictionary<string, List<Dictionary<string, object>>> Schema = new();
        /// <summary>画面なしで close を受けたら true（呼び出し側が終わる）。</summary>
        public static bool Closed;

        public static void Init()
        {
            // AI からの実行中に、共通の部品を通らない窓が出たら閉じて記録する（固まらないための最後の守り）
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) =>
            {
                if (!Ai.Active || s is MainWindow || s is not Window w) return; Ai.Blocked.Add(w.Title ?? w.GetType().Name);
                w.Dispatcher.BeginInvoke(new Action(() => { try { w.Close(); } catch (InvalidOperationException) { } }));
            }));
        }
        public static void StartHeadless(Doc d, string path) { Headless = true; _hwin = null; Closed = false; _hed = new Editor(d) { Author = Settings.Get("author", Environment.UserName), FilePath = path ?? "" }; _hpath = path; }

        // ---- 相手 ----
        private static MainWindow GuiWin(bool need)
        {
            var all = Application.Current.Windows.OfType<MainWindow>().Where(w => !w.AiHidden && w.IsLoaded).ToList();
            var w0 = MainWindow.LastActive != null && all.Contains(MainWindow.LastActive) ? MainWindow.LastActive : all.FirstOrDefault();
            if (w0 == null && need) { w0 = new MainWindow(); w0.Show(); Flush(); }
            return w0;
        }
        /// <summary>コマンド・画面の写しに使う窓。画面なしでは、ここで初めて画面の外に作る。</summary>
        private static MainWindow Win()
        {
            if (!Headless) return GuiWin(true);
            if (_hwin == null)
            {
                var ed = _hed; _hwin = MainWindow.MakeHidden(ed.Doc, _hpath); Flush(); if (ed.Dirty) _hwin.Ed.MarkDirty();
                if (ed.StoryId == Doc.Main) _hwin.Ed.Select(ed.Anchor, ed.Caret); _hed = _hwin.Ed;
            }
            return _hwin;
        }
        private static Editor Ed => Headless ? _hed : GuiWin(true).Ed;
        private static string FilePath => Headless ? _hpath : GuiWin(true).FilePath;

        /// <summary>ためている UI の処理（再描画・状態の更新）を流す。</summary>
        public static void Flush() { var f = new DispatcherFrame(); Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => f.Continue = false)); Dispatcher.PushFrame(f); }

        // ---- 入口 ----
        /// <summary>1 行の JSON リクエストを処理して 1 行の JSON を返す。</summary>
        public static string HandleLine(string line)
        {
            object id = null;
            try
            {
                var req = Ai.Json.DeserializeObject(line) as Dictionary<string, object> ?? throw new AiError("bad_request", L.T("the_request_must_be_a_json"));
                req.TryGetValue("id", out id); string m = req.TryGetValue("method", out var mv) ? Convert.ToString(mv) : null; if (string.IsNullOrEmpty(m)) throw new AiError("bad_request", L.T("method_is_missing"));
                var p = req.TryGetValue("params", out var pv) ? pv as Dictionary<string, object> ?? new() : new();
                return Reply(id, true, Handle(m, p));
            }
            catch (AiError e) { return Reply(id, false, Err(e)); }
            catch (ArgumentException e) { return Reply(id, false, new Dictionary<string, object> { ["code"] = "bad_request", ["message"] = L.T("cannot_read_json") + e.Message }); }
            catch (InvalidOperationException e) { return Reply(id, false, new Dictionary<string, object> { ["code"] = "bad_request", ["message"] = L.T("cannot_read_json") + e.Message }); }
            catch (Exception e) when (e is not OutOfMemoryException and not StackOverflowException) { Program.Log(e); Ai.End(); return Reply(id, false, new Dictionary<string, object> { ["code"] = "internal", ["message"] = L.T("a_problem_occurred_during_processing") + e.Message }); }
        }
        public static Dictionary<string, object> Err(AiError e) { var d = new Dictionary<string, object> { ["code"] = e.Code, ["message"] = e.Message }; if (e.Need != null) d["need"] = e.Need; return d; }
        public static string Reply(object id, bool ok, object body) { var d = new Dictionary<string, object> { ["id"] = id, ["ok"] = ok }; d[ok ? "result" : "error"] = body; return Ascii(Ai.ToJson(d)); }
        /// <summary>日本語を \uXXXX にする（受け取る側の文字コードの設定に関係なく読めるように）。</summary>
        public static string Ascii(string s) { var b = new System.Text.StringBuilder(s.Length + 16); foreach (char c in s) if (c < 128) b.Append(c); else b.Append("\\u").Append(((int)c).ToString("x4")); return b.ToString(); }

        /// <summary>メソッドを実行する。失敗は AiError。</summary>
        public static object Handle(string method, Dictionary<string, object> p)
        {
            p ??= new();
            if (method == "run") return Run(p);
            Ai.Begin(p);
            try
            {
                object r = method switch
                {
                    "hello" => Hello(),
                    "help" => new Dictionary<string, object> { ["text"] = HelpText() },
                    "commands" => Commands(p),
                    "state" => State(),
                    "select" => Select(p),
                    "read" => Read(p),
                    "write" => Write(p),
                    "open" => Open(p),
                    "save" => Save(false),
                    "saveAs" => Save(true),
                    "export" => Export(p),
                    "undo" => UndoRedo(true),
                    "redo" => UndoRedo(false),
                    "screenshot" => Screenshot(p),
                    "close" => Close(p),
                    _ => throw new AiError("unknown_method", L.T("no_such_method") + method + L.T("s") + string.Join(" / ", Methods) + L.T("s_2")),
                };
                if (Ai.Blocked.Count > 0) throw new AiError("modal_blocked", L.T("closed_because_the_ai_triggered_action") + string.Join(L.T("s_3"), Ai.Blocked));
                if (r is Dictionary<string, object> d && Ai.Messages.Count > 0) d["messages"] = Ai.Messages.ToArray();
                return r;
            }
            finally { Ai.End(); }
        }

        public static string Version { get { var v = typeof(AiHost).Assembly.GetName().Version; return $"{v.Major}.{v.Minor}.{v.Build}"; } }
        private static Dictionary<string, object> Hello() => new() { ["app"] = "karubun", ["name"] = L.T("karu_bun"), ["version"] = Version, ["protocol"] = Protocol, ["lang"] = L.Lang, ["pid"] = Process.GetCurrentProcess().Id, ["headless"] = Headless, ["methods"] = Methods };
        public static string HelpText() { using var s = typeof(AiHost).Assembly.GetManifestResourceStream(L.Lang == "ja" ? "ai.md" : "ai.en.md"); if (s == null) return L.T("see_docs_ai_md"); using var r = new StreamReader(s, System.Text.Encoding.UTF8); return r.ReadToEnd(); }

        // ---- commands / run ----
        private static object Commands(Dictionary<string, object> p)
        {
            var w = Win(); string q = Ai.Str("query"), one = Ai.Str("id"), lang = Ai.Str("lang"); string Tr(string s) => lang != null && s != null ? L.ToText(lang, s) : s; bool withArgs = Ai.Bool("args") ?? true;
            var list = w.Commands.Values.Where(c => one == null || c.Id == one).ToList();
            if (q != null) { var hit = w.Find(q, null).Select(c => c.Id).ToList(); list = list.Where(c => hit.Contains(c.Id)).OrderBy(c => hit.IndexOf(c.Id)).ToList(); }
            if (one != null && list.Count == 0) throw new AiError("unknown_command", L.T("no_such_command") + one);
            if (withArgs) Probe(w, list.Select(c => c.Id).Where(id => !Schema.ContainsKey(id)).ToList());
            return list.Select(c =>
            {
                var d = new Dictionary<string, object> { ["id"] = c.Id, ["name"] = Tr(c.Text), ["group"] = Tr(c.Group), ["reading"] = c.Reading, ["tip"] = Tr(c.Tip) ?? "", ["keys"] = c.Keys ?? "", ["enabled"] = c.En == null || c.En(), ["kind"] = c.Drop != null ? (c.Act != null ? "action+choices" : "choices") : c.On != null ? "toggle" : "action" };
                if (c.On != null) d["checked"] = c.On();
                if (MainWindow.NotForAi.TryGetValue(c.Id, out var why)) { d["ai"] = false; d["aiNote"] = why; }
                if (withArgs) { if (Schema.TryGetValue(c.Id, out var a)) d["args"] = a; else { d["args"] = null; d["argsNote"] = L.T("could_not_look_up_the_arguments"); } }
                return d;
            }).ToList();
        }
        /// <summary>引数の説明を、相手の文書の写しを持つ画面外の窓で試しに動かして集める。結果はプロセスのあいだ覚えておく。</summary>
        internal static void Probe(MainWindow from, List<string> ids)
        {
            if (ids.Count == 0) return; var ed = from.Ed; var sb = MainWindow.MakeHidden(ed.Doc, null); sb.AiCopyState(from); var blocked0 = Ai.Blocked.Count;
            try
            {
                Flush(); if (ed.StoryId == Doc.Main) sb.Ed.Select(ed.Anchor, ed.Caret); else if (sb.Ed.Doc[ed.StoryId] != null) { sb.Ed.Enter(ed.StoryId, ed.Anchor); sb.Ed.Select(ed.Anchor, ed.Caret); }
                Flush(); sb.Ed.CurSect = ed.CurSect; var d0 = sb.Ed.Doc; var a0 = sb.Ed.Anchor; var c0 = sb.Ed.Caret;
                foreach (var id in ids)
                {
                    var a = sb.AiProbeArgs(id, out bool unknown); if (!unknown) Schema[id] = a;
                    if (!ReferenceEquals(sb.Ed.Doc, d0)) sb.Ed.Load(d0); sb.Ed.Select(a0, c0); ClosePopups();
                }
            }
            finally { sb.Ed.MarkSaved(); sb.Close(); foreach (var x in Application.Current.Windows.OfType<MainWindow>().Where(x => x.AiHidden && x != _hwin).ToList()) { x.Ed.MarkSaved(); x.Close(); } }
        }

        private static object Run(Dictionary<string, object> p)
        {
            string id = p.TryGetValue("id", out var v) ? Convert.ToString(v) : null; if (string.IsNullOrEmpty(id)) throw new AiError("missing_args", L.T("id_is_missing"), new[] { Ai.Field("id", "string", true) });
            var args = p.TryGetValue("args", out var a) ? a as Dictionary<string, object> ?? new() : new();
            var w = Win(); Ai.Begin(args);
            try
            {
                w.AiRun(id); Flush(); int popups = ClosePopups();
                if (Ai.Blocked.Count > 0 || popups > 0) throw new AiError("modal_blocked", L.T("closed_because_the_ai_triggered_action_2") + string.Join(L.T("s_3"), Ai.Blocked) + L.T("this_operation_cannot_take_values_throug"));
                var r = new Dictionary<string, object> { ["id"] = id, ["done"] = true }; if (Ai.Messages.Count > 0) r["messages"] = Ai.Messages.ToArray(); if (Ai.Dialogs.Count > 0) r["dialogs"] = Ai.Dialogs.ToArray();
                Ai.End(); r["state"] = State(); return r;
            }
            finally { Ai.End(); }
        }
        /// <summary>開いているメニュー・浮き窓を閉じ、その数を返す。</summary>
        internal static int ClosePopups()
        {
            int n = 0;
            foreach (var s in PresentationSource.CurrentSources.OfType<HwndSource>().ToList())
            {
                if (s.RootVisual == null || s.RootVisual.GetType().Name != "PopupRoot") continue; var fe = s.RootVisual as FrameworkElement;
                if (fe?.Parent is System.Windows.Controls.Primitives.Popup pp && pp.IsOpen) { pp.IsOpen = false; n++; }
                else if (fe?.Parent is System.Windows.Controls.ContextMenu cm && cm.IsOpen) { cm.IsOpen = false; n++; }
            }
            return n;
        }

        // ---- state / select / read ----
        private static Dictionary<string, object> State()
        {
            var ed = Ed; var d = new Dictionary<string, object> { ["file"] = FilePath, ["title"] = Headless ? (_hpath != null ? Path.GetFileName(_hpath) : L.T("document_2")) : GuiWin(true).DocName, ["dirty"] = ed.Dirty, ["readOnly"] = ed.ReadOnly, ["paragraphs"] = ed.Doc.Body.Count, ["selection"] = Sel(ed), ["canUndo"] = ed.CanUndo, ["canRedo"] = ed.CanRedo, ["headless"] = Headless };
            var w = Headless ? _hwin : GuiWin(false); if (w != null) { d["view"] = w.V.Eng.Opt.Mode; d["zoom"] = Math.Round(w.V.Zoom * 100); }
            return d;
        }
        private static Dictionary<string, object> Sel(Editor ed)
        {
            var d = new Dictionary<string, object> { ["story"] = ed.StoryId == Doc.Main ? "main" : ed.StoryId, ["para"] = ed.SelA.P, ["start"] = ed.SelA.O, ["endPara"] = ed.SelB.P, ["end"] = ed.SelB.O };
            if (ed.HasSel) { string t = ed.Story.Text(ed.SelA, ed.SelB); d["text"] = t.Length > 400 ? t.Substring(0, 400) + "…" : t; }
            var pf = ed.Story[ed.SelA.P].F; d["style"] = StyleName(ed.Doc, pf.Style); return d;
        }
        private static string StyleName(Doc d, string id) { var s = d.Styles[id ?? d.Styles.DefaultPara] ?? d.Styles[d.Styles.DefaultPara]; return s == null ? id ?? "" : StyleSheet.Display(s); }
        private static Story Body(Editor ed) { if (ed.StoryId != Doc.Main) ed.Enter(Doc.Main, default); return ed.Doc.Body; }
        private static int Int(string k, int def) => Ai.Num(k) is double v ? (int)v : def;

        /// <summary>params の対象（para/start/end/endPara、find、all、at）を選ぶ。対象の指定が無ければ false。</summary>
        private static bool Target(Editor ed)
        {
            if (Ai.Bool("all") == true) { var st = Body(ed); ed.Select(new Pos(0, 0), new Pos(st.Count - 1, st[st.Count - 1].Len)); return true; }
            if (Ai.Str("at") is { } at)
            {
                var st = Body(ed); if (at == "end") { var last = st.Count - 1; ed.Select(new Pos(last, st[last].Len), new Pos(last, st[last].Len)); return true; }
                if (at == "start") { ed.Select(new Pos(0, 0), new Pos(0, 0)); return true; }
                throw new AiError("invalid_args", L.T("at_must_be_end_or_start"), new[] { Ai.Field("at", "choice", false, null, new[] { "end", "start" }) });
            }
            if (Ai.Has("find"))
            {
                var st = Body(ed); string q = Ai.Str("find"); var o = new FindOpt { Case = Ai.Bool("matchCase") == true, Regex = Ai.Bool("regex") == true }; var l = ed.FindAll(q, o, st); int n = Int("nth", 1);
                if (l.Count < n || n < 1) throw new AiError("not_found", L.F("not_found_found", q, l.Count)); ed.Select(l[n - 1].A, l[n - 1].B); return true;
            }
            if (Ai.Has("para"))
            {
                var st = Body(ed); int pa = Int("para", 0), pb = Int("endPara", pa); if (pa < 0 || pa >= st.Count || pb < pa || pb >= st.Count) throw new AiError("invalid_args", L.F("para_must_be_0_to", st.Count - 1));
                int s = Math.Max(0, Math.Min(st[pa].Len, Int("start", 0))); int e = Ai.Has("end") ? Math.Max(0, Math.Min(st[pb].Len, Int("end", 0))) : Ai.Has("start") && !Ai.Has("endPara") ? s : st[pb].Len;
                ed.Select(new Pos(pa, s), new Pos(pb, e)); return true;
            }
            return false;
        }
        private static object Select(Dictionary<string, object> p)
        {
            var ed = Ed; if (!Target(ed)) throw new AiError("missing_args", L.T("there_is_nothing_to_select"), new[] { Ai.Field("para", "int", false), Ai.Field("start", "int", false), Ai.Field("end", "int", false), Ai.Field("endPara", "int", false), Ai.Field("find", "string", false), Ai.Field("nth", "int", false), Ai.Field("all", "bool", false) });
            return new Dictionary<string, object> { ["selection"] = Sel(ed) };
        }
        private static object Read(Dictionary<string, object> p)
        {
            var ed = Ed; var st = ed.Doc.Body; var f = st.Flat;
            if (Ai.Has("find")) { var l = ed.FindAll(Ai.Str("find"), new FindOpt { Case = Ai.Bool("matchCase") == true, Regex = Ai.Bool("regex") == true }, st); return new Dictionary<string, object> { ["matches"] = l.Take(500).Select(x => new Dictionary<string, object> { ["para"] = x.A.P, ["start"] = x.A.O, ["endPara"] = x.B.P, ["end"] = x.B.O, ["text"] = st.Text(x.A, x.B) }).ToArray(), ["count"] = l.Count }; }
            int from = 0, count = Int("count", 500);
            if (Ai.Bool("selection") == true && ed.StoryId == Doc.Main) { from = ed.SelA.P; count = ed.SelB.P - from + 1; } else if (Ai.Has("para")) { from = Int("para", 0); count = Int("count", 1); }
            bool runs = Ai.Bool("runs") == true; var res = new List<object>();
            for (int i = Math.Max(0, from); i < f.Length && i < from + count; i++) res.Add(Para(ed.Doc, f[i], i, runs));
            return new Dictionary<string, object> { ["paragraphs"] = res, ["total"] = f.Length, ["from"] = from, ["file"] = FilePath };
        }
        private static Dictionary<string, object> Para(Doc doc, ParaRef r, int i, bool runs)
        {
            var p = r.P; var d = new Dictionary<string, object> { ["para"] = i, ["text"] = p.Text, ["style"] = StyleName(doc, p.F.Style), ["styleId"] = p.F.Style ?? doc.Styles.DefaultPara };
            int o = doc.Styles.Outline(p); if (o < 9) d["outline"] = o + 1; if (r.Cell != null) d["inTable"] = true; if (p.Text.IndexOf(Karubun.Core.Run.ObjChar) >= 0) d["objects"] = p.Text.Count(c => c == Karubun.Core.Run.ObjChar);
            var fm = new Dictionary<string, object>(); var pf = p.F; void put(string k, object v) { if (v != null) fm[k] = v; }
            put("align", pf.Align); put("indL", pf.IndL); put("indR", pf.IndR); put("first", pf.First); put("before", pf.Before); put("after", pf.After); put("line", pf.Line); put("lineRule", pf.LineRule); put("keepNext", pf.KeepNext); put("pageBreakBefore", pf.PageBreakBefore); put("num", pf.Num); put("lvl", pf.Lvl); put("shade", pf.Shade);
            if (fm.Count > 0) d["format"] = fm;
            if (runs) d["runs"] = p.Runs.Select(x => { var c = x.F; var rd = new Dictionary<string, object> { ["text"] = x.Text }; void rp(string k, object v) { if (v != null) rd[k] = v; } rp("bold", c.Bold); rp("italic", c.Italic); rp("underline", c.Underline); rp("strike", c.Strike); rp("size", c.Size); rp("font", c.FontEA ?? c.Font); rp("color", c.Color); rp("highlight", c.Highlight); rp("style", c.Style); rp("link", c.Link); rp("vAlign", c.VAlign); return rd; }).ToArray();
            return d;
        }

        // ---- write ----
        /// <summary>スタイルの指定（ID・名前・表示名・h1〜h9・normal/標準）を ID にする。</summary>
        internal static string StyleId(Doc d, string s)
        {
            var ss = d.Styles; if (ss[s] != null) return s; if (ss.ByName(s) is { } b) return b.Id;
            var disp = ss.Items.Values.FirstOrDefault(x => StyleSheet.Display(x) == s || MainWindow.Norm(StyleSheet.Display(x)) == MainWindow.Norm(s)); if (disp != null) return disp.Id;
            var m = System.Text.RegularExpressions.Regex.Match(s, @"^(?:h|heading\s*|見出し\s*)([1-9])$", System.Text.RegularExpressions.RegexOptions.IgnoreCase); if (m.Success && ss.HeadingId(int.Parse(m.Groups[1].Value)) is { } h) return h;
            if (s is "normal" or "標準" or "本文") return ss.DefaultPara;
            throw new AiError("invalid_args", L.F("style_does_not_exist", s), new[] { Ai.Field("style", "choice", false, null, ss.Items.Values.Where(x => x.Type == "paragraph").Select(StyleSheet.Display).OrderBy(x => x)) });
        }
        private static object Write(Dictionary<string, object> p)
        {
            var ed = Ed; if (ed.ReadOnly) throw new AiError("read_only", L.T("this_document_is_read_only"));
            string text = Ai.Has("text") ? Ai.Str("text") ?? "" : null, style = Ai.Str("style"); var ch = Ai.Get("char") as Dictionary<string, object>; var pa = Ai.Get("paragraph") as Dictionary<string, object> ?? Ai.Get("format") as Dictionary<string, object>;
            if (text == null && style == null && ch == null && pa == null) throw new AiError("missing_args", L.T("there_is_nothing_to_write"), new[] { Ai.Field("text", "string", false), Ai.Field("style", "string", false), Ai.Field("char", "object", false), Ai.Field("paragraph", "object", false) });
            string sid = style != null ? StyleId(ed.Doc, style) : null; CharFmt cf = ch != null ? CharOf(ch) : null; var pf = pa != null ? ParaOf(pa) : null;
            ed.Group(L.T("ai_write"), () =>
            {
                Target(ed);
                if (text != null)
                {
                    text = text.Replace("\r\n", "\n"); var a = ed.SelA; var st = ed.Story;
                    if (Ai.Str("at") == "end" && st[a.P].Len > 0 && text != "") text = "\n" + text;
                    if (text == "") { if (ed.HasSel) ed.DeleteSel(); } else ed.InsertText(text, null);
                    if (text.StartsWith("\n")) { a = new Pos(a.P + 1, 0); ed.Select(a, ed.Caret); if (sid == null) ed.SetStyle(ed.Doc.Styles.DefaultPara); } else ed.Select(a, ed.Caret);
                }
                if (sid != null) ed.SetStyle(sid);
                if (pf != null) ed.ApplyPara(pf);
                if (cf != null) ed.ApplyChar(f => Merge(f, cf));
            });
            return new Dictionary<string, object> { ["selection"] = Sel(ed), ["dirty"] = ed.Dirty, ["canUndo"] = ed.CanUndo };
        }
        private static CharFmt CharOf(Dictionary<string, object> c)
        {
            bool? b(string k) => c.TryGetValue(k, out var v) ? v is bool x ? x : bool.Parse(Convert.ToString(v)) : null; string s(string k) => c.TryGetValue(k, out var v) ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : null;
            try
            {
                string ul = c.TryGetValue("underline", out var u) ? u is bool ub ? (ub ? "single" : "none") : Convert.ToString(u) : null;
                return new CharFmt { Bold = b("bold"), Italic = b("italic"), Strike = b("strike"), Underline = ul, Size = c.TryGetValue("size", out var z) ? Ai.ToNum(z) ?? throw new FormatException("size") : null, Font = s("font"), FontEA = s("font"), Color = c.ContainsKey("color") ? Ui.AiColor(c["color"], null) ?? "auto" : null, Highlight = c.ContainsKey("highlight") ? Ui.AiColor(c["highlight"], null) ?? "none" : null };
            }
            catch (FormatException e) { throw new AiError("invalid_args", L.T("cannot_read_the_value_of_char") + e.Message, new[] { Ai.Field("char", "object{bold,italic,underline,strike,size,font,color,highlight}", false) }); }
        }
        private static CharFmt Merge(CharFmt f, CharFmt c) => f with { Bold = c.Bold ?? f.Bold, Italic = c.Italic ?? f.Italic, Strike = c.Strike ?? f.Strike, Underline = c.Underline ?? f.Underline, Size = c.Size ?? f.Size, Font = c.Font ?? f.Font, FontEA = c.FontEA ?? f.FontEA, Color = c.Color != null ? (c.Color == "auto" ? null : c.Color) : f.Color, Highlight = c.Highlight != null ? (c.Highlight == "none" ? null : c.Highlight) : f.Highlight };
        private static Func<ParaFmt, ParaFmt> ParaOf(Dictionary<string, object> c)
        {
            double? n(string k) => c.TryGetValue(k, out var v) ? Ai.ToNum(v) ?? throw new AiError("invalid_args", L.F("paragraph_must_be_specified_as_a", k)) : null;
            bool? b(string k) => c.TryGetValue(k, out var v) ? v as bool? ?? bool.Parse(Convert.ToString(v)) : null;
            string al = c.TryGetValue("align", out var a) ? Convert.ToString(a) : null; if (al != null && al is not ("left" or "center" or "right" or "both" or "distribute")) throw new AiError("invalid_args", L.T("paragraph_align_must_be_left_center"));
            double? il = n("indL"), ir = n("indR"), fi = n("first"), be = n("before"), af = n("after"), li = n("line"); bool? kn = b("keepNext"), pb = b("pageBreakBefore");
            return f => f with { Align = al ?? f.Align, IndL = il ?? f.IndL, IndR = ir ?? f.IndR, First = fi ?? f.First, Before = be ?? f.Before, After = af ?? f.After, Line = li ?? f.Line, LineRule = li != null ? "auto" : f.LineRule, KeepNext = kn ?? f.KeepNext, PageBreakBefore = pb ?? f.PageBreakBefore };
        }

        // ---- ファイル ----
        private static object Open(Dictionary<string, object> p)
        {
            string path = Ai.Str("path") ?? throw Ai.Missing(Ai.Field("path", "path", true)); path = Path.GetFullPath(path); if (!File.Exists(path)) throw new AiError("not_found", L.T("file_not_found") + path);
            if (!Headless)
            {
                MainWindow.Open(path); Flush(); var w = Application.Current.Windows.OfType<MainWindow>().FirstOrDefault(x => string.Equals(x.FilePath, path, StringComparison.OrdinalIgnoreCase));
                if (w == null) throw new AiError("open_failed", string.Join("\n", Ai.Messages.DefaultIfEmpty(L.T("could_not_open") + path))); MainWindow.LastActive = w; return State();
            }
            Doc d; try { d = Files.Load(path); } catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Xml.XmlException or NotSupportedException or ArgumentException or FormatException) { throw new AiError("open_failed", L.T("could_not_open") + e.Message); }
            bool tpl = Path.GetExtension(path).ToLowerInvariant() is ".dotx" or ".dotm"; _hpath = tpl ? null : path;
            if (_hwin != null) { _hwin.Ed.Load(d); if (_hpath != null) _hwin.AiSaved(_hpath); } else { _hed.Load(d); _hed.FilePath = _hpath ?? ""; }
            return State();
        }
        private static readonly string[] Writable = { ".docx", ".dotx", ".rtf", ".html", ".htm", ".md", ".txt" };
        private static object Save(bool asNew)
        {
            if (!Headless) { var w = GuiWin(true); bool ok = asNew ? w.SaveAs() : w.Save(); if (!ok) throw new AiError("save_failed", string.Join("\n", Ai.Messages.DefaultIfEmpty(L.T("could_not_save")))); return State(); }
            string path = _hpath; if (asNew || path == null || !Writable.Contains(Path.GetExtension(path).ToLowerInvariant())) path = Ui.SaveFile(Files.SaveFilter);
            if (Path.GetExtension(path).ToLowerInvariant() == ".pdf") { MainWindow.PdfFile(Ed.Doc, path); return new Dictionary<string, object> { ["exported"] = path }; }
            try { MainWindow.WriteFile(Ed.Doc, path, null, Ed.Author); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { throw new AiError("save_failed", L.T("could_not_save_2") + e.Message); }
            _hpath = path; if (_hwin != null) _hwin.AiSaved(path); else { _hed.MarkSaved(); _hed.FilePath = path; }
            return State();
        }
        private static object Export(Dictionary<string, object> p)
        {
            string fmt = Ai.Str("format")?.Trim('.').ToLowerInvariant(); string path = Ui.SaveFile(L.T("all")); if (fmt != null && Path.GetExtension(path).ToLowerInvariant() != "." + fmt) path += "." + fmt;
            if (!Writable.Contains(Path.GetExtension(path).ToLowerInvariant()) && Path.GetExtension(path).ToLowerInvariant() != ".pdf") throw new AiError("invalid_args", L.T("export_formats_are_docx_dotx_rtf"));
            try { MainWindow.WriteFile(Ed.Doc, path, null, Ed.Author); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { throw new AiError("save_failed", L.T("could_not_export") + e.Message); }
            return new Dictionary<string, object> { ["exported"] = path, ["bytes"] = new FileInfo(path).Length };
        }
        private static object UndoRedo(bool undo) { var ed = Ed; if (undo ? !ed.CanUndo : !ed.CanRedo) throw new AiError("nothing", undo ? L.T("there_is_nothing_to_undo") : L.T("there_is_nothing_to_redo")); if (undo) ed.Undo(); else ed.Redo(); return State(); }
        private static object Screenshot(Dictionary<string, object> p)
        {
            var w = Win(); Flush(); string path = Ai.Str("path") is { } s ? Path.GetFullPath(s) : Path.Combine(Path.GetTempPath(), $"karubun-{Process.GetCurrentProcess().Id}-{++_shots}.png");
            var root = (FrameworkElement)w.Content; int pw = (int)Math.Ceiling(root.ActualWidth), ph = (int)Math.Ceiling(root.ActualHeight); if (pw < 1 || ph < 1) throw new AiError("not_ready", L.T("the_screen_has_not_been_drawn"));
            var bmp = new RenderTargetBitmap(pw, ph, 96, 96, PixelFormats.Pbgra32); var dv = new DrawingVisual(); using (var dc = dv.RenderOpen()) { dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, pw, ph)); dc.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, pw, ph)); }
            bmp.Render(dv);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp)); Directory.CreateDirectory(Path.GetDirectoryName(path)); using (var fs = File.Create(path)) enc.Save(fs);
            return new Dictionary<string, object> { ["path"] = path, ["width"] = pw, ["height"] = ph };
        }
        private static object Close(Dictionary<string, object> p)
        {
            var ed = Ed;
            if (ed.Dirty && Ai.Bool("discard") != true) { if (Ai.Bool("save") == true) Save(false); else throw new AiError("dirty", L.T("there_are_unsaved_changes_add_discard"), new[] { Ai.Field("discard", "bool", false), Ai.Field("save", "bool", false) }); }
            ed.MarkSaved();
            if (Headless) { Closed = true; if (_hwin != null) { _hwin.Close(); _hwin = null; } return new Dictionary<string, object> { ["closed"] = true }; }
            var w = GuiWin(true); w.Close(); return new Dictionary<string, object> { ["closed"] = true };
        }
    }
}
