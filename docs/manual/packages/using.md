# Using packages

A package is a folder of assets, scripts and shaders that your game installs and builds with its own, such as 2D physics or a set of models. To make your own, see [Making a package](making.md).

A package lives in your game's `packages/` folder, in a folder named by its id, such as `packages/acme.demo`. Your game refers to its files by that id, such as `acme.demo://models/rock.glb`.

## The Package Manager

Open **Window ▸ Package Manager**. Pick a source on the left, then a package in the middle to see its details on the right.

| Source | Description |
| --- | --- |
| **In Project** | Your game's packages. |
| **Updates** | Your game's packages that have a newer version. |
| **Abyss Registry** | The engine's own packages. |
| **My Assets** | The other packages in your registry, and the packages your account owns on abyssengine.net. |
| **Store** | The packages on abyssengine.net. See [The Store](#the-store). |

A package's details show the engine versions it's made for, in amber if your editor isn't one of them, and the packages it needs. **Changed here** counts the files you [changed](#a-package-changed-here), and **Listed** shows the version `settings/packages.json` lists if it differs.

## Install a package

1. Pick a package under **Abyss Registry** or **My Assets**.
2. Pick a version in the list beside **Install**.
3. Click **Install**.

The package is copied into your game's `packages` folder, with any packages it needs that your game doesn't have yet (see [Versions and ranges](making.md#versions-and-ranges)). If any of them can't be installed, none is.

## The Store

The Store lists the packages on abyssengine.net, most downloaded first.

1. Pick a package and a version.
2. For a paid package you don't own, click **Open on Website** and buy it there.
3. Click **Get** for a free package you don't own yet, or **Install** for a package you own or one of the engine's. **Get** adds it to your My Assets and installs it.

If a package needs a paid package, **Get** stops and names it. You need to be signed in for anything but the engine's own packages (see [Sign in](../getting-started/install.md#sign-in)).

Under a package, the Store shows its gallery and its README, as its page on abyssengine.net does. Pick a tile under the gallery to show it larger:

- Click a video to play it.
- Click a 3D model to load it, then drag to turn it and scroll to zoom.
- Click a sound's button to play it, or its waveform to play it from there.

Each file is downloaded the first time you play or load it.

abyssengine.net signs every package file it keeps. The Store, and every build, keeps a download only if that signature checks out, so a file changed after it was uploaded is refused.

## Update or go back

1. Pick one of your game's packages under **In Project** or **Updates**.
2. Open the version list under **Export...** and **Remove...**.
3. Pick a version, then click **Update to** it, or **Go Back to** an older one.

If you changed files the new version changes, the **Update Package** window lists them. Ticked files are taken from the new version, and unticked ones stay as you have them. If the version needs a package your game lacks, or has at too old a version, install or update that one first.

## Remove a package

1. Pick one of your game's packages and click **Remove...**. The window lists what uses it.
2. Click **Remove**, or **Remove Anyway** if something uses it.

The package's folder goes to the Recycle Bin (the Trash on macOS and Linux). If your registry doesn't have that version, export it first to keep it.

## Which builds a package goes into

A package goes into every build of the platforms it's made for. To put it into only some [Build Profiles](../getting-started/build.md#build-profiles), pick them under **Builds** in the Package Manager. **Everything** includes profiles you add later.

For example, a game sold on Google Play and RuStore puts each store's package into its own Android profile. A build stops before compiling if two packages that do the same job, such as two stores, would go into it, or if a package it takes needs one it leaves out.

The editor always loads every package. Only builds leave them out.

Code that uses a package the profile picked in the menu bar leaves out is an error, `ABYSS069`, as you write it: in the editor and in your code editor. Keep that code inside `#if` of a symbol only the profiles that take the package have, such as `#if GOOGLE_PLAY`.

## A package changed here

You can edit a package's files in your game like your own. A changed package has an amber dot after its name in the Package Manager and the Project panel.

**Revert to Original...** puts the package back as your registry has its version. Your versions go to the Recycle Bin.

## The game's list of packages

Your game lists its packages in `settings/packages.json`, and the Package Manager keeps it up to date. Keep it in version control. Each package has a `version` and a `from`, which is `abyss` for the engine's own packages, `assets` for one from your registry, and `project` for one made in the game. A package put into only some builds also has `profiles`, their IDs.

### Every build puts the packages back

Every build reads the list first, in the editor, in `dotnet build` and in Visual Studio.

- A listed package missing from `packages` is restored from your registry, or else downloaded from abyssengine.net with your sign-in.
- An engine package nobody changed is moved to the listed version, such as after a teammate updates it.
- A package you changed is kept as it is, and the build warns.

If neither your registry nor the website has a version, the build stops and names it. The Package Manager lists it under **Missing**, where **Take Off the List** removes it.

These environment variables or `dotnet build` properties change where a build looks:

| Variable | Property | Description |
| --- | --- | --- |
| `ABYSS_REGISTRY` | `-p:AbyssRegistry=<folder>` | The registry to restore from, in place of the one in Preferences. |
| `ABYSS_REGISTRY_TOKEN` | `-p:AbyssRegistryToken=<token>` | An access token with the **Read** scope, for a build server with no sign-in. |
| `ABYSS_SITE` | `-p:AbyssSite=<address>` | Another website to download from. |
| `ABYSS_PACKAGE_KEY` | - | The signing key of the website `ABYSS_SITE` names, as its `/api/v1/packages/signing-key` gives it, trusted besides abyssengine.net's. The editor reads it too. |
| `ABYSS_OFFLINE` | `-p:AbyssOffline=true` | Downloads nothing. |

Make an access token on the **Access tokens** page of your account on abyssengine.net.

The editor keeps `packages/.gitignore` up to date, so Git leaves out the engine packages every build restores. Once you change a file in an engine package, Git keeps that package.

## The registry

Your registry is a folder holding every version of every package, such as `acme.physics/1.2.0.abypackage`. Installing copies from it, and Export and the Store write into it.

The default on Windows is `%LOCALAPPDATA%\AbyssEngine\Registry`. To use another folder, such as one your team shares, open **Edit ▸ Preferences... ▸ Packages** and click **Browse...**. **Add from File...** in the Package Manager copies an `.abypackage` file into your registry. A file abyssengine.net didn't sign, such as one exported on another computer, asks before it is added. Tick **Always allow unsigned packages** there, or **Allow Unsigned** in **Edit ▸ Preferences... ▸ Packages**, to add such files without being asked. A version your registry already has stays as it is if the file holds the same files, or is replaced by the file if only the file is signed. A file of that version holding other files is refused.

A package's **Signature** in the Package Manager says who signed that version: abyssengine.net, **Comes with the editor** for the engine's own packages, or **None**, shown as a warning unless **Allow Unsigned** is on. A file whose files changed after it was signed is refused everywhere, whatever the preferences say.

## Packages in the Project panel

A switch at the left of the Project panel's bar picks whose folders it shows, your game's or a package's. A package's addressable files have their own keys, such as `Acme.Demo.Addresses.Materials.Stone` (see [Packages' assets](../concepts/assets.md#packages-assets)). Its components appear in **Add Component** under their namespace.

## The engine's own packages

These come with the editor and install without signing in.

| Package | Id | Description |
| --- | --- | --- |
| [Physics 2D](../physics-2d/bodies.md) | `abyss.physics2d` | 2D physics on Box2D. |
| [Physics 3D](../physics-3d/bodies.md) | `abyss.physics3d` | 3D physics on Jolt Physics. |
| [Navigation](../navigation/navmeshes.md) | `abyss.navigation` | Navigation meshes and agents, on Recast & Detour. |
| [Purchases](../purchases/purchases.md) | `abyss.purchases` | In-app purchases, the same for every store, with a Test Store in the editor. |
| [Purchases: App Store](../purchases/app-store.md) | `abyss.purchases.appstore` | Sells Purchases' products through the App Store on iOS. |
| [Purchases: Google Play](../purchases/google-play.md) | `abyss.purchases.googleplay` | Sells Purchases' products through Google Play on Android. |
| [Ads](../ads/ads.md) | `abyss.ads` | Banners, interstitials and rewarded ads, the same for every network, with Test Ads in the editor. |
| [Ads: AdMob](../ads/admob.md) | `abyss.ads.admob` | Shows Ads' slots from Google AdMob on Android and iOS. |
| [Achievements](../achievements/achievements.md) | `abyss.achievements` | Achievements, the same for every service, with Test Achievements in the editor. |
| [Leaderboards](../leaderboards/leaderboards.md) | `abyss.leaderboards` | Leaderboards, the same for every service, with Test Leaderboards in the editor. |
| [Steam](../steam/steam.md) | `abyss.steam` | Steam for a game sold there: achievements, leaderboards, stats, DLC and the overlay. |
| [Google Play Games](../google-play-games/google-play-games.md) | `abyss.googleplaygames` | Signs the player in on Android and keeps achievements and leaderboards in Google Play Games. |
| [Game Center](../game-center/game-center.md) | `abyss.gamecenter` | Signs the player in on iOS and keeps achievements and leaderboards in Game Center. |
| [Analytics](../analytics/analytics.md) | `abyss.analytics` | Analytics events, sent to the services whose packages the game has. |
| [Analytics: GameAnalytics](../analytics/gameanalytics.md) | `abyss.analytics.gameanalytics` | Sends Analytics' events to GameAnalytics. |
| [Bitmap Fonts](../ui/style-sheets.md) | `abyss.bitmapfonts` | BMFont's `.fnt` files and their pages, imported as fonts. |

A new game from the 3D template has Physics 2D and Physics 3D, and one from the 2D template has Physics 2D.

## In the Scripting API

- [PackageManifest](../../api/abyss.core.packagemanifest.md): a package's `package.json`.
- [PackageVersion](../../api/abyss.core.packageversion.md): a version, and a range of versions.
- [PackageList](../../api/abyss.core.packagelist.md): `settings/packages.json`.

## See also

- [Making a package](making.md)
- [Sign in](../getting-started/install.md#sign-in)
- [Assets, identities and addresses](../concepts/assets.md)
