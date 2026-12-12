`demo.json` is original synthetic save data containing nested objects, large integer and exponent lexemes, an English player name, and a non-ASCII emoji.

- `mv.fixture.txt` comes from original [lz-string 1.5.0](https://github.com/pieroxy/lz-string/tree/1.5.0): `compressToBase64(demo)`. The test verifies both reading and **exact** encoding against this independent vector.
- `mz-text.fixture.b64` is base64 for the UTF-8 bytes of [pako 1.0.11](https://github.com/nodeca/pako/tree/1.0.11) `deflate(demo, {to:"string",level:1})`. This is the standard MZ desktop storage shape.
- `mz-binary.fixture.b64` is base64 for the raw bytes of pako `deflate(demo, {level:1})`. It exercises the recognized raw zlib variant.

The .b64/.txt fixture names keep the test vectors easy to audit in version control. The encoded dataset is synthetic; it does not come from a commercial game.
