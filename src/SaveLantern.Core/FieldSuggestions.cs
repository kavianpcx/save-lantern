using System.Globalization;
using System.Text.Json;

namespace SaveLantern.Core;

// Even a matching engine schema is not proof of game authenticity or mod compatibility.
public enum FieldHintKind { Heuristic, EngineSchema }

public sealed record FieldHint(string Category, string[] Address, FieldHintKind Kind = FieldHintKind.Heuristic);

public static class FieldSuggestions
{
    private const int VisitLimit = 20000, MaxPerCategory = 6;
    private static readonly Dictionary<string, string> Categories = new(StringComparer.Ordinal)
    {
        ["balance"] = "Currency", ["coin"] = "Currency", ["diamonds"] = "Currency",
        ["playergold"] = "Currency", ["playercoins"] = "Currency", ["پول"] = "Currency", ["سکه"] = "Currency",
        ["energy"] = "Energy", ["maxenergy"] = "Energy", ["currentenergy"] = "Energy",
        ["skillpoints"] = "Stats", ["lives"] = "Lives", ["score"] = "Score",
        ["gold"] = "Currency", ["money"] = "Currency", ["coins"] = "Currency", ["cash"] = "Currency",
        ["currency"] = "Currency", ["credits"] = "Currency", ["gems"] = "Currency",
        ["hp"] = "Health", ["health"] = "Health", ["currenthealth"] = "Health",
        ["currenthp"] = "Health", ["maxhp"] = "Health", ["maxhealth"] = "Health", ["hitpoints"] = "Health",
        ["currenthitpoints"] = "Health", ["maxhitpoints"] = "Health",
        ["mp"] = "Mana", ["mana"] = "Mana", ["currentmp"] = "Mana", ["maxmp"] = "Mana",
        ["currentmana"] = "Mana", ["maxmana"] = "Mana", ["magicpoints"] = "Mana",
        ["exp"] = "Experience", ["xp"] = "Experience", ["experience"] = "Experience",
        ["experiencepoints"] = "Experience",
        ["level"] = "Level", ["playerlevel"] = "Level", ["characterlevel"] = "Level", ["lvl"] = "Level",
        ["stamina"] = "Stamina", ["currentstamina"] = "Stamina", ["maxstamina"] = "Stamina",
        ["strength"] = "Stats", ["agility"] = "Stats", ["dexterity"] = "Stats", ["attack"] = "Stats",
        ["defense"] = "Stats", ["defence"] = "Stats", ["vitality"] = "Stats"
    };
    private static readonly string[] CategoryOrder = ["Currency", "Health", "Mana", "Experience", "Level", "Stamina", "Stats", "Inventory", "Energy", "Lives", "Score"];

    public static IReadOnlyList<FieldHint> Scan(JsonElement root, SaveFormat? format = null)
    {
        bool knownGold = MatchesRpgMakerPartyGold(root, format);
        var groups = CategoryOrder.ToDictionary(category => category, _ => new List<FieldHint>());
        var path = new List<string>();
        int visited = 0;
        Visit(root, "");
        var guesses = CategoryOrder.SelectMany(name => groups[name]);
        return knownGold
            ? [new FieldHint("Party gold", ["party", "_gold"], FieldHintKind.EngineSchema), .. guesses]
            : guesses.ToArray();

        void Visit(JsonElement value, string mapCategory)
        {
            if (++visited > VisitLimit) return;
            if (value.ValueKind == JsonValueKind.Number && path.Count > 0)
            {
                string key = path[^1];
                if (knownGold && path.Count == 2 && path[0] == "party" && key == "_gold") return;
                var normalized = Normalize(key);
                string? category = Categories.GetValueOrDefault(normalized);
                if (category is null && path.Count > 1 && normalized is "current" or "amount" or "value" or "max")
                    category = Categories.GetValueOrDefault(Normalize(path[^2]));
                if (category is null && mapCategory.Length > 0 && key.Length <= 10
                    && key.All(char.IsAsciiDigit))
                    category = mapCategory;
                if (category is not null && groups[category].Count < MaxPerCategory)
                    groups[category].Add(new FieldHint(category, path.ToArray()));
                return;
            }

            if (value.ValueKind == JsonValueKind.Object)
            {
                // Numeric children of RPG Maker's inventory and class-XP dictionaries.
                string group = path.Count == 0 ? "" : Normalize(path[^1]) switch
                {
                    "items" or "weapons" or "armors" or "inventory" or "itemcounts" => "Inventory",
                    "exp" or "experience" => "Experience",
                    _ => ""
                };
                foreach (var prop in value.EnumerateObject())
                {
                    if (visited >= VisitLimit) break;
                    path.Add(prop.Name);
                    Visit(prop.Value, group);
                    path.RemoveAt(path.Count - 1);
                }
            }
            else if (value.ValueKind == JsonValueKind.Array)
            {
                int i = 0;
                foreach (var item in value.EnumerateArray())
                {
                    if (visited >= VisitLimit) break;
                    path.Add((i++).ToString(CultureInfo.InvariantCulture));
                    Visit(item, "");
                    path.RemoveAt(path.Count - 1);
                }
            }
        }
    }

    public static bool TryParseGoldInput(string text) =>
        long.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long amount)
        && amount <= 99_999_999;

    private static bool MatchesRpgMakerPartyGold(JsonElement root, SaveFormat? format)
    {
        if (format is not (SaveFormat.RpgMakerMv or SaveFormat.RpgMakerMzText) || root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("party", out var party) || !HasClass(party, "Game_Party")
            || !root.TryGetProperty("system", out var system) || !HasClass(system, "Game_System")
            || !party.TryGetProperty("_gold", out var gold) || gold.ValueKind != JsonValueKind.Number
            || !gold.TryGetInt64(out long amount) || amount < 0
            || !party.TryGetProperty("_actors", out var actors)
            || !IsObject(party, "_items") || !IsObject(party, "_weapons") || !IsObject(party, "_armors"))
            return false;

        // Some MV JsonEx versions wrap arrays with @a/@c. MZ leaves them as arrays.
        return actors.ValueKind == JsonValueKind.Array ||
            format == SaveFormat.RpgMakerMv && actors.ValueKind == JsonValueKind.Object
                && actors.TryGetProperty("@a", out var members) && members.ValueKind == JsonValueKind.Array;
    }

    private static bool HasClass(JsonElement value, string expected) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty("@", out var tag)
            && tag.ValueKind == JsonValueKind.String && tag.ValueEquals(expected);

    private static bool IsObject(JsonElement value, string key) =>
        value.TryGetProperty(key, out var item) && item.ValueKind == JsonValueKind.Object;

    private static string Normalize(string key)
    {
        if (key.Length > 40) return "";
        return new string(key.Where(c => c is not ('_' or ' ' or '-')).Select(char.ToLowerInvariant).ToArray());
    }
}
