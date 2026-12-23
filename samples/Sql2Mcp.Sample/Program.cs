using Sql2Mcp;
using Sql2Mcp.Sample;

var builder = WebApplication.CreateBuilder(args);

// Die Verbindungszeichenfolge kommt aus den User Secrets oder einer Umgebungsvariable (siehe README.md hier im Ordner).
// In appsettings.json steht sie absichtlich nicht, damit sie nicht aus Versehen eingecheckt wird.
var connectionString = builder.Configuration.GetConnectionString("Sample")
    ?? throw new InvalidOperationException(
        "Connection string 'Sample' is missing. Set it with: dotnet user-secrets set \"ConnectionStrings:Sample\" \"<your connection string>\"");

builder.Services
    .AddSql2Mcp(options => options.UseSqlServer(connectionString))
    .AddGatesFromAssemblyContaining<CustomerGate>()
    .AddMcp();

var app = builder.Build();

// Die Gates im eigenen Code: ganz normal injizieren und aufrufen.
app.MapGet("/products", (Gate<Product> products, CancellationToken cancellationToken) =>
    products.ListAsync(cancellationToken: cancellationToken));

app.MapGet("/products/{id:int}", async (int id, Gate<Product> products, CancellationToken cancellationToken) =>
    await products.GetByIdAsync(id, cancellationToken) is { } product ? Results.Ok(product) : Results.NotFound());

app.MapGet("/customers", (string? city, CustomerGate customers, CancellationToken cancellationToken) =>
    city is null
        ? customers.ListAsync(cancellationToken: cancellationToken)
        : customers.ByCityAsync(city, cancellationToken));

// Dieselben Gates für KI-Assistenten. Ohne RequireAuthorization() läuft das nur in der Entwicklungsumgebung,
// überall sonst bricht sql2mcp den Start ab. Für eine echte Anwendung also:
// app.MapSql2Mcp("/mcp").RequireAuthorization();
app.MapSql2Mcp("/mcp");

app.Run();
