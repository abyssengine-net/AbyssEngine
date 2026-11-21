# Online projects

An online project is your game's place on abyssengine.net. The site services your game uses belong to it.

## Make one and link the game

When you're signed in, the Hub creates an online project with each new game. For a game without one:

1. Open **Edit ▸ Project Settings ▸ Services**.
2. Enter a name in **New Project**. It starts as the game's folder name.
3. Choose an **Owner**: **You**, or a team you own or administer.
4. Click **Make Project**.

To use an existing project instead, choose it from **Link**.

Once linked, the page shows the project's name, owner and ID. **Open on Website** opens your projects on abyssengine.net. **Unlink** removes the link, and the project stays on the site.

When you're signed out, the page shows the linked ID and **Sign In**. If you signed in before online projects existed, sign out of the editor and back in before you make one.

## The link is the game's

The link is saved as `"onlineProject"` in `settings/project.json`. Commit it with the game, and everyone who works on the game uses the same project. Who can use it depends on the owner:

- **Your own** project is visible only to you.
- **A team's** project is for its members. Owners and admins can make, rename and remove its projects. To make a team and add members, go to **Account ▸ Publishers** on the site.

If the game is linked to a project you can't see, the Services page says so. Link it to one of yours, or unlink it.

A linked game can keep its large files in its project's storage. See [Large files](version-control.md#large-files).

## On the website

**Account ▸ Projects** on abyssengine.net lists your projects and your teams' projects. You can make, rename and remove projects there, and copy their IDs. When you remove a project, games linked to it are unlinked.

## See also

- [Version Control](version-control.md)
