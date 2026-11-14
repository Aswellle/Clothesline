using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Clothesline.Core;

namespace Clothesline.App;

/// <summary>
/// Owns the shelf's horizontal panning: chevron visibility, one-card stepping,
/// vertical-wheel panning and touchpad horizontal swipes. All three inputs share
/// one eased scroll and one cancellation token, so gestures cannot fight each
/// other mid-animation. The card slot width comes from the realized card.
/// </summary>
public sealed class ShelfScrollController
{
    private const int ScrollAnimationMilliseconds = 220;

    private readonly ScrollViewer _viewer;
    private readonly ItemsControl _cards;
    private readonly Button _left;
    private readonly Button _right;
    private readonly FrameworkElement? _rightCutLine;
    private readonly FrameworkElement? _leftCutLine;
    private int _animationId;

    public ShelfScrollController(
        ScrollViewer viewer,
        ItemsControl cards,
        Button left,
        Button right,
        FrameworkElement? rightCutLine = null,
        FrameworkElement? leftCutLine = null)
    {
        _viewer = viewer;
        _cards = cards;
        _left = left;
        _right = right;
        _rightCutLine = rightCutLine;
        _leftCutLine = leftCutLine;

        viewer.ScrollChanged += (_, _) => UpdateHints();
        viewer.SizeChanged += (_, _) => UpdateHints();
        left.Click += (_, _) => StepLeft();
        right.Click += (_, _) => StepRight();
    }

    public double HorizontalOffset => _viewer.HorizontalOffset;

    private double MaxOffset => _viewer.ScrollableWidth;

    /// <summary>Back to the newest card (every fresh show starts at the front).</summary>
    public void Reset()
    {
        _viewer.ScrollToHorizontalOffset(0);
        UpdateHints();
    }

    public void UpdateHints()
    {
        if (double.IsNaN(_viewer.ViewportWidth))
        {
            return;
        }

        var offset = _viewer.HorizontalOffset;
        var canLeft = ScrollHints.CanScrollLeft(offset);
        var canRight = ScrollHints.CanScrollRight(
            offset, _viewer.ViewportWidth, _viewer.ScrollableWidth + _viewer.ViewportWidth);
        _left.Visibility = canLeft ? Visibility.Visible : Visibility.Hidden;
        _right.Visibility = canRight ? Visibility.Visible : Visibility.Hidden;

        // The dashed cut lines mark the same boundaries as the chevrons:
        // visible exactly while a card is truncated by that viewport edge.
        if (_rightCutLine is not null)
        {
            _rightCutLine.Visibility = canRight ? Visibility.Visible : Visibility.Hidden;
        }

        if (_leftCutLine is not null)
        {
            _leftCutLine.Visibility = canLeft ? Visibility.Visible : Visibility.Hidden;
        }
    }

    public void StepLeft() => SmoothScrollTo(ShelfScrollMath.Step(HorizontalOffset, CardStep, MaxOffset, -1));

    public void StepRight() => SmoothScrollTo(ShelfScrollMath.Step(HorizontalOffset, CardStep, MaxOffset, +1));

    /// <summary>Vertical wheel over the shelf pans the strip. Returns false when
    /// everything already fits so the caller lets the event bubble.</summary>
    public bool HandleVerticalWheel(int delta)
    {
        if (MaxOffset <= 0)
        {
            return false;
        }

        SmoothScrollTo(ShelfScrollMath.FromWheel(HorizontalOffset, delta, MaxOffset));
        return true;
    }

    /// <summary>Touchpad two-finger horizontal swipe (WM_MOUSEHWHEEL delta).</summary>
    public void HandleHorizontalWheel(int delta)
    {
        if (MaxOffset <= 0)
        {
            return;
        }

        SmoothScrollTo(ShelfScrollMath.FromHorizontalWheel(HorizontalOffset, delta, MaxOffset));
    }

    /// <summary>Width of one realized card slot, including its side gutters.</summary>
    private double CardStep =>
        _cards.ItemContainerGenerator.ContainerFromIndex(0) is FrameworkElement container
            ? ShelfScrollMath.CardStep(container.ActualWidth, container.Margin.Left, container.Margin.Right)
            : ShelfScrollMath.FallbackCardStep;

    private void SmoothScrollTo(double target)
    {
        var start = _viewer.HorizontalOffset;
        var distance = target - start;
        if (Math.Abs(distance) < 0.5)
        {
            return;
        }

        var id = ++_animationId; // a newer gesture supersedes this run
        var watch = System.Diagnostics.Stopwatch.StartNew();
        EventHandler? tick = null;
        tick = (_, _) =>
        {
            if (id != _animationId)
            {
                CompositionTarget.Rendering -= tick;
                return;
            }

            var t = Math.Min(1, watch.Elapsed.TotalMilliseconds / ScrollAnimationMilliseconds);
            var eased = 1 - Math.Pow(1 - t, 3); // cubic ease-out
            _viewer.ScrollToHorizontalOffset(start + distance * eased);
            if (t >= 1)
            {
                _animationId++;
                CompositionTarget.Rendering -= tick;
            }
        };
        CompositionTarget.Rendering += tick;
    }
}
