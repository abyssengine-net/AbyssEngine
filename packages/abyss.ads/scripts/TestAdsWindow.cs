using Abyss.Core;

namespace Abyss.Ads;

/// <summary>
/// The Test Ads window: what it is set to, the full-screen ad or the consent form shown and the answers
/// to it, what the player answered, and what is loaded as the game plays.
/// </summary>
/// <remarks>
/// Pressing a button changes Test Ads, never the world, mid-draw: what the game is told of it comes back
/// to it as the engine's posted code, between frames.
/// </remarks>
internal static class TestAdsWindow
{
    public static void Draw(EditorUi ui, TestAds ads)
    {
        bool noFill = ads.NoFill;
        if (ui.Toggle("No Fill", ref noFill))
        {
            ads.NoFill = noFill;
        }

        bool withoutAsking = ads.ShowWithoutAsking;
        if (ui.Toggle("Show Without Asking", ref withoutAsking))
        {
            ads.ShowWithoutAsking = withoutAsking;
        }

        bool required = ads.ConsentRequired;
        if (ui.Toggle("Consent Required", ref required))
        {
            ads.ConsentRequired = required;
        }

        if (ads.Showing is { } showing)
        {
            ui.Heading($"Showing {showing.Slot.Key}");
            Answer(ui, showing, "Watched", TestAdAnswer.Watched);
            Answer(ui, showing, "Closed Early", TestAdAnswer.ClosedEarly);
            Answer(ui, showing, "Failed", TestAdAnswer.Failed);
        }

        if (ads.Form is { } form)
        {
            ui.Heading("Consent Form");
            if (ui.Button("Consent"))
            {
                TestAds.Answer(form, consented: true);
            }

            if (ui.Button("Do Not Consent"))
            {
                TestAds.Answer(form, consented: false);
            }
        }

        if (ads.ConsentRequired || ads.Consent != TestConsent.NotAsked)
        {
            ui.Heading("Consent");
            ui.Row(
                ads.Consent switch
                {
                    TestConsent.Consented => "Consented",
                    TestConsent.Refused => "Did Not Consent",
                    _ => "Not Asked",
                },
                ads.Consent == TestConsent.NotAsked ? EditorIcon.Info : EditorIcon.Check);
            if (ads.Consent != TestConsent.NotAsked && ui.Button("Forget Consent"))
            {
                ads.ForgetConsent();
            }
        }

        if (ads.Playing && (ads.Loaded.Count > 0 || ads.Banner is not null))
        {
            ui.Heading("Loaded");
            foreach (AdSlotKey slot in ads.Loaded.OrderBy(slot => slot.Name, StringComparer.Ordinal))
            {
                ui.Row($"{slot}##loaded", EditorIcon.Check);
            }

            if (ads.Banner is { } banner)
            {
                ui.Row($"{banner.Key}, shown##banner", EditorIcon.Check);
            }
        }
    }

    private static void Answer(EditorUi ui, TestShow showing, string label, TestAdAnswer answer)
    {
        if (ui.Button(label))
        {
            TestAds.Answer(showing, answer);
        }
    }
}
