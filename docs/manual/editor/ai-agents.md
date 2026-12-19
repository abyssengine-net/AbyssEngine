# AI agents

While the editor has your game open, AI coding agents such as Claude Code, Codex, Cursor and GitHub Copilot can work in it. They see the open scene's entities and their components, the log and the Game view, and they edit the scene and the game's packages the way you do. An agent that sees what your game does can check its own work. The editor answers agents with the Model Context Protocol (MCP), on your computer only.

## Connect an agent

When the editor opens your game, it writes its address into two files in the game's folder:

| File | Read by |
| --- | --- |
| `.mcp.json` | Claude Code, and other agents that read a project's MCP servers from it |
| `.vscode/mcp.json` | GitHub Copilot in VS Code |

Claude Code asks once whether to use the servers in `.mcp.json`. Answer yes. VS Code lists the `abyss` server in `.vscode/mcp.json`. Start it there if it hasn't started.

For any other agent, choose **Help ▸ Copy Agent Address** and add the address to the agent's MCP servers as a Streamable HTTP server. Your agent's documentation says how.

Commit both files with your game, so your teammates' agents connect too. The editor keeps the same address from then on. If another program on a computer already uses its port, the editor there picks another and writes it into the files.

The editor must be open with your game for an agent to reach it. If you start the agent first, it connects once the editor is open. In Claude Code, reconnect with `/mcp`.

## What agents can see

| Tool | What it gives the agent |
| --- | --- |
| `editor_state` | The game, the open scene, or the prefab, UI document or model open on its own in its place, and whether it has unsaved changes, whether the game is playing, the selected entity, whether the scripts are being built, whether they built and their errors, and how many errors and warnings the log holds. |
| `hierarchy` | The entities of the open scenes, with their paths, components and scenes. While a prefab is open on its own, its entities. While the game plays, the playing world's entities. |
| `inspect` | One entity's components and their values, written as a scene file writes them. |
| `components` | The components an entity can be given, as **Add Component** lists them. |
| `logs` | Lines of the log: what the editor, your game and its script builds said. |
| `screenshot` | A picture of the Game view. The Game panel must be open and the editor's window not minimized. |
| `packages` | The game's packages with any newer versions, and the packages the agent can install. |

## What agents can change

| Tool | What it does |
| --- | --- |
| `set_field` | Sets fields of a component, as the Inspector does. |
| `add_component`, `remove_component` | Adds or removes a component, as the Inspector does. |
| `create_entity` | Makes an entity as the **Entity** menu does, or an instance of a prefab or a model. |
| `delete_entities` | Deletes entities with everything under them. |
| `rename_entity`, `move_entity` | Renames an entity, or moves it in the hierarchy, as the Hierarchy does. |
| `select` | Selects an entity, so you see it in the Hierarchy, the Inspector and the Scene view. |
| `save_scene`, `open_scene` | Saves the open scene, prefab or UI document, or opens another scene, as the **File** menu does. |
| `install_package`, `remove_package` | Installs a package, changes it to another version, or removes it, as the Package Manager does. |

Each change is one step of the editor's undo, named for the agent, such as **Undo Agent: create Cube**. Undo takes it back as it takes back yours. While the game plays, **Stop** takes back an agent's changes along with everything else changed during play, and the agent is told so.

The editor refuses a change, and tells the agent why, where it would ask you first:

- While the editor asks you a question, an agent changes nothing until you answer.
- `open_scene` doesn't drop unsaved changes. Save them, or have the agent save them first.
- While the Animation window records or shows its clip on the scene, an agent doesn't set values, as they would be keyed into the clip.
- While a UI document or a model's prefab is open on its own, an agent changes nothing in it.

An agent installs only the engine's own packages and the packages your account owns. It never buys a package or adds one to your account. A package must be signed by someone the editor trusts and made for this version of the engine. The agent doesn't install a version that would replace files you changed in the package or break another package; it doesn't remove a package your game still uses, or one the registry couldn't give back. Do those in the Package Manager, where you see what would happen. After a package change, the game's scripts build again.

While an agent works with the editor, a robot shows on the status line, left of your account. Hover over it to see the tool the agent called last.

## Safety

The editor answers only programs on your computer. It listens on 127.0.0.1, and refuses requests from web pages.

The address holds a key for your game, so an agent working on one game never reaches another game's editor. The key isn't a password: any program on your computer can read it in the game's folder, as it can read your game.
