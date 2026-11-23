# Your first project

Create a game from a template, open it in the editor and press Play.

## Create a project

1. In the Hub, click **Projects**, then **New Project**.
2. Under **Editor version**, pick an installed editor. To install one, see [Install an engine version](install.md#install-an-engine-version).
3. Pick a template. To find one by name or keyword, use **Search templates**.
4. Enter a **Project name**.
5. Under **Location**, choose where the project folder goes. The default is `source/abyss` in your home folder.
6. Under **Version control**, pick **None** or **Git**. Git creates a repository with the template as its first commit. You can change this later in **Project Settings ▸ Version Control**.
7. Click **Create Project**.

The Hub creates the project and opens it in the editor.

### Templates

| Template | Contents |
| --- | --- |
| **3D Game** | A `Main` scene with a camera and a directional light. Uses the Physics 2D and Physics 3D packages. |
| **2D Game** | A `Main` scene with a 2D camera. Opens in the 2D view. Uses the Physics 2D package. |

The list also shows templates from abyssengine.net that work with the editor you picked. Free templates need you to sign in, and are added to your **My Assets**. A paid template's button opens its store page.

## The project folder

For a game called SpaceRace:

| Path | Contents |
| --- | --- |
| `SpaceRace.csproj` | The C# project. It sets the engine version: `<Project Sdk="AbyssEngine.Sdk/0.7.0" />`. |
| `SpaceRace.slnx` | A solution for your code editor. Each build writes it again. |
| `assets/` | Scenes, prefabs, models, images, sounds and materials. Each file has a `.abyss` file beside it with its ID and import settings. |
| `scripts/` | Your C# code. |
| `shaders/` | Your shaders, if any. |
| `settings/` | Project settings, as JSON files. |
| `packages/` | Installed packages, one folder each. |
| `rust/` | Your Rust code, if any. |
| `web/` | Files for the web build's page, if any. |
| `cache/` | Imported assets and editor state. |
| `builds/` | Build output, one folder per platform. |
| `bin/`, `obj/` | .NET build output. |

Commit `assets/` with its `.abyss` files, `scripts/`, `shaders/`, `settings/` and your own packages. The rest is generated, and the project's `.gitignore` files already leave it out. The engine's own packages are left out too, and come back from `settings/packages.json` on the next build.

See [Assets, identities and addresses](../concepts/assets.md) for how the editor tracks files.

## Open a project

In the Hub, click **Projects**, then **Open** on the project's row. The **⋯** button on the row has **Open With** (another engine version), **Show in File Manager** and **Remove from List**. To list a project that's already on your computer, click **Add**.

The editor builds your scripts and opens the scene you had open last.

If the project was last opened with another engine version, the editor asks whether to switch it to this one.

## Press Play

Click **Play** at the top of the editor, or press Ctrl+P. The game runs in the **Game** tab. Press Ctrl+P again to stop.

While the game runs, the editor is tinted orange. Changes you make during Play are undone when you stop.

## Add an object

1. Choose **Entity ▸ 3D Object ▸ Cube**. In a 2D project, choose **Entity ▸ 2D Object ▸ Square**. The new object appears at the center of the scene and is selected in the **Hierarchy**.
2. Press W and drag the arrows to move it. You can also type a **Position** in the **Inspector**.
3. Press Ctrl+S to save the scene.
4. Press Ctrl+P to see it in the game.

Ctrl+Z undoes a change and Ctrl+Y redoes it.

## Edit code

Your C# code is in `scripts/`. A new project has one file, `Program.cs`:

```csharp
namespace SpaceRace;

public static class Program
{
    [STAThread]
    public static int Main(string[] args) => AbyssGame.Run(args);
}
```

The engine generates `AbyssGame` for you. `Main` only runs when you start the game with `dotnet run`.

1. Open `SpaceRace.slnx` in your code editor, or double-click a script in the **Project** panel.
2. Save your change and switch back to the editor. It rebuilds and reloads your scripts, and keeps the scene as it was. To reload right away, choose **File ▸ Refresh** (Ctrl+R).
3. Messages and build errors appear in the **Logs** panel. If your code doesn't build, the last working version stays loaded.

Once the editor has run on your computer, `dotnet build` and `dotnet run` also work in the project folder.

## See also

- [Entities, components and systems](../concepts/ecs.md)
- [C# in a game](../concepts/csharp.md)
- [Scenes and prefabs](../concepts/scenes-and-prefabs.md)
- [Build and run your game](build.md)
