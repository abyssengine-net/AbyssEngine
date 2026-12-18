using System.Buffers.Binary;
using System.Text;

namespace Abyss.Steam;

/// <summary>
/// A field of one of Steam's structs: its size, and the alignment its type asks for, which Steam's
/// packing may lower.
/// </summary>
/// <param name="Size">Its bytes.</param>
/// <param name="Alignment">What its type aligns to, packing aside.</param>
internal readonly record struct SteamField(int Size, int Alignment)
{
    /// <summary>A <c>uint8</c> or a <c>bool</c>.</summary>
    public static readonly SteamField Byte = new(1, 1);

    /// <summary>A <c>uint32</c>, an <c>int32</c>, an <c>AppId_t</c> or an <c>EResult</c>.</summary>
    public static readonly SteamField Int = new(4, 4);

    /// <summary>A <c>uint64</c>, such as a game's ID or a <c>SteamAPICall_t</c>.</summary>
    public static readonly SteamField Long = new(8, 8);

    /// <summary>A pointer, on the 64-bit systems the engine builds for.</summary>
    public static readonly SteamField Pointer = new(8, 8);

    /// <summary>A <c>CSteamID</c>: 8 bytes, which steamclientpublic.h declares under <c>#pragma pack( push, 1 )</c>, so it aligns to nothing.</summary>
    public static readonly SteamField SteamId = new(8, 1);

    /// <summary>A <c>char</c> array of <paramref name="count"/>.</summary>
    public static SteamField Chars(int count) => new(count, 1);
}

/// <summary>
/// Where the fields of Steam's structs are. Steam packs every callback struct to 4 bytes on Linux and
/// macOS and to 8 on Windows (steamclientpublic.h: <c>VALVE_CALLBACK_PACK_SMALL</c> and
/// <c>_LARGE</c>), so a field of 8 bytes after one of 4 sits at a different place on each.
/// </summary>
internal static class SteamLayout
{
    /// <summary>The packing of Steam's callback structs where the game runs: 8 on Windows, else 4.</summary>
    public static int Here => OperatingSystem.IsWindows() ? 8 : 4;

    /// <summary>The offset of each of <paramref name="fields"/>, in order, packed to <paramref name="pack"/>.</summary>
    public static int[] Offsets(int pack, params ReadOnlySpan<SteamField> fields)
    {
        var offsets = new int[fields.Length];
        int at = 0;
        for (int i = 0; i < fields.Length; i++)
        {
            int align = Math.Min(fields[i].Alignment, pack);
            at = (at + align - 1) / align * align;
            offsets[i] = at;
            at += fields[i].Size;
        }

        return offsets;
    }

    /// <summary>The size of a struct of <paramref name="fields"/> packed to <paramref name="pack"/>, its end rounded up to its widest field's alignment.</summary>
    public static int SizeOf(int pack, params ReadOnlySpan<SteamField> fields)
    {
        int[] offsets = Offsets(pack, fields);
        int end = fields.Length == 0 ? 1 : offsets[^1] + fields[^1].Size;
        int align = 1;
        foreach (SteamField field in fields)
        {
            align = Math.Max(align, Math.Min(field.Alignment, pack));
        }

        return (end + align - 1) / align * align;
    }
}

/// <summary>
/// Steam's callbacks the package reads, each from its struct as the SDK's headers lay it out: the
/// callback's number (<c>k_iCallback</c>, its interface's base plus its own) and its fields.
/// </summary>
internal static class SteamEvents
{
    /// <summary><c>GameOverlayActivated_t</c>, isteamfriends.h: <c>k_iSteamFriendsCallbacks + 31</c>.</summary>
    public const int OverlayActivated = 331;

    /// <summary><c>SteamShutdown_t</c>, isteamutils.h: <c>k_iSteamUtilsCallbacks + 4</c>.</summary>
    public const int Shutdown = 704;

    /// <summary><c>DlcInstalled_t</c>, isteamapps.h: <c>k_iSteamAppsCallbacks + 5</c>.</summary>
    public const int DlcInstalled = 1005;

    /// <summary><c>UserStatsReceived_t</c>, isteamuserstats.h: <c>k_iSteamUserStatsCallbacks + 1</c>.</summary>
    public const int StatsReceived = 1101;

    /// <summary><c>UserStatsStored_t</c>: <c>k_iSteamUserStatsCallbacks + 2</c>.</summary>
    public const int StatsStored = 1102;

    /// <summary><c>UserAchievementStored_t</c>: <c>k_iSteamUserStatsCallbacks + 3</c>.</summary>
    public const int AchievementStored = 1103;

    /// <summary>The longest API name of a stat or an achievement, its ending zero counted: <c>k_cchStatNameMax</c>.</summary>
    public const int NameMax = 128;

    /// <summary><c>{ uint8 m_bActive; bool m_bUserInitiated; AppId_t m_nAppID; uint32 m_dwOverlayPID; }</c></summary>
    public static readonly SteamField[] Overlay = [SteamField.Byte, SteamField.Byte, SteamField.Int, SteamField.Int];

    /// <summary><c>{ uint64 m_nGameID; EResult m_eResult; CSteamID m_steamIDUser; }</c></summary>
    public static readonly SteamField[] Received = [SteamField.Long, SteamField.Int, SteamField.SteamId];

    /// <summary><c>{ uint64 m_nGameID; EResult m_eResult; }</c></summary>
    public static readonly SteamField[] Stored = [SteamField.Long, SteamField.Int];

    /// <summary><c>{ uint64 m_nGameID; bool m_bGroupAchievement; char m_rgchAchievementName[128]; uint32 m_nCurProgress; uint32 m_nMaxProgress; }</c></summary>
    public static readonly SteamField[] Achievement = [SteamField.Long, SteamField.Byte, SteamField.Chars(NameMax), SteamField.Int, SteamField.Int];

    /// <summary><c>{ AppId_t m_nAppID; }</c></summary>
    public static readonly SteamField[] Dlc = [SteamField.Int];

    /// <summary>
    /// <c>CallbackMsg_t</c>, steam_api_internal.h, which manual dispatch fills in: <c>{ HSteamUser m_hSteamUser;
    /// int m_iCallback; uint8 *m_pubParam; int m_cubParam; }</c>.
    /// </summary>
    public static readonly SteamField[] Message = [SteamField.Int, SteamField.Int, SteamField.Pointer, SteamField.Int];

    /// <summary>
    /// What a callback of number <paramref name="callback"/> says, read from its struct as packed to
    /// <paramref name="pack"/>; null for one the package does not read, or one shorter than its struct.
    /// </summary>
    public static SteamEvent? Read(int callback, ReadOnlySpan<byte> data, int pack)
    {
        switch (callback)
        {
            case OverlayActivated when Fits(data, pack, Overlay):
                return new SteamEvent.Overlay(data[Offsets(pack, Overlay)[0]] != 0);

            case StatsReceived when Fits(data, pack, Received):
            {
                int[] at = Offsets(pack, Received);
                return new SteamEvent.StatsReceived(Long(data, at[0]), Int(data, at[1]), Long(data, at[2]));
            }

            case StatsStored when Fits(data, pack, Stored):
            {
                int[] at = Offsets(pack, Stored);
                return new SteamEvent.StatsStored(Long(data, at[0]), Int(data, at[1]));
            }

            case AchievementStored when Fits(data, pack, Achievement):
            {
                int[] at = Offsets(pack, Achievement);
                return new SteamEvent.AchievementStored(Long(data, at[0]), Text(data.Slice(at[2], NameMax)), (uint)Int(data, at[3]), (uint)Int(data, at[4]));
            }

            case DlcInstalled when Fits(data, pack, Dlc):
                return new SteamEvent.DlcInstalled((uint)Int(data, Offsets(pack, Dlc)[0]));

            case Shutdown:
                return new SteamEvent.Closing();

            default:
                return null;
        }
    }

    private static int[] Offsets(int pack, SteamField[] fields) => SteamLayout.Offsets(pack, fields);

    private static bool Fits(ReadOnlySpan<byte> data, int pack, SteamField[] fields)
    {
        int[] at = SteamLayout.Offsets(pack, fields);
        return data.Length >= at[^1] + fields[^1].Size;
    }

    // Steam's structs are the platform's own, and every platform the engine builds for is little-endian.
    private static ulong Long(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadUInt64LittleEndian(data[at..]);

    private static int Int(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadInt32LittleEndian(data[at..]);

    /// <summary>A string Steam wrote into a fixed array: UTF-8 up to its first zero.</summary>
    private static string Text(ReadOnlySpan<byte> chars)
    {
        int end = chars.IndexOf((byte)0);
        return Encoding.UTF8.GetString(end < 0 ? chars : chars[..end]);
    }
}
