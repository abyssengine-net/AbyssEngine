# Online projects

An online project is your game's place on abyssengine.net. The site services your game uses belong to it.

## Make one and link the game

When you're signed in, the Hub creates an online project with each new game. For a game without one:

1. Open **Edit ▸ Project Settings ▸ Services**.
2. Enter a name in **New Project**.
3. Choose an **Owner**: **You**, or a team you own or administer.
4. Click **Make Project**.

To use an existing project instead, choose it from **Link**. **Unlink** removes the link, and the project stays on the site.

If you signed in before online projects existed, sign out of the editor and back in before you make one.

## The link is the game's

The link is saved as `"onlineProject"` in `settings/project.json`. Commit it with the game, and everyone who works on the game uses the same project. Who can use it depends on the owner:

- **Your own** project is visible only to you.
- **A team's** project is for its members. Owners and admins can make, rename and remove its projects. To make a team and add members, go to **Account ▸ Publishers** on the site.

A linked game can keep its large files in its project's storage. See [Large files](version-control.md#large-files).

A linked game can host through the engine's relay, and list its games in lobbies for players to find. See [Players anywhere](../multiplayer/messages.md#players-anywhere).

## On the website

**Account ▸ Projects** on abyssengine.net lists your projects and your teams' projects. You can make, rename and remove projects there, and copy their IDs. When you remove a project, games linked to it are unlinked.

## See also

- [Version Control](version-control.md)
