using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Idigo.Contract;
using Idigo.Library;

namespace Idigo.Search;

/// <summary>What the user typed, split into words, exact phrases and filters.</summary>
public sealed record Query(IReadOnlyList<string> Words, IReadOnlyList<string> Phrases, IReadOnlyList<SearchChip> Chips, IReadOnlyList<ItemKind> Kinds, IReadOnlyList<Action<ItemQuery>> Conditions);

/// <summary>
/// Reads filters out of typed words with plain rules. No AI is involved. The mock has its own copy in
/// app/src/backend/mock/query.ts. Both must pass contracts/query-cases.json.
/// </summary>
public static partial class QueryReader
{
    static readonly string[] Months = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];

    [GeneratedRegex("\"([^\"]+)\"")]
    private static partial Regex Quoted();

    [GeneratedRegex(@"[\s,]+")]
    private static partial Regex Gaps();

    [GeneratedRegex(@"^[^\p{L}\p{N}]+|[^\p{L}\p{N}]+$")]
    private static partial Regex Edges();

    [GeneratedRegex(@"^(19|20)[0-9][0-9]$")]
    private static partial Regex Year();

    public static Query Read(string text, DateOnly today, IReadOnlyCollection<string> ignored)
    {
        var phrases = new List<string>();
        var rest = Quoted().Replace(text.ToLowerInvariant().Replace('\0', ' '), m => { phrases.Add(m.Groups[1].Value.Trim()); return " "; });
        var tokens = Gaps().Split(rest).Select(t => Edges().Replace(t, "")).Where(t => t.Length > 0).ToArray();

        var words = new List<string>();
        var chips = new List<SearchChip>();
        var kinds = new List<ItemKind>();
        var conditions = new List<Action<ItemQuery>>();

        // Adds a filter, unless the user removed it. Then its words are searched for. Returns how many words it took.
        int Add(string id, ChipKind kind, string label, string source, Action apply)
        {
            if (ignored.Contains(id))
            {
                words.AddRange(source.Split(' '));
            }
            else
            {
                chips.Add(new SearchChip(id, kind, label, source));
                apply();
            }
            return source.Count(c => c == ' ') + 1;
        }
        int Date(string id, string label, string source, Action<ItemQuery> condition) => Add($"date:{id}", ChipKind.Date, label, source, () => conditions.Add(condition));
        int Days(string id, string label, string source, DateOnly from, DateOnly to) => Date(id, label, source, q => q.Days(from, to));
        bool IsYear(string? token) => token is not null && Year().IsMatch(token) && int.Parse(token, CultureInfo.InvariantCulture) <= today.Year;
        static DateOnly First(int year, int month = 1) => new(year, month, 1);

        for (var i = 0; i < tokens.Length;)
        {
            var token = tokens[i];
            var next = i + 1 < tokens.Length ? tokens[i + 1] : null;
            var pair = $"{token} {next}";
            var month = MonthOf(token);
            i += (token, pair) switch
            {
                _ when month > 0 && IsYear(next) => Days($"{next}-{month:00}", $"{Months[month - 1]} {next}", pair, First(int.Parse(next!), month), First(int.Parse(next!), month).AddMonths(1).AddDays(-1)),
                // "may" alone is usually a verb, so it needs a year beside it.
                _ when month > 0 && token != "may" => Date($"month-{month}", $"{Months[month - 1]}, any year", token, q => q.And("substr(i.date, 6, 2) = ?", $"{month:00}")),
                _ when IsYear(token) => Days(token, token, token, First(int.Parse(token)), First(int.Parse(token)).AddYears(1).AddDays(-1)),
                ("today", _) => Days("today", "Today", token, today, today),
                ("yesterday", _) => Days("yesterday", "Yesterday", token, today.AddDays(-1), today.AddDays(-1)),
                (_, "last week") => Days("last-week", "Last week", pair, today.AddDays(-7), today),
                (_, "last month") => Days("last-month", "Last month", pair, First(today.Year, today.Month).AddMonths(-1), First(today.Year, today.Month).AddDays(-1)),
                (_, "this year") => Days("this-year", "This year", pair, First(today.Year), First(today.Year).AddYears(1).AddDays(-1)),
                (_, "last year") => Days("last-year", "Last year", pair, First(today.Year - 1), First(today.Year).AddDays(-1)),
                ("photo" or "photos", _) => Add("type:photo", ChipKind.Type, "Photos", token, () => kinds.Add(ItemKind.Photo)),
                ("screenshot" or "screenshots", _) => Add("type:screenshot", ChipKind.Type, "Screenshots", token, () => kinds.Add(ItemKind.Screenshot)),
                ("video" or "videos", _) => Add("type:video", ChipKind.Type, "Videos", token, () => kinds.Add(ItemKind.Video)),
                ("favourite" or "favourites" or "favorite" or "favorites", _) => Add("favourite", ChipKind.Favourite, "Favourites", token, () => conditions.Add(q => q.And("i.favourite = 1"))),
                _ => Word(token),
            };
        }
        return new Query(words, [.. phrases.Where(p => p.Any(char.IsLetterOrDigit))], chips, kinds, conditions);

        int Word(string token)
        {
            words.Add(token);
            return 1;
        }
    }

    /// <summary>1 to 12 for "march", "mar" and "sept". 0 for anything else.</summary>
    static int MonthOf(string word) =>
        word == "sept" ? 9 : word.Length < 3 ? 0 : 1 + Array.FindIndex(Months, m => word.Length == 3 ? m.StartsWith(word, StringComparison.OrdinalIgnoreCase) : m.Equals(word, StringComparison.OrdinalIgnoreCase));
}
