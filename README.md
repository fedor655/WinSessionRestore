# WinSessionRestore

**English** · [Русский](README.ru.md)

Brings your app windows and browser tabs back after Windows restarts.

<img src="docs/window-en.png" width="420" alt="The SessionRestore window: a list of apps and browser tabs with one button to open them">

Before shutdown the program remembers what was open. After the restart you open it,
press the big button, and everything comes back: apps, File Explorer folders, browser
windows with their tabs, each at its old place and size.

You don't have to bring back everything. Untick a whole section (Apps or Browser
tabs), a single window or a single tab. The button always says what is about to open.
The moment to go back to is chosen under the title.

The interface is in English, Russian and Simplified Chinese. It follows Windows, and
you can change it in Settings.

---

## Installation

Download **[SessionRestoreSetup.exe](../../releases/latest)** and run it.
Nothing else is needed:

- no administrator rights: the program is installed just for you;
- nothing extra to install, neither .NET nor Python;
- the whole setup is one file of about 330 KB.

The setup window lets you choose the language, the folder, starting with Windows,
saving windows before shutdown and a desktop shortcut. If the program is already
installed, an **Uninstall** button appears there too.

**Requirements:** Windows 10 or 11.

### Silent installation

```
SessionRestoreSetup.exe --silent
```

Options: `--dir=<path>`, `--no-autostart`, `--no-shutdown-save`, `--no-shortcut`,
`--no-start`, `--lang=ru|en|zh`, `--uninstall`, `--purge` (also delete the snapshots).

---

## How it works

The program lives next to the clock and does three things:

1. **Every 5 minutes** it records which windows are open and where they are.
2. **Before shutdown** Windows tells the program that it is about to close, and the
   program has time to write one last snapshot.
3. **When you sign in** it reads the browser tabs and combines them with the window
   list from the snapshot made before shutdown.

There is a reason for the third step. While the browser is running, its session file
is locked, so the list of tabs cannot be read on the fly. After shutdown the complete
file stays on disk, and at the next sign-in it can be read in full until the browser
starts.

### What exactly comes back

| Window | How it is brought back |
| --- | --- |
| Ordinary apps | The program is started with its original arguments |
| File Explorer windows | Each folder opens in its own window |
| Microsoft Store apps | Through `AppUserModelID`, which works for minimized ones too |
| Windows 11 Notepad | The document path is recovered from a temporary session token |
| Browser windows and tabs | By the browser's own session restore, or from the list of links |

Position, size and state (maximized, minimized, normal) are restored after the
program has started: first it opens by itself, then its window is moved into place.

Chromium-based browsers are supported: Chrome, Edge, Brave, Yandex, Vivaldi and
Opera, including several profiles in each.

### Two ways to bring tabs back

- **By the browser itself** (default). The browser starts with
  `--restore-last-session` and restores all windows, the tab order, pinned tabs and
  page history. Tabs load when you open them, so even 60 tabs cause no load. Used when
  all tabs are selected and the browser is not running yet.
- **From the list of links.** Used when only some tabs are selected or the browser is
  already open. Each saved window opens as a new window with the right addresses. Page
  history is lost, and all tabs load at once.

---

## Command line

The program also works without its window, which is handy for scripts.

```
SessionRestore.exe --snapshot --reason=before-update
SessionRestore.exe --restore --mode=windows
SessionRestore.exe --restore --dry-run
```

| Option | What it does |
| --- | --- |
| `--tray` | Run in the background (this is how autostart runs it) |
| `--snapshot` | Save a snapshot and exit |
| `--restore` | Restore the latest snapshot |
| `--mode=all\|windows\|tabs` | What to restore |
| `--snapshot=<path>` | Use a specific snapshot |
| `--dry-run` | Show the plan without opening anything |

---

## Where things are

```
%LOCALAPPDATA%\Programs\SessionRestore\   the program itself
%LOCALAPPDATA%\SessionRestore\
├── snapshots\    snapshots as JSON, the latest 60 are kept
├── logs\         one log per month
└── settings.json settings
```

A snapshot is ordinary readable JSON. You can open it and copy links out by hand.

---

## Settings

Open them with the **Settings** button in the window or from the menu of the icon next
to the clock.

| Setting | Default |
| --- | --- |
| Language | same as Windows |
| Start with Windows | on |
| Save windows before shutdown | on |
| Put windows back where they were | on |
| Let the browser restore its tabs | on |
| Save every, minutes | 5 |
| Number of saves to keep | 60 |

The exclusion lists `ExcludeProcesses` and `ExcludeTitlePatterns` are edited in
`settings.json`. Title patterns support `*` and `?`.

---

## Limitations

- **Power loss.** If the computer loses power, the latest tab changes may not make it
  into the snapshot. This does not happen on a normal restart: by then the browser's
  session file on disk is complete.
- **Programs running as administrator** are recorded, but restoring them brings up a
  UAC prompt.
- **Several windows of one program** are told apart by title. If a program keeps all
  its windows in one process with the same command line (Windows 11 Notepad with tabs,
  for example), one window comes back.
- **Private browser windows** are not written to the session file and are not restored.
- **File Explorer windows** for places without a path on disk (such as This PC) open as
  a plain File Explorer window.

---

## Building from source

All you need is Windows: the C# compiler is part of the .NET Framework that comes with
the system.

```
powershell -ExecutionPolicy Bypass -File build.ps1
```

This builds `SessionRestore.exe` and `SessionRestoreSetup.exe` into `dist\`. The
program is embedded in the setup, so the setup is the only file you need to share.

### Source files

| File | Purpose |
| --- | --- |
| `Native.cs` | Windows API calls, reading `AppUserModelID` |
| `WindowScanner.cs` | Collects the list of open windows |
| `SnssReader.cs` | Reads Chromium session files (the SNSS format) |
| `BrowserScanner.cs` | Finds browsers and their profiles |
| `SnapshotStore.cs` | Creates, reads and cleans up snapshots |
| `Restorer.cs` | Starts programs and puts windows in place |
| `TrayAgent.cs` | Background work, timer, shutdown handling |
| `MainForm.cs` | Main window |
| `CheckList.cs`, `TimePicker.cs` | The list with check boxes and the time picker |
| `Ui.cs` | Colours, fonts and buttons shared by all windows |
| `Lang.cs` | All texts in all languages |
| `SetupForm.cs`, `Installer.cs` | Setup |

SNSS is a log of commands: the browser keeps appending records about tabs and windows.
`SnssReader` replays the log and arrives at the final state, leaving out closed tabs.

### Adding a language

All texts are in `app/Lang.cs`, one line per phrase. Add the language code and name at
the top of the file, a column to every `Add(...)` line, and a plural rule in
`PluralForm`.

---

## License

MIT, see [LICENSE](LICENSE).
