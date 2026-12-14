# Save Lantern

A lightweight native Windows editor for **your own offline game saves**. Inspect a save without uploading it, find a field, edit a value, then write a new copy. The original stays untouched.

![Save Lantern 0.3.0 on Windows showing a synthetic save and its detected values](docs/save-lantern-windows.png)

## Edit a save

![Drop a save or use the file picker](docs/welcome.png)

1. Download the [Windows x64 ZIP](https://github.com/kavianpcx/save-lantern/releases/download/v0.3.0/SaveLantern-v0.3.0-win-x64.zip) and extract the whole archive. Install the [.NET 10 Desktop Runtime for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) if needed. Run **SaveLantern.exe**.
2. Close the game. Drop one local save anywhere in the window or choose **Open save**. Choose **Backup** to keep an exact copy of the opening bytes.
3. Start in **Overview**. Select a likely stat and check the path underneath it. Current health and maximum health may be separate. If the editor recognizes no stats, it opens **Value scanner** instead.
4. Type a new value or preview a number command. Choose **Apply change** or press Enter in the value box. Esc cancels a preview. **Undo** and **Redo** step through applied drafts, up to 20 changes subject to a memory limit.
5. Choose **Save copy**, pick a new filename and location, and keep the extension. Reopen the copy and test it in your game before relying on it.

## Find a mystery number

![Value scanner comparing the current 43 coins to 42 in the earlier save](docs/scanner.png)

Imagine you had 42 coins, earned one and saved in another slot. Open the **newer** save first.

1. In **Value scanner**, enter `43`. Leave it blank if you only know the direction of change.
2. Choose **Compare save** and open the earlier slot with 42 coins. Select **Increased**. You can also filter by **Decreased**, **Changed** or **Unchanged**.
3. Check the current value and the previous value shown underneath. Select **Pin** to keep a candidate in **Pinned** while you explore other fields. Choose **Label** to give an unknown number your own nickname and pin it. Labels and pins last until you open a save again. They never enter your game file.
4. Edit the current save. The reference stays read-only. **Clear** removes the reference and filters.

The scanner reads local save files only. It never connects to a running game. It compares numbers at matching paths. Reordered arrays can point to different items, so use saves with the same structure. Missing paths are excluded from change filters. Numbers without a reliable label appear as **Unknown**. Exact comparisons retain large integers and decimal exponents. Comparison supports up to 4,096 characters per number and signed 32-bit exponents.

**All fields** includes text, switches and other scalar values. Enter ordinary text without quotes. **Advanced** exposes the complete JSON for structural changes. Choose **Apply JSON** to validate and refresh. The field index stops at 50,000 values, 150,000 visited nodes or a path budget of 8 million characters. Larger documents show a partial index. The full draft stays available in Advanced.

### Local number commands

Starting with 42 coins, enter a command and press Enter or **Preview**. Each preview starts from the applied value. These are offline arithmetic shortcuts with English and Persian keywords. No AI service receives your save.

| Command | Persian equivalent | Result |
|---|---|---|
| `add 15` | `اضافه ۱۵` | 57 |
| `subtract 2` | `کم ۲` | 40 |
| `multiply 3` | `ضرب ۳` | 126 |
| `set 500` | `تنظیم ۵۰۰` | 500 |

Game-specific limits generally remain unknown.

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

The editor inspects contents rather than assuming a `.sav`, `.dat`, or other extension identifies a format. Save Copy preserves the detected encoding/container and original extension (or lack of extension).

Not a compatibility clone of any web service. Arbitrary Unity/Godot/Unreal/Ren’Py serializers, encrypted or signed files, binary RPG Maker XP/VX, mod-specific containers, cloud and online saves are **not supported**. Some games also check or regenerate save fields. Test the edited copy in the specific game before relying on it. Encoded and decoded inputs have an 8 MiB limit; JSON depth is bounded and ambiguous duplicate keys are rejected.

- **Engine match** identifies the exact `/party/_gold` slot only when a standard MV/MZ archive has the expected JsonEx party, system, and inventory shape. It accepts a whole-number amount from 0 to 99,999,999 in the field editor, the stock engines' cap. An engine match is not proof of authenticity or mod compatibility. Generic currency, health, experience, and other guesses are marked **Likely**. Review them yourself; detection never changes data.
- **Backup** writes the exact bytes captured when the file opened, even if the source changes afterward or the draft has invalid JSON. It does not recompress, reformat, or write your edits. **Save Copy** separately validates and writes the edited version. Neither writes to the original path or overwrites an existing file.
- Ctrl+O opens a file, Ctrl+F focuses search, Ctrl+Enter applies an edit and Ctrl+S saves a new copy. Editing a field reformats the document while preserving untouched number literals.

## Build and test

Requires the .NET 10 SDK; build and run the GUI on Windows:

```powershell
dotnet run --project tests/SaveLantern.Tests -c Release
dotnet publish src/SaveLantern -c Release -r win-x64 --self-contained false -o out
```

Core fixtures are synthetic and independently encoded by the upstream compression libraries. See [fixture provenance](tests/fixtures/README.md). The Windows native smoke uses the built executable with `--smoke "<absolute path to tests/fixtures/journey.json>"`; see `%TEMP%\SaveLantern-smoke.log` after completion. It exercises the native form drop handler, automatic detection and number preview, a generic likely field, exact opening-byte backup after a source rewrite, an engine-matched party-gold edit/save-copy/reopen, pinning, undo, redo, value comparisons and the compact layout. It does not drive Explorer's physical mouse or launch a commercial game.

Open source under [MIT](LICENSE). The LZ-String compatibility code is also MIT; see [upstream notice](LICENSE-lz-string).
