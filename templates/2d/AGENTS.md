# AGENTS.md

This is a game made with [AbyssEngine](https://abyssengine.net): C# on an engine built on Bevy, with scenes made in the editor. These notes are for AI coding agents working on it. Add the game's own rules below.

## Skills

The engine's skills are in `.agents/skills/` and `.claude/skills/`, in the folders whose names start with `abyss-`. Use the one that fits the task before you write code, scenes, UI or builds. They describe this game's engine version, and the editor writes them again when the game moves to another, so don't edit them: put the game's own skills in folders of other names. The [manual](https://abyssengine.net/docs) covers what a skill only names.

## The project

- `scripts/`: the game's C# code.
- `assets/`: scenes, prefabs, UI documents, style sheets, string tables, models, images and sounds. Each file has a `.abyss` file beside it that holds its identity: move, rename or delete the two together.
- `settings/`: the project's settings, such as `build.json`, `input.json` and `packages.json`. `project.json` names the engine version.
- `dotnet build` builds the game's code. Open the game in the editor and press Play to run it.

## Rules

- Don't edit what the build writes: `bin/`, `obj/`, `cache/`, `builds/`, and the code it generates, such as `Strings`, `Actions` and the half of a UI document's class it writes.
- Components are data with no methods. Behavior lives in systems.
- Code may call the engine every frame with the same values: the engine skips what didn't change. Don't keep the last value to compare it.
