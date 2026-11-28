using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Abyss.Core;

namespace Abyss.Editor.App;

/// <summary>
/// The editor's menus in a Mac's menu bar, as AppKit's own <c>NSMenu</c>s, made through the Objective-C runtime's
/// functions from <see cref="NativeItem"/>s once: each item asks whether it can be chosen, what it says and whether it
/// is ticked as its menu opens (<c>validateMenuItem:</c>), a menu made as it opens is made again then
/// (<c>menuNeedsUpdate:</c>), and an item chosen hands what it does to the editor, to run in its next frame. A key
/// pressed for an item the editor answers itself is refused here, so that it goes on to the editor's window as it did
/// before the menus were AppKit's. All of it on the main thread, which AppKit and the editor's frames share.
/// </summary>
[SupportedOSPlatform("macos")]
internal static unsafe partial class MacMenuBar
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    /// <summary>The Objective-C class of the object every item is sent to, made here once.</summary>
    private const string TargetClass = "AbyssMenuTarget";

    /// <summary><c>NSEventTypeKeyDown</c>.</summary>
    private const nint KeyDown = 10;

    /// <summary>Each item the editor made, by its tag.</summary>
    private static readonly Dictionary<nint, NativeItem> Tagged = [];

    /// <summary>Each menu made as it opens, with what it is made from, its items' tags and the items it made.</summary>
    private static readonly Dictionary<nint, (NativeItem From, List<nint> Tags, List<nint> Items)> Remade = [];

    private static Action<Action>? s_choose;
    private static nint s_target;
    private static nint s_nextTag = 1;

    /// <summary>
    /// What the menu bar calls the editor, said before the engine's window is made. A lone program has no bundle to
    /// say it, so the menu bar takes the main bundle's <c>CFBundleName</c>, which AppKit makes up from the program's
    /// file name, AbyssEditor, and reads as it starts: the name is written into that bundle's information, as the
    /// JDK's <c>-Xdock:name</c> does, and is the process's name as well.
    /// </summary>
    public static void Name(string name)
    {
        Frameworks();
        Send(Send(Class("NSProcessInfo"), Selector("processInfo")), Selector("setProcessName:"), Text(name));

        nint info = Send(Send(Class("NSBundle"), Selector("mainBundle")), Selector("infoDictionary"));
        if (info != 0 && (byte)Send(info, Selector("respondsToSelector:"), Selector("setObject:forKey:")) != 0)
        {
            Send(info, Selector("setObject:forKey:"), Text(name), Text("CFBundleName"));
        }
    }

    /// <summary>
    /// Whether this is the main thread, the only one AppKit lets change the menu bar: the editor's frames are run on
    /// it, and a test's are not.
    /// </summary>
    public static bool OnMainThread
    {
        get
        {
            Frameworks();
            return (byte)Send(Class("NSThread"), Selector("isMainThread")) != 0;
        }
    }

    /// <summary>
    /// Puts <paramref name="bar"/> in the menu bar, its first menu the application's own, and the Dock's icon from
    /// <paramref name="icon"/>; each item chosen is handed to <paramref name="choose"/>.
    /// </summary>
    public static void Install(IReadOnlyList<NativeItem> bar, Action<Action> choose, string? icon)
    {
        ArgumentNullException.ThrowIfNull(bar);
        Frameworks();
        // No window tabs, nor the Window menu's items for them that AppKit adds to every application allowing them.
        Send(Class("NSWindow"), Selector("setAllowsAutomaticWindowTabbing:"), 0);
        s_choose = choose;
        s_target = Send(Send(Target(), Selector("alloc")), Selector("init"));

        nint application = Application;
        nint main = NewMenu(string.Empty);
        foreach (NativeItem top in bar)
        {
            nint holder = NewItem(top.Title, 0, string.Empty);
            nint menu = Menu(top);
            Send(holder, Selector("setSubmenu:"), menu);
            Send(main, Selector("addItem:"), holder);
            if (top.IsWindows)
            {
                Send(application, Selector("setWindowsMenu:"), menu);
            }

            if (top.IsHelp)
            {
                Send(application, Selector("setHelpMenu:"), menu);
            }

            Release(menu);
            Release(holder);
        }

        Send(application, Selector("setMainMenu:"), main);
        Release(main);

        if (icon is not null && MacIcon.Image(icon) is var image and not 0)
        {
            Send(application, Selector("setApplicationIconImage:"), image);
            Release(image);
        }
    }

    private static nint Application => Send(Class("NSApplication"), Selector("sharedApplication"));

    // AppKit and Foundation, loaded by the engine's window by the time the menus are made, and before it by nothing
    // the editor runs; a class of a framework not loaded is nil, which every message to does nothing.
    private static void Frameworks()
    {
        NativeLibrary.TryLoad("/System/Library/Frameworks/Foundation.framework/Foundation", out _);
        NativeLibrary.TryLoad("/System/Library/Frameworks/AppKit.framework/AppKit", out _);
    }

    // A menu of an item's items, or of those made as it opens, made now and again each time.
    private static nint Menu(NativeItem from)
    {
        nint menu = NewMenu(from.Title);
        if (from.Made is { } made)
        {
            var tags = new List<nint>();
            var kept = new List<nint>();
            Remade[menu] = (from, tags, kept);
            Send(menu, Selector("setDelegate:"), s_target);
            Fill(menu, made(), tags, kept);
        }
        else
        {
            Fill(menu, from.Items ?? [], null, null);
        }

        return menu;
    }

    // Each item put in the menu after the last, or, where its items are kept, at the top after those put before, and
    // kept: a menu made again takes away only what it made, before what AppKit adds after - the Window menu's windows.
    private static void Fill(nint menu, IReadOnlyList<NativeItem> items, List<nint>? tags, List<nint>? kept)
    {
        foreach (NativeItem item in items)
        {
            nint added;
            if (item.IsSeparator)
            {
                added = Send(Class("NSMenuItem"), Selector("separatorItem"));
            }
            else if (item.IsServices)
            {
                added = NewItem(item.Title, 0, string.Empty);
                nint services = NewMenu(item.Title);
                Send(added, Selector("setSubmenu:"), services);
                Send(Application, Selector("setServicesMenu:"), services);
                Release(services);
            }
            else if (item.Items is not null || item.Made is not null)
            {
                added = NewItem(item.Title, 0, string.Empty);
                nint submenu = Menu(item);
                Send(added, Selector("setSubmenu:"), submenu);
                Release(submenu);
            }
            else
            {
                NativeShortcut shortcut = NativeShortcut.Parse(item.Shortcut);
                added = NewItem(item.Title, Selector(item.Selector ?? "choose:"), shortcut.Key);
                if (shortcut.Key.Length > 0)
                {
                    Send(added, Selector("setKeyEquivalentModifierMask:"), (nint)shortcut.Modifiers);
                }

                // AppKit's own actions go to the window in front, or on to the application, as the responder chain has
                // them; the editor's to its target, which knows them by their tags.
                if (item.Selector is null)
                {
                    nint tag = s_nextTag++;
                    Tagged[tag] = item;
                    tags?.Add(tag);
                    Send(added, Selector("setTarget:"), s_target);
                    Send(added, Selector("setTag:"), tag);
                }
            }

            if (item.Symbol is { } symbol && SymbolsShown)
            {
                Send(added, Selector("setImage:"), Symbol(symbol));
            }

            if (kept is null)
            {
                Send(menu, Selector("addItem:"), added);
            }
            else
            {
                Send(menu, Selector("insertItem:atIndex:"), added, (nint)kept.Count);
                kept.Add(added);
            }

            if (!item.IsSeparator)
            {
                Release(added);
            }
        }
    }

    /// <summary>
    /// The SF Symbol of that name, an image AppKit sizes and tints as its menu's text; nil where the system has no
    /// symbol of that name, which an item then shows nothing for.
    /// </summary>
    internal static nint Symbol(string name)
    {
        Frameworks();
        return Send(Class("NSImage"), Selector("imageWithSystemSymbolName:accessibilityDescription:"), Text(name), 0);
    }

    // The system's own menus show a symbol beside an item from macOS 26, and none before it, where the editor's would
    // be the only ones in the menu bar; from macOS 27 AppKit shows or hides an item's symbol as it does the system's.
    private static bool SymbolsShown => OperatingSystem.IsMacOSVersionAtLeast(26);

    // What was made with alloc and init let go of, once what holds it has it: a menu its item, an item its menu.
    private static void Release(nint made) => Send(made, Selector("release"));

    // The class of the editor's target, made once: an NSObject answering choose:, validateMenuItem: and, as a menu's
    // delegate, menuNeedsUpdate:.
    private static nint Target()
    {
        if (Class(TargetClass) is var made and not 0)
        {
            return made;
        }

        nint target = AllocateClassPair(Class("NSObject"), TargetClass, 0);
        string yes = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "B" : "c";
        AddMethod(target, Selector("choose:"), (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, void>)&Choose, "v@:@");
        AddMethod(target, Selector("validateMenuItem:"), (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, byte>)&Validate, yes + "@:@");
        AddMethod(target, Selector("menuNeedsUpdate:"), (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, void>)&NeedsUpdate, "v@:@");
        RegisterClassPair(target);
        return target;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Choose(nint self, nint command, nint sender)
    {
        try
        {
            if (Tagged.TryGetValue(Send(sender, Selector("tag")), out NativeItem? item) && item.Act is { } act)
            {
                s_choose?.Invoke(act);
            }
        }
        catch (Exception failed)
        {
            Log.Write(LogSeverity.Error, "editor", $"a menu item could not be chosen: {failed.Message}");
        }
    }

    // Whether an item can be chosen, with what it says and whether it is ticked brought up to date; never for a key
    // the editor answers itself, which then goes on to its window.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte Validate(nint self, nint command, nint menuItem)
    {
        try
        {
            if (!Tagged.TryGetValue(Send(menuItem, Selector("tag")), out NativeItem? item))
            {
                return 1;
            }

            if (item.Answered && Send(Send(Application, Selector("currentEvent")), Selector("type")) == KeyDown)
            {
                return 0;
            }

            if (item.Titled is { } titled)
            {
                Send(menuItem, Selector("setTitle:"), Text(titled()));
            }

            if (item.Ticked is { } ticked)
            {
                Send(menuItem, Selector("setState:"), ticked() ? 1 : 0);
            }

            return item.Enabled is not { } enabled || enabled() ? (byte)1 : (byte)0;
        }
        catch (Exception failed)
        {
            Log.Write(LogSeverity.Error, "editor", $"a menu item could not be read: {failed.Message}");
            return 0;
        }
    }

    // A menu made as it opens, made again from what it is made from, its items' tags given up: only the items it made
    // taken away, as AppKit adds the windows to the Window menu after them and would not add them again until one
    // changed.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void NeedsUpdate(nint self, nint command, nint menu)
    {
        try
        {
            if (Remade.TryGetValue(menu, out (NativeItem From, List<nint> Tags, List<nint> Items) made) && made.From.Made is { } items)
            {
                foreach (nint tag in made.Tags)
                {
                    Tagged.Remove(tag);
                }

                made.Tags.Clear();
                foreach (nint item in made.Items)
                {
                    Send(menu, Selector("removeItem:"), item);
                }

                made.Items.Clear();
                Fill(menu, items(), made.Tags, made.Items);
            }
        }
        catch (Exception failed)
        {
            Log.Write(LogSeverity.Error, "editor", $"a menu could not be made: {failed.Message}");
        }
    }

    private static nint NewMenu(string title) =>
        Send(Send(Class("NSMenu"), Selector("alloc")), Selector("initWithTitle:"), Text(title));

    private static nint NewItem(string title, nint action, string key) =>
        Send(Send(Class("NSMenuItem"), Selector("alloc")), Selector("initWithTitle:action:keyEquivalent:"), Text(title), action, Text(key));

    // An NSString the event being handled, or the frame, releases.
    private static nint Text(string text) => SendText(Class("NSString"), Selector("stringWithUTF8String:"), text);

    [LibraryImport(ObjC, EntryPoint = "objc_getClass", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Class(string name);

    [LibraryImport(ObjC, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Selector(string name);

    [LibraryImport(ObjC, EntryPoint = "objc_allocateClassPair", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint AllocateClassPair(nint superclass, string name, nint extraBytes);

    [LibraryImport(ObjC, EntryPoint = "objc_registerClassPair")]
    private static partial void RegisterClassPair(nint target);

    [LibraryImport(ObjC, EntryPoint = "class_addMethod", StringMarshalling = StringMarshalling.Utf8)]
    private static partial byte AddMethod(nint target, nint selector, nint implementation, string types);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector, nint argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector, nint first, nint second);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector, nint first, nint second, nint third);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint SendText(nint receiver, nint selector, string argument);
}
