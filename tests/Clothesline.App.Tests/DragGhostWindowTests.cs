using System.Windows;
using Clothesline.App.ViewModels;
using Clothesline.Core;
using Xunit;
using Ghost = Clothesline.App.DragGhostWindow;
using Tokens = Clothesline.App.ThemeTokens;

namespace Clothesline.App.Tests;

/// <summary>
/// Window-level smoke tests for the drag ghost: theme swap, click-through
/// window creation and the double-End guard. Cursor-following itself is
/// covered by the placement math tests plus the live acceptance run — a test
/// must not move the real user's cursor.
/// </summary>
public class DragGhostWindowTests
{
    private static DragGhostContent Content(ClipKind kind = ClipKind.Text) => new()
    {
        Kind = kind,
        KindLabel = "文本",
        KindGlyph = "\uE8E9",
        PreviewLine = "sample",
        FileSummary = string.Empty,
        FileBadge = new FileKindInfo.Badge("文件", "\uE7C3"),
        ThumbnailPath = null,
        ShowMediaPlaceholder = false,
        ShowColorSwatch = false,
        ColorValue = null,
        HasMissingFiles = false,
        MissingFilesLabel = string.Empty,
        IsAvailable = true,
    };

    [Fact]
    public void Theme_swap_sets_every_shared_brush()
    {
        StaHarness.Run(() =>
        {
            var window = new Ghost();
            try
            {
                window.ApplyTheme(dark: true);
                foreach (var (key, _, dark) in Tokens.Palette)
                {
                    var brush = Assert.IsType<System.Windows.Media.SolidColorBrush>(window.Resources[key]);
                    Assert.Equal(
                        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(dark),
                        brush.Color);
                }

                window.ApplyTheme(dark: false);
                var lightBrush = Assert.IsType<System.Windows.Media.SolidColorBrush>(window.Resources["AccentBrush"]);
                Assert.Equal(
                    (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#2F6299"),
                    lightBrush.Color);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Begin_shows_and_End_closes_without_leaking_the_window()
    {
        StaHarness.Run(() =>
        {
            var window = new Ghost();
            window.ApplyTheme(dark: false);
            window.Begin(Content());

            try
            {
                Assert.True(window.IsLoaded);
                Assert.Equal(Visibility.Visible, window.Visibility);
            }
            finally
            {
                window.End();
            }

            Assert.False(window.IsTracking);
        });
    }

    [Fact]
    public void End_is_idempotent_before_any_drag()
    {
        StaHarness.Run(() =>
        {
            var window = new Ghost();
            window.End(); // never begun — must not throw or create the window
            Assert.False(window.IsLoaded);
        });
    }

    [Fact]
    public void Placement_reads_the_cursor_without_throwing_off_thread()
    {
        StaHarness.Run(() =>
        {
            var window = new Ghost();
            try
            {
                // MoveToCursor before any layout must be a no-op-safe call:
                // zero-sized ghosts still land somewhere on a real monitor.
                window.MoveToCursor();
            }
            finally
            {
                window.Close();
            }
        });
    }
}
