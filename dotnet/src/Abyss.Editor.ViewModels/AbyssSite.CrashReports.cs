using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Abyss.Editor.ViewModels;

/// <summary>A crash report sent to the website: what the editor's dialog shows, word for word.</summary>
public sealed partial class AbyssSite
{
    /// <summary>
    /// Sends a report of a session that never ended, as the account <paramref name="token"/> signs in as, or as no one
    /// where it is null; what the website calls the report.
    /// </summary>
    /// <exception cref="SiteException">The website refused it - <c>429</c> for a computer that sent too many - or could not be reached.</exception>
    public async Task<Guid> SendCrashReportAsync(CrashReport report, string? token, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(report);

        using HttpRequestMessage request = Asking(HttpMethod.Post, "/api/v1/crash-reports", token);
        var form = new MultipartFormDataContent();
        var log = new ByteArrayContent(Compressed(report.Log));
        log.Headers.ContentType = new MediaTypeHeaderValue("application/gzip");
        form.Add(log, "log", "log.gz");
        form.Add(new StringContent(report.Froze ? "Froze" : "Crashed"), "kind");
        form.Add(new StringContent(report.EngineVersion), "engineVersion");
        form.Add(new StringContent(report.System), "os");
        if (report.Adapter is { } adapter)
        {
            form.Add(new StringContent(adapter), "adapter");
        }

        if (report.Backend is { } backend)
        {
            form.Add(new StringContent(backend), "backend");
        }

        form.Add(new StringContent(report.Started.ToString("O", System.Globalization.CultureInfo.InvariantCulture)), "startedAt");
        if (report.Note is { } note)
        {
            form.Add(new StringContent(note), "note");
        }

        request.Content = form;
        using JsonDocument answer = await SendAsync(request, cancellationToken).ConfigureAwait(false)
            ?? throw new SiteException("The website did not say it had the report.");
        return Read(answer, root => root.TryGetProperty("id", out JsonElement id) && id.TryGetGuid(out Guid made)
            ? made
            : throw new SiteException("The website did not say what it called the report."));
    }

    private static byte[] Compressed(string text)
    {
        using var bytes = new MemoryStream();
        using (var gzip = new GZipStream(bytes, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(Encoding.UTF8.GetBytes(text));
        }

        return bytes.ToArray();
    }
}

/// <summary>A report of a session that never ended, as it is sent.</summary>
/// <param name="Froze">Whether its engine thread was frozen as it ended, rather than its process crashing.</param>
/// <param name="EngineVersion">The version of the editor whose session it was: <c>0.6.1</c>.</param>
/// <param name="System">The operating system and its architecture, as .NET says them.</param>
/// <param name="Adapter">The graphics adapter, where the engine said one.</param>
/// <param name="Backend">The graphics API, where the engine said one: <c>Vulkan</c>.</param>
/// <param name="Started">When the session began.</param>
/// <param name="Note">What the person says they were doing; null where they said nothing.</param>
/// <param name="Log">The session's log, as the dialog shows it.</param>
public sealed record CrashReport(
    bool Froze,
    string EngineVersion,
    string System,
    string? Adapter,
    string? Backend,
    DateTimeOffset Started,
    string? Note,
    string Log);
