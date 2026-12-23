using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Sql2Mcp.Core;

namespace Sql2Mcp.Mcp;

/// <summary>Runs a query. Gets the gate and the arguments and returns the rows.</summary>
internal delegate Task<IReadOnlyList<object>> GateToolHandler(
    IGate gate,
    IReadOnlyDictionary<string, JsonElement> arguments,
    CancellationToken cancellationToken);

/// <summary>An MCP tool that stands for exactly one query of a gate.</summary>
internal sealed class GateTool(Tool tool, GateDefinition gate, GateToolHandler handler, bool flagLimit, ILogger logger) : McpServerTool
{
    private static readonly JsonSerializerOptions Json = new()
    {
        // Umlaute und andere Nicht-ASCII-Zeichen bleiben lesbar, statt als \u00FC beim Assistenten anzukommen.
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly IReadOnlyDictionary<string, JsonElement> NoArguments = new Dictionary<string, JsonElement>();

    public override Tool ProtocolTool => tool;

    public override IReadOnlyList<object> Metadata => [];

    public override async ValueTask<CallToolResult> InvokeAsync(
        RequestContext<CallToolRequestParams> request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var services = request.Services ?? throw new InvalidOperationException("The MCP request has no service provider.");
            var instance = (IGate)services.GetRequiredService(gate.GateType);
            var arguments = request.Params?.Arguments is { } given ? new Dictionary<string, JsonElement>(given) : NoArguments;

            return Success(await handler(instance, arguments, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is ToolArgumentException or GateFilterException)
        {
            // Diese beiden Meldungen sind für den Assistenten geschrieben und nennen nur freigegebene Spalten.
            return Error(ex.Message);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (GateQueryException ex) when (ex.TimedOut)
        {
            return Error("The query took too long and was cancelled. Try a narrower filter.");
        }
        catch (Exception ex)
        {
            // Alles andere kann SQL, Servernamen oder Stacktraces enthalten. Das bleibt im Log
            // des Servers, nach draußen geht nur ein neutraler Satz.
            if (ex is not GateQueryException)
            {
                McpLog.ToolFailed(logger, ex is TargetInvocationException { InnerException: { } inner } ? inner : ex, tool.Name);
            }

            return Error("The query could not be completed. The details are in the server log.");
        }
    }

    private CallToolResult Success(IReadOnlyList<object> rows)
    {
        var items = new JsonArray();

        foreach (var row in rows)
        {
            var item = new JsonObject();

            // Hier wird bewusst nicht das ganze Objekt serialisiert. Nicht freigegebene Properties wären
            // sonst als null oder mit ihrem Standardwert dabei und würden zumindest verraten, dass es sie gibt.
            foreach (var column in gate.Columns)
            {
                var value = column.Property.GetValue(row);
                item[column.PropertyName] = JsonSerializer.SerializeToNode(value, column.Property.PropertyType, Json);
            }

            items.Add(item);
        }

        var payload = new JsonObject { ["rowCount"] = rows.Count, ["rows"] = items };

        // Ohne diesen Hinweis hält ein Assistent 100 Zeilen schnell für "alle Zeilen".
        if (flagLimit && rows.Count >= gate.MaxRows)
        {
            payload["limitReached"] = true;
        }

        return new CallToolResult { Content = [new TextContentBlock { Text = payload.ToJsonString(Json) }] };
    }

    private static CallToolResult Error(string message) =>
        new() { IsError = true, Content = [new TextContentBlock { Text = message }] };
}
