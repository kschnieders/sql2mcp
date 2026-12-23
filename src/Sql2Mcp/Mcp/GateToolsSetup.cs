using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;
using Sql2Mcp.Core;

namespace Sql2Mcp.Mcp;

/// <summary>Adds one tool to the MCP server for every query of every gate.</summary>
internal sealed class GateToolsSetup(GateRegistry registry, ILoggerFactory loggerFactory) : IConfigureOptions<McpServerOptions>
{
    public void Configure(McpServerOptions options)
    {
        var logger = loggerFactory.CreateLogger(Log.Category);
        options.ToolCollection ??= [];

        foreach (var gate in registry.GetAll())
        {
            // Kann nur passieren, wenn die Startprüfung abgeschaltet ist. Ein Gate mit Fehlern
            // bekommt dann lieber gar kein Tool als eines, das bei jedem Aufruf scheitert.
            if (gate.Problems.Count > 0)
            {
                McpLog.GateSkipped(logger, gate.DisplayName, GateProblem.FormatAll(gate.Problems));
                continue;
            }

            foreach (var tool in GateToolFactory.Create(gate, logger))
            {
                options.ToolCollection.Add(tool);
            }
        }
    }
}

internal static partial class McpLog
{
    [LoggerMessage(EventId = 20, Level = LogLevel.Error, Message = "Gate {Gate} is not offered over MCP. {Problems}")]
    public static partial void GateSkipped(ILogger logger, string gate, string problems);

    [LoggerMessage(EventId = 21, Level = LogLevel.Error, Message = "MCP tool {Tool} failed.")]
    public static partial void ToolFailed(ILogger logger, Exception exception, string tool);

    [LoggerMessage(EventId = 22, Level = LogLevel.Warning, Message = "A call to the MCP endpoint from {RemoteAddress} was rejected: API key missing or wrong.")]
    public static partial void ApiKeyRejected(ILogger logger, string remoteAddress);
}
