namespace ScribbledBudget.Core;

public record RuleListResult(List<Rule> Rules, List<string> UnknownCategories);

/// <summary>Reads a "keyword, category" list, such as a lookup tab from a budgeting spreadsheet.</summary>
public static class RuleList
{
    // First match wins, so the more specific wording comes first.
    static readonly (string Text, string Id)[] Words =
    [
        ("mortgage", "mortgage"), ("rental income", Categories.Rent), ("salary", "salary"), ("home/rental insurance", "house-insurance"), ("home/renter", "house-insurance"),
        ("property tax", "rates"), ("rates", "rates"), ("insurance", "insurance"), ("home maintenance", "repairs"), ("vehicle maintenance", "vehicle"),
        ("power", "utilities"), ("internet", "phone"), ("fuel", "petrol"), ("petrol", "petrol"), ("public transport", "transit"), ("parking", "transit"),
        ("groceries", "groceries"), ("dining", "eating-out"), ("coffee", "coffee"), ("snack", "snacks"), ("medical", "health"), ("prescription", "health"),
        ("gym", "fitness"), ("fitness", "fitness"), ("general savings", "investment"), ("investment", "investment"), ("shopping", "shopping"), ("personal care", "personal-care"),
        ("subscription", Categories.Subscriptions), ("entertainment", "entertainment"), ("gift", "gifts"), ("travel", "travel"), ("hobby", "hobbies"), ("bank fee", "bank-fees"),
    ];

    public static RuleListResult Parse(string csv)
    {
        var rules = new Dictionary<(string, Direction), Rule>();
        var unknown = new List<string>();
        foreach (var (_, f) in CsvImport.Read(csv))
        {
            if (f.Count < 2) continue;
            string word = f[0].Trim(), name = f[1].Trim();
            if (word.Length < 3 || name == "" || name.Equals("category", StringComparison.OrdinalIgnoreCase)) continue;
            var id = Categories.All.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Id
                ?? Words.FirstOrDefault(w => name.Contains(w.Text, StringComparison.OrdinalIgnoreCase)).Id;
            if (id is null) { if (!unknown.Contains(name)) unknown.Add(name); continue; }
            var dir = Categories.Get(id).Kind == TxKind.Income ? Direction.In : Direction.Out;
            rules[(word.ToUpperInvariant(), dir)] = new Rule { Contains = word, CategoryId = id, Direction = dir };
        }
        return new([.. rules.Values], unknown);
    }
}
