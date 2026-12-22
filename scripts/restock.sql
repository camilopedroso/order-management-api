-- ============================================================================
-- Restock: adds units to the stock of the products.
-- ============================================================================
-- When: manual tests used up the stock, and you want to keep testing
-- without recreating the database.
-- What it does: adds @Quantity units to every product, or to one product
-- only, and then lists the stock of all of them.
-- Why it adds, instead of setting a value: it can never lower the stock,
-- whatever the stock was before.
-- Why it is safe while the API is running: the API also adds to and
-- subtracts from the current stock, instead of saving a value it read
-- before, so neither one erases the other's change.
--
-- How to run it: with any SQL Server client, against the OrderManagement
-- database. With sqlcmd, for example:
--   sqlcmd -S localhost,1433 -U sa -P <password> -C
--          -d OrderManagement -i scripts/restock.sql
-- To change what it adds, edit the two values below.
-- ============================================================================

DECLARE @Quantity int = 100;             -- units added to each product
DECLARE @ProductId nvarchar(50) = NULL;  -- NULL: every product; or 'PROD-001'

UPDATE [Catalog].[Products]
SET [StockQuantity] = [StockQuantity] + @Quantity
WHERE @ProductId IS NULL
   OR [Id] = UPPER(@ProductId);

SELECT [Id], [Name], [Price], [StockQuantity]
FROM [Catalog].[Products]
ORDER BY [Id];
