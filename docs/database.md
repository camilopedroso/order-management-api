# Database design

SQL Server, with one database per service: `OrderManagement`, `Payments`
and `Warehouse`. No service reads another's database, so each one can change
its tables without breaking the others. Locally, the three live in the same
SQL Server; nothing in the code depends on that.

The tables are created by EF Core migrations, in each service's
`Persistence/Migrations` folder. In Development, each service applies its
own at startup. Schemas group the tables by subject, and nothing goes to
`dbo` except EF's own migration history.

## OrderManagement (orders service)

```mermaid
erDiagram
    Orders ||--|{ OrderItems : "has"
    Products ||--o{ OrderItems : "is ordered in"

    Orders {
        bigint Id PK "from the sequence OrderNumbers"
        nvarchar(50) CustomerId "UK, with IdempotencyKey"
        varchar(20) Status
        decimal TotalAmount
        datetimeoffset CreatedAt
        nvarchar(100) IdempotencyKey "UK, with CustomerId"
        char(64) RequestHash "SHA-256 of the request"
        rowversion RowVersion
    }
    OrderItems {
        bigint OrderId PK, FK
        int LineNumber PK
        nvarchar(50) ProductId FK "unique within the order"
        int Quantity "above 0"
        decimal UnitPrice "price when ordered"
    }
    Products {
        nvarchar(50) Id PK "PROD-001"
        nvarchar(200) Name
        decimal Price
        int StockQuantity "never below 0"
    }
```

`Orders` and `OrderItems` are in the schema `Sales`, and `Products` in
`Catalog`. The database also has the two messaging tables described below.

- **The order number.** `ORD-10001` is stored as the number 10001 and
  formatted by the application. The number comes from the sequence
  `[Sales].[OrderNumbers]`, because it is needed before the order is
  inserted. A refused order leaves a gap, which is harmless.
- **`UnitPrice` is a copy.** It keeps the price at the moment of the order,
  so a later change to the catalog does not rewrite old orders.
- **There is no customers table.** Managing customers is outside the
  assessment; `CustomerId` is the id in the token.
- **Status is text.** Whoever reads the table sees `Confirmed`, not 1, and
  reordering the enum in the code changes no stored order.

## Payments (payment service)

```mermaid
erDiagram
    Payments {
        uniqueidentifier Id PK
        varchar(32) OrderId UK "ORD-10001"
        nvarchar(50) CustomerId
        decimal Amount "above 0"
        varchar(20) Status "Approved or Rejected"
        nvarchar(500) Reason "only when Rejected"
        datetime2 ProcessedAt
    }
```

`[Payments].[Payments]` has one row per order, written once and never
changed. `OrderId` has no foreign key: the order is in another database.

## Warehouse (warehouse service)

```mermaid
erDiagram
    Shipments {
        uniqueidentifier Id PK
        varchar(32) OrderId UK "ORD-10001"
        varchar(20) Status "Preparing, Shipped or Cancelled"
        datetime2 CreatedAt
        datetime2 ReadyAt "end of the preparation"
        datetime2 ShippedAt "only when Shipped"
        datetime2 CancelledAt "only when Cancelled"
        rowversion RowVersion
    }
```

`[Shipping].[Shipments]` has one row per order. An order cancelled before
its shipment existed also gets a row, already `Cancelled` and with no
`ReadyAt`: if a late confirmation arrives, it finds the row and prepares
nothing.

## The messaging tables (in all three databases)

Each database has its own copy of these two tables, in the schema
`Messaging`. [architecture.md](architecture.md#reliable-messages) explains
what they are for.

```mermaid
erDiagram
    OutboxMessages {
        uniqueidentifier Id PK "becomes the MessageId"
        varchar(100) Type "OrderCreated"
        varchar(32) OrderId "ORD-10001"
        nvarchar(max) Content "JSON"
        datetime2 OccurredAt
        datetime2 ProcessedAt "null while pending"
        int Attempts "failed ones"
        datetime2 NextAttemptAt "null before a failure"
        nvarchar(max) LastError
    }
    ProcessedMessages {
        uniqueidentifier MessageId PK
        varchar(100) Consumer PK "the queue"
        datetime2 ProcessedAt
    }
```

The key of `ProcessedMessages` includes the queue because the same message
may be read by more than one consumer, and each must handle it once.

## Indexes

Besides the primary keys, each index exists for a specific query or rule:

| Table | Index | What it is for |
|---|---|---|
| `Orders` | `CustomerId, IdempotencyKey` (unique) | Stops a duplicate order, even when two identical requests arrive at the same instant. |
| `Orders` | `CustomerId, CreatedAt DESC, Id DESC` | `GET /api/orders?customerId=`: a customer's orders are already in the order of the page. `Id` breaks ties between orders of the same instant. It serves both ways of paging, by number and by cursor (`Paging:Mode`). |
| `Orders` | `CreatedAt`, only where `Status = 'Pending'` | Finds the orders whose payment got no answer in time. |
| `OrderItems` | `OrderId, ProductId` (unique) | A product appears once per order. |
| `OrderItems` | `ProductId` | Supports the foreign key to `Products`. |
| `Payments` | `OrderId` (unique) | One payment per order. |
| `Shipments` | `OrderId` (unique) | One shipment per order. |
| `Shipments` | `ReadyAt`, only where `Status = 'Preparing'` | Finds the shipments ready to leave. |
| `OutboxMessages` | `OccurredAt`, only where `ProcessedAt IS NULL` | Finds the pending messages, oldest first. |
| `OutboxMessages` | `OrderId, OccurredAt`, only where `ProcessedAt IS NULL` | Tells whether an order has an earlier message still pending, which must be published first. |

**Filtered indexes.** The indexes with an "only where" contain just the rows
still waiting for something. Their queries run every few seconds, all day
long, and the indexes stay small however many orders were already shipped or
messages published.

**Clustered by time.** SQL Server stores a table in the order of its
clustered index, and a GUID would insert each new row somewhere in the
middle. The tables whose key contains a GUID (`Payments`, `Shipments`,
`OutboxMessages` and `ProcessedMessages`) are therefore clustered by date,
so new rows go to the end. `Orders` needs no such care: its numbers already
grow.

## Integrity

The domain checks the rules first, with clear error messages. The database
repeats the most important ones, so a bug in the code, or a script run by
hand, cannot break them.

| Rule | How the database enforces it |
|---|---|
| Stock never goes below zero | `CK_Products_StockQuantity` |
| No order line has a quantity of zero or less | `CK_OrderItems_Quantity` |
| An order line points to an order and a product that exist | Foreign keys. Deleting a product that has orders is refused. |
| A payment has a positive amount, and a reason only when rejected | `CK_Payments_Amount_Positive`, `CK_Payments_Reason` |
| A shipment has the dates of its status, and no others | `CK_Shipments_Status_Dates` |

**Transactions.** Each change is saved in a single transaction, with
everything that must be true together: the order, the stock and the
outbox message; or the inbox row, the payment and its answer.

**Two changes at the same time.** There are two techniques, because orders
and stock are contested in different ways:

- **`Orders` and `Shipments`** have a `rowversion`, a number SQL Server
  changes on every update. An update only succeeds if the number is still
  the one that was read; otherwise, someone else changed the row first, and
  nothing is saved. This is *optimistic concurrency*: no lock is held between
  reading and saving, and the rare conflict is answered with a 409 or, for a
  message, a retry.
- **`Products`** has a single number that many orders change at once, and
  with a `rowversion` most orders for a popular product would fail, even with
  plenty of stock. So the database does the arithmetic, in one statement:

  ```sql
  UPDATE [Catalog].[Products]
  SET [StockQuantity] = [StockQuantity] - @quantity
  WHERE [Id] = @id AND [StockQuantity] - @quantity >= 0;
  ```

  The orders for the same product wait for each other only at the end of the
  transaction. If no row is updated, the stock ran out, and the whole
  order is undone. The products of an order are always updated in the order
  of their ids, so two orders never wait for each other in a circle (a
  *deadlock*).

## Money and time

- **Money** is `decimal(18,2)`, exact to the cent. A `float` would
  introduce rounding errors.
- **Time** is always UTC. `Orders.CreatedAt` is a `datetimeoffset`, because
  it is returned to the client with its offset; the internal dates are
  `datetime2`.
