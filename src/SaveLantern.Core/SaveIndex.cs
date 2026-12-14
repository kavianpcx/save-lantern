using System.Globalization;
using System.Text.Json;

namespace SaveLantern.Core;

public record SaveField(string[] Path, string Pointer, JsonValueKind Kind, string Token, string? Category, bool Verified)
{
    public bool Numeric => Kind == JsonValueKind.Number;
    public string Name => Path.LastOrDefault()?.TrimStart('_') ?? "Root";
    public string Title => Category switch
    {
        "Health" or "Mana" or "Energy" or "Stamina" when Name.Contains("max", StringComparison.OrdinalIgnoreCase)
            => "Max " + Category.ToLowerInvariant(),
        "Inventory" => "Item " + Name,
        "Stats" => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(Name),
        null when Numeric => "Unknown number",
        null => Name,
        _ => Category
    };
    public string Display => Kind == JsonValueKind.String ? JsonSerializer.Deserialize<string>(Token)! : Token;
    public string Replace(string json, string input)
    {
        string replacement = Kind == JsonValueKind.String ? JsonSerializer.Serialize(input) : input.Trim();
        if (Verified && !FieldSuggestions.TryParseGoldInput(replacement))
            throw new InvalidDataException("Party gold must be a whole number from 0 to 99,999,999.");
        using var parsed = JsonDocument.Parse(replacement);
        var type = parsed.RootElement.ValueKind;
        if (type != Kind && !(Kind is JsonValueKind.True or JsonValueKind.False && type is JsonValueKind.True or JsonValueKind.False))
            throw new InvalidDataException("Keep the original value type or use Advanced.");
        return JsonEdit.ReplaceScalar(json, Path, replacement);
    }
}

public sealed class SaveIndex
{
    public Dictionary<string, SaveField> Fields { get; } = new(StringComparer.Ordinal);
    public bool Limited { get; private set; }
    public SaveIndex(string json, SaveFormat format)
    {
        SaveDocument.Validate(json);
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 128 });
        bool party = FieldSuggestions.MatchesRpgMakerPartyGold(doc.RootElement, format);
        var path = new List<string>();
        int nodes = 0, budget = 8_000_000;
        Visit(doc.RootElement, "");

        void Visit(JsonElement v, string pointer)
        {
            if (++nodes > 150000 || Fields.Count >= 50000 || (budget -= pointer.Length) < 0)
            {
                Limited = true;
                return;
            }
            if (JsonEdit.IsScalar(v))
            {
                bool verified = party && pointer == "/party/_gold";
                string? label = verified ? "Party gold" : v.ValueKind == JsonValueKind.Number ? FieldSuggestions.Guess(path) : null;
                Fields.Add(pointer, new(path.ToArray(), pointer, v.ValueKind, v.GetRawText(), label, verified));
                return;
            }
            void Child(string key, JsonElement child)
            {
                path.Add(key);
                Visit(child, pointer + "/" + key.Replace("~", "~0").Replace("/", "~1"));
                path.RemoveAt(path.Count - 1);
            }
            if (v.ValueKind == JsonValueKind.Array)
            {
                int i = 0;
                foreach (var item in v.EnumerateArray())
                {
                    Child((i++).ToString(CultureInfo.InvariantCulture), item);
                    if (Limited) break;
                }
            }
            else foreach (var item in v.EnumerateObject())
            {
                Child(item.Name, item.Value);
                if (Limited) break;
            }
        }
    }

    public IEnumerable<SaveField> Scan(string query, string filter, SaveIndex? earlier)
    {
        var target = string.IsNullOrWhiteSpace(query) ? null : Magnitude.Parse(query.Trim());
        if (filter != "Any" && earlier == null) throw new InvalidDataException("Choose an earlier save to compare.");
        return Fields.Values.Where(field =>
        {
            if (!field.Numeric) return false;
            if (target == null && filter == "Any") return true;
            var now = Magnitude.Parse(field.Token);
            if (target != null && now.Compare(target) != 0) return false;
            if (filter == "Any") return true;
            if (!earlier!.Fields.TryGetValue(field.Pointer, out var old) || !old.Numeric) return false;
            int delta = now.Compare(Magnitude.Parse(old.Token));
            return filter switch
            {
                "Increased" => delta > 0,
                "Decreased" => delta < 0,
                "Changed" => delta != 0,
                "Unchanged" => delta == 0,
                _ => false
            };
        });
    }

    // Compare normalized decimal digits directly so large integers never round to doubles.
    private sealed record Magnitude(int Sign, long Scale, string Digits)
    {
        public static Magnitude Parse(string token)
        {
            if (token.Length > 4096) throw new InvalidDataException("Scan numbers must fit in 4,096 characters.");
            using var doc = JsonDocument.Parse(token);
            if (doc.RootElement.ValueKind != JsonValueKind.Number) throw new InvalidDataException("Enter a number like 42.");
            var pieces = token.TrimStart('-').Split('e', 'E');
            int exponent = 0;
            if (pieces.Length > 1 && !int.TryParse(pieces[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out exponent))
                throw new InvalidDataException("Exponent is too large to compare.");
            var digits = pieces[0].Split('.');
            string significant = string.Concat(digits).TrimStart('0');
            if (significant.Length == 0) return new(0, 0, "");
            return new(token[0] == '-' ? -1 : 1, (long)exponent + significant.Length -
                (digits.Length == 2 ? digits[1].Length : 0), significant.TrimEnd('0'));
        }

        public int Compare(Magnitude b) => Sign != b.Sign ? Sign.CompareTo(b.Sign) :
            Sign * (Scale == b.Scale ? string.CompareOrdinal(Digits, b.Digits) : Scale.CompareTo(b.Scale));
    }
}
