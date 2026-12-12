using System.Globalization;
using System.Text.Json;

namespace SaveLantern.Core;

// Hints are conservative offline guesses, never edits or facts about a game.
public sealed record FieldHint(string Category, string[] Address);

public static class FieldSuggestions
{
    private const int VisitLimit = 20000, MaxPerCategory = 6;
    private static readonly Dictionary<string, string> Categories = new(StringComparer.Ordinal)
    {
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
    private static readonly string[] CategoryOrder = ["Currency", "Health", "Mana", "Experience", "Level", "Stamina", "Stats", "Inventory"];

    public static IReadOnlyList<FieldHint> Scan(JsonElement root)
    {
        var groups = CategoryOrder.ToDictionary(category => category, _ => new List<FieldHint>());
        var path = new List<string>();
        int visited = 0;
        Visit(root, "");
        return CategoryOrder.SelectMany(name => groups[name]).ToArray();

        void Visit(JsonElement value, string mapCategory)
        {
            if (++visited > VisitLimit) return;
            if (value.ValueKind == JsonValueKind.Number && path.Count > 0)
            {
                string key = path[^1];
                var normalized = Normalize(key);
                string? category = Categories.GetValueOrDefault(normalized);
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

    private static string Normalize(string key)
    {
        if (key.Length > 40) return "";
        return new string(key.Where(c => c is not ('_' or ' ' or '-')).Select(char.ToLowerInvariant).ToArray());
    }
}
