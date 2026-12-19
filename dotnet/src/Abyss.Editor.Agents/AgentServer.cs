using System.Net;
using Abyss.Core;
using Abyss.Editor.ViewModels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using ModelContextProtocol.AspNetCore;

namespace Abyss.Editor.Agents;

/// <summary>
/// The editor as AI agents reach it: a Model Context Protocol server over Streamable HTTP on
/// 127.0.0.1, at the game's <see cref="AgentAddress"/>, offering <see cref="EditorTools"/>.
/// </summary>
/// <remarks>
/// <para>
/// Stateless, as the protocol's 2026-07-28 revision is: each request stands alone, so an agent goes on
/// as before when the editor is restarted. Clients of earlier revisions, which open with
/// <c>initialize</c>, are answered too.
/// </para>
/// <para>
/// Only this computer reaches it: it listens on the loopback address alone, and refuses a request
/// whose Host is not this computer, or whose Origin is a web page's, as the protocol asks of a local
/// server against DNS rebinding (Streamable HTTP, Security Warning). A browser cannot send the JSON
/// the protocol is made of to another site without asking first, which it is refused.
/// </para>
/// </remarks>
public sealed class AgentServer : IAsyncDisposable
{
    /// <summary>How many ports are tried, the address's own and then others picked, before giving up.</summary>
    private const int Tries = 5;

    private readonly WebApplication _app;

    private AgentServer(WebApplication app, AgentAddress address)
    {
        _app = app;
        Address = address;
    }

    /// <summary>Where it answers: the address it was given, or the one it moved to when that port was taken.</summary>
    public AgentAddress Address { get; }

    /// <summary>
    /// Starts answering agents at <paramref name="address"/>, or, where its port is taken, at another it
    /// picks; port 0 takes one the system picks, as a test does.
    /// </summary>
    /// <param name="address">Where to answer.</param>
    /// <param name="tools">What agents may call.</param>
    /// <param name="game">What the game is called, said to a call meant for another game's editor.</param>
    /// <param name="cancellationToken">Gives up starting.</param>
    /// <exception cref="IOException">No port could be had.</exception>
    public static async Task<AgentServer> StartAsync(AgentAddress address, EditorTools tools, string game, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(tools);

        for (int tried = 1; ; tried++)
        {
            WebApplication app = Build(address, tools, game);
            try
            {
                await app.StartAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (IOException taken) when (tried < Tries && address.Port != 0)
            {
                await app.DisposeAsync().ConfigureAwait(false);
                Log.Write(LogSeverity.Info, Source, $"port {address.Port} is taken ({taken.Message}), so agents are answered at another");
                address = address with { Port = AgentAddress.NewPort() };
                continue;
            }

            if (address.Port == 0)
            {
                string bound = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
                address = address with { Port = new Uri(bound).Port };
            }

            return new AgentServer(app, address);
        }
    }

    /// <summary>Where what is said of the server comes from in the log.</summary>
    public const string Source = "agents";

    /// <summary>
    /// Why a request is refused before it reaches the protocol, or null for one let through: a Host that
    /// is not this computer, or an Origin that is a web page's.
    /// </summary>
    /// <param name="host">The request's Host, without its port.</param>
    /// <param name="origin">Its Origin headers; none from an agent, which is no browser.</param>
    internal static string? Refusal(string host, StringValues origin)
    {
        if (!Here(host))
        {
            return "the editor answers only requests addressed to this computer";
        }

        foreach (string? each in origin)
        {
            if (each is null || !Uri.TryCreate(each, UriKind.Absolute, out Uri? page) || page.Scheme is not ("http" or "https") || !Here(page.Host))
            {
                return "the editor answers no web page";
            }
        }

        return null;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync().ConfigureAwait(false);
        await _app.DisposeAsync().ConfigureAwait(false);
    }

    private static bool Here(string host) =>
        host is "127.0.0.1" or "localhost" or "[::1]" or "::1";

    private static WebApplication Build(AgentAddress address, EditorTools tools, string game)
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory,
        });

        // What ASP.NET Core would say goes nowhere: the editor is no console program, and what goes wrong
        // in a call is said to the agent that made it.
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, address.Port));
        builder.Services
            .AddMcpServer(options =>
            {
                options.ServerInfo = new() { Name = "AbyssEngine editor", Version = EngineVersion.Current };
                options.ServerInstructions =
                    "The AbyssEngine editor, with the user's game open. Call editor_state first. Entities are named by the ids " +
                    "hierarchy gives; inspect writes an entity's components as the game's .scene files do. logs holds what the " +
                    "game and the editor said, and the errors of the game's script builds; screenshot shows the Game view.";
            })
            .WithHttpTransport(transport => transport.SessionMode = HttpServerSessionMode.Stateless)
            .WithTools(tools.All());

        WebApplication app = builder.Build();
        app.Use(async (context, next) =>
        {
            if (Refusal(context.Request.Host.Host, context.Request.Headers.Origin) is { } refused)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsync(refused).ConfigureAwait(false);
                return;
            }

            await next(context).ConfigureAwait(false);
        });

        app.MapMcp(address.Path);

        // A call to another key is meant for another game's editor, with this port in its file: said so,
        // which game is open here, rather than a bare 404.
        app.MapFallback(async context =>
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            await context.Response.WriteAsync($"this is the editor of {game}, which answers at another address: the game's .mcp.json names it").ConfigureAwait(false);
        });

        return app;
    }
}
