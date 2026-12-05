using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Nexonic.Core;
using Nexonic.Linux;

namespace Nexonic.App;

/// <summary>Starts the manager, the main window, the tray icon and the helpers, like the Windows app's App.</summary>
public sealed class App : Application
{
    /// <summary>Set by Program before the app starts.</summary>
    public static SingleInstance? Single { get; set; }
    public static bool StartedForInbox { get; set; }
    public static App? Instance => Current as App;

    DownloadManager? manager;
    TrayIcon? tray;
    IClassicDesktopStyleApplicationLifetime? desktop;
    public MainWindow? MainWindow { get; private set; }

    public override void Initialize()
    {
        Name = "IDM";
        Apply(this, Prefs.Load());
    }

    public static void ApplyTheme(Prefs prefs)
    {
        if (Current != null) Apply(Current, prefs);
    }

    static Avalonia.Styling.Style? fontStyle;
    static Avalonia.Styling.Styles? idmStyles;

    /// <summary>Light/dark/system, a colour scheme (through the Fluent theme's palette: accent, surfaces, text) and unified global styles.</summary>
    static void Apply(Application app, Prefs prefs)
    {
        app.RequestedThemeVariant = prefs.Variant;
        var scheme = prefs.Scheme ?? (prefs.Theme == "light"
            ? new ColorScheme { Name = "Light", Base = "light", Background = "#F5F7FA", Panel = "#FFFFFF", Text = "#181B20", Muted = "#606875", Accent = "#16A34A", Line = "#DCE1E8", Selected = "#DCFCE7" }
            : ColorScheme.BuiltIn[0]);

        static Avalonia.Media.Color C(string hex) => Avalonia.Media.Color.Parse(hex);
        static Avalonia.Media.SolidColorBrush B(string hex) => new(C(hex));

        var fluent = new FluentTheme();
        fluent.Palettes[scheme.Base == "dark" ? ThemeVariant.Dark : ThemeVariant.Light] = new ColorPaletteResources
        {
            Accent = C(scheme.Accent),
            RegionColor = C(scheme.Background),
            AltHigh = C(scheme.Panel),
            AltMedium = C(scheme.Panel),
            AltLow = C(scheme.Panel),
            BaseHigh = C(scheme.Text),
            BaseMediumHigh = C(scheme.Text),
            BaseMedium = C(scheme.Muted),
            BaseMediumLow = C(scheme.Muted),
            BaseLow = C(scheme.Line),
            ChromeLow = C(ColorScheme.Mix(scheme.Panel, scheme.Background, 0.5)),
            ChromeMediumLow = C(scheme.Panel),
            ChromeMedium = C(ColorScheme.Mix(scheme.Panel, scheme.Text, 0.06)),
            ChromeHigh = C(scheme.Line),
            ListLow = C(ColorScheme.Mix(scheme.Panel, scheme.Text, 0.05)),
            ListMedium = C(scheme.Selected),
        };
        var old = app.Styles.OfType<FluentTheme>().FirstOrDefault();
        if (old != null) app.Styles[app.Styles.IndexOf(old)] = fluent; else app.Styles.Insert(0, fluent);

        var isDark = scheme.Base == "dark";
        var cardHex = isDark ? ColorScheme.Mix(scheme.Panel, scheme.Text, 0.05) : ColorScheme.Mix(scheme.Panel, scheme.Background, 0.5);
        var cardHoverHex = isDark ? ColorScheme.Mix(scheme.Panel, scheme.Text, 0.11) : ColorScheme.Mix(scheme.Background, scheme.Text, 0.06);
        var sidebarHex = isDark ? ColorScheme.Mix(scheme.Background, scheme.Panel, 0.55) : ColorScheme.Mix(scheme.Background, scheme.Panel, 0.4);
        var inputHex = isDark ? ColorScheme.Mix(scheme.Background, scheme.Panel, 0.65) : scheme.Panel;

        app.Resources["IdmWindowBg"] = B(scheme.Background);
        app.Resources["IdmPanelBg"] = B(scheme.Panel);
        app.Resources["IdmSidebarBg"] = B(sidebarHex);
        app.Resources["IdmCardBg"] = B(cardHex);
        app.Resources["IdmCardHoverBg"] = B(cardHoverHex);
        app.Resources["IdmInputBg"] = B(inputHex);
        app.Resources["IdmBorderBrush"] = B(scheme.Line);
        app.Resources["IdmTextBrush"] = B(scheme.Text);
        app.Resources["IdmMutedBrush"] = B(scheme.Muted);
        app.Resources["IdmAccentBrush"] = B(scheme.Accent);
        app.Resources["IdmSelectedBrush"] = B(scheme.Selected);
        app.Resources["IdmMenuGradient"] = new Avalonia.Media.LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
            GradientStops =
            {
                new Avalonia.Media.GradientStop(C(scheme.Accent), 0.0),
                new Avalonia.Media.GradientStop(C(ColorScheme.Mix(scheme.Accent, scheme.Panel, 0.58)), 0.48),
                new Avalonia.Media.GradientStop(C(scheme.Panel), 0.92),
            },
        };

        if (idmStyles != null) { app.Styles.Remove(idmStyles); idmStyles = null; }
        idmStyles = BuildUnifiedStyles(scheme, cardHex, cardHoverHex, inputHex);
        app.Styles.Add(idmStyles);

        if (fontStyle != null) { app.Styles.Remove(fontStyle); fontStyle = null; }
        if (prefs.Font.Trim().Length > 0)
        {
            fontStyle = new Avalonia.Styling.Style(x => x.OfType<Window>())
            {
                Setters = { new Avalonia.Styling.Setter(Avalonia.Controls.Primitives.TemplatedControl.FontFamilyProperty, new Avalonia.Media.FontFamily(prefs.Font.Trim())) },
            };
            app.Styles.Add(fontStyle);
        }
    }

    /// <summary>Consistent dark/light styling for every window, dialog, menu, input, button and list in the app.</summary>
    static Avalonia.Styling.Styles BuildUnifiedStyles(ColorScheme scheme, string cardHex, string cardHoverHex, string inputHex)
    {
        static Avalonia.Media.SolidColorBrush B(string hex) => new(Avalonia.Media.Color.Parse(hex));
        var bg = B(scheme.Background);
        var panel = B(scheme.Panel);
        var card = B(cardHex);
        var cardHover = B(cardHoverHex);
        var input = B(inputHex);
        var line = B(scheme.Line);
        var text = B(scheme.Text);
        var muted = B(scheme.Muted);
        var accent = B(scheme.Accent);
        var selected = B(scheme.Selected);

        var styles = new Avalonia.Styling.Styles();

        styles.Add(new Style(x => x.OfType<Window>())
        {
            Setters =
            {
                new Setter(Window.BackgroundProperty, bg),
                new Setter(Window.ForegroundProperty, text),
            },
        });

        styles.Add(new Style(x => x.OfType<Button>())
        {
            Setters =
            {
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.CornerRadiusProperty, new CornerRadius(8)),
            },
        });

        styles.Add(new Style(x => x.OfType<Button>().Class("tool-pill"))
        {
            Setters =
            {
                new Setter(Button.BackgroundProperty, Avalonia.Media.Brushes.Transparent),
                new Setter(Button.BorderThicknessProperty, new Thickness(0)),
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.CornerRadiusProperty, new CornerRadius(10)),
            },
        });
        styles.Add(new Style(x => x.OfType<Button>().Class("tool-pill").Class(":pointerover"))
        {
            Setters =
            {
                new Setter(Button.BackgroundProperty, card),
            },
        });
        styles.Add(new Style(x => x.OfType<Button>().Class("tool-pill").Class(":disabled"))
        {
            Setters =
            {
                new Setter(Button.BackgroundProperty, Avalonia.Media.Brushes.Transparent),
                new Setter(Visual.OpacityProperty, 0.38),
            },
        });
        styles.Add(new Style(x => x.OfType<Button>().Class("tool-pill").Class(":disabled").Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>())
        {
            Setters =
            {
                new Setter(Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty, Avalonia.Media.Brushes.Transparent),
            },
        });

        styles.Add(new Style(x => x.OfType<Button>().Class("icon-btn"))
        {
            Setters =
            {
                new Setter(Button.BackgroundProperty, Avalonia.Media.Brushes.Transparent),
                new Setter(Button.BorderThicknessProperty, new Thickness(0)),
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.CornerRadiusProperty, new CornerRadius(6)),
                new Setter(Button.PaddingProperty, new Thickness(5)),
            },
        });
        styles.Add(new Style(x => x.OfType<Button>().Class("icon-btn").Class(":pointerover"))
        {
            Setters =
            {
                new Setter(Button.BackgroundProperty, cardHover),
            },
        });

        styles.Add(new Style(x => x.OfType<TextBox>())
        {
            Setters =
            {
                new Setter(TextBox.BackgroundProperty, input),
                new Setter(TextBox.BorderBrushProperty, line),
                new Setter(TextBox.BorderThicknessProperty, new Thickness(1)),
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.CornerRadiusProperty, new CornerRadius(8)),
            },
        });

        styles.Add(new Style(x => x.OfType<ComboBox>())
        {
            Setters =
            {
                new Setter(ComboBox.BackgroundProperty, input),
                new Setter(ComboBox.BorderBrushProperty, line),
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.CornerRadiusProperty, new CornerRadius(8)),
            },
        });

        styles.Add(new Style(x => x.OfType<ContextMenu>())
        {
            Setters =
            {
                new Setter(ContextMenu.BackgroundProperty, panel),
                new Setter(ContextMenu.BorderBrushProperty, line),
                new Setter(ContextMenu.BorderThicknessProperty, new Thickness(1)),
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.CornerRadiusProperty, new CornerRadius(10)),
                new Setter(ContextMenu.PaddingProperty, new Thickness(4)),
            },
        });

        styles.Add(new Style(x => x.OfType<MenuFlyoutPresenter>())
        {
            Setters =
            {
                new Setter(MenuFlyoutPresenter.BackgroundProperty, panel),
                new Setter(MenuFlyoutPresenter.BorderBrushProperty, line),
                new Setter(MenuFlyoutPresenter.BorderThicknessProperty, new Thickness(1)),
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.CornerRadiusProperty, new CornerRadius(10)),
                new Setter(MenuFlyoutPresenter.PaddingProperty, new Thickness(4)),
            },
        });

        styles.Add(new Style(x => x.OfType<MenuItem>())
        {
            Setters =
            {
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.CornerRadiusProperty, new CornerRadius(6)),
            },
        });

        styles.Add(new Style(x => x.OfType<ListBoxItem>())
        {
            Setters =
            {
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.CornerRadiusProperty, new CornerRadius(8)),
                new Setter(ListBoxItem.MarginProperty, new Thickness(6, 1)),
            },
        });
        styles.Add(new Style(x => x.OfType<ListBoxItem>().Class(":pointerover").Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>())
        {
            Setters =
            {
                new Setter(Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty, card),
            },
        });
        styles.Add(new Style(x => x.OfType<ListBoxItem>().Class(":selected").Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>())
        {
            Setters =
            {
                new Setter(Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty, selected),
            },
        });
        styles.Add(new Style(x => x.OfType<ListBoxItem>().Class(":selected").Class(":pointerover").Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>())
        {
            Setters =
            {
                new Setter(Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty, selected),
            },
        });

        styles.Add(new Style(x => x.OfType<ProgressBar>())
        {
            Setters =
            {
                new Setter(ProgressBar.BackgroundProperty, card),
                new Setter(ProgressBar.ForegroundProperty, accent),
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.CornerRadiusProperty, new CornerRadius(4)),
            },
        });

        styles.Add(new Style(x => x.OfType<Expander>())
        {
            Setters =
            {
                new Setter(Expander.BackgroundProperty, panel),
                new Setter(Expander.BorderBrushProperty, line),
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.CornerRadiusProperty, new CornerRadius(8)),
            },
        });

        styles.Add(new Style(x => x.OfType<TabItem>())
        {
            Setters =
            {
                new Setter(TabItem.ForegroundProperty, muted),
                new Setter(TabItem.FontSizeProperty, 13.0),
            },
        });
        styles.Add(new Style(x => x.OfType<TabItem>().Class(":selected"))
        {
            Setters =
            {
                new Setter(TabItem.ForegroundProperty, text),
            },
        });

        styles.Add(new Style(x => x.OfType<ToolTip>())
        {
            Setters =
            {
                new Setter(ToolTip.BackgroundProperty, panel),
                new Setter(ToolTip.BorderBrushProperty, line),
                new Setter(ToolTip.ForegroundProperty, text),
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.CornerRadiusProperty, new CornerRadius(6)),
            },
        });

        return styles;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d)
        {
            desktop = d;
            d.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            d.Exit += (_, _) =>
            {
                manager?.Save();
                Single?.Dispose();
            };
            // The keyring may ask to be unlocked: ask before the lists are read, without blocking the app.
            Task.Run(() => Secrets.Protector is KeyringProtector k && k.Available)
                .ContinueWith(t => Dispatcher.UIThread.Post(() => Start(t.IsCompletedSuccessfully && t.Result)));
        }
        base.OnFrameworkInitializationCompleted();
    }

    void Start(bool keyring)
    {
        Directory.CreateDirectory(AppPaths.Support);
        Task.Run(() => { try { new Integration().Install(); } catch { } });
        var m = manager = new DownloadManager(a => Dispatcher.UIThread.Post(a));
        L.Use(m.Settings.Language);
        Translate.Install();
        var window = MainWindow = new MainWindow(m);
        if (!keyring) window.ShowKeyringWarning();
        // Started by the browser helper: stay in the tray unless the user wants the window for browser downloads.
        if (!StartedForInbox || m.Settings.BringToFrontOnBrowserDownload) window.Show();
        m.DownloadDialogRequested += job => DownloadWindows.ShowInfo(m, job);
        m.TorrentRequested += source => { ShowWindow(); _ = Dialogs.Torrent(window, m, source, DownloadQueue.MainId); };
        m.ProgressRequested += row => DownloadWindows.ShowProgress(m, row);
        // The extension's Download all: Profile Batch lists the profile, then the user picks Download Now or Add to Queue.
        m.ProfileRequested += link => { ShowWindow(); _ = Dialogs.ProfileBatchWindow(window, m, link); };
        m.ShowRequested += ShowWindow;
        void Drops() => DropTarget.Update(m, ShowWindow, source => { ShowWindow(); _ = Dialogs.Torrent(window, m, source, DownloadQueue.MainId); });
        m.SettingsApplied += Drops;
        Drops();
        m.Notify += (title, body) => { if (m.Settings.Notifications) LinuxSystem.Notify(title, body, IconPath); };
        m.Finished += r =>
        {
            if (m.Settings.Notifications)
                LinuxSystem.Notify("Download finished", r.FileName + (r.ChecksumResult is { } c ? " – " + c : ""), IconPath);
            if (m.Settings.ShowCompleteDialog) Dialogs.Complete(m, r);
            foreach (var archive in LinkGrabber.ToUnpack(r, m.Rows.Select(x => x.Record), m.Settings.ExtractZips)) Unzip(archive, m.Settings.ArchivePasswords.ToList(), text =>
            {
                if (m.Settings.Notifications) LinuxSystem.Notify("Unzipped", text, IconPath);
            });
        };
        m.ClipboardLink += link => _ = window.ShowAdd(link);
        m.QuitRequested += Quit;
        // The inbox was read when the manager started; links handed over before that open now.
        m.CollectInbox();
        CreateTray(m);
        m.ApplyAutomation(f => Dispatcher.UIThread.InvokeAsync(f).GetTask());
        m.ApplyRemote();
        Single?.Listen(why => Dispatcher.UIThread.Post(() =>
        {
            m.CollectInbox();
            if (why != 'i') ShowWindow();
        }));

        var ticks = 0;
        var clipboardBusy = false;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        timer.Tick += async (_, _) =>
        {
            m.Tick();
            if (++ticks % 2 != 0 || clipboardBusy || !m.Settings.MonitorClipboard) return;
            clipboardBusy = true;
            try { m.OfferClipboard(window.Clipboard is { } c ? await c.GetTextAsync() : null); }
            catch { }
            finally { clipboardBusy = false; }
        };
        timer.Start();
        if (Environment.GetEnvironmentVariable("NDM_SHOW") is { Length: > 0 } show) { Demo.Show(show, window, m); return; }
        Updater.Start(m);
    }

    /// <summary>Unzip when finished (Downloads menu): unpacks in the background, then reports on the UI thread.</summary>
    static void Unzip(string path, IReadOnlyList<string> passwords, Action<string> done)
    {
        var name = Path.GetFileName(path);
        Task.Run(() =>
        {
            string text;
            try { text = $"{name} → {Path.GetFileName(Archives.Extract(path, passwords))}"; }
            catch (Exception e) { text = $"{name}: {e.Message}"; }
            Dispatcher.UIThread.Post(() => done(text));
        });
    }

    /// <summary>The icon file for notifications (installed with the app, or the copy in the AppImage).</summary>
    static string? IconPath
    {
        get
        {
            var local = Path.Combine(AppContext.BaseDirectory, "nexonic-download-manager.png");
            return File.Exists(local) ? local : "nexonic-download-manager";
        }
    }

    void CreateTray(DownloadManager m)
    {
        try
        {
            using var s = typeof(App).Assembly.GetManifestResourceStream("tray.png")!;
            var menu = new NativeMenu();
            void Item(string header, Action click)
            {
                var item = new NativeMenuItem { Header = L.T(header) };
                item.Click += (_, _) => click();
                menu.Items.Add(item);
            }
            Item("Show Downloads", ShowWindow);
            Item("Add URL…", async () => { if (MainWindow is { } w) await w.ShowAdd(await Ui.ClipboardLink(w)); });
            Item("Stop All", m.PauseAll);
            Item("Resume All", m.ResumeAll);
            Item("Start All Queues", () => { foreach (var q in m.Queues.Where(q => !q.IsMain).ToList()) m.StartQueue(q.Id); });
            Item("Stop All Queues", () => { foreach (var q in m.Queues.Where(q => !q.IsMain).ToList()) m.StopQueue(q.Id); });
            Item("Open Downloads Folder", () => { if (Directory.Exists(m.Settings.Folder)) LinuxSystem.Open(m.Settings.Folder); });
            var limits = new NativeMenu();
            var limitItems = new List<(NativeMenuItem Item, int KB)>();
            foreach (var kb in SpeedLimits.Presets)
            {
                var choice = new NativeMenuItem { Header = kb <= 0 ? L.T("No Limit") : SpeedLimits.Title(kb), ToggleType = NativeMenuItemToggleType.Radio, IsChecked = m.Settings.SpeedLimitKBps == kb };
                var value = kb;
                choice.Click += (_, _) =>
                {
                    var s = m.Settings;
                    s.SpeedLimitKBps = value;
                    m.ApplySettings(s);
                    foreach (var (it, k) in limitItems) it.IsChecked = k == value;
                };
                limitItems.Add((choice, kb));
                limits.Items.Add(choice);
            }
            menu.Items.Add(new NativeMenuItem { Header = L.T("Speed Limit"), Menu = limits });
            menu.Items.Add(new NativeMenuItemSeparator());
            Item("Quit", Quit);
            tray = new TrayIcon { Icon = new WindowIcon(s), ToolTipText = "IDM", Menu = menu, IsVisible = true };
            tray.Clicked += (_, _) => ShowWindow();
            TrayIcon.SetIcons(this, new TrayIcons { tray });
        }
        catch { /* no tray on this desktop: the app menu entry brings the window back */ }
    }

    public void ShowWindow()
    {
        if (MainWindow is not { } w) return;
        w.Bring();
        w.Topmost = true;   // bring the existing window to the front, then let it behave normally again
        w.Topmost = false;
    }

    public void Quit()
    {
        manager?.Save();
        MainWindow?.SavePlace();
        if (MainWindow != null) MainWindow.Quitting = true;
        if (tray != null) tray.IsVisible = false;
        desktop?.Shutdown();
    }

    /// <summary>Quits and starts the given program (the updated AppImage) once this copy has closed.</summary>
    public void Restart(string program)
    {
        try
        {
            var psi = new ProcessStartInfo("/bin/sh") { UseShellExecute = false };
            foreach (var a in new[] { "-c", "sleep 2; exec \"$0\" </dev/null >/dev/null 2>&1", program }) psi.ArgumentList.Add(a);
            Process.Start(psi);
        }
        catch { }
        Quit();
    }
}
