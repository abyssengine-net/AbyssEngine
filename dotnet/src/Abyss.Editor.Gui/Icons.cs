using System.Globalization;
using System.Reflection;
using System.Text;

namespace Abyss.Editor.Gui;

/// <summary>
/// The icons the editor draws: characters of Phosphor's filled font, named as Phosphor names them.
/// </summary>
/// <remarks>
/// <para>
/// An icon is a one-character string, so it goes wherever text does (a button label, a row name, a
/// search box hint) and takes that text's color. It needs <see cref="GuiOptions.IconFontPath"/> to be
/// Phosphor's font; otherwise the character has no glyph and draws as the replacement character.
/// </para>
/// <para>
/// The code points are Phosphor 2.1.2's, from <c>style.css</c> beside the font in
/// <c>assets/fonts/Phosphor</c>, in the Private Use Area. A test reads that file and checks every
/// constant here against the icon of its name, so a wrong number fails, and so does an icon that moves
/// in a later release.
/// </para>
/// <para>
/// Adding one is a line here: the constant, in PascalCase after Phosphor's name (see
/// <see href="https://phosphoricons.com"/>, Fill weight). The atlas requests exactly the icons this
/// class declares, so the font's other 1,530 cost nothing until used.
/// </para>
/// </remarks>
public static class Icons
{
    /// <summary>Phosphor's <c>android-logo</c>, for Android in Build Settings' platforms.</summary>
    public const string AndroidLogo = "\uE008";

    /// <summary>Phosphor's <c>apple-logo</c>, for macOS in Build Settings' platforms.</summary>
    public const string AppleLogo = "\uE516";

    /// <summary>Phosphor's <c>app-window</c>, for a window a package adds to the editor, and for the game's interface as a whole.</summary>
    public const string AppWindow = "\uE5DA";

    /// <summary>Phosphor's <c>arrow-clockwise</c>, for Redo.</summary>
    public const string ArrowClockwise = "\uE036";

    /// <summary>Phosphor's <c>arrow-counter-clockwise</c>, for Undo.</summary>
    public const string ArrowCounterClockwise = "\uE038";

    /// <summary>Phosphor's <c>arrow-down</c>: how many commits Pull brings.</summary>
    public const string ArrowDown = "\uE03E";

    /// <summary>Phosphor's <c>arrow-up</c>: how many commits Push sends.</summary>
    public const string ArrowUp = "\uE08E";

    /// <summary>Phosphor's <c>arrow-elbow-down-right</c>, an arrow turning down and to the right, for pasting under what is picked.</summary>
    public const string ArrowElbowDownRight = "\uE046";

    /// <summary>Phosphor's <c>arrow-right</c>, for a fade from one state to another.</summary>
    public const string ArrowRight = "\uE06C";

    /// <summary>Phosphor's <c>arrows-clockwise</c>, two arrows chasing each other round, for Refresh and the Scene panel's Rotate tool.</summary>
    public const string ArrowsClockwise = "\uE094";

    /// <summary>Phosphor's <c>arrows-down-up</c>, an arrow up beside one down, for a Terrain's Raise or Lower brush.</summary>
    public const string ArrowsDownUp = "\uE098";

    /// <summary>Phosphor's <c>arrows-horizontal</c>, an arrow pointing both ways along a line, for a blend space along one field.</summary>
    public const string ArrowsHorizontal = "\uEB06";

    /// <summary>Phosphor's <c>arrows-in-line-vertical</c>, two arrows pointing in to a line, for a Terrain's Flatten brush and the Hierarchy's Collapse all.</summary>
    public const string ArrowsInLineVertical = "\uE532";

    /// <summary>Phosphor's <c>arrows-out-cardinal</c>, four arrows pointing out, for the Scene panel's Move tool.</summary>
    public const string ArrowsOutCardinal = "\uE0A4";

    /// <summary>Phosphor's <c>arrows-out-line-vertical</c>, two arrows pointing out from a line, for the Hierarchy's Expand all.</summary>
    public const string ArrowsOutLineVertical = "\uE536";

    /// <summary>Phosphor's <c>arrows-out-simple</c>, two arrows pointing apart, for the Scene panel's Scale tool.</summary>
    public const string ArrowsOutSimple = "\uE0A6";

    /// <summary>Phosphor's <c>blueprint</c>, for a data asset's file, a struct's values, in the project.</summary>
    public const string Blueprint = "\uEDA0";

    /// <summary>Phosphor's <c>bone</c>, for a model's skin in its import.</summary>
    public const string Bone = "\uE7F2";

    /// <summary>Phosphor's <c>book-open-text</c>, an open book, for Help > Manual.</summary>
    public const string BookOpenText = "\uE8F2";

    /// <summary>Phosphor's <c>bounding-box</c>, for a handle at the middle of what is picked, and the Scene panel's mark of a Camera Bounds 2D.</summary>
    public const string BoundingBox = "\uE6CE";

    /// <summary>Phosphor's <c>box-arrow-up</c>, a box with an arrow coming out of it, for unpacking an instance of a prefab.</summary>
    public const string BoxArrowUp = "\uEE54";

    /// <summary>Phosphor's <c>bug</c>, for Help \u25B8 Report a Bug.</summary>
    public const string Bug = "\uE5F4";

    /// <summary>Phosphor's <c>camera</c>, for the Game panel's screenshot.</summary>
    public const string Camera = "\uE10E";

    /// <summary>Phosphor's <c>caret-down</c>: a group or folder that is open.</summary>
    public const string CaretDown = "\uE136";

    /// <summary>Phosphor's <c>caret-right</c>: a group or folder folded away.</summary>
    public const string CaretRight = "\uE13A";

    /// <summary>Phosphor's <c>caret-left</c>: an image's slices shown beside it in the Project panel, which a click on it hides.</summary>
    public const string CaretLeft = "\uE138";

    /// <summary>Phosphor's <c>chart-line</c>: a curve on a clip's timeline.</summary>
    public const string ChartLine = "\uE154";

    /// <summary>Phosphor's <c>chart-scatter</c>, dots on a plane, for a blend space along two fields.</summary>
    public const string ChartScatter = "\uEAAC";

    /// <summary>Phosphor's <c>check</c>, for a scene the game holds ready, at the end of its heading.</summary>
    public const string Check = "\uE182";

    /// <summary>Phosphor's <c>check-circle</c>: something right, or done, on a row of a plugin's window.</summary>
    public const string CheckCircle = "\uE184";

    /// <summary>Phosphor's <c>circle</c>, for a circle made in the 2D Object menu.</summary>
    public const string Circle = "\uE18A";

    /// <summary>Phosphor's <c>circle-half</c>, a circle half filled, for the Scene panel drawn shaded with its wireframe over it.</summary>
    public const string CircleHalf = "\uE18C";

    /// <summary>Phosphor's <c>clipboard</c>, for pasting.</summary>
    public const string Clipboard = "\uE196";

    /// <summary>Phosphor's <c>cloud</c>: a noise texture, in the Create menu.</summary>
    public const string Cloud = "\uE1AA";

    /// <summary>Phosphor's <c>cloud-arrow-down</c>: Pull, in the Version Control panel.</summary>
    public const string CloudArrowDown = "\uE1AC";

    /// <summary>Phosphor's <c>cloud-arrow-up</c>: Push, in the Version Control panel.</summary>
    public const string CloudArrowUp = "\uE1AE";

    /// <summary>Phosphor's <c>cloud-fog</c>: a Fog Volume, in the Scene panel and in the Effects menu.</summary>
    public const string CloudFog = "\uE53C";

    /// <summary>Phosphor's <c>cloud-sun</c>: the Scene panel's Sky switch.</summary>
    public const string CloudSun = "\uE540";

    /// <summary>Phosphor's <c>code</c>, two angle brackets, for Help > Scripting API.</summary>
    public const string Code = "\uE1BC";

    /// <summary>Phosphor's <c>copy</c>, two sheets one over the other, for copying.</summary>
    public const string Copy = "\uE1CA";

    /// <summary>Phosphor's <c>copy-simple</c>, a sheet with another behind it, for duplicating.</summary>
    public const string CopySimple = "\uE1CC";

    /// <summary>Phosphor's <c>cpu</c>, a chip: a package's native library, built for one platform.</summary>
    public const string Cpu = "\uE610";

    /// <summary>Phosphor's <c>crosshair-simple</c>, for a handle at the pivot of what is picked.</summary>
    public const string CrosshairSimple = "\uE1D8";

    /// <summary>Phosphor's <c>corners-out</c>, for the Game panel's Maximize on Play.</summary>
    public const string CornersOut = "\uE1D0";

    /// <summary>Phosphor's <c>device-rotate</c>, for turning the Game view's and a screenshot's size between portrait and landscape.</summary>
    public const string DeviceRotate = "\uEDF2";

    /// <summary>Phosphor's <c>cube</c>, for an object in the hierarchy, making an empty one, a model in the project, a handle turned as what is picked, and the Scene panel drawn shaded.</summary>
    public const string Cube = "\uE1DA";

    /// <summary>Phosphor's <c>cube-focus</c>, a cube in a viewfinder's corners, for the Scene panel.</summary>
    public const string CubeFocus = "\uED0A";

    /// <summary>Phosphor's <c>cube-transparent</c>, a cube showing its hidden edges, for the Scene panel drawn as a wireframe and a mesh in the inspector's Mesh slot.</summary>
    public const string CubeTransparent = "\uEC7C";

    /// <summary>Phosphor's <c>cursor-click</c>, for a button, in a UI document's UI menu.</summary>
    public const string CursorClick = "\uE7C8";

    /// <summary>Phosphor's <c>cylinder</c>, for making a cylinder.</summary>
    public const string Cylinder = "\uE8FC";

    /// <summary>Phosphor's <c>device-mobile</c>, a phone, for iOS in Build Settings' platforms.</summary>
    public const string DeviceMobile = "\uE1E0";

    /// <summary>Phosphor's <c>dots-six-vertical</c>, six dots in two columns, for a row's grip in a list that is dragged into order.</summary>
    public const string DotsSixVertical = "\uEAE2";

    /// <summary>Phosphor's <c>dots-three-vertical</c>, for what more there is to do with a scene, at the end of its heading.</summary>
    public const string DotsThreeVertical = "\uE208";

    /// <summary>Phosphor's <c>ear</c>: the Input page listening for the key or button to bind.</summary>
    public const string Ear = "\uE70C";

    /// <summary>Phosphor's <c>eraser</c>: the Scene panel's Erase tool, which takes a Tilemap's tiles away.</summary>
    public const string Eraser = "\uE21E";

    /// <summary>Phosphor's <c>eye</c>: an entity drawn as what is above it is, in the Inspector's header; in the accent, drawn even under a hidden parent.</summary>
    public const string Eye = "\uE220";

    /// <summary>Phosphor's <c>eye-slash</c>: an entity hidden, and what is under it.</summary>
    public const string EyeSlash = "\uE224";

    /// <summary>Phosphor's <c>eyedropper</c>: the Scene panel's Pick tool, which takes a Tilemap's tiles up to paint with.</summary>
    public const string Eyedropper = "\uE568";

    /// <summary>Phosphor's <c>faders</c>, three sliders upright, for the Audio panel and its mix.</summary>
    public const string Faders = "\uE228";

    /// <summary>Phosphor's <c>file</c>, a plain sheet: a file, on a row of a plugin's window.</summary>
    public const string File = "";

    /// <summary>Phosphor's <c>file-dashed</c>, a sheet drawn in dashes: a file the engine does not read.</summary>
    public const string FileDashed = "\uE704";

    /// <summary>Phosphor's <c>file-arrow-down</c>, for a file a package's or the game's importer reads.</summary>
    public const string FileArrowDown = "";

    /// <summary>Phosphor's <c>file-plus</c>, for File > New Scene.</summary>
    public const string FilePlus = "\uE236";

    /// <summary>Phosphor's <c>file-c-sharp</c>, for a C# script in the project.</summary>
    public const string FileCSharp = "\uEB30";

    /// <summary>Phosphor's <c>file-code</c>: a game's shader, in violet.</summary>
    public const string FileCode = "\uE914";

    /// <summary>Phosphor's <c>file-audio</c>: a sound clip in the project, in coral.</summary>
    public const string FileAudio = "\uEA20";

    /// <summary>Phosphor's <c>file-video</c>: a video in the project.</summary>
    public const string FileVideo = "";

    /// <summary>Phosphor's <c>file-css</c>, for a stylesheet.</summary>
    public const string FileCss = "\uEB34";

    /// <summary>Phosphor's <c>file-txt</c>, for a <c>.txt</c>: a note, or a license.</summary>
    public const string FileTxt = "\uEB35";

    /// <summary>Phosphor's <c>file-js</c>: a script of a game's page, in JavaScript's yellow.</summary>
    public const string FileJs = "";

    /// <summary>Phosphor's <c>file-md</c>, for a <c>.md</c>: a note, or a license, in Markdown.</summary>
    public const string FileMd = "\uED50";

    /// <summary>Phosphor's <c>file-rs</c>: a crate's Rust in the project, its code and its manifest, in Rust's orange.</summary>
    public const string FileRs = "\uEB28";

    /// <summary>Phosphor's <c>film-slate</c>, a clapperboard, for a prefab, which is a scene file, and a scene's heading in the hierarchy.</summary>
    public const string FilmSlate = "\uE8C2";

    /// <summary>Phosphor's <c>film-strip</c>, for a model's clip.</summary>
    public const string FilmStrip = "\uE792";

    /// <summary>Phosphor's <c>flag-pennant</c>: a sync marker on a clip's timeline.</summary>
    public const string FlagPennant = "\uECF0";

    /// <summary>Phosphor's <c>flip-horizontal</c>: the Tile Palette's tiles painted flipped across.</summary>
    public const string FlipHorizontal = "\uED6A";

    /// <summary>Phosphor's <c>flip-vertical</c>: the Tile Palette's tiles painted flipped up.</summary>
    public const string FlipVertical = "\uED6C";

    /// <summary>Phosphor's <c>flashlight</c>, for making a spot light, and one in the Scene panel.</summary>
    public const string Flashlight = "\uE246";

    /// <summary>Phosphor's <c>floppy-disk</c>, for Save Scene.</summary>
    public const string FloppyDisk = "\uE248";

    /// <summary>Phosphor's <c>floppy-disk-back</c>, a disk seen from behind, for Save Scene As.</summary>
    public const string FloppyDiskBack = "\uEAF4";

    /// <summary>Phosphor's <c>folder</c>, for a folder in the project browser.</summary>
    public const string Folder = "\uE24A";

    /// <summary>Phosphor's <c>folder-open</c>, for the Project panel.</summary>
    public const string FolderOpen = "\uE256";

    /// <summary>Phosphor's <c>folder-plus</c>, for making a folder.</summary>
    public const string FolderPlus = "\uE258";

    /// <summary>Phosphor's <c>frame-corners</c>, a rectangle's four corners, for the Scene panel's Rect tool.</summary>
    public const string FrameCorners = "\uE626";

    /// <summary>Phosphor's <c>game-controller</c>, for the Game panel.</summary>
    public const string GameController = "\uE26E";

    /// <summary>Phosphor's <c>gauge</c>, for the Profiler.</summary>
    public const string Gauge = "\uE628";

    /// <summary>Phosphor's <c>git-branch</c>: the branch, and the Version Control panel.</summary>
    public const string GitBranch = "\uE278";

    /// <summary>Phosphor's <c>github-logo</c>, for Publish to GitHub in the Version Control panel.</summary>
    public const string GithubLogo = "\uE576";

    /// <summary>Phosphor's <c>gear-six</c>, for Project Settings.</summary>
    public const string GearSix = "\uE272";

    /// <summary>Phosphor's <c>globe</c>, for a handle turned as the world is, and a localized asset.</summary>
    public const string Globe = "\uE288";

    /// <summary>Phosphor's <c>graphics-card</c>, for the Profiler's GPU button.</summary>
    public const string GraphicsCard = "\uE612";

    /// <summary>Phosphor's <c>grid-four</c>, a square in four, for making a plane and the Scene panel's grid.</summary>
    public const string GridFour = "\uE296";

    /// <summary>Phosphor's <c>grid-nine</c>, a square in nine, for making a Tilemap in the 2D Object menu.</summary>
    public const string GridNine = "";

    /// <summary>Phosphor's <c>hammer</c>, for Build Settings and Build.</summary>
    public const string Hammer = "\uE80E";

    /// <summary>Phosphor's <c>hexagon</c>, for a hexagon made in the 2D Object menu.</summary>
    public const string Hexagon = "\uE2AE";

    /// <summary>Phosphor's <c>image</c>, for a texture.</summary>
    public const string Image = "\uE2CA";

    /// <summary>Phosphor's <c>image-square</c>, for a sprite.</summary>
    public const string ImageSquare = "\uE2CC";

    /// <summary>Phosphor's <c>infinity</c>, for the heading of the entities in no scene, which no unload takes.</summary>
    public const string Infinity = "";

    /// <summary>Phosphor's <c>info</c>, for information.</summary>
    public const string Info = "\uE2CE";

    /// <summary>Phosphor's <c>intersect-three</c>, three channels overlapping: a packed texture, in the Create menu.</summary>
    public const string IntersectThree = "\uECC4";

    /// <summary>Phosphor's <c>key</c>, for the website's Access tokens page.</summary>
    public const string Key = "\uE2D6";

    /// <summary>Phosphor's <c>keyboard</c>: the Input page, and a binding of a key.</summary>
    public const string Keyboard = "\uE2D8";

    /// <summary>Phosphor's <c>layout</c>, for a UI document: a page laid out in parts.</summary>
    public const string Layout = "\uE6D6";

    /// <summary>Phosphor's <c>lightbulb</c>, for making a point light, and one in the Scene panel.</summary>
    public const string Lightbulb = "\uE2DC";

    /// <summary>Phosphor's <c>lightning</c>: an event on a clip's timeline.</summary>
    public const string Lightning = "\uE2DE";

    /// <summary>Phosphor's <c>link-break</c>, a broken chain link, for unpacking an instance of a prefab completely.</summary>
    public const string LinkBreak = "\uE2E4";

    /// <summary>Phosphor's <c>linux-logo</c>, for Linux in Build Settings' platforms.</summary>
    public const string LinuxLogo = "\uEB02";

    /// <summary>Phosphor's <c>list-numbers</c>, for giving a string plural forms in the Localization window.</summary>
    public const string ListNumbers = "\uE2F6";

    /// <summary>Phosphor's <c>lock-simple</c>, a padlock shut, for the Scene panel's orientation gizmo with the view's turning locked.</summary>
    public const string LockSimple = "\uE308";

    /// <summary>Phosphor's <c>lock-simple-open</c>, a padlock open, for the Scene panel's orientation gizmo with the view free to turn.</summary>
    public const string LockSimpleOpen = "\uE30A";

    /// <summary>Phosphor's <c>magnet</c>, for the Scene panel's handles snapping without Ctrl.</summary>
    public const string Magnet = "\uE680";

    /// <summary>Phosphor's <c>magnifying-glass</c>, for a search.</summary>
    public const string MagnifyingGlass = "\uE30C";

    /// <summary>Phosphor's <c>monitor</c>, for the screen a UI document's canvas is laid out as.</summary>
    public const string Monitor = "\uE32E";

    /// <summary>Phosphor's <c>monitor-play</c>, for a render texture: a picture a camera draws into.</summary>
    public const string MonitorPlay = "\uE58C";

    /// <summary>Phosphor's <c>mountains</c>, for a Terrain in the 3D Object menu.</summary>
    public const string Mountains = "\uE7AE";

    /// <summary>Phosphor's <c>mouse</c>: a binding of the mouse, on the Input page.</summary>
    public const string Mouse = "\uE33A";

    /// <summary>Phosphor's <c>numpad</c>, for a number field, in a UI document's UI menu.</summary>
    public const string Numpad = "\uE3C8";

    /// <summary>Phosphor's <c>pencil</c>: a file changed since the last commit, on its badge in the Project panel.</summary>
    public const string Pencil = "\uE3AE";

    /// <summary>Phosphor's <c>pencil-simple</c>, for renaming.</summary>
    public const string PencilSimple = "\uE3B4";

    /// <summary>Phosphor's <c>person-simple-run</c>, for an animator controller and the Animator panel.</summary>
    public const string PersonSimpleRun = "\uE730";

    /// <summary>Phosphor's <c>package</c>, a box shut, for Build Packs and a build's packs.</summary>
    public const string Package = "\uE390";

    /// <summary>Phosphor's <c>paint-brush</c>: the Scene panel's Paint tool, which lays a Tilemap's tiles, and a Terrain's Paint brush.</summary>
    public const string PaintBrush = "\uE6F0";

    /// <summary>Phosphor's <c>paint-bucket</c>: the Scene panel's Fill tool, which fills a Tilemap's cells joined to the one clicked.</summary>
    public const string PaintBucket = "\uE392";

    /// <summary>Phosphor's <c>palette</c>, for the Tile Palette panel.</summary>
    public const string Palette = "\uE6C8";

    /// <summary>Phosphor's <c>pause</c>.</summary>
    public const string Pause = "\uE39E";

    /// <summary>Phosphor's <c>pill</c>, for making a capsule.</summary>
    public const string Pill = "\uE700";

    /// <summary>Phosphor's <c>play</c>.</summary>
    public const string Play = "\uE3D0";

    /// <summary>Phosphor's <c>plus</c>, for the menu of what can be made.</summary>
    public const string Plus = "\uE3D4";

    /// <summary>Phosphor's <c>polygon</c>, a shape with a dot at each corner: Edit Collider, which edits a 2D collider's shape in the Scene view.</summary>
    public const string Polygon = "\uE6D0";

    /// <summary>Phosphor's <c>puzzle-piece</c>: an add-on, a group built apart from the game in Window \u25B8 Addressables, and its pack in Build Settings' Last Build.</summary>
    public const string PuzzlePiece = "\uE596";

    /// <summary>Phosphor's <c>question</c>, a question mark in a circle: the <b>?</b> on a component's header in the Inspector, which opens its page in the manual.</summary>
    public const string Question = "\uE3E8";

    /// <summary>Phosphor's <c>record</c>, for the Animation window's Record, which keys what is changed.</summary>
    public const string Record = "\uE3EE";

    /// <summary>Phosphor's <c>rectangle</c>, for a panel, in a UI document's UI menu, and the Scene panel's Rectangle tool, which fills a rectangle of a Tilemap's cells.</summary>
    public const string Rectangle = "\uE3F0";

    /// <summary>Phosphor's <c>repeat</c>, for a sound clip's preview looping.</summary>
    public const string Repeat = "\uE3F6";

    /// <summary>Phosphor's <c>robot</c>, for an AI agent at work with the editor, on the status line, and Help's Copy Agent Address.</summary>
    public const string Robot = "\uE762";

    /// <summary>Phosphor's <c>ruler</c>, for a Terrain's Set Height brush.</summary>
    public const string Ruler = "\uE6B8";

    /// <summary>Phosphor's <c>scissors</c>, for cutting.</summary>
    public const string Scissors = "\uEAE0";

    /// <summary>Phosphor's <c>scroll</c>, for the Logs panel.</summary>
    public const string Scroll = "\uEB7A";

    /// <summary>Phosphor's <c>selection</c>, a dashed square, for the Select tool of a Tilemap's.</summary>
    public const string Selection = "\uE69A";

    /// <summary>Phosphor's <c>selection-all</c>, for Select All.</summary>
    public const string SelectionAll = "\uE746";

    /// <summary>Phosphor's <c>shapes</c>, a circle, a triangle and a square, for the Scene panel's gizmos.</summary>
    public const string Shapes = "\uEC5E";

    /// <summary>Phosphor's <c>sign-in</c>, an arrow entering a door, for signing the editor in to the website.</summary>
    public const string SignIn = "\uE428";

    /// <summary>Phosphor's <c>sign-out</c>, an arrow leaving a door, for Quit.</summary>
    public const string SignOut = "\uE42A";

    /// <summary>Phosphor's <c>skip-back</c>: a clip's timeline back to its start.</summary>
    public const string SkipBack = "\uE5A4";

    /// <summary>Phosphor's <c>skip-forward</c>: a frame at a time.</summary>
    public const string SkipForward = "\uE5A6";

    /// <summary>Phosphor's <c>sliders-horizontal</c>, for Player Settings.</summary>
    public const string SlidersHorizontal = "\uE434";

    /// <summary>Phosphor's <c>sparkle</c>, a four-pointed star, for a Particle Emitter.</summary>
    public const string Sparkle = "\uE6A2";

    /// <summary>Phosphor's <c>line-segments</c>, points joined by straight pieces, for a Line.</summary>
    public const string LineSegments = "\uE6D4";

    /// <summary>Phosphor's <c>bezier-curve</c>, a curve with a handle at each end, for a Spline.</summary>
    public const string BezierCurve = "\uEB00";

    /// <summary>Phosphor's <c>shooting-star</c>, a star with its trail behind it, for a Trail.</summary>
    public const string ShootingStar = "\uECFA";

    /// <summary>Phosphor's <c>hurricane</c>, a swirl pulling inward, for a Particle Force Field.</summary>
    public const string Hurricane = "\uE88E";

    /// <summary>Phosphor's <c>speaker-high</c>, for an Audio Source in the Scene panel and making one, and the Game panel's sound.</summary>
    public const string SpeakerHigh = "\uE44A";

    /// <summary>Phosphor's <c>speaker-slash</c>, for the Game panel's sound muted.</summary>
    public const string SpeakerSlash = "\uE45A";

    /// <summary>Phosphor's <c>sphere</c>, for making a sphere.</summary>
    public const string Sphere = "\uEE66";

    /// <summary>Phosphor's <c>square</c>, for making a quad.</summary>
    public const string Square = "\uE45E";

    /// <summary>Phosphor's <c>squares-four</c>, four cells of a sheet, for the Sprite Editor.</summary>
    public const string SquaresFour = "\uE464";

    /// <summary>Phosphor's <c>stack</c>, for an animator controller's layer.</summary>
    public const string Stack = "\uE466";

    /// <summary>Phosphor's <c>star</c>, for a game's default language in Project Settings' Localization.</summary>
    public const string Star = "\uE46A";

    /// <summary>Phosphor's <c>stop</c>, for a sound clip's preview stopped.</summary>
    public const string Stop = "\uE46C";

    /// <summary>Phosphor's <c>storefront</c>, for My Assets on the website.</summary>
    public const string Storefront = "\uE470";

    /// <summary>Phosphor's <c>sun</c>, for making a directional light, and one in the Scene panel.</summary>
    public const string Sun = "\uE472";

    /// <summary>Phosphor's <c>tag</c>, for an addressable file's address and labels.</summary>
    public const string Tag = "\uE478";

    /// <summary>Phosphor's <c>text-aa</c>, for a font.</summary>
    public const string TextAa = "\uE6EE";

    /// <summary>Phosphor's <c>text-t</c>, for text, in a UI document's UI menu.</summary>
    public const string TextT = "\uE48A";

    /// <summary>Phosphor's <c>textbox</c>, for a text field, in a UI document's UI menu.</summary>
    public const string Textbox = "\uEB0A";

    /// <summary>Phosphor's <c>timer</c>, for Project Settings' Time.</summary>
    public const string Timer = "\uE492";

    /// <summary>Phosphor's <c>toggle-right</c>, for a toggle, in a UI document's UI menu.</summary>
    public const string ToggleRight = "\uE676";

    /// <summary>Phosphor's <c>translate</c>, for the Localization window, Project Settings' Localization and a string table.</summary>
    public const string Translate = "\uE4A2";

    /// <summary>Phosphor's <c>trash</c>, for deleting.</summary>
    public const string Trash = "\uE4A6";

    /// <summary>Phosphor's <c>tree-view</c>, for the Hierarchy panel.</summary>
    public const string TreeView = "\uEE48";

    /// <summary>Phosphor's <c>triangle</c>, for a triangle made in the 2D Object menu.</summary>
    public const string Triangle = "\uE4B0";

    /// <summary>Phosphor's <c>user-circle</c>, for the account the editor is signed in to the website as.</summary>
    public const string UserCircle = "\uE4C4";

    /// <summary>Phosphor's <c>users-three</c>, for Project Settings' Multiplayer page.</summary>
    public const string UsersThree = "\uE68E";

    /// <summary>Phosphor's <c>video-camera</c>, for a camera in the Scene panel and the Camera menu.</summary>
    public const string VideoCamera = "\uE4DA";

    /// <summary>Phosphor's <c>warning</c>, for a warning.</summary>
    public const string Warning = "\uE4E0";

    /// <summary>Phosphor's <c>waves</c>, for a Terrain's Smooth brush.</summary>
    public const string Waves = "\uE6DE";

    /// <summary>Phosphor's <c>windows-logo</c>, for Windows in Build Settings' platforms.</summary>
    public const string WindowsLogo = "\uE692";

    /// <summary>Phosphor's <c>wrench</c>, for the Inspector.</summary>
    public const string Wrench = "\uE5D4";

    /// <summary>Phosphor's <c>x</c>, for closing something.</summary>
    public const string X = "\uE4F6";

    /// <summary>Phosphor's <c>x-circle</c>, for an error.</summary>
    public const string XCircle = "\uE4F8";

    /// <summary>Every icon this class declares, in the order of their characters.</summary>
    /// <remarks>
    /// Found rather than listed, so a constant added above cannot be left out of the checks that it is
    /// the icon of its name and that the icon font has it.
    /// </remarks>
    public static IReadOnlyList<string> All { get; } =
    [
        .. typeof(Icons)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral)
            .Select(field => (string)field.GetRawConstantValue()!)
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>
    /// The text with its icons taken out, and the space after each: for somewhere the icon font
    /// does not reach, such as the title bar the system draws for a panel in a window of its own.
    /// </summary>
    /// <remarks>
    /// Every character of the Private Use Area goes, not only the icons declared here. Nothing
    /// there means anything of its own, so a system font that has something at one of them draws
    /// whatever that is, and one that has nothing draws a box.
    /// </remarks>
    public static string Without(string text)
    {
        if (!text.Any(IsIcon))
        {
            return text;
        }

        var kept = new StringBuilder(text.Length);

        for (int at = 0; at < text.Length; at++)
        {
            if (!IsIcon(text[at]))
            {
                kept.Append(text[at]);
            }
            else if (at + 1 < text.Length && text[at + 1] == ' ')
            {
                at++;
            }
        }

        return kept.ToString();
    }

    private static bool IsIcon(char character) =>
        char.GetUnicodeCategory(character) == UnicodeCategory.PrivateUse;
}
