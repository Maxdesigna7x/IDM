using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Nexonic.Core;
using Nexonic.Linux;

namespace Nexonic.App;

/// <summary>Small building blocks shared by the windows, so each window reads top to bottom.</summary>
public static class Ui
{
    public static readonly IBrush Accent = Brush(StatusColors.Accent);
    public static readonly IBrush Good = Brush(StatusColors.Good);
    public static readonly IBrush Bad = Brush(StatusColors.Bad);
    public static readonly IBrush Waiting = Brush(StatusColors.Waiting);
    public static readonly IBrush Idle = Brush(StatusColors.Idle);
    /// <summary>A light grey that works on light and dark backgrounds.</summary>
    public static readonly IBrush Shade = Brush("#1F808080");
    public static readonly IBrush Line = Brush("#33808080");

    public static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));

    static Bitmap? icon;
    /// <summary>The app icon (256 px).</summary>
    public static Bitmap AppIcon => icon ??= Resource("icon.png");
    public static WindowIcon WindowIcon => new(AppIcon);

    public static Bitmap Resource(string name)
    {
        using var s = typeof(Ui).Assembly.GetManifestResourceStream(name)!;
        return new Bitmap(s);
    }

    public static TextBlock Muted(string text, double size = 0)
    {
        var t = new TextBlock { Text = text, Opacity = 0.7, TextWrapping = TextWrapping.Wrap };
        if (size > 0) t.FontSize = size;
        return t;
    }

    public static TextBlock Title(string text, double size = 18) =>
        new() { Text = text, FontSize = size, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };

    public static Button Button(string text, Action click, bool isDefault = false, bool isCancel = false)
    {
        var b = new Button { Content = text, MinWidth = 96, Margin = new Thickness(6, 0, 0, 0), IsDefault = isDefault, IsCancel = isCancel, HorizontalContentAlignment = HorizontalAlignment.Center };
        if (isDefault) b.Classes.Add("accent");
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>A link that opens in the browser.</summary>
    public static Button Link(string text, string url) => LinkButton(text, () => LinuxSystem.Open(url));

    public static Button LinkButton(string text, Action click)
    {
        var b = new Button
        {
            Content = new TextBlock { Text = text, Foreground = Accent, TextDecorations = TextDecorations.Underline },
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), Cursor = new Cursor(StandardCursorType.Hand),
        };
        b.Click += (_, _) => click();
        return b;
    }

    public static string Bytes(long n) => Row.Bytes(n);

    /// <summary>A dark rounded pill badge with a coloured file extension label, matching the modern dark theme.</summary>
    public static Control FileBadge(string fileName, double size = 32)
    {
        var category = FileCategories.Of(fileName);
        var ext = Path.GetExtension(fileName).TrimStart('.').ToUpperInvariant();
        if (ext.Length is 0 or > 4) ext = category switch
        {
            FileCategory.Video => "VID", FileCategory.Music => "AUD", FileCategory.Images => "IMG",
            FileCategory.Documents => "DOC", FileCategory.Compressed => "ZIP", FileCategory.Programs => "APP", FileCategory.Models => "AI", _ => "FILE",
        };
        var color = category switch
        {
            FileCategory.Video => "#A855F7",
            FileCategory.Music => "#38BDF8",
            FileCategory.Images => "#22C55E",
            FileCategory.Documents => "#F59E0B",
            FileCategory.Compressed => "#818CF8",
            FileCategory.Programs => "#F43F5E",
            FileCategory.Models => "#C084FC",
            _ => "#94A3B8",
        };
        var badge = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(Math.Max(6, size / 4.0)),
            BorderThickness = new Thickness(1),
            Child = new TextBlock
            {
                Text = ext,
                Foreground = Brush(color),
                FontWeight = FontWeight.SemiBold,
                FontSize = Math.Max(8, size / (ext.Length >= 4 ? 3.8 : 3.1)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        badge.Bind(Border.BackgroundProperty, badge.GetResourceObservable("IdmCardBg"));
        badge.Bind(Border.BorderBrushProperty, badge.GetResourceObservable("IdmBorderBrush"));
        return badge;
    }

    /// <summary>A simple filled icon drawn from path data on a 24 × 24 grid.</summary>
    public static PathIcon Icon(string data, double size = 20) => new() { Data = Geometry.Parse(data), Width = size, Height = size };

    /// <summary>A crisp minimalist thin-stroke icon on a 24 × 24 grid.</summary>
    public static Control StrokeIcon(string data, double size = 18, IBrush? stroke = null, double thickness = 1.65)
    {
        var path = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(data),
            Fill = Brushes.Transparent,
            StrokeThickness = thickness,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Width = 24,
            Height = 24,
        };
        if (stroke != null) path.Stroke = stroke;
        else path.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, path.GetResourceObservable("IdmTextBrush"));
        return new Viewbox
        {
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            Child = path,
        };
    }

    /// <summary>Minimalist 24 × 24 thin-stroke icon paths.</summary>
    public static class MinimalIcons
    {
        public const string Link = "M10,13 A5,5 0 0 0 17.54,13.54 L20.54,10.54 A5,5 0 0 0 13.46,3.46 L11.75,5.17 M14,11 A5,5 0 0 0 6.46,10.46 L3.46,13.46 A5,5 0 0 0 10.54,20.54 L12.25,18.83";
        public const string ProfileBatch = "M4,7 H16 A2,2 0 0 1 18,9 V18 A2,2 0 0 1 16,20 H4 A2,2 0 0 1 2,18 V9 A2,2 0 0 1 4,7 Z M6,4 H18 A2,2 0 0 1 20,6 V16 M9,11 L13,13.5 L9,16 Z";
        public const string Torrent = "M12,3 V15 M7,10 L12,15 L17,10 M4,19 H20";
        public const string Play = "M7,5 L19,12 L7,19 Z";
        public const string Stop = "M7,6 H17 A1.5,1.5 0 0 1 18.5,7.5 V16.5 A1.5,1.5 0 0 1 17,18 H7 A1.5,1.5 0 0 1 5.5,16.5 V7.5 A1.5,1.5 0 0 1 7,6 Z";
        public const string StopAll = "M12,3 A9,9 0 1 0 12,21 A9,9 0 1 0 12,3 Z M5.7,5.7 L18.3,18.3";
        public const string SelectAll = "M5,4 H19 A1.5,1.5 0 0 1 20.5,5.5 V18.5 A1.5,1.5 0 0 1 19,20 H5 A1.5,1.5 0 0 1 3.5,18.5 V5.5 A1.5,1.5 0 0 1 5,4 Z M8,12 L11,15 L16.5,9";
        public const string Delete = "M6,6 L18,18 M18,6 L6,18";
        public const string Trash = "M4,7 H20 M10,11 V17 M14,11 V17 M6,7 L7,19 A2,2 0 0 0 9,21 H15 A2,2 0 0 0 17,19 L18,7 M9,7 V4 A1,1 0 0 1 10,3 H14 A1,1 0 0 1 15,4 V7";
        public const string Scheduler = "M5,5 H19 A2,2 0 0 1 21,7 V19 A2,2 0 0 1 19,21 H5 A2,2 0 0 1 3,19 V7 A2,2 0 0 1 5,5 Z M16,3 V7 M8,3 V7 M3,10 H21 M8,14 H10 M14,14 H16 M8,17 H10";
        public const string StartQueue = "M4,6 H13 M4,12 H11 M4,18 H13 M15,8 L20,12 L15,16 Z";
        public const string StopQueue = "M4,6 H13 M4,12 H11 M4,18 H13 M15,9 H20 V15 H15 Z";
        public const string Grabber = "M12,3 A9,9 0 1 0 12,21 A9,9 0 1 0 12,3 Z M3,12 H21 M12,3 A14,14 0 0 1 16,12 A14,14 0 0 1 12,21 A14,14 0 0 1 8,12 A14,14 0 0 1 12,3 Z";
        public const string Batch = "M9,6 H20 M9,12 H20 M9,18 H20 M4,6 H5 M4,12 H5 M4,18 H5";
        public const string Options = "M12,9 A3,3 0 1 0 12,15 A3,3 0 1 0 12,9 Z M12,3 V5 M12,19 V21 M4.2,7.5 L5.9,8.5 M18.1,15.5 L19.8,16.5 M4.2,16.5 L5.9,15.5 M18.1,8.5 L19.8,7.5 M3,12 H5 M19,12 H21";
        public const string More = "M5,12 A1.2,1.2 0 1 0 5.01,12 Z M12,12 A1.2,1.2 0 1 0 12.01,12 Z M19,12 A1.2,1.2 0 1 0 19.01,12 Z";
        public const string Sidebar = "M4,5 H20 A1.5,1.5 0 0 1 21.5,6.5 V17.5 A1.5,1.5 0 0 1 20,19 H4 A1.5,1.5 0 0 1 2.5,17.5 V6.5 A1.5,1.5 0 0 1 4,5 Z M9,5 V19";
        public const string Close = "M6,6 L18,18 M18,6 L6,18";
        public const string ChevronDown = "M6,9 L12,15 L18,9";
        public const string ChevronLeft = "M15,6 L9,12 L15,18";
        public const string ChevronRight = "M9,6 L15,12 L9,18";
        public const string Search = "M11,4 A7,7 0 1 0 11,18 A7,7 0 1 0 11,4 Z M16.5,16.5 L21,21";
        public const string Folder = "M3,7 A2,2 0 0 1 5,5 H9 L11,7 H19 A2,2 0 0 1 21,9 V17 A2,2 0 0 1 19,19 H5 A2,2 0 0 1 3,17 Z";
        public const string FolderCheck = "M3,7 A2,2 0 0 1 5,5 H9 L11,7 H19 A2,2 0 0 1 21,9 V17 A2,2 0 0 1 19,19 H5 A2,2 0 0 1 3,17 Z M9,13 L11,15 L15,11";
        public const string Activity = "M3,12 H7 L10,5 L14,19 L17,12 H21";
        public const string Layers = "M12,3 L3,8 L12,13 L21,8 Z M3,13 L12,18 L21,13 M3,17 L12,22 L21,17";
        public const string Archive = "M4,5 H20 V9 H4 Z M6,9 V19 H18 V9 M10,13 H14";
        public const string FileText = "M6,3 H14 L19,8 V20 A1,1 0 0 1 18,21 H6 A1,1 0 0 1 5,20 V4 A1,1 0 0 1 6,3 Z M14,3 V8 H19 M9,13 H15 M9,17 H13";
        public const string Music = "M9,18 V6 L20,4 V16 M9,18 A2.5,2.5 0 1 1 6.5,15.5 A2.5,2.5 0 0 1 9,18 Z M20,16 A2.5,2.5 0 1 1 17.5,13.5 A2.5,2.5 0 0 1 20,16 Z";
        public const string Film = "M4,5 H20 V19 H4 Z M8,5 V19 M16,5 V19 M4,9 H8 M16,9 H20 M4,15 H8 M16,15 H20";
        public const string Image = "M4,5 H20 V19 H4 Z M8.5,10 A1.5,1.5 0 1 0 8.51,10 Z M20,15 L15,10 L7,19";
        public const string Cpu = "M7,7 H17 V17 H7 Z M10,4 V7 M14,4 V7 M10,17 V20 M14,17 V20 M4,10 H7 M4,14 H7 M17,10 H20 M17,14 H20";
        public const string Sparkles = "M12,3 L13.8,8.2 L19,10 L13.8,11.8 L12,17 L10.2,11.8 L5,10 L10.2,8.2 Z M18,16 L19,18.5 L21.5,19.5 L19,20.5 L18,23 L17,20.5 L14.5,19.5 L17,18.5 Z";
        public const string Box = "M12,3 L20,7.5 V16.5 L12,21 L4,16.5 V7.5 Z M12,12 L20,7.5 M12,12 L4,7.5 M12,12 V21";
        public const string Queue = "M4,7 H16 M4,12 H16 M4,17 H12 M17,15 L21,17.5 L17,20 Z";
    }

    /// <summary>Icon paths (drawn for this app). Holes are drawn the other way round, so they show with the non-zero rule.</summary>
    public static class Icons
    {
        const string Ring = "M12,2 A10,10 0 1 1 11.99,2 Z M12,4 A8,8 0 1 0 12.01,4 Z ";
        public const string Add = "F1 M11,5 H13 V11 H19 V13 H13 V19 H11 V13 H5 V11 H11 Z";
        public const string Play = "F1 M8,5 L19,12 L8,19 Z";
        /// <summary>Profile Batch: a stack of video frames with a play mark.</summary>
        public const string Profiles = "F1 M3,7 H17 V19 H3 Z M5,9 V17 H15 V9 Z M8,10.5 L12.5,13 L8,15.5 Z M6,4 H20 V16 H18 V6 H6 Z";
        public const string Pause = "F1 M7,5 H10 V19 H7 Z M14,5 H17 V19 H14 Z";
        public const string StopAll = "F1 M6,6 H18 V18 H6 Z";
        public const string SelectAll = "F1 M4,4 H20 V20 H4 Z M6,6 V18 H18 V6 Z M7.5,12 L9,10.5 L11,12.5 L15.5,8 L17,9.5 L11,15.5 Z";
        public const string Delete = "F1 M9,3 H15 V5 H20 V7 H4 V5 H9 Z M6,8 H18 L17,21 H7 Z M9,10 V19 H10.5 V10 Z M13.5,10 V19 H15 V10 Z";
        public const string Clear = "F1 M3,12.5 L5,10.5 L9,14.5 L17,6.5 L19,8.5 L9,18.5 Z";
        public const string Clock = "F1 " + Ring + "M11,7 H13 V11.6 L16,14.6 L14.6,16 L11,12.4 Z";
        public const string StartQueue = "F1 M3,6 H11 V8 H3 Z M3,11 H11 V13 H3 Z M3,16 H11 V18 H3 Z M14,6 L21,12 L14,18 Z";
        public const string StopQueue = "F1 M3,6 H11 V8 H3 Z M3,11 H11 V13 H3 Z M3,16 H11 V18 H3 Z M14,7 H20 V17 H14 Z";
        public const string Globe = "F1 " + Ring + "M11,3 H13 V21 H11 Z M3,11 H21 V13 H3 Z";
        public const string Batch = "F1 M9,5 H21 V7 H9 Z M9,11 H21 V13 H9 Z M9,17 H21 V19 H9 Z M3,4 H6 V8 H3 Z M3,10 H6 V14 H3 Z M3,16 H6 V20 H3 Z";
        public const string Options = "F1 M3,6 H21 V8 H3 Z M3,11 H21 V13 H3 Z M3,16 H21 V18 H3 Z M7,4.5 H10 V9.5 H7 Z M14,9.5 H17 V14.5 H14 Z M9,14.5 H12 V19.5 H9 Z";
        public const string Help = "F1 " + Ring + "M9,7 H15 V9 H9 Z M13,9 H15 V12 H13 Z M11,11 H15 V13 H11 Z M11,13 H13 V14.5 H11 Z M11,16 H13 V18 H11 Z";
        public const string Info = "F1 " + Ring + "M11,10 H13 V17 H11 Z M11,6.5 H13 V8.5 H11 Z";
        public const string Search = "F1 M10,3 A7,7 0 1 1 9.99,3 Z M10,5 A5,5 0 1 0 10.01,5 Z M14.5,16 L16,14.5 L21,19.5 L19.5,21 Z";
        public const string Download = "F1 M11,3 H13 V13 L16.5,9.5 L18,11 L12,17 L6,11 L7.5,9.5 L11,13 Z M4,19 H20 V21 H4 Z";
    }

    /// <summary>Asks a question in a small window; true when the first (default) button is chosen.</summary>
    public static async Task<bool> Confirm(Window? owner, string title, string text, string yes = "OK", string no = "Cancel")
    {
        var result = false;
        var w = new Window
        {
            Title = title, Width = 440, SizeToContent = SizeToContent.Height, CanResize = false, Icon = WindowIcon,
            WindowStartupLocation = owner is { IsVisible: true } ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(Button(no, w.Close, isCancel: true));
        buttons.Children.Add(Button(yes, () => { result = true; w.Close(); }, isDefault: true));
        w.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children = { Title(title, 15), new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) }, buttons },
        };
        await ShowModal(w, owner);
        return result;
    }

    /// <summary>A message with one button.</summary>
    public static Task Message(Window? owner, string title, string text)
    {
        var w = new Window
        {
            Title = title, Width = 440, SizeToContent = SizeToContent.Height, CanResize = false, Icon = WindowIcon,
            WindowStartupLocation = owner is { IsVisible: true } ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(Button("OK", w.Close, isDefault: true, isCancel: true));
        w.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children = { Title(title, 15), new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) }, buttons },
        };
        return ShowModal(w, owner);
    }

    /// <summary>Modal over a visible owner; otherwise a normal window. Completes when the window closes.</summary>
    public static Task ShowModal(Window w, Window? owner)
    {
        if (owner is { IsVisible: true }) return w.ShowDialog(owner);
        var done = new TaskCompletionSource();
        w.Closed += (_, _) => done.TrySetResult();
        w.Show();
        w.Activate();
        return done.Task;
    }

    /// <summary>Lets the user pick a folder; null when cancelled.</summary>
    public static async Task<string?> PickFolder(Window owner, string current)
    {
        try
        {
            var sp = owner.StorageProvider;
            var start = Directory.Exists(current) ? await sp.TryGetFolderFromPathAsync(current) : null;
            var picked = await sp.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Save to", AllowMultiple = false, SuggestedStartLocation = start });
            return picked.Count > 0 ? picked[0].TryGetLocalPath() : null;
        }
        catch { return null; }
    }

    /// <summary>The clipboard text when it is a download link, else "".</summary>
    public static async Task<string> ClipboardLink(TopLevel? top)
    {
        try
        {
            var t = (top?.Clipboard is { } c ? await c.GetTextAsync() : null)?.Trim() ?? "";
            return new DownloadJob(t).IsValid ? t : "";
        }
        catch { return ""; }
    }

    public static int Number(string? text, int fallback = 0) => int.TryParse((text ?? "").Trim(), out var n) && n >= 0 ? n : fallback;
}

/// <summary>
/// A small form window built in code: a title, fields one under the other and buttons at the bottom right.
/// </summary>
public sealed class Form
{
    public readonly Window Window;
    public readonly StackPanel Body = new() { Margin = new Thickness(20, 16, 20, 16) };
    readonly StackPanel buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
    readonly Window? owner;
    /// <summary>Where Note, Error, Field and Check add their controls: the window's body, or a section made by <see cref="Collapsed"/>.</summary>
    public Panel Target;

    public Form(Window? owner, string title, double width = 520)
    {
        this.owner = owner;
        Target = Body;
        Body.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        Window = new Window
        {
            Title = title, Width = width, SizeToContent = SizeToContent.Height, CanResize = false, Icon = Ui.WindowIcon,
            WindowStartupLocation = owner is { IsVisible: true } ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            Content = new ScrollViewer { Content = Body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 760 },
        };
    }

    public TextBlock Note(string text)
    {
        var t = Ui.Muted(text);
        t.Margin = new Thickness(0, 0, 0, 8);
        Target.Children.Add(t);
        return t;
    }

    public TextBlock Error()
    {
        var t = new TextBlock { Foreground = Ui.Bad, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        Target.Children.Add(t);
        return t;
    }

    public T Field<T>(string label, T control) where T : Control
    {
        Target.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 8, 0, 3) });
        Target.Children.Add(control);
        return control;
    }

    public TextBox Text(string label, string value = "", bool multi = false, bool password = false)
    {
        var box = new TextBox { Text = value };
        if (password) box.PasswordChar = '•';
        if (multi)
        {
            box.AcceptsReturn = true;
            box.Height = 110;
            box.TextWrapping = TextWrapping.NoWrap;
            box.FontFamily = new FontFamily("monospace");
        }
        return Field(label, box);
    }

    public CheckBox Check(string label, bool value)
    {
        var c = new CheckBox { Content = label, IsChecked = value, Margin = new Thickness(0, 6, 0, 0) };
        Target.Children.Add(c);
        return c;
    }

    /// <summary>A section that starts closed; the controls <paramref name="build"/> adds go inside it.</summary>
    public Expander Collapsed(string header, Action build)
    {
        var inner = new StackPanel();
        var section = new Expander { Header = header, Content = inner, IsExpanded = false, Margin = new Thickness(0, 10, 0, 4), HorizontalAlignment = HorizontalAlignment.Stretch };
        Target.Children.Add(section);
        var outer = Target; Target = inner;
        try { build(); } finally { Target = outer; }
        return section;
    }

    /// <summary>The queues by name; <see cref="QueueId"/> reads the choice.</summary>
    public ComboBox Queue(DownloadManager m, string selected) => Field("Queue", QueueBox(m, selected));

    public static ComboBox QueueBox(DownloadManager m, string selected)
    {
        var queues = m.Queues.ToList();
        var box = new ComboBox { ItemsSource = queues.Select(q => q.Name).ToList(), MinWidth = 220, Tag = queues };
        var i = queues.FindIndex(q => q.Id == selected);
        box.SelectedIndex = i >= 0 ? i : 0;
        return box;
    }

    public static string QueueId(ComboBox box) =>
        box.Tag is List<DownloadQueue> queues && box.SelectedIndex >= 0 && box.SelectedIndex < queues.Count ? queues[box.SelectedIndex].Id : DownloadQueue.MainId;

    /// <summary>A folder field with a Choose… button.</summary>
    public TextBox Folder(string value)
    {
        var (row, box) = FolderRow(Window, value);
        Field("Save to", row);
        return box;
    }

    public static (Control Row, TextBox Box) FolderRow(Window window, string value)
    {
        var box = new TextBox { Text = value };
        var pick = new Button { Content = "Choose…", Margin = new Thickness(6, 0, 0, 0) };
        pick.Click += async (_, _) => { if (await Ui.PickFolder(window, box.Text ?? "") is { } f) box.Text = f; };
        var row = new DockPanel();
        DockPanel.SetDock(pick, Dock.Right);
        row.Children.Add(pick);
        row.Children.Add(box);
        return (row, box);
    }

    public Button AddButton(string text, Action click, bool isDefault = false, bool isCancel = false)
    {
        var b = Ui.Button(text, click, isDefault, isCancel);
        buttons.Children.Add(b);
        return b;
    }

    public Task Show()
    {
        Body.Children.Add(buttons);
        return Ui.ShowModal(Window, owner);
    }

    public void Close() => Window.Close();
}
