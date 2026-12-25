using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Karubun.Core;
using Karubun.Layout;
using Border = System.Windows.Controls.Border;
using Style = Karubun.Core.Style;

namespace Karubun.UI
{
    /// <summary>リボン・ステータスバー・右クリックメニュー。タブの中身は開いたときに初めて作る。</summary>
    public sealed partial class MainWindow
    {
        // ---- ツール棚 ----
        // 左の細い列で棚を選ぶと、その右に道具が縦に並ぶ。"|" で区切り、先頭の「名前:」が見出し。
        // ".id" は小さな四角い道具（アイコンだけ）、"id" は名前つきの行、"@xxx" は入力欄などの特別な部品。
        private static readonly (string Name, string Icon, string Key, bool Ctx, string Def)[] Tabs0 =
        {
            (L.T("text"), "Aa", "A", false, L.T("edit_paste_cut_copy_painter_undo")),
            (L.T("paragraph"), "left", "P", false, L.T("align_left_center_right_both_distribute")),
            (L.T("insert"), "plus", "N", false, L.T("tables_and_pictures_table_image_shapes")),
            (L.T("draw"), "pen", "D", false, L.T("tools_drawsel_lasso_eraser_pen_marker")),
            (L.T("page"), "margin", "L", false, L.T("page_margin_size_orient_cols_dir")),
            (L.T("references_2"), "book", "S", false, L.T("contents_toc_tocadd_tocup_footnotes_foot")),
            (L.T("mail_merge"), "envelope", "M", false, L.T("create_envelope_labels_recipients_merged")),
            (L.T("review"), "spell", "R", false, L.T("text_spell_spelllive_count_thesaurus_spe")),
            (L.T("view"), "read", "W", false, L.T("view_vprint_vread_vweb_voutline_vdraft")),
            (L.T("table"), "table", "T", true, L.T("select_tsel_tselall_tgrid_rows_and")),
            (L.T("picture"), "image", "G", true, L.T("adjust_pbright_pgray_popac_pcrop_look")),
            (L.T("shape_2"), "shapes", "K", true, L.T("shape_schange_stext_look_sfill_sline")),
            (L.T("chart"), "chart", "C", true, L.T("chart_chartkind_chartdata_sline_arrange")),
            (L.T("header"), "header", "E", true, L.T("insert_header_footer_pageno_date_hfpages"))
        };
        // 以前のリボンのタブ名でも開けるようにする
        private static readonly Dictionary<string, string> TabAlias = new() { [L.T("home")] = L.T("text"), [L.T("draw_2")] = L.T("draw"), [L.T("design")] = L.T("page"), [L.T("layout")] = L.T("page"), [L.T("references")] = L.T("references_2"), [L.T("mailings")] = L.T("mail_merge"), [L.T("review_2")] = L.T("review"), [L.T("table_2")] = L.T("table"), [L.T("picture_format_2")] = L.T("picture"), [L.T("shape_format")] = L.T("shape_2"), [L.T("chart_design")] = L.T("chart"), [L.T("header_and_footer")] = L.T("header") };
        private readonly Dictionary<string, (FrameworkElement El, List<(Tile T, Cmd C)> Tiles)> _built = new();
        private readonly Dictionary<string, Tile> _tabT = new();
        private string _tab;
        private List<(Tile T, Cmd C)> _tiles = new();
        private readonly List<(Tile T, Cmd C)> _quick = new();
        private ComboBox _fontBox, _sizeBox;
        private readonly TextBox _search = new() { Height = 30, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(30, 0, 10, 0), VerticalContentAlignment = VerticalAlignment.Center };
        private readonly TextBlock _docName = Ui.Label("", 13.5, Ui.Ink, true);
        private Popup _hits;

        private void BuildTabs()
        {
            // 上のバーは MainWindow.Chrome.cs。左の列（棚の切り替え）は作るが画面には置かない（設定パネルはやりたいこと検索から開く）
            BuildTop();
            // 左の列：棚の切り替え。下にファイルと設定
            var file = new Tile { Icon = "files", Text = L.T("file"), Big = true, Width = 60, Height = 54, Id = "tab.file" }; file.Click += (_, _) => Backstage(L.T("home")); _tabT[L.T("file")] = file;
            var gear = new Tile { Icon = "gear", Text = L.T("set"), Big = true, Width = 60, Height = 54, Id = "tab.options" }; gear.Click += (_, _) => Run("options");
            DockPanel.SetDock(gear, Dock.Bottom); _rail.Children.Add(gear); DockPanel.SetDock(file, Dock.Bottom); _rail.Children.Add(file); var list = new StackPanel { Margin = new Thickness(0, 6, 0, 0) }; _rail.Children.Add(list);
            foreach (var (n, ic, _, ctx, _) in Tabs0) { var t = new Tile { Icon = ic, Text = n, Big = true, Width = 60, Height = 54, Id = "tab." + n, Hot = ctx, Visibility = ctx ? Visibility.Collapsed : Visibility.Visible }; t.Click += (_, _) => { if (_tab == n && _ribbon.Visibility == Visibility.Visible) { Drawer(false); return; } SelectTab(n); }; _tabT[n] = t; list.Children.Add(t); }
        }
        private Tile Make(string id, string kind, List<(Tile, Cmd)> list)
        {
            // kind: "" はアイコンだけ、"row" は棚の行（アイコン＋名前＋キー）
            var c = _cmd[id]; bool row = kind == "row"; var t = new Tile { Id = id, Icon = c.Icon, Text = row || c.Icon == null ? c.Text : null, Left = row, Arrow = c.Drop != null, Hint = row ? KeyOf(id) : null }; if (row) { t.Height = 32; t.HorizontalAlignment = HorizontalAlignment.Stretch; } else { t.Width = 32; t.Height = 32; }
            string k = KeyOf(id); t.ToolTip = c.Text + (k != "" ? L.F("s_13", k) : "") + (c.Tip != null ? "\n" + c.Tip : ""); if (c.Act == null) t.Click += (_, _) => Run(id, t, true); else { t.Click += (_, _) => Run(id, t); if (c.Drop != null) t.DropClick += (_, _) => Run(id, t, true); }
            list.Add((t, c)); return t;
        }
        private void Drawer(bool on) { _ribbon.Visibility = on ? Visibility.Visible : Visibility.Collapsed; Settings.Set("panel", on); if (_tab != null && _tabT.TryGetValue(_tab, out var t)) t.On = on; if (!on) V.Focus(); }
        private void SelectTab(string n)
        {
            if (TabAlias.TryGetValue(n, out var al)) n = al; if (!_tabT.ContainsKey(n) || n == L.T("file")) return;
            if (_tab != null && _tabT.TryGetValue(_tab, out var o)) o.On = false; _tab = n; _tabT[n].On = true; _ribbon.Visibility = Visibility.Visible; Settings.Set("panel", true);
            if (!_built.TryGetValue(n, out var b))
            {
                var list = new List<(Tile, Cmd)>(); var col = new StackPanel { Margin = new Thickness(14, 4, 14, 16) };
                var head = new DockPanel { Margin = new Thickness(0, 10, 0, 4) }; var x = new Tile { Icon = "close", Width = 28, Height = 28, ToolTip = L.T("close_the_shelf") }; x.Click += (_, _) => Drawer(false); DockPanel.SetDock(x, Dock.Right); head.Children.Add(x); head.Children.Add(Ui.Label(n + L.T("panel"), 16, Ui.Ink, true)); col.Children.Add(head); var sw = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) }; foreach (var (sn, _, _, sctx, _) in Tabs0) { if (sctx && _tabT[sn].Visibility != Visibility.Visible) continue; string s1 = sn; var st = new Tile { Text = sn, Height = 26, On = sn == n, Id = "shelf." + sn }; st.Click += (_, _) => SelectTab(s1); sw.Children.Add(st); }
                col.Children.Add(sw);
                foreach (var g in Tabs0.First(t => t.Name == n).Def.Split('|'))
                {
                    string body = g.Trim(); int c = body.IndexOf(':'); if (c > 0) { var h = Ui.Label(body.Substring(0, c), 11.5, Ui.Sub, true); h.Margin = new Thickness(2, 14, 0, 4); col.Children.Add(h); body = body.Substring(c + 1); }
                    WrapPanel chips = null, sr = null;
                    foreach (var w in body.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (w[0] == '@') { chips = null; if (w == "@styles") { sr = null; col.Children.Add(Gallery()); continue; } if (sr == null) { sr = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) }; col.Children.Add(sr); } var r2 = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) }; Special(w, sr, r2); if (r2.Children.Count > 0) { col.Children.Add(r2); sr = null; } continue; }
                        if (!_cmd.ContainsKey(w.TrimStart('.'))) continue;
                        if (w[0] == '.') { if (chips == null) { chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 2) }; col.Children.Add(chips); } chips.Children.Add(Make(w.Substring(1), "", list)); continue; }
                        chips = null; sr = null; col.Children.Add(Make(w, "row", list));
                    }
                }
                var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = col, Focusable = false };
                _built[n] = b = (sv, list);
            }
            _ribbon.Child = b.El; _tiles = b.Tiles; QueueUpdate(); if (_tipsOn) HideTips();
        }
        private readonly Dictionary<string, NumBox> _num = new();
        private void Special(string w, Panel r1, Panel r2)
        {
            NumBox nb(string id, string label, string unit, double step, Action<double?> set, Panel p) { var l = Ui.Label(label, 12); l.Margin = new Thickness(6, 0, 4, 0); p.Children.Add(l); var b = new NumBox(null, unit, step, 0) { Width = 90, IsInForm = false, VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(b, label); bool busy = false; b.Changed += () => { if (busy || !_num.ContainsKey(id) || _loading) return; busy = true; if (b.Raw != (string)b.Tag) { b.Tag = b.Raw; set(b.Value); } busy = false; }; b.PreviewKeyDown += (_, e) => { if (e.Key == Key.Return) { V.Focus(); e.Handled = true; } }; _num[id] = b; p.Children.Add(b); return b; }
            switch (w)
            {
                case "@font":
                    _fontBox = new ComboBox { Width = 160, Height = 30, Background = Ui.Field, BorderBrush = Ui.Field, IsEditable = true, IsTextSearchEnabled = true, MaxDropDownHeight = 480, Margin = new Thickness(0, 0, 3, 0) }; AutomationProperties.SetName(_fontBox, L.T("fonts")); VirtualizingPanel.SetIsVirtualizing(_fontBox, true); _fontBox.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
                    _fontBox.DropDownOpened += (_, _) => { if (_fontBox.ItemsSource == null) { var cur = _fontBox.Text; _fontBox.ItemsSource = FontNames(); _fontBox.Text = cur; } }; _fontBox.DropDownClosed += (_, _) => { if (_fontBox.SelectedItem is string s && s != FontOf(_cf)) SetFont(s); V.Focus(); }; _fontBox.PreviewKeyDown += (_, e) => { if (e.Key == Key.Return) { SetFont(_fontBox.Text); V.Focus(); e.Handled = true; } }; r1.Children.Add(_fontBox); break;
                case "@size": _sizeBox = new ComboBox { Width = 66, Height = 30, Background = Ui.Field, BorderBrush = Ui.Field, IsEditable = true, IsTextSearchEnabled = false, ItemsSource = Editor.Sizes.Select(x => x.ToString("0.#")).ToList(), MaxDropDownHeight = 420, Margin = new Thickness(0, 0, 3, 0) }; AutomationProperties.SetName(_sizeBox, L.T("font_size")); _sizeBox.DropDownClosed += (_, _) => { if (_sizeBox.SelectedItem is string s) SetSize(s); V.Focus(); }; _sizeBox.PreviewKeyDown += (_, e) => { if (e.Key == Key.Return) { SetSize(_sizeBox.Text); V.Focus(); e.Handled = true; } }; r1.Children.Add(_sizeBox); break;
                case "@indent": nb("il", L.T("left"), "mm", 1, v => Ed.ApplyPara(f => f with { IndL = v ?? 0 }, L.T("indent")), r1); nb("ir", L.T("right"), "mm", 1, v => Ed.ApplyPara(f => f with { IndR = v ?? 0 }, L.T("indent")), r1); break;
                case "@space": nb("sb", L.T("before"), "pt", 6, v => Ed.ApplyPara(f => f with { Before = v ?? 0 }, L.T("before_paragraph")), r1); nb("sa", L.T("after"), "pt", 6, v => Ed.ApplyPara(f => f with { After = v ?? 0 }, L.T("after_paragraph")), r1); break;
                case "@objsize": nb("oh", L.T("height"), "mm", 1, v => { if (v > 1) V.SetObj(o => Resize(o, null, v.Value), L.T("size")); }, r1); nb("ow", L.T("width_3"), "mm", 1, v => { if (v > 1) V.SetObj(o => Resize(o, v.Value, null), L.T("size")); }, r2); break;
            }
        }
        private static DrawObj Resize(DrawObj o, double? w, double? h) { bool keep = o is ImageObj; return w is { } x ? o with { W = x, H = keep ? o.H * x / o.W : o.H } : o with { H = h.Value, W = keep ? o.W * h.Value / o.H : o.W }; }
        public static List<string> FontNames() { var r = Settings.List("fonts"); Mouse.OverrideCursor = Cursors.Wait; try { return r.Concat(Karubun.Layout.Fonts.Families.Where(f => !r.Contains(f))).ToList(); } finally { Mouse.OverrideCursor = null; } }
        private string FontOf(CharFmt f) => Ed.Doc.Theme.FontName(f.FontEA ?? f.Font ?? "+minorE");
        private void SetFont(string s)
        {
            s = s?.Trim(); if (string.IsNullOrEmpty(s)) return; bool latin = Settings.On("latinsplit", false) && s.All(c => c < 128); Settings.SetList("fonts", Settings.List("fonts").Where(x => x != s).Prepend(s).Take(5)); Ed.ApplyChar(f => latin ? f with { Font = s } : f with { Font = s, FontEA = s }, L.T("fonts"));
        }
        private void SetSize(string s) { if (double.TryParse(s, out double v) && v is >= 1 and <= 1638) Ed.ApplyChar(f => f with { Size = Math.Round(v * 2) / 2 }, L.T("font_size")); }

        // ---- スタイル ギャラリー ----
        private WrapPanel _gal; private StyleSheet _galSrc;
        private readonly List<(Border B, string Id)> _galItems = new();
        private FrameworkElement Gallery()
        {
            _gal = new WrapPanel { Orientation = Orientation.Horizontal, Width = 252 }; _galSrc = null; var more = new Tile { Text = L.T("open_the_style_list"), Left = true, Height = 30, Icon = "gear" }; more.Click += (_, _) => Run("styles");
            var h = new StackPanel(); h.Children.Add(_gal); h.Children.Add(more); FillGallery(); return h;
        }
        private void FillGallery()
        {
            if (_gal == null || ReferenceEquals(_galSrc, Ed.Doc.Styles)) return; _galSrc = Ed.Doc.Styles; _gal.Children.Clear(); _galItems.Clear();
            foreach (var s in Ed.Doc.Styles.Items.Values.Where(s => s.Quick && s.Type is "paragraph" or "character" && s.Quick)) { var b = new Border { Width = 122, Height = 54, Margin = new Thickness(0, 0, 4, 4), CornerRadius = new CornerRadius(8), Background = Ui.Field, ToolTip = StyleSheet.Display(s), Child = Sample(s, 34) }; string id = s.Id; b.MouseEnter += (_, _) => b.Opacity = 0.75; b.MouseLeave += (_, _) => b.Opacity = 1; b.MouseLeftButtonUp += (_, _) => { Ed.SetStyle(id); V.Focus(); }; b.MouseRightButtonUp += (_, e) => { StyleMenu(b, id); e.Handled = true; }; AutomationProperties.SetName(b, StyleSheet.Display(s)); _gal.Children.Add(b); _galItems.Add((b, id)); }
        }
        private FrameworkElement Sample(Style s, double h)
        {
            var c = s.Type == "character" ? Ed.Doc.Styles.ResolveChar(s.Id) : Ed.Doc.Styles.Resolve(s.Id).C; var t = new TextBlock { Text = L.T("aabb"), TextAlignment = TextAlignment.Center, FontSize = Math.Min(19, (c.Size ?? 10.5) * 1.2), FontFamily = new FontFamily(FontOf(c)), FontWeight = c.Bold == true ? FontWeights.Bold : FontWeights.Normal, FontStyle = c.Italic == true ? FontStyles.Italic : FontStyles.Normal, Foreground = Paint.Brush(Ed.Doc.Theme.Hex(c.Color) ?? "000000"), VerticalAlignment = VerticalAlignment.Center }; if (c.Underline is not (null or "none")) t.TextDecorations = TextDecorations.Underline;
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(h) }); g.RowDefinitions.Add(new RowDefinition()); g.Children.Add(t); var l = new TextBlock { Text = StyleSheet.Display(s), FontSize = 10.5, Foreground = Ui.Sub, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 0, 2, 0) }; Grid.SetRow(l, 1); g.Children.Add(l); return g;
        }
        private void StyleMenu(FrameworkElement at, string id)
        {
            var s = Ed.Doc.Styles[id]; Ui.Pop(at, new object[] { Ui.Item(L.T("apply"), () => Ed.SetStyle(id)), Ui.Item(L.T("update_to_match_selection"), () => Ed.UpdateStyleFromSel(id)), Ui.Item(L.T("modify"), () => StyleDlg(id)), Ui.Item(L.T("select_all_with_this_format"), () => SelectWhere(p => (p.F.Style ?? Ed.Doc.Styles.DefaultPara) == id)), null, Ui.Item(L.T("new_style_2"), () => StyleDlg(null)), Ui.Item(L.T("show_in_gallery"), () => Ed.Commit(Ed.Doc.With(Ed.Doc.Styles.With(s with { Quick = !s.Quick })), Ed.Caret, L.T("style_gallery"), null, Ed.Anchor), s.Quick), Ui.Item(L.T("delete"), s.Custom ? () => Ed.Commit(Ed.Doc.With(Ed.Doc.Styles.Without(id)), Ed.Caret, L.T("delete_style"), null, Ed.Anchor) : null) }, true);
        }

        // ---- 状態の反映 ----
        private bool _loading;
        private void UpdateRibbon()
        {
            Snap(); string ctx = _obj switch { ImageObj => L.T("picture_format_2"), ShapeObj => L.T("shape_format"), ChartObj => L.T("chart_design"), _ => Ed.StoryId.StartsWith("tb") ? null : null }; bool hf = InHF;
            void show(string n, bool on) { n = TabAlias.TryGetValue(n, out var al) ? al : n; var t = _tabT[n]; var v = on ? Visibility.Visible : Visibility.Collapsed; if (t.Visibility == v) return; t.Visibility = v; _built.Clear(); if (on && _ribbon.Visibility == Visibility.Visible) SelectTab(n); else if (!on && _tab == n) { bool open = _ribbon.Visibility == Visibility.Visible; SelectTab(L.T("text")); if (!open) Drawer(false); } }
            show(L.T("table_2"), Ed.InTable); foreach (var n in new[] { L.T("picture_format_2"), L.T("shape_format"), L.T("chart_design") }) show(n, ctx == n); show(L.T("header_and_footer"), hf);
            foreach (var (t, c) in _tiles.Concat(_quick)) { t.On = c.On?.Invoke() == true; t.IsEnabled = c.En?.Invoke() != false; if (c.Bar != null && Ed.Doc.Theme.Hex(c.Bar()) is { } b) { var br = Paint.Brush(b); if (!ReferenceEquals(t.Bar, br)) { t.Bar = br; t.InvalidateVisual(); } } }
            _loading = true; if (_fontBox != null && !_fontBox.IsKeyboardFocusWithin) { string f = FontOf(_cf); if (_fontBox.Text != f) _fontBox.Text = f; }
            if (_sizeBox != null && !_sizeBox.IsKeyboardFocusWithin) { string z = (_cf.Size ?? Ed.Doc.Styles.DefC.Size ?? 10.5).ToString("0.#"); if (_sizeBox.Text != z) _sizeBox.Text = z; }
            void num(string k, double? v) { if (_num.TryGetValue(k, out var b) && !b.IsKeyboardFocusWithin) { b.Value = v ?? 0; b.Tag = b.Raw; } }
            num("il", _cp.IndL); num("ir", _cp.IndR); num("sb", _cp.Before); num("sa", _cp.After); num("ow", _obj?.W); num("oh", _obj?.H); _loading = false;
            if (_tab == L.T("text")) { FillGallery(); string cur = _cf.Style ?? _cp.Style ?? Ed.Para.F.Style ?? Ed.Doc.Styles.DefaultPara; foreach (var (b, id) in _galItems) b.Background = id == cur ? Ui.On : Ui.Field; }
            V.Locked = Ed.ReadOnly;
        }

        // ---- ステータスバー ----
        private readonly TextBlock _msg = Ui.Label("", 12, Ui.Accent); private readonly Tile _sPage = new() { Height = 26 }, _sCount = new() { Height = 26 }, _sMode = new() { Height = 26 }, _sZoom = new() { Height = 26, Width = 52 }; private Slider _zs; private Doc _countDoc; private Editor.Stats _stat;
        private void BuildStatus()
        {
            var l = new StackPanel { Orientation = Orientation.Horizontal }; _status.Children.Add(l); l.Children.Add(_sPage); l.Children.Add(_sCount); l.Children.Add(_sMode); _msg.Margin = new Thickness(12, 0, 0, 0); _msg.TextWrapping = TextWrapping.NoWrap; _msg.TextTrimming = TextTrimming.CharacterEllipsis; AutomationProperties.SetLiveSetting(_msg, AutomationLiveSetting.Polite); _sPage.Click += (_, _) => Run("goto"); _sCount.Click += (_, _) => Run("count"); _sMode.Click += (_, _) => Run("overtype"); _sZoom.Click += (_, _) => Run("zoom");
            var r = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 8, 0) }; DockPanel.SetDock(r, Dock.Right); _status.Children.Add(r); l.Margin = new Thickness(8, 0, 0, 0);
            var m = new Tile { Icon = "minus", Width = 24, Height = 26, ToolTip = L.T("zoom_out") }; m.Click += (_, _) => Run("zout"); r.Children.Add(m); _zs = new Slider { Width = 120, Margin = new Thickness(2, 0, 2, 0), Minimum = -1, Maximum = 1, VerticalAlignment = VerticalAlignment.Center, Focusable = false, ToolTip = L.T("zoom") }; _zs.ValueChanged += (_, _) => { if (!_zBusy) V.SetZoom(Math.Round(Math.Pow(_zs.Value < 0 ? 10 : 5, _zs.Value) * 100) / 100); }; var p = new Tile { Icon = "plus", Width = 24, Height = 26, ToolTip = L.T("zoom_in") }; p.Click += (_, _) => Run("zin"); r.Children.Add(_zs); r.Children.Add(p); r.Children.Add(_sZoom); _status.Children.Add(_msg);
        }
        private bool _zBusy; private DispatcherTimer _cntT;
        private void UpdateStatus()
        {
            int n = V.Pages.Count; _sPage.Set(null, n == 0 ? "" : V.Fluid ? L.T("no_page_shown") : L.F("pages_3", V.CurPage + 1, n, (V.Busy ? "+" : ""))); if (_sPage.Visibility != Visibility.Visible) _sPage.Visibility = Visibility.Visible;
            if (Ed.HasSel && _obj == null) { _countDoc = null; _sCount.Set(null, L.F("characters_selected", Editor.Count(Ed.SelText).Chars)); } else { if (!ReferenceEquals(_countDoc, Ed.Doc)) { if (_cntT == null) { _cntT = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromMilliseconds(400) }; _cntT.Tick += (_, _) => { _cntT.Stop(); _countDoc = Ed.Doc; _stat = Editor.Count(Ed.Doc); if (!Ed.HasSel) _sCount.Set(null, L.F("characters_2", _stat.Chars)); }; } _cntT.Stop(); _cntT.Start(); } if (_stat != null) _sCount.Set(null, L.F("characters_2", _stat.Chars)); }
            _sMode.Set(null, (V.ExtendMode ? L.T("extend_selection") : "") + (Ed.Track ? L.T("track_changes_on") : "") + (_rec0 != null ? L.T("recording") : "") + (Ed.Overtype ? L.T("overwrite_mode") : "")); _sZoom.Set(null, $"{V.Zoom * 100:0}%"); _zBusy = true; _zs.Value = V.Zoom < 1 ? Math.Log(V.Zoom, 10) : Math.Log(V.Zoom, 5); _zBusy = false;
        }

        // ---- 右クリック・選択直後のミニツールバー ----
        private void Context(Point p)
        {
            Snap(); var l = new List<object>(); var c = Ed.Caret;
            if (SpellAt(c) is { } sp) { foreach (var s in Suggest(sp.Word).Take(5)) { var m = Ui.Item(s, () => Ed.Replace(sp.A, sp.B, s)); m.FontWeight = FontWeights.SemiBold; l.Add(m); } if (l.Count == 0) l.Add(Ui.Item(L.T("no_suggestions"))); l.Add(Ui.Item(L.T("ignore_all"), () => { Ignored.Add(sp.Word); _spellDirty = true; })); l.Add(Ui.Item(L.T("add_to_dictionary"), () => AddWord(sp.Word))); l.Add(null); }
            l.Add(Mi("cut")); l.Add(Mi("copy")); l.Add(Mi("paste")); l.Add(Mi("pastetext")); l.Add(null);
            if (_obj != null) { foreach (var id in _obj is ImageObj ? new[] { "pchange", "pcrop", "wrap", "pos", "front", "back", "caption", "alt", "psave", "objfmt" } : _obj is ChartObj ? new[] { "chartdata", "wrap", "pos", "caption", "alt", "objfmt" } : new[] { "stext", "wrap", "pos", "front", "back", "sfill", "sline", "objfmt" }) l.Add(Sub(id)); }
            else
            {
                if (Ed.InTable) { l.Add(Ui.Item(L.T("insert"), null, false, null, "plus", Mi("trowup"), Mi("trowdn"), Mi("tcolleft"), Mi("tcolright"), Ui.Item(L.T("insert_cells_shift_right"), () => Ed.InsertCells(false)), Ui.Item(L.T("insert_cells_shift_down"), () => Ed.InsertCells(true)))); l.Add(Sub("tdel")); if (Ed.CellSel(out _, out _)) l.Add(Mi("tmerge")); else l.Add(Mi("tsplit")); l.Add(Sub("tborder")); l.Add(Mi("tpad")); l.Add(null); }
                if (Ed.ChangeAt(c) != null) { l.Add(Ui.Item(L.T("accept_this_change_2"), () => Ed.SettleSel(true), false, null, "accept")); l.Add(Ui.Item(L.T("reject_this_change"), () => Ed.SettleSel(false), false, null, "reject")); l.Add(null); }
                if (Ed.LinkAt(c) is { } lk) { l.Add(Ui.Item(L.T("open_link"), () => Follow(lk), false, null, "link")); l.Add(Ui.Item(L.T("edit_link"), LinkDlg)); l.Add(Mi("unlink")); } else l.Add(Mi("link"));
                if (Ed.Para.F.Region != null || Ed.Para.Runs.Any(r => r.Obj is FieldObj)) { l.Add(Mi("tocup")); l.Add(Mi("fieldcode")); }
                if (_cp.Num is > 0) { l.Add(Ui.Item(L.T("restart_at_1"), () => Ed.RestartList(1))); l.Add(Ui.Item(L.T("number_automatically"), () => Ed.RestartList(null))); l.Add(Ui.Item(L.T("numbering_settings"), ListDlg)); }
                l.Add(Mi("comment")); l.Add(null); l.Add(Mi("font")); l.Add(Mi("para")); if (Ed.HasSel) { l.Add(Mi("thesaurus")); l.Add(Mi("translate")); l.Add(Mi("speak")); }
            }
            Ui.Pop(V.Area, l, true);
        }
        private object Sub(string id) { var c = _cmd[id]; var m = Ui.Item(c.Text + (c.Act == null ? "…" : ""), () => Run(id, V.Area, c.Act == null), false, KeyOf(id), c.Icon); m.IsEnabled = c.En?.Invoke() != false; return m; }
        private void AfterSelect()
        {
            if (V.Tool == "painter") { if (!Ed.HasSel) { var (a, b) = Ed.WordAt(Ed.Caret); Ed.Select(a, b); } ApplyFormat(_clipFmt); if (System.Windows.Input.Keyboard.Modifiers != ModifierKeys.Control) V.Tool = null; QueueUpdate(); return; }
            // 選択直後のバーはアクション バー（MainWindow.Chrome.cs の UpdateBar）に移した
        }

        // ---- キー ヒント（Alt） ----
        private bool _tipsOn; private readonly List<(Popup P, string K, Action A)> _tipL = new(); private string _tipBuf = "";
        private void ShowTips()
        {
            HideTips(); if (_ribbon.Visibility == Visibility.Visible) { CmdTips(); return; }
            OpenPalette();
        }
        private void CmdTips() { HideTips(); _tipsOn = true; const string a = "ABCDEFGHIJKLMNOPQRSTUVWXYZ"; bool two = _tiles.Count > 26; for (int i = 0; i < _tiles.Count; i++) { var t = _tiles[i].T; string k = two ? $"{a[i / 26]}{a[i % 26]}" : a[i].ToString(); Tip(t, k, () => t.Fire()); } }
        private void Tip(FrameworkElement t, string k, Action a) { var p = new Popup { PlacementTarget = t, Placement = PlacementMode.Relative, HorizontalOffset = t.ActualWidth / 2 - 8, VerticalOffset = t.ActualHeight - 10, AllowsTransparency = true, Child = new Border { Background = Ui.Ink, CornerRadius = new CornerRadius(3), Padding = new Thickness(4, 0, 4, 1), Child = new TextBlock { Text = k, Foreground = Brushes.White, FontSize = 11, FontFamily = Ui.Font } } }; p.IsOpen = true; _tipL.Add((p, k, a)); }
        private void TipKey(Key k) { _tipBuf += k is >= Key.D0 and <= Key.D9 ? ((char)('0' + (k - Key.D0))).ToString() : k.ToString(); var h = _tipL.FirstOrDefault(t => t.K == _tipBuf); if (h.A != null) { HideTips(); h.A(); } else if (!_tipL.Any(t => t.K.StartsWith(_tipBuf))) HideTips(); }
        private void HideTips() { foreach (var t in _tipL) t.P.IsOpen = false; _tipL.Clear(); _tipsOn = false; _tipBuf = ""; }
    }
}
