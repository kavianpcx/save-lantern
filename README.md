# Save Lantern

A lightweight native Windows editor for **your own offline game saves**. Inspect a save without uploading it, find a field, edit a value, then write a new copy. The original stays untouched.

![Save Lantern v0.1.2 running on Windows, with the field tree, JSON editor, and Save Copy action](docs/save-lantern-windows.png)

*The published v0.1.2 on Windows, using synthetic data. The source-only features below are not shown in this screenshot.*

## Source preview

The main branch adds **Detect fields** and **Export backup**. These changes are source-only and are not in the published v0.1.2 Windows ZIP. Build this checkout to try them.

## Download and start

1. Download the Windows x64 ZIP from [Releases](https://github.com/kavianpcx/save-lantern/releases) and extract the **whole** archive.
2. Install Microsoft's **[.NET 10 Desktop Runtime for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)** if needed. The ZIP is framework-dependent, not a bundled runtime. Run `SaveLantern.exe` from the extracted folder.
3. Close the game or use a copy of the active slot. Select **Open file**, edit the selected field or the raw JSON, then click **Save copy**. Keep the original file.

In a build from main, you can drop a file on the editor, including the JSON pane. Use **Detect fields** to find known or likely values, and **Export backup** to save the untouched opening bytes before editing.

Windows 11 x64 is the primary target. The app is unsigned; Windows can show a SmartScreen warning. Use the official GitHub release or build the source yourself. No browser engine, account, internet connection, installer, or telemetry is used by the app.

## Format support

| Detected content | Read and write |
|---|---|
| Plain UTF-8 JSON | Object and array saves regardless of extension, plus scalar values with common JSON/save extensions. Some Unity, Godot, and HTML games choose this format |
| BOM-marked UTF-16 JSON | Plain JSON with a UTF-16 LE or BE BOM, preserving byte order and BOM when saved |
| GZip-compressed UTF-8 JSON | Opens GZip files whose decoded content is JSON, using the original filename extension when saving |
| RPG Maker MV | Standard desktop JSON saves encoded with LZ-String Base64, normally `.rpgsave` |
| RPG Maker MZ | Standard desktop zlib/UTF-8 byte-string saves, normally `.rmmzsave`; raw zlib JSON variant also recognized |

The editor inspects contents rather than assuming a `.sav`, `.dat`, or other extension identifies a format. Save Copy preserves the detected encoding/container and original extension (or lack of extension). For unfamiliar filenames, select **All files (detect contents)** in the open dialog.

Not a compatibility clone of any web service. Arbitrary Unity/Godot/Unreal/Ren’Py serializers, encrypted or signed files, binary RPG Maker XP/VX, mod-specific containers, cloud and online saves are **not supported**. Some games also check or regenerate save fields. Test the edited copy in the specific game before relying on it. Encoded and decoded inputs have an 8 MiB limit; JSON depth is bounded and ambiguous duplicate keys are rejected.

- **Detect fields** runs only when clicked. **Engine match** identifies the exact `/party/_gold` slot only when a standard MV/MZ archive has the expected JsonEx party, system, and inventory shape. It accepts a whole-number amount from 0 to 99,999,999 in the field editor, the stock engines' cap. An engine match is not proof of authenticity or mod compatibility. Generic currency, health, experience, and other guesses are marked **Likely**. Review them yourself; detection never changes data.
- **Export backup** writes the exact bytes captured when the file opened, even if the source changes afterward or the draft has invalid JSON. It does not recompress, reformat, or write your edits. **Save Copy** separately validates and writes the edited version. Neither writes to the original path or overwrites an existing file.
- Search keys and JSON pointers; a bounded tree keeps large lists manageable. Pick a scalar to apply a precise field edit. Containers can be edited in the raw JSON pane. Field edits reformat JSON without rounding number literals.
- **Save Copy** never overwrites an existing file. Undo raw edits with Ctrl+Z; keep the game closed until you've verified the new copy.
- Navy window chrome, custom minimize/maximize/restore/close, visible keyboard focus, and shortcuts: Ctrl+O open, Ctrl+F find, Ctrl+Enter validate, Ctrl+S save a new copy.

## Build and test

Requires the .NET 10 SDK; build and run the GUI on Windows:

```powershell
dotnet run --project tests/SaveLantern.Tests -c Release
dotnet publish src/SaveLantern -c Release -r win-x64 --self-contained false -o out
```

Core fixtures are synthetic and independently encoded by the upstream compression libraries. See [fixture provenance](tests/fixtures/README.md). The Windows native smoke uses the built executable with `--smoke "<absolute path to tests/fixtures/demo.json>"`; see `%TEMP%\SaveLantern-smoke.log` after completion. It exercises the native drop handler on the JSON pane, explicit detection, a generic likely field, exact opening-byte backup after a source rewrite, an engine-matched party-gold edit/save-copy/reopen, the compact layout, and window controls. It does not drive Explorer's physical mouse or launch a commercial game.

Open source under [MIT](LICENSE). The LZ-String compatibility code is also MIT; see [upstream notice](LICENSE-lz-string).
