-- ============================================================================
-- Order timeline: what happened to one order, across the three services.
-- ============================================================================
-- When: you want to follow an order's saga after the fact, or find out why
-- an order ended in a given status.
-- What it does: only reads, and returns three results: the timeline, the
-- current status in each service, and the current stock of the order's
-- products. All times are in UTC.
-- What it does not show: messages waiting for a retry or in a dead-letter
-- queue. Those are in RabbitMQ, not in the databases.
--
-- How to run it: with any SQL Server client, connected to the server that
-- has the three databases. With sqlcmd, for example:
--   sqlcmd -S localhost,1433 -U sa -P <password> -C
--          -i scripts/order-timeline.sql
-- To choose the order, edit the number below (ORD-10001 is 10001), and run
-- the whole file.
-- ============================================================================

DECLARE @Number bigint = 10001;  -- the order to look at
DECLARE @OrderId nvarchar(50) = CONCAT(N'ORD-', @Number);

-- The order's events, from the outbox of each service.
WITH Events AS
(
    SELECT N'API' AS Service, Id, Type, OccurredAt, ProcessedAt
    FROM OrderManagement.Messaging.OutboxMessages
    WHERE OrderId = @OrderId
    UNION ALL
    SELECT N'Payment', Id, Type, OccurredAt, ProcessedAt
    FROM Payments.Messaging.OutboxMessages
    WHERE OrderId = @OrderId
    UNION ALL
    SELECT N'Warehouse', Id, Type, OccurredAt, ProcessedAt
    FROM Warehouse.Messaging.OutboxMessages
    WHERE OrderId = @OrderId
),
-- The messages each service has already consumed.
Consumed AS
(
    SELECT N'API' AS Service, MessageId, Consumer, ProcessedAt
    FROM OrderManagement.Messaging.ProcessedMessages
    UNION ALL
    SELECT N'Payment', MessageId, Consumer, ProcessedAt
    FROM Payments.Messaging.ProcessedMessages
    UNION ALL
    SELECT N'Warehouse', MessageId, Consumer, ProcessedAt
    FROM Warehouse.Messaging.ProcessedMessages
),
Timeline AS
(
    -- CreatedAt is read from the clock before the order is saved.
    SELECT
        CAST(CreatedAt AT TIME ZONE 'UTC' AS datetime2(3)) AS TimeUtc,
        N'API' AS Service,
        N'Order created (CreatedAt)' AS Step,
        CONCAT(CustomerId, N', total ', TotalAmount) AS Detail
    FROM OrderManagement.Sales.Orders
    WHERE Id = @Number
    UNION ALL
    SELECT CAST(OccurredAt AS datetime2(3)), Service,
        N'Event written to the outbox', Type
    FROM Events
    UNION ALL
    SELECT CAST(ProcessedAt AS datetime2(3)), Service,
        N'Event published to RabbitMQ', Type
    FROM Events
    WHERE ProcessedAt IS NOT NULL
    UNION ALL
    SELECT CAST(c.ProcessedAt AS datetime2(3)), c.Service,
        N'Message consumed', CONCAT(e.Type, N' (', c.Consumer, N')')
    FROM Consumed AS c
    INNER JOIN Events AS e ON e.Id = c.MessageId
    UNION ALL
    SELECT CAST(ProcessedAt AS datetime2(3)), N'Payment',
        N'Payment processed', CONCAT(Status, N', amount ', Amount)
    FROM Payments.Payments.Payments
    WHERE OrderId = @OrderId
    UNION ALL
    -- One row for each date the shipment has.
    SELECT CAST(d.TimeUtc AS datetime2(3)), N'Warehouse', d.Step, NULL
    FROM Warehouse.Shipping.Shipments AS s
    CROSS APPLY
    (
        VALUES
            (s.CreatedAt, N'Shipment registered'),
            (s.ReadyAt, N'Shipment ready'),
            (s.ShippedAt, N'Shipment sent'),
            (s.CancelledAt, N'Shipment cancelled')
    ) AS d (TimeUtc, Step)
    WHERE s.OrderId = @OrderId AND d.TimeUtc IS NOT NULL
)
SELECT TimeUtc, Service, Step, Detail
FROM Timeline
ORDER BY TimeUtc;

-- The current status in each service.
SELECT N'Order' AS Item, Status
FROM OrderManagement.Sales.Orders
WHERE Id = @Number
UNION ALL
SELECT N'Payment', Status
FROM Payments.Payments.Payments
WHERE OrderId = @OrderId
UNION ALL
SELECT N'Shipment', Status
FROM Warehouse.Shipping.Shipments
WHERE OrderId = @OrderId;

-- The current stock of the order's products.
SELECT i.ProductId, i.Quantity AS OrderedQuantity, p.StockQuantity
FROM OrderManagement.Sales.OrderItems AS i
INNER JOIN OrderManagement.Catalog.Products AS p ON p.Id = i.ProductId
WHERE i.OrderId = @Number
ORDER BY i.LineNumber;
