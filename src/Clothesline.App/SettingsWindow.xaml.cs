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
    private double _glideVelocity;
    private EventHandler? _glideTick;

    public SettingsWindow(Func<AppSettings> load, Func<AppSettings, Task<bool>> save)
    {
        InitializeComponent();
        _load = load;
        _save = save;
        // A thumb drag or a section jump takes over from any wheel glide.
        SectionScroll.PreviewMouseLeftButtonDown += (_, _) => StopGlide();
        Closed += (_, _) => StopGlide();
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
            StopGlide();
            var offset = section.TranslatePoint(new Point(0, 0), SectionScroll).Y;
            SectionScroll.ScrollToVerticalOffset(Math.Max(0, offset - 8));
        }
    }

    /// <summary>
    /// Inertial wheel scrolling: each notch adds velocity and the viewport
    /// glides, bleeding that velocity off with exponential friction — one
    /// continuous glide whose swept distance matches how fast the user spun
    /// the wheel. Handling the preview here also stops a wheel tick from
    /// changing a ComboBox the pointer happens to be over, which used to
    /// alter a setting when the user only meant to scroll.
    /// </summary>
    private void SectionScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        // A multi-line text box keeps its own wheel scrolling.
        if (SectionScroll.ScrollableHeight <= 0 || IsInsideTextBox(e.OriginalSource as DependencyObject))
        {
            return;
        }

        e.Handled = true;
        _glideVelocity += WheelGlideMath.Pulse(e.Delta);
        EnsureGlideTick();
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
    /// One rendering frame of the inertial glide: advance the offset by the
    /// current velocity with friction bleed-off (frame-rate independent) and
    /// land cleanly at the edges or when the velocity runs out. The tick
    /// exists only while the glide is moving.
    /// </summary>
    private void EnsureGlideTick()
    {
        if (_glideTick is not null)
        {
            return;
        }

        var watch = Stopwatch.StartNew();
        EventHandler? tick = null;
        tick = (_, _) =>
        {
            var dt = Math.Min(watch.Elapsed.TotalSeconds, 0.1);
            watch.Restart();

            var max = SectionScroll.ScrollableHeight;
            var (offset, velocity) = WheelGlideMath.Advance(
                SectionScroll.VerticalOffset, _glideVelocity, dt, max);
            SectionScroll.ScrollToVerticalOffset(offset);
            _glideVelocity = velocity;

            if (_glideVelocity == 0)
            {
                _glideTick = null;
                CompositionTarget.Rendering -= tick;
            }
        };
        _glideTick = tick;
        CompositionTarget.Rendering += tick;
    }

    private void StopGlide()
    {
        _glideVelocity = 0;
        if (_glideTick is not null)
        {
            CompositionTarget.Rendering -= _glideTick;
            _glideTick = null;
        }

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

    /// <summary>
    /// Live preview for the privacy-display section: an aggregate sample card
    /// (source, preview text, link with query, files line, thumbnail) mirrors
    /// the shelf's redaction rules so every switch shows its before/after in
    /// place, without leaving the settings window.
    /// </summary>
    private void PrivacyPreview_ValueChanged(object sender, RoutedEventArgs e) => UpdatePrivacyPreview();

    private void UpdatePrivacyPreview()
    {
        // XAML parses the ComboBox (and fires SelectionChanged) before the
        // preview elements below it exist; skip until the window is built.
        if (PreviewSourceRow is null || RedactionCombo is null)
        {
            return;
        }

        var options = new DisplayOptions
        {
            ShowSourceName = HideSourceCheck.IsChecked != true,
            ShowPreviewText = HidePreviewCheck.IsChecked != true,
            HideFilePaths = HidePathsCheck.IsChecked == true,
            ShowImageThumbnails = HideThumbCheck.IsChecked != true,
            MaskUrlQuery = MaskUrlCheck.IsChecked == true && HidePreviewCheck.IsChecked != true,
            HiddenContentStyle = (RedactionCombo.SelectedItem as ComboBoxItem)?.Tag as string == "remove"
                ? RedactionStyle.Remove
                : RedactionStyle.Blur,
        };

        var state = PrivacyPreviewState.From(options);
        const System.Windows.Visibility On = System.Windows.Visibility.Visible;
        const System.Windows.Visibility Off = System.Windows.Visibility.Collapsed;

        PreviewSourceRow.Visibility = state.ShowSource ? On : Off;
        PreviewTextVisible.Visibility = state.Preview == PrivacyPreviewState.PreviewPresentation.Visible ? On : Off;
        PreviewTextBlurred.Visibility = state.Preview == PrivacyPreviewState.PreviewPresentation.Blurred ? On : Off;
        PreviewTextRemoved.Visibility = state.Preview == PrivacyPreviewState.PreviewPresentation.Removed ? On : Off;
        // The link line is part of the link card's preview content: it shows
        // (query-stripped when masked) only while the preview is visible.
        PreviewUrl.Visibility = state.Preview == PrivacyPreviewState.PreviewPresentation.Visible ? On : Off;
        PreviewUrlBlurred.Visibility = state.Preview == PrivacyPreviewState.PreviewPresentation.Blurred ? On : Off;
        PreviewFiles.Text = state.FilesLine;
        PreviewThumbHidden.Visibility = state.ShowThumbnail ? Off : On;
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
        UpdatePrivacyPreview();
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
        try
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
                // The runtime kept the old combination but the fields still
                // hold the rejected one — restore the UI to what actually
                // took effect, or a second save would retry the conflict.
                LoadSettings();
                MessageBox.Show(this, "快捷键已被其他程序占用，已保留原快捷键。", "Clothesline",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Close();
        }
        catch (Exception ex)
        {
            // async void has no caller to observe faults, and the save path
            // touches SQLite, the registry and the tray — an IO failure has
            // to surface here instead of crashing the process.
            MessageBox.Show(this, $"保存设置失败：{ex.GetType().Name}", "Clothesline",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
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
