using System.Globalization;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AcEvoGps.App;

/// <summary>Trip screen and settings (screens of the main window).</summary>
public sealed partial class MainWindow
{

    Border Card(string title, params (string K, string V, Brush? C)[] rows)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = title, FontSize = 13, Foreground = Ui.Frozen(Color.FromRgb(159, 176, 198)), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        foreach (var (k, v, c) in rows)
        {
            var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(new TextBlock { Text = k, FontSize = 15, Foreground = Brushes.White });
            var val = new TextBlock { Text = v, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = c ?? Brushes.White, TextAlignment = TextAlignment.Right, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(14, 0, 0, 0) };
            Grid.SetColumn(val, 1); g.Children.Add(val);
            sp.Children.Add(g);
        }
        // the rows are kept on the card so the dashboard layout can draw the same card its own way
        return new Border { Child = sp, Tag = (title, rows), Background = Ui.Frozen(Color.FromRgb(24, 33, 45)), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 14, 12), Margin = new Thickness(5) };
    }

    void UpdateTrip()
    {
        var s = car;
        var n = nav;
        var page = new StackPanel { Margin = new Thickness(6) };
        page.Children.Add(new TextBlock { Text = "TRIP", FontSize = 22, FontWeight = FontWeights.Bold, Foreground = Brushes.White });
        bool routingNow = n?.Active == true && routeRemainingM >= 0f;
        var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
        const double cardW = 380;
        void Add(Border c) { c.Width = cardW; wrap.Children.Add(c); }

        var rr = new List<(string, string, Brush?)> { ("Destination", hasDest ? destName : "none", null) };
        if (routingNow)
        {
            rr.Add(("Remaining", Units.Short(routeRemainingM), null));
            if (routeEtaMin >= 0f) { rr.Add(("Time left", FormatDuration(routeEtaMin), null)); rr.Add(("Arrive", DateTime.Now.AddMinutes(routeEtaMin).ToString("HH:mm", CultureInfo.InvariantCulture), null)); }
            if (waypoints.Count > 0) rr.Add(("Waypoints", waypoints.Count.ToString(CultureInfo.InvariantCulture), null));
            if (lastNextText.Length > 0) rr.Add(("Next", char.ToUpperInvariant(lastNextText[0]) + lastNextText[1..], null));
        }
        rr.Add(("Route type", routeMode.Label, null));
        Add(Card("ROUTE", rr.ToArray()));

        float drivenM = MathF.Max(0f, motion.Travelled - tripBase);
        float avg = tripDriveMs > 1000 ? drivenM / (tripDriveMs / 1000f) * 3.6f : 0f;
        Add(Card("THIS TRIP", ("Distance driven", Units.Short(drivenM), null), ("Driving time", FormatDuration(tripDriveMs / 60000f), null),
            ("Average speed", Units.SpeedText(avg), null), ("Top speed", Units.SpeedText(tripMaxKmh), null)));

        var now = DateTime.Now;
        var tr = new List<(string, string, Brush?)> { ("Game", s == null ? "AC EVO not running" : StatusText(s.Status, "Driving"), null), ("Time", now.ToString("HH:mm", CultureInfo.InvariantCulture), null) };
        if (s != null && s.HasPosition) tr.Add(("Speed", Units.SpeedText(s.SpeedKmh) + (s.SpeedLimitKmh > 0 ? $"  (limit {Math.Round(Units.Speed(s.SpeedLimitKmh))})" : ""), null));
        if (place.Length > 0) tr.Add(("Location", place.Replace("Near ", ""), null));
        Add(Card("NOW", tr.ToArray()));

        page.Children.Add(wrap);
        ShowTripPage(page, wrap);
    }

    const double TripMenuW = 204;   // the left menu stays visible beside the trip page

    void ShowTripPage(StackPanel page, WrapPanel? wrap)
    {
        const double menuW = TripMenuW;
        double availW = Math.Max(200, (tripPage.ActualWidth > 0 ? tripPage.ActualWidth : DesignW) - menuW - 12);
        double availH = Math.Max(150, (tripPage.ActualHeight > 0 ? tripPage.ActualHeight : DesignH) - 12);
        if (wrap != null)
        {
            int best = 1; double bestScale = 0;
            for (int cols = 1; cols <= 4; cols++)
            {
                wrap.Width = cols * (380 + 10);
                wrap.InvalidateMeasure(); page.InvalidateMeasure();   // a direct Measure would otherwise reuse the first result
                page.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                var d = page.DesiredSize;
                double sc = Math.Min(availW / d.Width, availH / d.Height);
                if (sc > bestScale + 0.001) { bestScale = sc; best = cols; }
            }
            wrap.Width = best * (380 + 10);
        }
        tripPage.Child = new Viewbox
        {
            Child = page, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.Both,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(menuW + 6, 6, 6, 6),
        };
    }

    void ShowSettings()
    {
        var sp = new StackPanel { Margin = new Thickness(18, 4, 18, 0) };
        TextBlock H(string t) => new() { Text = t, FontSize = 14, FontWeight = FontWeights.Bold, Foreground = Brushes.White, Margin = new Thickness(0, 12, 0, 4) };
        TextBox Box(string v) => new() { Text = v, FontSize = 14, Padding = new Thickness(5), Background = Ui.Frozen(Color.FromRgb(16, 21, 28)), Foreground = Brushes.White, CaretBrush = Brushes.White, BorderBrush = Brushes.Gray };

        sp.Children.Add(H("Route type"));
        var modeButtons = new List<(RadioButton, RouteMode)>();
        foreach (var md in RouteMode.All)
        {
            var rb = new RadioButton { Content = new TextBlock { Text = md.Help, TextWrapping = TextWrapping.Wrap }, IsChecked = md == routeMode, Foreground = Brushes.White, Margin = new Thickness(0, 3, 0, 3), GroupName = "mode" };
            modeButtons.Add((rb, md)); sp.Children.Add(rb);
        }
        var clear = Ui.Button($"Clear avoided roads ({cfg.Avoid.Count})", double.NaN, 32); clear.Padding = new Thickness(12, 0, 12, 0); clear.HorizontalAlignment = HorizontalAlignment.Left;
        clear.Click += (_, _) => { ClearAvoid(); clear.Content = "Clear avoided roads (0)"; };
        sp.Children.Add(clear);
        var ndRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        var ndText = new TextBlock { Text = $"Not drivable roads: {notDrivable?.Entries.Count ?? 0}", Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        var ndExport = Ui.Button("Export…", double.NaN, 32); ndExport.Padding = new Thickness(12, 0, 12, 0);
        var ndClear = Ui.Button("Clear", double.NaN, 32); ndClear.Padding = new Thickness(12, 0, 12, 0); ndClear.Margin = new Thickness(8, 0, 0, 0);
        ndExport.Click += (_, _) => ExportNotDrivable();
        ndClear.Click += (_, _) => { ClearNotDrivable(); ndText.Text = "Not drivable roads: 0"; };
        ndRow.Children.Add(ndText); ndRow.Children.Add(ndExport); ndRow.Children.Add(ndClear);
        sp.Children.Add(ndRow);
        sp.Children.Add(new TextBlock { Text = "Right-click a road on the map and choose \"Not drivable in the game\" to keep routes off it. Export the list to send it to the map maintainer.", Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });

        sp.Children.Add(H("Window"));
        var pin = new CheckBox { Content = "Keep this window on top of other apps", IsChecked = Topmost, Foreground = Brushes.White };
        sp.Children.Add(pin);
        var opLabel = new TextBlock { Text = "Opacity " + Math.Round(Opacity * 100) + "%", Foreground = Brushes.White, Margin = new Thickness(0, 8, 0, 0) };
        var op = new Slider { Minimum = 30, Maximum = 100, Value = Math.Round(Opacity * 100), Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
        op.ValueChanged += (_, e) => { opLabel.Text = "Opacity " + (int)e.NewValue + "%"; Opacity = e.NewValue / 100.0; };
        sp.Children.Add(opLabel); sp.Children.Add(op);

        sp.Children.Add(H("Voice (this PC's speakers / headset)"));
        var voiceOn = new CheckBox { Content = "Voice guidance", IsChecked = voice.Enabled, Foreground = Brushes.White };
        sp.Children.Add(voiceOn);
        var voices = voice.Voices().ToList();
        if (cfg.VoiceName.Length > 0 && !voices.Contains(cfg.VoiceName)) voices.Insert(0, cfg.VoiceName);   // e.g. a Voicebox voice while Voicebox is closed
        var combo = new ComboBox { Margin = new Thickness(0, 6, 0, 0), MinWidth = 260, HorizontalAlignment = HorizontalAlignment.Left };
        combo.Items.Add("(default voice)");
        foreach (var v in voices) combo.Items.Add(v);
        combo.SelectedIndex = Math.Max(0, voices.IndexOf(cfg.VoiceName) + 1);
        sp.Children.Add(combo);
        var rateLabel = new TextBlock { Text = "Speed " + cfg.VoiceRate, Foreground = Brushes.White, Margin = new Thickness(0, 8, 0, 0) };
        var rate = new Slider { Minimum = -5, Maximum = 5, Value = cfg.VoiceRate, Width = 260, TickFrequency = 1, IsSnapToTickEnabled = true, HorizontalAlignment = HorizontalAlignment.Left };
        rate.ValueChanged += (_, e) => rateLabel.Text = "Speed " + (int)e.NewValue;
        sp.Children.Add(rateLabel); sp.Children.Add(rate);
        var test = Ui.Button("Test voice", double.NaN, 32); test.Padding = new Thickness(12, 0, 12, 0); test.HorizontalAlignment = HorizontalAlignment.Left; test.Margin = new Thickness(0, 8, 0, 0);
        test.Click += (_, _) =>
        {
            bool was = voice.Enabled; voice.Enabled = true;
            voice.Configure((int)rate.Value, combo.SelectedIndex > 0 ? voices[combo.SelectedIndex - 1] : "");
            voice.Say("Voice guidance is working."); voice.Enabled = was;
        };
        sp.Children.Add(test);

        sp.Children.Add(H("Map data"));
        var mapText = new TextBlock { Text = MapStatusText(), Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap };
        sp.Children.Add(mapText);
        var mapRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        Button MapBtn(string t) { var b = Ui.Button(t, double.NaN, 32); b.Padding = new Thickness(12, 0, 12, 0); b.Margin = new Thickness(mapRow.Children.Count > 0 ? 8 : 0, 0, 0, 0); mapRow.Children.Add(b); return b; }
        var mapFile = MapBtn("Install from file…");
        var mapNow = MapBtn("Check now");
        var mapGet = MapBtn("Download and install");
        var mapSkip = MapBtn("Skip this version");
        sp.Children.Add(mapRow);
        void ShowMap() { mapText.Text = MapStatusText(); var vis = mapRelease != null ? Visibility.Visible : Visibility.Collapsed; mapGet.Visibility = vis; mapSkip.Visibility = vis; }
        ShowMap();
        mapFile.Click += (_, _) => { InstallMapFromFile(); ShowMap(); };
        mapNow.Click += async (_, _) =>
        {
            mapNow.IsEnabled = false; mapText.Text = "Checking...";
            try
            {
                var r = await MapUpdate.CheckAsync(CancellationToken.None);
                cfg.LastMapCheckUtc = DateTime.UtcNow.Ticks; cfg.SkippedMapVersion = ""; cfg.Save();
                SetMapRelease(r, announce: false);
                ShowMap();
                if (mapRelease == null) mapText.Text += "\nNo newer map data.";
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException) { mapText.Text = "Could not reach GitHub: " + e.Message; }
            mapNow.IsEnabled = true;
        };
        mapGet.Click += async (_, _) =>
        {
            if (mapRelease is not { } rel) return;
            mapGet.IsEnabled = false; mapNow.IsEnabled = false; mapFile.IsEnabled = false;
            string? zip = null;
            try
            {
                zip = await MapUpdate.DownloadAsync(rel, new Progress<double>(f => mapText.Text = $"Downloading map data {rel.Version}... {f * 100:0}%"), CancellationToken.None);
                await InstallMapPackageAsync(zip);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or InvalidDataException) { Dlg.Message(this, "Map data not downloaded", e.Message, ("OK", null, true)); }
            finally { try { if (zip != null) File.Delete(zip); } catch (IOException) { } }
            mapGet.IsEnabled = true; mapNow.IsEnabled = true; mapFile.IsEnabled = true;
            ShowMap();
        };
        mapSkip.Click += (_, _) => { if (mapRelease != null) { cfg.SkippedMapVersion = mapRelease.Version.ToString(); cfg.Save(); SetMapRelease(null, announce: false); ShowMap(); } };
        var mapAuto = new CheckBox { Content = new TextBlock { Text = "Look for new map data automatically (about once a day; installing is always your choice)", TextWrapping = TextWrapping.Wrap }, IsChecked = cfg.CheckMapUpdates, Foreground = Brushes.White, Margin = new Thickness(0, 8, 0, 0) };
        sp.Children.Add(mapAuto);

        sp.Children.Add(H("Updates"));
        var updAuto = new CheckBox { Content = new TextBlock { Text = "Look for new versions automatically (about once a day; nothing is downloaded or installed)", TextWrapping = TextWrapping.Wrap }, IsChecked = cfg.CheckUpdates, Foreground = Brushes.White };
        sp.Children.Add(updAuto);
        var updText = new TextBlock { Text = UpdateStatusText(), Foreground = Ui.Dim, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
        sp.Children.Add(updText);
        var updRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        var updNow = Ui.Button("Check for updates now", double.NaN, 32); updNow.Padding = new Thickness(12, 0, 12, 0);
        var updOpen = Ui.Button("Open the download page", double.NaN, 32); updOpen.Padding = new Thickness(12, 0, 12, 0); updOpen.Margin = new Thickness(8, 0, 0, 0);
        var updSkip = Ui.Button("Skip this version", double.NaN, 32); updSkip.Padding = new Thickness(12, 0, 12, 0); updSkip.Margin = new Thickness(8, 0, 0, 0);
        updRow.Children.Add(updNow); updRow.Children.Add(updOpen); updRow.Children.Add(updSkip);
        sp.Children.Add(updRow);
        void ShowUpdate() { updText.Text = UpdateStatusText(); var vis = update != null ? Visibility.Visible : Visibility.Collapsed; updOpen.Visibility = vis; updSkip.Visibility = vis; }
        ShowUpdate();
        updNow.Click += async (_, _) =>
        {
            updNow.IsEnabled = false; updText.Text = "Checking...";
            try
            {
                var u = await UpdateCheck.CheckAsync();
                cfg.LastUpdateCheckUtc = DateTime.UtcNow.Ticks; cfg.SkippedVersion = ""; cfg.Save();
                SetUpdate(u, announce: false);
                ShowUpdate();
            }
            catch (Exception e) { updText.Text = "Could not reach GitHub: " + e.Message; }
            updNow.IsEnabled = true;
        };
        updOpen.Click += (_, _) => { if (update != null) UpdateCheck.OpenPage(update.PageUrl); };
        updSkip.Click += (_, _) => { if (update != null) { cfg.SkippedVersion = update.Latest.ToString(3); cfg.Save(); SetUpdate(update, announce: false); ShowUpdate(); } };

        sp.Children.Add(H("Connections"));
        var srv = new CheckBox { Content = new TextBlock { Text = "Built-in web server (lets the phone app and a browser use this PC)", TextWrapping = TextWrapping.Wrap }, IsChecked = cfg.ServerEnabled, Foreground = Brushes.White };
        sp.Children.Add(srv);
        sp.Children.Add(new TextBlock { Text = "Server port (changes apply after restarting the app)", Foreground = Ui.Dim, Margin = new Thickness(0, 6, 0, 0) });
        var port = Box(cfg.ServerPort.ToString(CultureInfo.InvariantCulture)); port.Width = 120; port.HorizontalAlignment = HorizontalAlignment.Left; sp.Children.Add(port);
        sp.Children.Add(H("Units"));
        var unitButtons = new List<(RadioButton, string)>();
        foreach (var (id, label) in new[] { ("metric", "Metric: km, km/h, metres"), ("imperial", "Imperial: miles, mph, feet") })
        {
            var rb = new RadioButton { Content = label, GroupName = "units", IsChecked = cfg.UnitSystem == id, Foreground = Brushes.White, Margin = new Thickness(0, 2, 0, 2) };
            unitButtons.Add((rb, id)); sp.Children.Add(rb);
        }
        if (!unitButtons.Any(b => b.Item1.IsChecked == true)) unitButtons[0].Item1.IsChecked = true;
        sp.Children.Add(H("Map style"));
        var styleButtons = new List<(RadioButton, string)>();
        foreach (var (id, label) in new[] { ("osm", "OpenStreetMap"), ("dark", "Dark") })
        {
            var rb = new RadioButton { Content = label, GroupName = "mapstyle", IsChecked = cfg.MapStyle == id, Foreground = Brushes.White, Margin = new Thickness(0, 2, 0, 2) };
            styleButtons.Add((rb, id)); sp.Children.Add(rb);
        }

        sp.Children.Add(H("Developer tools"));
        var dev = new CheckBox { Content = new TextBlock { Text = "Developer tools (record drives, calibration points from the map's right-click menu)", TextWrapping = TextWrapping.Wrap }, IsChecked = cfg.DeveloperTools, Foreground = Brushes.White };
        sp.Children.Add(dev);
        var devPanel = new StackPanel { Margin = new Thickness(24, 6, 0, 0) };
        var recBtn = Ui.Button(recorder.Recording ? "Stop recording" : "Record drive", double.NaN, 32); recBtn.Padding = new Thickness(12, 0, 12, 0); recBtn.HorizontalAlignment = HorizontalAlignment.Left;
        recBtn.Click += (_, _) => { ToggleRecording(); recBtn.Content = recorder.Recording ? "Stop recording" : "Record drive"; };
        devPanel.Children.Add(recBtn);
        var traces = new CheckBox { Content = "Show driven traces on the map", IsChecked = cfg.ShowTraces, Foreground = Brushes.White, Margin = new Thickness(0, 8, 0, 0) };
        devPanel.Children.Add(traces);
        var calText = new TextBlock { Text = CalibrationText(), Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        devPanel.Children.Add(calText);
        var calRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        var calUndo = Ui.Button("Remove last calibration point", double.NaN, 32); calUndo.Padding = new Thickness(12, 0, 12, 0);
        var calReset = Ui.Button("Use the map data's calibration (delete mine)", double.NaN, 32); calReset.Padding = new Thickness(12, 0, 12, 0); calReset.Margin = new Thickness(8, 0, 0, 0);
        calUndo.Click += (_, _) => { RemoveLastCalibrationPoint(); calText.Text = CalibrationText(); };
        calReset.Click += (_, _) => { ResetCalibration(); calText.Text = CalibrationText(); };
        calRow.Children.Add(calUndo); calRow.Children.Add(calReset);
        devPanel.Children.Add(calRow);
        devPanel.Visibility = dev.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        dev.Click += (_, _) => devPanel.Visibility = dev.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        sp.Children.Add(devPanel);

        void Save()
        {
            cfg.DeveloperTools = dev.IsChecked == true;
            if (!cfg.DeveloperTools && recorder.Recording) ToggleRecording();
            cfg.ShowTraces = traces.IsChecked == true;
            RefreshTraces();
            var md = modeButtons.FirstOrDefault(b => b.Item1.IsChecked == true).Item2;
            if (md != null && md != routeMode) SetRouteMode(md);
            Topmost = pin.IsChecked == true; cfg.Topmost = Topmost; UpdatePinButton();
            cfg.Opacity = Opacity;
            cfg.CheckUpdates = updAuto.IsChecked == true;
            cfg.CheckMapUpdates = mapAuto.IsChecked == true;
            voice.Enabled = voiceOn.IsChecked == true; cfg.VoiceOn = voice.Enabled; UpdateVoiceButton();
            cfg.VoiceName = combo.SelectedIndex > 0 ? voices[combo.SelectedIndex - 1] : ""; cfg.VoiceRate = (int)rate.Value;
            voice.Configure(cfg.VoiceRate, cfg.VoiceName);
            cfg.ServerEnabled = srv.IsChecked == true;
            if (int.TryParse(port.Text, out var pt) && pt > 1023 && pt < 65536) cfg.ServerPort = pt;
            string units = unitButtons.FirstOrDefault(b => b.Item1.IsChecked == true).Item2 ?? "metric";
            if (units != cfg.UnitSystem)
            {
                cfg.UnitSystem = units; Units.Choice = units;
                speedUnit.Text = Units.SpeedUnit;
                if (tripOpen) UpdateTrip();
                NavTick();
            }
            cfg.MapStyle = styleButtons.FirstOrDefault(b => b.Item1.IsChecked == true).Item2 ?? "osm";
            mapView.Palette = MapStyles.For(cfg.MapStyle);
            cfg.Save();
        }
        double opBefore = Opacity;
        Dlg.Custom(this, "Settings", new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = Math.Max(300, ActualHeight - 160) },
            new (string, Action?, bool)[] { ("Cancel", () => Opacity = opBefore, false), ("Save", Save, true) }, 600);
    }
}
