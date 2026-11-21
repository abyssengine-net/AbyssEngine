# Using packages

A package is a folder of assets, scripts and shaders that your game installs and builds with its own, such as 2D physics or a set of models. To make your own, see [Making a package](making.md).

## What a package is

A package lives in your game's `packages/` folder, in a folder named by its id, such as `packages/acme.demo`. It has a `package.json` and the same `assets`, `scripts` and `shaders` folders as your game. It can also carry Rust, native libraries and scripts for a web page.

Your game refers to a package's files by its id, such as `acme.demo://models/rock.glb`. Its C# builds into its own assembly, and its components are named with their namespace, so they don't clash with yours. A build packs a package with your game.

## The Package Manager

Open **Window ▸ Package Manager**, or click **Manage Packages...** at the bottom of the Project panel's package switch. Pick a source on the left, then a package in the middle to see its details on the right.

| Source | Description |
| --- | --- |
| **In Project** | Your game's packages, grouped under **Abyss Registry**, **My Assets** and **Made Here**. Listed packages that couldn't be restored are under **Missing**. |
| **Updates** | Your game's packages that have a newer version. |
| **Abyss Registry** | The engine's own packages. |
| **My Assets** | The other packages in your registry, and once you sign in, every package your account owns on abyssengine.net. |
| **Store** | The packages on abyssengine.net. See [The Store](#the-store). |

Each row shows its version, such as `1.0.0 · 1.2.0 newer` when there's an update, or `1.2.0 · in project` when your game has it. The search box finds packages by name, id and keywords.

**New Package**, **Add from File...** and your registry folder are along the bottom, with a line that says what the last change did.

### A package's details

| Row | Description |
| --- | --- |
| **License** | What you may do with it, or *Not said*. |
| **Engine** | The engine versions it's made for. Amber if your editor isn't one of them. |
| **Needs** | The packages it needs, the versions that will do, and the version your game has. |
| **Copyright** | Whose it is. |
| **Changed here** | How many of its files you changed. See [A package changed here](#a-package-changed-here). |
| **Listed** | The version `settings/packages.json` lists, if it differs from the installed one. |

## Install a package

1. Pick a package under **Abyss Registry** or **My Assets**.
2. Pick a version in the list beside **Install**. The newest is picked by default.
3. Click **Install**.

The package is copied into your game's `packages` folder, with any packages it needs that your game doesn't have yet. For each of those, the newest version in your registry that fits its range is installed. See [Versions and ranges](making.md#versions-and-ranges). If any of them can't be installed, none is, and the window says why.

Installing, updating, reverting or removing a package rebuilds your scripts.

## The Store

The Store lists the packages on abyssengine.net, most downloaded first, 50 at a time. Click **More** for the next ones. Each row shows **Free**, a price, **Owned**, or the version your game has.

Pick a package and a version, then:

- Click **Get** for a free package you don't own yet. It's added to your My Assets and installed.
- Click **Install** for a package you own or one of the engine's.
- For a paid package, click **Open on Website** and buy it there. Then come back and click **Install**.

The package and the packages it needs are downloaded into your registry and installed from there. Free packages it needs are added to your My Assets too. If it needs a paid package, the Get stops and names it.

You need to be signed in for anything but the engine's own packages. Signed out, the button reads **Sign In to Get**. See [Sign in](../getting-started/install.md#sign-in).

## Update or go back

1. Pick one of your game's packages under **In Project** or **Updates**.
2. Open the version list under **Export...** and **Remove...**. Your version is marked **(installed)**.
3. Pick a version, then click **Update to** it, or **Go Back to** an older one.

If you changed none of the files the new version changes, the update happens right away and keeps your other changes. Otherwise the **Update Package** window shows a tree of the files the version changes, marked **New**, **Updated** or **Deleted**. Files you changed too start unticked. Ticked files are taken from the new version, and unticked ones stay as you have them. **All** and **None** tick or untick everything. Your replaced copies go to the Recycle Bin (the Trash on macOS and Linux).

If the version needs a package your game lacks, or has at too old a version, install or update that one first.

## Remove a package

1. Pick one of your game's packages and click **Remove...**. The window lists the files, packages, scripts and Rust crates that use it.
2. Click **Remove**, or **Remove Anyway** if something uses it.

The package's folder goes to the Recycle Bin (the Trash on macOS and Linux). If your registry doesn't have that version, it can't be installed again, so export it first to keep it.

## A package changed here

You can edit a package's files in your game like your own. A changed package has an amber dot after its name in the Package Manager and the Project panel. The editor knows what you changed from `package.files.json`, which holds each file's hash as installed.

**Revert to Original...** puts the package back as your registry has its version, after listing each file it will change. Your versions go to the Recycle Bin. A package made in your game can't be reverted, and neither can a version your registry doesn't have.

## The game's list of packages

Your game lists its packages in `settings/packages.json`. Keep it in version control. It gives each package's version and where it came from: `abyss` for the engine's own, `assets` for one from your registry, and `project` for one made in the game.

```json
{
  "abyssPackages": 1,
  "packages": {
    "abyss.physics3d": { "version": "0.17.0", "from": "abyss" },
    "acme.demo": { "version": "0.1.0", "from": "project" }
  }
}
```

The Package Manager keeps this list up to date.

### Every build puts the packages back

Every build reads the list first, in the editor, in `dotnet build` and in Visual Studio.

- A listed package missing from `packages` is restored from your registry.
- An engine package nobody changed is moved to the listed version, such as after a teammate updates it.
- A package you changed is kept as it is. The build warns, and the **Listed** row shows the list's version.
- A version your registry doesn't have is downloaded from abyssengine.net with your sign-in. The engine's own packages download even when you're signed out.

If neither your registry nor the website has a version, the build stops and names it. The Package Manager lists it under **Missing**, where **Take Off the List** removes it from `settings/packages.json`.

These environment variables, or `dotnet build` properties, change where a build looks:

| Variable | Property | Description |
| --- | --- | --- |
| `ABYSS_REGISTRY` | `-p:AbyssRegistry=<folder>` | The registry to restore from, in place of the one in Preferences. |
| `ABYSS_REGISTRY_TOKEN` | `-p:AbyssRegistryToken=<token>` | An access token with the **Read** scope, for a build server with no sign-in. |
| `ABYSS_SITE` | `-p:AbyssSite=<address>` | Another website to download from. |
| `ABYSS_OFFLINE` | `-p:AbyssOffline=true` | Downloads nothing. |

Make an access token on the **Access tokens** page of your account on abyssengine.net.

### Packages in version control

The editor keeps `packages/.gitignore` up to date, so Git leaves out the engine packages every build restores. Once you change a file in an engine package, Git keeps that package. Packages from your registry or made in your game are kept, since another computer's registry may not have them.

If Git still tracks a package that's now left out, the editor untracks it with `git rm -r --cached` and leaves its files in place, so your next commit removes it from the repository.

## The registry

Your registry is a folder holding every version of every package, one file each, such as `acme.physics/1.2.0.abypackage`. Installing copies from it, and Export and the Store write into it.

To use another folder, such as one your team shares, open **Edit ▸ Preferences... ▸ Packages**. **Browse...** picks a folder, and **Use Default** goes back to `%LOCALAPPDATA%\AbyssEngine\Registry` on Windows.

**Add from File...** copies an `.abypackage` file into your registry and lists it under **My Assets**.

## Packages in the Project panel

When your game has packages, a switch at the left of the Project panel's bar picks whose folders it shows. You browse, import and edit a package's folders like your game's.

A package's addressable files and shaders have their own keys, such as `Acme.Demo.Addresses.Materials.Stone`. See [Packages' assets](../concepts/assets.md#packages-assets).

A package's components appear in **Add Component** under their namespace, which the Inspector shows at the right of the component's header.

## The engine's own packages

The engine's own packages come with the editor and install without signing in.

| Package | Id | Description |
| --- | --- | --- |
| **Physics 2D** | `abyss.physics2d` | 2D physics on Box2D. See [Physics 2D](../physics-2d/bodies.md). |
| **Physics 3D** | `abyss.physics3d` | 3D physics on Jolt Physics. See [Physics 3D](../physics-3d/bodies.md). |
| **Navigation** | `abyss.navigation` | Navigation meshes and agents, on Recast & Detour. See [Navigation](../navigation/navmeshes.md). |

A new game from the 3D template has Physics 2D and Physics 3D, and one from the 2D template has Physics 2D. Ids that start with `abyss.` belong to the engine.

## Notes

- An open code editor doesn't block a removal. A program that holds one of the package's files open does, and the window names it.
- A folder in `packages` that isn't a package is reported in the **Logs** panel and left out.

## In the Scripting API

- [PackageManifest](../../api/abyss.core.packagemanifest.md): what a package's `package.json` says.
- [PackageVersion](../../api/abyss.core.packageversion.md): a package's version, and the ranges a dependency is given in.
- [PackageList](../../api/abyss.core.packagelist.md): the packages a game lists in `settings/packages.json`.
- [PackageRegistry](../../api/abyss.core.packageregistry.md): the folder of packages a game installs from.

## See also

- [Making a package](making.md)
- [Sign in](../getting-started/install.md#sign-in)
- [Assets, identities and addresses](../concepts/assets.md)
