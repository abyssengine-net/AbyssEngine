# AbyssEngine skills

Skills for AI coding agents that help make games with [AbyssEngine](https://abyssengine.net): Claude Code, Codex, Cursor, GitHub Copilot, Gemini CLI and the other tools that read the open [Agent Skills](https://agentskills.io) format. Each skill teaches an agent one kind of task the way the engine expects it, and links to the [manual](https://abyssengine.net/docs) for the rest.

| Skill | For |
| ----- | --- |
| [abyss-components-and-systems](abyss-components-and-systems/SKILL.md) | A game's C# code: components, systems, plugins, and Rust components |
| [abyss-scenes-prefabs-assets](abyss-scenes-prefabs-assets/SKILL.md) | Scenes, prefabs and assets, and loading them by the keys the build generates |
| [abyss-ui-and-input](abyss-ui-and-input/SKILL.md) | UI documents, style sheets, input actions, and localized text |
| [abyss-building-games](abyss-building-games/SKILL.md) | Building and shipping a game, from the editor or the command line |
| [abyss-editing-scenes](abyss-editing-scenes/SKILL.md) | Reading and editing scene and prefab files by hand |

## In a game

The editor writes these skills into every game it opens, in `.agents/skills/` (read by Codex, Cursor and others) and `.claude/skills/` (Claude Code), and writes them again when the game moves to another engine version. So a game's skills always describe the engine it is made with. Commit them with the game, so agents in the cloud and teammates without the editor have them too.

The folders whose names start with `abyss-` are the engine's: the editor replaces them, and removes one the engine no longer has. Put a game's own skills in folders of other names.

## Without the editor

Take the skills of your engine's version from its tag, from [v0.16.0](https://github.com/abyssengine-net/AbyssEngine/tree/v0.16.0/skills) on, and copy the `abyss-*` folders into `.agents/skills/` and `.claude/skills/` in your game, or in your home folder to have them in every project. The skills on `main` describe the engine being made, not a released one.

## Changing them

The skills change with the engine: a change that makes one wrong updates it in the same commit. See [AGENTS.md](../AGENTS.md).
