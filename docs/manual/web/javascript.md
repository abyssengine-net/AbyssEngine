# Calling JavaScript

A web game plays on a page in a browser. Your C# can call the page's JavaScript, such as to show an ad or talk to a game portal, and the page can call your game. To build for the web, see [Build for the web](../getting-started/build.md#build-for-the-web).

## Call the page from C#

Mark a `static partial` method `[JSImport]` and leave out its body. In a browser, it calls the function of the same name, camel-cased, in the `web` script named after its class.

```csharp
public static partial class Ads
{
    [JSImport]
    public static partial Task<AdResult> ShowRewarded(AdOffer offer);   // showRewarded in web/Ads.js
}
```

```javascript
// web/Ads.js
export async function showRewarded(offer) {
  // ...show the ad...
  return "completed";
}
```

Call it like any method, from a flow or other async code:

```csharp
AdResult watched = await Ads.ShowRewarded(new AdOffer(Full: 500, Skipped: 100));
```

A method that returns `Task` or `Task<T>` waits for the function's promise, then continues on the engine thread. A method that returns a value takes the result right away. An error the page throws arrives as a `JSException`. A missing script or function is build warning `ABYSS035`.

## Call the game from the page

Mark a static method `[JSExport]` so the page can call it. A web build writes `game.js` beside the page, which exports each class with such methods as an object of the same name. It also writes `game.d.ts` with their TypeScript types.

```csharp
public static class Game
{
    internal static int Wallet { get; set; }

    [JSExport]
    public static int Coins() => Wallet;
}
```

```javascript
import { Game } from "./game.js";

const coins = await Game.coins();
```

The method runs at the start of the game's next frame, on the engine thread, so every call gives the page a promise. An exception rejects the promise. The page calls a method by its class name and its own name, so overloads, or two exported classes with the same name, are build error `ABYSS039`.

## In the editor and on the desktop

There's no page in the editor or in a desktop build. There, a class marked `[JSStandIn]` answers for another class's `[JSImport]` methods, each with a static method of the same name, parameters and result:

```csharp
[JSStandIn(typeof(Ads))]
internal static class AdsInEditor
{
    public static Task<AdResult> ShowRewarded(AdOffer offer) => Task.FromResult(AdResult.Completed);
}
```

Without a stand-in, a `[JSImport]` method returns its result type's default outside a browser, and says so once in the **Logs** panel.

## What crosses

| C# | JavaScript |
| --- | --- |
| `bool`, numbers, `string` | A boolean, a number, or a string or `null`. A `long` past 2^53 loses its last digits. |
| An enum | Its name, camel-cased: `AdResult.Completed` is `"completed"`. |
| A class, a record or a struct | An object of its public fields and properties, with camel-cased names. |
| An array, a `List<T>` or an `IReadOnlyList<T>` | An array. |
| A nullable value, such as `int?` | The value, or `null`. |
| `Task`, `Task<T>` | A promise. |

A class read from the page needs a public constructor whose parameters are its members, as a positional record has, or one with no parameters. A type that can't cross is build error `ABYSS037`.

## The web folder

Your scripts for the page go in a `web` folder beside `assets`.

1. In the Project panel's **+** menu, choose **Web Script**.
2. Name it after the class whose `[JSImport]` methods call it, such as `Ads`.

A web build copies the `web` folder beside `index.html`, over what it writes. A script imports the build's `game.js` as `./game.js`. Each script at the top of the folder loads before the game starts. A file with the same name as one the build writes, such as `icon.png`, replaces it. `web/index.html` is the page for **Own Page** (see [The page a web game plays on](#the-page-a-web-game-plays-on)).

## A package's scripts

A package carries scripts for the page in its own `web` folder. To add one, pick the package in the Project panel's switch, then choose **Web Script** in the **+** menu.

A web build copies a package's scripts to `packages/<package id>/` beside the page. They import `game.js` as `../../game.js`. A package's `[JSImport]` methods can call only its own scripts. See [Making a package](../packages/making.md).

## The page a web game plays on

**Edit ▸ Project Settings... ▸ Player ▸ Web ▸ Web Page** picks the page a web build writes: **Minimal**, **Branded** (the default), **Framed**, **Click to Play** or **Own Page**. **Own Page** is grayed out until your game has a `web/index.html`.

The engine's pages are templates in the engine's SDK, at `dotnet/build/player-web/templates/<page>/index.html`. NuGet keeps the SDK in `~/.nuget/packages/abyssengine.sdk/<version>`. Copy one into `web/index.html` to start your own page.

### A page of your own

Your page needs a canvas with the id `abyss`, and calls `play` from `abyss-web.js`, which the build writes beside it:

```html
<canvas id="abyss" tabindex="0"></canvas>
<div id="bar"></div>
<script type="module">
import { play } from "./abyss-web.js";

const bar = document.getElementById("bar");
const started = await play({
  progress: (done) => (bar.style.width = `${done * 100}%`),   // 0 to 1
  failed: (why) => (bar.textContent = why),
});
</script>
```

| Option | Description |
| --- | --- |
| `progress` | Called with how much has loaded, from 0 to 1. |
| `status` | Called with `"Loading"`, `"Ready"`, then `"Starting"`. |
| `ready` | A function returning a promise that `play` waits for before starting the game, such as a Play button press. |
| `failed` | Called with why the game couldn't play. |

`play` returns a promise of whether the game started. The canvas fills its parent, so give the parent the size the game should have. The build fills in these placeholders in your page:

| Placeholder | Replaced with |
| --- | --- |
| `@ABYSS_TITLE@` | The game's name. |
| `@ABYSS_ICON@`, `@ABYSS_FAVICON@` | An `<img class="icon">` of Player's **Default Icon**, and the `<link rel="icon">` for the browser tab. |
| `@ABYSS_BACKGROUND@` | Player's **Background Color**, as `#rrggbb`. |
| `@ABYSS_ACCENT@` | Player's **Accent Color**. |
| `@ABYSS_ON_ACCENT@`, `@ABYSS_INK@`, `@ABYSS_MUTED@` | Colors for text on the accent, text on the background, and quieter text. |
| `@ABYSS_BADGE@` | Nothing, or `hidden` when **Engine Badge** is unticked. |

## Code that differs in a browser

A web build defines `ABYSS_WEB` for your game and its packages. Use it for what your game does differently in a browser:

```csharp
#if ABYSS_WEB
Generate(region);                          // one thread in a browser: a region a frame
await flow.NextFrame();
#else
await Task.Run(() => Generate(region));    // another core on the desktop
#endif
```

In a browser:

- **The game has one thread.** `Task.Run`, `Task.Delay`, timers and `CancelAfter` work, but between frames on that one thread: queued work runs for up to about 30 ms a frame, and work that runs longer holds the frame until it ends. Split long work into pieces, as above.
- **`HttpClient` sends through the page's `fetch`**, so the browser's rules apply. A server on another site must allow the game's site (CORS). The browser sets headers such as `User-Agent`, `Cookie` and `Host` itself. Only the async calls work: `Send` throws.
- **`ClientWebSocket` opens the browser's `WebSocket`.** The browser sends the address and the sub-protocols only. Headers, credentials and certificates set in `Options` are left out, with a warning in the console. A close code other than 1000 or 3000–4999 is sent as 1000. Sockets such as `TcpClient` and `UdpClient` don't work, nor does `WebSocket.CreateFromStream`.
- **Sound starts with the first key press, click or touch.** **Click to Play** waits for that press.
- **The browser keeps some keys**, such as Ctrl+W, Ctrl+T and Ctrl+N.
- **The browser can release a locked mouse**, such as on Escape. The game then gets an Escape press.

## In the Scripting API

- [JSImportAttribute](../../api/abyss.core.jsimportattribute.md): a method that calls the page's script.
- [JSExportAttribute](../../api/abyss.core.jsexportattribute.md): a method the page calls.
- [JSStandInAttribute](../../api/abyss.core.jsstandinattribute.md): the class that answers in the editor and on the desktop.
- [JSException](../../api/abyss.core.jsexception.md): what the page threw.

## See also

- [Build for the web](../getting-started/build.md#build-for-the-web)
- [Making a package](../packages/making.md)
- [C# in a game](../concepts/csharp.md)
