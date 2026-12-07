# DemoInk

DemoInk is a free, open source Windows tool for drawing on your live screen during a demo or presentation.

![DemoInk drawing a circle, an arrow, a rectangle and typed text over a slide, then clearing it with Esc](docs/demo.gif)

## Features

- Draw over any app without pausing it: freehand pen, arrow, line, rectangle, ellipse, typed text, highlighter and eraser.
- Clean shapes: draw a rough circle, box, line or arrow with the pen and it snaps into a clean shape. Draw a V at the end of a line to turn it into an arrow. Ctrl+Z brings back what you drew. Press S while drawing to turn it on or off.
- Fading ink: press F while drawing and every mark fades a few seconds after you draw it, so the screen keeps itself clean.
- Tap a hotkey to stay in draw mode, or hold it to draw only while the key is down. Ink drawn while holding fades after you let go.
- Eight ink colors, each with a single key in draw mode and a hotkey that works from any app.
- Whiteboard and blackboard with a toolbar. The toolbar can be shrunk to a small tab with its down arrow. The board keeps what you drew until you quit DemoInk.
- Cursor highlight: ring, disc, laser or spotlight.
- Break timer as a floating card or full screen. Six built-in backgrounds, or your own solid color, gradient or image. Optional end sound.
- Esc leaves draw mode without reaching the app underneath, so a slideshow stays in presenter mode.
- Works on every monitor.
- Every hotkey can be changed in Settings. If another app already owns a hotkey, DemoInk tells you.
- One exe. No installer and no admin rights.

## Screenshots

| Whiteboard with its toolbar | Settings |
| --- | --- |
| ![Whiteboard with boxes, arrows and text](docs/whiteboard.png) | ![Settings window, Annotations tab](docs/settings.png) |

| Cursor highlight | Break timer |
| --- | --- |
| ![Yellow ring around the pointer](docs/cursor.png) | ![Break timer card counting down](docs/timer.png) |

The break timer's built-in backgrounds:

![Six break timer cards: Soft glow, Charcoal, Slate, Storm, Mist and Sand](docs/timer-backgrounds.png)

## Install

1. Download the zip from the [latest release](../../releases/latest).
2. Unzip it and put the DemoInk folder somewhere it can stay, for example Documents. Do not run it from inside the zip.
3. Double-click `DemoInk.exe`.

The exe is not code signed, so Windows SmartScreen may show "Windows protected your PC". Click More info, then Run anyway.

A short tour opens on first run. After that DemoInk sits in the system tray. Double-click the tray icon for Settings, or right-click it for Shortcuts and Quit.

DemoInk needs .NET Framework 4.x, which is part of Windows 10 and 11.

## Default hotkeys

These work from any app.

| Hotkey | Action |
| --- | --- |
| Ctrl+Alt+S | Draw (freehand pen). Tap to stay in draw mode, hold to draw only while held |
| Ctrl+Alt+A | Arrow |
| Ctrl+Alt+Q | Line |
| Ctrl+Alt+R | Rectangle |
| Ctrl+Alt+E | Ellipse |
| Ctrl+Alt+T | Type text |
| Ctrl+Alt+D | Eraser |
| Ctrl+Alt+W | Whiteboard |
| Ctrl+Alt+K | Blackboard |
| Ctrl+Alt+C | Clear all ink |
| Ctrl+Alt+H | Cursor highlight on or off |
| Ctrl+Alt+B | Break timer start or stop |
| Ctrl+Alt+1 to 8 | Pick a color: red, green, blue, yellow, orange, pink, white, black |

These work while draw mode is on.

| Key | Action |
| --- | --- |
| Drag | Draw with the current tool |
| Ctrl + drag | Rectangle (after a tap, not while holding the hotkey) |
| Shift + drag | Straight line (after a tap, not while holding the hotkey) |
| Ctrl + Shift + drag | Arrow (after a tap, not while holding the hotkey) |
| R G B Y O P 1 0 | Color: red, green, blue, yellow, orange, pink, white, black |
| T | Type text. Esc when done, Up / Down for size |
| H | Highlighter on or off |
| S | Clean shapes on or off |
| F | Fading ink on or off. Turning it on also fades what is already on screen |
| D | Eraser on or off. Drag over a mark to remove it |
| E | Erase everything |
| W / K | Whiteboard / blackboard |
| Up / Down | Thicker or thinner pen |
| Ctrl+Z | Undo the last mark. On a shape that snapped clean, brings back what you drew |
| Esc or right-click | Leave draw mode |

Outside draw mode, Esc clears leftover ink first, then closes the break timer.

## In a meeting

- Share your whole screen. In Zoom, Teams or Meet, share the entire screen, not a single window. Otherwise the audience will not see the ink.
- Ink works on every monitor. The whiteboard toolbar appears on the monitor your pointer is on.

## Privacy

- No screen capture. DemoInk draws on a transparent window on top of the screen and never reads what is underneath.
- No network. It makes no connections and has no update check or telemetry.
- No keyboard or mouse hooks. Hotkeys use the standard Windows `RegisterHotKey` call.
- No admin rights and no registry writes.

Settings and the log are stored in `%AppData%\DemoInk` (`DemoInk.ini`, `DemoInk-log.txt`). If that folder is not writable, they are stored next to the exe. The optional "Start DemoInk when I sign in to Windows" setting adds a shortcut to your Startup folder.

## Settings

Double-click the tray icon to open Settings. Every hotkey can be changed there, and the Shortcuts button shows the full list with your current keys.

- To start DemoInk with Windows, turn on Settings, General, Start DemoInk when I sign in to Windows.
- To open the folder that holds your settings, use Settings, General, Open DemoInk folder.
- To go back to the defaults, use Settings, General, Reset all settings.
- To quit, right-click the tray icon and choose Quit DemoInk.

## Build from source

The source is one file, `DemoInk.cs`. It builds with the C# compiler that ships with Windows (.NET Framework 4.x), so there is nothing to install.

```
build.cmd
```

This closes any running DemoInk, compiles `DemoInk.exe` and starts it. Compiler output goes to `build-log.txt`.

The source must stay C# 5, because that is what the built-in compiler supports: no string interpolation, no `?.`, no `nameof`, no expression-bodied members.

You only need to build from source if you want to change DemoInk. To use it, download the release zip instead.

## Making a release

This is for maintainers. Users do not need it.

1. Set `Program.Version` in `DemoInk.cs`.
2. Run `build.cmd`.
3. Run `make-release.cmd`. It builds `release\DemoInk\` and `DemoInk.zip`, containing the exe, the Stream Deck profile and the Stream Deck icons.
4. Tag the commit and attach `DemoInk.zip` to a new GitHub release.

The exe and the zip are not committed to the repository.

## Stream Deck

The release zip includes `DemoInk.streamDeckProfile` for a 15-key Stream Deck. Double-click it to import it into the Stream Deck app. It adds a DemoInk folder with buttons for the tools, colors, undo, clear, cursor highlight and break timer, using the default hotkeys.

For Stream Deck use, open DemoInk Settings, Annotations, and set activation to "Tap to turn on" so one press keeps a tool on.

If you change hotkeys, rebuild the profile from your current settings (needs Python and Pillow):

```
python tools/make-streamdeck-profile.py
```

To set up keys by hand on another model, add a System, Hotkey action per key and use the images in `StreamDeck-icons`. Undo and highlighter have no global hotkey, so use Ctrl+Z and H for those buttons. They work while draw mode is on.

## Contributing

Bug reports and pull requests are welcome. Open an issue on GitHub to report a problem or suggest a change.

## License

MIT. See [LICENSE](LICENSE).
