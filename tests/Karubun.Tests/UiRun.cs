using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Karubun.Core;
using Karubun.UI;

namespace Karubun.Tests
{
    /// <summary>画面の外に窓を出して操作し、画像に撮る。利用者の画面やフォーカスには触れない。</summary>
    public static class UiRun
    {
        private static bool _ok; private static MainWindow _w; private static string _dir = "."; private static int _bad;
        private static readonly string[] Skip = { "open", "close", "save", "saveas", "pdf", "image", "shot", "object", "pchange", "psave", "mergedata", "translate", "thesaurus", "help", "new", "newwin", "arrange", "switch", "nextwin", "recover", "copy", "cut", "paste", "pastetext", "speak", "search", "defaultdoc", "full", "lastedit", "macrorec", "dark", "ribbon" };
        public static int Go(string[] a)
        {
            _dir = a[1]; Directory.CreateDirectory(_dir); var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; Ui.Init(app.Resources); Settings.Set("autosave", 60);
            app.Dispatcher.UnhandledException += (_, e) => { e.Handled = true; Fail("イベント", e.Exception); }; MainWindow.Startup = null; Ui.Hook = m => { Console.WriteLine("  [msg] " + m.Replace((char)10, (char)32)); return true; }; _w = Make(a[2] == "blank" ? Doc.New() : a[2] == "rich" ? Sample.Rich() : Karubun.IO.Files.Load(a[2]));
            foreach (var s in a.Skip(3)) Step(s); return _bad == 0 ? 0 : 1;
        }
        /// <summary>起動の各段階で使った CPU 時間を出す。混んだ機械でも比べられる。</summary>
        public static void Startup(bool soft)
        {
            if (soft) RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            var p = System.Diagnostics.Process.GetCurrentProcess(); double t0 = 0; var seen = new HashSet<string>(); void mods() { foreach (System.Diagnostics.ProcessModule m in p.Modules) if (seen.Add(m.ModuleName)) Console.Write($" {m.ModuleName}:{m.ModuleMemorySize >> 10}K"); Console.WriteLine(); }
            void lap(string n) { p.Refresh(); double t = p.TotalProcessorTime.TotalMilliseconds; Console.WriteLine($"{n}: {t - t0:0} ms / 専用 {p.PrivateMemorySize64 >> 20} MB"); t0 = t; }
            lap("実行環境");
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; lap("Application"); Ui.Init(app.Resources); lap("Ui.Init"); Settings.Load(); MainWindow.Startup = null; var d = Templates.Blank(); lap("白紙"); Program.Paginate(d, out _); lap("初回の組版"); mods(); foreach (var n in new[] { "Register", "Build", "BuildTabs", "SelectTab", "UpdateRibbon", "MakeView" }) { foreach (var m in typeof(MainWindow).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Where(m => m.Name == n)) System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(m.MethodHandle); lap("JIT " + n); }
            var w = new MainWindow(d) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -6000 }; mods(); lap("窓の生成"); w.Show(); lap("Show"); Idle(50); lap("描画と待機"); Idle(3000); lap("3 秒後"); for (int i = 0; i < 100; i++) { w.V.VS.Value = i * 7 % 300; w.UpdateLayout(); var f = new DispatcherFrame(); w.Dispatcher.BeginInvoke(new Action(() => f.Continue = false), DispatcherPriority.Background); Dispatcher.PushFrame(f); }
            lap("スクロール 100 回"); GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); lap("GC 後（管理 " + (GC.GetTotalMemory(true) >> 20) + " MB）");
        }
        private static MainWindow Make(Doc d) { var w = new MainWindow(d) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -6000, Top = 0, Width = 1200, Height = 800 }; w.Show(); Idle(); return w; }
        private static void Fail(string n, Exception e) { while (e is TargetInvocationException && e.InnerException != null) e = e.InnerException; _bad++; Console.WriteLine($"NG {n}: {e.GetType().Name} {e.Message}\n{string.Join("\n", (e.StackTrace ?? "").Split('\n').Take(6))}"); }
        public static void Idle(int ms = 60) { var f = new DispatcherFrame(); var t = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (_, _) => { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f); }
        private static void Shot(Window w, string name, FrameworkElement extra = null) { if (w.Content is not FrameworkElement c || c.ActualWidth < 1) return; w.UpdateLayout(); var b = new RenderTargetBitmap((int)c.ActualWidth, (int)c.ActualHeight, 96, 96, PixelFormats.Pbgra32); var v = new DrawingVisual(); using (var dc = v.RenderOpen()) dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, c.ActualWidth, c.ActualHeight)); b.Render(v); b.Render(c); if (extra != null) { extra.UpdateLayout(); b = new RenderTargetBitmap((int)Math.Ceiling(extra.ActualWidth), (int)Math.Ceiling(extra.ActualHeight), 96, 96, PixelFormats.Pbgra32); b.Render(extra); } var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using var s = File.Create(Path.Combine(_dir, name + ".png")); e.Save(s); }
        /// <summary>モーダルで開いた窓を撮って閉じる。</summary>
        private static void Modal(Action act, string shot)
        {
            int n = 0; var t = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(120) };
            t.Tick += (_, _) => { foreach (var x in Application.Current.Windows.OfType<Window>().Where(x => x != _w && x.IsLoaded).Reverse().ToList()) { if (x is not MainWindow) { x.Left = -6000; if (shot != null) Shot(x, shot + (n++ == 0 ? "" : "-" + n)); } if (x is MainWindow mw) mw.Ed.MarkSaved(); if (_ok && x is not MainWindow && Kids(x).OfType<System.Windows.Controls.Button>().FirstOrDefault(b => b.IsDefault) is { } ok) { ok.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); if (!x.IsLoaded || !x.IsVisible) continue; } x.Close(); } }; t.Start();
            try { act(); Idle(150); } finally { t.Stop(); }
        }
        private static IEnumerable<DependencyObject> Kids(DependencyObject o) { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { var c = VisualTreeHelper.GetChild(o, i); yield return c; foreach (var x in Kids(c)) yield return x; } }
        private static void Step(string s)
        {
            int i = s.IndexOf(':'); string k = i < 0 ? s : s.Substring(0, i), v = i < 0 ? "" : s.Substring(i + 1);
            try
            {
                switch (k)
                {
                    case "shot": Idle(); Shot(_w, v); break;
                    case "pop": { Idle(); var pp = v.Split(','); var pop = (System.Windows.Controls.Primitives.Popup)typeof(MainWindow).GetField(pp[0], BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_w); if (pop?.IsOpen != true) throw new Exception(pp[0] + " が開いていない"); Shot(_w, pp[1], (FrameworkElement)pop.Child); break; }
                    case "cmd": Modal(() => _w.Run(v), null); break;
                    case "dlg": Modal(() => _w.Run(v), v); break;
                    case "type": _w.Ed.InsertText(v); Idle(20); break;
                    case "key": { var key = (System.Windows.Input.Key)Enum.Parse(typeof(System.Windows.Input.Key), v); _w.V.Focus(); var src = PresentationSource.FromVisual(_w); var ev = new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, src, 0, key) { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent }; ((UIElement)System.Windows.Input.Keyboard.FocusedElement ?? _w.V.Area).RaiseEvent(ev); if (!ev.Handled) ((UIElement)System.Windows.Input.Keyboard.FocusedElement ?? _w.V.Area).RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, src, 0, key) { RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent }); Idle(10); break; }
                    case "text": { var tc = new System.Windows.Input.TextComposition(System.Windows.Input.InputManager.Current, _w.V.Area, v); _w.V.Area.RaiseEvent(new System.Windows.Input.TextCompositionEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, tc) { RoutedEvent = UIElement.TextInputEvent }); Idle(10); break; }
                    case "print": Console.WriteLine(T.Text(_w.Ed).Replace((char)10, (char)0x23CE) + $"  [{_w.Ed.Caret.P},{_w.Ed.Caret.O}]"); break;
                    case "enter": _w.Ed.NewPara(); break;
                    case "tab": Call("SelectTab", v); Idle(); break;
                    case "call": { var p = v.Split(','); Modal(() => Call(p[0], p.Skip(1).Select(x => bool.TryParse(x, out bool b) ? b : (object)x).ToArray()), null); break; }
                    case "sel": { var p = v.Split(',').Select(int.Parse).ToArray(); _w.Ed.Select(new Pos(p[0], p[1]), new Pos(p[2], p[3])); Idle(); break; }
                    case "find": { var h = _w.Ed.FindAll(v, new FindOpt(), _w.Ed.Doc.Body); _w.Ed.Select(h[0].A, h[0].B); _w.V.ShowCaret(); Idle(); break; }
                    case "obj": { var f = _w.Ed.Doc.Body.Flat; for (int q = 0; q < f.Length; q++) { int o = 0; foreach (var r in f[q].P.Runs) { if (r.Obj?.GetType().Name == v) { _w.Ed.Select(new Pos(q, o), new Pos(q, o + 1)); _w.V.ShowCaret(); Idle(); return; } o += r.Text.Length; } } throw new Exception("見つからない " + v); }
                    case "all": All(v); break;
                    case "pen": { if (!_w.Ed.Doc.Body.Blocks.OfType<Table>().Any()) _w.Ed.InsertTable(3, 3, 400); Idle(400); var p = v.Split(','); var f = p.Skip(3).Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); _w.V.Tool = p[0]; var a = _w.V.CellPoint(int.Parse(p[1]), int.Parse(p[2]), f[0], f[1]).Value; var b = _w.V.CellPoint(int.Parse(p[1]), int.Parse(p[2]), f[2], f[3]).Value; _w.V.Stroke(a, b); _w.V.Tool = null; Idle(); Console.WriteLine($"pen {v}: " + string.Join(" / ", _w.Ed.Doc.Body.Blocks.OfType<Table>().Select(t => string.Join(",", t.Rows.Select(r => r.Cells.Length + (r.Cells.Any(c => c.F.Borders?.Top?.Visible == false || c.F.Borders?.Left?.Visible == false) ? "-" : "") + (r.Cells.Any(c => c.F.Borders?.Bottom?.Style == "single") ? "+" : "")))))); break; }
                    case "ok": _ok = v != "0"; break;
                    default: throw new Exception("不明な手順 " + s);
                }
            }
            catch (Exception e) { Fail(s, e); }
        }
        private static void Call(string m, params object[] a) => typeof(MainWindow).GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).First(x => x.Name == m && x.GetParameters().Length >= a.Length).Invoke(_w, a.Concat(typeof(MainWindow).GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).First(x => x.Name == m && x.GetParameters().Length >= a.Length).GetParameters().Skip(a.Length).Select(p => p.DefaultValue)).ToArray());
        /// <summary>登録されたコマンドを全部、いろいろな位置で実行して例外を探す。</summary>
        private static void All(string from)
        {
            var d = (System.Collections.IDictionary)typeof(MainWindow).GetField("_cmd", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_w); var ids = d.Keys.Cast<string>().Where(x => !Skip.Contains(x)).ToList(); var d0 = _w.Ed.Doc; var t = System.Diagnostics.Stopwatch.StartNew(); int n = 0;
            foreach (var id in ids)
            {
                // "all:id" はその 1 件だけ、"all:id+" はその id から最後まで
                if (from.EndsWith("+") && id == from.TrimEnd('+')) from = ""; if (from != "" && id != from) continue; var c = (Cmd)d[id]; _w.Ed.Load(d0); _w.Ed.Select(new Pos(2, 0), new Pos(2, Math.Min(4, _w.Ed.Doc.Body[2].Len)));
                foreach (var pos in new[] { "本文", "表", "図" })
                {
                    if (pos == "表") { var f = d0.Body.Flat; int p = Array.FindIndex(f, x => x.Cell != null); if (p < 0) continue; _w.Ed.Load(d0); _w.Ed.Select(new Pos(p, 0), new Pos(p, 0)); }
                    if (pos == "図") { var f = d0.Body.Flat; int p = Array.FindIndex(f, x => x.P.Runs.Any(r => r.Obj is DrawObj)); if (p < 0) continue; int o = 0; foreach (var r in f[p].P.Runs) { if (r.Obj is DrawObj) break; o += r.Text.Length; } _w.Ed.Load(d0); _w.Ed.Select(new Pos(p, o), new Pos(p, o + 1)); }
                    Idle(1); Console.Out.Flush(); Console.Write(id + " "); try { if (c.En?.Invoke() == false) continue; long t0 = t.ElapsedMilliseconds; Modal(() => _w.Run(id), pos == "本文" ? "dlg-" + id : null); n++; if (_w.Ed.Doc[_w.Ed.StoryId] == null) throw new Exception("存在しない本文に居る"); if (_ok) { _w.V.Complete(); if (!ReferenceEquals(_w.Ed.Doc, d0)) { var m = new MemoryStream(); Karubun.IO.DocxWriter.Save(_w.Ed.Doc, m); Karubun.IO.DocxReader.Load(new MemoryStream(m.ToArray())); } } Call("CloseBack"); } catch (Exception e) { Fail($"{id}（{pos}）", e); }
                }
            }
            Console.WriteLine($"{ids.Count} コマンド {n} 回実行 失敗 {_bad} ({t.ElapsedMilliseconds} ms)");
        }
    }
}
