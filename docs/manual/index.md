# The Abyss Manual

Abyss is a game engine built on Bevy, with C# for your game's code, Rust where you want it, and an editor to build your scenes in. This manual covers what the engine and the editor do and how to use them.

## Start here

If you are new to Abyss, read these in order:

1. [Install the Hub](getting-started/install.md) and an engine version.
2. [Your first project](getting-started/first-project.md): make one from a template and press Play.
3. [The editor's windows](getting-started/editor.md): what each panel is for.
4. [Build and run your game](getting-started/build.md) on Windows, macOS, Linux or the web.

## How Abyss works

These pages explain the ideas the rest of the manual builds on:

- [Entities, components and systems](concepts/ecs.md): the data model every game is made of.
- [Scenes and prefabs](concepts/scenes-and-prefabs.md): how a game's worlds are saved, loaded and reused.
- [Assets, identities and addresses](concepts/assets.md): how files become what a game draws and plays, and how code finds them.
- [C# in a game](concepts/csharp.md): components, systems and plugins written in C#.
- [Rust in a game](concepts/rust.md): the same written in Rust, beside the engine.

## The editor

- [The Hierarchy](editor/hierarchy.md), [the Inspector](editor/inspector.md), [the Scene view](editor/scene-view.md), [the Project panel](editor/project-panel.md), [the Game view](editor/game-view.md), [the Profiler](editor/profiler.md), [Version Control](editor/version-control.md) and [online projects](editor/online-projects.md), each in depth.

## Making a game

| Topic | Pages |
| --- | --- |
| Scripting | [Systems and schedules](scripting/systems.md), [transforms](scripting/transforms.md), [layers](scripting/layers.md), [a game's start, flows and services](scripting/lifecycle.md), [player preferences](scripting/preferences.md), [noise and random numbers](scripting/random.md), [components from Rust and Bevy](scripting/rust-components.md), [performance](scripting/performance.md) |
| Graphics | [Cameras](graphics/cameras.md), [lights](graphics/lights.md), [meshes and materials](graphics/meshes-and-materials.md), [textures](graphics/textures.md), [models](graphics/models.md), [shaders](graphics/shaders.md), [the window and display](graphics/display.md) |
| 2D | [Sprites](2d/sprites.md), [tilemaps](2d/tilemaps.md), [2D lights](2d/lights-2d.md), [2D cameras](2d/cameras-2d.md) |
| Animation and audio | [Animation clips](animation/clips.md), [the Animator](animation/animator.md), [sounds and audio sources](audio/sources.md), [buses and effects](audio/mixer.md) |
| UI and input | [UI documents and controls](ui/documents.md), [style sheets](ui/style-sheets.md), [UI from code](ui/binding.md), [input actions](input/actions.md), [keyboard, mouse and gamepads](input/devices.md) |
| Effects | [Particle Emitter](effects/particle-emitter.md), [Trail](effects/trail.md), [Line](effects/line.md), [Particle Force Field](effects/force-field.md) |
| Physics and navigation | [Physics 2D](physics-2d/bodies.md), [Physics 3D](physics-3d/bodies.md), [Navigation](navigation/navmeshes.md) |
| Packages and the web | [Using packages](packages/using.md), [making a package](packages/making.md), [calling JavaScript](web/javascript.md) |

## Tutorials

Step by step: [coming from another engine](../tutorials/index.md), and [a first 3D game](../tutorials/first-3d-game.md) or [a first 2D game](../tutorials/first-2d-game.md).

## Code in this manual

The C# examples leave out the `namespace` line, and often the `using` lines a file needs. Put what you copy into your game's namespace, as a script the Project panel makes starts: a type outside it is a build error (see [C# in a game](concepts/csharp.md)).
