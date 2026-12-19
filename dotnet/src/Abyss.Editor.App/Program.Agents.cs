using Abyss.Core;
using Abyss.Editor.Agents;
using Abyss.Editor.ViewModels;
using Abyss.Tooling;

namespace Abyss.Editor.App;

/// <summary>The editor as AI agents reach it: its server started with the game, and stopped with the editor.</summary>
internal static partial class Program
{
    /// <summary>
    /// Starts answering AI agents for the game <paramref name="editor"/> has open, at the address its
    /// <c>.mcp.json</c> names or a new one, and writes where into the game's files agents read; null once
    /// started where it could not be. Off the engine's thread, as binding a port and writing files take
    /// their time, and the editor is drawn meanwhile.
    /// </summary>
    private static Task<AgentServer?> AnswerAgents(EditorViewModel editor, IEngineGateway engine)
    {
        string home = editor.Project.Home;
        AgentAddress address = AgentAddress.Of(home) ?? AgentAddress.New();
        var tools = new EditorTools(editor, engine);
        string game = GameBuilder.NameOf(home);

        return Task.Run(async () =>
        {
            try
            {
                AgentServer server = await AgentServer.StartAsync(address, tools, game).ConfigureAwait(false);
                server.Address.WriteInto(home);
                editor.Agents.Address = server.Address;
                Log.Write(LogSeverity.Info, AgentServer.Source, $"AI agents reach the editor at {server.Address.Url}");
                return server;
            }
            catch (IOException refused)
            {
                Log.Write(LogSeverity.Warning, AgentServer.Source, $"AI agents cannot reach the editor: {refused.Message}");
                return null;
            }
        });
    }

    /// <summary>
    /// Stops answering agents, before the editor goes or starts again: a call on its way is answered as
    /// failed, and the port is free for the next editor of the game.
    /// </summary>
    private static void StopAnswering(Task<AgentServer?>? agents)
    {
        if (agents is null)
        {
            return;
        }

        try
        {
            // A few seconds at most: a server still starting is waited for, as it would hold the port.
            if (agents.Wait(TimeSpan.FromSeconds(5)) && agents.Result is { } server)
            {
                server.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(5));
            }
        }
        catch (AggregateException failed)
        {
            Log.Write(LogSeverity.Warning, AgentServer.Source, $"the server for AI agents did not stop cleanly: {failed.InnerException?.Message}");
        }
    }
}
