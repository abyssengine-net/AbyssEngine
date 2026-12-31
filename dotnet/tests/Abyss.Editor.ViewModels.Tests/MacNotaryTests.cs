using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>What Apple's notary service answers a Mac app, as notarytool says it.</summary>
public sealed class MacNotaryTests
{
    /// <summary>
    /// The submission notarytool made is read from its JSON line, after what it said of the upload; nothing where it
    /// wrote none, or wrote something that is not JSON.
    /// </summary>
    [Fact]
    public void TheSubmissionIsReadFromNotarytoolsJson()
    {
        Assert.Equal(
            ("2efe2717-52ef-43a5-96dc-0797e4ca1041", MacNotary.Accepted, "Processing complete"),
            MacNotary.Submitted("Conducting pre-submission checks for Orbit.zip...\n{\"message\":\"Processing complete\",\"id\":\"2efe2717-52ef-43a5-96dc-0797e4ca1041\",\"status\":\"Accepted\"}\n"));
        Assert.Equal(("1f0c1e7a-0000-4000-8000-000000000000", "Invalid", null), MacNotary.Submitted("{\"id\":\"1f0c1e7a-0000-4000-8000-000000000000\",\"status\":\"Invalid\"}"));
        Assert.Equal((null, null, null), MacNotary.Submitted(string.Empty));
        Assert.Equal((null, null, null), MacNotary.Submitted("{not json"));
    }

    /// <summary>
    /// An app refused says its status and the issues the service's log names, each once, with the file in the app it is
    /// about; past five, the rest counted. With no issues, the log's summary.
    /// </summary>
    [Fact]
    public void ARefusalSaysTheLogsIssues()
    {
        const string Log = """
            {
              "logFormatVersion": 1,
              "status": "Invalid",
              "statusSummary": "Archive contains critical validation errors",
              "issues": [
                { "severity": "error", "path": "Orbit.zip/Orbit.app/Contents/MacOS/Orbit", "message": "The signature does not include a secure timestamp.", "architecture": "arm64" },
                { "severity": "error", "path": "Orbit.zip/Orbit.app/Contents/MacOS/Orbit", "message": "The signature does not include a secure timestamp.", "architecture": "x86_64" },
                { "severity": "error", "path": "Orbit.zip/Orbit.app/Contents/MacOS/Orbit", "message": "The executable does not have the hardened runtime enabled." }
              ]
            }
            """;
        Assert.Equal(
            "Apple's notary service refused the app (Invalid): The signature does not include a secure timestamp. (Contents/MacOS/Orbit); The executable does not have the hardened runtime enabled. (Contents/MacOS/Orbit)",
            MacNotary.Refusal("Invalid", "Processing complete", string.Empty, Log));

        string many = "{\"issues\":[" + string.Join(",", Enumerable.Range(1, 7).Select(n => $"{{\"message\":\"Issue {n}.\"}}")) + "]}";
        Assert.Equal(
            "Apple's notary service refused the app (Invalid): Issue 1.; Issue 2.; Issue 3.; Issue 4.; Issue 5.; and 2 more",
            MacNotary.Refusal("Invalid", null, string.Empty, many));

        Assert.Equal(
            "Apple's notary service refused the app (Rejected): Archive contains critical validation errors",
            MacNotary.Refusal("Rejected", null, string.Empty, "{\"statusSummary\":\"Archive contains critical validation errors\",\"issues\":null}"));
        Assert.Equal("Apple's notary service refused the app (Invalid): Processing complete", MacNotary.Refusal("Invalid", "Processing complete", string.Empty, null));
    }

    /// <summary>An app never sent, as where the API key is refused, says what notarytool said, its own "Error:" left off.</summary>
    [Fact]
    public void AnAppNeverSentSaysWhatNotarytoolSaid() => Assert.Equal(
        "the app could not be sent to Apple's notary service: HTTP status code: 401. Unable to authenticate. Invalid Authentication Credentials.",
        MacNotary.Refusal(null, null, "Error: HTTP status code: 401. Unable to authenticate. Invalid Authentication Credentials.\n", null));
}
