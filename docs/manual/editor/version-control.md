# Version Control

The Version Control panel shows what changed since your last commit and lets you commit it with Git, inside the editor. Open it with **Window ▸ Version Control**.

The panel runs the `git` on your computer, so your name, remotes and sign-ins work as in any other Git tool. If the panel says Git is missing, install it from [git-scm.com](https://git-scm.com). To turn Git off for a project, set **Edit ▸ Project Settings ▸ Version Control ▸ Mode** to **None**.

## Make a repository

1. Set your Git name and email with `git config --global user.name` and `user.email`.
2. Click **Create Repository**.

The editor runs `git init`, adds a `.gitignore` if there isn't one, and commits your files.

## Commit changes

The list shows every file changed since the last commit, as **Changed**, **New**, **Deleted**, **Renamed** or **Conflict**. The Project panel marks the same files. Resolve a conflict before you commit.

1. Untick any files you don't want to commit.
2. Type a summary, and a description if you want.
3. Click **Commit**.

To return a file to the last commit, right-click it and choose **Discard Changes…**.

## Branches

The list at the top left shows your branch. Choose another to switch to it. **New Branch…** creates a branch and switches to it.

## Fetch, Pull and Push

| Button | Description |
| --- | --- |
| **Fetch** | Checks the remote, so **Pull** shows how many commits it would bring. |
| **Pull** | Brings the remote's commits into your branch. |
| **Push** | Sends your commits. A new branch is pushed to `origin` and set to track it. |

These need a remote. To make one on GitHub, click **Publish to GitHub**, which the panel shows while the repository has no remote:

1. Pick the **Owner**: your account, or an organization you're in.
2. Type the **Name**. It starts as the game's folder name.
3. Leave **Private** ticked to keep the repository to the people you give it to.
4. Click **Publish**.

The editor makes the repository on GitHub, adds it as `origin`, and pushes your branch. It signs in to GitHub as `git` on your computer does, so push to a GitHub repository once with Git first if this computer has never signed in. To use a remote somewhere else, run `git remote add origin <address>`.

## Large files

Git LFS keeps large files, such as textures, models and sounds, on a separate server, so each clone stays smaller. Set it up under **Edit ▸ Project Settings ▸ Version Control ▸ Large Files**.

| Storage | Description |
| --- | --- |
| **Abyss Engine** | Storage for your [online project](online-projects.md) on abyssengine.net, when the project is linked to one. See [Pricing](https://abyssengine.net/pricing) for how much your plan keeps. |
| **Git host's own** | The Git LFS of your remote's host, such as GitHub or GitLab. |
| **Custom URL** | Your own Git LFS server. Type its address in **Server**. |
| **Off** | Git keeps every file itself. |

Under **Files**, tick the kinds of file to keep in Git LFS. When you tick or untick a kind, files of that kind show as changed. Commit them with `.gitattributes` to move them into or out of Git LFS.

Git LFS must be installed on every computer that clones the project. Git for Windows includes it.

After you change storage, files pushed earlier stay where they were. To copy them to the new storage, run `git lfs push --all origin` once.

## See also

- [The Project panel](project-panel.md)
- [Online projects](online-projects.md)
- [The editor](../getting-started/editor.md)
