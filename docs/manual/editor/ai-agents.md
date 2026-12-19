# AI agents

While the editor has your game open, AI coding agents such as Claude Code, Codex, Cursor and GitHub Copilot can look at it: the open scene's entities and their components, the log, and the Game view. An agent that sees what your game does can check its own work. The editor answers agents with the Model Context Protocol (MCP), on your computer only.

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

## What agents can do

| Tool | What it gives the agent |
| --- | --- |
| `editor_state` | The game, the open scene and whether it has unsaved changes, whether the game is playing, the selected entity, whether the scripts built and their errors, and how many errors and warnings the log holds. |
| `hierarchy` | The entities of the open scenes, with their paths, components and scenes. While the game plays, the playing world's entities. |
| `inspect` | One entity's components and their values, written as a scene file writes them. |
| `components` | The components an entity can be given, as **Add Component** lists them. |
| `logs` | Lines of the log: what the editor, your game and its script builds said. |
| `screenshot` | A picture of the Game view. The Game panel must be open and the editor's window not minimized. |

These tools only read. They change nothing in your game.

While an agent works with the editor, a robot shows on the status line, left of your account. Hover over it to see the tool the agent called last.

## Safety

The editor answers only programs on your computer. It listens on 127.0.0.1, and refuses requests from web pages.

The address holds a key for your game, so an agent working on one game never reaches another game's editor. The key isn't a password: any program on your computer can read it in the game's folder, as it can read your game.
