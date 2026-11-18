# Online projects

An online project is your game's place on abyssengine.net. The game's folder names it by its id, and the services the game uses on the site belong to it. This page covers making a project, linking a game to one, and who can use it.

## Make one and link the game

The Hub makes an online project as it makes a new game, while you are signed in. For a game made without one, open **Edit ▸ Project Settings ▸ Services**:

- **New Project** is what the project is called, the game's folder name to start with. **Owner** is **You**, or a team you own or administer. **Make Project** makes it on the site and links the game to it.
- **Link** lists your projects and your teams'. Pick one to link the game to it instead.

Once the game is linked, the page shows the project's name, whose it is, and its id. **Open on Website** opens your projects on abyssengine.net, where you rename and remove them. **Unlink** links the game to nothing; the project stays yours on the site.

Signed out, the page shows the id the game is linked to and **Sign In**. A computer that signed in before online projects existed is asked to sign out of the editor and in again before it makes one.

## The link is the game's

The link is `"onlineProject"` in `settings/project.json`, which you commit with the game. Everyone who works on the game is linked to the same project as soon as they have the file, and nobody links again. Whether they can use it depends on whose it is:

- **Your own** project only you can see and use.
- **A team's** project its members use; its owners and admins make, rename and remove its projects. Make a team, and add members, under **Account ▸ Publishers** on the site.

A game linked to a project you cannot see, one that is another account's or was removed, says so on the Services page; link it to one of yours, or unlink it.

A linked game can keep its large files in its project's storage: see [Large files](version-control.md#large-files).

## On the website

**Account ▸ Projects** on abyssengine.net lists your projects and your teams'. Open one to copy its id, rename it or remove it, and make new ones there too. Removing a project leaves every game linked to it linked to nothing.
