using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Clothesline.Core;
using Clothesline.Windows;

namespace Clothesline.App;

/// <summary>
/// Settings window (explicit activation). Hotkey capture: click the box, press
/// a combination; registration is attempted on save and old key is kept on
/// conflict (docs/03 §8).
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly Func<AppSettings> _load;
    private readonly Func<AppSettings, Task<bool>> _save; // false = hotkey conflict
    private uint _modifiers;
    private uint _virtualKey;
    private int _scrollAnimationId;
    private double _scrollTarget;
    private EventHandler? _scrollTick;

    public SettingsWindow(Func<AppSettings> load, Func<AppSettings, Task<bool>> save)
    {
        InitializeComponent();
        _load = load;
        _save = save;
        // A thumb drag or a section jump takes over from any wheel animation.
        SectionScroll.PreviewMouseLeftButtonDown += (_, _) => StopScrollAnimation();
        Closed += (_, _) => StopScrollAnimation();
        Loaded += (_, _) =>
        {
            ClampToWorkArea();
            LoadSettings();
        };
    }

    private void SectionNav_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not string name)
        {
            return;
        }

        if (FindName(name) is FrameworkElement section && SectionScroll is not null)
        {
            var offset = section.TranslatePoint(new Point(0, 0), SectionScroll).Y;
            AnimateScrollTo(Math.Max(0, offset - 8));
        }
    }

    /// <summary>
    /// Wheel scrolling: each notch stacks onto the running animation target
    /// (150 DIP per notch) and the offset approaches it with a short
    /// frame-rate-independent exponential ease, so fast successive notches
    /// read as one light continuous glide instead of heavy restarts. Handling
    /// the preview here also stops a wheel tick from changing a ComboBox the
    /// pointer happens to be over, which used to alter a setting when the user
    /// only meant to scroll.
    /// </summary>
    private void SectionScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        // A multi-line text box keeps its own wheel scrolling.
        if (SectionScroll.ScrollableHeight <= 0 || IsInsideTextBox(e.OriginalSource as DependencyObject))
        {
            return;
        }

        e.Handled = true;
        var baseTarget = _scrollTick is not null
            ? _scrollTarget
            : SectionScroll.VerticalOffset;
        AnimateScrollTo(FineScrollMath.NextTarget(
            baseTarget, e.Delta, SectionScroll.ScrollableHeight));
    }

    private static bool IsInsideTextBox(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is System.Windows.Controls.Primitives.TextBoxBase)
            {
                return true;
            }

            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }

    /// <summary>
    /// Glides the viewport toward <paramref name="target"/> with a short
    /// frame-rate-independent exponential approach (reaches ~90% of the
    /// distance in about 130 ms at 60 fps). Successive calls simply move the
    /// target; the running tick follows it, which keeps fast wheel bursts
    /// smooth. Stopped by any mouse press or window close.
    /// </summary>
    private void AnimateScrollTo(double target)
    {
        _scrollTarget = Math.Max(0, Math.Min(target, SectionScroll.ScrollableHeight));
        if (_scrollTick is not null)
        {
            return; // already following; the new target is picked up next frame
        }

        var id = ++_scrollAnimationId;
        var watch = Stopwatch.StartNew();
        EventHandler? tick = null;
        tick = (_, _) =>
        {
            if (id != _scrollAnimationId)
            {
                CompositionTarget.Rendering -= tick;
                return;
            }

            var current = SectionScroll.VerticalOffset;
            var remaining = _scrollTarget - current;
            if (Math.Abs(remaining) < 0.5)
            {
                SectionScroll.ScrollToVerticalOffset(_scrollTarget);
                _scrollTick = null;
                _scrollAnimationId++;
                CompositionTarget.Rendering -= tick;
                return;
            }

            // Exponential approach: e^(-k*dt) keeps the glide identical at
            // any frame rate; k = 0.018/ms reaches ~90% in ~130 ms.
            var dtMs = watch.Elapsed.TotalMilliseconds;
            watch.Restart();
            var factor = 1 - Math.Exp(-0.018 * dtMs);
            SectionScroll.ScrollToVerticalOffset(current + remaining * factor);
        };
        _scrollTick = tick;
        CompositionTarget.Rendering += tick;
    }

    private void StopScrollAnimation()
    {
        _scrollAnimationId++;
        _scrollTick = null;
        _scrollTarget = SectionScroll.VerticalOffset;
    }

    /// <summary>Keeps the whole window (title bar included) inside the work area.</summary>
    private void ClampToWorkArea()
    {
        var area = SystemParameters.WorkArea;
        Width = Math.Min(Width, area.Width);
        Height = Math.Min(Height, area.Height);
        Left = Math.Max(area.Left, Math.Min(Left, area.Right - Width));
        Top = Math.Max(area.Top, Math.Min(Top, area.Bottom - Height));
    }

    private void LoadSettings()
    {
        var s = _load();
        _modifiers = s.HotkeyModifiers;
        _virtualKey = s.HotkeyVirtualKey;
        HotkeyBox.Text = DescribeHotkey(_modifiers, _virtualKey);

        CaptureTextCheck.IsChecked = s.CaptureText;
        CaptureImageCheck.IsChecked = s.CaptureImage;
        CaptureFilesCheck.IsChecked = s.CaptureFiles;
        StartupCatchUpCheck.IsChecked = s.StartupCatchUpEnabled;
        OcrSearchCheck.IsChecked = s.OcrSearchEnabled;
        AutoShowCheck.IsChecked = s.AutoShowOnCopy;
        AutoStartCheck.IsChecked = s.AutoStart;
        AutoPasteCheck.IsChecked = s.AutoPaste;
        HideSourceCheck.IsChecked = !s.ShowSourceName;
        HidePreviewCheck.IsChecked = !s.ShowPreviewText;
        HideThumbCheck.IsChecked = !s.ShowImageThumbnails;
        MaskUrlCheck.IsChecked = s.MaskUrlQuery;
        HidePathsCheck.IsChecked = s.HideFilePaths;
        RedactionCombo.SelectedValue = s.HiddenContentStyle is "remove" ? "remove" : "blur";
        AutoHideCombo.SelectedValue = s.AutoHideSeconds.ToString();
        ThemeCombo.SelectedValue = s.Theme;
        RopeCombo.SelectedValue = s.RopeTheme;
        MaxEntriesBox.Text = s.MaxEntries.ToString();
        BudgetBox.Text = (s.TotalBudgetBytes / (1024 * 1024)).ToString();
        ExclusionsBox.Text = string.Join("\n", s.ExcludedProcesses);
    }

    private static string DescribeHotkey(uint modifiers, uint vk) => HotkeyText.Describe(modifiers, vk);

    private void HotkeyBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            HotkeyBox.Text = "请按下组合键…";
            return;
        }

        var modifiers = 0u;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) modifiers |= Win32.ModControl;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) modifiers |= Win32.ModAlt;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) modifiers |= Win32.ModShift;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Windows)) modifiers |= Win32.ModWin;

        if (modifiers == 0 || (int)key < 32)
        {
            LoadSettings(); // restore
            return;
        }

        _modifiers = modifiers;
        _virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        HotkeyBox.Text = DescribeHotkey(_modifiers, _virtualKey);
    }

    private async void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        var s = _load() with
        {
            HotkeyModifiers = _modifiers,
            HotkeyVirtualKey = _virtualKey,
            CaptureText = CaptureTextCheck.IsChecked == true,
            CaptureImage = CaptureImageCheck.IsChecked == true,
            CaptureFiles = CaptureFilesCheck.IsChecked == true,
            StartupCatchUpEnabled = StartupCatchUpCheck.IsChecked == true,
            OcrSearchEnabled = OcrSearchCheck.IsChecked == true,
            AutoShowOnCopy = AutoShowCheck.IsChecked == true,
            AutoStart = AutoStartCheck.IsChecked == true,
            AutoPaste = AutoPasteCheck.IsChecked == true,
            ShowSourceName = HideSourceCheck.IsChecked != true,
            ShowPreviewText = HidePreviewCheck.IsChecked != true,
            ShowImageThumbnails = HideThumbCheck.IsChecked != true,
            MaskUrlQuery = MaskUrlCheck.IsChecked == true,
            HideFilePaths = HidePathsCheck.IsChecked == true,
            HiddenContentStyle = (RedactionCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "blur",
            AutoHideSeconds = int.TryParse((AutoHideCombo.SelectedItem as ComboBoxItem)?.Tag as string, out var hide)
                ? Math.Clamp(hide, 0, 300)
                : 8,
            Theme = (ThemeCombo.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag as string ?? "system",
            RopeTheme = (RopeCombo.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag as string ?? "walnut",
            MaxEntries = ParseInt(MaxEntriesBox.Text, 300, min: 1, max: 5000),
            TotalBudgetBytes = ParseInt(BudgetBox.Text, 256, min: 16, max: 8192) * 1024L * 1024L,
            ExcludedProcesses = ExclusionsBox.Text
                .Split('\n', '\r')
                .Select(line => line.Trim())
                .Where(line => line.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray(),
        };

        var ok = await _save(s);
        if (!ok)
        {
            MessageBox.Show(this, "快捷键已被其他程序占用，已保留原快捷键。", "Clothesline",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Close();
    }

    /// <summary>Parses and clamps a numeric field so stored limits stay sane.</summary>
    private static int ParseInt(string text, int fallback, int min, int max) =>
        int.TryParse(text.Trim(), out var value) ? Math.Clamp(value, min, max) : fallback;

    private void OpenDataFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var root = AppDataLocations.Resolve(Environment.GetCommandLineArgs());
            Directory.CreateDirectory(root);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{root}\"",
                UseShellExecute = true,
            });
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(this, "无法打开数据目录。", "Clothesline",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
