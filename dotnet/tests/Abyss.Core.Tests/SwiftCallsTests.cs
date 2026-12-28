namespace Abyss.Core.Tests;

/// <summary>
/// The C# half of the calls between a package and its Swift, as Swift's side settles and calls them
/// from threads of its own: a call for a task finishes only at the next step, with what Swift gave, or
/// failed with what it threw or with the nil its method refused; and what Swift called runs at the next
/// step, in its order, with what it throws said.
/// </summary>
public sealed class SwiftCallsTests
{
    /// <summary>
    /// A task finishes at the next step, not as Swift settles it, with the value Swift gave; failed with
    /// a SwiftException with what Swift threw, or with the nil a method that gives none refuses; and a
    /// call settled twice, or one no call waits for, is passed over.
    /// </summary>
    [Fact]
    public async Task ATaskFinishesAtTheNextStepWithWhatSwiftSettled()
    {
        long fetched = SwiftCalls.Later(static settled => SwiftCalls.Text(settled.Bytes) ?? SwiftCalls.ReturnedNull<string>("Purchases.fetch"), out Task<string> fetch);
        long counted = SwiftCalls.Later(static settled => (int)settled.Integer, out Task<int> count);
        long rated = SwiftCalls.Later(static settled => settled.Real, out Task<double> rate);
        long failed = SwiftCalls.Later(static settled => settled.Bytes, out Task<byte[]?> fail);
        long refused = SwiftCalls.Later(static settled => SwiftCalls.Text(settled.Bytes) ?? SwiftCalls.ReturnedNull<string>("Purchases.nothing"), out Task<string> refuse);

        // From a thread of their own, as a Swift task settles them.
        await Task.Run(() =>
        {
            Settle(fetched, true, 0, 0, "product 💎"u8.ToArray());
            Settle(counted, true, 42, 0, null);
            Settle(rated, true, 0, 0.25, null);
            Settle(failed, false, 0, 0, "no such product"u8.ToArray());
            Settle(refused, true, 0, 0, null);
            Settle(counted, true, 7, 0, null);
            Settle(long.MaxValue, true, 1, 0, null);
        });
        Assert.False(fetch.IsCompleted);
        Assert.False(count.IsCompleted);

        SwiftCalls.Step();
        Assert.Equal("product 💎", await fetch);
        Assert.Equal(42, await count);
        Assert.Equal(0.25, await rate);
        Assert.Equal("no such product", (await Assert.ThrowsAsync<SwiftException>(() => fail)).Message);
        Assert.StartsWith("Purchases.nothing returned nil", (await Assert.ThrowsAsync<SwiftException>(() => refuse)).Message, StringComparison.Ordinal);
    }

    /// <summary>What Swift called waits for the next step, then runs in the order Swift called it, one that throws said in the log and the rest still run.</summary>
    [Fact]
    public void WhatSwiftCalledRunsAtTheNextStepInItsOrder()
    {
        LogReader reader = LogReader.FromNow();
        List<string> ran = [];
        SwiftCalls.Later("Shop.First", () => ran.Add("first"));
        SwiftCalls.Later("Shop.Buy", () => throw new InvalidOperationException("no store"));
        SwiftCalls.Later("Shop.Second", () => ran.Add("second"));
        Assert.Empty(ran);

        SwiftCalls.Step();
        Assert.Equal(["first", "second"], ran);
        SwiftCalls.Step();
        Assert.Equal(["first", "second"], ran);

        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Severity == LogSeverity.Error && entry.Message.StartsWith("A [SwiftExport] method Swift called threw", StringComparison.Ordinal) && entry.Message.Contains("no store", StringComparison.Ordinal));
    }

    /// <summary>A call settled through the C function Swift's side is given, as a Swift task calls it.</summary>
    private static unsafe void Settle(long call, bool ok, long integer, double real, byte[]? bytes)
    {
        var settle = (delegate* unmanaged<long, byte, long, double, byte*, int, void>)SwiftCalls.Settle;
        fixed (byte* data = bytes)
        {
            settle(call, ok ? (byte)1 : (byte)0, integer, real, data, bytes?.Length ?? -1);
        }
    }
}
