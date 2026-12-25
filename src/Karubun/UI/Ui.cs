using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using Karubun.Layout;

namespace Karubun.UI
{
    /// <summary>色・文字・共通部品。白地に墨色と藍（かるシリーズ共通の色）だけを使い、影や立体感は付けない。</summary>
    public static class Ui
    {
        public static readonly Brush Accent = Paint.Brush("4F5BD5"), Ink = Paint.Brush("2B2F36"), Sub = Paint.Brush("8A9099"), Line = Paint.Brush("ECEDF0"), Desk = Paint.Brush("F7F8FA"), Field = Paint.Brush("F2F3F5"), HoverB = Paint.Brush("F2F3F5"), On = Paint.Brush("ECEEFB"), Press = Paint.Brush("DDE1F8"), Dis = Paint.Brush("C4C7CE"), Night = Paint.Brush("2B2F36"), NightHover = Paint.Brush("3D424B");
        public static readonly Pen Edge = Mk(new Pen(Paint.Brush("E4E6EA"), 1)); public static readonly FontFamily Font = new("Yu Gothic UI, Segoe UI"), Sym = new("Segoe Fluent Icons, Segoe MDL2 Assets"); private static readonly Typeface Tf = new(Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        private static Pen Mk(Pen p) { p.Freeze(); return p; }
        public static Pen Dash(string hex) => Mk(new Pen(Paint.Brush(hex), 1) { DashStyle = DashStyles.Dash });
        public static FormattedText Fmt(string s, double size, Brush b) => new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Tf, size, b, 1.25);
        public static void Text(DrawingContext dc, string s, Point p, double size, Brush b) => dc.DrawText(Fmt(s, size, b), p);

        /// <summary>細いスクロールバー・白いメニューなど、既定の見た目を置き換える。</summary>
        public static void Init(ResourceDictionary r)
        {
            const string ns = "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";
            var d = (ResourceDictionary)XamlReader.Parse($@"<ResourceDictionary {ns}>
<Style x:Key='Thumb' TargetType='Thumb'><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Thumb'><Border x:Name='b' CornerRadius='3' Background='#D5D8DE' Margin='4'/><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#A9AEB8'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Pg' TargetType='RepeatButton'><Setter Property='Focusable' Value='False'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ScrollBar'><Setter Property='Width' Value='12'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Border Background='Transparent'><Track x:Name='PART_Track' IsDirectionReversed='True'><Track.DecreaseRepeatButton><RepeatButton Style='{{StaticResource Pg}}' Command='ScrollBar.PageUpCommand'/></Track.DecreaseRepeatButton><Track.Thumb><Thumb Style='{{StaticResource Thumb}}' MinHeight='28'/></Track.Thumb><Track.IncreaseRepeatButton><RepeatButton Style='{{StaticResource Pg}}' Command='ScrollBar.PageDownCommand'/></Track.IncreaseRepeatButton></Track></Border></ControlTemplate></Setter.Value></Setter>
<Style.Triggers><Trigger Property='Orientation' Value='Horizontal'><Setter Property='Width' Value='Auto'/><Setter Property='Height' Value='12'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Border Background='Transparent'><Track x:Name='PART_Track'><Track.DecreaseRepeatButton><RepeatButton Style='{{StaticResource Pg}}' Command='ScrollBar.PageLeftCommand'/></Track.DecreaseRepeatButton><Track.Thumb><Thumb Style='{{StaticResource Thumb}}' MinWidth='28'/></Track.Thumb><Track.IncreaseRepeatButton><RepeatButton Style='{{StaticResource Pg}}' Command='ScrollBar.PageRightCommand'/></Track.IncreaseRepeatButton></Track></Border></ControlTemplate></Setter.Value></Setter></Trigger></Style.Triggers></Style>
<Style TargetType='ComboBox'><Setter Property='Background' Value='#F2F3F5'/><Setter Property='BorderBrush' Value='#F2F3F5'/><Setter Property='VerticalContentAlignment' Value='Center'/><Style.Triggers><Trigger Property='IsEditable' Value='False'><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBox'><Grid><ToggleButton Focusable='False' ClickMode='Press' IsChecked='{{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={{RelativeSource TemplatedParent}}}}'><ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border x:Name='b' Background='#F2F3F5' BorderBrush='#F2F3F5' BorderThickness='1' CornerRadius='6'><Path HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,7,0' Data='M0,0 L3.5,3.5 L7,0' Stroke='#5A606B'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#E9EAED'/></Trigger></ControlTemplate.Triggers></ControlTemplate></ToggleButton.Template></ToggleButton><ContentPresenter Margin='7,3,20,3' IsHitTestVisible='False' VerticalAlignment='Center' Content='{{TemplateBinding SelectionBoxItem}}' ContentTemplate='{{TemplateBinding SelectionBoxItemTemplate}}'/><Border x:Name='f' BorderBrush='#4F5BD5' BorderThickness='1.5' CornerRadius='6' IsHitTestVisible='False' Visibility='Collapsed'/><Popup x:Name='PART_Popup' IsOpen='{{TemplateBinding IsDropDownOpen}}' AllowsTransparency='True' Focusable='False' Placement='Bottom'><Border Background='White' BorderBrush='#E4E6EA' BorderThickness='1' CornerRadius='6' Padding='0,4' MinWidth='{{TemplateBinding ActualWidth}}' MaxHeight='{{TemplateBinding MaxDropDownHeight}}'><ScrollViewer><ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/></ScrollViewer></Border></Popup></Grid><ControlTemplate.Triggers><Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='f' Property='Visibility' Value='Visible'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.5'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Trigger></Style.Triggers></Style>
<Style TargetType='Button'><Setter Property='Background' Value='#F2F3F5'/><Setter Property='Foreground' Value='#2B2F36'/><Setter Property='BorderBrush' Value='#F2F3F5'/><Setter Property='BorderThickness' Value='0'/><Setter Property='Padding' Value='14,5'/><Setter Property='MinHeight' Value='30'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='b' CornerRadius='15' Background='{{TemplateBinding Background}}' BorderBrush='{{TemplateBinding BorderBrush}}' BorderThickness='{{TemplateBinding BorderThickness}}' Padding='{{TemplateBinding Padding}}'><ContentPresenter HorizontalAlignment='{{TemplateBinding HorizontalContentAlignment}}' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#E9EAED'/></Trigger><Trigger Property='IsDefault' Value='True'><Setter TargetName='b' Property='Background' Value='#4F5BD5'/><Setter TargetName='b' Property='BorderBrush' Value='#4F5BD5'/><Setter Property='Foreground' Value='White'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#4F5BD5'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='TextBox'><Setter Property='BorderBrush' Value='#E4E6EA'/><Setter Property='Background' Value='White'/><Setter Property='Padding' Value='6,4'/><Setter Property='VerticalContentAlignment' Value='Center'/></Style>
<Style TargetType='ToolTip'><Setter Property='Background' Value='#2B2F36'/><Setter Property='Foreground' Value='White'/><Setter Property='BorderThickness' Value='0'/><Setter Property='Padding' Value='9,5'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToolTip'><Border Background='#2B2F36' CornerRadius='6' Padding='{{TemplateBinding Padding}}'><ContentPresenter/></Border></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='GridSplitter'><Setter Property='Background' Value='#ECEDF0'/></Style>
</ResourceDictionary>"); r.MergedDictionaries.Add(d);
        }
        public static void Thin(ScrollBar _) { }

        // ---- メニュー ----
        public static MenuItem Item(string text, Action act = null, bool check = false, string key = null, string icon = null, params object[] kids) { var m = new MenuItem { Header = text.Replace("_", "__"), IsChecked = check, InputGestureText = key ?? "", IsEnabled = act != null || kids.Length > 0 }; if (icon != null) m.Icon = new Tile { Icon = icon, Width = 16, Height = 16, IsHitTestVisible = false }; if (act != null) m.Click += (_, _) => act(); foreach (var k in kids) m.Items.Add(k ?? new Separator()); return m; }
        public static void Pop(FrameworkElement at, params object[] items) => Pop(at, (IEnumerable<object>)items);
        public static ContextMenu Pop(FrameworkElement at, IEnumerable<object> items, bool mouse = false)
        {
            if (Ai.Active) { AiPick(Ai.MenuChoices(items)); return new ContextMenu(); }
            var m = new ContextMenu { PlacementTarget = at, Placement = mouse ? PlacementMode.MousePoint : PlacementMode.Bottom, MaxHeight = 620, FontFamily = Font, FontSize = 12.5 }; foreach (var i in items) m.Items.Add(i ?? new Separator()); m.IsOpen = true; return m;
        }
        /// <summary>AI からの実行では、メニューや一覧を開く代わりに args.choice で選ぶ。</summary>
        internal static void AiPick(IList<(string Name, Action Act)> l, string key = "choice", Dictionary<string, object>[] extra = null)
        {
            var f = Ai.Field(key, "choice", true, null, l.Select(x => x.Name)); if (Ai.Probe) { var all = new List<Dictionary<string, object>> { f }; if (extra != null) all.AddRange(extra); throw new AiProbe(all); }
            string ch = Ai.Str(key); if (ch == null) throw Ai.Missing(f); int i = Ai.Choose(ch, l.Select(x => x.Name).ToList()); if (i < 0) throw new AiError("invalid_args", L.F("cannot_be_selected", key, ch), new[] { f }); l[i].Act();
        }
        /// <summary>小さな浮き窓。choices を渡すと AI からの実行でも選べる（渡さないと AI からは使えない）。</summary>
        public static Popup Panel(FrameworkElement at, UIElement content, IList<(string Name, Action Act)> choices = null, string key = "choice", Dictionary<string, object>[] extra = null)
        {
            if (Ai.Active) { if (choices == null) throw new AiError("not_supported", L.T("this_action_uses_only_parts_selected")); AiPick(choices, key, extra); return new Popup(); }
            var p = new Popup { PlacementTarget = at, StaysOpen = false, AllowsTransparency = true, Placement = PlacementMode.Bottom, PopupAnimation = PopupAnimation.None, Child = new Border { Background = Brushes.White, BorderBrush = Paint.Brush("E4E6EA"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(10), Child = content } }; TextElementFont(p.Child); p.IsOpen = true; return p;
        }
        private static void TextElementFont(UIElement e) { System.Windows.Documents.TextElement.SetFontFamily(e, Font); System.Windows.Documents.TextElement.SetFontSize(e, 12.5); }
        public static TextBlock Label(string s, double size = 12.5, Brush b = null, bool bold = false) => new() { Text = s, FontSize = size, Foreground = b ?? Ink, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };

        // ---- 色 ----
        private static readonly string[] Std = { "C00000", "FF0000", "FFC000", "FFFF00", "92D050", "00B050", "00B0F0", "0070C0", "002060", "7030A0" };
        public static readonly string[] ThemeKeys = { "lt1", "dk1", "lt2", "dk2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6" };
        /// <summary>AI の色の指定（"FF0000"・"#FF0000"・"accent1"・"accent1:-25"・"none"）を読む。読めなければ例外。</summary>
        internal static string AiColor(object v, string none)
        {
            string s = Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() ?? ""; if (s is "" or "none" or "なし" || s == none) return null; s = s.TrimStart('#');
            if (System.Text.RegularExpressions.Regex.IsMatch(s, "^[0-9A-Fa-f]{6}$")) return s.ToUpperInvariant(); if (System.Text.RegularExpressions.Regex.IsMatch(s, @"^(lt1|dk1|lt2|dk2|accent[1-6]|hlink|folHlink|tx1|bg1|tx2|bg2)(:-?\d+)?$")) return s;
            throw new AiError("invalid_args", L.F("cannot_read_the_color_specify_a", s));
        }
        public static void Colors(FrameworkElement at, Core.Theme th, string none, Action<string> pick)
        {
            if (Ai.Active) { var fd = Ai.Field("color", "color", true, null, (none != null ? new[] { "none" } : new string[0]).Concat(ThemeKeys).Concat(Std)); if (Ai.Probe) throw new AiProbe(new() { fd }); if (!Ai.Has("color")) throw Ai.Missing(fd); pick(AiColor(Ai.Get("color"), none)); return; }
            var sp = new StackPanel { Width = 222 }; Popup p = null; UIElement sw(string v, string tip) { var b = new Border { Width = 18, Height = 18, Margin = new Thickness(2, 1, 2, 1), Background = Paint.Brush(th.Hex(v) ?? "000000"), BorderBrush = Paint.Brush("D0D0D0"), BorderThickness = new Thickness(1), ToolTip = tip, Cursor = Cursors.Hand }; b.MouseLeftButtonUp += (_, _) => { p.IsOpen = false; pick(v); }; return b; }
            void act(string t, Action a) { var b = new Tile { Text = t, Height = 26, Left = true }; b.Click += (_, _) => { p.IsOpen = false; a(); }; sp.Children.Add(b); }
            if (none != null) act(none, () => pick(null)); sp.Children.Add(Label(L.T("theme_colors"), 11.5, Sub)); var w = new WrapPanel(); var keys = new[] { "lt1", "dk1", "lt2", "dk2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6" }; foreach (var sh in new[] { 0, 80, 60, 40, -25, -50 }) foreach (var k in keys) { int s = sh; if (k is "lt1" or "lt2") s = sh switch { 80 => -5, 60 => -15, 40 => -25, -25 => -35, -50 => -50, _ => 0 }; else if (k is "dk1") s = sh switch { 80 => 50, 60 => 35, 40 => 25, -25 => 15, -50 => 5, _ => 0 }; w.Children.Add(sw(s == 0 ? k : k + ":" + s, k)); }
            sp.Children.Add(w);
            sp.Children.Add(Label(L.T("standard_colors"), 11.5, Sub)); w = new WrapPanel(); foreach (var c in Std) w.Children.Add(sw(c, "#" + c)); sp.Children.Add(w); act(L.T("more_colors"), () => { var f = new Form(L.T("color_settings")); var t = f.Text(L.T("rgb_6_digit_hex"), "2B6CB0"); var pv = f.Text(L.T("or_r_g_b"), ""); if (!f.Ok()) return; string s = t.Text.Trim().TrimStart('#').ToUpperInvariant(); var m = System.Text.RegularExpressions.Regex.Match(pv.Text, @"^\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d+)\s*$"); if (m.Success) s = string.Concat(Enumerable.Range(1, 3).Select(i => Math.Min(255, int.Parse(m.Groups[i].Value)).ToString("X2"))); if (System.Text.RegularExpressions.Regex.IsMatch(s, "^[0-9A-F]{6}$")) pick(s); else Msg(L.T("specify_the_color_as_a_6")); }); p = Panel(at, sp);
        }
        /// <summary>試験用: 部品の木にある文言（Text・Content・Header・ToolTip・一覧の項目）を集める。</summary>
        internal static IEnumerable<string> TextsOf(DependencyObject root)
        {
            if (root == null) yield break; var st = new Stack<object>(); st.Push(root); var seen = new HashSet<object>();
            while (st.Count > 0)
            {
                var o = st.Pop(); if (o == null || !seen.Add(o)) continue; if (o is string s0) { yield return s0; continue; }
                foreach (var pn in new[] { "Text", "Content", "Header", "ToolTip", "Title", "InputGestureText" }) { var pi = o.GetType().GetProperty(pn); if (pi == null || pi.GetIndexParameters().Length > 0) continue; object v; try { v = pi.GetValue(o); } catch (System.Reflection.TargetInvocationException) { continue; } if (v is string s) yield return s; else if (v is DependencyObject dv) st.Push(dv); }
                if (o is ItemsControl ic) foreach (var it in ic.Items) st.Push(it);
                if (o is DependencyObject d) { foreach (var c in LogicalTreeHelper.GetChildren(d)) st.Push(c); if (d is Visual) for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) st.Push(VisualTreeHelper.GetChild(d, i)); }
            }
        }
        public static Window Owner => Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current?.Windows.OfType<MainWindow>().FirstOrDefault(w => w.IsVisible);
        /// <summary>自動試験のとき、メッセージ ボックスの代わりに呼ぶ。</summary>
        internal static Func<string, bool> Hook;
        /// <summary>知らせるだけのメッセージ。AI からの実行では画面に出さず、返事の messages に入れる。</summary>
        public static void Msg(string s, string title = null) { title ??= L.T("karu_bun"); if (Ai.Active) { Ai.Messages.Add(s); return; } if (Hook != null) Hook(s); else if (Owner is { } o) MessageBox.Show(o, s, title, MessageBoxButton.OK, MessageBoxImage.Information); else MessageBox.Show(s, title); }
        /// <summary>はい/いいえの確認。AI からの実行では args.confirm で答える（無ければ missing_args）。</summary>
        public static bool Ask(string s, string title = null)
        {
            title ??= L.T("karu_bun");
            if (Ai.Active) { var f = Ai.Field("confirm", "bool", true); f["question"] = s; if (Ai.Probe) throw new AiProbe(new() { f }); return Ai.Bool("confirm") ?? throw Ai.Missing(f); }
            return Hook != null ? Hook(s) : MessageBox.Show(Owner, s, title, MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK;
        }
        /// <summary>保存する/しない/やめる。AI からの実行では args.save か args.discard で答える。</summary>
        public static MessageBoxResult AskSave(Window owner, string s)
        {
            if (Ai.Active) { if (Ai.Bool("save") == true) return MessageBoxResult.Yes; if (Ai.Bool("discard") == true) return MessageBoxResult.No; throw new AiError("dirty", L.T("there_are_unsaved_changes_add_discard"), new[] { Ai.Field("discard", "bool", false), Ai.Field("save", "bool", false) }); }
            return MessageBox.Show(owner, s, L.T("karu_bun"), MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        }

        // ---- ファイルの選択（AI からの実行では args.path） ----
        public static string[] OpenFiles(string filter, bool multi = false, string title = null)
        {
            if (Ai.Active) { var f = Ai.Field("path", multi ? "path[]" : "path", true); if (Ai.Probe) throw new AiProbe(new() { f }); var v = Ai.Get("path") ?? throw Ai.Missing(f); return v is string one ? new[] { one } : v is System.Collections.IEnumerable e ? e.Cast<object>().Select(x => Convert.ToString(x)).ToArray() : new[] { Convert.ToString(v) }; }
            var d = new Microsoft.Win32.OpenFileDialog { Filter = filter, Multiselect = multi }; if (title != null) d.Title = title; return d.ShowDialog(Owner) == true ? d.FileNames : null;
        }
        public static string OpenFile(string filter, string title = null) => OpenFiles(filter, false, title)?.FirstOrDefault();
        public static string SaveFile(string filter, string name = null, string dir = null, string title = null)
        {
            if (Ai.Active)
            {
                var f = Ai.Field("path", "path", true); var o = Ai.Field("overwrite", "bool", false); if (Ai.Probe) throw new AiProbe(new() { f, o }); string p = Ai.Str("path") ?? throw Ai.Missing(f); p = System.IO.Path.GetFullPath(p);
                if (System.IO.File.Exists(p) && Ai.Bool("overwrite") != true) throw new AiError("exists", L.T("a_file_with_the_same_name") + p); return p;
            }
            var d = new Microsoft.Win32.SaveFileDialog { Filter = filter, FileName = name ?? "" }; if (dir != null) d.InitialDirectory = dir; if (title != null) d.Title = title; return d.ShowDialog(Owner) == true ? d.FileName : null;
        }
    }

    /// <summary>テンプレートを使わず直接描く軽いボタン。リボン・ペイン・メニューで共用する。</summary>
    public sealed class Tile : FrameworkElement
    {
        private static readonly Dictionary<string, Geometry> Geo = new(); private static readonly Typeface Tf = new(Ui.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), Bf = new(Ui.Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), Sf = new(Ui.Sym, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        public string Icon, Text, Hint; public bool Big, Arrow, Left, Bold, Tab, Hot, Dark; private bool _on, _over, _down; public Brush Bar; public event EventHandler Click, DropClick; public string Id;
        public bool On { get => _on; set { if (_on != value) { _on = value; InvalidateVisual(); } } }
        public Tile() { Height = 28; Cursor = Cursors.Arrow; SnapsToDevicePixels = true; System.Windows.Controls.ToolTipService.SetShowOnDisabled(this, true); IsEnabledChanged += (_, _) => InvalidateVisual(); }
        public void Set(string icon, string text) { Icon = icon; Text = text; InvalidateMeasure(); InvalidateVisual(); }
        private FormattedText T(string s, double z, Brush b) => new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Bold ? Bf : Tf, z, b, 1.25);
        protected override Size MeasureOverride(Size a) { double w = 0; if (Big) { w = Math.Max(44, Text == null ? 0 : T(Text, 11, Ui.Ink).Width + 12); return new Size(w, double.IsNaN(Height) ? 58 : Height); } if (Icon != null) w += 26; if (Text != null) w += T(Text, 12.5, Ui.Ink).Width + (Icon != null ? 6 : Tab ? 20 : 14); if (Arrow) w += 12; if (Hint is { Length: > 0 }) w += T(Hint, 11, Ui.Sub).Width + 16; return new Size(Math.Min(a.Width, w), double.IsNaN(Height) ? 28 : Height); }
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight; dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h)); var bg = !IsEnabled ? null : Dark ? (_down || _on ? Ui.NightHover : _over ? Ui.NightHover : null) : _down ? Ui.Press : _over ? (_on ? Ui.Press : Ui.HoverB) : _on && !Tab ? Ui.On : null; double rr = Big ? 10 : 7; if (bg != null) dc.DrawRoundedRectangle(bg, null, new Rect(2, 2, Math.Max(0, w - 4), Math.Max(0, h - 4)), rr, rr); var ink = !IsEnabled ? Ui.Dis : Dark ? (_on ? Paint.Brush("AEB5F0") : Brushes.White) : _on ? Ui.Accent : Ui.Ink;
            if (Hot) dc.DrawEllipse(Ui.Accent, null, new Point(w - 14, 12), 3, 3);
            if (Big) { DrawIcon(dc, Icon, w / 2, h / 2 - 7, 20, ink); if (Text != null) { var t = T(Text, 11, _on ? Ui.Accent : Ui.Sub); dc.DrawText(t, new Point((w - t.Width) / 2, h / 2 + 6)); } if (Arrow) Chev(dc, w / 2, h - 6, ink); return; }
            double x = 0; if (Icon != null) { DrawIcon(dc, Icon, Text == null && !Arrow ? w / 2 : 13, h / 2, 16, ink); x = 26; }
            if (Bar != null) dc.DrawRectangle(Bar, null, new Rect(5, h - 6, 16, 3)); if (Text != null) { var t = T(Text, 12.5, ink); t.MaxTextWidth = Math.Max(1, w - x - (Icon != null ? 2 : 6)); t.MaxLineCount = 1; t.Trimming = TextTrimming.CharacterEllipsis; dc.DrawText(t, new Point(Icon != null ? x : Left ? 8 : (w - (Arrow ? 12 : 0) - t.Width) / 2, (h - t.Height) / 2)); }
            if (Hint is { Length: > 0 }) { var k = T(Hint, 11, Ui.Sub); dc.DrawText(k, new Point(w - k.Width - (Arrow ? 20 : 10), (h - k.Height) / 2)); }
            if (Arrow) Chev(dc, w - 8, h / 2 + 1, ink); if (Tab && _on) dc.DrawRoundedRectangle(Ui.Accent, null, new Rect(10, h - 3, Math.Max(0, w - 20), 2.5), 1, 1);
        }
        private static void Chev(DrawingContext dc, double x, double y, Brush b) { var p = new Pen(b, 1); dc.DrawLine(p, new Point(x - 3, y - 1.5), new Point(x, y + 1.5)); dc.DrawLine(p, new Point(x, y + 1.5), new Point(x + 3, y - 1.5)); }
        public static void DrawIcon(DrawingContext dc, string ic, double cx, double cy, double size, Brush b)
        {
            if (string.IsNullOrEmpty(ic)) return; if (Icons.Map.TryGetValue(ic, out var d)) { if (!Geo.TryGetValue(ic, out var g)) { g = Geometry.Parse(d); g.Freeze(); Geo[ic] = g; } double k = size / 16; dc.PushTransform(new MatrixTransform(k, 0, 0, k, cx - size / 2, cy - size / 2)); dc.DrawGeometry(null, new Pen(b, 1.15) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, g); dc.Pop(); return; }
            bool sym = ic[0] >= 0xE000 && ic[0] < 0xF900; var t = new FormattedText(ic, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, sym ? Sf : Tf, sym ? size : size * (ic.Length > 2 ? 0.7 : ic.Length == 2 ? 0.8 : 0.95), b, 1.25); dc.DrawText(t, new Point(cx - t.Width / 2, cy - t.Height / 2));
        }
        protected override void OnMouseEnter(MouseEventArgs e) { _over = true; InvalidateVisual(); }
        protected override void OnMouseLeave(MouseEventArgs e) { _over = _down = false; InvalidateVisual(); }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { _down = true; InvalidateVisual(); e.Handled = true; }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (!_down) return; _down = false; InvalidateVisual(); e.Handled = true; var p = e.GetPosition(this); Fire(Arrow && DropClick != null && (Big ? p.Y > 44 : p.X > ActualWidth - 15)); }
        public void Fire(bool drop = false) { if (!IsEnabled) return; if (drop && DropClick != null) DropClick(this, EventArgs.Empty); else Click?.Invoke(this, EventArgs.Empty); }
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
        private sealed class Peer : FrameworkElementAutomationPeer, IInvokeProvider { private readonly Tile _t; public Peer(Tile t) : base(t) { _t = t; } protected override AutomationControlType GetAutomationControlTypeCore() => _t.Tab ? AutomationControlType.TabItem : AutomationControlType.Button; protected override string GetNameCore() => _t.Text ?? (_t.ToolTip as string)?.Split('\n')[0] ?? _t.Id ?? ""; protected override string GetAutomationIdCore() => _t.Id ?? ""; public override object GetPattern(PatternInterface p) => p == PatternInterface.Invoke ? this : base.GetPattern(p); public void Invoke() => _t.Dispatcher.BeginInvoke(new Action(() => _t.Fire())); protected override bool IsControlElementCore() => true; protected override bool IsContentElementCore() => true; }
    }

    /// <summary>16×16 の線画アイコン。フォントに頼らず線の太さをそろえる。</summary>
    internal static class Icons
    {
        public static readonly Dictionary<string, string> Map = new()
        {
            ["new"] = "M3.5,1.5H9.5L12.5,4.5V14.5H3.5Z M9.5,1.5V4.5H12.5",
            ["open"] = "M1.5,13V3H6L7.5,5H14.5V13Z",
            ["save"] = "M2.5,2.5H11.5L13.5,4.5V13.5H2.5Z M5,2.5V6H10.5V2.5 M4.5,13.5V9H11.5V13.5",
            ["print"] = "M4,6V2H12V6 M4,11.5H1.5V6H14.5V11.5H12 M4,9.5H12V14H4Z",
            ["undo"] = "M5.5,2.5L2.5,5.5L5.5,8.5 M2.5,5.5H9.5C15,5.5 15,13 9.5,13H6",
            ["redo"] = "M10.5,2.5L13.5,5.5L10.5,8.5 M13.5,5.5H6.5C1,5.5 1,13 6.5,13H10",
            ["cut"] = "M4,1.5L10.5,11 M12,1.5L5.5,11 M5.8,12.4A1.9,1.9 0 1 1 2,12.4A1.9,1.9 0 1 1 5.8,12.4 M14,12.4A1.9,1.9 0 1 1 10.2,12.4A1.9,1.9 0 1 1 14,12.4",
            ["copy"] = "M5.5,4.5H13.5V14.5H5.5Z M3,11.5H2.5V1.5H10.5V2.5",
            ["paste"] = "M5,3H2.5V14.5H7 M11,3H13.5V6 M5,1.5H11V4.5H5Z M7.5,7.5H14.5V14.5H7.5Z",
            ["painter"] = "M2.5,2.5H11.5V6H2.5Z M11.5,4H14V8.5H7.5V11 M6,11H9V14.5H6Z",
            ["left"] = "M2,3H14 M2,6.3H10 M2,9.6H14 M2,13H10",
            ["center"] = "M2,3H14 M4,6.3H12 M2,9.6H14 M4,13H12",
            ["right"] = "M2,3H14 M6,6.3H14 M2,9.6H14 M6,13H14",
            ["both"] = "M2,3H14 M2,6.3H14 M2,9.6H14 M2,13H14",
            ["distribute"] = "M2,3H14 M2,13H14 M1.5,5.5V10.5 M14.5,5.5V10.5 M4,8H12 M5.5,6.5L4,8L5.5,9.5 M10.5,6.5L12,8L10.5,9.5",
            ["bullets"] = "M6,3.5H14 M6,8H14 M6,12.5H14 M2.4,3.5H3 M2.4,8H3 M2.4,12.5H3",
            ["numbers"] = "M6.5,3.5H14 M6.5,8H14 M6.5,12.5H14 M2,2.2L3,1.7V5 M1.8,7H3.6L1.8,9.4H3.8 M1.8,11H3.7L2.8,12.3L3.7,13.6L1.8,14.2",
            ["outline"] = "M2,3.5H4 M6,3.5H14 M4.5,8H6.5 M8.5,8H14 M7,12.5H9 M11,12.5H14",
            ["indent"] = "M2,3H14 M7,6.3H14 M7,9.6H14 M2,13H14 M2,6L4.5,8L2,10",
            ["outdent"] = "M2,3H14 M7,6.3H14 M7,9.6H14 M2,13H14 M4.5,6L2,8L4.5,10",
            ["spacing"] = "M7,3H14 M7,8H14 M7,13H14 M3.2,2V14 M1.5,4L3.2,2L4.9,4 M1.5,12L3.2,14L4.9,12",
            ["shade"] = "M3,8L8,3L13,8L8,13Z M3,8H13 M8,3L6,1 M14.5,10.5V13",
            ["border"] = "M2.5,2.5H13.5V13.5H2.5Z M8,2.5V13.5 M2.5,8H13.5",
            ["sort"] = "M4,2V14 M1.5,11.5L4,14L6.5,11.5 M9,2.5H14 M9,6.3H13 M9,10H12 M9,13.5H11",
            ["marks"] = "M7,14V2H13 M10.5,2V14 M7,8C2,8 2,2 7,2",
            ["case"] = "M1.5,13L5,3.5L8.5,13 M2.7,10H7.3 M14,7.5V13 M14,10.2A2.2,2.6 0 1 1 9.6,10.2A2.2,2.6 0 1 1 14,10.2",
            ["table"] = "M1.5,2.5H14.5V13.5H1.5Z M1.5,6H14.5 M1.5,9.8H14.5 M5.8,2.5V13.5 M10.2,2.5V13.5",
            ["image"] = "M1.5,2.5H14.5V13.5H1.5Z M1.5,11.5L5.5,7L9,10.8L11,9L14.5,12 M12,5.5A1,1 0 1 1 10,5.5A1,1 0 1 1 12,5.5",
            ["shapes"] = "M1.5,1.5H9V9H1.5Z M14.5,10A4.5,4.5 0 1 1 5.5,10A4.5,4.5 0 1 1 14.5,10",
            ["chart"] = "M1.5,1.5V14.5H14.5 M4,12V8H6V12Z M8,12V4H10V12Z M12,12V6.5H14V12Z",
            ["smart"] = "M5,1.5H11V5H5Z M1.5,10.5H6V14.5H1.5Z M10,10.5H14.5V14.5H10Z M8,5V8 M3.8,10.5V8H12.2V10.5",
            ["link"] = "M7,9L9,7 M6.5,5L8.5,3A3,3 0 0 1 13,7.5L11,9.5 M9.5,11L7.5,13A3,3 0 0 1 3,8.5L5,6.5",
            ["mark"] = "M4,1.5H12V14.5L8,11L4,14.5Z",
            ["comment"] = "M1.5,2.5H14.5V11H8L4.5,14V11H1.5Z",
            ["header"] = "M2.5,1.5H13.5V14.5H2.5Z M2.5,5H13.5 M4.5,3.3H9",
            ["footer"] = "M2.5,1.5H13.5V14.5H2.5Z M2.5,11H13.5 M4.5,12.8H9",
            ["pageno"] = "M2.5,1.5H13.5V14.5H2.5Z M6.5,5L6,11 M9.7,5L9.2,11 M5.2,6.8H10.7 M4.9,9.2H10.4",
            ["textbox"] = "M1.5,3H14.5V13H1.5Z M5.5,6H10.5 M8,6V10.5",
            ["wordart"] = "M2,13.5L7,2.5H9L14,13.5H11L10,11H6L5,13.5Z M7,8.5H9L8,6Z",
            ["dropcap"] = "M1.5,8.5L4.2,1.8L7,8.5 M2.4,6.3H6 M9,3H14.5 M9,6.5H14.5 M1.5,11H14.5 M1.5,14H14.5",
            ["date"] = "M2,3H14V14H2Z M2,6.5H14 M5,1.5V4.5 M11,1.5V4.5",
            ["object"] = "M2.5,5L8,2L13.5,5V11L8,14L2.5,11Z M2.5,5L8,8L13.5,5 M8,8V14",
            ["math"] = "M2,3H8 M5,3V9 M10,3.5L14,8 M14,3.5L10,8 M2,12H14",
            ["symbol"] = "M3,13.5H6.3V11.5C1.5,9 2,2.5 8,2.5S14.5,9 9.7,11.5V13.5H13",
            ["break"] = "M3.5,6V1.5H12.5V6 M3.5,10V14.5H12.5V10 M1.5,8H3.5 M6,8H10 M12.5,8H14.5",
            ["cover"] = "M3,1.5H13V14.5H3Z M5,4H11V8H5Z M5,11H9",
            ["blank"] = "M3.5,1.5H12.5V14.5H3.5Z",
            ["camera"] = "M1.5,4.5H5L6,2.5H10L11,4.5H14.5V13H1.5Z M10.7,8.5A2.7,2.7 0 1 1 5.3,8.5A2.7,2.7 0 1 1 10.7,8.5",
            ["parts"] = "M2,2H7V7H2Z M9,2H14V7H9Z M2,9H7V14H2Z M9,11.5H14 M11.5,9V14",
            ["sign"] = "M1.5,12.5H14.5 M2.5,10C5,2 7,2 6,9C7,6 9,6 9,9C10,8 11,8 13.5,9",
            ["form"] = "M2,2H8V8H2Z M3.3,5L4.6,6.5L7,3.5 M10,5H14.5 M2,11H14.5V14H2Z",
            ["pen"] = "M2,14L3,10.5L11,2.5L13.5,5L5.5,13Z M9.5,4L12,6.5",
            ["marker"] = "M3,14.5H8 M4.5,11L10.5,2.5L14,5L8,13H5.5Z",
            ["eraser"] = "M6,13.5L1.8,9.3L8.5,2.5L13.7,7.7L8,13.5Z M5,6L10.3,11.3 M6,13.5H14",
            ["lasso"] = "M2,2H5 M7,2H10 M12,2H14V4 M14,6V9 M14,11V14H12 M10,14H7 M5,14H2V12 M2,10V7 M2,5V2",
            ["theme"] = "M8,1.5A6.5,6.5 0 1 0 8,14.5C9.5,14.5 9.5,13 9,12.2C8.3,11 9.2,10 10.5,10H12.5C14,10 14.5,9 14.5,7.5A6.5,6.5 0 0 0 8,1.5 M5,7H5.1 M8,4.5H8.1 M11,6.5H11.1",
            ["water"] = "M3,1.5H13V14.5H3Z M5,11L11,5 M5,8L8,5 M8,11L11,8",
            ["fill"] = "M3,1.5H13V14.5H3Z M3,10L8.5,14.5 M3,6L13,14 M3,2L13,10 M8,1.5L13,6",
            ["pgborder"] = "M1.5,1.5H14.5V14.5H1.5Z M4,4H12V12H4Z",
            ["dir"] = "M4,2V13 M2,11L4,13L6,11 M9,3H14 M9,6.5H14 M9,10H14",
            ["margin"] = "M2.5,1.5H13.5V14.5H2.5Z M5,1.5V14.5 M11,1.5V14.5 M2.5,4H13.5 M2.5,12H13.5",
            ["orient"] = "M1.5,1.5H8V10H1.5Z M6,12V14.5H14.5V8H10",
            ["size"] = "M4.5,1.5H14.5V11.5H4.5Z M1.5,1.5V11.5 M4.5,14.5H14.5",
            ["cols"] = "M2,2.5H7 M2,5.5H7 M2,8.5H7 M2,11.5H7 M9,2.5H14 M9,5.5H14 M9,8.5H14 M9,11.5H14",
            ["lineno"] = "M2,2L3,1.6V5 M2,7H3.6L2,9.4H3.8 M2,12H3.7L2,14.2H3.8 M6.5,3.3H14 M6.5,8.2H14 M6.5,13.2H14",
            ["hyphen"] = "M2,4H9 M12,4H14 M2,8H14 M2,12H8",
            ["genko"] = "M2.5,1.5H13.5V14.5H2.5Z M6.2,1.5V14.5 M9.8,1.5V14.5 M2.5,4.7H13.5 M2.5,8H13.5 M2.5,11.3H13.5",
            ["wrap"] = "M1.5,2H14.5 M1.5,14H14.5 M1.5,6H4 M1.5,10H4 M12,6H14.5 M12,10H14.5 M5.5,5H10.5V11H5.5Z",
            ["front"] = "M5.5,5.5H13.5V13.5H5.5Z M2.5,9V2.5H9",
            ["back"] = "M2.5,2.5H10.5V10.5H2.5Z M7,13.5H13.5V7",
            ["align"] = "M2,1.5V14.5 M4,3.5H12V6.5H4Z M4,9.5H9V12.5H4Z",
            ["rotate"] = "M13.5,8A5.5,5.5 0 1 1 11,3.4 M11,1V3.6H8.4",
            ["crop"] = "M4,1.5V12H14.5 M1.5,4H12V14.5",
            ["toc"] = "M2,3H10 M13,3H14 M4,6.5H10 M13,6.5H14 M4,10H10 M13,10H14 M2,13.5H10 M13,13.5H14",
            ["foot"] = "M2,3L4,13 M6,3L4,13 M2.6,9.5H5.4 M10,3L12,2V7",
            ["cite"] = "M2,9C2,5 4,3 6,3 M2,9H6V13H2Z M9,9C9,5 11,3 13,3 M9,9H13V13H9Z",
            ["caption"] = "M2.5,1.5H13.5V9H2.5Z M2,12H8 M10,12H14",
            ["xref"] = "M2.5,1.5H9V14.5H2.5Z M11,5L14,8L11,11 M6,8H14",
            ["index"] = "M2,3H8 M2,6.5H8 M2,10H8 M2,13.5H8 M11,2V14 M14,2V14",
            ["refresh"] = "M13.5,5.5A6,6 0 0 0 3,5 M3,1.5V5H6.5 M2.5,10.5A6,6 0 0 0 13,11 M13,14.5V11H9.5",
            ["envelope"] = "M1.5,3.5H14.5V12.5H1.5Z M1.5,3.5L8,9L14.5,3.5",
            ["labels"] = "M1.5,1.5H7V5H1.5Z M9,1.5H14.5V5H9Z M1.5,6.5H7V10H1.5Z M9,6.5H14.5V10H9Z M1.5,11.5H7V14.5H1.5Z M9,11.5H14.5V14.5H9Z",
            ["people"] = "M8,6A2.5,2.5 0 1 1 3,6A2.5,2.5 0 1 1 8,6 M1.5,14C1.5,10 9.5,10 9.5,14 M10,3.5A2.3,2.3 0 1 1 10,8 M11.5,10C13.5,10.3 14.5,12 14.5,14",
            ["merge"] = "M1.5,2H7V6H1.5Z M1.5,10H7V14H1.5Z M9,8H14 M12,6L14,8L12,10",
            ["preview"] = "M1.5,8C4,3 12,3 14.5,8C12,13 4,13 1.5,8 M10,8A2,2 0 1 1 6,8A2,2 0 1 1 10,8",
            ["spell"] = "M1.5,9L4.2,2L7,9 M2.5,6.8H6 M6.5,12L9,14.5L14.5,8",
            ["book"] = "M8,3.5C6,2 3.5,2 1.5,2.5V13C3.5,12.5 6,12.5 8,14C10,12.5 12.5,12.5 14.5,13V2.5C12.5,2 10,2 8,3.5V14",
            ["count"] = "M2,4L3.5,3V13 M6.5,4C7,2.5 10,2.5 9.5,5.5L6.5,13H10 M12,3H14.5L12.8,7C15,7 15,13 12,12.5",
            ["speak"] = "M2,6V10H4.5L8,13V3L4.5,6Z M10.5,6A3,3 0 0 1 10.5,10 M12.5,4A6,6 0 0 1 12.5,12",
            ["access"] = "M9.5,2.8A1.5,1.5 0 1 1 6.5,2.8A1.5,1.5 0 1 1 9.5,2.8 M2,6L6,7V10L4.5,14.5 M14,6L10,7V10L11.5,14.5 M6,7H10 M6,10H10",
            ["lang"] = "M14.5,8A6.5,6.5 0 1 1 1.5,8A6.5,6.5 0 1 1 14.5,8 M1.5,8H14.5 M8,1.5C4,5 4,11 8,14.5C12,11 12,5 8,1.5",
            ["track"] = "M3,1.5H13V14.5H3Z M5,5H11 M5,8H8 M8,12L12,7.5L13.5,9L9.5,13H8Z",
            ["accept"] = "M2.5,8.5L6,12L13.5,4",
            ["reject"] = "M3,3L13,13 M13,3L3,13",
            ["prev"] = "M10,3L5,8L10,13",
            ["next"] = "M6,3L11,8L6,13",
            ["compare"] = "M1.5,2.5H7V13.5H1.5Z M9,2.5H14.5V13.5H9Z M3,5H5.5 M3,8H5.5 M10.5,5H13 M10.5,10H13",
            ["lock"] = "M3,7H13V14.5H3Z M5,7V5A3,3 0 0 1 11,5V7",
            ["translate"] = "M1.5,3.5H8 M4.7,1.5V3.5 M7,3.5C6,7 3,9 1.5,9.5 M2.5,5.5C4,8 6,9 7,9.5 M7.5,14.5L11,6.5L14.5,14.5 M8.8,12H13.2",
            ["print_view"] = "M3,1.5H13V14.5H3Z M5,4.5H11 M5,7H11 M5,9.5H11",
            ["web"] = "M1.5,2.5H14.5V13.5H1.5Z M1.5,5.5H14.5 M3.5,8H12.5 M3.5,10.5H10",
            ["draft"] = "M2,4H14 M2,7H14 M2,10H14 M2,13H9",
            ["read"] = "M1.5,3H7.5V13H1.5Z M8.5,3H14.5V13H8.5Z M3,5.5H6 M3,8H6 M10,5.5H13 M10,8H13",
            ["ruler"] = "M1.5,5.5H14.5V10.5H1.5Z M4,5.5V8 M6.5,5.5V7.2 M9,5.5V8 M11.5,5.5V7.2",
            ["gridv"] = "M1.5,1.5H14.5V14.5H1.5Z M1.5,5H14.5 M1.5,8H14.5 M1.5,11H14.5",
            ["nav"] = "M1.5,2.5H14.5V13.5H1.5Z M6,2.5V13.5 M3,5.5H4.5 M3,8H4.5",
            ["zoom"] = "M10.5,6.5A4.5,4.5 0 1 1 1.5,6.5A4.5,4.5 0 1 1 10.5,6.5 M9.8,9.8L14.5,14.5",
            ["one"] = "M4,1.5H12V14.5H4Z",
            ["multi"] = "M1.5,3H7V13H1.5Z M9,3H14.5V13H9Z",
            ["width"] = "M1.5,3V13 M14.5,3V13 M3.5,8H12.5 M5.5,6L3.5,8L5.5,10 M10.5,6L12.5,8L10.5,10",
            ["win"] = "M1.5,2.5H11V10H1.5Z M4.5,12.5H14.5V5",
            ["split"] = "M1.5,2.5H14.5V13.5H1.5Z M1.5,8H14.5",
            ["macro"] = "M4,2L13,8L4,14Z",
            ["search"] = "M10.5,6.5A4.5,4.5 0 1 1 1.5,6.5A4.5,4.5 0 1 1 10.5,6.5 M9.8,9.8L14.5,14.5",
            ["replace"] = "M2,5H12 M9.5,2.5L12,5L9.5,7.5 M14,11H4 M6.5,8.5L4,11L6.5,13.5",
            ["select"] = "M4,2V13L7,10L9,14.5L11,13.5L9,9.5H13Z",
            ["close"] = "M3.5,3.5L12.5,12.5 M12.5,3.5L3.5,12.5",
            ["down"] = "M3,6L8,11L13,6",
            ["up"] = "M3,10L8,5L13,10",
            ["plus"] = "M8,2.5V13.5 M2.5,8H13.5",
            ["minus"] = "M2.5,8H13.5",
            ["trash"] = "M2.5,4H13.5 M6,4V2H10V4 M4,4L4.7,14.5H11.3L12,4 M6.7,6.5V12 M9.3,6.5V12",
            ["gear"] = "M10.2,8A2.2,2.2 0 1 1 5.8,8A2.2,2.2 0 1 1 10.2,8 M8,1.5V3.5 M8,12.5V14.5 M1.5,8H3.5 M12.5,8H14.5 M3.4,3.4L4.8,4.8 M11.2,11.2L12.6,12.6 M3.4,12.6L4.8,11.2 M11.2,4.8L12.6,3.4",
            ["info"] = "M14.5,8A6.5,6.5 0 1 1 1.5,8A6.5,6.5 0 1 1 14.5,8 M8,7V11.5 M8,4.6V4.8",
            ["rowup"] = "M1.5,7.5H14.5V14.5H1.5Z M6,7.5V14.5 M10.5,7.5V14.5 M8,5.5V1.5 M6,3.5L8,1.5L10,3.5",
            ["rowdn"] = "M1.5,1.5H14.5V8.5H1.5Z M6,1.5V8.5 M10.5,1.5V8.5 M8,10.5V14.5 M6,12.5L8,14.5L10,12.5",
            ["colleft"] = "M7.5,1.5H14.5V14.5H7.5Z M7.5,6H14.5 M7.5,10.5H14.5 M5.5,8H1.5 M3.5,6L1.5,8L3.5,10",
            ["colright"] = "M1.5,1.5H8.5V14.5H1.5Z M1.5,6H8.5 M1.5,10.5H8.5 M10.5,8H14.5 M12.5,6L14.5,8L12.5,10",
            ["tdel"] = "M1.5,2.5H14.5V13.5H1.5Z M5.5,5.5L10.5,10.5 M10.5,5.5L5.5,10.5",
            ["cmerge"] = "M1.5,3H14.5V13H1.5Z M4,8H7 M12,8H9 M5.5,6.5L7,8L5.5,9.5 M10.5,6.5L9,8L10.5,9.5",
            ["csplit"] = "M1.5,3H14.5V13H1.5Z M8,3V13 M1.5,8H14.5",
            ["fx"] = "M9,2C6,1.5 6,4 5.8,6L5,13C4.7,15 3,14.5 2,14 M3.5,7H8 M9.5,8L14,13.5 M14,8L9.5,13.5",
            ["auto"] = "M1.5,2V14 M14.5,2V14 M4,8H12 M5.5,6L3.5,8L5.5,10 M10.5,6L12.5,8L10.5,10 M4,3H12 M4,13H12",
            ["furi"] = "M4,3H6 M8,3H10 M11.5,3H12 M3,7H13 M8,5V7 M4.5,9C6,13 10,13.5 13,14.5 M11.5,9C10,13 6,13.5 3,14.5",
            ["enclose"] = "M14.5,8A6.5,6.5 0 1 1 1.5,8A6.5,6.5 0 1 1 14.5,8 M5,11L8,4.5L11,11 M6,9H10",
            ["clear"] = "M3,2.5H12 M7.5,2.5L6,9 M9,14L14,9 M9,9L14,14",
            ["files"] = "M3,1.5H9L12,4.5V12H3Z M5,14.5H14.5V6",
            ["pdf"] = "M3.5,1.5H9.5L12.5,4.5V14.5H3.5Z M5.5,12C8,10 8.5,6 7.5,5.5C6.5,6 8,10 11,10.5C9,10 7,10.5 5.5,12",
            ["user"] = "M11,5A3,3 0 1 1 5,5A3,3 0 1 1 11,5 M2.5,14.5C2.5,9 13.5,9 13.5,14.5",
        };
    }

    /// <summary>
    /// ダイアログを数行で組み立てるための入れ物。すべてのダイアログの共通の基礎。
    /// AI からの実行（Ai.Active）では窓を出さず、項目の名前（ラベル）で args から値を入れる。項目の名前がそのまま args の名前になる。
    /// </summary>
    public sealed class Form
    {
        public readonly Window W; private StackPanel _p; private readonly StackPanel _root = new(); private TabControl _tabs; private readonly StackPanel _btn = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) }; private double _lw = 130; private Func<string> _check;
        private sealed class Fld { public string Name, Type; public bool Required; public object Def; public string[] Choices; public Func<object> Get; }
        private readonly List<Fld> _fields = new(); private readonly List<(string T, Action A)> _btns = new(); private readonly List<TextBlock> _notes = new(); private readonly string _title;
        public Form(string title, double width = 400) { _title = title; W = new Window { Title = title, Width = width, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Background = Brushes.White, FontFamily = Ui.Font, FontSize = 12.5, Foreground = Ui.Ink, UseLayoutRounding = true, Owner = Ai.Active ? null : Ui.Owner, WindowStartupLocation = WindowStartupLocation.CenterOwner, MaxHeight = SystemParameters.WorkArea.Height - 20 }; if (Ai.Active) Ai.Made.Add(W); _p = new StackPanel(); _root.Children.Add(_p); _root.Children.Add(_btn); W.Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new Border { Padding = new Thickness(18), Child = _root } }; if (W.Owner == null) W.WindowStartupLocation = WindowStartupLocation.CenterScreen; W.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) W.Close(); }; }
        public Form LabelWidth(double w) { _lw = w; return this; }
        public void Tab(string name) { if (_tabs == null) { _tabs = new TabControl { Margin = new Thickness(0), Background = Brushes.White, BorderBrush = Ui.Line }; _root.Children.Insert(1, _tabs); } _p = new StackPanel { Margin = new Thickness(12) }; _tabs.Items.Add(new TabItem { Header = name, Content = _p, Padding = new Thickness(12, 5, 12, 5) }); }
        public int TabIndex { set => _tabs.SelectedIndex = value; }
        public T Add<T>(string label, T c) where T : FrameworkElement { if (label == null) { c.Margin = new Thickness(0, 3, 0, 5); _p.Children.Add(c); return c; } var g = new Grid { Margin = new Thickness(0, 3, 0, 5) }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(_lw) }); g.ColumnDefinitions.Add(new ColumnDefinition()); var l = Ui.Label(label); l.Margin = new Thickness(0, 0, 8, 0); g.Children.Add(l); Grid.SetColumn(c, 1); g.Children.Add(c); System.Windows.Automation.AutomationProperties.SetName(c, label); _p.Children.Add(g); return c; }
        public void Head(string s) { var l = Ui.Label(s, 12.5, Ui.Accent, true); l.Margin = new Thickness(0, 8, 0, 3); _p.Children.Add(l); }
        public TextBlock Note(string s) { var l = Ui.Label(s, 12, Ui.Sub); l.Margin = new Thickness(0, 3, 0, 5); _p.Children.Add(l); _notes.Add(l); return l; }

        // ---- 項目の登録（AI からの値の受け渡し） ----
        private string Name(string label, string type) { string n = label != null ? L.ArgId(label.Replace("__", "_").Trim()) : type, b = n; for (int i = 2; _fields.Any(f => f.Name == n); i++) n = b + i; return n; }
        /// <summary>項目を登録し、AI からの実行で args に同じ名前の値があれば set で入れる。</summary>
        public void Field(string label, string type, object def, Action<object> set, Func<object> get, IEnumerable<string> choices = null, bool required = false)
        {
            var f = new Fld { Name = Name(label, type), Type = type, Def = def, Choices = choices?.ToArray(), Get = get, Required = required }; _fields.Add(f); _cur = f;
            if (Ai.Active && !Ai.Probe && Ai.Has(f.Name)) { try { set(Ai.Get(f.Name)); } catch (Exception e) when (e is FormatException or InvalidCastException or ArgumentException or OverflowException) { throw new AiError("invalid_args", L.F("cannot_read_the_value_of", f.Name, e.Message), new[] { Spec(f) }); } }
        }
        // set は Field の中（項目を登録した直後）に呼ばれるので、選択肢の項目は _cur で引く（以前は呼び出し側の変数がまだ null で落ちた）
        private Fld _cur;
        private int Pick1(Fld f, object v) { f ??= _cur; if (f?.Choices == null) throw new AiError("invalid_args", L.F("cannot_be_selected_for", f?.Name ?? "choice", v)); if (v is int i && i >= 0 && i < f.Choices.Length) return i; int k = Ai.Choose(Convert.ToString(v, CultureInfo.InvariantCulture), f.Choices); if (k < 0) throw new AiError("invalid_args", L.F("cannot_be_selected_for", f.Name, v), new[] { Spec(f) }); return k; }
        public TextBox Text(string label, string v = "", int lines = 1) { var t = new TextBox { Text = v ?? "" }; if (lines > 1) { t.AcceptsReturn = true; t.TextWrapping = TextWrapping.Wrap; t.Height = lines * 19 + 8; t.VerticalContentAlignment = VerticalAlignment.Top; t.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; } Add(label, t); Field(label, lines > 1 ? "text" : "string", v ?? "", x => t.Text = Convert.ToString(x, CultureInfo.InvariantCulture), () => t.Text, null, string.IsNullOrEmpty(v)); return t; }
        public PasswordBox Pass(string label) { var p = Add(label, new PasswordBox { Padding = new Thickness(4, 3, 4, 3) }); Field(label, "password", "", x => p.Password = Convert.ToString(x), () => p.Password.Length == 0 ? "" : "********", null, true); return p; }
        public ComboBox Combo(string label, IEnumerable<string> items, int sel = 0, bool edit = false, string text = null)
        {
            var l = items.ToList(); var c = new ComboBox { ItemsSource = l, IsEditable = edit, MinHeight = 26 }; if (edit) { c.IsTextSearchEnabled = false; c.Text = text ?? ""; } else c.SelectedIndex = sel; Add(label, c);
            if (edit) Field(label, "string", text ?? "", x => c.Text = Convert.ToString(x, CultureInfo.InvariantCulture), () => c.Text, l); else { Fld f = null; Field(label, "choice", sel >= 0 && sel < l.Count ? l[sel] : null, x => c.SelectedIndex = Pick1(f ?? _cur, x), () => c.SelectedItem, l); f = _fields[_fields.Count - 1]; }
            return c;
        }
        public ComboBox Pick(string label, (string V, string T)[] items, string cur) => Combo(label, items.Select(i => i.T), Math.Max(0, Array.FindIndex(items, i => i.V == cur)));
        public CheckBox Check(string label, bool v = false) { var c = Add(null, new CheckBox { Content = label.Replace("_", "__"), IsChecked = v, Foreground = Ui.Ink }); Field(label, "bool", v, x => c.IsChecked = x is bool b ? b : bool.Parse(Convert.ToString(x)), () => c.IsChecked == true); return c; }
        public ListBox List(string label, IEnumerable<string> items, double h = 160, int sel = 0) { var l = items.ToList(); var b = Add(label, new ListBox { ItemsSource = l, Height = h, SelectedIndex = sel, BorderBrush = Paint.Brush("CFD3D8") }); Fld f = null; Field(label, "choice", sel >= 0 && sel < l.Count ? l[sel] : null, x => b.SelectedIndex = Pick1(f ?? _cur, x), () => b.SelectedItem, l); f = _fields[_fields.Count - 1]; return b; }
        public NumBox Num(string label, double? v, string unit = "pt", double step = 1, double min = -10000, double max = 10000) { var n = Add(label, new NumBox(v, unit, step, min, max)); string raw = n.Raw; Field(label, "number" + (string.IsNullOrEmpty(unit) ? "" : ":" + unit), raw, x => n.SetText(Convert.ToString(x, CultureInfo.InvariantCulture)), () => n.Raw); return n; }
        public Button Btn(string t, Action a, bool bottom = false) { var b = new Button { Content = t, Margin = new Thickness(0, 4, 8, 4), HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 84 }; b.Click += (_, _) => a(); (bottom ? _btn : _p).Children.Add(b); _btns.Add((t, a)); return b; }
        public void Row(params FrameworkElement[] c) { var w = new WrapPanel { Margin = new Thickness(0, 4, 0, 4) }; foreach (var x in c) { if (x.Parent is Panel p) p.Children.Remove(x); w.Children.Add(x); } _p.Children.Add(w); }
        public void Validate(Func<string> f) => _check = f;

        // ---- AI からの実行 ----
        private static Dictionary<string, object> Spec(Fld f) { var d = Ai.Field(f.Name, f.Type, f.Required, f.Def, f.Choices); return d; }
        /// <summary>この窓の項目の説明（commands の args・missing_args の need に使う）。</summary>
        public List<Dictionary<string, object>> Schema() { var l = _fields.Select(Spec).ToList(); if (_btns.Count > 0) l.Add(Ai.Field("button", "choice", false, null, _btns.Select(b => b.T))); return l; }
        private Dictionary<string, object> Info() => new() { ["title"] = _title, ["fields"] = _fields.ToDictionary(f => f.Name, f => f.Get?.Invoke()), ["notes"] = _notes.Select(n => n.Text).Where(s => !string.IsNullOrWhiteSpace(s)).ToArray() };
        private void AiButton() { if (Ai.Str("button") is not { } b) return; int i = Ai.Choose(b, _btns.Select(x => x.T).ToList()); if (i < 0) throw new AiError("invalid_args", L.F("there_is_no_button", b), Schema().Where(x => (string)x["name"] == "button").ToArray()); _btns[i].A(); }
        /// <summary>試験用: AI からの実行でダイアログを組み立てたときに呼ぶ（画面の文言を調べるため）。</summary>
        internal static Action<Form> Seen;
        /// <summary>窓の中の文言（見出し・項目名・説明・選択肢・ボタン・タブ）。</summary>
        internal IEnumerable<string> Texts() { yield return W.Title; foreach (var s in Ui.TextsOf(W.Content as DependencyObject)) yield return s; foreach (var b in _btns) yield return b.T; }
        private bool AiOk()
        {
            Seen?.Invoke(this); if (Ai.Probe) throw new AiProbe(Schema()); bool any = _fields.Any(f => Ai.Has(f.Name)) || Ai.Has("button"); var need = _fields.Where(f => f.Required && !Ai.Has(f.Name)).Select(Spec).ToArray();
            if (!any && need.Length > 0) throw Ai.Missing(need); AiButton(); if (_check?.Invoke() is { } e) throw new AiError("invalid_args", e, Schema().ToArray()); Ai.Dialogs.Add(Info()); return true;
        }
        public bool Ok(string ok = "OK") { if (Ai.Active) return AiOk(); var o = new Button { Content = ok, IsDefault = true, MinWidth = 84, Margin = new Thickness(0, 0, 8, 0) }; bool r = false; o.Click += (_, _) => { if (_check?.Invoke() is { } e) { Ui.Msg(e); return; } r = true; W.Close(); }; var c = new Button { Content = L.T("cancel"), IsCancel = true, MinWidth = 84 }; _btn.Children.Add(o); _btn.Children.Add(c); First(); W.ShowDialog(); return r; }
        private void First() => W.Loaded += (_, _) => { W.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); if (Keyboard.FocusedElement is TextBox t) t.SelectAll(); };
        public void Show(bool modal = true) { if (Ai.Active) { Seen?.Invoke(this); if (Ai.Probe) throw new AiProbe(Schema()); AiButton(); Ai.Dialogs.Add(Info()); return; } var c = new Button { Content = L.T("close"), IsCancel = true, MinWidth = 84 }; c.Click += (_, _) => W.Close(); _btn.Children.Add(c); First(); if (modal) W.ShowDialog(); else W.Show(); }
    }


    /// <summary>単位つき数値入力。mm・cm・pt・字・行の表記を解釈する。</summary>
    public sealed class NumBox : Grid
    {
        private readonly TextBox _t = new(); private readonly string _unit; private readonly double _min, _max; public event Action Changed;
        public NumBox(double? v, string unit, double step, double min = -10000, double max = 10000)
        {
            _unit = unit; _min = min; _max = max; HorizontalAlignment = HorizontalAlignment.Left; Width = 120; ColumnDefinitions.Add(new ColumnDefinition()); ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) }); Children.Add(_t); Value = v; var sp = new StackPanel(); SetColumn(sp, 1); Children.Add(sp); foreach (int d in new[] { 1, -1 }) { var r = new RepeatButton { Height = 13, Focusable = false, Background = Brushes.White, BorderBrush = Paint.Brush("CFD3D8"), Padding = new Thickness(0), Content = new Tile { Icon = d > 0 ? "up" : "down", Width = 10, Height = 9, IsHitTestVisible = false } }; r.Click += (_, _) => Spin(d * step); sp.Children.Add(r); }
            _t.PreviewKeyDown += (_, e) => { if (e.Key is Key.Up or Key.Down) { Spin(e.Key == Key.Up ? step : -step); e.Handled = true; } }; _t.LostFocus += (_, _) => Changed?.Invoke(); _t.KeyDown += (_, e) => { if (e.Key == Key.Enter && !IsInForm) { Changed?.Invoke(); } };
        }
        public bool IsInForm = true; public string Raw => _t.Text; public void SetText(string s) => _t.Text = s; private void Spin(double d) { double v = Factor(_unit) is var k ? (Value ?? 0) / k : 0; Value = Math.Max(_min, Math.Min(_max, (Math.Round(v / Math.Abs(d)) * Math.Abs(d) + d) * Factor(_unit))); Changed?.Invoke(); }
        private static double Factor(string u) => (u ?? "").Trim().ToLowerInvariant() switch { "mm" => 72 / 25.4, "cm" => 72 / 2.54, "in" => 72, "字" or "chars" or "char" => 10.5, "行" or "lines" or "line" or "row" or "rows" => 18, _ => 1 };
        /// <summary>pt 換算の値。空欄は null。</summary>
        public double? Value
        {
            get { var m = System.Text.RegularExpressions.Regex.Match(_t.Text.Trim(), @"^(-?[\d.]+)\s*(mm|cm|in|pt|字|行|chars?|lines?|rows?)?", System.Text.RegularExpressions.RegexOptions.IgnoreCase); if (!m.Success || !double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) return null; return v * Factor(m.Groups[2].Success ? m.Groups[2].Value : _unit); }
            set => _t.Text = value == null ? "" : (value.Value / Factor(_unit)).ToString("0.##", CultureInfo.InvariantCulture) + (_unit is "" or null ? "" : " " + _unit.Trim());
        }
    }
}
