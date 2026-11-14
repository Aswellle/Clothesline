using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Clothesline.App;
using Xunit;

namespace Clothesline.App.Tests;

/// <summary>
/// The dashed cut line at the right viewport edge mirrors the right chevron:
/// visible exactly while a card is truncated by the viewport, hidden once the
/// strip fits or is scrolled to the end. These smoke tests drive a real
/// hosted ScrollViewer so the controller wiring (not just the pure predicate)
/// holds; the window is opacity-0, never activated, and closed in each test.
/// </summary>
public class ShelfCutLineTests
{
    private static (ShelfScrollController Controller, Grid CutLine, Window Host) Build()
    {
        var viewer = new ScrollViewer
        {
            Width = 200,
            Height = 60,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        var strip = new StackPanel { Orientation = Orientation.Horizontal };
        strip.Children.Add(new Border { Width = 400, Height = 40, Background = Brushes.Gray });
        viewer.Content = strip;

        var items = new ItemsControl(); // card step only reads the realized container
        var left = new Button();
        var right = new Button();
        var cut = new Grid { Visibility = Visibility.Hidden };
        var controller = new ShelfScrollController(viewer, items, left, right, cut);

        var host = new Window
        {
            Content = viewer,
            Width = 220,
            Height = 80,
            ShowActivated = false,
            ShowInTaskbar = false,
            WindowStyle = WindowStyle.None,
            Opacity = 0,
        };
        host.Show();
        host.UpdateLayout();
        return (controller, cut, host);
    }

    private static void Relayout(Window host, ScrollViewer viewer, double viewportWidth)
    {
        viewer.Width = viewportWidth;
        host.UpdateLayout();
    }

    [Fact]
    public void Truncated_strip_shows_the_cut_line()
    {
        StaHarness.Run(() =>
        {
            var (controller, cut, host) = Build();
            try
            {
                Relayout(host, (ScrollViewer)host.Content!, 200); // content 400 > viewport 200
                controller.UpdateHints();

                Assert.Equal(Visibility.Visible, cut.Visibility);
            }
            finally
            {
                host.Close();
            }
        });
    }

    [Fact]
    public void Strip_that_fits_hides_the_cut_line()
    {
        StaHarness.Run(() =>
        {
            var (controller, cut, host) = Build();
            var viewer = (ScrollViewer)host.Content!;
            try
            {
                Relayout(host, viewer, 200);
                controller.UpdateHints();
                Assert.Equal(Visibility.Visible, cut.Visibility);

                Relayout(host, viewer, 420); // everything fits now
                controller.UpdateHints();
                Assert.Equal(Visibility.Hidden, cut.Visibility);
            }
            finally
            {
                host.Close();
            }
        });
    }

    [Fact]
    public void Scrolling_to_the_end_hides_the_cut_line()
    {
        StaHarness.Run(() =>
        {
            var (controller, cut, host) = Build();
            var viewer = (ScrollViewer)host.Content!;
            try
            {
                Relayout(host, viewer, 200);
                controller.UpdateHints();
                Assert.Equal(Visibility.Visible, cut.Visibility);

                viewer.ScrollToHorizontalOffset(viewer.ScrollableWidth);
                host.UpdateLayout(); // flush the queued scroll change
                controller.UpdateHints();
                Assert.Equal(Visibility.Hidden, cut.Visibility);

                // and back to the front: the cut reappears with the truncation
                viewer.ScrollToHorizontalOffset(0);
                host.UpdateLayout();
                controller.UpdateHints();
                Assert.Equal(Visibility.Visible, cut.Visibility);
            }
            finally
            {
                host.Close();
            }
        });
    }
}
