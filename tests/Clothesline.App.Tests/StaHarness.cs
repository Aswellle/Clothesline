using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Threading;

namespace Clothesline.App.Tests;

/// <summary>
/// Shared STA harness for tests that need real WPF objects and dispatcher
/// timers. Extracted so a second presenter/window test cannot copy the pump:
/// the timeout, the timer cadence and the exception preservation are the
/// parts that go wrong when this is duplicated.
/// </summary>
internal static class StaHarness
{
    /// <summary>Runs <paramref name="action"/> on a dedicated STA thread,
    /// captures its exception (preserving the original stack), shuts the
    /// dispatcher down, and fails the test if the thread does not finish
    /// within 30s.</summary>
    public static void Run(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
            catch (Exception e)
            {
                failure = e;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(30)))
        {
            // .NET has no Thread.Abort; the thread leaks, but the run proceeds.
            throw new TimeoutException("STA test thread did not finish within 30s.");
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    /// <summary>
    /// Pumps the current dispatcher until <paramref name="done"/> holds or
    /// the timeout passes. Polling runs on a DispatcherTimer at a fixed
    /// cadence, so the wait does not peg a core re-posting work as fast as
    /// the dispatcher drains it.
    /// </summary>
    public static void PumpUntil(Func<bool> done, int timeoutMs)
    {
        var frame = new DispatcherFrame { Continue = true };
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var poll = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(20),
        };
        poll.Tick += (_, _) =>
        {
            if (done() || watch.ElapsedMilliseconds > timeoutMs)
            {
                poll.Stop();
                frame.Continue = false;
            }
        };
        poll.Start();
        try
        {
            Dispatcher.PushFrame(frame);
        }
        finally
        {
            poll.Stop();
        }

        if (!done())
        {
            throw new TimeoutException($"Condition not met within {timeoutMs}ms.");
        }
    }
}
