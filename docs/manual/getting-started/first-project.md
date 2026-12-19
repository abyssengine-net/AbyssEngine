# Your first project

Create a game from a template, open it in the editor and press Play.

## Create a project

1. In the Hub, click **Projects**, then **New Project**.
2. Under **Editor version**, pick an installed editor. To install one, see [Install an engine version](install.md#install-an-engine-version).
3. Pick a template.
4. Enter a **Project name**.
5. Under **Location**, choose where the project folder goes.
6. Under **Version control**, pick **None** or **Git**. Git creates a repository with the template as its first commit.
7. Click **Create Project**.

The Hub creates the project and opens it in the editor.

| Template | Contents |
| --- | --- |
| **3D Game** | A `Main` scene with a camera and a directional light. Uses the Physics 2D and Physics 3D packages. |
| **2D Game** | A `Main` scene with a 2D camera. Opens in the 2D view. Uses the Physics 2D package. |

The list also shows templates from abyssengine.net, which need you to sign in.

## The project folder

For a game called SpaceRace:

| Path | Contents |
| --- | --- |
| `SpaceRace.csproj`, `SpaceRace.slnx` | The C# project, which sets the engine version, and a solution for your code editor. Each build writes the solution, and `Directory.Solution.targets` beside it while the game has packages. |
| `assets/` | Scenes, prefabs, models, images, sounds and materials. Each file has a `.abyss` file beside it with its ID and import settings. |
| `scripts/`, `shaders/`, `rust/` | Your C#, shaders and Rust code. |
| `web/` | Files for the web build's page, if any. |
| `settings/` | Project settings, as JSON files. |
| `packages/` | Installed packages, one folder each. |
| `.vscode/` | VS Code settings the editor adds to as it opens the project: the engine's own files open as JSON, and VS Code suggests the C# extension, and rust-analyzer for a game with Rust. Your own settings stay. |
| `AGENTS.md`, `CLAUDE.md`, `.agents/`, `.claude/`, `.mcp.json` | Notes, skills and the editor's address for AI coding agents. See [Work with AI agents](#work-with-ai-agents). |
| `cache/`, `builds/`, `bin/`, `obj/` | Imported assets, build output and .NET build output. |

Commit `assets/` with its `.abyss` files, `scripts/`, `shaders/`, `settings/`, `.vscode/settings.json`, `.vscode/extensions.json`, `.vscode/mcp.json`, the agents' files and your own packages. The project's `.gitignore` files leave out the rest. See [Assets, identities and addresses](../concepts/assets.md).

## Work with AI agents

A new project has an `AGENTS.md` with notes for AI coding agents, such as Claude Code, Codex, Cursor and GitHub Copilot, and a `CLAUDE.md` that points Claude Code to it. Add your game's own rules to `AGENTS.md`.

The editor writes the engine's skills for agents into `.agents/skills/` and `.claude/skills/` as it opens the project. They describe the engine version the project uses, and the editor writes them again when you switch the project to another version. Folders whose names start with `abyss-` are the engine's, so put your own skills in folders with other names. Commit the skills too, so agents in the cloud and teammates without the editor have them.

While the editor has the project open, agents can also look at its scene, its log and the Game view. See [AI agents](../editor/ai-agents.md).

## Open a project

In the Hub, click **Projects**, then **Open** on the project's row. To list a project that's already on your computer, click **Add**. If the project was last opened with another engine version, the editor asks whether to switch it to this one.

## Add an object and press Play

1. Choose **Entity ▸ 3D Object ▸ Cube**, or **Entity ▸ 2D Object ▸ Square** in a 2D project.
2. Press W and drag the arrows to move it, or type a **Position** in the **Inspector**.
3. Press Ctrl+S to save the scene.
4. Click **Play** at the top of the editor, or press Ctrl+P. The game runs in the **Game** tab.
5. Press Ctrl+P again to stop. Changes you make during Play are undone.

## Edit code

1. Open `SpaceRace.slnx` in your code editor, or double-click a script in the **Project** panel.
2. Save your change and switch back to the editor. It rebuilds and reloads your scripts, and keeps the scene as it was.
3. Check the **Logs** panel for build errors. If your code doesn't build, the last working version stays loaded.

Once the editor has run on your computer, `dotnet build` and `dotnet run` also work in the project folder.

## See also

- [Entities, components and systems](../concepts/ecs.md)
- [C# in a game](../concepts/csharp.md)
- [Scenes and prefabs](../concepts/scenes-and-prefabs.md)
- [Build and run your game](build.md)
