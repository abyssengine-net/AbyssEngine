using System.Numerics;
using Abyss.Core;

namespace Abyss.Ads;

/// <summary>
/// What Test Ads draws over the editor's Game view, as a phone draws a network's ads over a game: a
/// gray stand-in for the banner shown, at its edge, and the full-screen ad or the consent form shown
/// covering the whole game, with the buttons that answer it.
/// </summary>
internal static class TestAdsOverlay
{
    private static readonly Vector4 BannerColor = new(0.62f, 0.63f, 0.66f, 1f);
    private static readonly Vector4 BannerText = new(0.1f, 0.1f, 0.12f, 1f);
    private static readonly Vector4 CoverColor = new(0.07f, 0.08f, 0.1f, 1f);
    private static readonly Vector4 DimColor = new(0f, 0f, 0f, 0.6f);
    private static readonly Vector4 FormColor = new(0.16f, 0.17f, 0.2f, 1f);
    private static readonly Vector4 TextColor = new(0.95f, 0.95f, 0.97f, 1f);

    /// <summary>A full-screen ad's buttons, top to bottom, and what each answers.</summary>
    private static readonly (string Label, TestAdAnswer Answer)[] Answers =
    [
        ("Watched##test-ads", TestAdAnswer.Watched),
        ("Closed Early##test-ads", TestAdAnswer.ClosedEarly),
        ("Failed##test-ads", TestAdAnswer.Failed),
    ];

    public static void Draw(GameViewUi ui, TestAds ads, SafeArea safe)
    {
        Vector2 screen = ui.Screen;
        if (ads.BannerPlace(screen, safe) is { } banner && ads.Banner is { } slot)
        {
            ui.Rect(banner.At, banner.Size, BannerColor);
            ui.Text(banner.At, banner.Size, ads.MadeForChildren ? $"Test Ad: {slot.Key}, for children" : $"Test Ad: {slot.Key}", BannerText);
        }

        if (ads.Showing is { } showing)
        {
            ui.CoverGame();
            ui.Rect(Vector2.Zero, screen, CoverColor);
            string kind = showing.Slot.Kind == AdKind.Rewarded ? "Test Rewarded Ad" : "Test Interstitial";
            ui.Text(new Vector2(0f, screen.Y * 0.2f), new Vector2(screen.X, screen.Y * 0.2f), $"{kind}\n{showing.Slot.Key}", TextColor);
            float unit = MathF.Min(screen.X, screen.Y);
            float tall = (Answers.Length * unit * 0.1f) + ((Answers.Length - 1) * unit * 0.03f);
            int pressed = Buttons(ui, screen, MathF.Min(screen.Y * 0.5f, screen.Y - safe.Bottom - tall - (unit * 0.03f)), [.. Answers.Select(answer => answer.Label)]);
            if (pressed >= 0)
            {
                TestAds.Answer(showing, Answers[pressed].Answer);
            }
        }
        else if (ads.Form is { } form)
        {
            ui.CoverGame();
            ui.Rect(Vector2.Zero, screen, DimColor);
            float unit = MathF.Min(screen.X, screen.Y);
            var panel = new Vector2(unit * 0.8f, unit * 0.6f);
            Vector2 corner = (screen - panel) / 2f;
            ui.Rect(corner, panel, FormColor);
            ui.Text(corner, new Vector2(panel.X, panel.Y * 0.45f), "Test Consent Form", TextColor);
            int pressed = Buttons(ui, screen, corner.Y + (panel.Y * 0.45f), ["Consent##test-ads", "Do Not Consent##test-ads"]);
            if (pressed >= 0)
            {
                TestAds.Answer(form, consented: pressed == 0);
            }
        }
    }

    /// <summary>Buttons one under another from <paramref name="top"/> down, across the screen's middle, sized by its shorter side.</summary>
    /// <returns>Which was pressed, from 0; -1 for none.</returns>
    private static int Buttons(GameViewUi ui, Vector2 screen, float top, string[] labels)
    {
        float unit = MathF.Min(screen.X, screen.Y);
        var size = new Vector2(unit * 0.6f, unit * 0.1f);
        float gap = unit * 0.03f;
        int pressed = -1;
        for (int at = 0; at < labels.Length; at++)
        {
            var place = new Vector2((screen.X - size.X) / 2f, top + (at * (size.Y + gap)));
            if (ui.Button(place, size, labels[at]))
            {
                pressed = at;
            }
        }

        return pressed;
    }
}
