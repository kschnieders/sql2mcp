-- Legt die beiden Tabellen für das Beispiel an und füllt sie mit ein paar Zeilen.
-- In einer leeren Datenbank ausführen, zum Beispiel in "Sql2McpSample".

CREATE TABLE dbo.Products
(
    Id    int IDENTITY(1, 1) NOT NULL PRIMARY KEY,
    Name  nvarchar(100)      NOT NULL,
    Price decimal(10, 2)     NOT NULL
);

CREATE TABLE dbo.Customers
(
    Id    int IDENTITY(1, 1) NOT NULL PRIMARY KEY,
    Name  nvarchar(100)      NOT NULL,
    City  nvarchar(100)      NULL,
    Email nvarchar(200)      NULL
);

INSERT INTO dbo.Products (Name, Price)
VALUES (N'Desk lamp', 39.90),
       (N'Office chair', 189.00),
       (N'Notebook A5', 4.50),
       (N'Standing desk', 449.00);

INSERT INTO dbo.Customers (Name, City, Email)
VALUES (N'Ada Lovelace', N'Berlin', N'ada@example.com'),
       (N'Alan Turing', N'Hamburg', N'alan@example.com'),
       (N'Grace Hopper', N'Berlin', N'grace@example.com'),
       (N'Konrad Zuse', N'München', N'konrad@example.com');

-- Für den Alltag am besten einen Benutzer nehmen, der nur lesen darf:
--
--   CREATE LOGIN sql2mcp_reader WITH PASSWORD = '<choose a password>';
--   CREATE USER sql2mcp_reader FOR LOGIN sql2mcp_reader;
--   ALTER ROLE db_datareader ADD MEMBER sql2mcp_reader;
