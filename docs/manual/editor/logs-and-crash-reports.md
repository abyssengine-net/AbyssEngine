# Logs and crash reports

The editor and your built game write everything the log says to a file. When the editor closes unexpectedly or stops responding, it offers to send a report the next time it opens.

## Log files

Each run writes a new log file. The five newest are kept.

| Program | Folder |
| --- | --- |
| The editor on Windows | `%LOCALAPPDATA%\AbyssEngine\Logs` |
| The editor on macOS | `~/Library/Logs/AbyssEngine` |
| The editor on Linux | `~/.local/share/AbyssEngine/Logs`, or `$XDG_DATA_HOME/AbyssEngine/Logs` if it's set |
| A built game | `logs` in the [player's data folder](../scripting/preferences.md#where-a-players-data-is-kept) |

**Help ▸ Show Log Folder** opens the editor's folder.

A file is named after the time its run began, in UTC, such as `editor-2026-11-22-09-12-55.log`. Each line has its time in UTC, its severity, its source and its message. Warnings and errors are written right away, so a crash doesn't lose them. A log stops at 10 MB.

A panic in the engine is written with its stack. So is a C# exception that nothing catches.

A browser build writes no log file.

## A frozen frame

When a frame runs for 10 seconds, the log says the engine thread hasn't finished a frame. If the frame ends later, the log says how long it took.

The usual causes are an endless loop in a system, and blocking on a task. Code after an `await` runs on the engine thread. A task that awaits anything can't finish while the engine thread waits for it with `.Result`, `.Wait()` or `GetAwaiter().GetResult()`, so the game freezes. Blocking on a task is build error `ABYSS044`. Await the task instead:

```csharp
string text = await http.GetStringAsync(address);   // .Result here would freeze the game
```

A lambda you pass to `Task.Run` runs on another thread, and can block.

## Crash reports

When the editor's last run crashed, froze, or was ended from outside, the editor opens **Crash Report** as it starts. It shows everything the report sends:

| Part | Description |
| --- | --- |
| **Version** | The editor's version in that run. |
| **Began** | When that run began, in UTC. |
| **System** | Your operating system and its architecture. |
| **Graphics** | Your graphics adapter and API. |
| **Account** | Your account's name if you're signed in, or none. |
| **What you were doing** | A note you can type. |
| **Log** | That run's log, with your home folder written as `~`. |

**Send Report** sends it to abyssengine.net. **Don't Send** sends nothing. **Show Log File** shows the log in its folder.

If the editor closes before you answer, it opens the report again the next time it starts. When more than one run ended badly, only the latest is reported.

Reports are deleted after 90 days.

## Reporting a bug

**Help ▸ Report a Bug** opens a new issue on GitHub with your version and platform filled in. Attach the log from **Help ▸ Show Log Folder** if it helps.

## Crashes in a built game

A built game writes its log files and shows no crash report. At its next start, `SessionLog.Ended` lists the runs that never ended, each with its log file, so your game can offer a report of its own.

## In the Scripting API

- [SessionLog](../../api/abyss.core.sessionlog.md): the run's log file, and the runs before it that never ended.
- [EndedSession](../../api/abyss.core.endedsession.md): a run that never ended.

## See also

- [Player preferences](../scripting/preferences.md)
- [C# in a game](../concepts/csharp.md#code-that-is-not-a-system)
- [The Profiler](profiler.md)
