using System.Text.Json;

namespace Abyss.Core.Tests;

/// <summary>
/// The C# half of the calls between a package and its Java, off Android where there is no Java: a
/// call for a task fails as a call for a value throws, what Java called runs at the next step in its
/// order with what it throws said, and an export is said to have no Java to be bound to.
/// </summary>
[Collection(ProfilerCollection.Name)]
public sealed class JavaCallsTests
{
    /// <summary>A call for a task fails at once with what a call for a value throws, and a task's null is refused where its method says it gives none.</summary>
    [Fact]
    public async Task ACallForATaskFailsWhereThereIsNoJava()
    {
        Assert.Throws<PlatformNotSupportedException>(() => JavaCalls.CallVoid("acme.billing.Billing", "connect", []));

        Task<string?> asked = JavaCalls.CallStringAsync("acme.billing.Billing", "query", [JavaArgument.Of("gems"), JavaArgument.Of(3)]);
        Assert.True(asked.IsFaulted);
        PlatformNotSupportedException refused = await Assert.ThrowsAsync<PlatformNotSupportedException>(() => asked);
        Assert.Contains("acme.billing.Billing.query", refused.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<PlatformNotSupportedException>(() => JavaCalls.CallVoidAsync("acme.billing.Billing", "acknowledge", []));

        JavaException none = await Assert.ThrowsAsync<JavaException>(() => JavaCalls.NotNull(Task.FromResult<string?>(null), "acme.billing.Billing.query"));
        Assert.StartsWith("acme.billing.Billing.query returned null", none.Message, StringComparison.Ordinal);
        Assert.Equal("gems", await JavaCalls.NotNull(Task.FromResult<string?>("gems"), "acme.billing.Billing.query"));
    }

    /// <summary>JSON a task of Java's gives is read when it finishes: Java's null as JSON's, or refused by the method's name where it may not be null.</summary>
    [Fact]
    public async Task JsonJavaGivesLaterIsReadWhenItComes()
    {
        static int ReadInt(ref Utf8JsonReader reader) => JSCalls.ReadInt(ref reader);

        Assert.Equal(7, await JavaCalls.ReadJsonAsync(Task.FromResult<string?>("7"), ReadInt, "acme.billing.Billing.count"));
        Assert.Equal(0, await JavaCalls.ReadJsonAsync(Task.FromResult<string?>(null), ReadInt, null));

        JavaException refused = await Assert.ThrowsAsync<JavaException>(() => JavaCalls.ReadJsonAsync(Task.FromResult<string?>(null), ReadInt, "acme.billing.Billing.count"));
        Assert.StartsWith("acme.billing.Billing.count returned null", refused.Message, StringComparison.Ordinal);
        JavaException wrong = await Assert.ThrowsAsync<JavaException>(() => JavaCalls.ReadJsonAsync(Task.FromResult<string?>("\"seven\""), ReadInt, null));
        Assert.StartsWith("Java gave \"seven\", which is no Int32", wrong.Message, StringComparison.Ordinal);
    }

    /// <summary>What Java called waits for the next step, then runs in the order Java called it, one that throws said in the log and the rest still run.</summary>
    [Fact]
    public void WhatJavaCalledRunsAtTheNextStepInItsOrder()
    {
        LogReader reader = LogReader.FromNow();
        List<string> ran = [];
        JavaCalls.Later("Shop.First", () => ran.Add("first"));
        JavaCalls.Later("Shop.Buy", () => throw new InvalidOperationException("no store"));
        JavaCalls.Later("Shop.Second", () => ran.Add("second"));
        Assert.Empty(ran);

        JavaCalls.Step();
        Assert.Equal(["first", "second"], ran);
        JavaCalls.Step();
        Assert.Equal(["first", "second"], ran);

        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Severity == LogSeverity.Error && entry.Message.StartsWith("A [JavaExport] method Java called threw", StringComparison.Ordinal) && entry.Message.Contains("no store", StringComparison.Ordinal));
    }

    /// <summary>An export is bound at the next step, and where there is no Java to bind it to, that is said once.</summary>
    [Fact]
    public void AnExportWithNoJavaIsSaid()
    {
        LogReader reader = LogReader.FromNow();
        JavaCalls.Export("acme.billing.Billing", "bought", "(Ljava/lang/String;)V", 1);
        JavaCalls.Step();
        JavaCalls.Step();

        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Single(said, entry => entry.Severity == LogSeverity.Error && entry.Message.StartsWith("acme.billing.Billing.bought cannot call its [JavaExport] method", StringComparison.Ordinal));
    }
}
