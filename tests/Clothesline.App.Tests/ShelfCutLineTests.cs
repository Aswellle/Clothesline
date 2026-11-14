using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Clothesline.App;
using Xunit;

namespace Clothesline.App.Tests;

/// <summary>
/// The dashed cut lines at the viewport edges mirror the chevrons: each is
/// visible exactly while a card is truncated by that edge, hidden once the
/// strip fits or is scrolled past it. These smoke tests drive a real hosted
/// ScrollViewer so the controller wiring (not just the pure predicates)
/// holds; the window is opacity-0, never activated, and closed in each test.
/// </summary>
public class ShelfCutLineTests
{
    private static (ShelfScrollController Controller, Grid RightCut, Grid LeftCut, Window Host) Build()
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
        var rightCut = new Grid { Visibility = Visibility.Hidden };
        var leftCut = new Grid { Visibility = Visibility.Hidden };
        var controller = new ShelfScrollController(viewer, items, left, right, rightCut, leftCut);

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
        return (controller, rightCut, leftCut, host);
    }

    private static void Relayout(Window host, ScrollViewer viewer, double viewportWidth)
    {
        viewer.Width = viewportWidth;
        host.UpdateLayout();
    }

    private static void Scroll(Window host, ScrollViewer viewer, double offset)
    {
        viewer.ScrollToHorizontalOffset(offset);
        host.UpdateLayout(); // flush the queued scroll change
    }

    [Fact]
    public void Truncated_right_edge_shows_only_the_right_cut()
    {
        StaHarness.Run(() =>
        {
            var (controller, rightCut, leftCut, host) = Build();
            var viewer = (ScrollViewer)host.Content!;
            try
            {
                Relayout(host, viewer, 200); // content 400 > viewport 200, at the front
                controller.UpdateHints();

                Assert.Equal(Visibility.Visible, rightCut.Visibility);
                Assert.Equal(Visibility.Hidden, leftCut.Visibility);
            }
            finally
            {
                host.Close();
            }
        });
    }

    [Fact]
    public void Strip_that_fits_hides_both_cut_lines()
    {
        StaHarness.Run(() =>
        {
            var (controller, rightCut, leftCut, host) = Build();
            var viewer = (ScrollViewer)host.Content!;
            try
            {
                Relayout(host, viewer, 200);
                controller.UpdateHints();
                Assert.Equal(Visibility.Visible, rightCut.Visibility);

                Relayout(host, viewer, 420); // everything fits now
                controller.UpdateHints();
                Assert.Equal(Visibility.Hidden, rightCut.Visibility);
                Assert.Equal(Visibility.Hidden, leftCut.Visibility);
            }
            finally
            {
                host.Close();
            }
        });
    }

    [Fact]
    public void Scrolling_to_the_end_swaps_the_active_cut_line()
    {
        StaHarness.Run(() =>
        {
            var (controller, rightCut, leftCut, host) = Build();
            var viewer = (ScrollViewer)host.Content!;
            try
            {
                Relayout(host, viewer, 200);
                controller.UpdateHints();
                Assert.Equal(Visibility.Visible, rightCut.Visibility);

                Scroll(host, viewer, viewer.ScrollableWidth);
                controller.UpdateHints();
                Assert.Equal(Visibility.Hidden, rightCut.Visibility);
                Assert.Equal(Visibility.Visible, leftCut.Visibility);

                // and back to the front: the right cut reappears
                Scroll(host, viewer, 0);
                controller.UpdateHints();
                Assert.Equal(Visibility.Visible, rightCut.Visibility);
                Assert.Equal(Visibility.Hidden, leftCut.Visibility);
            }
            finally
            {
                host.Close();
            }
        });
    }

    [Fact]
    public void Mid_strip_truncates_both_edges()
    {
        StaHarness.Run(() =>
        {
            var (controller, rightCut, leftCut, host) = Build();
            var viewer = (ScrollViewer)host.Content!;
            try
            {
                Relayout(host, viewer, 200);
                Scroll(host, viewer, viewer.ScrollableWidth / 2);
                controller.UpdateHints();

                Assert.Equal(Visibility.Visible, rightCut.Visibility);
                Assert.Equal(Visibility.Visible, leftCut.Visibility);
            }
            finally
            {
                host.Close();
            }
        });
    }
}
