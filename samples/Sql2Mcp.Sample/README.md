# Sample application

A small web API that reads two tables through sql2mcp and offers the same data to AI assistants over MCP.

## Run it

1. Create an empty database, for example `Sql2McpSample`, and run [setup.sql](setup.sql) in it.

2. Tell the sample where the database is. The connection string is stored outside the repository:

   ```
   cd samples/Sql2Mcp.Sample
   dotnet user-secrets set "ConnectionStrings:Sample" "<your connection string>"
   ```

   A connection string for a local SQL Server looks like this:
   `Server=localhost;Database=Sql2McpSample;User Id=<user>;Password=<password>;TrustServerCertificate=True`

3. Start it:

   ```
   dotnet run
   ```

## Try it

| What | Where |
|---|---|
| All products | http://localhost:5080/products |
| One product | http://localhost:5080/products/1 |
| Customers in a city | http://localhost:5080/customers?city=Berlin |
| MCP endpoint | http://localhost:5080/mcp |

To look at the MCP side, point an MCP client at the endpoint. The MCP Inspector works well for this:

```
npx @modelcontextprotocol/inspector
```

Choose the HTTP transport and enter `http://localhost:5080/mcp`. You will see five tools: `products_list`, `products_by_id`, `customers_list`, `customers_by_id` and `customers_by_city`.

Note that `Email` is a column in the `Customers` table but never shows up, because `CustomerGate` does not allow it.

## Protect the endpoint

The sample leaves the MCP endpoint open as long as no key is set, which only works in development. To protect it, set a key:

```
dotnet user-secrets set "Mcp:ApiKey" "<a long random value>"
```

After a restart every MCP client has to send the header `Authorization: Bearer <your key>`.

## Things to try

- Rename `c.City` to a column that does not exist and start the app. It stops right away and tells you what is wrong.
- Remove the key and start with `ASPNETCORE_ENVIRONMENT=Production`. The app refuses to start, because the MCP endpoint would be open.
