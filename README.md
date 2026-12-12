# Save Lantern

A lightweight native Windows editor for **your own offline game saves**. Inspect a save without uploading it, find a field, edit a value, then write a new copy. The original stays untouched.

## Download and start

1. Download the Windows x64 ZIP from [Releases](https://github.com/kavianpcx/save-lantern/releases) and extract the **whole** archive. If nothing is listed yet, a tested build has not been published.
2. Install Microsoft's **[.NET 10 Desktop Runtime for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)** if needed. The ZIP is framework-dependent, not a bundled runtime. Run `SaveLantern.exe` from the extracted folder.
3. Close the game or use a copy of the active slot. In Save Lantern, select **Open file** or drop a save onto the window. Pick a field, edit its JSON value and click **Apply field**, or edit the raw JSON pane directly. Click **Save copy** and choose a new name ending in the original extension. Before replacing any game slot, keep a separate backup.

Windows 11 x64 is the primary target. The app is unsigned; Windows can show a SmartScreen warning. Use the official GitHub release or build the source yourself. No browser engine, account, internet connection, installer, or telemetry is used by the app.

## Format support

| Input | Read and write |
|---|---|
| `.json` | Strict UTF-8 JSON, including JSON saves some Unity, Godot, and HTML games choose to store |
| `.sav` / `.save` | Only if the actual content is strict UTF-8 JSON. An extension alone does not identify a game format |
| `.rpgsave` | Standard RPG Maker MV desktop JSON saves encoded with LZ-String Base64 |
| `.rmmzsave` | Standard RPG Maker MZ desktop zlib/UTF-8 byte-string saves; recognized binary zlib variant |

Not a compatibility clone of any web service. Arbitrary Unity/Godot/Unreal/Ren’Py serializers, encrypted or signed files, binary RPG Maker XP/VX, mod-specific containers, cloud and online saves are **not supported**. Some games also check or regenerate save fields. Test the edited copy in the specific game before relying on it. Encoded and decoded inputs have an 8 MiB limit; JSON depth is bounded and ambiguous duplicate keys are rejected.

- Search keys and JSON pointers; a bounded tree keeps large lists manageable. Pick a scalar to apply a precise field edit. Containers can be edited in the raw JSON pane. Field edits reformat JSON without rounding number literals.
- **Save Copy** never overwrites an existing file. Undo raw edits with Ctrl+Z; keep the game closed until you've verified the new copy.
- Navy window chrome, custom minimize/maximize/restore/close, keyboard shortcuts: Ctrl+O open, Ctrl+F find, Ctrl+Enter validate, Ctrl+S save a new copy.

## Build and test

Requires the .NET 10 SDK; build and run the GUI on Windows:

```powershell
dotnet run --project tests/SaveLantern.Tests -c Release
dotnet publish src/SaveLantern -c Release -r win-x64 --self-contained false -o out
```

Core fixtures are synthetic and independently encoded by the upstream compression libraries. See [fixture provenance](tests/fixtures/README.md). The Windows native smoke uses the built executable with `--smoke "<absolute path to tests/fixtures/demo.json>"`; see `%TEMP%\SaveLantern-smoke.log` after completion. This does not launch a particular commercially released game.

## فارسی

**Save Lantern** برای تغییر فایل سیو آفلاین خودته. فایل رو باز کن، فیلد رو انتخاب کن و مقدار جدید بذار، بعد **Save copy** رو بزن تا فایل اصلی دست‌نخورده بمونه. JSON، سیو استاندارد RPG Maker MV/MZ و فایل‌هایی که واقعاً محتوای JSON دارن باز می‌شن؛ فرمت رمزگذاری‌شده یا سیو بازی آنلاین پشتیبانی نمی‌شه. برنامه سبک و بومی ویندوزه و پنجره و دکمه‌های بستن، کوچک‌کردن و تمام‌صفحه‌اش طراحی اختصاصی دارن. قبل از جایگزین‌کردن هر سیوی، از فایل اصلی بک‌آپ بگیر.

Open source under [MIT](LICENSE). The LZ-String compatibility code is also MIT; see [upstream notice](LICENSE-lz-string).
