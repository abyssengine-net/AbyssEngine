using System.Text.Json;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What Apple's notary service answers a Mac app sent to it, as Xcode's <c>notarytool</c> says it: whether it was taken,
/// and, where it was not, why, from the service's log of the app.
/// </summary>
public static class MacNotary
{
    /// <summary>The status of an app the notary service took, whose ticket can be stapled to it.</summary>
    public const string Accepted = "Accepted";

    /// <summary>How many of the log's issues a refusal says, the rest counted.</summary>
    private const int IssuesSaid = 5;

    /// <summary>
    /// The submission <c>notarytool submit --wait --output-format json</c> says it made: its id, and the status the
    /// service gave it once it was done, such as <see cref="Accepted"/> or <c>Invalid</c>, with its message; nulls
    /// where it says none, as where it could not send the app at all.
    /// </summary>
    /// <param name="output">What it wrote to standard output: a JSON object, on its last line.</param>
    public static (string? Id, string? Status, string? Message) Submitted(string output)
    {
        ArgumentNullException.ThrowIfNull(output);
        string? line = output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).LastOrDefault(said => said.StartsWith('{'));
        if (line is null)
        {
            return (null, null, null);
        }

        try
        {
            using var json = JsonDocument.Parse(line);
            JsonElement root = json.RootElement;
            return root.ValueKind == JsonValueKind.Object
                ? (Text(root, "id"), Text(root, "status"), Text(root, "message"))
                : (null, null, null);
        }
        catch (JsonException)
        {
            return (null, null, null);
        }
    }

    /// <summary>
    /// What a build says of an app the notary service did not take: where it was sent and refused, its status and the
    /// issues its log names, each with the file in the app it is about; where it was never sent, what
    /// <c>notarytool</c> said.
    /// </summary>
    /// <param name="status">The status the service gave the submission; null where none was made.</param>
    /// <param name="message">What <c>notarytool</c> said of the submission, from its JSON; null for nothing.</param>
    /// <param name="errors">What <c>notarytool</c> wrote to standard error.</param>
    /// <param name="log">The service's log of the submission, as <c>notarytool log</c> writes it; null where there is none.</param>
    public static string Refusal(string? status, string? message, string errors, string? log)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (status is null)
        {
            string said = string.Join(" ", errors.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.StartsWith("Error: ", StringComparison.Ordinal) ? line[7..] : line));
            return $"the app could not be sent to Apple's notary service: {(said.Length > 0 ? said : message ?? "notarytool said nothing")}";
        }

        (string? summary, IReadOnlyList<string> issues) = Logged(log);
        string why = issues.Count > 0
            ? string.Join("; ", issues.Take(IssuesSaid)) + (issues.Count > IssuesSaid ? $"; and {issues.Count - IssuesSaid} more" : string.Empty)
            : summary ?? message ?? "its log says no more";
        return $"Apple's notary service refused the app ({status}): {why}";
    }

    /// <summary>
    /// The log's summary and its issues, each its message and, where it names one, the file in the app it is about, as
    /// <c>message (Contents/MacOS/Orbit)</c>, the zip's and the app's names left off the path; none for a log not read.
    /// </summary>
    private static (string? Summary, IReadOnlyList<string> Issues) Logged(string? log)
    {
        if (string.IsNullOrWhiteSpace(log))
        {
            return (null, []);
        }

        try
        {
            using var json = JsonDocument.Parse(log);
            JsonElement root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return (null, []);
            }

            var issues = new List<string>();
            if (root.TryGetProperty("issues", out JsonElement listed) && listed.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement issue in listed.EnumerateArray())
                {
                    if (issue.ValueKind == JsonValueKind.Object && Text(issue, "message") is { } said)
                    {
                        string? path = Text(issue, "path");
                        string about = path is null ? said : $"{said} ({InApp(path)})";
                        if (!issues.Contains(about, StringComparer.Ordinal))
                        {
                            issues.Add(about);
                        }
                    }
                }
            }

            return (Text(root, "statusSummary"), issues);
        }
        catch (JsonException)
        {
            return (null, []);
        }
    }

    /// <summary>A path in the zip sent, <c>Orbit.zip/Orbit.app/Contents/MacOS/Orbit</c>, as the app's own: <c>Contents/MacOS/Orbit</c>.</summary>
    private static string InApp(string path)
    {
        int app = path.IndexOf(".app/", StringComparison.Ordinal);
        return app >= 0 ? path[(app + 5)..] : path;
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : null;
}
