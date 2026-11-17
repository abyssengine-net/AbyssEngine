namespace Abyss.Core;

/// <summary>
/// The name a scene writes beside a string a field names, <c>Menu.Play</c>: its table's class in code
/// and its entry's name, read from the table's file as it is now. For whoever reads the file; a load
/// goes by the identities.
/// </summary>
internal static class StringNames
{
    private static readonly Lock Gate = new();
    private static readonly Dictionary<string, (DateTime Written, StringTable? Table)> Kept = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The name of the entry <paramref name="entry"/> of the table <paramref name="table"/>; null where either is not found.</summary>
    internal static string? Of(AssetDatabase database, AssetGuid table, uint entry)
    {
        if (database.PathOf(table) is not { } path || database.FileOf(path) is not { } file)
        {
            return null;
        }

        StringTable? read;
        lock (Gate)
        {
            DateTime written = File.Exists(file) ? File.GetLastWriteTimeUtc(file) : default;
            if (!Kept.TryGetValue(file, out (DateTime Written, StringTable? Table) kept) || kept.Written != written)
            {
                try
                {
                    kept = (written, StringTable.Parse(File.ReadAllText(file)));
                }
                catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or FormatException)
                {
                    kept = (written, null);
                }

                Kept[file] = kept;
            }

            read = kept.Table;
        }

        if (read?.FindId(entry) is not { } named)
        {
            return null;
        }

        string tableClass = StringTable.ClassNames(database.Files.Select(known => known.Path).Where(StringTable.Is)).GetValueOrDefault(path, "Strings");
        return $"{tableClass}.{named.Key}";
    }
}
