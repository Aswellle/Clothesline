using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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

    public SettingsWindow(Func<AppSettings> load, Func<AppSettings, Task<bool>> save)
    {
        InitializeComponent();
        _load = load;
        _save = save;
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
            SectionScroll.ScrollToVerticalOffset(Math.Max(0, offset - 8));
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

    private void LoadSettings()
    {
        var s = _load();
        _modifiers = s.HotkeyModifiers;
        _virtualKey = s.HotkeyVirtualKey;
        HotkeyBox.Text = DescribeHotkey(_modifiers, _virtualKey);

        CaptureTextCheck.IsChecked = s.CaptureText;
        CaptureImageCheck.IsChecked = s.CaptureImage;
        CaptureFilesCheck.IsChecked = s.CaptureFiles;
        AutoShowCheck.IsChecked = s.AutoShowOnCopy;
        AutoStartCheck.IsChecked = s.AutoStart;
        AutoPasteCheck.IsChecked = s.AutoPaste;
        ShowSourceCheck.IsChecked = s.ShowSourceName;
        ShowPreviewCheck.IsChecked = s.ShowPreviewText;
        ShowThumbCheck.IsChecked = s.ShowImageThumbnails;
        MaskUrlCheck.IsChecked = s.MaskUrlQuery;
        HidePathsCheck.IsChecked = s.HideFilePaths;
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
            AutoShowOnCopy = AutoShowCheck.IsChecked == true,
            AutoStart = AutoStartCheck.IsChecked == true,
            AutoPaste = AutoPasteCheck.IsChecked == true,
            ShowSourceName = ShowSourceCheck.IsChecked == true,
            ShowPreviewText = ShowPreviewCheck.IsChecked == true,
            ShowImageThumbnails = ShowThumbCheck.IsChecked == true,
            MaskUrlQuery = MaskUrlCheck.IsChecked == true,
            HideFilePaths = HidePathsCheck.IsChecked == true,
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
