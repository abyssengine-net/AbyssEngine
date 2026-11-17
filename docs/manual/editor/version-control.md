# Version Control

The Version Control panel shows what changed in your game since the last commit, and commits it, with Git, without leaving the editor. This page covers turning Git on or off, making a repository, reading and committing changes, branches, fetching, pulling and pushing, and the marks Git's states put on the Project panel. Open it with **Window ▸ Version Control**; the first time, it opens as a tab beside the Scene and Game panels, where the list has the most room.

The panel runs your computer's own `git`, so your name, your remotes and your sign-ins work as they do in any other Git tool. Install Git from [git-scm.com](https://git-scm.com) if the panel says it is not there. A new project made in the Hub with **Git** picked, as it is when Git is installed, is a repository from the start.

## Git or none

**Edit ▸ Project Settings ▸ Version Control ▸ Mode** says what keeps the game's history:

| Mode | What the editor does |
| --- | --- |
| **Git** | Runs Git for the Version Control panel and the Project panel's marks. A project that names no mode uses Git. |
| **None** | Runs no Git, even where the game's folder is in a repository. The panel offers **Use Git**, which switches the mode to Git. |

The mode is kept as `"versionControl"` in `settings/project.json`, `"git"` or `"none"`, so everyone on the project shares it. The Hub writes it as it makes a project, from the version control you pick there.

## Make a repository

A game in no repository shows **Create Repository**. It runs `git init` in the game's folder, writes the engine's `.gitignore` where the folder has none, and makes the game's files the first commit. Git must know who you are first: `git config --global user.name` and `user.email`.

A game inside a larger repository, such as a sample inside the engine's, shows its own files alone, each by its path from the game's folder.

## Commit changes

The list shows every file changed since the last commit, each by its path, with its state at the end of the row. The Project panel marks the same file with a badge:

| In the list | On the file in the Project panel | Meaning |
| --- | --- | --- |
| **Changed**, in amber | Pencil, on amber | Changed since the last commit |
| **New**, in green | Plus, on green | New since the last commit, whether added to Git yet or not |
| **Deleted**, in red, its name struck through | Minus, on red | Deleted |
| **Renamed**, in blue | Arrow, on blue | Renamed or moved; rest the pointer on it for where it was |
| **Conflict**, in pink | Exclamation mark, on pink | Changed on both sides of a pull or a merge, to be settled before it is committed |

A file's sidecar, the `.abyss` file beside it that keeps its identity and import settings, has no row of its own: it is committed and discarded with its file, so another computer never has one without the other. A file whose sidecar alone changed, such as a texture whose import settings you changed, is listed as changed.

Every file is ticked until you untick it. Type a summary, and a description under it if you want one, then press **Commit**, which says how many files go to which branch. Only the ticked files are committed; the others stay as they are.

Click a file to pick it in the Project panel, which shows it in the Inspector, and double-click it to open it. A file in one of the game's packages switches the Project panel to that package. Right-click a file for:

| Item | What it does |
| --- | --- |
| **Discard Changes…** | Takes the file back to how the last commit has it, after asking. A new file goes to the Recycle Bin (the Trash on a Mac). |
| **Show in Explorer** | Shows the file in your system's file manager. |
| **Copy Path** | Copies the file's whole path. |

The list is read again as files change, every few seconds, and after each thing the panel does.

## Branches

The list at the top left shows the branch you are on. Pick another to switch to it; with changes not committed, the panel asks first, as their changes go with you where Git can carry them. **New Branch…** makes a branch where you are and switches to it.

## Fetch, Pull and Push

| Button | What it does |
| --- | --- |
| **Fetch** | Asks the remote what it has, so **Pull** shows how many commits it would bring, such as ↓2. The panel fetches by itself every few minutes while the editor is open. |
| **Pull** | Brings the remote's commits into your branch, as your Git pulls. |
| **Push** | Sends your commits, such as ↑1. A branch never pushed before is pushed to `origin` and set to pull from there. |

They need a remote; add one with `git remote add origin <address>`. What went wrong is shown under the list, as Git said it.

## In the Project panel

Each changed file's tile shows its badge at the bottom right of its picture, from the table above, and a folder with a change inside it shows an amber dot there. In the list view, the mark is at the right end of the row.

Right-click a changed file, or a folder with changes inside it, for **Discard Changes…**, which asks first, then takes each changed file in it back to how the last commit has it.

## See also

- [The Project panel](project-panel.md)
- [The editor](../getting-started/editor.md)
