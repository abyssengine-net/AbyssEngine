using System.Buffers.Binary;
using System.Text;

namespace Abyss.Steam.Tests;

/// <summary>
/// Steam's structs as the SDK's headers lay them out on each platform: packed to 4 bytes on Linux and
/// macOS and to 8 on Windows, and each callback the package reads taken from its fields there.
/// </summary>
public sealed class SteamLayoutTests
{
    private static readonly SteamField Short = new(2, 2);
    private static readonly SteamField Double = new(8, 8);

    /// <summary>
    /// Steam's own check of its packing, steamclientpublic.h's <c>ValvePackingSentinel_t</c> of a
    /// <c>uint32</c>, a <c>uint64</c>, a <c>uint16</c> and a <c>double</c>: 24 bytes packed small, 32 packed large.
    /// </summary>
    [Fact]
    public void ValvesSentinelIsTheSizeSteamAssertsForEachPacking()
    {
        Assert.Equal(24, SteamLayout.SizeOf(4, SteamField.Int, SteamField.Long, Short, Double));
        Assert.Equal(32, SteamLayout.SizeOf(8, SteamField.Int, SteamField.Long, Short, Double));
        Assert.Equal(OperatingSystem.IsWindows() ? 8 : 4, SteamLayout.Here);
    }

    /// <summary>
    /// The structs the package reads have every field at the same place under either packing, the
    /// <c>CSteamID</c> after an <c>EResult</c> included, as it aligns to nothing; and <c>CallbackMsg_t</c>
    /// has its pointer at 8 either way, though it is 20 bytes on one and 24 on the other.
    /// </summary>
    [Fact]
    public void TheEventsReadAreLaidOutAlikeOnEveryPlatform()
    {
        foreach (int pack in (int[])[4, 8])
        {
            Assert.Equal([0, 1, 4, 8], SteamLayout.Offsets(pack, SteamEvents.Overlay));
            Assert.Equal([0, 8, 12], SteamLayout.Offsets(pack, SteamEvents.Received));
            Assert.Equal([0, 8], SteamLayout.Offsets(pack, SteamEvents.Stored));
            Assert.Equal([0, 8, 9, 140, 144], SteamLayout.Offsets(pack, SteamEvents.Achievement));
            Assert.Equal([0], SteamLayout.Offsets(pack, SteamEvents.Dlc));
            Assert.Equal([0, 4, 8, 16], SteamLayout.Offsets(pack, SteamEvents.Message));
        }

        Assert.Equal(20, SteamLayout.SizeOf(4, SteamEvents.Message));
        Assert.Equal(24, SteamLayout.SizeOf(8, SteamEvents.Message));
    }

    /// <summary>
    /// Where the packings differ: a <c>uint64</c> after a <c>uint8</c>, as in isteamuserstats.h's
    /// <c>LeaderboardScoreUploaded_t</c>, sits at 4 packed small and at 8 packed large, and all after it moves.
    /// </summary>
    [Fact]
    public void AWideFieldAfterANarrowOneMovesWithThePacking()
    {
        SteamField[] uploaded = [SteamField.Byte, SteamField.Long, SteamField.Int, SteamField.Byte, SteamField.Int, SteamField.Int];
        Assert.Equal([0, 4, 12, 16, 20, 24], SteamLayout.Offsets(4, uploaded));
        Assert.Equal([0, 8, 16, 20, 24, 28], SteamLayout.Offsets(8, uploaded));
        Assert.Equal(28, SteamLayout.SizeOf(4, uploaded));
        Assert.Equal(32, SteamLayout.SizeOf(8, uploaded));
    }

    /// <summary>Each callback the package reads gives what its fields say, under either packing; one cut short, or one it does not read, gives nothing.</summary>
    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    public void EachEventIsReadFromItsFields(int pack)
    {
        byte[] overlay = Laid(pack, SteamEvents.Overlay, 1, 1, 480, 1234);
        Assert.Equal(new SteamEvent.Overlay(true), SteamEvents.Read(SteamEvents.OverlayActivated, overlay, pack));
        overlay[0] = 0;
        Assert.Equal(new SteamEvent.Overlay(false), SteamEvents.Read(SteamEvents.OverlayActivated, overlay, pack));

        byte[] received = Laid(pack, SteamEvents.Received, 480, 1, 76561197960287930);
        Assert.Equal(new SteamEvent.StatsReceived(480, 1, 76561197960287930), SteamEvents.Read(SteamEvents.StatsReceived, received, pack));

        byte[] stored = Laid(pack, SteamEvents.Stored, 480, 8);
        Assert.Equal(new SteamEvent.StatsStored(480, 8), SteamEvents.Read(SteamEvents.StatsStored, stored, pack));

        byte[] achievement = Laid(pack, SteamEvents.Achievement, 480, 0, "ACH_WIN_ONE_GAME", 3, 10);
        Assert.Equal(new SteamEvent.AchievementStored(480, "ACH_WIN_ONE_GAME", 3, 10), SteamEvents.Read(SteamEvents.AchievementStored, achievement, pack));

        byte[] dlc = Laid(pack, SteamEvents.Dlc, 110902);
        Assert.Equal(new SteamEvent.DlcInstalled(110902), SteamEvents.Read(SteamEvents.DlcInstalled, dlc, pack));

        Assert.Equal(new SteamEvent.Closing(), SteamEvents.Read(SteamEvents.Shutdown, [0], pack));
        Assert.Null(SteamEvents.Read(SteamEvents.StatsReceived, received.AsSpan(0, 19), pack));
        Assert.Null(SteamEvents.Read(SteamEvents.AchievementStored, achievement.AsSpan(0, 147), pack));
        Assert.Null(SteamEvents.Read(SteamEvents.OverlayActivated + 1, overlay, pack));
    }

    /// <summary>A struct of <paramref name="fields"/> packed to <paramref name="pack"/>, each holding the value given for it, as Steam would write it.</summary>
    private static byte[] Laid(int pack, SteamField[] fields, params object[] values)
    {
        int[] at = SteamLayout.Offsets(pack, fields);
        var bytes = new byte[SteamLayout.SizeOf(pack, fields)];
        for (int i = 0; i < fields.Length; i++)
        {
            Span<byte> field = bytes.AsSpan(at[i], fields[i].Size);
            switch (values[i])
            {
                case string text:
                    Encoding.UTF8.GetBytes(text, field);
                    break;
                case long or ulong when fields[i].Size == 8:
                    BinaryPrimitives.WriteUInt64LittleEndian(field, Convert.ToUInt64(values[i], System.Globalization.CultureInfo.InvariantCulture));
                    break;
                case int value when fields[i].Size == 8:
                    BinaryPrimitives.WriteUInt64LittleEndian(field, (ulong)value);
                    break;
                case int value when fields[i].Size == 4:
                    BinaryPrimitives.WriteInt32LittleEndian(field, value);
                    break;
                case int value:
                    field[0] = (byte)value;
                    break;
            }
        }

        return bytes;
    }
}
