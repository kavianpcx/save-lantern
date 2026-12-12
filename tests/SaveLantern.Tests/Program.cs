using System.IO.Compression;
using System.Text;
using System.Text.Json;
using SaveLantern.Core;

string demo = Fixture("demo.json");
var tests = new (string, Action)[]
{
    ("strict JSON, unicode, BOM, nested numbers", () =>
    {
        var bom = new byte[] {0xef, 0xbb, 0xbf};
        byte[] source = [..bom, ..Encoding.UTF8.GetBytes(demo)];
        var json = SaveDocument.Decode(source, ".save");
        Eq(SaveFormat.Json,json.Format);
        Eq(demo,json.Json);
        Check(json.Encode(json.Json).AsSpan().SequenceEqual(source), "Unchanged UTF-8 BOM fixture differs");
    }),
    ("existing RPG Maker MV fixture from original LZ-String", () =>
    {
        var packed = Fixture("mv.fixture.txt");
        var doc = SaveDocument.Decode(Encoding.UTF8.GetBytes(packed), ".rpgsave");
        Eq(demo,doc.Json);
        Eq(SaveFormat.RpgMakerMv,doc.Format);
        Eq(packed, Encoding.UTF8.GetString(doc.Encode(demo)));
        var edited = JsonEdit.ReplaceScalar(doc.Json, ["party","_gold"], "12345");
        var after = SaveDocument.Decode(doc.Encode(edited), ".rpgsave");
        VerifyGold(12345,after.Json);
    }),
    ("existing RPG Maker MZ fixture from pako 1.0.11 binary string", () =>
    {
        var packed = Bytes("mz-text.fixture.b64");
        var doc = SaveDocument.Decode(packed, ".rmmzsave");
        Eq(demo,doc.Json);
        Eq(SaveFormat.RpgMakerMzText,doc.Format);
        var edited = JsonEdit.ReplaceScalar(doc.Json, ["party","_gold"], "222");
        var originalContainer = Encoding.UTF8.GetString(doc.Encode(edited)).Select(c => checked((byte)c)).ToArray();
        using var decoded = new ZLibStream(new MemoryStream(originalContainer), CompressionMode.Decompress);
        using var reader = new StreamReader(decoded, Encoding.UTF8);
        VerifyGold(222,reader.ReadToEnd());
    }),
    ("RPG Maker MZ binary zlib variant preserved", () =>
    {
        var packed = Bytes("mz-binary.fixture.b64");
        var doc = SaveDocument.Decode(packed, ".rmmzsave");
        Eq(demo,doc.Json);
        Eq(SaveFormat.RpgMakerMzBinary,doc.Format);
        var after = SaveDocument.Decode(doc.Encode(doc.Json), ".rmmzsave");
        Eq(SaveFormat.RpgMakerMzBinary,after.Format);
        Eq(demo,after.Json);
    }),
    ("content detection handles aliases without guessing unsupported binary", () =>
    {
        foreach (var extension in new[] { ".dat", ".save", ".Sav", "", ".rpgsave" })
        {
            var json = SaveDocument.Decode(Encoding.UTF8.GetBytes(demo), extension);
            Eq(SaveFormat.Json, json.Format);
            Eq(extension, json.Extension);
        }
        Eq(SaveFormat.RpgMakerMv,
            SaveDocument.Decode(Encoding.UTF8.GetBytes(Fixture("mv.fixture.txt")), ".data").Format);
        Eq(SaveFormat.RpgMakerMzText,
            SaveDocument.Decode(Bytes("mz-text-level6.fixture.b64"), ".save").Format);
        Eq(SaveFormat.RpgMakerMzBinary, SaveDocument.Decode(Bytes("mz-binary.fixture.b64"), ".bin").Format);
        ExpectFailure(() => SaveDocument.Decode(Encoding.UTF8.GetBytes("Just a plain string."), ".sav"));
        ExpectFailure(() => SaveDocument.Decode([0x50, 0x4b, 3, 4, 0, 0, 0, 0], ".sav"));
    }),
    ("independent GZip JSON fixture, safe output, corrupt stream rejection", () =>
    {
        var packed = Bytes("gzip.fixture.b64");
        var doc = SaveDocument.Decode(packed, ".alternate");
        Eq(SaveFormat.GzipJson, doc.Format);
        Eq(demo, doc.Json);
        var edited = JsonEdit.ReplaceScalar(doc.Json, ["party","_gold"], "321");
        var encoded = doc.Encode(edited);
        Check(encoded[0] == 0x1f && encoded[1] == 0x8b, "edited save lost its GZip container");
        using var gz = new GZipStream(new MemoryStream(encoded), CompressionMode.Decompress);
        using var reader = new StreamReader(gz, new UTF8Encoding(false, true));
        VerifyGold(321, reader.ReadToEnd());
        ExpectFailure(() => SaveDocument.Decode(packed[..^3], ".gz"));
        packed[^8] ^= 0x55;
        ExpectFailure(() => SaveDocument.Decode(packed, ".gz"));
        using var oversized = new MemoryStream();
        using (var z = new GZipStream(oversized, CompressionLevel.Fastest, true))
        {
            var block = new byte[65536];
            for (int i = 0; i <= SaveDocument.Limit / block.Length; ++i) z.Write(block);
        }
        ExpectFailure(() => SaveDocument.Decode(oversized.ToArray(), ".gz"));
    }),
    ("likely field hints only suggest numeric known keys and exact nested paths", () =>
    {
        using var parsed = JsonDocument.Parse("""
            {"party":{"_gold":42,"_items":{"3":2,"note":"fiction"}},
             "actors":[{"_hp":17,"_mp":1,"_level":2,"_exp":{"2":337}}],
             "memory":{"healthCheck":123,"experience":"novice","creditCard":8},
             "wallet":{"coins":55},"other":{"playerlevel":8,"inventoryCount":19}}
            """);
        var found = FieldSuggestions.Scan(parsed.RootElement);
        Eq("Currency:/party/_gold,Currency:/wallet/coins,Health:/actors/0/_hp,Mana:/actors/0/_mp,Experience:/actors/0/_exp/2,Level:/actors/0/_level,Level:/other/playerlevel,Inventory:/party/_items/3",
            string.Join(',', found.Select(h => h.Category + ":/" + string.Join('/', h.Address))));
        using var large = JsonDocument.Parse("[" + string.Join(',', Enumerable.Repeat("{\"health\":1}", 30000)) + "]");
        Eq(6, FieldSuggestions.Scan(large.RootElement).Count);
    }),
    ("nested edit holds exact adjacent numbers including exponent", () =>
    {
        var text = JsonEdit.ReplaceScalar(demo,["switches","_data","0"],"false");
        using var json = JsonDocument.Parse(text);
        var game = json.RootElement.GetProperty("game");
        Eq("900719925474099312345",game.GetProperty("counter").GetRawText());
        Eq("1.250e-200",game.GetProperty("exponent").GetRawText());
        Check(!json.RootElement.GetProperty("switches").GetProperty("_data")[0].GetBoolean(),"Null in array was not replaced.");
        ExpectFailure(() => JsonEdit.ReplaceScalar(demo,["missing"],"2"));
        ExpectFailure(() => JsonEdit.ReplaceScalar(demo,["switches"],"2"));
        ExpectFailure(() => JsonEdit.ReplaceScalar(demo,["party","_gold"],"[1]"));
    }),
    ("rejects ambiguous JSON, invalid encodings, unsupported formats, oversized and truncated compressed input", () =>
    {
        ExpectFailure(() => SaveDocument.Validate("{\"x\":1,\"x\":2}"));
        ExpectFailure(() => SaveDocument.Validate("{\"x\":1,\"\\u0078\":2}"));
        ExpectFailure(() => SaveDocument.Decode([255, 254, 0, 0],".json"));
        ExpectFailure(() => SaveDocument.Decode([1, 2, 3],".dat"));
        ExpectFailure(() => SaveDocument.Decode(new byte[SaveDocument.Limit+1],".json"));
        ExpectFailure(() => SaveDocument.Decode(Bytes("mz-text.fixture.b64")[..^4],".rmmzsave"));
        ExpectFailure(() => SaveDocument.Decode(Encoding.UTF8.GetBytes("aaaaa==="),".rpgsave"));
        using var coded = new MemoryStream();
        using (var z = new ZLibStream(coded,CompressionLevel.Fastest,true))
        {
            var slab = new byte[65536];
            for (int i=0;i<SaveDocument.Limit/slab.Length+1;i++) z.Write(slab);
        }
        ExpectFailure(() => SaveDocument.Decode(coded.ToArray(),".rmmzsave"));
    }),
    ("save copy refuses existing file, invalid extension, corrupt JSON and preserves source", () =>
    {
        var dir = Path.Combine(Path.GetTempPath(), "savelantern-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var source = Path.Combine(dir,"a.json");
            var copy = Path.Combine(dir,"b.json");
            var malformed = Path.Combine(dir,"malformed.json");
            File.WriteAllText(source,demo);
            var doc = SaveDocument.Load(source);
            ExpectFailure(() => doc.WriteCopy(source,"42"));
            ExpectFailure(() => doc.WriteCopy(Path.ChangeExtension(copy,".sav"),"42"));
            ExpectFailure(() => doc.WriteCopy(malformed,"{"));
            Check(!File.Exists(copy) && !File.Exists(malformed), "Invalid save produced output");
            doc.WriteCopy(copy,JsonEdit.ReplaceScalar(demo,["party","_gold"],"99"));
            VerifyGold(99,SaveDocument.Load(copy).Json);
            Eq(demo,File.ReadAllText(source));
            Check(Directory.GetFiles(dir).Length==2,"Unexpected temporary output");
        }
        finally {Directory.Delete(dir,true);}
    }),
};
foreach (var (name, test) in tests)
{
    test();
    Console.WriteLine("PASS: " + name);
}
Console.WriteLine($"{tests.Length} core tests passed.");

static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"fixtures",name));
static byte[] Bytes(string name) => Convert.FromBase64String(Fixture(name));
static void Check(bool success, string message) { if (!success) throw new Exception(message); }
static void Eq<T>(T expected,T actual) where T : notnull =>
    Check(EqualityComparer<T>.Default.Equals(expected,actual), $"Expected {expected}; received {actual}");
static void VerifyGold(int expected, string json)
{
    using var doc = JsonDocument.Parse(json);
    Eq(expected, doc.RootElement.GetProperty("party").GetProperty("_gold").GetInt32());
}
static void ExpectFailure(Action action)
{
    try { action(); } catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is JsonException || ex is DecoderFallbackException) { return; }
    throw new Exception("Invalid input unexpectedly succeeded");
}
