using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

public class PayloadBudgetTests
{
    [Fact]
    public void Accepts_within_budget()
    {
        var budget = new PayloadBudget();

        Assert.True(budget.CanAccept(1024));
        budget.Accept(1024);

        Assert.Equal(1024, budget.Used);
        Assert.Equal(ClipboardFormats.MaxTotalPayloadBytes - 1024, budget.Remaining);
    }

    [Fact]
    public void Rejects_bytes_exceeding_the_total_budget()
    {
        var budget = new PayloadBudget();
        budget.Accept(ClipboardFormats.MaxTotalPayloadBytes - 1);

        Assert.False(budget.CanAccept(2)); // would exceed by 1
        Assert.True(budget.CanAccept(1));
    }

    [Fact]
    public void Rejects_negative_requests()
    {
        Assert.False(new PayloadBudget().CanAccept(-1));
    }

    [Fact]
    public void Accept_throws_on_negative()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PayloadBudget().Accept(-5));
    }
}
