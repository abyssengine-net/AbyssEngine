namespace Abyss.Editor.ViewModels.Tests;

/// <summary>What the status line knows of AI agents: whether one is at work, and the tool it called last.</summary>
public sealed class AgentActivityTests
{
    /// <summary>
    /// An agent is at work while a call runs, and for <see cref="AgentActivity.Lingers"/> after its last
    /// ended, as it thinks between calls; never before any call.
    /// </summary>
    [Fact]
    public void AnAgentIsAtWorkWhileACallRunsAndAWhileAfter()
    {
        var agents = new AgentActivity();
        long now = Environment.TickCount64;
        long lingers = (long)AgentActivity.Lingers.TotalMilliseconds;
        Assert.False(agents.Busy(now));
        Assert.Null(agents.Tool);

        agents.Called("hierarchy");
        Assert.True(agents.Busy(now + (lingers * 10)));
        Assert.Equal("hierarchy", agents.Tool);

        agents.Ended();
        long ended = Environment.TickCount64;
        Assert.True(agents.Busy(ended + lingers - 1));
        Assert.False(agents.Busy(ended + lingers + 1000));
        Assert.Equal("hierarchy", agents.Tool);
    }

    /// <summary>Two calls at once keep it at work until both have ended; the tool shown is the last called.</summary>
    [Fact]
    public void TwoCallsAtOnceKeepItAtWorkUntilBothEnd()
    {
        var agents = new AgentActivity();
        agents.Called("logs");
        agents.Called("screenshot");
        agents.Ended();

        long later = Environment.TickCount64 + ((long)AgentActivity.Lingers.TotalMilliseconds * 10);
        Assert.True(agents.Busy(later));
        Assert.Equal("screenshot", agents.Tool);

        agents.Ended();
        Assert.False(agents.Busy(later));
    }
}
