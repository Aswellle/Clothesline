using Clothesline.Windows;
using Xunit;

namespace Clothesline.Windows.Tests;

/// <summary>
/// Monitor lookup for the layout memory feature. Negative cases must stay
/// safe on any machine; the positive single-monitor case is covered by live
/// GUI walkthrough instead of asserting a specific display here.
/// </summary>
public class MonitorLookupTests
{
    [Fact]
    public void A_window_without_a_handle_has_no_monitor_device()
    {
        Assert.Null(ForegroundTargetTracker.GetMonitorDevice(IntPtr.Zero));
    }

    [Fact]
    public void Work_area_lookup_rejects_empty_and_unknown_devices()
    {
        Assert.Null(ForegroundTargetTracker.GetMonitorWorkAreaByDevice(null));
        Assert.Null(ForegroundTargetTracker.GetMonitorWorkAreaByDevice(string.Empty));
        Assert.Null(ForegroundTargetTracker.GetMonitorWorkAreaByDevice(@"\\.\DISPLAY-NOT-PLUGGED-IN"));
    }

    [Fact]
    public void The_primary_monitor_device_resolves_to_a_work_area()
    {
        var device = ForegroundTargetTracker.GetMonitorDevice(NativeMethods.GetForegroundWindow());
        if (device is null)
        {
            return; // no interactive desktop in the test session
        }

        var area = ForegroundTargetTracker.GetMonitorWorkAreaByDevice(device);

        Assert.NotNull(area);
        Assert.True(area!.Width > 0);
        Assert.True(area.Height > 0);
        Assert.True(area.DpiX > 0);
    }
}
