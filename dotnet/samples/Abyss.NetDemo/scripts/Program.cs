namespace Abyss.NetDemo;

/// <summary>Players on one field, each a dot, over the network.</summary>
/// <remarks>
/// <code>
/// dotnet run --project dotnet/samples/Abyss.NetDemo -- --host               // host: serve and play
/// dotnet run --project dotnet/samples/Abyss.NetDemo -- --join 127.0.0.1     // join it
/// dotnet run --project dotnet/samples/Abyss.NetDemo -- --serve --headless   // a dedicated server
/// </code>
/// In the game, H hosts, J joins this machine, Esc stops; W, A, S, D or the arrows move the dot. Built for the web, its
/// page opened with <c>?join=address</c> joins that server over a WebSocket, and with <c>?code=code</c> the game of that
/// code through the relay; there, H hosts through the relay, its code in the log. On a phone, it hosts as it starts.
/// </remarks>
internal static class Program
{
    /// <summary>Plays the game.</summary>
    /// <remarks>Single-apartment for the window system.</remarks>
    [STAThread]
    private static int Main(string[] args) => AbyssGame.Run(args);
}
