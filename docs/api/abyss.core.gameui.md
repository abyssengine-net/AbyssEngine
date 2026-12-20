# GameUi

Class in `Abyss.Core`, from `Abyss.Core`.

A game's interface as it plays: the documents its UI Documents show, each given the class the build made of it, and what their elements do, heard; see [`World.Ui`](abyss.core.world.md#ui).

```csharp
public sealed class GameUi
```

## Remarks

Between frames every UI Document is looked at: a document not shown yet is loaded as a prefab is and shown apart from the scene, one whose UI Document is gone or names another goes, and what elements did is heard in order (the class's handlers, [`UiElement.WasClicked`](abyss.core.uielement.md#wasclicked)). All go as the game stops. A template placed in a document gets its own class, made first, hearing its own elements.

## Properties

### World

```csharp
public World World { get; }
```

The world it is the interface of.

### ShownCount

```csharp
public int ShownCount { get; }
```

How many documents are shown.

### Touch

```csharp
public bool Touch { get; set; }
```

Whether the game is on a touch screen: every document's top has the class `touch` while it is, so a sheet can make what a finger presses bigger (`.touch .button { padding: 16px; }`), and a dropdown set to suit the screen opens in the middle. The platform's at first; set, the game's.

### Pointer

```csharp
public Vector2? Pointer { get; }
```

Where the pointer is over the game's picture, in its documents' units - the reference resolution's - so an element moved there ([`UiElement.MoveTo`](abyss.core.uielement.md#moveto)) is under it; null while the mouse is not the game's or is off its picture.

### Typing

```csharp
public UiTyping? Typing { get; }
```

The text or number field being typed into - the one with focus - or null for none: for a keyboard the engine does not show itself, such as Steam's floating one on a Steam Deck or the game's own drawn for a gamepad. A phone's keyboard, and a browser's on a touch screen, the engine shows by itself.

### Engaged

```csharp
public ulong Engaged { get; }
```

The panel in the world keys and a gamepad are in, as its entity; zero for none. See [`GameUi.Engage`](abyss.core.gameui.md#engage).

### PanelInFront

```csharp
public ulong PanelInFront { get; }
```

The panel in the world in front of the player, as its entity, zero for none: the one the middle of the screen looks at, or else the one seen whose middle is drawn nearest it, facing the camera and not hidden. The one Submit engages, and one a game can say it can be used.

## Methods

### Mirror

```csharp
public void Mirror(ulong entity, bool mirrored = true)
```

Mirrors interface the game built in code, a node and what is under it, while the game reads right to left, as a document is: laid out right to left, left and right swapped in position, margins and paddings, text aligned the other way; borders and corners stay as drawn. Given back as the language reads left to right, except what code set since. A document needs none.

**Parameters**

- `entity`: A node of the interface the game spawned.
- `mirrored`: Whether to mirror it; false to stop.

**Exceptions**

- `AbyssException`: The entity is gone, or is no node of an interface.

### Register

```csharp
public void Register(AssetGuid document, Func<UiView> make)
```

Says which class to make for the document of identity `document` as it is shown: what the build writes into a game for each of its documents.

**Parameters**

- `document`
- `make`

### Register\<T\>

```csharp
public void Register<T>(AssetGuid document, Func<T> make) where T : UiView
```

Says which class to make for the document of identity `document` as it is shown, or as an instance of it is made under an element ([`UiElement.Add`](abyss.core.uielement.md#addt)), by its type: what the build writes into a game for each of its documents. The document is loaded then, so an instance of it made as the game plays is shown at once.

**Type parameters**

- `T`

**Parameters**

- `document`
- `make`

### ElementOf

```csharp
public UiElement ElementOf(ulong entity)
```

The element `entity` is, to be read and changed as a document's class reads and changes its own: one of a document's, found by a query or kept from before.

**Parameters**

- `entity`

### HasClassFor

```csharp
public bool HasClassFor(AssetGuid document)
```

Whether a class is made for the document of identity `document` as it is shown; see [`Register`](abyss.core.gameui.md#register).

**Parameters**

- `document`

### Find\<T\>

```csharp
public T? Find<T>() where T : UiView
```

The class shown for the document `T`, where one is: the first, where several are.

**Type parameters**

- `T`

### Find\<T\>

```csharp
public T? Find<T>(ulong owner) where T : UiView
```

The class shown for the document `T` by the UI Document of the entity `owner`, or the document opened as `owner`; null where it shows another document, or none yet.

**Type parameters**

- `T`

**Parameters**

- `owner`

### Open

```csharp
public ulong Open(AssetGuid document, bool modal = false, int sortOrder = 0)
```

Shows the document of identity `document` as the game plays, on an entity of its own, as a UI Document shows one: drawn by the game's last camera above lower `sortOrder`s, and where `modal`, holding the game (only the UI input map on, focus kept in it, Cancel its class's `OnCancel`): an inventory, a pause menu. Shown from the next frame; [`GameUi.Close`](abyss.core.gameui.md#close) takes it away.

**Parameters**

- `document`
- `modal`
- `sortOrder`

**Returns** The entity that shows it.

**Exceptions**

- `AbyssException`: `AbyssStatus.InvalidUiRequest` for [`AssetGuid.None`](abyss.core.assetguid.md#none).

### Open\<T\>

```csharp
public ulong Open<T>(bool modal = false, int sortOrder = 0) where T : UiView
```

Shows the document whose class is `T`; see [`GameUi.Open`](abyss.core.gameui.md#open).

**Type parameters**

- `T`

**Parameters**

- `modal`
- `sortOrder`

**Exceptions**

- `InvalidOperationException`: No document's class is `T`: the build registers each document's.

### Close

```csharp
public void Close(ulong owner)
```

Takes away a document [`GameUi.Open`](abyss.core.gameui.md#open) showed, by the entity it gave: the entity goes, and with it the document, its class hearing `OnHidden`. Nothing for an entity that is gone already.

**Parameters**

- `owner`

### Engage

```csharp
public bool Engage(ulong panel)
```

Engages the panel in the world `panel`, as Submit with nothing focused engages the one in front: its first element that can have focus (one ticked Focus First, else the first) given it, the UI map on and the game's others off, until Cancel or [`GameUi.Release`](abyss.core.gameui.md#release). For using what the player walked up to by an action of the game's own.

**Parameters**

- `panel`

**Returns** Whether it is engaged: not where it is no panel showing a document with an element that can have focus, nor while a modal document is shown.

### Release

```csharp
public bool Release()
```

Lets go of the panel engaged, as Cancel does but for its document hearing it: focus given back to what had it before, and the game's maps as they were. Whether one was engaged.

### ShowAgain

```csharp
public void ShowAgain()
```

Shows every document afresh, from its file as it is now: each taken away, its class told it is hidden, and built again in the next frame. What the editor does as a document's file is written while the game is not playing, so its preview is what was saved.

### ShowAgain

```csharp
public void ShowAgain(AssetGuid document)
```

Shows every document of identity `document` afresh from its file as it is now, the others as they are: taken away, its class told, and built again next frame with a new class. What the editor does as a document's file is written; what was typed into it, or its class kept, is gone.

**Parameters**

- `document`
