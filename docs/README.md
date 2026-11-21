# The manual's source

These files are the Abyss Manual, published at https://abyssengine.net/docs. The website's build reads this folder at each engine release's tag, `v0.1.5` and later, for that version's manual, and at `main` for the version still to come (`/docs/next`). Everything in this folder is published.

## Layout

- `manual.json` is the tree: each section (a tab on the site), its groups and their pages, in order, each page by its path and the title the tree shows.
- Each section is a folder named by its slug, `manual/` and `tutorials/`, holding an `index.md` (the section's first page) and its pages at the paths the tree names, `getting-started/install.md` for `getting-started/install`.
- Images go beside the pages that show them, and are linked relatively: `![The Inspector](images/inspector.png)`.
- `api/` is the Scripting API reference, never edited by hand: a page for each public type of the
  engine (`Abyss.Core`) and of the official packages, made from their code and doc comments by
  `ApiReferenceTests`, and `index.json` listing them by namespace. When a public type or its doc
  comments change, that test writes the pages again and fails once, so the new pages are committed
  with the code. A manual page links a type by its file, `[World](../../api/abyss.core.world.md)`,
  and a member by its anchor, `#spawn`, the second of a name `#spawn-1`.

## Writing a page

- Start with one `# Title`, the same title the tree gives it, then a short paragraph saying what the page covers.
- Use `##` and `###` for sections: they make the page's "On this page" list and its anchors.
- Link to another page by its relative `.md` path, `[Scenes and prefabs](../concepts/scenes-and-prefabs.md)`, with an anchor where it helps.
- Give every code block a language: `csharp`, `rust`, `json`, `toml`, `shell` or `text`.
- Write for game developers new to Abyss, in American English. The tutorials may compare Abyss with other engines; the manual's own pages describe Abyss in its own terms.
- A feature's change and its page's change go in the same commit.
- The editor opens pages by their paths: Help's, each panel's page, and each component's page (`ManualViewModel` in the editor's code, and `[AbyssComponent(Page = ...)]` on a package's components). `ManualViewModelTests` and `ManualTests` check every page and heading they name, so a page moved or a heading reworded there is changed in the code too.

`ManualTests` checks the tree against the files, every link and image, the code blocks' languages, and that only the tutorials name other engines.

## Style

People scan the manual to get something done. Keep it short and plain.

- Start with one or two sentences: what this is and when you use it.
- Use short sentences with one idea each. Write to the reader as "you", in the present tense. Contractions are fine.
- Write tasks as numbered steps, one action per step. Put UI names in **bold**.
- Put a component's settings in a table with the columns **Property** and **Description**. A description is one short sentence.
- Explain only what the reader needs for the task. Put edge cases in a short **Notes** section at the end, or leave them out. Leave out how the engine works inside unless the page is about that.
- Keep one topic per page. Split a page that grows past about 1,500 words.
- End with **See also**: links to the pages a reader needs next.

These habits make text harder to read. Rewrite them when you see them:

- Contrasts like "a build error, not a runtime bug". Say what it is.
- "Never", "always" and "at once" used for emphasis.
- Lists of three added for rhythm, and sentences that hinge on a colon.
- Chains of possessives, like "the game's project's settings". Write "your project settings".
- Selling. Describe what the feature does and leave out praise for it.
