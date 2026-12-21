using Abyss.Core;
using Abyss.Editor.ViewModels;
using Abyss.Native;

namespace Abyss.Editor.App;

/// <summary>What the game's, the model preview's and the canvas' views show, and the screenshots and videos taken of them.</summary>
internal static partial class Program
{
    /// <summary>
    /// Draws the game's own cameras at the Game panel's size, and tells the panel how many there are.
    /// </summary>
    /// <remarks>
    /// The size is in physical pixels, like the Scene panel's rectangle, since a texture is measured in
    /// physical pixels and the interface in logical ones; it is sent every frame, which costs nothing
    /// until it changes (<see cref="World.ShowGameIn"/>). The panel paints the texture from the next
    /// frame, once the engine has made it. A hidden panel leaves the texture as it was, and the game's
    /// cameras keep drawing into it, which costs GPU time.
    /// </remarks>
    private static void ShowGame(World world, Panels panels, VideoViewModel video, float scale)
    {
        panels.GameCameras = world.GameCameras();
        panels.UnseenSprites = world.UnseenSprites();

        // Nothing points the game's cameras at the texture until there is one, and until then they
        // draw into the window - over the Scene panel, and the editor's camera stands aside for
        // them. So there is one from the first frame, at a 16:9 size until the panel is first shown
        // and says its own.
        (float Width, float Height) size = panels.GameView ?? (640f, 360f);
        if (panels.GameView is null && panels.GameShown)
        {
            return;
        }

        // While a video holds the Game view, at its size and scale, whatever the panel does meanwhile.
        if (video.Held is { } held)
        {
            world.ShowGameIn(Panels.GameTexture, held.Width, held.Height, held.Scale);
            panels.GameShown = true;
            panels.GameScale = held.Scale;
            panels.GamePixels = (held.Width, held.Height);
            return;
        }

        // A size picked: the game drawn at it, as a window of that size at 100% would show it, and the
        // panel fitting the picture into itself.
        if (panels.GameFixed is { } drawnAt)
        {
            world.ShowGameIn(Panels.GameTexture, drawnAt.Width, drawnAt.Height, 1f);
            panels.GameShown = true;
            panels.GameScale = 1f;
            panels.GamePixels = drawnAt;
            return;
        }

        uint wide = (uint)MathF.Max(MathF.Round(size.Width * scale), 1f);
        uint tall = (uint)MathF.Max(MathF.Round(size.Height * scale), 1f);

        world.ShowGameIn(Panels.GameTexture, wide, tall, scale);
        panels.GameShown = true;
        panels.GameScale = scale;
        panels.GamePixels = (wide, tall);
    }

    /// <summary>
    /// Hands the screenshots asked for since the last frame to the engine, and what it has taken
    /// back to the editor, which says what became of each; see <see cref="ScreenshotViewModel"/>.
    /// </summary>
    private static void TakeScreenshots(World world, EditorViewModel editor)
    {
        ScreenshotViewModel shots = editor.Screenshots;
        while (shots.NextRequest() is { } request)
        {
            try
            {
                shots.Started(request, world.TakeScreenshot(request.Width, request.Height, request.Supersample, request.Path, request.Copy));
            }
            catch (AbyssException refused)
            {
                shots.Refused(request, refused.Detail);
            }
        }

        while (world.FinishedScreenshot() is { } finished)
        {
            shots.Finished(finished.Id, finished.Kept);
        }
    }

    /// <summary>How many frames a video asked for waits for the game to play before it is given up.</summary>
    private const int VideoStartFrames = 240;

    /// <summary>
    /// Moves the video the Game panel asked for on by a frame: once the game plays, the Game view held at
    /// its size - the one set, or the view's own as it is - and the video started the frame after, when
    /// the view is drawn at it; how much of it is kept said as it records; stopped when asked or when the
    /// game stops; and what the engine finished said. See <see cref="VideoViewModel"/>.
    /// </summary>
    private static void RecordVideos(World world, EditorViewModel editor, Panels panels, float scale)
    {
        VideoViewModel video = editor.Video;
        bool playing = editor.Play.IsPlaying;
        switch (video.Phase)
        {
            case VideoPhase.Starting when !playing:
                if (video.Wait() > VideoStartFrames)
                {
                    video.Refused("the game did not start playing");
                }

                break;

            case VideoPhase.Starting when video.Held is null:
                if (video.Choice.Pixels is { } size)
                {
                    video.Hold(size.Width, size.Height, 1f);
                }
                else if (panels.GameFixed is { } drawnAt)
                {
                    video.Hold(drawnAt.Width, drawnAt.Height, 1f);
                }
                else if (panels.GamePixels is { } pixels)
                {
                    video.Hold(pixels.Width, pixels.Height, scale);
                }

                break;

            case VideoPhase.Starting when video.Request is { } request && video.Held is { } held && panels.GamePixels == (held.Width, held.Height):
                try
                {
                    video.Started(world.StartRecording(request.Path, request.Fps, request.Quality, request.Steady, request.Sound, request.Cursor));
                }
                catch (AbyssException refused)
                {
                    video.Refused(refused.Detail);
                }

                break;

            case VideoPhase.Recording when video.StopAsked || !playing:
                world.StopRecording();
                video.Stopping();
                break;

            case VideoPhase.Recording:
                video.Kept(world.Recording().Seconds);
                break;
        }

        while (world.FinishedRecording() is { } finished)
        {
            video.Finished(finished.Id, finished.Pictures, finished.Written, finished.Path);
        }
    }

    /// <summary>
    /// Has the preview's camera draw a model's picture at the size its inspector drew it this frame,
    /// or stop drawing where none was: a model's inspector shows it, and nothing else.
    /// </summary>
    /// <remarks>
    /// Saying the same size at every frame costs nothing until it changes, as the Game view's does. The
    /// panel paints the texture only once it exists, which is the frame after the first size.
    /// </remarks>
    private static void ShowPreview(World world, Panels panels, float scale)
    {
        if (panels.PreviewView is not { } size)
        {
            if (panels.PreviewShown)
            {
                world.HidePreview(EditorPreview.Inspector);
                panels.PreviewShown = false;
            }

            return;
        }

        uint wide = (uint)MathF.Max(MathF.Round(size.Width * scale), 1f);
        uint tall = (uint)MathF.Max(MathF.Round(size.Height * scale), 1f);

        world.ShowPreviewIn(EditorPreview.Inspector, Panels.ModelTexture, wide, tall, scale);
        panels.PreviewShown = true;
    }

    /// <summary>
    /// Has the Package Manager preview's camera draw a store page's model at the size its gallery's stage drew it this
    /// frame, or stop drawing where none was; as <see cref="ShowPreview"/> does for a model's inspector.
    /// </summary>
    private static void ShowStoreModel(World world, Panels panels, float scale)
    {
        if (panels.StoreModelView is not { } size)
        {
            if (panels.StoreModelShown)
            {
                world.HidePreview(EditorPreview.PackageManager);
                panels.StoreModelShown = false;
            }

            return;
        }

        uint wide = (uint)MathF.Max(MathF.Round(size.Width * scale), 1f);
        uint tall = (uint)MathF.Max(MathF.Round(size.Height * scale), 1f);

        world.ShowPreviewIn(EditorPreview.PackageManager, Panels.StoreModelTexture, wide, tall, scale);
        panels.StoreModelShown = true;
    }

    /// <summary>
    /// Has the texture a render texture's Inspector paints show the picture of the one it showed this
    /// frame, as its cameras draw it: given once for each render texture picked, and kept between.
    /// </summary>
    /// <remarks>
    /// One the engine refuses is said once and not asked for again until another is picked; the
    /// Inspector paints the texture only where the engine shows the picture.
    /// </remarks>
    internal static void ShowRenderTexture(World world, Panels panels)
    {
        if (panels.RenderTextureView is not { } path || panels.RenderTextureBound?.Path == path)
        {
            return;
        }

        try
        {
            world.ShowImageIn(Panels.RenderTextureTexture, world.LoadImage(path));
            panels.RenderTextureBound = (path, true);
        }
        catch (AbyssException refused)
        {
            Log.Write(LogSeverity.Warning, "render texture", $"{path}'s picture cannot be shown: {refused.Message}");
            panels.RenderTextureBound = (path, false);
        }
    }

    /// <summary>Moves the editor's camera to a window, if it is not already there.</summary>
    private static void Aim(World world, WindowId window, ref WindowId current)
    {
        if (window == current)
        {
            return;
        }

        world.SetCameraWindow(window);
        current = window;
    }

    /// <summary>
    /// Has the canvas draw the UI document open on its own into the picture the Scene panel shows,
    /// at the size it shows it and as the screen it chose; stops it while none is open.
    /// </summary>
    /// <remarks>Saying the same at every frame costs nothing until something changes, as the Game view's does.</remarks>
    private static void ShowCanvas(World world, EditorViewModel editor, Panels panels, float scale)
    {
        if (editor.Stage is not { IsUi: true } open || panels.CanvasView is not { } view)
        {
            if (panels.CanvasShown)
            {
                world.HideUiCanvas();
                panels.CanvasShown = false;
            }

            return;
        }

        uint wide = (uint)MathF.Max(MathF.Round(view.Width * scale), 1f);
        uint tall = (uint)MathF.Max(MathF.Round(view.Height * scale), 1f);
        world.ShowUiCanvasIn(open.Scene, Panels.CanvasTexture, wide, tall, view.Screen);
        panels.CanvasShown = true;
    }
}
