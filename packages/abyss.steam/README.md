# Steam

Steam for AbyssEngine games sold there: on Windows, Linux and macOS, the game started through Steam,
its achievements and leaderboards kept on Steam, its stats and DLC, what the friends list shows the
player doing, the player's Steam name and language, and the Steam overlay.

The game's achievements are those of Project Settings > Achievements, which Steam keeps in a build
through the Achievements package, each known by its ID as its API Name in Steamworks. Its
leaderboards are those of Project Settings > Leaderboards, kept through the Leaderboards package,
each the Steamworks leaderboard named by its ID, made where Steamworks has none. The App ID, the
stats, the DLC, the rich presence tokens, and an achievement's own API Name and the stat that counts
its steps, are listed in Project Settings > Steam as Steamworks has them, and the game's code names
each by a key:

```csharp
world.Services.Get<PlayerAchievements>().Unlock(Achievements.FirstWin);

Steam steam = world.Services.Get<Steam>();
steam.AddToStat(SteamStats.Kills, 1);
if (steam.Has(SteamDlc.Soundtrack)) { ... }
steam.ShowPresence(SteamPresence.AtLevel, ("level", 3));
```

Calls are cheap enough to make every frame: an achievement already unlocked, a stat already at its
value or a presence already shown sends nothing, and stats are sent to Steam at most once a minute,
and as the game stops. A game not connected to Steam - one played without the Steam client, or a
dedicated server - plays on, and each call does nothing.

On a Steam Deck, and wherever Steam runs in Big Picture, Steam's floating keyboard comes up by
itself for a text or number field the player types into, placed to leave the field in view.

Play in the editor connects as the project's App ID, and Stop lets go; its achievements and scores
are kept by the editor's Test Achievements and Test Leaderboards, never on the Steam account.
Window > Steam > Player shows what Steam has of the account then, and locks its achievements again.
A build opened outside Steam closes and is opened again by Steam, unless Project Settings > Steam
says otherwise; one the editor starts plays as it is. A build starts in the language the player
plays it in on Steam, where the game has it and the player chose none in the game.

Valve's Steamworks API library, version 1.65, is redistributed under the Steamworks SDK Access
Agreement: see `native/LICENSE-Steamworks.txt`.

© Null Software LLC, 2026. MIT OR Apache-2.0.
