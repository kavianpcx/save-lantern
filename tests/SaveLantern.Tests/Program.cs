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
