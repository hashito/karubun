using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Karubun.Core;
using Karubun.Layout;
using Border = System.Windows.Controls.Border;

namespace Karubun.UI
{
    /// <summary>
    /// アプリの印。藍の角丸に白の「ぶ」。字はフォントを使わず線で描く（exe のアイコンも同じ絵から作る）。
    /// </summary>
    public sealed class Badge : FrameworkElement
    {
        // 100×100 の中の「ぶ」（ふ＋濁点）
        private const string Glyph = "M43,15 C49,18 53,22 55,29 M50,36 C59,46 66,57 60,70 C56,79 46,81 39,77 M26,58 C22,65 18,71 14,77 M73,56 C79,62 84,69 87,77 M78,13 L84,25 M89,9 L95,21";
        private static Geometry _g;
        public static Geometry G { get { if (_g == null) { _g = Geometry.Parse(Glyph); _g.Freeze(); } return _g; } }
        public Badge() { Width = Height = 26; SnapsToDevicePixels = true; }
        protected override void OnRender(DrawingContext dc) => Draw(dc, new Rect(0, 0, ActualWidth, ActualHeight));
        public static void Draw(DrawingContext dc, Rect r)
        {
            double s = Math.Min(r.Width, r.Height), rr = s * 0.24; dc.DrawRoundedRectangle(Ui.Accent, null, new Rect(r.X, r.Y, s, s), rr, rr);
            // 小さいときは線を太めにして潰れないようにする
            double w = s < 20 ? 12 : s < 40 ? 10.5 : 9; double k = s * 0.66 / 100;
            dc.PushTransform(new MatrixTransform(k, 0, 0, k, r.X + s * 0.15, r.Y + s * 0.2));
            dc.DrawGeometry(null, new Pen(Brushes.White, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, G); dc.Pop();
        }
    }

    /// <summary>上のバー（印・文書名・やりたいこと検索・保存/元に戻す/やり直し）、やりたいこと検索、アクション バー。</summary>
    public sealed partial class MainWindow
    {
        // ---- 上のバー ----
        private void BuildTop()
        {
            var name = new StackPanel { Orientation = Orientation.Horizontal, Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = L.T("file_open_save_print_export"), Margin = new Thickness(14, 0, 0, 0) };
            var badge = new Badge { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) }; AutomationProperties.SetName(badge, L.T("karu_bun")); name.Children.Add(badge);
            _docName.TextWrapping = TextWrapping.NoWrap; _docName.TextTrimming = TextTrimming.CharacterEllipsis; _docName.MaxWidth = 260; _docName.FontWeight = FontWeights.SemiBold; _docName.FontSize = 13; name.Children.Add(_docName);
            name.MouseLeftButtonUp += (_, _) => Backstage(L.T("home")); DockPanel.SetDock(name, Dock.Left); _top.Children.Add(name);
            var r = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 0) }; DockPanel.SetDock(r, Dock.Right); _top.Children.Add(r);
            foreach (var id in new[] { "save", "undo", "redo" }) { var t = Make(id, "", _quick); t.Width = 34; t.Height = 32; r.Children.Add(t); }
            var hint = new TextBlock { Text = L.T("tell_me_what_you_want_to"), FontSize = 12.5, Foreground = Ui.Sub, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(34, 0, 0, 0) };
            var lens = new Tile { Icon = "search", Width = 30, Height = 30, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(4, 0, 0, 0) };
            var sg = new Grid { Width = 560, MinWidth = 200, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            sg.Children.Add(new Border { CornerRadius = new CornerRadius(17), Background = Brushes.White, BorderBrush = Paint.Brush("DADDE3"), BorderThickness = new Thickness(1), Height = 34, Child = _search }); sg.Children.Add(lens); sg.Children.Add(hint); AutomationProperties.SetName(_search, L.T("tell_me_what_you_want_to_2"));
            _search.TextChanged += (_, _) => { hint.Visibility = _search.Text == "" ? Visibility.Visible : Visibility.Collapsed; Palette(); };
            _search.GotKeyboardFocus += (_, _) => { if (_search.Text == "") Palette(); };
            _search.PreviewKeyDown += PaletteKey; _search.LostKeyboardFocus += (_, _) => { if (_hits != null && !_hits.IsKeyboardFocusWithin) _hits.IsOpen = false; };
            _top.Children.Add(sg);
            _top.SizeChanged += (_, _) => sg.Width = Math.Max(200, Math.Min(560, _top.ActualWidth - 2 * 330));
        }

        // ---- やりたいこと検索 ----
        /// <summary>何も打っていないときに出すもの</summary>
        private static readonly string[] First = { "h1", "h2", "normal", "bold", "bullets", "numbers", "table", "image", "link", "comment", "find", "replace", "font", "para", "pdf", "shelf:text" };
        private readonly List<(Tile T, Cmd C)> _hitList = new(); private int _hitAt; private string _palGroup;
        /// <summary>ひらがな・小文字・半角にそろえる（読みで探すため）。</summary>
        internal static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return ""; s = s.Normalize(System.Text.NormalizationForm.FormKC).ToLowerInvariant(); var b = new System.Text.StringBuilder(s.Length);
            foreach (char c in s) b.Append(c is >= 'ァ' and <= 'ヶ' ? (char)(c - 0x60) : c); return b.ToString().Replace(" ", "").Replace("　", "");
        }
        internal IEnumerable<Cmd> Find(string q, string group = null)
        {
            string n = Norm(q); if (n == "") return group != null ? _cmd.Values.Where(c => c.Group == group) : First.Where(_cmd.ContainsKey).Select(id => _cmd[id]);
            int score(Cmd c) { string t = Norm(c.Text), r = c.Reading ?? ""; if (t.StartsWith(n)) return 0; if (t.Contains(n)) return 1; if (r.StartsWith(n)) return 2; if (r.Contains(n)) return 3; if (Norm(c.Tip).Contains(n) || Norm(c.Group).Contains(n) || c.Id == q) return 4; return 99; }
            return _cmd.Values.Select(c => (C: c, S: score(c))).Where(x => x.S < 99).OrderBy(x => x.S).ThenBy(x => x.C.Group == group ? 0 : 1).ThenBy(x => x.C.Text.Length).Select(x => x.C);
        }
        private void Palette()
        {
            if (!_search.IsKeyboardFocused && _search.Text == "") { if (_hits != null) _hits.IsOpen = false; return; }
            var sp = new StackPanel { Width = 552 }; _hitList.Clear(); _hitAt = 0;
            if (_search.Text == "") { var h = Ui.Label(_palGroup != null ? _palGroup + L.T("commands") : L.T("frequently_used_search_by_words_or"), 11.5, Ui.Sub); h.Margin = new Thickness(10, 4, 0, 4); sp.Children.Add(h); }
            foreach (var c in Find(_search.Text.Trim(), _palGroup).Take(60))
            {
                string k = KeyOf(c.Id); var t = new Tile { Icon = c.Icon ?? " ", Text = c.Text, Hint = c.Group + (k != "" ? "　" + k : ""), Left = true, Height = 32, Id = c.Id, ToolTip = c.Tip }; t.IsEnabled = c.En?.Invoke() != false;
                var cc = c; t.Click += (_, _) => PaletteRun(cc); sp.Children.Add(t); _hitList.Add((t, c));
            }
            if (_hitList.Count == 0) { var l = Ui.Label(L.T("not_found"), 12.5, Ui.Sub); l.Margin = new Thickness(10, 6, 0, 6); sp.Children.Add(l); }
            else _hitList[0].T.On = true;
            if (_hits == null) { _hits = new Popup { PlacementTarget = _search, Placement = PlacementMode.Bottom, VerticalOffset = 8, HorizontalOffset = -36, StaysOpen = true, AllowsTransparency = true }; }
            var sv = new ScrollViewer { Content = sp, MaxHeight = 460, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            _hits.Child = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(12), BorderBrush = Ui.Line, BorderThickness = new Thickness(1), Padding = new Thickness(4), Margin = new Thickness(8, 0, 8, 12), Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Opacity = 0.16 }, Child = sv }; _hits.IsOpen = true;
        }
        private void PaletteKey(object o, KeyEventArgs e)
        {
            if (e.Key is Key.Down or Key.Up && _hitList.Count > 0) { _hitList[_hitAt].T.On = false; _hitAt = (_hitAt + (e.Key == Key.Down ? 1 : _hitList.Count - 1)) % _hitList.Count; _hitList[_hitAt].T.On = true; _hitList[_hitAt].T.BringIntoView(); e.Handled = true; }
            else if (e.Key == Key.Return && _hits?.IsOpen == true && _hitList.Count > 0) { PaletteRun(_hitList[_hitAt].C); e.Handled = true; }
            else if (e.Key == Key.Escape) { ClosePalette(); e.Handled = true; }
        }
        private void PaletteRun(Cmd c) { ClosePalette(); Run(c.Id, _search); }
        private void ClosePalette() { _palGroup = null; if (_hits != null) _hits.IsOpen = false; _search.Text = ""; V.Focus(); }
        /// <summary>やりたいこと検索を開く。group を渡すとそのコマンドを先に並べる（アクション バーの「…」）。</summary>
        private void OpenPalette(string group = null) { _palGroup = group; _search.Text = ""; _search.Focus(); Palette(); }

        // ---- アクション バー ----
        // 選んだもの（文字・表・図・図形・グラフ・ヘッダー）のすぐ下に浮かぶ細いバー。右端の「…」でやりたいこと検索を開く。
        private readonly Canvas _barLayer = new() { ClipToBounds = true }; private Border _bar; private string _barKey; private readonly List<(Tile T, Cmd C)> _barTiles = new(); private bool _typed;
        private (string Key, string Group, string[] Ids) BarSet()
        {
            if (_obj is ImageObj) return ("img", L.T("picture"), new[] { "pcrop", "pframe", "|", "wrap", "pos", "front", "back", "|", "alt", "objfmt" });
            if (_obj is ChartObj) return ("chart", L.T("chart"), new[] { "chartdata", "chartkind", "|", "wrap", "pos", "|", "alt", "objfmt" });
            if (_obj is ShapeObj) return ("shape", L.T("shape_2"), new[] { "sfill", "sline", "stext", "|", "wrap", "pos", "front", "back", "|", "objfmt" });
            if (InHF) return ("hf", L.T("header"), new[] { "pageno", "hfpages", "date", "|", "hffirst", "hfeven", "|", "hfclose" });
            if (Ed.HasSel) return ("text", L.T("text"), new[] { "bold", "italic", "underline", "highlight", "color", "|", "h1", "h2", "normal", "|", "bullets", "numbers", "|", "link", "comment" });
            if (Ed.InTable) return ("table", L.T("table"), new[] { "trowdn", "tcolright", "tdel", "tmerge", "|", "tshade", "tborder", "tstyle" });
            return default;
        }
        private void UpdateBar()
        {
            bool show = Settings.On("mini") && !_full && !Ed.ReadOnly && V.Tool == null && !V.Composing && _back == null && (Ed.HasSel || !_typed);
            var set = show ? BarSet() : default; if (set.Ids == null) { if (_bar != null) _bar.Visibility = Visibility.Collapsed; return; }
            if (_barKey != set.Key || _bar == null)
            {
                _barKey = set.Key; _barTiles.Clear(); var sp = new StackPanel { Orientation = Orientation.Horizontal };
                foreach (var id in set.Ids) { if (id == "|") { sp.Children.Add(new Border { Width = 1, Height = 18, Background = Ui.Line, Margin = new Thickness(4, 0, 4, 0) }); continue; } if (!_cmd.ContainsKey(id)) continue; var t = Make(id, "", _barTiles); t.Width = 32; t.Height = 32; sp.Children.Add(t); }
                sp.Children.Add(new Border { Width = 1, Height = 18, Background = Ui.Line, Margin = new Thickness(4, 0, 4, 0) }); var more = new Tile { Text = "…", Width = 32, Height = 32, Id = "bar.more", ToolTip = L.T("more_actions_search_for_what_you") }; string g = set.Group; more.Click += (_, _) => OpenPalette(g); sp.Children.Add(more);
                if (_bar != null) _barLayer.Children.Remove(_bar);
                _bar = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(20), BorderBrush = Ui.Line, BorderThickness = new Thickness(1), Padding = new Thickness(8, 2, 8, 2), Child = sp, Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 2, Opacity = 0.14 } };
                AutomationProperties.SetName(_bar, L.T("action_bar")); _barLayer.Children.Add(_bar);
            }
            foreach (var (t, c) in _barTiles) { t.On = c.On?.Invoke() == true; t.IsEnabled = c.En?.Invoke() != false; if (c.Bar != null && Ed.Doc.Theme.Hex(c.Bar()) is { } b) t.Bar = Paint.Brush(b); }
            var r = V.CaretRect(Ed.SelB); if (r == null || !V.Area.IsVisible) { _bar.Visibility = Visibility.Collapsed; return; }
            _bar.Visibility = Visibility.Visible; _bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); var sz = _bar.DesiredSize;
            Point a, b2; try { a = V.Area.TranslatePoint(new Point(Math.Min(r.Value.X, V.CaretRect(Ed.SelA)?.X ?? r.Value.X), r.Value.Bottom), _barLayer); b2 = V.Area.TranslatePoint(new Point(r.Value.X, r.Value.Top), _barLayer); } catch (InvalidOperationException) { _bar.Visibility = Visibility.Collapsed; return; }
            double y = a.Y + 10; if (y + sz.Height > _barLayer.ActualHeight - 16) y = b2.Y - sz.Height - 10; double x = Math.Max(8, Math.Min(a.X - 12, _barLayer.ActualWidth - sz.Width - 24));
            if (y < 0 || y > _barLayer.ActualHeight) { _bar.Visibility = Visibility.Collapsed; return; }
            Canvas.SetLeft(_bar, x); Canvas.SetTop(_bar, y);
        }
        private void HideBar() { _typed = true; if (_bar != null) _bar.Visibility = Visibility.Collapsed; }

        // ---- 設定パネル（以前の「棚」）を検索から開くコマンド ----
        private void RegisterShelves()
        {
            _grp = L.T("view");
            foreach (var (n, ic, _, ctx, _) in Tabs0) { string name = n; C("shelf:" + L.ArgId(n), n + L.T("panel"), ic.Length > 2 ? ic : "cols", () => SelectTab(name), null, () => _tab == name && _ribbon.Visibility == Visibility.Visible, ctx ? () => _tabT[name].Visibility == Visibility.Visible : null, null, L.F("opens_the_tools_font_size_style", n)).Reading = Readings.Of("shelf:" + L.To("ja", n), n + L.T("panel")); }
        }
    }
}
