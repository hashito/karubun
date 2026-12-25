using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Karubun.UI
{
    /// <summary>空の行で「/」を打つと開く、その場の挿入メニュー。続けて打った文字で絞り込み、Enter で入れる。</summary>
    public sealed partial class MainWindow
    {
        private static readonly (string Text, string Icon, string Act)[] SlashItems =
        {
            (L.T("heading_1"), "outline", "style:Heading1"), (L.T("heading_2"), "outline", "style:Heading2"), (L.T("heading_3"), "outline", "style:Heading3"), (L.T("body_text"), "left", "style:"),
            (L.T("bullets"), "bullets", "bullets"), (L.T("numbered_line"), "numbers", "numbers"), (L.T("table"), "table", "table"), (L.T("picture_2"), "image", "image"), (L.T("shape_2"), "shapes", "shapes"), (L.T("chart"), "chart", "chart"),
            (L.T("equation"), "math", "math"), (L.T("symbol"), "symbol", "symbol"), (L.T("today_s_date"), "date", "date"), (L.T("text_box"), "textbox", "textbox"), (L.T("link"), "link", "link"), (L.T("footnote"), "foot", "foot"),
            (L.T("comment"), "comment", "comment"), (L.T("table_of_contents"), "toc", "toc"), (L.T("page_break_3"), "break", "pagebreak"), (L.T("cover_page"), "cover", "cover"), (L.T("header"), "header", "header"),
        };
        private Popup _slash;

        private void SlashKey(object o, TextCompositionEventArgs e)
        {
            if (e.Text != "/" || Ed.ReadOnly || Ed.HasSel || V.Composing || V.Tool != null || Ed.Para.Text != "" || !Settings.On("slash", true)) return;
            e.Handled = true; OpenSlash();
        }

        private void OpenSlash()
        {
            if (V.CaretRect() is not { } r) return;
            var box = new TextBox { BorderThickness = new Thickness(0), Background = Ui.Field, Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 0, 6) }; var list = new StackPanel(); var rows = new List<(Tile T, string A)>(); int sel = 0;
            void pick(string a) { _slash.IsOpen = false; V.Focus(); if (a.StartsWith("style:")) { string id = a.Substring(6); Ed.SetStyle(id == "" ? Ed.Doc.Styles.DefaultPara : id); QueueUpdate(); } else Run(a, V.Area); }
            void fill()
            {
                list.Children.Clear(); rows.Clear(); string q = box.Text.Trim();
                foreach (var (t, ic, a) in SlashItems.Where(x => q == "" || x.Text.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0 || x.Act.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    if (!a.StartsWith("style:") && !_cmd.ContainsKey(a)) continue; var tile = new Tile { Icon = ic, Text = t, Left = true, Height = 30, Width = 220, Hint = a.StartsWith("style:") ? null : KeyOf(a) }; string act = a; tile.Click += (_, _) => pick(act); rows.Add((tile, a)); list.Children.Add(tile);
                }
                if (rows.Count == 0) list.Children.Add(Ui.Label(L.T("not_found_press_esc_to_close"), 12, Ui.Sub)); sel = 0; mark();
            }
            void mark() { for (int i = 0; i < rows.Count; i++) rows[i].T.On = i == sel; }
            box.TextChanged += (_, _) => fill();
            box.PreviewKeyDown += (_, e) =>
            {
                switch (e.Key)
                {
                    case Key.Down: if (rows.Count > 0) { sel = (sel + 1) % rows.Count; mark(); } e.Handled = true; break;
                    case Key.Up: if (rows.Count > 0) { sel = (sel + rows.Count - 1) % rows.Count; mark(); } e.Handled = true; break;
                    case Key.Return: if (rows.Count > 0) pick(rows[sel].A); e.Handled = true; break;
                    case Key.Escape: _slash.IsOpen = false; V.Focus(); e.Handled = true; break;
                    case Key.Back when box.Text == "": _slash.IsOpen = false; V.Focus(); e.Handled = true; break;
                }
            };
            var head = Ui.Label(L.T("choose_what_to_insert"), 11.5, Ui.Sub, true); head.Margin = new Thickness(4, 0, 0, 6);
            var sp = new StackPanel(); sp.Children.Add(head); sp.Children.Add(box); sp.Children.Add(new ScrollViewer { Content = list, MaxHeight = 330, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
            if (_slash != null) _slash.IsOpen = false;
            _slash = new Popup { PlacementTarget = V.Area, Placement = PlacementMode.Relative, HorizontalOffset = r.X, VerticalOffset = r.Bottom + 4, StaysOpen = false, AllowsTransparency = true, Child = new Border { Background = System.Windows.Media.Brushes.White, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(8), Child = sp } };
            fill(); _slash.IsOpen = true; box.Focus(); Keyboard.Focus(box);
        }
    }
}
