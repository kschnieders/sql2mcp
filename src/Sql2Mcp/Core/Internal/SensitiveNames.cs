namespace Sql2Mcp.Core;

internal static class SensitiveNames
{
    // Kurze Begriffe prüfen wir nur als ganzes Wort. Sonst würde "pin" auch bei "Shipping"
    // anschlagen und "hash" bei "Hashtag", und dann nimmt die Warnung keiner mehr ernst.
    private static readonly HashSet<string> Words = new(StringComparer.Ordinal)
    {
        "password", "passwort", "kennwort", "passwd", "pwd", "secret", "token", "salt", "hash",
        "pin", "iban", "bic", "ssn", "cvv", "cvc",
    };

    // Zusammengesetzte Begriffe erkennt man über Wortgrenzen hinweg nur, wenn man die Trenner
    // wegdenkt: "ApiKey", "api_key" und "APIKEY" sollen alle auffallen.
    private static readonly string[] Fragments =
    [
        "password", "passwort", "kennwort", "apikey", "privatekey", "secretkey",
        "creditcard", "cardnumber", "kreditkarte", "kartennummer", "steuerid", "socialsecurity",
    ];

    public static bool LooksSensitive(string name)
    {
        var snake = NameConverter.ToSnakeCase(name);

        if (snake.Split('_').Any(Words.Contains))
        {
            return true;
        }

        var compact = snake.Replace("_", string.Empty, StringComparison.Ordinal);
        return Fragments.Any(fragment => compact.Contains(fragment, StringComparison.Ordinal));
    }
}
