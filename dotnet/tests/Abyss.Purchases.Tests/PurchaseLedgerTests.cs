namespace Abyss.Purchases.Tests;

/// <summary>
/// What the game granted on a device: kept as granted until finished, read back by the next run, the
/// finished kept to a bound; a file that can't be read starts empty, and player's data that can't be
/// written keeps it for the run.
/// </summary>
public sealed class PurchaseLedgerTests
{
    /// <summary>Granted and finished are kept in the player's data, and read back as the next run asks.</summary>
    [Fact]
    public void WhatWasGrantedIsReadBackByTheNextRun()
    {
        var kept = new Kept();
        PurchaseLedger ledger = kept.Ledger();
        Assert.False(ledger.WasGranted("a"));
        ledger.Granted("a");
        ledger.Granted("b");
        ledger.Finished("b");

        PurchaseLedger next = kept.Ledger();
        Assert.True(next.WasGranted("a"));
        Assert.True(next.WasGranted("b"));
        Assert.False(next.WasGranted("c"));
        Assert.Contains("\"granted\"", kept.Text);
    }

    /// <summary>Only the last finished are kept, so the file stays small however many are bought; one granted and unfinished is never let go of.</summary>
    [Fact]
    public void OnlyTheLastFinishedAreKept()
    {
        var kept = new Kept();
        PurchaseLedger ledger = kept.Ledger();
        ledger.Granted("unfinished");
        for (int bought = 0; bought < 300; bought++)
        {
            ledger.Finished($"t{bought}");
        }

        PurchaseLedger next = kept.Ledger();
        Assert.False(next.WasGranted("t0"));
        Assert.False(next.WasGranted("t43"));
        Assert.True(next.WasGranted("t44"));
        Assert.True(next.WasGranted("t299"));
        Assert.True(next.WasGranted("unfinished"));
    }

    /// <summary>A file that can't be read starts empty; player's data that can't be written keeps what was granted for the run.</summary>
    [Fact]
    public void WhatCannotBeReadOrWrittenIsKeptForTheRun()
    {
        var broken = new Kept { Text = "{ not json" };
        PurchaseLedger fresh = broken.Ledger();
        Assert.False(fresh.WasGranted("a"));
        fresh.Granted("a");
        Assert.True(broken.Ledger().WasGranted("a"));

        var nowhere = new Kept { Refuses = true };
        PurchaseLedger ledger = nowhere.Ledger();
        ledger.Granted("a");
        Assert.True(ledger.WasGranted("a"));
        Assert.Null(nowhere.Text);
    }
}
