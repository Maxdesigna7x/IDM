using System.Collections.ObjectModel;
using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Nexonic.Core;
using Nexonic.Linux;

namespace Nexonic.App;

/// <summary>The main window: toolbar, the lists on the left, the downloads table and the details of the selected download.</summary>
public sealed class MainWindow : Window
{
    readonly DownloadManager manager;
    readonly ListBox sidebar = new() { Background = Brushes.Transparent, Padding = new Thickness(0, 2, 0, 8) };
    readonly Border sidebarContainer = new() { Width = 232, BorderThickness = new Thickness(0, 0, 1, 0) };
    readonly HashSet<string> collapsedSections;
    bool sidebarVisible = true;
    readonly ListBox list = new() { SelectionMode = SelectionMode.Multiple, Background = Brushes.Transparent, Padding = new Thickness(4, 4) };
    readonly ObservableCollection<Row> view = new();
    readonly TextBox search = new() { Watermark = "Search downloads", Width = 210, VerticalAlignment = VerticalAlignment.Center, Height = 34, VerticalContentAlignment = VerticalAlignment.Center };
    readonly TextBlock statusLeft = new() { FontSize = 12, Opacity = 0.72, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock statusRight = new() { FontSize = 12, Opacity = 0.72, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock keyringWarning = new() { FontSize = 12, Foreground = Ui.Waiting, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0), IsVisible = false };
    readonly StackPanel empty = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 420, IsVisible = false };
    readonly TextBlock emptyTitle = Ui.Title("No downloads here yet");
    readonly Border details = new() { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(16, 12), IsVisible = false };
    readonly TextBlock detailName = new() { FontWeight = FontWeight.SemiBold, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly SelectableTextBlock detailUrl = new() { FontSize = 11, Opacity = 0.65, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly SegmentBar bar = new() { Height = 10, Margin = new Thickness(0, 8) };
    readonly TextBlock detailInfo = new() { FontSize = 12, Opacity = 0.85, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock detailError = new() { FontSize = 12, Foreground = Ui.Bad, TextWrapping = TextWrapping.Wrap };
    readonly MenuItem moveMenu = new() { Header = "Move to Queue" };
    readonly MenuItem syncMenu = new() { Header = "Keep in Sync" };
    string filter = "all";
    string sortKey = "added";
    bool sortDescending = true;
    bool rebuilding;
    int ticks;

    /// <summary>Set by the app when it really quits; until then closing the window keeps downloads running in the tray.</summary>
    public bool Quitting { get; set; }

    public MainWindow(DownloadManager manager)
    {
        this.manager = manager;
        var prefs = Prefs.Load();
        sidebarVisible = prefs.SidebarVisible;
        collapsedSections = new HashSet<string>(prefs.CollapsedSections ?? new List<string> { "unfinished", "finished" }, StringComparer.Ordinal);
        HiddenColumns = new(manager.Settings.HiddenListColumns);
        Display = LoadOrder(manager.Settings.ColumnLayout);
        Title = "IDM";
        Icon = Ui.WindowIcon;
        Width = 1180;
        Height = 700;
        MinWidth = 760;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        RestorePlace();

        list.ItemsSource = view;
        list.ItemTemplate = RowTemplate;
        list.Styles.Add(new Style(x => x.OfType<ListBoxItem>())
        {
            Setters = { new Setter(ListBoxItem.PaddingProperty, new Thickness(10, 6)), new Setter(ListBoxItem.MinHeightProperty, 42.0) },
        });
        list.SelectionChanged += (_, _) => { ShowDetails(); UpdateButtons(); };
        list.DoubleTapped += (_, _) => OnDoubleClick();
        list.ContextMenu = BuildContextMenu();
        sidebar.SelectionChanged += (_, _) => OnFilter();
        search.TextChanged += (_, _) => { Refilter(); UpdateStatus(); };

        Content = BuildLayout();
        BuildSidebar();
        // Rebuild after the change has finished: rebuilding the list inside the change notification crashed the app
        // when a download was added while another one was listed (found by linux/packaging/smoke.py).
        manager.Queues.CollectionChanged += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(BuildSidebar);
        manager.Rows.CollectionChanged += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => Refilter());

        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.N, KeyModifiers.Control), Command = new Cmd(() => _ = OnAdd()) });
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F, KeyModifiers.Control), Command = new Cmd(() => search.Focus()) });
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.A, KeyModifiers.Control), Command = new Cmd(SelectAllUnlessTyping) });
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Delete), Command = new Cmd(() => { if (!Typing) _ = ConfirmRemove(Selected, toTrash: false); }) });
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F1), Command = new Cmd(() => HelpWindows.ShowHelp(this)) });
        void Shortcut(Key key, KeyModifiers mods, Action run) =>
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(key, mods), Command = new Cmd(() => { if (!Typing) run(); }) });
        Shortcut(Key.B, KeyModifiers.Control, () => SetSidebarVisible(!sidebarVisible));
        Shortcut(Key.R, KeyModifiers.Control, ResumeSelected);
        Shortcut(Key.OemPeriod, KeyModifiers.Control, StopSelected);
        Shortcut(Key.R, KeyModifiers.Control | KeyModifiers.Shift, manager.ResumeAll);
        Shortcut(Key.P, KeyModifiers.Control | KeyModifiers.Shift, manager.PauseAll);
        Shortcut(Key.O, KeyModifiers.Control, OnDoubleClick);
        Shortcut(Key.T, KeyModifiers.Control | KeyModifiers.Shift, OpenTorrents);
        Shortcut(Key.B, KeyModifiers.Control | KeyModifiers.Shift, OpenBatch);
        Shortcut(Key.G, KeyModifiers.Control | KeyModifiers.Shift, OpenGrabber);
        Shortcut(Key.I, KeyModifiers.Control | KeyModifiers.Shift, () => _ = Dialogs.Gallery(this, manager));
        Shortcut(Key.K, KeyModifiers.Control | KeyModifiers.Shift, () => _ = Dialogs.LinkGrabber(this, manager));
        Shortcut(Key.Q, KeyModifiers.Control, manager.RequestQuit);
        Shortcut(Key.L, KeyModifiers.Control | KeyModifiers.Shift, () => _ = OpenPlaylist(""));
        Shortcut(Key.L, KeyModifiers.Control, OpenLibrary);
        VideoSubtitles.Enabled = manager.Settings.VideoSubtitles;
        UpdateButtons();

        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, (_, e) => e.DragEffects = e.Data.Contains("application/x-nexonic-downloads") ? DragDropEffects.None : DragDropEffects.Copy);
        AddHandler(DragDrop.DropEvent, OnDrop);
        EnableDragToQueues();

        Closing += (_, e) =>
        {
            if (Quitting) return;
            e.Cancel = true;   // closing the window keeps the downloads running
            manager.Save();
            SavePlace();
            Hide();
        };

        Refilter();
        UpdateStatus();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        var ticks = 0;
        timer.Tick += (_, _) =>
        {
            ShowDetails(); UpdateStatus();
            ticks++;
            if (ticks % 10 == 1) manager.ApplyIdleLimit();                                   // every 5 seconds
            if (ticks % 120 == 1) _ = feeds.CheckAsync(manager.Settings.Proxy, AddFeedItem);  // feeds that are due, every minute
        };
        timer.Start();
    }

    /// <summary>Opens where it was last time, when that place is still on a screen.</summary>
    void RestorePlace()
    {
        var p = Prefs.Load();
        if (p.WindowWidth is double w && p.WindowHeight is double h && w >= MinWidth && h >= MinHeight)
        {
            Width = w;
            Height = h;
        }
        if (p.WindowX is int x && p.WindowY is int y)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = new PixelPoint(x, y);
            Opened += (_, _) => { if (Screens.ScreenFromPoint(new PixelPoint(x + 40, y + 20)) == null) Position = new PixelPoint(80, 80); };
        }
        if (p.WindowMaximized) WindowState = WindowState.Maximized;
    }

    public void SavePlace()
    {
        try
        {
            var p = Prefs.Load();
            p.WindowMaximized = WindowState == WindowState.Maximized;
            if (WindowState == WindowState.Normal)
            {
                p.WindowX = Position.X;
                p.WindowY = Position.Y;
                p.WindowWidth = Bounds.Width;
                p.WindowHeight = Bounds.Height;
            }
            p.Save();
        }
        catch { }
    }

    bool Typing => FocusManager?.GetFocusedElement() is TextBox;

    void SelectAllUnlessTyping()
    {
        if (Typing) { if (FocusManager?.GetFocusedElement() is TextBox t) t.SelectAll(); return; }
        list.SelectAll();
    }

    /// <summary>Shows that secrets cannot be saved because no keyring answered (never silently).</summary>
    public void ShowKeyringWarning()
    {
        keyringWarning.Text = "⚠ No keyring: passwords and cookies are not saved";
        ToolTip.SetTip(keyringWarning,
            "No Secret Service keyring (GNOME Keyring, KWallet…) answered, or it is locked. Passwords, proxy passwords and browser " +
            "cookies work until the app closes but are never written to disk unencrypted. Install or unlock a keyring " +
            "(for example gnome-keyring and libsecret-tools) and restart the app.");
        keyringWarning.IsVisible = true;
    }

    // ---- layout ----

    sealed record ToolEntry(Button Button, string Icon, string Caption, Action Click, Control? LeadingDivider = null);
    readonly StackPanel toolbar = new() { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
    readonly List<ToolEntry> toolEntries = new();
    readonly Button overflowButton = new() { IsVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };
    readonly Button sidebarToggleButton = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    DockPanel? topBar;
    Border? topBarBorder;
    Button? resumeButton, stopButton, deleteButton;
    readonly MenuItem showSidebarItem = new() { Header = "Show _Sidebar", ToggleType = MenuItemToggleType.CheckBox };
    readonly MenuItem showToolbarItem = new() { Header = "Show _Toolbar Buttons", ToggleType = MenuItemToggleType.CheckBox };
    readonly MenuItem showNamesItem = new() { Header = "Show Button _Names", ToggleType = MenuItemToggleType.CheckBox };
    readonly MenuItem unzipItem = new() { Header = "_Unpack Finished Archives (.zip, .7z, .rar, .tar)", ToggleType = MenuItemToggleType.CheckBox };
    readonly MenuItem subtitlesItem = new() { Header = "Save Su_btitles With Videos", ToggleType = MenuItemToggleType.CheckBox };

    void OpenLibrary() => Dialogs.MediaLibraryWindow(this, manager);

    /// <summary>Profile Batch: every video of a profile, channel, playlist or page, downloaded in its own queue.</summary>
    async Task OpenPlaylist(string link)
    {
        Bring();
        await Dialogs.ProfileBatchWindow(this, manager, link);
    }

    void OpenTorrents() => _ = Dialogs.TorrentManager(this, manager, CurrentQueue);
    void OpenGrabber() => _ = Dialogs.Grabber(this, manager, CurrentQueue);
    readonly FeedRunner feeds = new();

    /// <summary>A new feed item: files and videos are added and started; torrents too when torrents are on.</summary>
    async Task AddFeedItem(FeedSubscription feed, FeedItem item)
    {
        var folder = feed.Folder.Length > 0 ? feed.Folder : manager.Settings.Folder;
        if (SmartDownload.Detect(item.Link) == DownloadEngine.Torrent)
        {
            if (TorrentRuntime.Unavailable(manager.Settings) is { } reason) throw new InvalidOperationException(reason);
            var metadata = await TorrentRuntime.PreviewAsync(item.Link, default, manager.Settings.Proxy);
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => manager.AddTorrent(item.Link, metadata, new AddOptions { Folder = folder, Start = true }));
        }
        else await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => manager.AddLinks(item.Link, new AddOptions { Folder = folder, Start = true }));
    }

    void OpenBatch() => _ = Dialogs.Batch(this, manager, CurrentQueue);

    async void OpenMetalink()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "Open Metalink File", AllowMultiple = false,
            FileTypeFilter = new[] { new Avalonia.Platform.Storage.FilePickerFileType("Metalink") { Patterns = new[] { "*.meta4", "*.metalink" } } },
        });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path) return;
        var n = new FileInfo(path).Length <= 4_000_000 ? manager.AddMetalink(await File.ReadAllTextAsync(path), new AddOptions { QueueId = CurrentQueue }) : 0;
        if (n == 0) await Ui.Message(this, "Open Metalink File", "This file has no downloads in it, or it is not a Metalink file.");
    }
    async void ImportList()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "Import Download List", AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new Avalonia.Platform.Storage.FilePickerFileType("Download lists") { Patterns = new[] { "*.ef2", "*.txt", "*.json", "*.html", "*.htm", "*.lst" } },
                new Avalonia.Platform.Storage.FilePickerFileType("All files") { Patterns = new[] { "*" } },
            },
        });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path) return;
        var (added, skipped) = new FileInfo(path).Length <= DownloadLists.MaxBytes
            ? manager.AddImported(await File.ReadAllTextAsync(path), new AddOptions { QueueId = CurrentQueue, Start = false }) : (0, 0);
        await Ui.Message(this, "Import Download List", added == 0 && skipped == 0 ? "No downloads were found in this file."
            : $"{added} download{(added == 1 ? "" : "s")} added to the queue (not started)." + (skipped > 0 ? $" {skipped} skipped: already in your list or not a web link." : ""));
    }
    void ResumeSelected() { foreach (var r in Selected) manager.Resume(r); }
    void StopSelected() { foreach (var r in Selected) manager.Pause(r); }
    async Task OpenOptions() { await Dialogs.Options(this, manager); BuildSidebar(); }

    void StartQueue() { manager.StartQueue(CurrentQueue); BuildSidebar(); }
    void StopQueue() { manager.StopQueue(CurrentQueue); BuildSidebar(); }

    /// <summary>Menus: Tasks, Downloads, View and Help. Each item does the same as its toolbar button.</summary>
    Menu BuildMenu()
    {
        MenuItem Item(string header, Action run, string? keys = null)
        {
            var item = new MenuItem { Header = header };
            if (keys != null) item.InputGesture = KeyGesture.Parse(keys);
            item.Click += (_, _) => run();
            return item;
        }
        MenuItem Group(string header, params Control[] items)
        {
            var g = new MenuItem { Header = header };
            foreach (var i in items) g.Items.Add(i);
            return g;
        }
        Separator Line() => new();
        showSidebarItem.InputGesture = KeyGesture.Parse("Ctrl+B");
        showSidebarItem.Click += (_, _) => SetSidebarVisible(!sidebarVisible);
        showToolbarItem.Click += (_, _) => { manager.Settings.ShowToolbar = !manager.Settings.ShowToolbar; manager.ApplySettings(manager.Settings); ApplyToolbar(); };
        showNamesItem.Click += (_, _) => { manager.Settings.ToolbarText = !manager.Settings.ToolbarText; manager.ApplySettings(manager.Settings); ApplyToolbar(); };
        ToolTip.SetTip(unzipItem, "Unpack each finished .zip download into a folder next to it");
        unzipItem.Click += (_, _) => { manager.Settings.ExtractZips = !manager.Settings.ExtractZips; manager.ApplySettings(manager.Settings); ApplyToolbar(); };
        ToolTip.SetTip(subtitlesItem, "Videos keep subtitles in your language and English when the site has them");
        subtitlesItem.Click += (_, _) =>
        {
            manager.Settings.VideoSubtitles = VideoSubtitles.Enabled = !manager.Settings.VideoSubtitles;
            manager.ApplySettings(manager.Settings);
            ApplyToolbar();
        };
        var menu = new Menu { Background = Brushes.Transparent, Padding = new Thickness(10, 4) };
        menu.Styles.Add(new Style(x => x.OfType<Menu>().Child().OfType<MenuItem>())
        {
            Setters =
            {
                new Setter(MenuItem.FontWeightProperty, FontWeight.Normal),
                new Setter(MenuItem.FontSizeProperty, 13.0),
            },
        });
        menu.Items.Add(Group("_Tasks",
            Item("_Add URL…", () => _ = OnAdd(), "Ctrl+N"),
            Item("Add _Torrent…", OpenTorrents, "Ctrl+Shift+T"),
            Item("Add _Batch Download…", OpenBatch, "Ctrl+Shift+B"),
            Item("_Import Download List…", ImportList),
            Item("Open _Metalink File…", OpenMetalink),
            Item("Site _Grabber…", OpenGrabber, "Ctrl+Shift+G"),
            Item("_Link Grabber…", () => _ = Dialogs.LinkGrabber(this, manager), "Ctrl+Shift+K"),
            Item("Download _Images from Page…", () => _ = Dialogs.Gallery(this, manager), "Ctrl+Shift+I"),
            Item("_Profile Batch (profile, channel or playlist)…", () => _ = OpenPlaylist(""), "Ctrl+Shift+L"),
            Item("_RSS Feeds…", () => _ = Dialogs.Feeds(this, manager, feeds, AddFeedItem)),
            Line(),
            Item("_Options…", () => _ = OpenOptions()),
            Line(),
            Item("_Quit", manager.RequestQuit, "Ctrl+Q")));
        menu.Items.Add(Group("_Downloads",
            Item("_Resume", ResumeSelected, "Ctrl+R"),
            Item("_Stop", StopSelected, "Ctrl+OemPeriod"),
            Line(),
            Item("Resume _All", manager.ResumeAll, "Ctrl+Shift+R"),
            Item("Stop A_ll", manager.PauseAll, "Ctrl+Shift+P"),
            Line(),
            Item("_Open", OnDoubleClick, "Ctrl+O"),
            Line(),
            Item("_Delete…", () => _ = ConfirmRemove(Selected, toTrash: false)),
            Item("Delete _Completed…", () => _ = OnClear()),
            Line(),
            unzipItem,
            Item("_Archive Passwords…", () => _ = Dialogs.ArchivePasswords(this, manager)),
            subtitlesItem,
            Item("_Media Library…", OpenLibrary, "Ctrl+L"),
            Line(),
            Item("S_cheduler…", () => _ = OnScheduler()),
            Item("Start _Queue", StartQueue),
            Item("Stop Q_ueue", StopQueue)));
        menu.Items.Add(Group("_View", showSidebarItem, showToolbarItem, showNamesItem, Line(), ColumnsMenu()));
        menu.Items.Add(Group("_Help",
            Item("_Help", () => HelpWindows.ShowHelp(this), "F1"),
            Item("Network _Diagnostics…", () => _ = Dialogs.Diagnostics(this, manager, One?.Record.Url)),
            Item("_Crash Reports", () => { Directory.CreateDirectory(CrashReports.Folder); LinuxSystem.Open(CrashReports.Folder); }),
            Item("Support the Project", () => LinuxSystem.Open(HelpWindows.Support)),
            Item("_About IDM", () => _ = HelpWindows.ShowAbout(this))));
        return menu;
    }

    /// <summary>Shows or hides the left categories sidebar and updates the centered divider handle (&lt; / &gt;).</summary>
    void SetSidebarVisible(bool visible, bool save = true)
    {
        sidebarVisible = visible;
        sidebarContainer.IsVisible = visible;
        showSidebarItem.IsChecked = visible;
        sidebarToggleButton.Content = Ui.StrokeIcon(visible ? Ui.MinimalIcons.ChevronLeft : Ui.MinimalIcons.ChevronRight, 12, null, 1.8);
        ToolTip.SetTip(sidebarToggleButton, visible ? "Hide Sidebar (Ctrl+B)" : "Show Sidebar (Ctrl+B)");
        AutomationProperties.SetName(sidebarToggleButton, visible ? "Hide Sidebar" : "Show Sidebar");
        if (!save) return;
        try
        {
            var p = Prefs.Load();
            p.SidebarVisible = visible;
            p.Save();
        }
        catch { }
    }

    /// <summary>View menu: show or hide the toolbar buttons and their names (saved with the settings).</summary>
    void ApplyToolbar()
    {
        var showToolbar = manager.Settings.ShowToolbar;
        var showNames = manager.Settings.ToolbarText;
        toolbar.IsVisible = showToolbar;
        if (!showToolbar) overflowButton.IsVisible = false;
        showToolbarItem.IsChecked = showToolbar;
        showNamesItem.IsChecked = showNames;
        showNamesItem.IsEnabled = showToolbar;
        unzipItem.IsChecked = manager.Settings.ExtractZips;
        subtitlesItem.IsChecked = manager.Settings.VideoSubtitles;
        foreach (var entry in toolEntries)
            if (entry.Button.Content is StackPanel p && p.Children.Count > 1) p.Children[1].IsVisible = showNames;
        UpdateToolbarOverflow();
    }

    /// <summary>Keeps toolbar buttons strictly on a single horizontal row; buttons that don't fit move into the overflow menu.</summary>
    void UpdateToolbarOverflow()
    {
        if (topBar == null || !manager.Settings.ShowToolbar) return;
        var totalWidth = topBar.Bounds.Width;
        if (totalWidth <= 0) return;

        const double itemSlotWidth = 70.0;
        const double dividerSlotWidth = 14.0;
        const double searchReserve = 264.0;
        const double overflowReserve = 44.0;
        var available = totalWidth - searchReserve - 20.0;

        double totalNeeded = 0;
        foreach (var e in toolEntries) totalNeeded += itemSlotWidth + (e.LeadingDivider != null ? dividerSlotWidth : 0);

        int visibleCount;
        if (totalNeeded <= available)
        {
            visibleCount = toolEntries.Count;
        }
        else
        {
            var budget = available - overflowReserve;
            double used = 0;
            visibleCount = 0;
            for (var i = 0; i < toolEntries.Count; i++)
            {
                var w = itemSlotWidth + (toolEntries[i].LeadingDivider != null ? dividerSlotWidth : 0);
                if (visibleCount > 0 && used + w > budget) break;
                used += w;
                visibleCount++;
            }
            if (visibleCount < 1) visibleCount = 1;
        }

        for (var i = 0; i < toolEntries.Count; i++)
        {
            var show = i < visibleCount;
            toolEntries[i].Button.IsVisible = show;
            if (toolEntries[i].LeadingDivider is { } div) div.IsVisible = show;
        }

        overflowButton.IsVisible = visibleCount < toolEntries.Count;
    }

    void ShowOverflowMenu()
    {
        var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var entry in toolEntries.Where(e => !e.Button.IsVisible))
        {
            var mi = new MenuItem
            {
                Header = L.T(entry.Caption),
                Icon = Ui.StrokeIcon(entry.Icon, 15),
                IsEnabled = entry.Button.IsEnabled,
            };
            mi.Click += (_, _) => entry.Click();
            flyout.Items.Add(mi);
        }
        if (flyout.Items.Count > 0) flyout.ShowAt(overflowButton);
    }

    /// <summary>Resume, Stop and Delete work on the selection, so they are greyed out without one.</summary>
    void UpdateButtons()
    {
        var any = list.SelectedItems?.Count > 0;
        foreach (var b in new[] { resumeButton, stopButton, deleteButton }) if (b != null) b.IsEnabled = any;
    }

    Control BuildLayout()
    {
        var root = new DockPanel();

        toolbar.Margin = new Thickness(10, 8, 4, 8);
        toolbar.VerticalAlignment = VerticalAlignment.Center;
        Control? pendingDivider = null;
        void Gap()
        {
            var sep = new Border { Width = 1, Height = 28, Margin = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center };
            sep.Bind(Border.BackgroundProperty, sep.GetResourceObservable("IdmBorderBrush"));
            toolbar.Children.Add(sep);
            pendingDivider = sep;
        }
        Button Tool(string icon, string caption, string tip, Action click)
        {
            var glyph = Ui.StrokeIcon(icon, 18, null, 1.5);
            glyph.Opacity = 0.88;
            var label = new TextBlock
            {
                Text = caption,
                FontSize = 11,
                Opacity = 0.72,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 64,
            };
            var b = new Button
            {
                Padding = new Thickness(4, 7),
                Width = 68,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Cursor = new Cursor(StandardCursorType.Hand),
                Content = new StackPanel
                {
                    Spacing = 6,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Children = { glyph, label },
                },
            };
            b.Classes.Add("tool-pill");
            ToolTip.SetTip(b, tip);
            // Screen readers announce the button's name and what it does, also when the names under the icons are hidden.
            AutomationProperties.SetName(b, caption);
            AutomationProperties.SetHelpText(b, tip);
            b.Click += (_, _) => click();
            toolbar.Children.Add(b);
            toolEntries.Add(new ToolEntry(b, icon, caption, click, pendingDivider));
            pendingDivider = null;
            return b;
        }

        Tool(Ui.MinimalIcons.Link, "Add URL", "Add one or more links (Ctrl+N)", () => _ = OnAdd());
        resumeButton = Tool(Ui.MinimalIcons.Play, "Resume", "Resume the selected downloads (Ctrl+R)", ResumeSelected);
        stopButton = Tool(Ui.MinimalIcons.Stop, "Stop", "Stop the selected downloads (Ctrl+.)", StopSelected);
        Tool(Ui.MinimalIcons.StopAll, "Stop All", "Stop every download (Ctrl+Shift+P)", manager.PauseAll);
        deleteButton = Tool(Ui.MinimalIcons.Delete, "Delete", "Remove the selected downloads from the list", () => _ = ConfirmRemove(Selected, toTrash: false));
        Tool(Ui.MinimalIcons.Trash, "Delete Completed", "Remove finished downloads from the list", () => _ = OnClear());
        Gap();
        Tool(Ui.MinimalIcons.Options, "Options", "Options", () => _ = OpenOptions());
        Tool(Ui.MinimalIcons.Scheduler, "Scheduler", "Queues and timetables", () => _ = OnScheduler());
        Tool(Ui.MinimalIcons.StartQueue, "Start Queue", "Start the selected queue", StartQueue);
        Tool(Ui.MinimalIcons.StopQueue, "Stop Queue", "Stop the selected queue", StopQueue);
        Tool(Ui.MinimalIcons.Grabber, "Grabber", "Download files from a website section (Ctrl+Shift+G)", OpenGrabber);
        Tool(Ui.MinimalIcons.ProfileBatch, "Profile Batch", "Every video of a profile, channel, playlist or page (Ctrl+Shift+L)", () => _ = OpenPlaylist(""));
        Tool(Ui.MinimalIcons.Torrent, "Torrents", "Torrent Manager: add a .torrent file, torrent link or magnet (Ctrl+Shift+T)", OpenTorrents);
        Tool(Ui.MinimalIcons.SelectAll, "Select All", "Select every download in this list (click again to deselect)", ToggleSelectAll);
        Tool(Ui.MinimalIcons.Batch, "Batch", "Download a numbered series of files (Ctrl+Shift+B)", OpenBatch);

        var overflowGlyph = Ui.StrokeIcon(Ui.MinimalIcons.More, 18);
        overflowGlyph.Opacity = 0.78;
        overflowButton.Content = overflowGlyph;
        overflowButton.Padding = new Thickness(8, 8);
        overflowButton.Cursor = new Cursor(StandardCursorType.Hand);
        overflowButton.Classes.Add("tool-pill");
        ToolTip.SetTip(overflowButton, "More tools");
        AutomationProperties.SetName(overflowButton, "More tools");
        overflowButton.Click += (_, _) => ShowOverflowMenu();

        var searchDivider = new Border { Width = 1, Height = 26, Margin = new Thickness(4, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        searchDivider.Bind(Border.BackgroundProperty, searchDivider.GetResourceObservable("IdmBorderBrush"));

        var top = topBar = new DockPanel { LastChildFill = true };
        var searchBox = new DockPanel { Margin = new Thickness(2, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
        var searchIcon = Ui.StrokeIcon(Ui.MinimalIcons.Search, 15);
        searchIcon.Margin = new Thickness(0, 0, 8, 0);
        searchIcon.Opacity = 0.55;
        DockPanel.SetDock(searchDivider, Dock.Left);
        DockPanel.SetDock(searchIcon, Dock.Left);
        searchBox.Children.Add(searchDivider);
        searchBox.Children.Add(searchIcon);
        searchBox.Children.Add(search);
        ToolTip.SetTip(search, "Search by file name or link (Ctrl+F)");
        AutomationProperties.SetName(search, "Search downloads");
        DockPanel.SetDock(searchBox, Dock.Right);
        DockPanel.SetDock(overflowButton, Dock.Right);
        top.Children.Add(searchBox);
        top.Children.Add(overflowButton);
        top.Children.Add(toolbar);
        top.SizeChanged += (_, _) => UpdateToolbarOverflow();

        var menu = BuildMenu();
        var menuBar = new Border { Child = menu, BorderThickness = new Thickness(0, 0, 0, 1) };
        menuBar.Bind(Border.BackgroundProperty, menuBar.GetResourceObservable("IdmPanelBg"));
        menuBar.Bind(Border.BorderBrushProperty, menuBar.GetResourceObservable("IdmBorderBrush"));
        DockPanel.SetDock(menuBar, Dock.Top);
        root.Children.Add(menuBar);

        var topBorder = topBarBorder = new Border { Child = top, BorderThickness = new Thickness(0, 0, 0, 1) };
        topBorder.Bind(Border.BackgroundProperty, topBorder.GetResourceObservable("IdmPanelBg"));
        topBorder.Bind(Border.BorderBrushProperty, topBorder.GetResourceObservable("IdmBorderBrush"));
        DockPanel.SetDock(topBorder, Dock.Top);
        root.Children.Add(topBorder);
        ApplyToolbar();

        var status = new DockPanel { Margin = new Thickness(14, 6) };
        DockPanel.SetDock(statusRight, Dock.Right);
        DockPanel.SetDock(keyringWarning, Dock.Right);
        status.Children.Add(statusRight);
        status.Children.Add(keyringWarning);
        status.Children.Add(statusLeft);
        var statusBorder = new Border { Child = status, BorderThickness = new Thickness(0, 1, 0, 0) };
        statusBorder.Bind(Border.BackgroundProperty, statusBorder.GetResourceObservable("IdmPanelBg"));
        statusBorder.Bind(Border.BorderBrushProperty, statusBorder.GetResourceObservable("IdmBorderBrush"));
        DockPanel.SetDock(statusBorder, Dock.Bottom);
        root.Children.Add(statusBorder);

        var sidebarHeader = new DockPanel { Margin = new Thickness(14, 12, 10, 8) };
        sidebarHeader.Children.Add(new TextBlock
        {
            Text = "Categories",
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Opacity = 0.85,
            VerticalAlignment = VerticalAlignment.Center,
        });
        var sidebarLayout = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(sidebarHeader, Dock.Top);
        sidebarLayout.Children.Add(sidebarHeader);
        sidebarLayout.Children.Add(sidebar);
        sidebarContainer.BorderThickness = new Thickness(0);
        sidebarContainer.Child = sidebarLayout;
        sidebarContainer.Bind(Border.BackgroundProperty, sidebarContainer.GetResourceObservable("IdmSidebarBg"));

        // Centered < / > handle directly on the vertical divider between the sidebar and the main area.
        var dividerLine = new Border { Width = 1, HorizontalAlignment = HorizontalAlignment.Center };
        dividerLine.Bind(Border.BackgroundProperty, dividerLine.GetResourceObservable("IdmBorderBrush"));

        sidebarToggleButton.Width = 16;
        sidebarToggleButton.Height = 44;
        sidebarToggleButton.Padding = new Thickness(0);
        sidebarToggleButton.CornerRadius = new CornerRadius(6);
        sidebarToggleButton.BorderThickness = new Thickness(1);
        sidebarToggleButton.Cursor = new Cursor(StandardCursorType.Hand);
        sidebarToggleButton.Bind(Button.BackgroundProperty, sidebarToggleButton.GetResourceObservable("IdmPanelBg"));
        sidebarToggleButton.Bind(Button.BorderBrushProperty, sidebarToggleButton.GetResourceObservable("IdmBorderBrush"));
        sidebarToggleButton.Click += (_, _) => SetSidebarVisible(!sidebarVisible);

        var dividerRail = new Grid { Width = 16, Background = Brushes.Transparent };
        dividerRail.Children.Add(dividerLine);
        dividerRail.Children.Add(sidebarToggleButton);

        DockPanel.SetDock(sidebarContainer, Dock.Left);
        DockPanel.SetDock(dividerRail, Dock.Left);
        root.Children.Add(sidebarContainer);
        root.Children.Add(dividerRail);
        SetSidebarVisible(sidebarVisible, save: false);

        var center = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        var header = HeaderRow();
        center.Children.Add(header);
        Grid.SetRow(list, 1);
        center.Children.Add(list);

        var emptyIconWrap = new Border
        {
            Width = 72,
            Height = 72,
            CornerRadius = new CornerRadius(18),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = Ui.StrokeIcon(Ui.MinimalIcons.Torrent, 34, null, 1.5),
        };
        emptyIconWrap.Bind(Border.BackgroundProperty, emptyIconWrap.GetResourceObservable("IdmCardBg"));
        emptyIconWrap.Bind(Border.BorderBrushProperty, emptyIconWrap.GetResourceObservable("IdmBorderBrush"));
        empty.Children.Add(emptyIconWrap);
        emptyTitle.HorizontalAlignment = HorizontalAlignment.Center;
        emptyTitle.Margin = new Thickness(0, 14, 0, 6);
        empty.Children.Add(emptyTitle);
        var hint = Ui.Muted("Click Add URL, paste a link, drop one on this window, or download from your browser with the extension.");
        hint.TextAlignment = TextAlignment.Center;
        empty.Children.Add(hint);
        var addButton = Ui.Button("Add URL", () => _ = OnAdd(), isDefault: false);
        addButton.Classes.Add("accent");
        addButton.HorizontalAlignment = HorizontalAlignment.Center;
        addButton.Margin = new Thickness(0, 14, 0, 0);
        empty.Children.Add(addButton);
        Grid.SetRow(empty, 1);
        center.Children.Add(empty);

        details.Bind(Border.BackgroundProperty, details.GetResourceObservable("IdmPanelBg"));
        details.Bind(Border.BorderBrushProperty, details.GetResourceObservable("IdmBorderBrush"));
        details.Child = new StackPanel { Children = { detailName, detailUrl, bar, detailInfo, detailError } };
        Grid.SetRow(details, 2);
        center.Children.Add(details);
        root.Children.Add(center);
        Opened += (_, _) => Dispatcher.UIThread.Post(UpdateToolbarOverflow);
        return root;
    }

    // ---- table ----

    static readonly (string Title, string Key, string Width)[] Headers =
    {
        ("File Name", "name", "*"), ("Size", "size", "90"), ("Progress", "progress", "120"), ("Speed", "speed", "96"), ("Time Left", "left", "84"),
        ("Status", "status", "140"), ("Queue", "queue", "110"), ("Added", "added", "150"), ("Finished", "finished", "150"),
        ("Folder", "folder", "180"), ("Can Resume", "resume", "96"), ("Seeds/Peers", "peers", "90"), ("Share Ratio", "ratio", "86"),
        ("Uploaded", "uploaded", "90"),
    };

    /// <summary>Columns turned off under View → Columns (they get no width).</summary>
    internal static HashSet<string> HiddenColumns = new(ListColumns.HiddenByDefault);
    static string Columns => string.Join(",", Enumerable.Range(0, Headers.Length)
        .Select(pos => Headers[Array.IndexOf(Display, pos)]).Select(h => HiddenColumns.Contains(h.Key) ? "0" : h.Width));

    /// <summary>Where each column is shown: Display[column] = place from the left. The file name always stays first.</summary>
    internal static int[] Display = Enumerable.Range(0, Headers.Length).ToArray();

    /// <summary>The saved order (same setting as the Windows app), or the default when it doesn't fit these columns.</summary>
    static int[] LoadOrder(string? saved)
    {
        var parsed = ColumnLayout.Parse(saved);
        var order = Enumerable.Range(0, Headers.Length).Select(i => parsed.TryGetValue(i.ToString(), out var v) ? v.Index : -1).ToArray();
        return parsed.Count == Headers.Length && order[0] == 0 && order.OrderBy(x => x).SequenceEqual(Enumerable.Range(0, Headers.Length))
            ? order : Enumerable.Range(0, Headers.Length).ToArray();
    }

    /// <summary>Moves a column one place left (-1) or right (+1), or back to the default order (0), and saves it.</summary>
    void MoveColumn(int column, int step)
    {
        if (step == 0) Display = Enumerable.Range(0, Headers.Length).ToArray();
        else
        {
            var target = Display[column] + step;
            if (column == 0 || target < 1 || target >= Headers.Length) return;
            var other = Array.IndexOf(Display, target);
            (Display[column], Display[other]) = (target, Display[column]);
        }
        manager.Settings.ColumnLayout = ColumnLayout.Format(Headers.Select((_, i) => (i.ToString(), Display[i], 0.0)));
        manager.ApplySettings(manager.Settings);
        headerBox.Child = HeaderGrid();
        Refilter(force: true);
    }

    readonly Border headerBox = new() { BorderThickness = new Thickness(0, 0, 0, 1) };

    Control HeaderRow()
    {
        headerBox.Bind(Border.BorderBrushProperty, headerBox.GetResourceObservable("IdmBorderBrush"));
        headerBox.Child = HeaderGrid();
        return headerBox;
    }

    Grid HeaderGrid()
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions(Columns), Margin = new Thickness(14, 2) };
        for (var i = 0; i < Headers.Length; i++)
        {
            var (title, key, _) = Headers[i];
            var b = new Button
            {
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(6, 8),
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                Content = new TextBlock { Text = title + (sortKey == key ? (sortDescending ? "  ▾" : "  ▴") : ""), FontSize = 12, FontWeight = FontWeight.Medium, Opacity = 0.65 },
            };
            ToolTip.SetTip(b, "Sort by " + title.ToLowerInvariant());
            b.Click += (_, _) =>
            {
                if (sortKey == key) sortDescending = !sortDescending;
                else { sortKey = key; sortDescending = key is "added" or "finished" or "size" or "progress" or "speed"; }
                foreach (var (child, idx) in g.Children.OfType<Button>().Select((c, n) => (c, n)))
                    if (child.Content is TextBlock tb) tb.Text = Headers[idx].Title + (sortKey == Headers[idx].Key ? (sortDescending ? "  ▾" : "  ▴") : "");
                Refilter(force: true);
            };
            Grid.SetColumn(b, Display[i]);
            b.IsVisible = !HiddenColumns.Contains(key);
            if (i > 0)
            {
                // Right-click a column title to move it (the file name stays first).
                var column = i;
                b.ContextMenu = new ContextMenu
                {
                    ItemsSource = new[]
                    {
                        HeaderItem("Move Column Left", () => MoveColumn(column, -1)),
                        HeaderItem("Move Column Right", () => MoveColumn(column, 1)),
                        HeaderItem("Reset Column Order", () => MoveColumn(column, 0)),
                    },
                };
            }
            g.Children.Add(b);
        }
        return g;
    }

    static MenuItem HeaderItem(string header, Action click)
    {
        var m = new MenuItem { Header = header };
        m.Click += (_, _) => click();
        return m;
    }

    /// <summary>View → Columns: the list's extra columns, on or off (saved with the settings).</summary>
    MenuItem ColumnsMenu()
    {
        var menu = new MenuItem { Header = "_Columns" };
        foreach (var (key, title) in ListColumns.Optional)
        {
            var item = new MenuItem { Header = title, ToggleType = MenuItemToggleType.CheckBox, IsChecked = !HiddenColumns.Contains(key) };
            item.Click += (_, _) =>
            {
                if (!HiddenColumns.Remove(key)) HiddenColumns.Add(key);
                item.IsChecked = !HiddenColumns.Contains(key);
                manager.Settings.HiddenListColumns = HiddenColumns.ToList();
                manager.ApplySettings(manager.Settings);
                headerBox.Child = HeaderGrid();
                Refilter(force: true);
            };
            menu.Items.Add(item);
        }
        return menu;
    }

    /// <summary>One row of the table; it updates itself when the download changes.</summary>
    internal static readonly FuncDataTemplate<Row> RowTemplate = new((row, _) => RowView(row), supportsRecycling: false);

    static Control? RowView(Row? row)
    {
        // Avalonia builds the template with null when clearing a recycled item container.
        if (row is null) return null;
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions(Columns), Background = Brushes.Transparent };
        var nameCell = new DockPanel { Margin = new Thickness(0, 0, 6, 0) };
        var badge = Ui.FileBadge(row.Name, 30);
        badge.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(badge, Dock.Left);
        var name = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, FontSize = 13 };
        nameCell.Children.Add(badge);
        nameCell.Children.Add(name);
        TextBlock Cell(int column)
        {
            var t = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(6, 0), FontSize = 12.5, Opacity = 0.85 };
            Grid.SetColumn(t, Display[column]);
            g.Children.Add(t);
            return t;
        }
        Grid.SetColumn(nameCell, Display[0]);
        g.Children.Add(nameCell);
        var size = Cell(1);
        var progress = new ProgressBar { Minimum = 0, Maximum = 100, Height = 6, MinHeight = 6, Margin = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(progress, Display[2]);
        g.Children.Add(progress);
        var speed = Cell(3);
        var left = Cell(4);
        var statusPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center };
        var dot = new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        var statusText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5, Opacity = 0.85 };
        statusPanel.Children.Add(dot);
        statusPanel.Children.Add(statusText);
        Grid.SetColumn(statusPanel, Display[5]);
        g.Children.Add(statusPanel);
        var queue = Cell(6);
        var added = Cell(7);
        var finished = Cell(8);
        var folder = Cell(9);
        var resume = Cell(10);
        var peers = Cell(11);
        var ratio = Cell(12);
        var uploaded = Cell(13);
        foreach (var c in g.Children)
            if (Array.IndexOf(Display, Grid.GetColumn(c)) is var i && i > 0 && HiddenColumns.Contains(Headers[i].Key)) c.IsVisible = false;
        string lastName = "";
        void Update()
        {
            if (row.Name != lastName)
            {
                lastName = row.Name;
                name.Text = row.Name;
                ToolTip.SetTip(name, row.Record.Url);
                var b = Ui.FileBadge(row.Name, 30);
                b.Margin = badge.Margin;
                DockPanel.SetDock(b, Dock.Left);
                nameCell.Children[0] = b;
            }
            size.Text = row.Size;
            progress.Value = row.Percent;
            progress.Foreground = Ui.Brush(row.StatusColor);
            progress.IsIndeterminate = row.PreparingVideo;
            speed.Text = row.Speed;
            left.Text = row.TimeLeft;
            statusText.Text = row.Status;
            dot.Background = Ui.Brush(row.StatusColor);
            queue.Text = row.Queue;
            added.Text = row.Added;
            finished.Text = row.Finished;
            folder.Text = row.SaveFolder;
            resume.Text = row.CanResume;
            peers.Text = row.Peers;
            ratio.Text = row.Ratio;
            uploaded.Text = row.Uploaded;
        }
        Update();
        void Changed(object? s, System.ComponentModel.PropertyChangedEventArgs e) => Update();
        g.AttachedToVisualTree += (_, _) => { row.PropertyChanged -= Changed; row.PropertyChanged += Changed; Update(); };
        g.DetachedFromVisualTree += (_, _) => row.PropertyChanged -= Changed;
        return g;
    }

    // ---- sidebar ----

    readonly Dictionary<string, TextBlock> sidebarCounts = new();

    void ToggleSection(string section)
    {
        if (!collapsedSections.Add(section)) collapsedSections.Remove(section);
        try
        {
            var p = Prefs.Load();
            p.CollapsedSections = collapsedSections.ToList();
            p.Save();
        }
        catch { }
        BuildSidebar();
    }

    static (string Icon, string Color) CategoryVisual(string categoryName) => categoryName switch
    {
        nameof(FileCategory.Compressed) => (Ui.MinimalIcons.Archive, "#818CF8"),
        nameof(FileCategory.Documents) => (Ui.MinimalIcons.FileText, "#F59E0B"),
        nameof(FileCategory.Music) => (Ui.MinimalIcons.Music, "#38BDF8"),
        nameof(FileCategory.Video) => (Ui.MinimalIcons.Film, "#A855F7"),
        nameof(FileCategory.Programs) => (Ui.MinimalIcons.Cpu, "#F43F5E"),
        nameof(FileCategory.Images) => (Ui.MinimalIcons.Image, "#22C55E"),
        nameof(FileCategory.Models) => (Ui.MinimalIcons.Sparkles, "#C084FC"),
        _ => (Ui.MinimalIcons.Box, "#94A3B8"),
    };

    public void BuildSidebar()
    {
        rebuilding = true;
        sidebar.Items.Clear();
        sidebarCounts.Clear();

        void SectionHeader(string text, string sectionKey, string iconPath)
        {
            var expanded = !collapsedSections.Contains(sectionKey);
            var row = new DockPanel { LastChildFill = true };
            var chevron = Ui.StrokeIcon(expanded ? Ui.MinimalIcons.ChevronDown : Ui.MinimalIcons.ChevronRight, 13);
            chevron.Opacity = 0.55;
            chevron.Margin = new Thickness(6, 0, 2, 0);
            DockPanel.SetDock(chevron, Dock.Right);
            row.Children.Add(chevron);

            var icon = Ui.StrokeIcon(iconPath, 15, null, 1.55);
            icon.Opacity = 0.72;
            icon.Margin = new Thickness(0, 0, 9, 0);
            DockPanel.SetDock(icon, Dock.Left);
            row.Children.Add(icon);

            row.Children.Add(new TextBlock
            {
                Text = text,
                FontSize = 12.5,
                FontWeight = FontWeight.Medium,
                Opacity = 0.85,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });

            var item = new ListBoxItem
            {
                Content = row,
                Tag = "section:" + sectionKey,
                Padding = new Thickness(12, 7, 10, 7),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Cursor = new Cursor(StandardCursorType.Hand),
            };
            item.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(item).Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                ToggleSection(sectionKey);
            };
            sidebar.Items.Add(item);
        }

        void Entry(string text, string key, string iconPath, int indent = 0, string? collapsibleSection = null)
        {
            var row = new DockPanel { LastChildFill = true };

            if (collapsibleSection != null)
            {
                var sec = collapsibleSection;
                var expanded = !collapsedSections.Contains(sec);
                var chevBtn = new Button
                {
                    Content = Ui.StrokeIcon(expanded ? Ui.MinimalIcons.ChevronDown : Ui.MinimalIcons.ChevronRight, 13),
                    Opacity = 0.55,
                    Padding = new Thickness(4, 2),
                    Margin = new Thickness(4, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Cursor = new Cursor(StandardCursorType.Hand),
                };
                chevBtn.Classes.Add("icon-btn");
                ToolTip.SetTip(chevBtn, expanded ? "Collapse" : "Expand");
                chevBtn.Click += (_, e) => { e.Handled = true; ToggleSection(sec); };
                DockPanel.SetDock(chevBtn, Dock.Right);
                row.Children.Add(chevBtn);
            }

            var count = new TextBlock
            {
                Text = CountFor(key),
                FontSize = 11,
                Opacity = 0.55,
                Margin = new Thickness(6, 0, 2, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            sidebarCounts[key] = count;
            DockPanel.SetDock(count, Dock.Right);
            row.Children.Add(count);

            var icon = Ui.StrokeIcon(iconPath, indent == 0 ? 15 : 14, null, indent == 0 ? 1.55 : 1.45);
            icon.Opacity = indent == 0 ? 0.72 : 0.62;
            icon.Margin = new Thickness(0, 0, 9, 0);
            DockPanel.SetDock(icon, Dock.Left);
            row.Children.Add(icon);

            row.Children.Add(new TextBlock
            {
                Text = text,
                FontSize = indent == 0 ? 13 : 12.5,
                Opacity = indent == 0 ? 0.92 : 0.78,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });

            var item = new ListBoxItem
            {
                Content = row,
                Tag = key,
                Padding = new Thickness(12 + indent * 18, 6, 8, 6),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Cursor = new Cursor(StandardCursorType.Hand),
            };
            if (collapsibleSection != null)
            {
                var sec = collapsibleSection;
                item.DoubleTapped += (_, _) => ToggleSection(sec);
            }
            sidebar.Items.Add(item);
        }

        // Each collapsible group expands into the file categories it holds.
        static string Label(string c) => L.T(c == nameof(FileCategory.Other) ? "General" : c);
        void Types(string prefix, string sectionKey)
        {
            if (collapsedSections.Contains(sectionKey)) return;
            foreach (var c in Enum.GetNames<FileCategory>())
            {
                var (icon, _) = CategoryVisual(c);
                Entry(Label(c), prefix + c, icon, indent: 1);
            }
        }

        Entry(L.T("All Downloads"), "all", Ui.MinimalIcons.Folder, collapsibleSection: "all");
        Types("cat:", "all");
        Entry(L.T("In Progress"), "active", Ui.MinimalIcons.Activity);
        Entry(L.T("Unfinished"), "unfinished", Ui.MinimalIcons.Folder, collapsibleSection: "unfinished");
        Types("ucat:", "unfinished");
        Entry(L.T("Finished"), "finished", Ui.MinimalIcons.FolderCheck, collapsibleSection: "finished");
        Types("fcat:", "finished");

        if (FileCategories.Custom.Count > 0)
        {
            SectionHeader(L.T("Categories"), "custom", Ui.MinimalIcons.Layers);
            if (!collapsedSections.Contains("custom"))
                foreach (var c in FileCategories.Custom)
                    Entry((c.Icon.Length > 0 ? c.Icon + " " : "") + c.Name, "ccat:" + c.Name, Ui.MinimalIcons.Folder, indent: 1);
        }

        SectionHeader(L.T("Queues"), "queues", Ui.MinimalIcons.Queue);
        if (!collapsedSections.Contains("queues"))
            foreach (var q in manager.Queues)
                Entry((q.IsMain ? L.T(q.Name) : q.Name), "queue:" + q.Id, q.Running ? Ui.MinimalIcons.Play : Ui.MinimalIcons.Stop, indent: 1);

        sidebar.SelectedItem = sidebar.Items.OfType<ListBoxItem>().FirstOrDefault(i => (string?)i.Tag == filter)
                               ?? sidebar.Items.OfType<ListBoxItem>().FirstOrDefault(i => (string?)i.Tag == "all");
        rebuilding = false;
        Refilter(force: true);
    }

    static bool Matches(string f, DownloadRecord r) => f switch
    {
        "active" => r.IsActive || r.Status == DownloadStatus.Queued,
        "unfinished" => r.Status != DownloadStatus.Finished,
        "finished" => r.Status == DownloadStatus.Finished,
        _ when f.StartsWith("cat:") => r.Category.ToString() == f[4..],
        _ when f.StartsWith("ucat:") => r.Status != DownloadStatus.Finished && r.Category.ToString() == f[5..],
        _ when f.StartsWith("fcat:") => r.Status == DownloadStatus.Finished && r.Category.ToString() == f[5..],
        _ when f.StartsWith("queue:") => r.Queue == f[6..],
        _ when f.StartsWith("ccat:") => FileCategories.CustomFor(r.FileName, r.Url)?.Name == f[5..],
        _ => true,
    };

    string CountFor(string key)
    {
        var n = manager.Rows.Count(r => Matches(key, r.Record));
        return n > 0 ? n.ToString() : "";
    }

    string CurrentQueue => filter.StartsWith("queue:") ? filter[6..] : DownloadQueue.MainId;

    void OnFilter()
    {
        if (rebuilding || sidebar.SelectedItem is not ListBoxItem { Tag: string key } || key.StartsWith("section:", StringComparison.Ordinal)) return;
        filter = key;
        Refilter(force: true);
    }

    /// <summary>Shows the downloads that match the list and the search, sorted; keeps the selection.</summary>
    void Refilter(bool force = false)
    {
        var q = (search.Text ?? "").Trim();
        IEnumerable<Row> rows = manager.Rows.Where(r => Matches(filter, r.Record) && (q.Length == 0
            || r.Record.FileName.Contains(q, StringComparison.OrdinalIgnoreCase) || r.Record.Url.Contains(q, StringComparison.OrdinalIgnoreCase)));
        Func<Row, IComparable> by = sortKey switch
        {
            "name" => r => r.Name.ToLowerInvariant(),
            "size" => r => r.Record.Size ?? -1,
            "progress" => r => r.Percent,
            "speed" => r => r.SpeedBytes,
            "left" => r => r.TimeLeft,
            "status" => r => r.Status,
            "queue" => r => r.Queue,
            "finished" => r => r.Record.Finished ?? DateTime.MinValue,
            "folder" => r => r.SaveFolder,
            "resume" => r => r.CanResume,
            "peers" => r => r.Record.Torrent?.Peers ?? -1,
            "ratio" => r => r.Record.Torrent?.Ratio ?? -1,
            "uploaded" => r => r.Record.Torrent?.Uploaded ?? -1,
            _ => r => r.Record.Added,
        };
        var sorted = (sortDescending ? rows.OrderByDescending(by) : rows.OrderBy(by)).ToList();
        if (!force && sorted.SequenceEqual(view)) return;
        var selected = Selected;
        view.Clear();
        foreach (var r in sorted) view.Add(r);
        foreach (var r in selected)
        {
            var i = view.IndexOf(r);
            if (i >= 0) list.Selection.Select(i);
        }
    }

    void UpdateStatus()
    {
        var active = manager.Rows.Count(r => r.Record.IsActive);
        var queued = manager.Rows.Count(r => r.Record.Status == DownloadStatus.Queued);
        var speed = manager.Rows.Where(r => r.Record.IsActive).Sum(r => r.SpeedBytes);
        var selected = Selected;
        statusLeft.Text = $"{active} downloading   ·   {queued} queued" + (speed > 0 ? $"   ·   {Units.Speed(speed)}" : "")
            + (selected.Count > 1 ? $"   ·   {selected.Count} selected, {Row.Bytes(selected.Sum(r => r.Record.Size ?? 0))}" : "");
        statusRight.Text = (manager.Settings.SpeedLimitKBps > 0 ? $"Limit {manager.Settings.SpeedLimitKBps} KB/s   ·   " : "")
                           + $"{manager.Queues.Count(q => q.Running)} of {manager.Queues.Count} queues running";
        var isEmpty = view.Count == 0;
        empty.IsVisible = isEmpty;
        list.IsVisible = !isEmpty;
        emptyTitle.Text = (search.Text ?? "").Length > 0 ? $"Nothing matches “{search.Text}”" : "No downloads here yet";
        if (++ticks % 4 == 0)
        {
            foreach (var (key, countText) in sidebarCounts) countText.Text = CountFor(key);
            Refilter();   // downloads that finished move to the right list
        }
    }

    // ---- selection and details ----

    List<Row> Selected => list.SelectedItems?.OfType<Row>().ToList() ?? new List<Row>();

    /// <summary>Drag downloads from the list onto a queue in the sidebar to move them there.</summary>
    void EnableDragToQueues()
    {
        const string format = "application/x-nexonic-downloads";
        Point? start = null;
        list.AddHandler(PointerPressedEvent, (_, e) =>
            start = e.GetCurrentPoint(list).Properties.IsLeftButtonPressed ? e.GetPosition(list) : null, RoutingStrategies.Tunnel);
        list.AddHandler(PointerReleasedEvent, (_, _) => start = null, RoutingStrategies.Tunnel);
        list.AddHandler(PointerMovedEvent, async (_, e) =>
        {
            if (start is not { } p || !e.GetCurrentPoint(list).Properties.IsLeftButtonPressed) return;
            var d = e.GetPosition(list) - p;
            if (Math.Abs(d.X) + Math.Abs(d.Y) < 8) return;
            start = null;
            var rows = Selected;
            var ids = rows.Select(r => r.Record.Id.ToString()).ToArray();
            if (ids.Length == 0) return;
            var data = new DataObject();
            data.Set(format, string.Join(",", ids));
            // Finished downloads drag as their files (drop them in the file manager, a chat or an email); the ids come
            // along so the rows can still be dropped on a queue. Unfinished files are never dragged out.
            var files = new List<Avalonia.Platform.Storage.IStorageItem>();
            foreach (var rec in rows.Select(row => row.Record))
                if (rec.Status == DownloadStatus.Finished && rec.SavedPath is { } path && File.Exists(path)
                    && await StorageProvider.TryGetFileFromPathAsync(path) is { } file) files.Add(file);
            if (files.Count > 0) data.Set(DataFormats.Files, files);
            await DragDrop.DoDragDrop(e, data, files.Count > 0 ? DragDropEffects.Copy | DragDropEffects.Move : DragDropEffects.Move);
        }, RoutingStrategies.Tunnel);
        string? QueueAt(DragEventArgs e)
        {
            for (var v = e.Source as StyledElement; v != null; v = v.Parent)
                if (v is ListBoxItem { Tag: string key }) return key.StartsWith("queue:", StringComparison.Ordinal) ? key[6..] : null;
            return null;
        }
        DragDrop.SetAllowDrop(sidebar, true);
        sidebar.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            e.DragEffects = e.Data.Contains(format) && QueueAt(e) != null ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        });
        sidebar.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (e.Data.Get(format) is string ids && QueueAt(e) is { } queue)
            {
                var set = ids.Split(',').ToHashSet();
                manager.MoveToQueue(manager.Rows.Where(r => set.Contains(r.Record.Id.ToString())), queue);
                BuildSidebar();
            }
            e.Handled = true;
        });
    }
    Row? One => list.SelectedItems is { Count: 1 } ? list.SelectedItem as Row : null;

    void ShowDetails()
    {
        if (One is not { } row) { details.IsVisible = false; return; }
        var r = row.Record;
        details.IsVisible = true;
        detailName.Text = r.FileName;
        detailUrl.Text = r.Url;
        bar.Update(r);
        var parts = new List<string> { $"{Row.Bytes(r.Received)} of {(r.Size is long s ? Row.Bytes(s) : "unknown size")}" };
        if (r.IsActive)
        {
            if (row.Speed.Length > 0) parts.Add(row.Speed);
            if (row.TimeLeft.Length > 0) parts.Add(row.TimeLeft + " left");
            if (r.SiteVideo == true) parts.Add("Video site · " + SiteVideo.ChoiceText(r.AudioOnly, r.MaxHeight));
            else if (r.IsStream == true) parts.Add($"Video pieces: {r.StreamDone ?? 0} of {r.StreamTotal ?? 0}");
            else lock (r.Segments) parts.Add($"Connections: {r.Segments.Count(x => !x.IsComplete)}");
        }
        parts.Add(r.AcceptsRanges || r.Status == DownloadStatus.Queued ? "Resume: yes" : "Resume: no");
        parts.Add("Queue: " + row.Queue);
        if (r.SpeedLimitKBps is int l) parts.Add($"Limit: {l} KB/s");
        if (r.ChecksumResult is { } c) parts.Add(c);
        detailInfo.Text = string.Join("   ·   ", parts);
        detailError.Text = r.Error ?? "";
        detailError.IsVisible = !string.IsNullOrEmpty(r.Error);
    }

    void OnDoubleClick()
    {
        if (One is not { } row) return;
        if (row.Record.Status == DownloadStatus.Finished && row.Record.SavedPath is { } p) LinuxSystem.Open(p);
        else DownloadWindows.ShowProgress(manager, row);
    }

    void ToggleSelectAll()
    {
        if (view.Count > 0 && list.SelectedItems?.Count == view.Count) list.Selection.Clear();
        else list.SelectAll();
        list.Focus();
    }

    // ---- actions ----

    async Task OnAdd() => await ShowAdd(await Ui.ClipboardLink(this), CurrentQueue);

    bool adding;

    /// <summary>The Add window (one at a time: the clipboard may offer another link meanwhile).</summary>
    public async Task ShowAdd(string links, string? queueId = null)
    {
        if (adding) return;
        adding = true;
        try
        {
            Bring();
            var one = links.Trim();
            if (!one.Contains('\n') && Playlists.IsPlaylist(one)) { adding = false; await OpenPlaylist(one); return; }
            await Dialogs.Add(this, manager, links, queueId ?? DownloadQueue.MainId);
        }
        finally { adding = false; }
    }

    public void Bring()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    /// <summary>Asks before anything is removed. Files stay unless the user chose the trash.</summary>
    async Task ConfirmRemove(List<Row> rows, bool toTrash)
    {
        if (rows.Count == 0) return;
        var what = rows.Count == 1 ? "this download" : $"these {rows.Count} downloads";
        var text = toTrash
            ? $"Delete {what} and move the {(rows.Count == 1 ? "file" : "files")} to the trash?\n\nYou can still restore them from the trash."
            : $"Remove {what} from the list?\n\nThe downloaded files stay on your computer.";
        if (!await Ui.Confirm(this, "Delete", text, "Delete")) return;
        var failed = new List<string>();
        foreach (var r in rows)
        {
            if (toTrash && r.Record.Torrent?.Files.Count > 1) { failed.Add(r.Record.FileName + " (move torrent folders manually)"); continue; }
            if (toTrash && r.Record.SavedPath is { } p && File.Exists(p) && !LinuxSystem.Trash(p)) { failed.Add(r.Record.FileName); continue; }
            manager.Remove(r);
        }
        if (failed.Count > 0)
            await Ui.Message(this, "Not moved to the trash", "These files could not be moved to the trash, so they stay in the list:\n" + string.Join("\n", failed));
    }

    async Task OnClear()
    {
        var done = manager.Rows.Where(r => r.Record.Status == DownloadStatus.Finished).ToList();  // only the ones counted in the question
        var n = done.Count;
        if (n == 0) return;
        if (await Ui.Confirm(this, "Delete Completed", $"Remove {n} completed {(n == 1 ? "download" : "downloads")} from the list?\n\nThe downloaded files stay on your computer.", "Delete"))
            foreach (var r in done) manager.Remove(r);
    }

    async Task OnScheduler()
    {
        await Dialogs.Scheduler(this, manager, CurrentQueue);
        BuildSidebar();
    }

    /// <summary>Play while downloading: a link with the real name (the file being written has a working suffix) opens
    /// in the desktop's player for its type.</summary>
    static void Play(DownloadRecord r)
    {
        if (r.Status == DownloadStatus.Finished) { if (r.SavedPath is { } done) LinuxSystem.Open(done); return; }
        if (!PartialPlay.Ready(r) || r.WorkFile is not { } work) return;
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), "nexonic-play-" + Environment.UserName);
            Directory.CreateDirectory(dir);
            var link = Path.Combine(dir, r.FileName);
            if (File.Exists(link) || Directory.Exists(link)) File.Delete(link);
            File.CreateSymbolicLink(link, work);
            LinuxSystem.Open(link);
        }
        catch { }
    }

    static async Task SaveAs(DownloadRecord r, string kind)
    {
        if (r.SavedPath is not { } input) return;
        if (FFmpeg.Path is not { } ffmpeg) { LinuxSystem.Notify("Video tools", "The video engine's tools are not installed yet."); return; }
        var output = await MediaTools.ConvertAsync(ffmpeg, input, kind);
        if (output != null) LinuxSystem.ShowInFolder(output);
        else LinuxSystem.Notify("Could not convert", Path.GetFileName(input) + ": this file's video or sound can't be copied into that format.");
    }

    ContextMenu BuildContextMenu()
    {
        var menu = new ContextMenu();
        MenuItem Item(string header, Action click)
        {
            var m = new MenuItem { Header = header };
            m.Click += (_, _) => click();
            menu.Items.Add(m);
            return m;
        }
        Item("Open", () => { if (One?.Record.SavedPath is { } p) LinuxSystem.Open(p); });
        Item("Show in Folder", () => { if (One?.Record.SavedPath is { } p) LinuxSystem.ShowInFolder(p); });
        var play = Item("Play While Downloading", () => { if (One is { } r) Play(r.Record); });
        var mp4 = Item("Save as MP4", () => { if (One is { } r) _ = SaveAs(r.Record, "mp4"); });
        var sound = Item("Save Sound Only", () => { if (One is { } r) _ = SaveAs(r.Record, "audio"); });
        Item("Show Progress", () => { if (One is { } r) DownloadWindows.ShowProgress(manager, r); });
        menu.Items.Add(new Separator());
        Item("Resume", () => { foreach (var r in Selected) manager.Resume(r); });
        Item("Stop", () => { foreach (var r in Selected) manager.Pause(r); });
        Item("Refresh Link…", () => { if (One is { } r) _ = Dialogs.RefreshLink(this, manager, r); });
        Item("Copy Problem Report", () => { if (One is { } r) _ = Clipboard?.SetTextAsync(ProblemReport.Text(r.Record)); });
        var torrentFiles = Item("Torrent Files…", () => { if (One is { } r && r.Record.Torrent != null) _ = Dialogs.TorrentFiles(this, manager, r); });
        var recheck = Item("Check Torrent Files Again", () => { if (One is { } r && r.Record.Torrent != null) manager.Recheck(r); });
        Item("Properties…", () => { if (One is { } r) _ = Dialogs.Properties(this, manager, r); });
        Item("Copy Link", () => { if (One is { } r) _ = Clipboard?.SetTextAsync(r.Record.Url); });
        Item("Copy as cURL", () => { if (One is { } r) _ = Clipboard?.SetTextAsync(CurlCommand.ToCommand(r.Record)); });
        Item("Check Server…", () => _ = Dialogs.Diagnostics(this, manager, One?.Record.Url));
        Item("Show QR Code…", () => { if (Selected.Count > 0) _ = Dialogs.ShowQr(this, Selected.Select(r => r.Record.Url).ToList()); });
        menu.Items.Add(syncMenu);
        menu.Items.Add(moveMenu);
        menu.Items.Add(new Separator());
        Item("Delete…", () => _ = ConfirmRemove(Selected, toTrash: false));
        Item("Delete and Move File to Trash…", () => _ = ConfirmRemove(Selected, toTrash: true));
        menu.Opening += (_, _) =>
        {
            torrentFiles.IsEnabled = One?.Record.Torrent != null;
            var media = One is { Record: { Status: DownloadStatus.Finished } f } && PartialPlay.IsMedia(f.FileName);
            play.IsVisible = media || One is { } p && PartialPlay.Ready(p.Record);
            mp4.IsVisible = sound.IsVisible = media;
            recheck.IsEnabled = One?.Record.Torrent is { MetadataPending: false };
            moveMenu.Items.Clear();
            syncMenu.Items.Clear();
            var syncable = Selected.Where(r => r.Record.Status == DownloadStatus.Finished && r.Record.Torrent == null
                                               && r.Record.SiteVideo != true && r.Record.IsStream != true).ToList();
            syncMenu.IsEnabled = syncable.Count > 0;
            var current = syncable.Count == 1 ? syncable[0].Record.SyncHours : null;
            var off = new MenuItem { Header = current == null ? "✓ Off" : "Off" };
            off.Click += (_, _) => manager.SetSync(syncable, null);
            syncMenu.Items.Add(off);
            foreach (var hours in DownloadSync.Choices)
            {
                var h = hours;
                var item = new MenuItem { Header = (current == h ? "✓ " : "") + DownloadSync.Describe(h) };
                item.Click += (_, _) => manager.SetSync(syncable, h);
                syncMenu.Items.Add(item);
            }
            syncMenu.Items.Add(new Separator());
            var now = new MenuItem { Header = "Check for Changes Now", IsEnabled = syncable.Any(r => r.Record.SyncHours is > 0) };
            now.Click += (_, _) => manager.CheckSyncNow(syncable);
            syncMenu.Items.Add(now);
            foreach (var q in manager.Queues)
            {
                var item = new MenuItem { Header = q.Name };
                var id = q.Id;
                item.Click += (_, _) =>
                {
                    foreach (var r in Selected)
                        manager.SetDetails(r, r.Record.Username ?? "", r.Record.Password ?? "", r.Record.Checksum ?? "", r.Record.SpeedLimitKBps ?? 0, id);
                };
                moveMenu.Items.Add(item);
            }
        };
        return menu;
    }

    void OnDrop(object? sender, DragEventArgs e)
    {
        if (e.Data.Contains("application/x-nexonic-downloads")) return;  // rows dragged inside the window: not new downloads
        // A dropped .torrent file opens Add Torrent; dropped links (or shortcut files) open Add Download.
        var torrent = e.Data.GetFiles()?.Select(f => f.TryGetLocalPathSafe())
            .FirstOrDefault(p => p != null && p.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase) && File.Exists(p));
        if (torrent != null) { _ = Dialogs.Torrent(this, manager, torrent, CurrentQueue); return; }
        var text = e.Data.GetText();
        if (string.IsNullOrWhiteSpace(text) && e.Data.GetFiles() is { } files)
            text = string.Join("\n", files.Select(f => f.TryGetLocalPathSafe()).Where(p => p != null).SelectMany(p => LaunchArgs.LinksIn(p!)));
        if (!string.IsNullOrWhiteSpace(text)) _ = ShowAdd(text, CurrentQueue);
    }

    sealed class Cmd(Action run) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? p) => true;
        public void Execute(object? p) => run();
    }
}

static class StorageItemExtensions
{
    public static string? TryGetLocalPathSafe(this Avalonia.Platform.Storage.IStorageItem item)
    {
        try { return Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(item); } catch { return null; }
    }
}

/// <summary>One bar for the whole file; each range shows how much of it has arrived.</summary>
public sealed class SegmentBar : Control
{
    List<(long Start, long Written, bool Done)> parts = new();
    long size;

    public void Update(DownloadRecord r)
    {
        lock (r.Segments) parts = r.Segments.Select(s => (s.Start, s.Written, s.IsComplete)).ToList();
        size = r.Size ?? 0;
        if (r.Status == DownloadStatus.Finished && parts.Count == 0 && size > 0) parts.Add((0, size, true));
        InvalidateVisual();
    }

    public override void Render(DrawingContext dc)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        dc.DrawRectangle(Ui.Shade, null, new Rect(0, 0, w, h), 3, 3);
        if (size <= 0) return;
        foreach (var (start, written, done) in parts)
        {
            var x = w * start / size;
            var width = Math.Max(0.5, w * written / size);
            dc.FillRectangle(done ? Ui.Good : Ui.Accent, new Rect(x, 0, width, h));
        }
    }
}
