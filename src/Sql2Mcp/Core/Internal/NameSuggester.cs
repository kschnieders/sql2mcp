namespace Sql2Mcp.Core;

internal static class NameSuggester
{
    /// <summary>
    /// Finds the candidate that is closest to the misspelled name.
    /// Returns <see langword="null"/> if nothing is similar enough.
    /// </summary>
    public static string? Suggest(string name, IEnumerable<string> candidates)
    {
        // Je länger der Name, desto mehr Tippfehler lassen wir durchgehen. Bei ganz kurzen Namen
        // wäre sonst fast alles "ähnlich", und ein falscher Vorschlag hilft keinem.
        var tolerance = Math.Max(1, name.Length / 3);

        return candidates
            .Select(candidate => (Name: candidate, Distance: Distance(name, candidate)))
            .Where(pair => pair.Distance <= tolerance)
            .OrderBy(pair => pair.Distance)
            .ThenBy(pair => pair.Name, StringComparer.OrdinalIgnoreCase)
            .Select(pair => pair.Name)
            .FirstOrDefault();
    }

    // Klassische Levenshtein-Distanz, ohne Rücksicht auf Groß- und Kleinschreibung.
    private static int Distance(string a, string b)
    {
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];

        for (var j = 0; j <= b.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;

            for (var j = 1; j <= b.Length; j++)
            {
                var cost = char.ToUpperInvariant(a[i - 1]) == char.ToUpperInvariant(b[j - 1]) ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return previous[b.Length];
    }
}
