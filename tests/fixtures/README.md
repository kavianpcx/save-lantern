`demo.json` is original synthetic save data containing nested objects, large integer and exponent lexemes, an English player name, and a non-ASCII emoji.

- `mv.fixture.txt` comes from original [lz-string 1.5.0](https://github.com/pieroxy/lz-string/tree/1.5.0): `compressToBase64(demo)`. The test verifies both reading and **exact** encoding against this independent vector.
- `mz-text.fixture.b64` is base64 for the UTF-8 bytes of [pako 1.0.11](https://github.com/nodeca/pako/tree/1.0.11) `deflate(demo, {to:"string",level:1})`. This is the standard MZ desktop storage shape.
- `mz-binary.fixture.b64` is base64 for the raw bytes of pako `deflate(demo, {level:1})`. It exercises the recognized raw zlib variant.

The .b64/.txt fixture names keep the test vectors easy to audit in version control. The encoded dataset is synthetic; it does not come from a commercial game.
- `gzip.fixture.b64` is produced by Node's independent `node:zlib.gzipSync(demoBytes,{level:1})` codec.
- `mz-text-level6.fixture.b64` is a Node zlib UTF-8 byte-string with a high second header byte; default pako level 1 uses a low byte instead. This guards sniffing against confusing the UTF-8 wrapper with raw zlib.

### Engine-shaped party gold vectors

Both party fixtures were generated on **synthetic objects** by the engines' own `Game_Party`, `DataManager.makeSaveContents`, and `JsonEx.stringify` routines. A new party was initialized and the gold field set to **42** before creating the save; unrelated game globals were empty stand-ins. They are not commercial or player saves, and no engine source is included.

- `mv-party.fixture.txt`: the [official MV CoreScript commit](https://github.com/rpgtkoolmv/corescript/tree/182e31449707ba7e406db0485c44c2a9d11e2dcd), encoded by upstream LZ-String. Its JsonEx includes `@` class tags and wraps the party actor array with `@a`.
- `mz-party.fixture.b64`: the original MZ **1.8.1** runtime shipped with the publisher's free [Nannnimo sample project](https://rpgmakerofficial.com/product/mz/download/dlc/dl_04.html). The publisher CDN archive delivered `rmmz_core.js`, `rmmz_managers.js`, `rmmz_objects.js`, and its own pako as bounded ZIP ranges. The engine's `StorageManager.jsonToZip` generated the UTF-8 byte-string container. MZ leaves the party actor array plain and [JsonEx](https://rpgmakerofficial.com/product/mz/rmmz_api/JsonEx.js.html) keeps the class tags.

The shipped code only parses JSON and validates this narrow structure. It never runs those engine functions or interprets class tags as executable code.
