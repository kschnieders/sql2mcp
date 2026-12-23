using System.Text;

namespace Sql2Mcp.Core;

internal static class NameConverter
{
    /// <summary>
    /// Turns names like <c>ByCity</c>, <c>HTMLPages</c> or <c>Order Details</c> into
    /// <c>by_city</c>, <c>html_pages</c> and <c>order_details</c>.
    /// </summary>
    public static string ToSnakeCase(string name)
    {
        var text = Transliterate(name);
        var result = new StringBuilder(text.Length + 8);

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];

            // Tool-Namen dürfen laut MCP nur aus einfachen Zeichen bestehen.
            // Alles andere (Leerzeichen, Klammern, Punkte) wird deshalb zum Trenner.
            if (!char.IsAsciiLetterOrDigit(c))
            {
                AppendSeparator(result);
                continue;
            }

            if (char.IsAsciiLetterUpper(c) && i > 0 && StartsNewWord(text, i))
            {
                AppendSeparator(result);
            }

            result.Append(char.ToLowerInvariant(c));
        }

        return result.ToString().TrimEnd('_');
    }

    /// <summary>Like <see cref="ToSnakeCase"/>, but first drops the usual <c>Async</c> at the end of a method name.</summary>
    public static string ToQueryName(string methodName)
    {
        const string suffix = "Async";

        var name = methodName.EndsWith(suffix, StringComparison.Ordinal) && methodName.Length > suffix.Length
            ? methodName[..^suffix.Length]
            : methodName;

        return ToSnakeCase(name);
    }

    private static bool StartsNewWord(string text, int index)
    {
        var previous = text[index - 1];

        if (char.IsAsciiLetterLower(previous) || char.IsAsciiDigit(previous))
        {
            return true;
        }

        // Bei Abkürzungen wie "HTMLPages" beginnt das neue Wort erst beim letzten Großbuchstaben
        // vor einem kleinen, sonst käme "h_t_m_l_pages" heraus.
        var nextIsLower = index + 1 < text.Length && char.IsAsciiLetterLower(text[index + 1]);
        return char.IsAsciiLetterUpper(previous) && nextIsLower;
    }

    private static void AppendSeparator(StringBuilder result)
    {
        if (result.Length > 0 && result[^1] != '_')
        {
            result.Append('_');
        }
    }

    // In deutschen Datenbanken heißen Spalten gern "Straße" oder "Größe".
    // Ohne Umschrift würde daraus "stra_e", das kann keiner mehr lesen.
    private static string Transliterate(string name)
    {
        if (name.All(char.IsAscii))
        {
            return name;
        }

        var result = new StringBuilder(name.Length + 4);

        foreach (var c in name)
        {
            result.Append(c switch
            {
                'ä' => "ae",
                'ö' => "oe",
                'ü' => "ue",
                'Ä' => "Ae",
                'Ö' => "Oe",
                'Ü' => "Ue",
                'ß' => "ss",
                _ => c.ToString(),
            });
        }

        return result.ToString();
    }
}
