using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AcEvoGps.App;

/// <summary>Dark theme brushes and small control factories shared by the window and the dialogs.</summary>
public static class Ui
{
    public static readonly Brush Panel = Frozen(Color.FromRgb(28, 36, 49));
    public static readonly Brush PanelDark = Frozen(Color.FromArgb(235, 14, 18, 24));
    public static readonly Brush Btn = Frozen(Color.FromRgb(30, 40, 54));
    public static readonly Brush BtnHover = Frozen(Color.FromRgb(46, 60, 80));
    public static readonly Brush Accent = Frozen(Color.FromRgb(25, 118, 210));
    public static readonly Brush Green = Frozen(Color.FromRgb(18, 92, 58));
    public static readonly Brush Dim = Frozen(Color.FromRgb(170, 179, 192));
    public static readonly Brush Line = Frozen(Color.FromArgb(40, 255, 255, 255));

    /// <summary>Current scale of the main window; dialogs use it so they grow and shrink with the window.</summary>
    public static double Scale = 1.0;

    public static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    public static Button Button(string text, double w, double h, Brush? bg = null, double size = 15)
    {
        var tpl = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(cp);
        tpl.VisualTree = border;
        var b = new Button { Content = text, Width = w, Height = h, Background = bg ?? Btn, Foreground = Brushes.White, FontSize = size, BorderThickness = new Thickness(0), Template = tpl, Cursor = Cursors.Hand, Focusable = false };
        var normal = b.Background;
        b.MouseEnter += (_, _) => { if (ReferenceEquals(b.Background, normal)) b.Background = BtnHover; };
        b.MouseLeave += (_, _) => { if (ReferenceEquals(b.Background, BtnHover)) b.Background = normal; };
        return b;
    }

    public static TextBlock Text(string t, double size = 15, Brush? fg = null, FontWeight? w = null) =>
        new() { Text = t, FontSize = size, Foreground = fg ?? Brushes.White, FontWeight = w ?? FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
}

/// <summary>Modal dialogs in the app's dark style. Callbacks run after the dialog has closed.</summary>
public static class Dlg
{
    static Window Make(Window owner, string title, double width = 640)
    {
        return new Window
        {
            Title = title, Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner, Width = width, SizeToContent = SizeToContent.Height,
            MaxHeight = Math.Max(300, owner.ActualHeight - 60), ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = owner.Topmost,
            Background = Ui.Panel, Foreground = Brushes.White, WindowStyle = WindowStyle.ToolWindow,
        };
    }

    static StackPanel ButtonRow(Window w, IEnumerable<(string Label, Action? Fn, bool Primary)> buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(14, 10, 14, 14) };
        foreach (var (label, fn, primary) in buttons)
        {
            var b = Ui.Button(label, double.NaN, 36, primary ? Ui.Accent : Ui.Btn, 15);
            b.MinWidth = 84; b.Padding = new Thickness(14, 0, 14, 0); b.Margin = new Thickness(8, 0, 0, 0);
            b.Click += (_, _) => { w.Tag = fn; w.Close(); };
            row.Children.Add(b);
        }
        return row;
    }

    static void Run(Window w)
    {
        double s = Math.Clamp(Ui.Scale, 0.75, 1.0);
        if (Math.Abs(s - 1.0) > 0.01 && w.Content is FrameworkElement fe)
        {
            fe.LayoutTransform = new ScaleTransform(s, s);
            w.Width *= s;
            if (w.SizeToContent == SizeToContent.Manual) w.Height *= s;
            w.MaxHeight = SystemParameters.WorkArea.Height;
        }
        var outer = open; open = w;
        try { w.ShowDialog(); } finally { open = outer; }
        (w.Tag as Action)?.Invoke();
    }

    static Window? open;

    /// <summary>True while one of these dialogs is on screen.</summary>
    public static bool IsOpen => open != null;

    /// <summary>Closes the dialog on screen (for voice control), as if a button doing <paramref name="then"/> had been pressed.</summary>
    public static bool CloseOpen(Action? then = null)
    {
        if (open == null) return false;
        open.Tag = then; open.Close();
        return true;
    }

    /// <summary>A list to pick from; picking closes the dialog and calls onPick(index).</summary>
    public static void Pick(Window owner, string title, IList<string> items, Action<int> onPick, string? message = null, params (string Label, Action Fn)[] extra)
    {
        var w = Make(owner, title);
        var root = new DockPanel { LastChildFill = true };
        var buttons = new List<(string, Action?, bool)>();
        foreach (var (l, f) in extra) buttons.Add((l, f, false));
        buttons.Add(("Close", null, false));
        var row = ButtonRow(w, buttons);
        DockPanel.SetDock(row, Dock.Bottom);
        root.Children.Add(row);
        if (message != null) { var t = Ui.Text(message, 15, Ui.Dim); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(18, 4, 18, 6); DockPanel.SetDock(t, Dock.Top); root.Children.Add(t); }
        if (items.Count > 0)
        {
            var list = new ListBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Brushes.White, FontSize = 15, MaxHeight = 420, Margin = new Thickness(8, 0, 8, 0) };
            for (int i = 0; i < items.Count; i++) list.Items.Add(new ListBoxItem { Content = new TextBlock { Text = items[i], TextWrapping = TextWrapping.Wrap, Padding = new Thickness(8, 8, 8, 8) }, Foreground = Brushes.White });
            list.MouseDoubleClick += (_, _) => { }; // single click picks (below)
            list.SelectionChanged += (_, _) =>
            {
                int idx = list.SelectedIndex;
                if (idx < 0) return;
                w.Tag = new Action(() => onPick(idx));
                w.Close();
            };
            root.Children.Add(list);
        }
        w.Content = root;
        Run(w);
    }

    public static void Message(Window owner, string title, string text, params (string Label, Action? Fn, bool Primary)[] buttons)
    {
        var w = Make(owner, title, 460);
        var root = new DockPanel();
        var row = ButtonRow(w, buttons.Length > 0 ? buttons : new (string, Action?, bool)[] { ("OK", null, true) });
        DockPanel.SetDock(row, Dock.Bottom); root.Children.Add(row);
        var t = Ui.Text(text, 15); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(18, 10, 18, 6);
        root.Children.Add(t);
        w.Content = root;
        Run(w);
    }

    public static void Input(Window owner, string title, string value, Action<string> ok, string okLabel = "OK", string? prompt = null)
    {
        var w = Make(owner, title);
        var root = new DockPanel();
        var tb = new TextBox { Text = value, FontSize = 16, Margin = new Thickness(18, 4, 18, 4), Padding = new Thickness(6), Background = new SolidColorBrush(Color.FromRgb(16, 21, 28)), Foreground = Brushes.White, CaretBrush = Brushes.White, BorderBrush = Brushes.Gray };
        var row = ButtonRow(w, new (string, Action?, bool)[] { ("Cancel", null, false), (okLabel, () => ok(tb.Text), true) });
        DockPanel.SetDock(row, Dock.Bottom); root.Children.Add(row);
        if (prompt != null) { var p = Ui.Text(prompt, 14, Ui.Dim); p.Margin = new Thickness(18, 10, 18, 0); DockPanel.SetDock(p, Dock.Top); root.Children.Add(p); }
        root.Children.Add(tb);
        w.Content = root;
        w.Loaded += (_, _) => { tb.Focus(); tb.SelectAll(); };
        tb.KeyDown += (_, e) => { if (e.Key == Key.Enter) { w.Tag = new Action(() => ok(tb.Text)); w.Close(); } };
        Run(w);
    }

    /// <summary>City search with a live filter; picking calls onPick(city).</summary>
    /// <summary>Type an address, street, town or place; the hits update as you type. Enter picks the first.</summary>
    public static void Search(Window owner, string title, PlaceSearch search, Action<SearchHit> onPick)
    {
        var w = Make(owner, title, 520);
        w.Height = Math.Min(600, owner.ActualHeight - 60); w.SizeToContent = SizeToContent.Manual;
        var root = new DockPanel();
        var row = ButtonRow(w, new (string, Action?, bool)[] { ("Cancel", null, false) });
        DockPanel.SetDock(row, Dock.Bottom); root.Children.Add(row);
        var tb = new TextBox { FontSize = 16, Margin = new Thickness(18, 8, 18, 6), Padding = new Thickness(6), Background = new SolidColorBrush(Color.FromRgb(16, 21, 28)), Foreground = Brushes.White, CaretBrush = Brushes.White, BorderBrush = Brushes.Gray };
        DockPanel.SetDock(tb, Dock.Top); root.Children.Add(tb);
        var list = new ListBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Brushes.White, FontSize = 15, Margin = new Thickness(8, 0, 8, 0) };
        root.Children.Add(list);
        IReadOnlyList<SearchHit> shown = Array.Empty<SearchHit>();
        void Refresh()
        {
            shown = search.Find(tb.Text, 50);
            list.Items.Clear();
            foreach (var h in shown)
                list.Items.Add(new ListBoxItem { Content = new TextBlock { Text = h.Title + "  —  " + h.Subtitle, Padding = new Thickness(8, 6, 8, 6), TextTrimming = TextTrimming.CharacterEllipsis }, Foreground = Brushes.White });
        }
        tb.TextChanged += (_, _) => Refresh();
        void Choose(int idx) { if (idx < 0 || idx >= shown.Count) return; var c = shown[idx]; w.Tag = new Action(() => onPick(c)); w.Close(); }
        list.SelectionChanged += (_, _) => Choose(list.SelectedIndex);
        tb.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Choose(0);
            else if (e.Key == Key.Down && list.Items.Count > 0) { list.Focus(); list.SelectedIndex = -1; }
        };
        w.Content = root;
        w.Loaded += (_, _) => { Refresh(); tb.Focus(); };
        Run(w);
    }

    public static void Custom(Window owner, string title, UIElement content, IEnumerable<(string Label, Action? Fn, bool Primary)> buttons, double width = 560)
    {
        var w = Make(owner, title, width);
        var root = new DockPanel();
        var row = ButtonRow(w, buttons);
        DockPanel.SetDock(row, Dock.Bottom); root.Children.Add(row);
        root.Children.Add(content);
        w.Content = root;
        Run(w);
    }
}
