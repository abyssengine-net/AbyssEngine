# The Abyss Manual

Abyss is a game engine built on Bevy. You write your game in C#, with Rust where you need it, and build scenes in the editor.

## Start here

1. [Install the Hub](getting-started/install.md) and an engine version.
2. [Create your first project](getting-started/first-project.md) and press Play.
3. [Learn the editor's windows](getting-started/editor.md).
4. [Build your game](getting-started/build.md) for Windows, macOS, Linux, the web or mobile.

## Concepts

- [Entities, components and systems](concepts/ecs.md)
- [Scenes and prefabs](concepts/scenes-and-prefabs.md)
- [Assets, identities and addresses](concepts/assets.md)
- [C# in a game](concepts/csharp.md)
- [Rust in a game](concepts/rust.md)

## The editor

[Hierarchy](editor/hierarchy.md), [Inspector](editor/inspector.md), [Scene view](editor/scene-view.md), [Project panel](editor/project-panel.md), [Game view](editor/game-view.md), [Profiler](editor/profiler.md), [Logs and crash reports](editor/logs-and-crash-reports.md), [Version Control](editor/version-control.md), [Online projects](editor/online-projects.md), [AI agents](editor/ai-agents.md).

## Making a game

| Topic | Pages |
| --- | --- |
| Scripting | [Systems and schedules](scripting/systems.md), [transforms](scripting/transforms.md), [layers](scripting/layers.md), [lists](scripting/lists.md), [texts](scripting/texts.md), [game lifecycle](scripting/lifecycle.md), [player preferences](scripting/preferences.md), [encryption](scripting/encryption.md), [random numbers and noise](scripting/random.md), [Rust and Bevy components](scripting/rust-components.md), [performance](scripting/performance.md) |
| Graphics | [Cameras](graphics/cameras.md), [camera shots](graphics/camera-shots.md), [lights](graphics/lights.md), [sun](graphics/sun.md), [moon](graphics/moon.md), [clouds](graphics/clouds.md), [meshes and materials](graphics/meshes-and-materials.md), [textures](graphics/textures.md), [render textures](graphics/render-textures.md), [videos](graphics/videos.md), [models](graphics/models.md), [blend shapes](graphics/blend-shapes.md), [terrain](graphics/terrain.md), [shaders](graphics/shaders.md), [window and display](graphics/display.md) |
| 2D | [Sprites](2d/sprites.md), [tilemaps](2d/tilemaps.md), [2D lights](2d/lights-2d.md), [2D cameras](2d/cameras-2d.md) |
| Animation and audio | [Animation clips](animation/clips.md), [the Animator](animation/animator.md), [tweens](animation/tweens.md), [splines](animation/splines.md), [audio sources](audio/sources.md), [buses and effects](audio/mixer.md) |
| UI and input | [UI documents](ui/documents.md), [style sheets](ui/style-sheets.md), [rich text and text effects](ui/rich-text.md), [UI from code](ui/binding.md), [input actions](input/actions.md), [keyboard, mouse, touch and gamepads](input/devices.md) |
| Localization | [Languages and strings](localization/strings.md), [localized images, sounds and fonts](localization/assets.md), [numbers, dates and right-to-left](localization/formats.md) |
| Effects | [Particle Emitter](effects/particle-emitter.md), [Trail](effects/trail.md), [Line](effects/line.md), [Particle Force Field](effects/force-field.md) |
| Physics and navigation | [Physics 2D](physics-2d/bodies.md), [Physics 3D](physics-3d/bodies.md), [Navigation](navigation/navmeshes.md) |
| Multiplayer | [Servers, players and messages](multiplayer/messages.md), [Replication](multiplayer/replication.md) |
| Analytics | [Analytics](analytics/analytics.md), [GameAnalytics](analytics/gameanalytics.md) |
| Purchases | [In-app purchases](purchases/purchases.md), [the Test Store](purchases/test-store.md), [stores](purchases/stores.md) |
| Ads | [Ads](ads/ads.md), [Test Ads](ads/test-ads.md), [AdMob](ads/admob.md) |
| Achievements | [Achievements](achievements/achievements.md) |
| Leaderboards | [Leaderboards](leaderboards/leaderboards.md) |
| Steam | [Steam](steam/steam.md) |
| Google Play Games | [Google Play Games](google-play-games/google-play-games.md) |
| Game Center | [Game Center](game-center/game-center.md) |
| Packages and the web | [Using packages](packages/using.md), [making a package](packages/making.md), [calling JavaScript](web/javascript.md) |

## Tutorials

[Coming from another engine](../tutorials/index.md), [your first 3D game](../tutorials/first-3d-game.md) and [your first 2D game](../tutorials/first-2d-game.md).

## Code examples

The C# examples leave out the `namespace` line and most `using` lines. Put the code you copy in your game's namespace, or it doesn't build (see [C# in a game](concepts/csharp.md)).
