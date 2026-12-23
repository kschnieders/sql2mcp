using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sql2Mcp.Core;

namespace Sql2Mcp.Mcp;

/// <summary>Marks an endpoint as protected by an API key.</summary>
internal sealed class ApiKeyMetadata;

/// <summary>Lets a request through only if it carries one of the accepted API keys.</summary>
internal sealed class ApiKeyFilter(IReadOnlyList<byte[]> acceptedHashes) : IEndpointFilter
{
    // Kürzere Schlüssel lassen sich durchprobieren. 16 Zeichen sind keine große Hürde,
    // verhindern aber, dass jemand "test" oder "1234" in Produktion nimmt.
    private const int MinimumLength = 16;

    private const string BearerPrefix = "Bearer ";
    private const string ApiKeyHeader = "X-API-Key";

    public static IReadOnlyList<byte[]> Validate(string?[]? apiKeys)
    {
        if (apiKeys is null || apiKeys.Length == 0)
        {
            throw new ArgumentException("At least one API key is required for the MCP endpoint.", nameof(apiKeys));
        }

        foreach (var key in apiKeys)
        {
            // Der häufigste Fall: Der Wert fehlt in der Konfiguration, und es kommt null an.
            // Das soll beim Start auffallen und nicht den Endpunkt unbemerkt ohne Schutz lassen.
            if (string.IsNullOrWhiteSpace(key))
            {
                throw new ArgumentException(
                    "An API key for the MCP endpoint is empty. Check that the configuration value is set.", nameof(apiKeys));
            }

            if (key.Length < MinimumLength)
            {
                throw new ArgumentException(
                    $"An API key for the MCP endpoint is too short. Use at least {MinimumLength} characters, ideally a long random value.",
                    nameof(apiKeys));
            }
        }

        return [.. apiKeys.Select(key => Hash(key!))];
    }

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;

        if (IsAccepted(ReadKey(http.Request)))
        {
            return await next(context).ConfigureAwait(false);
        }

        var logger = http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(Log.Category);
        McpLog.ApiKeyRejected(logger, http.Connection.RemoteIpAddress?.ToString() ?? "unknown");

        http.Response.Headers.WWWAuthenticate = "Bearer";
        return Results.Unauthorized();
    }

    private static string? ReadKey(HttpRequest request)
    {
        var authorization = request.Headers.Authorization.ToString();

        if (authorization.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return authorization[BearerPrefix.Length..].Trim();
        }

        // Manche Clients können keinen Authorization-Header setzen, wohl aber einen eigenen.
        return request.Headers.TryGetValue(ApiKeyHeader, out var value) ? value.ToString().Trim() : null;
    }

    private bool IsAccepted(string? key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return false;
        }

        var hash = Hash(key);
        var accepted = false;

        // Verglichen werden Hashes in konstanter Zeit, und zwar immer alle. So verrät die Antwortzeit
        // weder, wie viele Zeichen gestimmt haben, noch welcher der Schlüssel gepasst hat.
        foreach (var candidate in acceptedHashes)
        {
            accepted |= CryptographicOperations.FixedTimeEquals(hash, candidate);
        }

        return accepted;
    }

    private static byte[] Hash(string key) => SHA256.HashData(Encoding.UTF8.GetBytes(key));
}
