# Version Control

The Version Control panel shows what changed since your last commit and lets you commit it with Git, inside the editor. Open it with **Window ▸ Version Control**.

The panel runs the `git` on your computer, so your name, remotes and sign-ins work as in any other Git tool. If the panel says Git is missing, install it from [git-scm.com](https://git-scm.com).

## Git or none

Set **Edit ▸ Project Settings ▸ Version Control ▸ Mode**:

| Mode | Description |
| --- | --- |
| **Git** | The editor runs Git for the Version Control panel and the Project panel's marks. This is the default. |
| **None** | The editor doesn't run Git, even in a repository. The panel offers **Use Git** to switch. |

The mode is saved as `"versionControl"` in `settings/project.json`, so everyone on the project shares it. The Hub sets it when you create a project.

## Make a repository

If your project isn't in a repository, click **Create Repository**. The editor runs `git init`, adds a `.gitignore` if there isn't one, and commits your files. Set your Git name and email first with `git config --global user.name` and `user.email`.

A project inside a larger repository shows only its own files.

## Commit changes

The list shows every file changed since the last commit. The Project panel marks the same files.

| In the list | In the Project panel | Meaning |
| --- | --- | --- |
| **Changed**, in amber | Pencil | Changed. |
| **New**, in green | Plus | New. |
| **Deleted**, in red | Minus | Deleted. |
| **Renamed**, in blue | Arrow | Renamed or moved. Hover over it to see the old path. |
| **Conflict**, in pink | Exclamation mark | Changed on both sides of a pull or merge. Resolve it before you commit. |

A file's `.abyss` sidecar has no row. It's committed and discarded with its file. A file whose import settings changed shows as changed.

To commit:

1. Untick any files you don't want to commit. Every file starts ticked.
2. Type a summary, and a description if you want.
3. Click **Commit**.

Click a file to select it in the Project panel, or double-click it to open it. Right-click a file for these commands:

| Command | Description |
| --- | --- |
| **Discard Changes…** | Returns the file to the last commit, after asking. A new file goes to the Recycle Bin, or the Trash on a Mac. |
| **Show in Explorer** | Shows the file in your file manager. |
| **Copy Path** | Copies the file's full path. |

## Branches

The list at the top left shows your branch. Choose another to switch to it. If you have uncommitted changes, the panel asks first. **New Branch…** creates a branch and switches to it.

## Fetch, Pull and Push

| Button | Description |
| --- | --- |
| **Fetch** | Checks the remote, so **Pull** shows how many commits it would bring, such as ↓2. The panel also fetches every few minutes. |
| **Pull** | Brings the remote's commits into your branch. |
| **Push** | Sends your commits, such as ↑1. A new branch is pushed to `origin` and set to track it. |

These need a remote. To add one, run `git remote add origin <address>`. Errors from Git show under the list. A bar under the buttons shows progress, including the transfer of [large files](#large-files).

## Large files

Git keeps every version of every file, so textures, models and sounds make each clone larger over time. Git LFS keeps these files on a separate server. Set it up under **Edit ▸ Project Settings ▸ Version Control ▸ Large Files**.

| Storage | Description |
| --- | --- |
| **Abyss Engine** | Storage for your [online project](online-projects.md) on abyssengine.net, when the project is linked to one. Each file can be up to 5 GB. The projects your plan pays for keep 5 GB together on Free and 100 GB on Pro; see [Pricing](https://abyssengine.net/pricing). **Kept** shows how much the project uses. |
| **Git host's own** | The Git LFS of your remote's host, such as GitHub or GitLab. |
| **Custom URL** | Your own Git LFS server. Type its address in **Server**. |
| **Off** | Git keeps every file itself. |

Under **Files**, tick the kinds of file to keep in Git LFS: Images, Models, Audio, Video and Fonts. Hover over a kind to see its file types. All kinds start ticked.

The editor writes these settings to `.gitattributes` and `.lfsconfig`. Your own lines in `.gitattributes` are kept. When you tick or untick a kind, files of that kind show as changed. Commit them with `.gitattributes` to move them into or out of Git LFS.

Git LFS must be installed on every computer that clones the project. Git for Windows includes it. If it's missing, the page shows **Get Git LFS**.

With **Abyss Engine** storage, the editor saves its sign-in in your system's credential store, so pushes from the command line and other Git tools work too. Signing out of the editor removes it.

## Notes

- After you change storage, files pushed earlier stay where they were. To copy them to the new storage, run `git lfs push --all origin` once.

## See also

- [The Project panel](project-panel.md)
- [Online projects](online-projects.md)
- [The editor](../getting-started/editor.md)
