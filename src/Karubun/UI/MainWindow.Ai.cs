using System.IO;
using System.Text;
using System.Windows;
using Karubun.Core;
using Karubun.IO;
using Karubun.Layout;
using Path = System.IO.Path;

namespace Karubun.UI
{
    /// <summary>AI からの操作（かる AI 操作・プロトコル 1）のための窓側の口。</summary>
    public sealed partial class MainWindow
    {
        /// <summary>最後に前面に出た窓（AI の操作の相手）。</summary>
        public static MainWindow LastActive;
        /// <summary>AI のために画面の外に置いた窓（画面なしの実行・引数の調べ）。自動回復の控えを作らない。</summary>
        public bool AiHidden;
        public string FilePath => _path;
        internal IReadOnlyDictionary<string, Cmd> Commands => _cmd;

        /// <summary>AI からの実行ができないコマンドと、その理由・代わりの方法。</summary>
        internal static readonly Dictionary<string, string> NotForAi = new()
        {
            ["print"] = L.T("printing_on_paper_is_done_only"),
            ["file"] = L.T("the_file_screen_open_save_print"),
            ["shot"] = L.T("this_selects_a_screen_area_with"),
            ["fontbox"] = L.T("this_only_moves_to_the_font"),
            ["search"] = L.T("this_only_opens_the_tell_me"),
            ["pen"] = L.T("this_is_a_mouse_pen_drawing"),
            ["marker"] = L.T("this_is_a_mouse_pen_drawing_2"),
            ["eraser"] = L.T("this_is_a_tool_for_erasing"),
            ["lasso"] = L.T("this_is_a_tool_for_selecting"),
            ["tpen"] = L.T("this_is_a_tool_for_drawing"),
            ["terase"] = L.T("this_is_a_tool_for_erasing_2"),
        };
        /// <summary>引数の調べ（probe）で実行しないコマンド。クリップボード・音・窓の出し入れなど、試しに動かすと外に影響が出るもの。</summary>
        private static readonly HashSet<string> NoProbe = new() { "undo", "redo", "cut", "copy", "paste", "pastetext", "pasteformat", "copyformat", "painter", "speak", "close", "new", "newwin", "nextwin", "arrange", "full", "dark", "macrorec" };

        /// <summary>
        /// コマンドを AI から実行する。Ai.Begin を呼んだあとで使う。ダイアログ・メニューは画面に出ず、Ai.Args の値を使う。
        /// 選べる一覧（メニュー・色）を持つコマンドは、args があればそちらを、無ければふだんの動き（Act）を使う。
        /// </summary>
        internal void AiRun(string id)
        {
            if (!_cmd.TryGetValue(id, out var c)) throw new AiError("unknown_command", L.T("no_such_command") + id + L.T("see_the_list_with_commands"));
            if (NotForAi.TryGetValue(id, out var why)) throw new AiError("not_supported", why);
            V.EndIme(); UpdateRibbon(); Snap(); _at = Anchor0();
            if (c.En != null && !c.En()) throw new AiError("disabled", L.T("cannot_be_used_with_the_current") + c.Text + L.T("select_a_target_first_then_run"));
            bool drop = c.Drop != null && (c.Act == null || (Ai.Args.Count > 0 && !Ai.Probe));
            if (drop) c.Drop(_at); else c.Act();
            QueueUpdate();
        }

        /// <summary>コマンドの引数の説明を、試しに動かして集める（最初のダイアログ・メニューで止まる）。null は「この状態では調べられない」。</summary>
        internal List<Dictionary<string, object>> AiProbeArgs(string id, out bool unknown)
        {
            unknown = false; var c = _cmd[id];
            if (NotForAi.ContainsKey(id)) return new();
            if (id == "close") return new() { Ai.Field("discard", "bool", false), Ai.Field("save", "bool", false) };
            if (NoProbe.Contains(id)) return new();
            UpdateRibbon(); if (c.En != null && !c.En()) { unknown = true; return null; }
            var res = new List<Dictionary<string, object>>();
            foreach (bool dropPath in c.Act != null && c.Drop != null ? new[] { false, true } : new[] { c.Act == null })
            {
                var ss = Settings.Snapshot(); var d0 = Ed.Doc; var a0 = Ed.Anchor; var c0 = Ed.Caret;
                Ai.Begin(new(), true);
                try { V.EndIme(); Snap(); _at = Anchor0(); if (dropPath) c.Drop(_at); else c.Act(); }
                catch (AiProbe p) { foreach (var f in p.Fields) { if (c.Act != null && dropPath) f["required"] = false; if (!res.Any(x => (string)x["name"] == (string)f["name"])) res.Add(f); } }
                catch (AiError) { }
                finally { Ai.End(); Settings.Restore(ss); if (!ReferenceEquals(Ed.Doc, d0)) Ed.Load(d0); Ed.Select(a0, c0); }
            }
            return res;
        }

        /// <summary>画面の外に窓を作る（画面なしの実行で、コマンド・画面の写しに使う）。</summary>
        internal static MainWindow MakeHidden(Doc d, string path)
        {
            Startup = null; var w = new MainWindow(d, path) { AiHidden = true, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, WindowState = WindowState.Normal, Width = 1180, Height = 820 };
            w.Show(); return w;
        }

        /// <summary>文書をファイルに書く（拡張子で形式を決める）。</summary>
        internal static void WriteFile(Doc d, string p, string pw, string author)
        {
            var full = d.With(d.Set with { Modified = DateTime.Now, LastBy = author, Revision = d.Set.Revision + 1, Author = d.Set.Author == "" ? author : d.Set.Author });
            switch (Ext(p))
            {
                case ".rtf": File.WriteAllBytes(p, Rtf.Save(d.Body.Blocks, d)); break;
                case ".html": case ".htm": File.WriteAllText(p, Html.Write(d.Body.Blocks, d, true), new UTF8Encoding(false)); break;
                case ".md": File.WriteAllText(p, Markdown.Save(d), new UTF8Encoding(false)); break;
                case ".txt": Files.SaveText(d, p, Settings.Get("txtenc", "UTF-8")); break;
                case ".pdf": PdfFile(d, p); break;
                default: DocxWriter.Save(full, p, Ext(p) == ".dotx", pw); break;
            }
        }
        /// <summary>窓なしで PDF を書き出す。</summary>
        internal static void PdfFile(Doc d, string p) { var e = new Engine(); var r = new Engine.Result(); foreach (var _ in e.Run(d, null, r)) { } r.Done = true; foreach (var pg in r.Pages) pg.HF = null; IO.Pdf.Save(d, r, e, p, 1, int.MaxValue); }

        /// <summary>引数の調べに使う窓へ、文書の外にある状態（差し込みの宛先）を写す。</summary>
        internal void AiCopyState(MainWindow from) { _rows = from._rows; _cols = from._cols; _mergeAt = from._mergeAt; }
        /// <summary>保存したことにする（AI の save で窓を使わずに書いたあと）。</summary>
        internal void AiSaved(string path) { _path = path; Ed.FilePath = path; Ed.MarkSaved(); Stamp(); SetTitle(); }
    }
}
