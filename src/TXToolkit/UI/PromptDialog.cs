using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace TXToolkit.UI;

public static class PromptDialog
{
    public static void Info(string title, string message, string okText = "OK")
    {
        var w = AcadTheme.CreateWindow(title, 420);
        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(AcadTheme.Label(message, size: 12.5));
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var ok = AcadTheme.MakeButton(okText, primary: true);
        ok.IsDefault = true;
        ok.Click += (_, _) => { w.DialogResult = true; };
        row.Children.Add(ok);
        root.Children.Add(row);
        w.Content = root;
        AcadTheme.ShowModal(w);
    }

    public static bool Confirm(string title, string message, string confirmText = "OK", string cancelText = "Cancel", bool danger = false)
    {
        var w = AcadTheme.CreateWindow(title, 430);
        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(AcadTheme.Label(message, size: 12.5));
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var cancel = AcadTheme.MakeButton(cancelText);
        cancel.Margin = new Thickness(0, 0, 8, 0);
        cancel.Click += (_, _) => { w.DialogResult = false; };
        var ok = AcadTheme.MakeButton(confirmText, primary: !danger, danger: danger);
        ok.IsDefault = true;
        ok.Click += (_, _) => { w.DialogResult = true; };
        row.Children.Add(cancel);
        row.Children.Add(ok);
        root.Children.Add(row);
        w.Content = root;
        return AcadTheme.ShowModal(w) == true;
    }

    public static string? Text(string title, string prompt, string initial = "", string? hint = null, string okText = "OK")
    {
        var w = AcadTheme.CreateWindow(title, 400);
        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(AcadTheme.Label(prompt, size: 12.5));
        if (!string.IsNullOrEmpty(hint))
        {
            var h = AcadTheme.Label(hint, muted: true, size: 11);
            h.Margin = new Thickness(0, 4, 0, 0);
            root.Children.Add(h);
        }
        var tb = AcadTheme.Input(initial);
        tb.Margin = new Thickness(0, 10, 0, 0);
        tb.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && !string.IsNullOrWhiteSpace(tb.Text))
            {
                e.Handled = true;
                w.DialogResult = true;
            }
        };
        root.Children.Add(tb);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        var cancel = AcadTheme.MakeButton("Cancel");
        cancel.Margin = new Thickness(0, 0, 8, 0);
        cancel.Click += (_, _) => { w.DialogResult = false; };
        var ok = AcadTheme.MakeButton(okText, primary: true);
        ok.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(tb.Text)) return;
            w.DialogResult = true;
        };
        row.Children.Add(cancel);
        row.Children.Add(ok);
        root.Children.Add(row);
        w.Content = root;
        w.Loaded += (_, _) => { tb.Focus(); tb.SelectAll(); };
        return AcadTheme.ShowModal(w) == true ? tb.Text.Trim() : null;
    }

    public static T? Choice<T>(string title, string prompt, IReadOnlyList<(T Value, string Label, string? Detail)> items, T? initial = default)
    {
        var w = AcadTheme.CreateWindow(title, 420);
        var t = AcadTheme.Current;
        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(AcadTheme.Label(prompt, size: 12.5));
        T? chosen = default;
        var list = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        foreach (var (val, lbl, detail) in items)
        {
            bool isInit = initial != null && EqualityComparer<T>.Default.Equals(val, initial);
            var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
            sp.Children.Add(new TextBlock { Text = lbl, FontWeight = FontWeights.SemiBold, FontSize = 12, Foreground = t.Text });
            if (!string.IsNullOrEmpty(detail))
                sp.Children.Add(new TextBlock { Text = detail, FontSize = 11, Foreground = t.TextMuted, Margin = new Thickness(0, 2, 0, 0) });
            var btn = new Button
            {
                Content = sp,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = isInit ? t.Hover : t.Surface,
                BorderBrush = isInit ? t.Accent : t.Border,
                BorderThickness = new Thickness(isInit ? 1.5 : 1),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 0, 6),
                Cursor = Cursors.Hand
            };
            var captured = val;
            btn.Click += (_, _) => { chosen = captured; w.DialogResult = true; };
            list.Children.Add(btn);
        }
        root.Children.Add(list);
        var cancel = AcadTheme.MakeButton("Cancel");
        cancel.HorizontalAlignment = HorizontalAlignment.Right;
        cancel.Margin = new Thickness(0, 8, 0, 0);
        cancel.Click += (_, _) => { w.DialogResult = false; };
        root.Children.Add(cancel);
        w.Content = root;
        return AcadTheme.ShowModal(w) == true ? chosen : default;
    }
}
