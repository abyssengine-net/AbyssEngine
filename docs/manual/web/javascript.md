# Calling JavaScript

A web game plays on a page in a browser. Your C# can call the page's JavaScript, such as to show an ad or talk to a game portal, and the page can call your game. To build for the web, see [Build for the web](../getting-started/build.md#build-for-the-web).

## Call the page from C#

Mark a `static partial` method `[JSImport]` and leave out its body. In a browser, it calls the function of the same name, camel-cased, in the `web` script named after its class.

```csharp
using Abyss.Core;

namespace DressUpMe;

public enum AdResult
{
    Completed,
    Cancelled,
}

public sealed record AdOffer(int Full, int Skipped);

public static partial class Ads
{
    [JSImport]
    public static partial Task<AdResult> ShowRewarded(AdOffer offer);   // showRewarded in web/Ads.js
}
```

```javascript
// web/Ads.js
export async function showRewarded(offer) {
  // ...show the ad, offering offer.full coins, or offer.skipped for skipping it...
  return "completed";
}
```

So `ShowRewarded` calls `showRewarded`, `URLText` calls `urlText`, and the class `Ads` calls `web/Ads.js`. A missing script or function is the build warning `ABYSS035`.

Call it like any method, from a flow or other async code:

```csharp
AdResult watched = await Ads.ShowRewarded(new AdOffer(Full: 500, Skipped: 100));
```

- A method that returns `Task` or `Task<T>` waits for the function's promise, then continues at the start of a frame on the engine thread.
- A method that returns a value, or nothing, takes the result right away. A function that returns a promise then fails the call.
- An error the page throws arrives as a `JSException`.

A `[JSImport]` method is static and partial with no body, in a `partial` class that isn't generic, and has no `ref`, `out` or `in` parameters. Anything else is the build error `ABYSS034`.

## Call the game from the page

Mark a static method `[JSExport]` so the page can call it. A web build writes `game.js` beside the page, which exports each class with such methods as an object of the same name, its methods camel-cased. It also writes `game.d.ts` with their TypeScript types.

```csharp
using Abyss.Core;

[assembly: AbyssPlugin<DressUpMe.PagePlugin>]

namespace DressUpMe;

public sealed class PagePlugin : IPlugin
{
    public void Build(Schedule schedule) => Game.World = schedule.World;
}

public static class Game
{
    internal static World? World { get; set; }

    internal static int Wallet { get; set; }

    [JSExport]
    public static void Pause()
    {
        if (World is { } world)
        {
            world.Time.Scale = 0f;
        }
    }

    [JSExport]
    public static void Resume()
    {
        if (World is { } world)
        {
            world.Time.Scale = 1f;
        }
    }

    [JSExport]
    public static int Coins() => Wallet;
}
```

```javascript
// web/Ads.js
import { Game } from "./game.js";

export async function showRewarded(offer) {
  await Game.pause();
  const coins = await Game.coins();
  try {
    // ...show the ad...
    return "completed";
  } finally {
    await Game.resume();
  }
}
```

The method runs at the start of the game's next frame, on the engine thread, so every call gives the page a promise. A method that returns a `Task` resolves once it finishes. An exception rejects the promise.

A `[JSExport]` method is a public or internal static method of a class that isn't generic or private, and has no `ref`, `out` or `in` parameters. Anything else is the build error `ABYSS038`. The page calls a method by its class name and its own name, so overloads, or two classes with the same name, are the build error `ABYSS039`.

## In the editor and on the desktop

There's no page in the editor or in a desktop build. There, a class marked `[JSStandIn]` answers for another class's `[JSImport]` methods, each with a static method of the same name, parameters and result:

```csharp
[JSStandIn(typeof(Ads))]
internal static class AdsInEditor
{
    public static Task<AdResult> ShowRewarded(AdOffer offer)
    {
        Log.Info($"An ad would show here: {offer.Full} coins watched to the end.");
        return Task.FromResult(AdResult.Completed);
    }
}
```

A stand-in method is public or internal, and static. Parameters or a result that differ from the `[JSImport]` method's are the build error `ABYSS036`. Without a stand-in, a `[JSImport]` method returns its result type's default outside a browser, and says so once in the **Logs** panel.

Your own code can call a `[JSExport]` method like any other.

## What crosses

| C# | JavaScript |
| --- | --- |
| `bool` | A boolean. |
| `byte`, `int`, `long`, `float`, `double` and the other numbers | A number. A `long` past 2^53 loses its last digits, as every JavaScript number does. |
| `string` | A string, or `null`. |
| An enum | Its name, camel-cased: `AdResult.Completed` is `"completed"`. From the page, either spelling or the number is accepted. |
| A class, a record or a struct | An object of its public fields and properties, with camel-cased names: `{ full: 500, skipped: 100 }`. |
| An array, a `List<T>` or an `IReadOnlyList<T>` | An array. |
| A nullable value, such as `int?` | The value, or `null`. |
| `Task`, `Task<T>` | A promise. |

Members of a class or record can be any of these. A class read from the page needs a public constructor whose parameters are its members, as a positional record has, or one with no parameters. A member the page leaves out keeps its default. A type that can't cross is the build error `ABYSS037`.

## The web folder

Your scripts for the page go in a `web` folder beside `assets` and `scripts`. To create one, choose **Web Script** in the Project panel's **+** menu, or **New Web Script** on the right-click menu. Name it after the class whose `[JSImport]` methods call it, such as `Ads`. Double-click a script to open it in your code editor.

A web build copies the `web` folder over what it writes:

- `web/Ads.js` becomes `Ads.js` beside `index.html`, and `web/art/` becomes `art/`. A script imports the build's `game.js` as `./game.js`.
- Each script at the top of the folder loads before the game starts.
- A file with the same name as one the build writes, such as `icon.png` or `game.js`, replaces it, and the build log says so.
- `web/index.html` isn't copied. It's the page for **Own Page**. See [The page a web game plays on](#the-page-a-web-game-plays-on).

## A package's scripts

A package carries scripts for the page in its own `web` folder. To add one, pick the package in the Project panel's switch, then choose **Web Script** in the **+** menu.

A web build copies a package's scripts to `packages/<package id>/` beside the page, so two packages' `Ads.js` don't collide. They import `game.js` as `../../game.js`.

A package's `[JSImport]` methods can call only its own scripts. Its `[JSExport]` methods are in `game.js` with your game's. Two classes with the same name that both export methods, in your game and a package or in two packages, are the build error `ABYSS039`. See [Making a package](../packages/making.md).

## The page a web game plays on

**Edit ▸ Project Settings... ▸ Player ▸ Web ▸ Web Page** picks the page a web build writes: **Minimal**, **Branded** (the default), **Framed**, **Click to Play** or **Own Page**. See [Build for the web](../getting-started/build.md#build-for-the-web) for what each looks like. **Own Page** is grayed out until your game has a `web/index.html`.

The engine's pages are templates in the engine's SDK, at `dotnet/build/player-web/templates/<page>/index.html`, for `minimal`, `branded`, `framed` and `click`. NuGet keeps the SDK in `~/.nuget/packages/abyssengine.sdk/<version>` (`%USERPROFILE%\.nuget\packages\abyssengine.sdk\<version>` on Windows). Copy one into `web/index.html` to start your own page.

### A page of your own

Your page needs a canvas with the id `abyss`, and calls `play` from `abyss-web.js`, which the build writes beside it. `play` loads the game, its packs and scripts, and starts the game:

```html
<canvas id="abyss" tabindex="0"></canvas>
<div id="bar"></div>
<script type="module">
import { play } from "./abyss-web.js";

const bar = document.getElementById("bar");
const started = await play({
  progress: (done) => (bar.style.width = `${done * 100}%`),   // 0 to 1
  status: (doing) => console.log(doing),                      // "Loading", "Ready", then "Starting"
  failed: (why) => (bar.textContent = why),
});
</script>
```

| Option | Description |
| --- | --- |
| `progress` | Called with how much has loaded, from 0 to 1. |
| `status` | Called with `"Loading"`, `"Ready"`, then `"Starting"`. |
| `ready` | A function returning a promise that `play` waits for before starting the game, such as a Play button press. It lets the game's sound start with its first frame. |
| `failed` | Called with why the game couldn't play, such as a browser that can't draw it or a file that couldn't be fetched. |

`play` returns a promise of whether the game started. The canvas fills its parent, so give the parent the size the game should have.

The build fills in these placeholders in your page, as it does in the engine's:

| Placeholder | Replaced with |
| --- | --- |
| `@ABYSS_TITLE@` | The game's name. |
| `@ABYSS_ICON@` | An `<img class="icon">` of Player's **Default Icon**. |
| `@ABYSS_FAVICON@` | The `<link rel="icon">` that gives the browser tab that icon. |
| `@ABYSS_BACKGROUND@` | Player's **Background Color**, as `#rrggbb`. |
| `@ABYSS_ACCENT@` | Player's **Accent Color**. |
| `@ABYSS_ON_ACCENT@` | A color for text on the accent: near black on a light accent, white on a dark one. |
| `@ABYSS_INK@` | A color for text on the background: dark on a light background, light on a dark one. |
| `@ABYSS_MUTED@` | The text color mixed toward the background, for quieter text. |
| `@ABYSS_BADGE@` | Nothing, or `hidden` when **Engine Badge** is unticked, for an element that says *Made with Abyss Engine*. |

## Code that differs in a browser

A web build defines `ABYSS_WEB` for your game and its packages. The editor and desktop builds don't. Use it for what your game does differently in a browser:

```csharp
schedule.AddFlow("Regions", async flow =>
{
    for (int region = 0; region < 64; region++)
    {
#if ABYSS_WEB
        Generate(region);                          // one thread in a browser: a region a frame
        await flow.NextFrame();
#else
        await Task.Run(() => Generate(region));    // another core on the desktop
#endif
    }
});
```

In a browser:

- **The game has one thread.** Work handed to another thread, such as with `Task.Run`, doesn't run. Do it on the frame, a piece at a time, as above.
- **Sound starts with the first key press, click or touch.** Browsers play no sound before one. **Click to Play** waits for that press before it starts the game.
- **The browser keeps some keys.** Ctrl+W, Ctrl+T and Ctrl+N belong to the browser, whatever the game binds them to.
- **The mouse stays locked while the game wants it.** When the browser releases it, such as on Escape, the game gets an Escape press. The next click locks it again.

## In the Scripting API

- [JSImportAttribute](../../api/abyss.core.jsimportattribute.md): a method that calls the page's script.
- [JSExportAttribute](../../api/abyss.core.jsexportattribute.md): a method the page calls.
- [JSStandInAttribute](../../api/abyss.core.jsstandinattribute.md): the class that answers in the editor and on the desktop.
- [JSException](../../api/abyss.core.jsexception.md): what the page threw.

## See also

- [Build for the web](../getting-started/build.md#build-for-the-web)
- [Making a package](../packages/making.md)
- [C# in a game](../concepts/csharp.md)
