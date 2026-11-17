namespace Abyss.Editor.ViewModels;

/// <summary>
/// What a script of a game's page holds as the Create menu's Web Script makes it: what calls it and
/// how it calls the game back, and a function to start from.
/// </summary>
public static class WebScriptTemplate
{
    /// <summary>The script's text.</summary>
    public const string Text = """
        // A script of the game's page, loaded before the game starts in a web build.
        //
        // A C# class's [JSImport] methods call the functions the script named after the class exports,
        // each by the method's name camel-cased: Ads.ShowRewarded calls showRewarded in web/Ads.js. So
        // this file is named after the class whose methods call it.
        //
        // The page calls the game's [JSExport] methods through the game.js a web build writes beside
        // the page, where it puts this script too (a package's in packages/<id>, from where it is
        // "../../game.js"), each a promise of what the method gives:
        //
        //     import { Game } from "./game.js";
        //     const coins = await Game.coins();

        export function hello(name) {
          return `Hello, ${name}!`;
        }

        """;
}
