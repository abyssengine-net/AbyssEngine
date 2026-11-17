namespace Abyss.Core;

/// <summary>
/// A game in a browser, as the engine needs to know it: one thread, which the page lends it a frame
/// at a time.
/// </summary>
/// <remarks>
/// <para>
/// <b>Its C# is compiled to WebAssembly against WASI</b>, which the page answers (see the engine's
/// <c>abyss_core::web</c>): <see cref="OperatingSystem.IsWasi"/> is what it is, the browser being
/// the host WASI is given by.
/// </para>
/// <para>
/// <b>There is no other thread.</b> What the engine hands to another one on a desktop — a scene
/// read off the frame, a schedule's systems run side by side — is done on the one there is, as it
/// is asked for (<see cref="OffFrame{T}"/>).
/// </para>
/// <para>
/// <b>Its frame loop starts and returns</b>: the page draws its frames and calls the game for
/// each, and the world lives on after <see cref="World.RunFrameLoop"/> has returned; see there.
/// </para>
/// </remarks>
internal static class Browser
{
    /// <summary>Whether this is a game in a browser.</summary>
    public static bool IsHost { get; } = OperatingSystem.IsWasi() || OperatingSystem.IsBrowser();

    /// <summary>
    /// Work to be done off the frame: on the thread pool, or in a browser on this thread now, the
    /// task done as it returns, faulted with what it threw.
    /// </summary>
    public static Task<T> OffFrame<T>(Func<T> work)
    {
        if (!IsHost)
        {
            return Task.Run(work);
        }

        try
        {
            return Task.FromResult(work());
        }
        catch (Exception failed)
        {
            return Task.FromException<T>(failed);
        }
    }

    /// <summary>As <see cref="OffFrame{T}(Func{T})"/>, for work that gives nothing back.</summary>
    public static Task OffFrame(Action work) => OffFrame<bool>(() =>
    {
        work();
        return true;
    });
}
