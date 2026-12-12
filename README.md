# Save Lantern

A lightweight native Windows editor for **your own offline game saves**. Inspect a save without uploading it, find a field, edit a value, then write a new copy. The original stays untouched.

![Save Lantern v0.1.2 running on Windows, with the field tree, JSON editor, and Save Copy action](docs/save-lantern-windows.png)

*Captured from v0.1.2 on Windows using synthetic data. The current version also includes a Likely fields selector.*

## Download and start

1. Download the Windows x64 ZIP from [Releases](https://github.com/kavianpcx/save-lantern/releases) and extract the **whole** archive.
2. Install Microsoft's **[.NET 10 Desktop Runtime for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)** if needed. The ZIP is framework-dependent, not a bundled runtime. Run `SaveLantern.exe` from the extracted folder.
3. Close the game or use a copy of the active slot. In Save Lantern, select **Open file** or drag one file from Explorer anywhere onto the editor, including the JSON pane. Choose from **Likely fields**, search the field tree, or edit the raw JSON. Change a field value and click **Apply field** when ready. Click **Save copy** and choose a new name ending in the original extension. Before replacing any game slot, keep a separate backup.

Windows 11 x64 is the primary target. The app is unsigned; Windows can show a SmartScreen warning. Use the official GitHub release or build the source yourself. No browser engine, account, internet connection, installer, or telemetry is used by the app.

## Format support

| Detected content | Read and write |
|---|---|
| Plain UTF-8 JSON | Object and array saves regardless of extension, plus scalar values with common JSON/save extensions. Some Unity, Godot, and HTML games choose this format |
| GZip-compressed UTF-8 JSON | Opens GZip files whose decoded content is JSON, using the original filename extension when saving |
| RPG Maker MV | Standard desktop JSON saves encoded with LZ-String Base64, normally `.rpgsave` |
| RPG Maker MZ | Standard desktop zlib/UTF-8 byte-string saves, normally `.rmmzsave`; raw zlib JSON variant also recognized |

The editor inspects contents rather than assuming a `.sav`, `.dat`, or other extension identifies a format. Save Copy preserves the detected encoding/container and original extension (or lack of extension). For unfamiliar filenames, select **All files (detect contents)** in the open dialog.

Not a compatibility clone of any web service. Arbitrary Unity/Godot/Unreal/Ren’Py serializers, encrypted or signed files, binary RPG Maker XP/VX, mod-specific containers, cloud and online saves are **not supported**. Some games also check or regenerate save fields. Test the edited copy in the specific game before relying on it. Encoded and decoded inputs have an 8 MiB limit; JSON depth is bounded and ambiguous duplicate keys are rejected.

- **Likely fields** uses local key names and numeric values to suggest currency, health, mana, experience, levels, stamina, stats, and inventory counts where recognized. These are guesses, not game-specific rules; nothing is changed automatically.
- Search keys and JSON pointers; a bounded tree keeps large lists manageable. Pick a scalar to apply a precise field edit. Containers can be edited in the raw JSON pane. Field edits reformat JSON without rounding number literals.
- **Save Copy** never overwrites an existing file. Undo raw edits with Ctrl+Z; keep the game closed until you've verified the new copy.
- Navy window chrome, custom minimize/maximize/restore/close, visible keyboard focus, and shortcuts: Ctrl+O open, Ctrl+F find, Ctrl+Enter validate, Ctrl+S save a new copy.

## Build and test

Requires the .NET 10 SDK; build and run the GUI on Windows:

```powershell
dotnet run --project tests/SaveLantern.Tests -c Release
dotnet publish src/SaveLantern -c Release -r win-x64 --self-contained false -o out
```

Core fixtures are synthetic and independently encoded by the upstream compression libraries. See [fixture provenance](tests/fixtures/README.md). The Windows native smoke uses the built executable with `--smoke "<absolute path to tests/fixtures/demo.json>"`; see `%TEMP%\SaveLantern-smoke.log` after completion. It exercises the native drop handler on the JSON pane, a likely field selection, a validated edit/save-copy/reopen, the compact layout, and window controls. It does not drive Explorer's physical mouse or launch a commercial game.

Open source under [MIT](LICENSE). The LZ-String compatibility code is also MIT; see [upstream notice](LICENSE-lz-string).
