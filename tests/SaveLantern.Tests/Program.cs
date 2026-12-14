using System.IO.Compression;
using System.Text;
using System.Text.Json;
using SaveLantern.Core;

string demo = Fixture("demo.json");
var tests = new (string, Action)[]
{
    ("scanner resolves identical values with a reference, excludes missing fields", () =>
    {
        var before = new SaveIndex("""{"a":41,"b":42,"c":45,"s":"42"}""", SaveFormat.Json);
        var now = new SaveIndex("""{"a":42,"b":42,"c":42,"d":42,"s":"42"}""", SaveFormat.Json);
        Eq(4, now.Scan("42","Any",null).Count());
        Eq("/a", now.Scan("42","Increased",before).Single().Pointer);
        Eq("/b", now.Scan("42","Unchanged",before).Single().Pointer);
        Eq("/c", now.Scan("42","Decreased",before).Single().Pointer);
        Eq(2, now.Scan("","Changed",before).Count());
        ExpectFailure(()=>now.Scan("42","Changed",null).ToArray());
        ExpectFailure(()=>now.Scan("42 coins","Any",null).ToArray());
    }),
    ("scanner compares exact decimals, signed zero, exponents and giant integers", () =>
    {
        var now = new SaveIndex("[0,-0,1.00,10e-1,-1.001,9007199254740993,1e-500]",SaveFormat.Json);
        var old = new SaveIndex("[0,0,1,1,-1,9007199254740992,0]",SaveFormat.Json);
        Eq(2,now.Scan("1","Any",null).Count());
        Eq(2,now.Scan("0","Any",null).Count());
        Eq("/4",now.Scan("","Decreased",old).Single().Pointer);
        Eq("/5",now.Scan("9007199254740993","Increased",old).Single().Pointer);
        Eq(2,now.Scan("","Increased",old).Count());
    }),
    ("report labels known keys without inventing meanings and escapes pointers", () =>
    {
        var now = new SaveIndex("""{"health":{"max":100,"current":23},"a/b":{"~x":41},"items":{"4":3},"unknown":9}""",SaveFormat.Json);
        Eq("Max health",now.Fields["/health/max"].Title);
        Eq("Health",now.Fields["/health/current"].Title);
        Eq("Unknown number",now.Fields["/a~1b/~0x"].Title);
        Eq("Inventory",now.Fields["/items/4"].Category!);
        Check(now.Fields["/unknown"].Category==null,"Guessed unknown stat");
    }),
    ("simple editor preserves types and prevents invalid engine gold", () =>
    {
        var data = """{"name":"Sam","flag":false,"count":3}""";
        var fields = new SaveIndex(data,SaveFormat.Json).Fields;
        var changed = new SaveIndex(fields["/name"].Replace(data,"Lee \"L\""),SaveFormat.Json);
        Eq("Lee \"L\"",changed.Fields["/name"].Display);
        ExpectFailure(()=>fields["/count"].Replace(data,"false"));
        Eq("true",new SaveIndex(fields["/flag"].Replace(data,"true"),SaveFormat.Json).Fields["/flag"].Display);
        var mv=SaveDocument.Decode(Encoding.UTF8.GetBytes(Fixture("mv-party.fixture.txt")),".rpgsave");
        var gold=new SaveIndex(mv.Json,mv.Format).Fields["/party/_gold"];
        Check(gold.Verified,"Missing match");
        ExpectFailure(()=>gold.Replace(mv.Json,"100000000"));
    }),
    ("Base64 round trip, nested hints and quick commands", () => {
        var file = SaveDocument.Decode(Encoding.UTF8.GetBytes(Convert.ToBase64String("{\"health\":{\"current\":85}}"u8)), ".dat");
        Eq(SaveFormat.Base64Json, file.Format);
        using var root = JsonDocument.Parse(file.Json);
        var hint = FieldSuggestions.Scan(root.RootElement).Single();
        Eq("Health",hint.Category);
        var changed = JsonEdit.ReplaceScalar(file.Json,hint.Address,QuickEdit.Preview("85","اضافه ۱۵"));
        Eq(changed,SaveDocument.Decode(file.Encode(changed),".dat").Json);
        Eq("18014398509481986",QuickEdit.Preview("9007199254740993","multiply 2"));
        ExpectFailure(() => QuickEdit.Preview("1.2","add 1"));
        ExpectFailure(() => QuickEdit.Preview("12","wrong 1"));
    }),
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
    ("engine-produced MV/MZ fixtures prove only the standard party-gold path", () =>
    {
        foreach (var (fixture, extension, expected) in new (byte[], string, SaveFormat)[]
        {
            (Encoding.UTF8.GetBytes(Fixture("mv-party.fixture.txt")), ".rpgsave", SaveFormat.RpgMakerMv),
            (Bytes("mz-party.fixture.b64"), ".rmmzsave", SaveFormat.RpgMakerMzText)
        })
        {
            var save = SaveDocument.Decode(fixture, extension);
            Eq(expected, save.Format);
            VerifyGold(42, save.Json);
            using var raw = JsonDocument.Parse(save.Json);
            var hints = FieldSuggestions.Scan(raw.RootElement, save.Format);
            Eq(1, hints.Count(h => h.Kind == FieldHintKind.EngineSchema));
            Eq("Party gold", hints[0].Category);
            Eq("party/_gold", string.Join('/', hints[0].Address));
            Check(hints.Skip(1).All(h => !h.Address.SequenceEqual(hints[0].Address)), "Duplicate hint for proven path");
            var changed = JsonEdit.ReplaceScalar(save.Json, hints[0].Address, "5000");
            VerifyGold(5000, SaveDocument.Decode(save.Encode(changed), extension).Json);

            Check(FieldSuggestions.Scan(raw.RootElement, SaveFormat.Json).All(h => h.Kind == FieldHintKind.Heuristic),
                "Plain JSON must not be called an engine match");
            using var fraction = JsonDocument.Parse(JsonEdit.ReplaceScalar(save.Json, ["party","_gold"], "42.5"));
            Check(FieldSuggestions.Scan(fraction.RootElement, save.Format).All(h => h.Kind == FieldHintKind.Heuristic),
                "A fractional /party/_gold is not a stock party-gold match");
            using var wrong = JsonDocument.Parse(JsonEdit.ReplaceScalar(save.Json, ["party","@"], "\"FakeParty\""));
            Check(FieldSuggestions.Scan(wrong.RootElement, save.Format).All(h => h.Kind == FieldHintKind.Heuristic),
                "A different class tag is not an engine match");
        }
        foreach (var amount in new[] {"0", "42", "99999999"})
            Check(FieldSuggestions.TryParseGoldInput(amount), "A stock amount was rejected");
        foreach (var amount in new[] {"-1", "100000000", "23.5", "1e2", "\"x\"", "null"})
            Check(!FieldSuggestions.TryParseGoldInput(amount), "An invalid stock amount was accepted");
    }),
    ("backup uses immutable original bytes and refuses existing or opened paths", () =>
    {
        var dir = Path.Combine(Path.GetTempPath(), "savelantern-backup-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var original = Bytes("mz-party.fixture.b64");
            string opened = Path.Combine(dir, "slot.rmmzsave");
            string backup = Path.Combine(dir, "backup.rmmzsave");
            string copy = Path.Combine(dir, "copy.rmmzsave");
            File.WriteAllBytes(opened, original);
            var doc = SaveDocument.Load(opened);
            File.WriteAllText(opened, "a game rewrote its save");
            doc.ExportBackup(backup);
            Check(File.ReadAllBytes(backup).AsSpan().SequenceEqual(original), "Backup did not use original bytes");
            ExpectFailure(() => doc.ExportBackup(backup));
            ExpectFailure(() => doc.ExportBackup(opened));
            ExpectFailure(() => doc.ExportBackup(Path.ChangeExtension(backup, ".bak")));
            doc.WriteCopy(copy, JsonEdit.ReplaceScalar(doc.Json, ["party","_gold"], "12345"));
            Eq("a game rewrote its save", File.ReadAllText(opened));
            VerifyGold(42, SaveDocument.Load(backup).Json);
            VerifyGold(12345, SaveDocument.Load(copy).Json);

            File.Delete(opened);
            ExpectFailure(() => doc.ExportBackup(opened)); // The opened path remains distinct even when absent.
            byte[] mutable = (byte[])original.Clone();
            var decoded = SaveDocument.Decode(mutable, ".rmmzsave");
            mutable.AsSpan().Clear();
            string other = Path.Combine(dir, "defensive-clone.rmmzsave");
            decoded.ExportBackup(other);
            Check(File.ReadAllBytes(other).AsSpan().SequenceEqual(original), "Caller mutation changed opening snapshot");
            Eq(3, Directory.GetFiles(dir).Length);
        }
        finally { Directory.Delete(dir, true); }
    }),
    ("bom-marked UTF-16 JSON preserves original byte order on edited copy", () =>
    {
        foreach (bool bigEndian in new[] { false, true })
        {
            var encoding = new UnicodeEncoding(bigEndian, true, true);
            byte[] bytes = [..encoding.GetPreamble(), ..encoding.GetBytes(demo)];
            var doc = SaveDocument.Decode(bytes, ".dat");
            Eq(bigEndian ? SaveFormat.JsonUtf16Be : SaveFormat.JsonUtf16Le, doc.Format);
            Eq(demo, doc.Json);
            var after = doc.Encode(JsonEdit.ReplaceScalar(doc.Json, ["party","_gold"], "900"));
            Check(after.AsSpan().StartsWith(encoding.Preamble), "Edited UTF-16 lost BOM or endian");
            VerifyGold(900, SaveDocument.Decode(after, ".dat").Json);
        }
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
