// Runs again a workflow run whose only failures are jobs GitHub dropped for want of a runner, as the
// rerun-dropped workflow does for every Build and Packages run that fails:
//
//     dotnet run tools/rerun-dropped.cs -- <run id> [--dry-run]
//
// GitHub's macOS arm64 runners are scarce: a job waits for one in steps of five minutes, and one no runner
// took within about 15 is dropped ("The job was not acquired by Runner of type hosted even after multiple
// attempts"), failing the run though nothing in it failed. Such a run's failed jobs, and what needs them,
// are run again, and the run watched until it passes or fails for a reason of its own, at most until its
// sixth attempt. A run that failed for anything else is left as it is: that failure is real.
//
// The run is watched here, not by the next workflow_run event: a run started again with a workflow's own
// token starts no new workflow run when it ends (GitHub's rule for that token).
//
// GITHUB_TOKEN is a token with the actions write and checks read permissions, GITHUB_REPOSITORY the
// repository, owner/name. With --dry-run, each attempt of the run is only judged, and nothing is started.
// The token is never written out.

using System.Net.Http.Headers;
using System.Text.Json;

const int LastAttempt = 6;
const string NotAcquired = "not acquired by Runner";

bool dry = args.Contains("--dry-run");
string[] rest = [.. args.Where(arg => arg != "--dry-run")];
if (rest.Length != 1 || !long.TryParse(rest[0], out long run))
{
    Console.Error.WriteLine("Usage: dotnet run tools/rerun-dropped.cs -- <run id> [--dry-run]");
    return 2;
}

string token = Environment.GetEnvironmentVariable("GITHUB_TOKEN") is { Length: > 0 } given ? given
    : throw new InvalidOperationException("GITHUB_TOKEN is not set.");
string repository = Environment.GetEnvironmentVariable("GITHUB_REPOSITORY") is { Length: > 0 } named ? named
    : throw new InvalidOperationException("GITHUB_REPOSITORY is not set.");

using var http = new HttpClient { BaseAddress = new Uri($"https://api.github.com/repos/{repository}/"), Timeout = TimeSpan.FromMinutes(2) };
http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
http.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
// GitHub refuses a request with no User-Agent.
http.DefaultRequestHeaders.UserAgent.ParseAdd("AbyssRerunDropped/1");

if (dry)
{
    int latest = (await Run()).Attempt;
    for (int each = 1; each <= latest; each++)
    {
        using JsonDocument read = JsonDocument.Parse(await Get($"actions/runs/{run}/attempts/{each}"));
        string? ended = read.RootElement.GetProperty("conclusion").GetString();
        Console.WriteLine($"Attempt {each}: {ended ?? "not ended"}.");
        if (ended == "failure")
        {
            Console.WriteLine(await WhyNotDropped(each) is { } why ? $"  Not run again: {why}" : "  Every failed job was dropped for want of a runner: it would be run again.");
        }
    }

    return 0;
}

while (true)
{
    (string status, string? conclusion, int attempt) = await Run();
    if (status != "completed")
    {
        await Task.Delay(TimeSpan.FromMinutes(1));
        continue;
    }

    Console.WriteLine($"Run {run}, attempt {attempt}: {conclusion}.");
    if (conclusion != "failure")
    {
        return 0;
    }

    string? why = await WhyNotDropped(attempt);
    if (why is not null)
    {
        Console.WriteLine($"Not run again: {why}");
        return 0;
    }

    if (attempt >= LastAttempt)
    {
        Console.WriteLine($"::warning::Run {run} was dropped for want of a runner {attempt} times; not run again.");
        return 0;
    }

    HttpResponseMessage started = await http.PostAsync($"actions/runs/{run}/rerun-failed-jobs", null);
    Console.WriteLine(started.IsSuccessStatusCode
        ? $"Its failed jobs run again, as attempt {attempt + 1}."
        : $"Running it again was refused ({(int)started.StatusCode}); waiting for an attempt started otherwise.");

    // The run's next attempt, whoever started it; none within five minutes, and there is nothing to watch.
    DateTime until = DateTime.UtcNow.AddMinutes(5);
    while ((await Run()).Attempt == attempt)
    {
        if (DateTime.UtcNow > until)
        {
            Console.WriteLine($"::warning::No attempt after {attempt} began; run {run} is left as it is.");
            return 0;
        }

        await Task.Delay(TimeSpan.FromSeconds(20));
    }
}

// The run's status, conclusion and latest attempt.
async Task<(string Status, string? Conclusion, int Attempt)> Run()
{
    using JsonDocument read = JsonDocument.Parse(await Get($"actions/runs/{run}"));
    JsonElement root = read.RootElement;
    return (root.GetProperty("status").GetString()!, root.GetProperty("conclusion").GetString(), root.GetProperty("run_attempt").GetInt32());
}

// Why the attempt's failure is not one of jobs GitHub dropped; null where it is. A dropped job was cancelled
// before it ran a step, with GitHub's annotation saying no runner took it; skipped jobs are what needed one.
async Task<string?> WhyNotDropped(int attempt)
{
    using JsonDocument read = JsonDocument.Parse(await Get($"actions/runs/{run}/attempts/{attempt}/jobs?per_page=100"));
    var failed = read.RootElement.GetProperty("jobs").EnumerateArray()
        .Where(job => job.GetProperty("conclusion").GetString() is not ("success" or "skipped"))
        .Select(job => (Id: job.GetProperty("id").GetInt64(), Name: job.GetProperty("name").GetString(),
            Conclusion: job.GetProperty("conclusion").GetString(), Steps: job.TryGetProperty("steps", out JsonElement steps) ? steps.GetArrayLength() : 0))
        .ToList();
    if (failed.Count == 0)
    {
        return "no job of it failed.";
    }

    foreach (var job in failed)
    {
        if (job.Conclusion != "cancelled" || job.Steps > 0)
        {
            return $"{job.Name} ended {job.Conclusion} after {job.Steps} steps.";
        }

        using JsonDocument notes = JsonDocument.Parse(await Get($"check-runs/{job.Id}/annotations"));
        if (!notes.RootElement.EnumerateArray().Any(note => note.GetProperty("message").GetString()?.Contains(NotAcquired, StringComparison.Ordinal) == true))
        {
            return $"{job.Name} was cancelled, not for want of a runner.";
        }

        Console.WriteLine($"{job.Name}: no runner took it.");
    }

    return null;
}

// A GitHub API answer, read again once on a failure of GitHub's own or of the network.
async Task<string> Get(string path)
{
    for (int tried = 1; ; tried++)
    {
        try
        {
            HttpResponseMessage answer = await http.GetAsync(path);
            if (answer.IsSuccessStatusCode || (int)answer.StatusCode < 500 || tried == 2)
            {
                answer.EnsureSuccessStatusCode();
                return await answer.Content.ReadAsStringAsync();
            }
        }
        catch (HttpRequestException) when (tried < 2)
        {
        }
        catch (TaskCanceledException) when (tried < 2)
        {
        }

        await Task.Delay(TimeSpan.FromSeconds(30));
    }
}
