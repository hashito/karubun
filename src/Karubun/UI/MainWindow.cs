using System.ComponentModel;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Karubun.Core;
using Karubun.IO;
using Karubun.Layout;
using Border = System.Windows.Controls.Border;
using Path = System.IO.Path;

namespace Karubun.UI
{
    /// <summary>1 文書 1 ウィンドウ。骨組みとファイル操作。</summary>
    public sealed partial class MainWindow : Window
    {
        public readonly Editor Ed; public EditorView V { get; private set; }
        public EditorView V2 { get; private set; }
        private EditorView _v1; private string _path; private DateTime _stamp; private readonly string _rec = Guid.NewGuid().ToString("N"); private Doc _recDoc; private static int _untitled; private string _name; private MainWindow _master; private readonly List<MainWindow> _slaves = new();
        private readonly Grid _root = new(), _work = new(), _viewHost = new(); private readonly StackPanel _tabs = new() { Orientation = Orientation.Horizontal }; private readonly Border _ribbon = new() { Background = Brushes.White, BorderBrush = Ui.Line, BorderThickness = new Thickness(1, 0, 0, 0), Width = 284 }; private readonly DockPanel _rail = new() { Background = Brushes.White, Width = 68, LastChildFill = true }; private readonly Border _left = new() { Background = Brushes.White }, _right = new() { Background = Brushes.White }; private readonly DockPanel _status = new() { Height = 30, Background = Brushes.White }; private Ruler _hr, _vr; private FrameworkElement _back; private bool _updQ, _full; private readonly DockPanel _top = new() { Background = Brushes.White, Height = 48 };

        public MainWindow(Doc d = null, string path = null, Editor share = null)
        {
            Ed = share ?? new Editor(d ?? Templates.Blank()) { Author = Settings.Get("author", Environment.UserName) }; _path = path; if (path == null && share == null) _name = L.T("document_3") + ++_untitled; Title = L.T("karu_bun"); try { Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/karubun.ico")); } catch (IOException) { }
            Width = Math.Max(760, Settings.Num("w", 1180)); Height = Math.Max(480, Settings.Num("h", 820)); if (Settings.On("max", false)) WindowState = WindowState.Maximized; MinWidth = 480; MinHeight = 320; Background = Brushes.White; FontFamily = Ui.Font; FontSize = 12.5; Foreground = Ui.Ink; UseLayoutRounding = true; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            if (share == null) { Ed.Paginate = PageOf; Ed.PageCount = () => { V.Complete(); return V.Pages.Count; }; Ed.FilePath = path ?? ""; LoadAuto(); }
            Ed.Warn = s => Toast(s); Register(); Build(); SetTitle(); Ed.Changed += OnDoc; Ed.SelChanged += QueueUpdate; if (path != null) Stamp();
            Loaded += (_, _) => { V.Focus(); Dispatcher.BeginInvoke(new Action(() => { Startup?.Invoke(); Startup = null; StartIdle(); }), DispatcherPriority.ApplicationIdle); }; PreviewKeyDown += Keys; PreviewKeyUp += KeyUp2; Deactivated += (_, _) => HideTips(); Activated += (_, _) => { if (!AiHidden) LastActive = this; CheckDisk(); };
        }
        public static Action Startup = OfferRecovery; private Func<int, string> PageOf(Doc d) { var r = new Engine.Result(); var e = new Engine(); foreach (var _ in e.Run(d, null, r)) { } var map = new Dictionary<int, string>(); foreach (var p in r.Pages) foreach (var l in p.Items.OfType<PLine>()) if (l.Story == Doc.Main && !map.ContainsKey(l.Para)) map[l.Para] = p.Label; return p => map.TryGetValue(p, out var s) ? s : "1"; }

        private void Build()
        {
            foreach (var h in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) _root.RowDefinitions.Add(new RowDefinition { Height = h }); BuildTabs(); _root.Children.Add(_top); var body = new Grid(); foreach (var w in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star) }) body.ColumnDefinitions.Add(new ColumnDefinition { Width = w }); Grid.SetColumn(_ribbon, 1); body.Children.Add(_ribbon); Grid.SetColumn(_work, 2); body.Children.Add(_work); Grid.SetRow(body, 2); _root.Children.Add(body); Grid.SetRow(_status, 3); _root.Children.Add(_status);
            foreach (var w in new[] { new GridLength(0), new GridLength(1, GridUnitType.Star), new GridLength(0) }) _work.ColumnDefinitions.Add(new ColumnDefinition { Width = w }); _work.Children.Add(_left); Grid.SetColumn(_viewHost, 1); _work.Children.Add(_viewHost); Grid.SetColumn(_right, 2); _work.Children.Add(_right); var s1 = new GridSplitter { Width = 4, HorizontalAlignment = HorizontalAlignment.Right, Background = Brushes.Transparent }; _work.Children.Add(s1); var s2 = new GridSplitter { Width = 4, HorizontalAlignment = HorizontalAlignment.Left, Background = Brushes.Transparent }; Grid.SetColumn(s2, 2); _work.Children.Add(s2);
            V = _v1 = MakeView(); foreach (var h in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, new GridLength(0) }) _viewHost.RowDefinitions.Add(new RowDefinition { Height = h }); _viewHost.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); _viewHost.ColumnDefinitions.Add(new ColumnDefinition()); Grid.SetRow(V, 1); Grid.SetColumn(V, 1); _viewHost.Children.Add(V); Grid.SetRow(_barLayer, 1); Grid.SetColumn(_barLayer, 1); Panel.SetZIndex(_barLayer, 5); _viewHost.Children.Add(_barLayer); _barLayer.SizeChanged += (_, _) => QueueUpdate(); SetRuler(Settings.On("ruler", false)); BuildStatus(); Content = _root; _ribbon.Visibility = Visibility.Collapsed; if (Settings.On("panel", false)) SelectTab(L.T("text"));
        }
        private EditorView MakeView()
        {
            var v = new EditorView(Ed) { Zoom = Settings.Num("zoom", 1) }; v.ViewChanged += QueueUpdate; v.LayoutDone += QueueUpdate; v.Menu = Context; v.OpenLink = Follow; v.DropFiles = Dropped; v.ToolDone = QueueUpdate; v.AfterSelect = AfterSelect; v.ObjDouble = o => { if (o is ChartObj) Run("chartdata"); else Run("objfmt"); }; v.ObjDouble2 = () => Run("mathedit"); v.FormClick = FormClick; v.Area.PreviewTextInput += SlashKey; v.Area.PreviewTextInput += (_, _) => HideBar(); v.PreviewMouseLeftButtonDown += (_, _) => _typed = false; v.ViewChanged += () => { if (_bar?.Visibility == Visibility.Visible) QueueUpdate(); }; v.GotKeyboardFocus += (_, _) => { if (V != v) { V = v; QueueUpdate(); } }; v.Painted = () => { if (V == v) { _hr?.InvalidateVisual(); _vr?.InvalidateVisual(); } }; v.Follow = () => V == v || V2 == null; if (Settings.On("marks", false)) v.SetOpt(o => o.Marks = true); return v;
        }
        private void SetRuler(bool on) { if (!on) { if (_hr != null) { _viewHost.Children.Remove(_hr); _viewHost.Children.Remove(_vr); _hr = _vr = null; } return; } if (_hr != null) return; _hr = new Ruler(this, false); _vr = new Ruler(this, true); Grid.SetColumn(_hr, 1); Grid.SetRow(_vr, 1); _viewHost.Children.Add(_hr); _viewHost.Children.Add(_vr); }
        private void Split(bool on) { if (on == (V2 != null)) return; if (on) { V2 = MakeView(); V2.Zoom = _v1.Zoom; _viewHost.RowDefinitions[3].Height = new GridLength(1, GridUnitType.Star); Grid.SetRow(V2, 3); Grid.SetColumn(V2, 1); var sp = new GridSplitter { Height = 5, HorizontalAlignment = HorizontalAlignment.Stretch, Tag = "sp" }; Grid.SetRow(sp, 2); Grid.SetColumn(sp, 1); _viewHost.Children.Add(sp); _viewHost.Children.Add(V2); } else { V2.Detach(); _viewHost.Children.Remove(V2); V2 = null; V = _v1; foreach (var s in _viewHost.Children.OfType<GridSplitter>().ToList()) _viewHost.Children.Remove(s); _viewHost.RowDefinitions[3].Height = new GridLength(0); V.Focus(); } }

        private void SetTitle() { string n = DocName; _docName.Text = n + (Ed.Dirty ? L.T("s_14") : "") + (Ed.ReadOnly ? L.T("read_only_2") : ""); _docName.Foreground = Ui.Ink; Title = (Ed.Dirty ? "● " : "") + n + (Ed.ReadOnly ? L.T("read_only_3") : "") + (_master != null || _slaves.Count > 0 ? $" : {(_master ?? this)._slaves.IndexOf(this) + 2}" : "") + L.T("karu_bun_2"); }
        public string DocName => _path != null ? Path.GetFileName(_path) : _master?.DocName ?? _name ?? L.T("document_2");
        private void OnDoc() { QueueUpdate(); _spellDirty = true; _countDoc = null; }
        private bool _dirtyShown;
        private void QueueUpdate() { if (_updQ) return; _updQ = true; Dispatcher.BeginInvoke(new Action(() => { _updQ = false; if (!IsLoaded) return; if (_dirtyShown != Ed.Dirty) { _dirtyShown = Ed.Dirty; SetTitle(); } UpdateRibbon(); UpdateStatus(); UpdatePanes(); UpdateBar(); }), DispatcherPriority.Background); }
        private readonly DispatcherTimer _toastT = new() { Interval = TimeSpan.FromSeconds(5) }; public void Toast(string s) { if (Ai.Active) Ai.Messages.Add(s); _msg.Text = s; _toastT.Stop(); _toastT.Tick -= ClearToast; _toastT.Tick += ClearToast; _toastT.Start(); }
        private void ClearToast(object a, EventArgs b) { _toastT.Stop(); _msg.Text = ""; }

        // ---- ファイル ----
        public static void Open(string path)
        {
            path = Path.GetFullPath(path); var ex = Application.Current.Windows.OfType<MainWindow>().FirstOrDefault(w => string.Equals(w._path, path, StringComparison.OrdinalIgnoreCase)); if (ex != null) { if (ex.WindowState == WindowState.Minimized) ex.WindowState = WindowState.Normal; ex.Activate(); return; }
            try
            {
                Mouse.OverrideCursor = Cursors.Wait; var d = Files.Load(path); string ext = Path.GetExtension(path).ToLowerInvariant(); bool tpl = ext is ".dotx" or ".dotm"; var cur = Application.Current.Windows.OfType<MainWindow>().FirstOrDefault(w => w._path == null && !w.Ed.Dirty && w._master == null && w._slaves.Count == 0 && w.Ed.Doc.Body.End == default && w.IsActive);
                var w0 = new MainWindow(d, tpl ? null : path) { _pw = Locked.Last }; if (!tpl && (File.GetAttributes(path) & FileAttributes.ReadOnly) != 0) w0.Ed.ReadOnly = true; if (cur != null) { w0.WindowStartupLocation = WindowStartupLocation.Manual; w0.Left = cur.Left; w0.Top = cur.Top; w0.Width = cur.ActualWidth; w0.Height = cur.ActualHeight; }
                w0.Show(); cur?.Close(); Settings.Recent(path); w0.SetTitle(); if (ext == ".docm") w0.Toast(L.T("macros_vba_are_not_loaded_they"));
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Xml.XmlException or NotSupportedException or ArgumentException or FormatException) { Program.Log(e); Mouse.OverrideCursor = null; Ui.Msg(L.F("could_not_open_2", Path.GetFileName(path), e.Message)); if (!File.Exists(path)) Settings.SetList("recent", Settings.List("recent").Where(p => p != path)); }
            finally { Mouse.OverrideCursor = null; }
        }
        private void OpenDialog() { if (Ui.OpenFiles(Files.OpenFilter, true) is { } l) foreach (var p in l) Open(p); }
        private static string Ext(string p) => Path.GetExtension(p).ToLowerInvariant();
        public bool Save() { if (_master != null) return _master.Save(); V.EndIme(); if (_path == null || Ed.ReadOnly || Ext(_path) is not (".docx" or ".dotx" or ".rtf" or ".html" or ".htm" or ".md" or ".txt")) return SaveAs(); if (File.Exists(_path) && File.GetLastWriteTimeUtc(_path) != _stamp && !Ui.Ask(L.T("this_file_was_changed_by_another"))) return false; return Write(_path); }
        public bool SaveAs(string filter = null) { if (_master != null) return _master.SaveAs(filter); V.EndIme(); var fn = Ui.SaveFile(filter ?? Files.SaveFilter, _path != null ? Path.GetFileNameWithoutExtension(_path) : Guess(), _path != null ? Path.GetDirectoryName(_path) : null); if (fn == null) return false; if (Ext(fn) == ".pdf") return Pdf(fn); bool ok = Write(fn); if (ok) { _path = fn; Ed.ReadOnly = false; Ed.FilePath = _path; Stamp(); SetTitle(); Settings.Recent(_path); } return ok; }
        private string Guess() { string t = Ed.Doc.Body.Flat.Select(p => p.P.PlainText.Trim()).FirstOrDefault(s => s != "") ?? DocName; t = new string(t.Where(c => !Path.GetInvalidFileNameChars().Contains(c) && c != '￼').ToArray()); return t.Length > 40 ? t.Substring(0, 40) : t == "" ? L.T("document_2") : t; }
        private bool Write(string p)
        {
            try
            {
                Mouse.OverrideCursor = Cursors.Wait; WriteFile(Ed.Doc, p, _pw, Ed.Author);
                if (Ext(p) is not (".docx" or ".dotx") && Ed.Doc.Stories.Count > 1) Toast(L.T("some_content_such_as_headers_and")); else if (_pw != null && Ext(p) is not (".docx" or ".dotx")) Toast(L.T("saved_passwords_are_not_applied_in")); else Toast(L.T("saved_2")); Ed.MarkSaved(); _dirtyShown = false; SetTitle(); if (p == _path) Stamp(); DropRecovery(); return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { Program.Log(e); Mouse.OverrideCursor = null; Ui.Msg(L.T("could_not_save_check_that_the") + e.Message); return false; }
            finally { Mouse.OverrideCursor = null; }
        }
        /// <summary>文書を開くパスワード。null なら暗号化しない。</summary>
        private string _pw;
        private void PasswordDlg()
        {
            var f = new Form(L.T("encrypt_with_password_2")); f.Note(L.T("this_encrypts_the_contents_of_the")); var a = f.Pass(L.T("password")); var b = f.Pass(L.T("enter_again")); f.Validate(() => a.Password != b.Password ? L.T("the_two_passwords_do_not_match") : a.Password.Length > 255 ? L.T("use_255_characters_or_fewer") : null);
            if (!f.Ok()) return; string n = a.Password == "" ? null : a.Password; if (n == _pw) return; _pw = n; Ed.MarkDirty(); Toast(n == null ? L.T("encryption_removed_this_takes_effect_whe") : L.T("it_will_be_encrypted_the_next"));
        }
        public static string AskPassword(bool bad) { var c = Mouse.OverrideCursor; Mouse.OverrideCursor = null; try { var f = new Form(L.T("password")); f.Note(bad ? L.T("incorrect_password_please_try_again") : L.T("this_document_is_password_protected")); var p = f.Pass(L.T("password")); return f.Ok(L.T("open")) ? p.Password : null; } finally { Mouse.OverrideCursor = c; } }
        private void Stamp() { try { _stamp = File.GetLastWriteTimeUtc(_path); } catch (IOException) { } }
        private void CheckDisk() { if (_path == null || !File.Exists(_path) || Ed.Dirty) return; var t = File.GetLastWriteTimeUtc(_path); if (t == _stamp) return; _stamp = t; if (Ui.Ask(L.F("was_changed_by_another_program_reload", DocName))) try { Ed.Load(Files.Load(_path)); _pw = Locked.Last; } catch (Exception e) when (e is IOException or InvalidDataException or System.Xml.XmlException) { Ui.Msg(e.Message); } }
        public bool Pdf(string p = null, int from = 1, int to = int.MaxValue, bool show = true)
        {
            if (p == null) { p = Ui.SaveFile("PDF (*.pdf)|*.pdf", _path != null ? Path.GetFileNameWithoutExtension(_path) : Guess()); if (p == null) return false; }
            try { Mouse.OverrideCursor = Cursors.Wait; var (r, e) = PrintLayout(); IO.Pdf.Save(Ed.Doc, r, e, p, from, to); Toast(L.T("pdf_exported")); Mouse.OverrideCursor = null; if (show && Settings.On("openpdf")) Shell(p); return true; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Mouse.OverrideCursor = null; Ui.Msg(L.T("could_not_export_the_pdf") + e.Message); return false; } finally { Mouse.OverrideCursor = null; }
        }
        public (Engine.Result R, Engine E) PrintLayout(Doc d = null) { var e = new Engine { Opt = new LayoutOpt { Markup = V.Eng.Opt.Markup } }; var r = new Engine.Result(); foreach (var _ in e.Run(d ?? Ed.Doc, null, r)) { } r.Done = true; foreach (var p in r.Pages) p.HF = null; return (r, e); }
        public static void Shell(string p) { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(p) { UseShellExecute = true }); } catch (Exception e) when (e is Win32Exception or InvalidOperationException or FileNotFoundException) { Ui.Msg(L.T("could_not_open_3") + e.Message); } }
        private void Follow(string l)
        {
            if (l.StartsWith("#")) { if (!Ed.GoMark(l.Substring(1))) Toast(L.T("the_linked_bookmark_was_not_found")); else V.ShowCaret(true); return; }
            if (!l.Contains(":")) l = l.StartsWith("www.") ? "https://" + l : _path != null ? Path.Combine(Path.GetDirectoryName(_path), l) : l; string sc = l.Contains(":") ? l.Substring(0, l.IndexOf(':')).ToLowerInvariant() : ""; if (sc is "http" or "https" or "mailto") { Shell(l); return; }
            // 文書に仕込まれたリンクから実行ファイルなどが起動しないようにする
            string f = LocalTarget(l); if (f == null) { Ui.Msg(L.T("for_safety_links_to_files_on") + l); return; }
            string e = Ext(f); if (e is ".docx" or ".docm" or ".dotx" or ".rtf" or ".txt" or ".md") { if (File.Exists(f)) { Open(f); return; } }
            if (e is ".pdf" or ".png" or ".jpg" or ".jpeg" or ".gif" or ".xlsx" or ".pptx" or ".csv") { if (Ui.Ask(L.T("open_the_following_file") + f)) Shell(f); } else Ui.Msg(L.T("for_safety_this_type_of_link") + l);
        }
        /// <summary>リンクを手元のファイルの絶対パスにする。ネットワーク上（\\server\share や file://server/）のものは、開くだけで Windows の資格情報が相手に送られることがあるので null を返す。</summary>
        internal static string LocalTarget(string l)
        {
            try
            {
                string f = l.StartsWith("file:", StringComparison.OrdinalIgnoreCase) ? new Uri(l).LocalPath : l; if (f.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null; f = Path.GetFullPath(f);
                if (f.StartsWith(@"\\") || f.StartsWith("//") || new Uri(f).IsUnc) return null;
                var root = Path.GetPathRoot(f); if (string.IsNullOrEmpty(root) || new DriveInfo(root).DriveType is DriveType.Network or DriveType.NoRootDirectory) return null; return f;
            }
            catch (Exception x) when (x is UriFormatException or ArgumentException or NotSupportedException or PathTooLongException or System.Security.SecurityException or IOException) { return null; }
        }
        private void Dropped(string[] fs) { foreach (var f in fs) if (Ext(f) is ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".tif" or ".tiff" or ".ico" or ".webp") InsertImage(f); else if (File.Exists(f)) Open(f); }

        // ---- 自動回復 ----
        private static string RecDir => Path.Combine(Program.Local, "recovery"); private DispatcherTimer _auto; private bool _saving;
        private void StartIdle() { if (_master != null || AiHidden) return; _auto = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(Math.Max(1, Settings.Num("autosave", 3))) }; _auto.Tick += (_, _) => Recover(false); _auto.Start(); _spellT = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromMilliseconds(700) }; _spellT.Tick += (_, _) => SpellTick(); _spellT.Start(); }
        public void Recover(bool now)
        {
            if (_saving || V.Composing || !Ed.Dirty || ReferenceEquals(_recDoc, Ed.Doc)) return; var d = Ed.Doc; string pw = _pw; _recDoc = d; string f = Path.Combine(RecDir, _rec + ".docx"), src = _path ?? ""; bool real = Settings.On("autosavefile", false) && _path != null && Ext(_path) == ".docx" && !Ed.ReadOnly && !now; if (real) { Save(); return; }
            void go() { try { Directory.CreateDirectory(RecDir); DocxWriter.Save(d, f, false, pw); File.WriteAllText(f + ".txt", System.Diagnostics.Process.GetCurrentProcess().Id + "\n" + (src == "" ? _name : src)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { Program.Log(e); } finally { _saving = false; } }
            _saving = true; if (now) go(); else Task.Run(go);
        }
        private void DropRecovery() { foreach (var f in new[] { _rec + ".docx", _rec + ".docx.txt" }) try { string p = Path.Combine(RecDir, f); if (File.Exists(p)) File.Delete(p); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } _recDoc = null; }
        private static void OfferRecovery()
        {
            if (!Directory.Exists(RecDir)) return; var l = new List<(string F, string N)>(); foreach (var f in Directory.GetFiles(RecDir, "*.docx")) { string m = File.Exists(f + ".txt") ? File.ReadAllText(f + ".txt") : L.T("n0_document"); var p = m.Split('\n'); try { if (int.TryParse(p[0], out int id) && id != 0 && System.Diagnostics.Process.GetProcessById(id).ProcessName.StartsWith("Karubun")) continue; } catch (ArgumentException) { } l.Add((f, p.Length > 1 ? p[1] : L.T("document_2"))); }
            if (l.Count == 0) return;
            bool open = MessageBox.Show(Ui.Owner, L.T("there_is_a_document_that_was") + string.Join("\n", l.Select(x => "・" + Path.GetFileName(x.N) + L.T("s") + File.GetLastWriteTime(x.F).ToString("M/d H:mm") + L.T("s_2"))), L.T("document_recovery"), MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes; foreach (var (f, n) in l) { try { if (open) { var w = new MainWindow(DocxReader.Load(f)) { _pw = Locked.Last, _name = Path.GetFileNameWithoutExtension(n) + L.T("recovered") }; w.Ed.MarkDirty(); w.Show(); w.SetTitle(); } File.Delete(f); File.Delete(f + ".txt"); } catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Xml.XmlException) { Program.Log(e); } }
        }
        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e); if (_master != null) { V.Detach(); _master._slaves.Remove(this); Ed.Changed -= OnDoc; Ed.SelChanged -= QueueUpdate; return; }
            V.EndIme(); if (Ed.Dirty) { if (!Ai.Active) Activate(); var r = Ui.AskSave(this, L.F("save_changes_to", DocName)); if (r == MessageBoxResult.Cancel || (r == MessageBoxResult.Yes && !Save())) { e.Cancel = true; return; } }
            foreach (var s in _slaves.ToList()) s.Close(); _auto?.Stop(); _spellT?.Stop(); _speech?.Dispose(); DropRecovery(); if (AiHidden) { Ed.Changed -= OnDoc; Ed.SelChanged -= QueueUpdate; V.Detach(); return; }
            if (WindowState == WindowState.Normal) { Settings.Set("w", ActualWidth); Settings.Set("h", ActualHeight); }
            Settings.Set("max", WindowState == WindowState.Maximized && !_full); Settings.Set("zoom", _v1.Zoom); Settings.Save(); Ed.Changed -= OnDoc; Ed.SelChanged -= QueueUpdate; V.Detach();
        }
        private void NewWindow() { var m = _master ?? this; var w = new MainWindow(null, null, Ed) { _master = m }; m._slaves.Add(w); w._path = null; w.Show(); w.SetTitle(); m.SetTitle(); }
    }
}
