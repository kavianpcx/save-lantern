# Save Lantern

A lightweight native Windows editor for **your own offline game saves**. Inspect a save without uploading it, find a field, edit a value, then write a new copy. The original stays untouched.

![Save Lantern 0.2.0 on Windows showing a synthetic save and its detected values](docs/save-lantern-windows.png)

## Edit a save

1. Download the [Windows x64 ZIP](https://github.com/kavianpcx/save-lantern/releases/download/v0.2.0/SaveLantern-v0.2.0-win-x64.zip) and extract the whole archive. Install the [.NET 10 Desktop Runtime for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) if needed. Run **SaveLantern.exe**.
2. Close the game. Drop one local save anywhere in the window or choose **Open file**. Use **Export backup** for an exact copy of the original.
3. Review the automatic **Save report**. Select a row and check its path. For example, current health and maximum health may be separate values. **Likely** means a guess based on field names and structure. The report scans up to 20,000 nodes with six guesses per category. Search **All fields** for more.
4. Type a replacement value or preview a command on a selected whole number. Check the result, then choose **Apply change**. **Undo edit** reverses the most recent field edit until another field or raw edit.
5. Choose **Save copy** and pick a new filename and location. Keep the extension. Reopen the copy and test it in your game before relying on it.

### Local number commands

Starting with 42 coins, enter a command and press Enter or **Preview**. Each preview starts from the applied value. These are offline arithmetic shortcuts with English and Persian keywords. No AI service receives your save.

| Command | Persian equivalent | Result |
|---|---|---|
| `add 15` | `اضافه ۱۵` | 57 |
| `subtract 2` | `کم ۲` | 40 |
| `multiply 3` | `ضرب ۳` | 126 |
| `set 500` | `تنظیم ۵۰۰` | 500 |

Use **Advanced JSON** for direct edits. Validate the draft and switch back to refresh the report. Game-specific limits generally remain unknown.

Windows 11 x64 is the primary target. The app is unsigned; Windows can show a SmartScreen warning. Use the official GitHub release or build the source yourself. No browser engine, account, internet connection, installer, or telemetry is used by the app.

## Format support

| Detected content | Read and write |
|---|---|
| Plain UTF-8 JSON | Object and array saves regardless of extension, plus scalar values with common JSON/save extensions. Some Unity, Godot, and HTML games choose this format |
| BOM-marked UTF-16 JSON | Plain JSON with a UTF-16 LE or BE BOM, preserving byte order and BOM when saved |
| Base64 JSON | Standard Base64 wrapping a UTF-8 JSON object or array |
| GZip-compressed UTF-8 JSON | Opens GZip files whose decoded content is JSON, using the original filename extension when saving |
| RPG Maker MV | Standard desktop JSON saves encoded with LZ-String Base64, normally `.rpgsave` |
| RPG Maker MZ | Standard desktop zlib/UTF-8 byte-string saves, normally `.rmmzsave`; raw zlib JSON variant also recognized |

The editor inspects contents rather than assuming a `.sav`, `.dat`, or other extension identifies a format. Save Copy preserves the detected encoding/container and original extension (or lack of extension). For unfamiliar filenames, select **All files (detect contents)** in the open dialog.

Not a compatibility clone of any web service. Arbitrary Unity/Godot/Unreal/Ren’Py serializers, encrypted or signed files, binary RPG Maker XP/VX, mod-specific containers, cloud and online saves are **not supported**. Some games also check or regenerate save fields. Test the edited copy in the specific game before relying on it. Encoded and decoded inputs have an 8 MiB limit; JSON depth is bounded and ambiguous duplicate keys are rejected.

- **Engine match** identifies the exact `/party/_gold` slot only when a standard MV/MZ archive has the expected JsonEx party, system, and inventory shape. It accepts a whole-number amount from 0 to 99,999,999 in the field editor, the stock engines' cap. An engine match is not proof of authenticity or mod compatibility. Generic currency, health, experience, and other guesses are marked **Likely**. Review them yourself; detection never changes data.
- **Export backup** writes the exact bytes captured when the file opened, even if the source changes afterward or the draft has invalid JSON. It does not recompress, reformat, or write your edits. **Save Copy** separately validates and writes the edited version. Neither writes to the original path or overwrites an existing file.
- Search keys and JSON pointers; a bounded tree keeps large lists manageable. Pick a scalar to apply a precise field edit. Containers can be edited in the raw JSON pane. Field edits reformat JSON without rounding number literals.
- **Save Copy** never overwrites an existing file. Undo raw edits with Ctrl+Z; keep the game closed until you've verified the new copy.
- Dark window chrome, custom minimize/maximize/restore/close, visible keyboard focus, and shortcuts: Ctrl+O open, Ctrl+F find, Ctrl+Enter validate, Ctrl+S save a new copy.

## Build and test

Requires the .NET 10 SDK; build and run the GUI on Windows:

```powershell
dotnet run --project tests/SaveLantern.Tests -c Release
dotnet publish src/SaveLantern -c Release -r win-x64 --self-contained false -o out
```

Core fixtures are synthetic and independently encoded by the upstream compression libraries. See [fixture provenance](tests/fixtures/README.md). The Windows native smoke uses the built executable with `--smoke "<absolute path to tests/fixtures/journey.json>"`; see `%TEMP%\SaveLantern-smoke.log` after completion. It exercises the native drop handler on the JSON pane, automatic detection and number preview, a generic likely field, exact opening-byte backup after a source rewrite, an engine-matched party-gold edit/save-copy/reopen, the compact layout, and window controls. It does not drive Explorer's physical mouse or launch a commercial game.

Open source under [MIT](LICENSE). The LZ-String compatibility code is also MIT; see [upstream notice](LICENSE-lz-string).
