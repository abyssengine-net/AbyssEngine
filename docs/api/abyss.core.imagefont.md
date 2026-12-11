# ImageFont

Class in `Abyss.Core`, from `Abyss.Core`.

A font made of pictures of its letters, as a bitmap font's importer describes it ([`ImportContext.AddFont`](abyss.core.importcontext.md#addfont)): its size, its lines, and each letter's place on a picture. The text it draws is laid out, wrapped, moved and outlined as any font's.

```csharp
public sealed class ImageFont
```

## Remarks

A letter whose pixels are all white, its shape in its alpha, is drawn in the text's color, as a font's letters are; one in colors, an icon, is drawn in its own. [`ImageFont.Letter`](abyss.core.imagefont.md#letter)'s `tinted` says otherwise of one.

Its letters are drawn at [`ImageFont.Size`](abyss.core.imagefont.md#size) as they are, and scaled to any other size, a pixel art font best kept at a whole multiple of it. A picture, and the size, are at most 255 pixels.

## Constructors

### ImageFont

```csharp
public ImageFont(string family, int size, int ascent, int descent)
```

A font named `family` whose letters were drawn at `size` pixels.

**Parameters**

- `family`: What a sheet's `font-family` can call it.
- `size`: The size its letters were drawn at, in pixels: a line of its text at that size; 1 to 255.
- `ascent`: How far its letters reach above the line they stand on, in its pixels.
- `descent`: How far below it.

**Exceptions**

- `ArgumentOutOfRangeException`: The size is not 1 to 255.

## Properties

### Family

```csharp
public string Family { get; }
```

What a sheet's `font-family` can call it.

### Size

```csharp
public int Size { get; }
```

The size its letters were drawn at, in pixels.

### Ascent

```csharp
public int Ascent { get; }
```

How far its letters reach above the line they stand on, in its pixels.

### Descent

```csharp
public int Descent { get; }
```

How far below it.

### LineGap

```csharp
public int LineGap { get; set; }
```

The pixels left between one line's descent and the next line's ascent.

### Count

```csharp
public int Count { get; }
```

How many letters it has.

## Methods

### Page

```csharp
public int Page(string fullPath)
```

The picture at `fullPath` its letters are on, by its index: what [`ImageFont.Letter`](abyss.core.imagefont.md#letter) names it by. One named twice is one picture.

**Parameters**

- `fullPath`: Its whole path: what [`ImportContext.Beside`](abyss.core.importcontext.md#beside) gives.

### Letter

```csharp
public void Letter(int character, int page, int x, int y, int width, int height, int left, int top, int advance, bool? tinted = null)
```

A letter: the character it is and where its picture is on a page, in the page's pixels from its top left. One with no picture, a space, has a width or height of 0. A character given twice is the first; one a text lays out itself, a control or a line's end, is none.

**Parameters**

- `character`: The character, its Unicode number: `'A'`, or `0x1F3AE`.
- `page`: Its page, as [`ImageFont.Page`](abyss.core.imagefont.md#page) gave it.
- `x`: Where its picture starts, from the page's left.
- `y`: Where its picture starts, from the page's top.
- `width`: How wide its picture is: at most 255.
- `height`: How tall: at most 255.
- `left`: How far right of where the letter starts its picture starts.
- `top`: How far above the line the letter stands on its picture's top is.
- `advance`: How far after it the next letter starts.
- `tinted`: Whether the text's color tints it; null for all-white pictures to be.

**Exceptions**

- `ArgumentOutOfRangeException`: A page it has not, or a size below 0.

### Kerning

```csharp
public void Kerning(int first, int second, int amount)
```

How much nearer the letter `second` stands after `first`, in pixels: below 0 nearer, above it further.

**Parameters**

- `first`
- `second`
- `amount`
