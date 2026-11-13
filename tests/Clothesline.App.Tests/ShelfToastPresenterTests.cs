using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Clothesline.App;
using Xunit;

namespace Clothesline.App.Tests;

/// <summary>
/// Presenter behaviour on top of the policy rules: text, hint visibility,
/// sticky handling, click dismissal and one timer per toast. WPF elements
/// and timers run on a dedicated STA thread whose dispatcher is pumped by
/// the tests that need ticks.
/// </summary>
public class ShelfToastPresenterTests
{
    [Fact]
    public void Show_reveals_the_toast_with_the_message_and_automation_name()
    {
        RunOnSta(() =>
        {
            var (presenter, toast, text, hint, _) = Build();

            presenter.Show("已复制", ToastCategory.Success);

            Assert.Equal(Visibility.Visible, toast.Visibility);
            Assert.Equal("已复制", text.Text);
            Assert.Equal("已复制", System.Windows.Automation.AutomationProperties.GetName(toast));
            Assert.False(presenter.IsSticky);
            Assert.Equal(Visibility.Collapsed, hint.Visibility);
        });
    }

    [Fact]
    public void Sticky_failure_shows_the_dismiss_hint_and_holds_the_shelf()
    {
        RunOnSta(() =>
        {
            var (presenter, _, _, hint, _) = Build();

            presenter.Show("原始内容不可用", ToastCategory.Failure, sticky: true);

            Assert.True(presenter.IsSticky);
            Assert.Equal(Visibility.Visible, hint.Visibility);
            Assert.Equal("点击关闭", hint.Text);
        });
    }

    [Fact]
    public void Warning_toasts_never_hold_the_shelf_open()
    {
        RunOnSta(() =>
        {
            var (presenter, _, _, _, _) = Build();

            presenter.Show("置顶上限", ToastCategory.Warning, sticky: true);

            Assert.False(presenter.IsSticky);
        });
    }

    [Fact]
    public void Clicking_a_sticky_toast_dismisses_it_and_notifies_the_host_once()
    {
        RunOnSta(() =>
        {
            var (presenter, toast, _, _, events) = Build();
            presenter.Show("原始内容不可用", ToastCategory.Failure, sticky: true);

            toast.RaiseEvent(new MouseButtonEventArgs(
                InputManager.Current.PrimaryMouseDevice,
                Environment.TickCount,
                MouseButton.Left)
            { RoutedEvent = UIElement.MouseLeftButtonUpEvent });

            Assert.Equal(Visibility.Hidden, toast.Visibility);
            Assert.False(presenter.IsSticky);
            Assert.Null(presenter.CurrentMessage);
            Assert.Single(events);
        });
    }

    [Fact]
    public void Clicking_a_self_dismissing_toast_hides_it_without_resuming_the_countdown()
    {
        RunOnSta(() =>
        {
            var (presenter, toast, _, _, events) = Build();
            presenter.Show("已复制", ToastCategory.Success);

            toast.RaiseEvent(new MouseButtonEventArgs(
                InputManager.Current.PrimaryMouseDevice,
                Environment.TickCount,
                MouseButton.Left)
            { RoutedEvent = UIElement.MouseLeftButtonUpEvent });

            Assert.Equal(Visibility.Hidden, toast.Visibility);
            Assert.Empty(events);
        });
    }

    [Fact]
    public void A_newer_show_supersedes_a_sticky_failure()
    {
        RunOnSta(() =>
        {
            var (presenter, _, _, hint, events) = Build();
            presenter.Show("原始内容不可用", ToastCategory.Failure, sticky: true);

            presenter.Show("已撤销", ToastCategory.Success);

            Assert.False(presenter.IsSticky);
            Assert.Equal("已撤销", presenter.CurrentMessage);
            Assert.Equal(Visibility.Collapsed, hint.Visibility);
            Assert.Empty(events);
        });
    }

    [Fact]
    public void Success_toasts_auto_hide_at_their_tuned_duration()
    {
        RunOnSta(() =>
        {
            var (presenter, toast, _, _, events) = Build();
            presenter.Show("已复制", ToastCategory.Success);

            PumpUntil(() => toast.Visibility == Visibility.Hidden,
                timeoutMs: (int)(ToastPolicy.DurationSeconds(ToastCategory.Success) * 1000) + 4_000);

            Assert.Equal(Visibility.Hidden, toast.Visibility);
            Assert.False(presenter.IsSticky);
            Assert.Empty(events);
        });
    }

    [Fact]
    public void Clear_hides_the_toast_without_notifying_the_host()
    {
        RunOnSta(() =>
        {
            var (presenter, toast, _, _, events) = Build();
            presenter.Show("原始内容不可用", ToastCategory.Failure, sticky: true);

            presenter.Clear();

            Assert.Equal(Visibility.Hidden, toast.Visibility);
            Assert.False(presenter.IsSticky);
            Assert.Null(presenter.CurrentMessage);
            Assert.Empty(events);
        });
    }

    private static (ShelfToastPresenter, Border, TextBlock, TextBlock, List<object>) Build()
    {
        var toast = new Border { Visibility = Visibility.Hidden };
        var text = new TextBlock();
        var hint = new TextBlock();
        var events = new List<object>();
        var presenter = new ShelfToastPresenter(toast, text, hint);
        presenter.Dismissed += (_, e) => events.Add(e ?? EventArgs.Empty);
        return (presenter, toast, text, hint, events);
    }

    private static void RunOnSta(Action action)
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
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    /// <summary>
    /// Pumps the dispatcher until <paramref name="done"/> holds or the
    /// timeout passes. The poll runs on a DispatcherTimer at a fixed cadence,
    /// so the wait does not peg a core re-posting work as fast as the
    /// dispatcher drains it.
    /// </summary>
    private static void PumpUntil(Func<bool> done, int timeoutMs)
    {
        var frame = new DispatcherFrame { Continue = true };
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var poll = new System.Windows.Threading.DispatcherTimer(DispatcherPriority.Background)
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
