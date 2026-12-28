using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Keys = System.Windows.Forms.Keys;
using Path = System.Windows.Shapes.Path;

namespace TrackmanControl
{
    /// <summary>Behaviour for the settings window; its looks are in MainWindow.xaml.</summary>
    sealed class MainWindow
    {
        sealed class Choice
        {
            public readonly ActionKind Kind;
            public readonly string Hint;
            readonly string text;
            public Choice(ActionKind kind, string text, string hint = null) { Kind = kind; this.text = text; Hint = hint; }
            public override string ToString() { return text; }
        }

        sealed class Card
        {
            public ComboBox Action, Tap;
            public TextBox ShortcutBox;
            public TextBlock Hint;
            public FrameworkElement TapRow;
            public Keys Shortcut;
            public Path Glow;
            public bool Hover, Pressed;
        }

        static readonly Choice[] Choices =
        {
            new Choice(ActionKind.Normal, "Normal"),
            new Choice(ActionKind.LeftClick, "Left click"),
            new Choice(ActionKind.RightClick, "Right click"),
            new Choice(ActionKind.MiddleClick, "Middle click"),
            new Choice(ActionKind.DoubleClick, "Double click"),
            new Choice(ActionKind.DragLock, "Drag lock", "Press once to grab, again to drop."),
            new Choice(ActionKind.Scroll, "Hold and roll to scroll"),
            new Choice(ActionKind.Back, "Back"),
            new Choice(ActionKind.Forward, "Forward"),
            new Choice(ActionKind.Keys, "Keyboard shortcut"),
            new Choice(ActionKind.Copy, "Copy"),
            new Choice(ActionKind.Paste, "Paste"),
            new Choice(ActionKind.ShowDesktop, "Show desktop"),
            new Choice(ActionKind.TaskView, "Task View"),
            new Choice(ActionKind.VolumeUp, "Volume up"),
            new Choice(ActionKind.VolumeDown, "Volume down"),
            new Choice(ActionKind.Mute, "Mute"),
            new Choice(ActionKind.PlayPause, "Play / pause"),
            new Choice(ActionKind.Disabled, "Do nothing")
        };

        // name, light, dark
        static readonly string[][] Palette =
        {
            new[] { "Bg", "#E9EAEE", "#1B1C22" },
            new[] { "Card", "#FBFBFC", "#272932" },
            new[] { "Field", "#FFFFFF", "#1F2028" },
            new[] { "Line", "#D6D8E0", "#3B3E4A" },
            new[] { "FieldLine", "#B4B7C4", "#555969" },
            new[] { "Text", "#23242D", "#ECEDF2" },
            new[] { "Muted", "#5F6273", "#A9ACBA" },
            new[] { "Hover", "#E9EAEE", "#383B47" },
            new[] { "Off", "#868A9B", "#5E6273" },
            new[] { "Accent", "#A8182F", "#C42A42" },
            new[] { "AccentText", "#A8182F", "#F27A8B" },
            new[] { "Good", "#2E7D4F", "#5CC08A" }
        };

        const int HotkeyId = 1;

        readonly string configPath;
        readonly Engine engine;
        readonly InputHost host; // null in preview, which changes nothing outside the window
        readonly bool? forceDark;
        readonly Window window;
        readonly IntPtr handle;
        readonly Dictionary<Btn, Card> cards = new Dictionary<Btn, Card>();
        readonly DispatcherTimer statusTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        readonly TrayIcon tray;

        readonly CheckBox enabled, onlyTrackball, horizontal, invert, smooth, acceleration, startup;
        readonly Slider scrollSpeed, pointerSpeed, doubleClick;
        readonly TextBlock status, message, scrollHint;
        readonly Button apply, undo;

        Config config;
        bool loading, exiting;

        public MainWindow(string configPath, Config config, Engine engine, InputHost host, bool? forceDark)
        {
            this.configPath = configPath;
            this.config = config;
            this.engine = engine;
            this.host = host;
            this.forceDark = forceDark;

            window = (Window)LoadXaml("MainWindow.xaml");
            enabled = Find<CheckBox>("Enabled");
            onlyTrackball = Find<CheckBox>("OnlyTrackball");
            horizontal = Find<CheckBox>("Horizontal");
            invert = Find<CheckBox>("Invert");
            smooth = Find<CheckBox>("Smooth");
            acceleration = Find<CheckBox>("Acceleration");
            startup = Find<CheckBox>("Startup");
            scrollSpeed = Range("ScrollSpeed", Config.MinScrollSpeed, Config.MaxScrollSpeed);
            pointerSpeed = Range("PointerSpeed", 1, 20);
            doubleClick = Range("DoubleClick", 2, 9); // hundreds of milliseconds
            status = Find<TextBlock>("Status");
            message = Find<TextBlock>("Message");
            scrollHint = Find<TextBlock>("ScrollHint");
            apply = Find<Button>("Apply");
            undo = Find<Button>("Undo");
            window.MaxHeight = SystemParameters.WorkArea.Height;

            AddCard(Btn.X1, "Small left");
            AddCard(Btn.Left, "Large left");
            AddCard(Btn.X2, "Small right");
            AddCard(Btn.Right, "Large right");

            handle = new WindowInteropHelper(window).EnsureHandle(); // also when starting in the tray
            ApplyTheme();
            ShowAll();

            // Any edit anywhere re-checks what has changed.
            window.AddHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler(delegate { Refresh(); }));
            window.AddHandler(RangeBase.ValueChangedEvent, new RoutedPropertyChangedEventHandler<double>(delegate { Refresh(); }));
            window.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(delegate { Refresh(); }));
            window.AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler(delegate { Refresh(); }));
            enabled.Click += delegate { ToggleEnabled(); };
            apply.Click += delegate { Apply(); };
            undo.Click += delegate { ShowAll(); };
            window.Closing += OnClosing;

            using (System.Drawing.Icon icon = TrayIcon.Draw(64))
                window.Icon = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());

            if (host == null) return;
            tray = new TrayIcon(ShowWindow, ToggleEnabled, Exit);
            tray.Update(config.Enabled);
            SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
            host.ButtonActivity += OnButtonActivity;
            statusTimer.Tick += delegate { UpdateStatus(); };
            statusTimer.Start();
            HwndSource.FromHwnd(handle).AddHook(OnMessage);
            Native.RegisterHotKey(handle, HotkeyId, 0x4007, (uint)Keys.M); // Ctrl+Alt+Shift, no repeat
        }

        // ---- building --------------------------------------------------------

        static object LoadXaml(string name)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                return XamlReader.Load(s);
        }

        T Find<T>(string name) where T : class { return (T)window.FindName(name); }

        Slider Range(string name, int min, int max)
        {
            Slider s = Find<Slider>(name);
            s.Maximum = max;
            s.Minimum = min;
            return s;
        }

        void AddCard(Btn b, string title)
        {
            FrameworkElement root = (FrameworkElement)LoadXaml("ButtonCard.xaml");
            Card c = new Card
            {
                Action = (ComboBox)root.FindName("Action"),
                Tap = (ComboBox)root.FindName("Tap"),
                TapRow = (FrameworkElement)root.FindName("TapRow"),
                Hint = (TextBlock)root.FindName("Hint"),
                ShortcutBox = (TextBox)root.FindName("Shortcut"),
                Glow = Find<Path>("Glow" + b)
            };
            ((TextBlock)root.FindName("Title")).Text = title;
            AutomationProperties.SetName(c.Action, title + " button action");
            AutomationProperties.SetName(c.Tap, title + " quick tap action");
            AutomationProperties.SetName(c.ShortcutBox, title + " keyboard shortcut");

            foreach (Choice choice in Choices)
            {
                c.Action.Items.Add(choice);
                if (choice.Kind != ActionKind.Normal && choice.Kind != ActionKind.Scroll && choice.Kind != ActionKind.Keys)
                    c.Tap.Items.Add(choice);
            }
            c.ShortcutBox.PreviewKeyDown += delegate(object sender, KeyEventArgs e) { CaptureShortcut(c, e); };

            // The card and the drawn button point at each other.
            Path part = Find<Path>("Part" + b);
            part.ToolTip = title;
            foreach (FrameworkElement f in new[] { root, part })
            {
                f.MouseEnter += delegate { c.Hover = true; UpdateGlow(c); };
                f.MouseLeave += delegate { c.Hover = false; UpdateGlow(c); };
            }
            part.MouseLeftButtonUp += delegate { c.Action.Focus(); c.Action.IsDropDownOpen = true; };

            cards[b] = c;
            Find<ContentControl>("Card" + b).Content = root;
        }

        void CaptureShortcut(Card c, KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
            if (key == Key.Tab && (Keyboard.Modifiers & ~ModifierKeys.Shift) == 0) return; // keep keyboard navigation
            e.Handled = true;
            switch (key)
            {
                case Key.LeftCtrl: case Key.RightCtrl: case Key.LeftShift: case Key.RightShift:
                case Key.LeftAlt: case Key.RightAlt: case Key.LWin: case Key.RWin: return;
            }
            Keys k = (Keys)KeyInterop.VirtualKeyFromKey(key);
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) k |= Keys.Control;
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) k |= Keys.Shift;
            if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0) k |= Keys.Alt;
            c.Shortcut = k;
            Refresh();
        }

        // ---- theme -------------------------------------------------------------

        void ApplyTheme()
        {
            bool dark = forceDark ?? SystemSettings.DarkApps;
            foreach (string[] p in Palette)
            {
                SolidColorBrush brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(p[dark ? 2 : 1]));
                brush.Freeze();
                window.Resources[p[0]] = brush;
            }
            int on = dark ? 1 : 0;
            Native.DwmSetWindowAttribute(handle, 20, ref on, sizeof(int)); // title bar
        }

        void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category == UserPreferenceCategory.General) window.Dispatcher.BeginInvoke((Action)ApplyTheme);
        }

        // ---- settings <-> controls -----------------------------------------------

        static ActionKind Selected(ComboBox c) { return ((Choice)c.SelectedItem).Kind; }

        static void Select(ComboBox c, ActionKind kind)
        {
            foreach (Choice o in c.Items)
                if (o.Kind == kind) { c.SelectedItem = o; return; }
            c.SelectedIndex = c.Items.Count - 1; // "Do nothing"
        }

        void ShowAll()
        {
            loading = true;
            enabled.IsChecked = config.Enabled;
            onlyTrackball.IsChecked = config.OnlyTrackball;
            scrollSpeed.Value = config.ScrollSpeed;
            invert.IsChecked = config.InvertScroll;
            horizontal.IsChecked = config.HorizontalScroll;
            smooth.IsChecked = config.SmoothScroll;
            foreach (KeyValuePair<Btn, Card> p in cards)
            {
                Binding b = config.Buttons[p.Key];
                Select(p.Value.Action, b.Kind);
                Select(p.Value.Tap, b.Tap);
                p.Value.Shortcut = b.Shortcut;
            }
            pointerSpeed.Value = SystemSettings.PointerSpeed;
            acceleration.IsChecked = SystemSettings.Acceleration;
            doubleClick.Value = DoubleClickStep();
            startup.IsChecked = SystemSettings.StartWithWindows;
            loading = false;
            Refresh();
            UpdateStatus();
        }

        int DoubleClickStep()
        {
            double v = Math.Round(SystemSettings.DoubleClickMs / 100.0);
            return (int)Math.Max(doubleClick.Minimum, Math.Min(doubleClick.Maximum, v));
        }

        Config ReadControls()
        {
            Config c = new Config
            {
                Enabled = config.Enabled, // the switch takes effect by itself
                OnlyTrackball = onlyTrackball.IsChecked == true,
                ScrollSpeed = (int)scrollSpeed.Value,
                InvertScroll = invert.IsChecked == true,
                HorizontalScroll = horizontal.IsChecked == true,
                SmoothScroll = smooth.IsChecked == true
            };
            foreach (KeyValuePair<Btn, Card> p in cards)
            {
                Binding b = c.Buttons[p.Key];
                b.Kind = Selected(p.Value.Action);
                b.Tap = Selected(p.Value.Tap);
                b.Shortcut = p.Value.Shortcut;
            }
            return c;
        }

        void Refresh()
        {
            if (loading) return;
            bool scrolls = false;
            foreach (Card c in cards.Values)
            {
                Choice choice = (Choice)c.Action.SelectedItem;
                scrolls |= choice.Kind == ActionKind.Scroll;
                c.TapRow.Visibility = Show(choice.Kind == ActionKind.Scroll);
                c.ShortcutBox.Visibility = Show(choice.Kind == ActionKind.Keys);
                c.ShortcutBox.Text = c.Shortcut == Keys.None ? "Click here, then press the keys"
                    : new System.Windows.Forms.KeysConverter().ConvertToString(c.Shortcut);
                c.Hint.Text = choice.Hint;
                c.Hint.Visibility = Show(choice.Hint != null);
            }
            scrollHint.Text = scrolls ? "Hold the scroll button and roll the ball"
                : "To use this, set a button to \u201CHold and roll to scroll\u201D";
            scrollSpeed.IsEnabled = horizontal.IsEnabled = invert.IsEnabled = smooth.IsEnabled = scrolls;
            foreach (UIElement e in new UIElement[] { scrollSpeed, horizontal, invert, smooth }) e.Opacity = scrolls ? 1 : 0.45;
            Find<TextBlock>("ScrollSpeedText").Text = scrollSpeed.Value.ToString("0");
            Find<TextBlock>("PointerSpeedText").Text = pointerSpeed.Value.ToString("0");
            Find<TextBlock>("DoubleClickText").Text = (doubleClick.Value / 10).ToString("0.0") + " s";

            bool changed = ReadControls().Serialize() != config.Serialize()
                || (int)pointerSpeed.Value != SystemSettings.PointerSpeed
                || (acceleration.IsChecked == true) != SystemSettings.Acceleration
                || (int)doubleClick.Value != DoubleClickStep()
                || (startup.IsChecked == true) != SystemSettings.StartWithWindows;
            apply.IsEnabled = changed;
            undo.Visibility = Show(changed);
            Say(null, false);
        }

        static Visibility Show(bool visible) { return visible ? Visibility.Visible : Visibility.Collapsed; }

        void Say(string text, bool problem)
        {
            message.Text = text ?? "";
            message.SetResourceReference(TextBlock.ForegroundProperty, problem ? "AccentText" : "Muted");
        }

        void Apply()
        {
            Config c = ReadControls();
            string problem = c.Validate();
            if (problem != null) { Say(problem, true); return; }
            if (host == null) return;

            // Only touch Windows' settings that were actually changed here.
            if ((int)pointerSpeed.Value != SystemSettings.PointerSpeed) SystemSettings.PointerSpeed = (int)pointerSpeed.Value;
            bool accel = acceleration.IsChecked == true, start = startup.IsChecked == true;
            if (accel != SystemSettings.Acceleration) SystemSettings.Acceleration = accel;
            if ((int)doubleClick.Value != DoubleClickStep()) SystemSettings.DoubleClickMs = (int)doubleClick.Value * 100;
            if (start != SystemSettings.StartWithWindows) SystemSettings.StartWithWindows = start;

            string error = Use(c);
            Refresh();
            Say(error ?? "Saved", error != null);
        }

        /// <summary>Switches to new settings and saves them. Returns a problem to show, or null.</summary>
        string Use(Config c)
        {
            config = c;
            engine.SetConfig(c);
            tray.Update(c.Enabled);
            UpdateStatus();
            try { c.Save(configPath); return null; }
            catch (Exception e)
            {
                if (!(e is IOException) && !(e is UnauthorizedAccessException)) throw;
                return "These settings are active, but could not be saved: " + e.Message;
            }
        }

        void ToggleEnabled()
        {
            if (host == null) return;
            Config c = Config.Parse(config.Serialize()); // copy; the engine may be reading the old one
            c.Enabled = !c.Enabled;
            string error = Use(c);
            loading = true; // any other unsaved edits stay as they are
            enabled.IsChecked = c.Enabled;
            loading = false;
            if (error != null) Say(error, true);
        }

        // ---- status and button lights ------------------------------------------------

        void UpdateStatus()
        {
            bool hooked = host == null || host.Hooked, connected = host == null || host.Connected;
            status.Text = !hooked ? "Could not attach to the mouse, so button changes will not work"
                : connected ? "TrackMan Marble connected" : "Trackball not found. Is it plugged in?";
            Find<Ellipse>("StatusDot").SetResourceReference(Shape.FillProperty, hooked && connected ? "Good" : "AccentText");
        }

        void OnButtonActivity(Btn b, bool down)
        {
            window.Dispatcher.BeginInvoke((Action)delegate
            {
                cards[b].Pressed = down;
                if (window.IsVisible) UpdateGlow(cards[b]);
            });
        }

        static void UpdateGlow(Card c)
        {
            double to = c.Pressed ? 0.95 : c.Hover ? 0.4 : 0;
            // Light up at once so quick clicks are seen, then fade.
            bool instant = to > c.Glow.Opacity || !SystemParameters.ClientAreaAnimation;
            c.Glow.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(to, TimeSpan.FromMilliseconds(instant ? 0 : 300)));
        }

        // ---- window lifetime ------------------------------------------------------------

        public void ShowWindow()
        {
            if (!window.IsVisible) ShowAll();
            window.Show();
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        }

        public void ShowFromOtherThread() { window.Dispatcher.BeginInvoke((Action)ShowWindow); }

        IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == Native.WM_HOTKEY) { ToggleEnabled(); handled = true; }
            return IntPtr.Zero;
        }

        void OnClosing(object sender, CancelEventArgs e)
        {
            if (host == null) { Application.Current.Shutdown(); return; }
            if (exiting) return;
            e.Cancel = true; // ignored by Windows when signing out or shutting down
            window.Hide();
        }

        void Exit()
        {
            exiting = true;
            Application.Current.Shutdown();
        }

        /// <summary>Call after the application has stopped running.</summary>
        public void CleanUp()
        {
            if (host == null) return;
            SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
            host.ButtonActivity -= OnButtonActivity;
            statusTimer.Stop();
            tray.Dispose();
        }
    }
}
