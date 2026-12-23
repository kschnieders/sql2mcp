using System.Text;

namespace Sql2Mcp.Core;

/// <summary>A single error in a gate, optionally with a hint on how to fix it.</summary>
internal sealed record GateProblem(string Gate, string Message, string? Hint = null)
{
    public override string ToString() => Hint is null ? $"{Gate}: {Message}" : $"{Gate}: {Message} {Hint}";

    public static string FormatAll(IReadOnlyList<GateProblem> problems)
    {
        var text = new StringBuilder();
        text.Append("sql2mcp found ").Append(problems.Count).Append(problems.Count == 1 ? " problem:" : " problems:");

        foreach (var problem in problems)
        {
            // Leerzeile und Einrückung, damit die Liste auch mitten in einem langen Startlog auffällt.
            text.AppendLine().AppendLine();
            text.Append("  ").Append(problem.Gate).Append(": ").Append(problem.Message);

            if (problem.Hint is not null)
            {
                text.AppendLine().Append("  ").Append(problem.Hint);
            }
        }

        return text.ToString();
    }
}
