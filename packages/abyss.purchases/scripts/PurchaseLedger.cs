using System.Text;
using System.Text.Json;
using Abyss.Core;

namespace Abyss.Purchases;

/// <summary>
/// The purchases the game granted on this device: those not yet finished with the store, and the
/// last ones finished. Kept in the player's data, so a purchase the store tells of again - the game
/// stopped between granting it and finishing it, or the store said it twice - is finished without
/// being granted twice.
/// </summary>
/// <remarks>
/// Read once, as it is first asked, and written whole as it changes. Where the player's data can't be
/// read or written - no folder for it, or the platform refuses - it is kept for this run only, and
/// that is said once. Engine thread.
/// </remarks>
internal sealed class PurchaseLedger
{
    /// <summary>Its file, among the player's data.</summary>
    internal const string FileName = $"{Preferences.PackagesFolder}/abyss.purchases/granted.json";

    // A store tells a finished purchase again only soon after it was finished, as its finishing
    // reached it late; older ones are let go of, so the file stays small however many are bought.
    private const int FinishedKept = 256;

    private const string Source = "purchases";

    private readonly Func<string?> _read;
    private readonly Action<string> _write;
    private readonly HashSet<string> _granted = new(StringComparer.Ordinal);
    private readonly List<string> _finished = [];
    private bool _loaded;
    private bool _saidUnkept;

    /// <param name="read">Reads its file, null where there is none.</param>
    /// <param name="write">Writes its file whole.</param>
    internal PurchaseLedger(Func<string?> read, Action<string> write)
    {
        _read = read;
        _write = write;
    }

    /// <summary>One kept in <paramref name="preferences"/>, the player's data.</summary>
    internal static PurchaseLedger In(Preferences preferences) =>
        new(() => preferences.ReadText(FileName), text => preferences.WriteText(FileName, text));

    /// <summary>Whether <paramref name="transaction"/> was granted here, finished with the store or not.</summary>
    public bool WasGranted(string transaction)
    {
        Load();
        return _granted.Contains(transaction) || _finished.Contains(transaction, StringComparer.Ordinal);
    }

    /// <summary>Records <paramref name="transaction"/> as granted, before it is finished with the store.</summary>
    public void Granted(string transaction)
    {
        Load();
        if (_granted.Add(transaction))
        {
            Save();
        }
    }

    /// <summary>Records <paramref name="transaction"/> as finished with the store.</summary>
    public void Finished(string transaction)
    {
        Load();
        bool changed = _granted.Remove(transaction);
        if (!_finished.Contains(transaction, StringComparer.Ordinal))
        {
            _finished.Add(transaction);
            if (_finished.Count > FinishedKept)
            {
                _finished.RemoveRange(0, _finished.Count - FinishedKept);
            }

            changed = true;
        }

        if (changed)
        {
            Save();
        }
    }

    private void Load()
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        string? text;
        try
        {
            text = _read();
        }
        catch (Exception failed) when (failed is not OutOfMemoryException)
        {
            Unkept($"could not be read: {failed.Message}");
            return;
        }

        if (text is null)
        {
            return;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            JsonElement root = document.RootElement;
            foreach (JsonElement granted in Strings(root, "granted"))
            {
                _granted.Add(granted.GetString()!);
            }

            foreach (JsonElement finished in Strings(root, "finished"))
            {
                _finished.Add(finished.GetString()!);
            }
        }
        catch (Exception failed) when (failed is JsonException or InvalidOperationException)
        {
            _granted.Clear();
            _finished.Clear();
            Log.Write(LogSeverity.Warning, Source, $"{FileName} could not be read, so what was granted before is not known: {failed.Message}");
        }
    }

    private static IEnumerable<JsonElement> Strings(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out JsonElement list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String)
            : [];

    private void Save()
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssPurchases", 1);
            writer.WriteStartArray("granted");
            foreach (string granted in _granted.Order(StringComparer.Ordinal))
            {
                writer.WriteStringValue(granted);
            }

            writer.WriteEndArray();
            writer.WriteStartArray("finished");
            foreach (string finished in _finished)
            {
                writer.WriteStringValue(finished);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        try
        {
            _write(Encoding.UTF8.GetString(buffer.ToArray()));
        }
        catch (Exception failed) when (failed is not OutOfMemoryException)
        {
            Unkept($"could not be written: {failed.Message}");
        }
    }

    private void Unkept(string why)
    {
        if (!_saidUnkept)
        {
            _saidUnkept = true;
            Log.Write(LogSeverity.Warning, Source, $"{FileName} {why}. What is granted is kept for this run only, and a purchase the store tells of again after a restart may be granted again.");
        }
    }
}
