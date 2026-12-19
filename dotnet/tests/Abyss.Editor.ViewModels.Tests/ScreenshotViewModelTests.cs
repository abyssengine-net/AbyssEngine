using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Game panel's screenshots: what each asks the engine for - the size, the supersample, the
/// file and the clipboard - named by when it was taken in the game's own folder, and what the
/// status line says became of it.
/// </summary>
public sealed class ScreenshotViewModelTests : IDisposable
{
    private static readonly DateTime Taken = new(2026, 11, 7, 14, 32, 5);

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-screenshots-{Guid.NewGuid():N}", "Dress Up");
    private readonly List<string> _said = [];

    public ScreenshotViewModelTests() => Directory.CreateDirectory(Path.Combine(_game, "assets"));

    private string Root => Path.Combine(Path.GetDirectoryName(_game)!, "Pictures", "AbyssEngine");

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path.GetDirectoryName(_game)!, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private ScreenshotViewModel Shots(string? product = "DressUpMe")
    {
        if (product is not null)
        {
            new PlayerSettings { Product = product }.Write(_game);
        }

        var project = new ProjectViewModel();
        project.Scan(Path.Combine(_game, "assets"));
        return new ScreenshotViewModel(project, _said.Add, () => Root) { Now = () => Taken };
    }

    /// <summary>
    /// Taken as it is first set, a screenshot is the Game view's own size, drawn once, and saved in a
    /// folder of the game's own in Pictures/AbyssEngine, named by the game and when it was taken.
    /// </summary>
    [Fact]
    public void AScreenshotIsTheGameViewsOwnSizeSavedInTheGamesFolderNamedByWhenItWasTaken()
    {
        Assert.Equal("AbyssEngine", Path.GetFileName(ScreenshotViewModel.DefaultRoot));
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures, Environment.SpecialFolderOption.DoNotVerify), Path.GetDirectoryName(ScreenshotViewModel.DefaultRoot));

        ScreenshotViewModel shots = Shots();
        Assert.True(shots.Choice.Automatic);
        Assert.Equal(ScreenshotSaving.File, shots.Saving);
        Assert.Equal(Path.Combine(Root, "DressUpMe"), shots.Folder);

        Assert.True(shots.Take());
        Assert.Equal(new ScreenshotRequest(0, 0, 1, Path.Combine(Root, "DressUpMe", "DressUpMe 2026-11-07 14-32-05.png"), false), shots.NextRequest());
        Assert.Null(shots.NextRequest());
    }

    /// <summary>
    /// Two taken in the same second are numbered, as is one whose name a file has already, which is
    /// never written over; a name let go of once its screenshot is finished is the file's from then.
    /// </summary>
    [Fact]
    public void TwoTakenInOneSecondAreNumberedAndAFileThereIsNeverWrittenOver()
    {
        ScreenshotViewModel shots = Shots();
        string first = Path.Combine(Root, "DressUpMe", "DressUpMe 2026-11-07 14-32-05.png");

        shots.Take();
        shots.Take();
        ScreenshotRequest one = shots.NextRequest()!;
        ScreenshotRequest two = shots.NextRequest()!;
        Assert.Equal(first, one.Path);
        Assert.Equal(Path.Combine(Root, "DressUpMe", "DressUpMe 2026-11-07 14-32-05 2.png"), two.Path);

        // The first saved and finished: its name is its file's.
        shots.Started(one, 1);
        Directory.CreateDirectory(Path.GetDirectoryName(first)!);
        File.WriteAllText(first, "a picture");
        shots.Finished(1, kept: true);
        shots.Take();
        Assert.Equal(Path.Combine(Root, "DressUpMe", "DressUpMe 2026-11-07 14-32-05 3.png"), shots.NextRequest()!.Path);
    }

    /// <summary>A JPEG asked for is named as a PNG is, its extension .jpg, and numbered the same.</summary>
    [Fact]
    public void AJpegIsNamedAsAPngIsWithItsOwnExtension()
    {
        ScreenshotViewModel shots = Shots();
        shots.Format = ScreenshotFormat.Jpeg;
        shots.Take();
        shots.Take();

        Assert.Equal(Path.Combine(Root, "DressUpMe", "DressUpMe 2026-11-07 14-32-05.jpg"), shots.NextRequest()!.Path);
        Assert.Equal(Path.Combine(Root, "DressUpMe", "DressUpMe 2026-11-07 14-32-05 2.jpg"), shots.NextRequest()!.Path);
    }

    /// <summary>
    /// The size asked for is one of the list, or one of the person's own, turned where Rotate says;
    /// the supersample one of 1, 2 and 4; and Save and Copy, or Copy Only, put it on the clipboard,
    /// the second with no file.
    /// </summary>
    [Fact]
    public void TheSizeTheSupersampleAndHowItIsKeptAreAsSet()
    {
        ScreenshotViewModel shots = Shots();

        shots.Choice.Size = ViewSizes.Find(1920, 1080);
        shots.Supersample = 4;
        shots.Take();
        Assert.Equal((1920u, 1080u, 4u), Asked(shots));

        shots.Choice.Size = new CustomSizes().Remember(320, 200);
        shots.Choice.Rotated = true;
        shots.Supersample = 3;
        Assert.False(shots.Choice.Automatic);
        shots.Take();
        Assert.Equal((200u, 320u, 1u), Asked(shots));
        shots.Choice.Rotated = false;

        shots.Saving = ScreenshotSaving.FileAndClipboard;
        shots.Take();
        ScreenshotRequest both = shots.NextRequest()!;
        Assert.True(both.Copy);
        Assert.NotNull(both.Path);

        shots.Saving = ScreenshotSaving.Clipboard;
        shots.Take();
        ScreenshotRequest copied = shots.NextRequest()!;
        Assert.True(copied.Copy);
        Assert.Null(copied.Path);

        static (uint, uint, uint) Asked(ScreenshotViewModel shots)
        {
            ScreenshotRequest request = shots.NextRequest()!;
            return (request.Width, request.Height, request.Supersample);
        }
    }

    /// <summary>
    /// The status line says what became of each: saved, by its file's name, saved and copied, copied,
    /// not kept, the Logs panel saying why, or refused, saying why; and nothing of one it never asked for.
    /// </summary>
    [Fact]
    public void WhatBecameOfEachScreenshotIsSaid()
    {
        ScreenshotViewModel shots = Shots();
        uint id = 0;

        void TakeAndFinish(ScreenshotSaving saving, bool kept)
        {
            shots.Saving = saving;
            shots.Take();
            shots.Started(shots.NextRequest()!, ++id);
            Assert.Equal(1, shots.Waiting);
            shots.Finished(id, kept);
            Assert.Equal(0, shots.Waiting);
        }

        TakeAndFinish(ScreenshotSaving.File, kept: true);
        TakeAndFinish(ScreenshotSaving.FileAndClipboard, kept: true);
        TakeAndFinish(ScreenshotSaving.Clipboard, kept: true);
        TakeAndFinish(ScreenshotSaving.File, kept: false);
        shots.Finished(99, kept: true);
        shots.Take();
        shots.Refused(shots.NextRequest()!, "no camera of the game's is drawing, so there is nothing to take a picture of");

        Assert.Equal(
            [
                "Screenshot saved: DressUpMe 2026-11-07 14-32-05.png",
                "Screenshot saved and copied: DressUpMe 2026-11-07 14-32-05.png",
                "Screenshot copied",
                "The screenshot was not kept: the Logs panel says why",
                "No screenshot: no camera of the game's is drawing, so there is nothing to take a picture of",
            ],
            _said);
    }

    /// <summary>
    /// One an agent asks for is the Game view's own size, saved where it says, and said nowhere: what became
    /// of it is told to the agent alone - kept, not kept, or refused, saying why.
    /// </summary>
    [Fact]
    public async Task OneForAnAgentIsToldToItAndSaidNowhere()
    {
        ScreenshotViewModel shots = Shots();
        string path = Path.Combine(_game, "agent.png");

        Task<string?> kept = shots.TakeFor(path);
        ScreenshotRequest request = shots.NextRequest()!;
        Assert.Equal((0u, 0u, 1u, path, false), (request.Width, request.Height, request.Supersample, request.Path, request.Copy));
        shots.Started(request, 1);
        Assert.False(kept.IsCompleted);
        shots.Finished(1, kept: true);
        Assert.Null(await kept);

        Task<string?> lost = shots.TakeFor(path);
        shots.Started(shots.NextRequest()!, 2);
        shots.Finished(2, kept: false);
        Assert.Equal("the screenshot was not kept, and the editor's log says why", await lost);

        Task<string?> refused = shots.TakeFor(path);
        shots.Refused(shots.NextRequest()!, "there is no Game view to take a picture of");
        Assert.Equal("there is no Game view to take a picture of", await refused);

        Assert.Empty(_said);
    }

    /// <summary>
    /// One whose agent gave up waiting is never handed to the engine where it was not yet; and taken after,
    /// it is deleted, as nobody reads it. A file kept for a plain screenshot is never touched.
    /// </summary>
    [Fact]
    public async Task OneWhoseAgentGaveUpIsNotTakenOrIsDeleted()
    {
        ScreenshotViewModel shots = Shots();
        string waiting = Path.Combine(_game, "waiting.png");
        string taking = Path.Combine(_game, "taking.png");

        using (var giveUp = new CancellationTokenSource())
        {
            Task<string?> never = shots.TakeFor(waiting, giveUp.Token);
            await giveUp.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => never);
            Assert.Null(shots.NextRequest());
        }

        using (var giveUp = new CancellationTokenSource())
        {
            Task<string?> late = shots.TakeFor(taking, giveUp.Token);
            shots.Started(shots.NextRequest()!, 1);
            await giveUp.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => late);

            // The engine writes the file as it finishes, after the agent gave up.
            File.WriteAllBytes(taking, [1, 2, 3]);
            shots.Finished(1, kept: true);
            Assert.False(File.Exists(taking));
        }

        shots.Take();
        ScreenshotRequest plain = shots.NextRequest()!;
        Directory.CreateDirectory(Path.GetDirectoryName(plain.Path)!);
        File.WriteAllBytes(plain.Path!, [1, 2, 3]);
        shots.Started(plain, 2);
        shots.Finished(2, kept: true);
        Assert.True(File.Exists(plain.Path));
    }

    /// <summary>
    /// With no game open nothing is asked for, and the status line says so; and a game Player names
    /// nothing has its folder named after its own, as its executable is.
    /// </summary>
    [Fact]
    public void TheGamesFolderIsNamedAsItsExecutableAndNothingIsTakenWithNoGame()
    {
        var none = new ScreenshotViewModel(new ProjectViewModel(), _said.Add, () => Root);
        Assert.False(none.Take());
        Assert.Null(none.NextRequest());
        Assert.Equal(["No screenshot: there is no game open"], _said);

        ScreenshotViewModel shots = Shots(product: null);
        Assert.Equal("Dress Up", shots.GameName);
        Assert.Equal(Path.Combine(Root, "Dress Up"), shots.Folder);
    }

    /// <summary>
    /// The folder screenshots go in is the person's, in their editor's preferences: Pictures' own
    /// until one is chosen, written at once and read back, and Pictures' again once set to none.
    /// </summary>
    [Fact]
    public void TheFolderScreenshotsGoInIsThePersonsPreference()
    {
        string file = Path.Combine(Path.GetDirectoryName(_game)!, "editor.json");
        var preferences = new EditorPreferences(file);
        Assert.Equal(ScreenshotViewModel.DefaultRoot, preferences.Screenshots);
        Assert.Null(preferences.ScreenshotsFolder);

        preferences.SetScreenshotsFolder(Root);
        Assert.Equal(Root, new EditorPreferences(file).Screenshots);

        var project = new ProjectViewModel();
        project.Scan(Path.Combine(_game, "assets"));
        var shots = new ScreenshotViewModel(project, _said.Add, () => preferences.Screenshots);
        Assert.Equal(Path.Combine(Root, "Dress Up"), shots.Folder);

        preferences.SetScreenshotsFolder(null);
        Assert.Equal(ScreenshotViewModel.DefaultRoot, new EditorPreferences(file).Screenshots);
        Assert.Equal(ScreenshotViewModel.DefaultRoot, shots.Root);
    }

    /// <summary>
    /// The folder button shows the game's last screenshot, the newest PNG or JPEG in its folder,
    /// picked in its folder; and with none there opens the folder, made where it is not there yet.
    /// </summary>
    [Fact]
    public void TheFolderButtonShowsTheLastScreenshotOrOpensItsFolder()
    {
        ScreenshotViewModel shots = Shots();
        List<string> shown = [];
        List<string> opened = [];
        shots.RevealRequested += shown.Add;
        shots.OpenRequested += opened.Add;

        shots.Reveal();
        Assert.True(Directory.Exists(shots.Folder));
        Assert.Equal([shots.Folder], opened);
        Assert.Empty(shown);

        string older = Path.Combine(shots.Folder, "older.png");
        string newer = Path.Combine(shots.Folder, "newer.jpg");
        string notes = Path.Combine(shots.Folder, "notes.txt");
        File.WriteAllText(older, "a picture");
        File.WriteAllText(newer, "a picture");
        File.WriteAllText(notes, "not a picture");
        File.SetLastWriteTimeUtc(older, new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(newer, new DateTime(2026, 11, 2, 0, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(notes, new DateTime(2026, 11, 3, 0, 0, 0, DateTimeKind.Utc));

        shots.Reveal();
        Assert.Equal([newer], shown);
        Assert.Single(opened);
    }
}
