# Design decisions

Choices that shaped the solution, with the options that were considered and
why one was picked. Each entry says what would change if the choice were
revisited.

## Initial products and restocking

**Context.** The assessment asks for no endpoint to add products. Without
products, no order can be placed.

**Decision.** A migration (`SeedProducts`) creates five products with 100
units each. PROD-001 and PROD-002 cost 50.00, so the assessment's example
request returns exactly the example response (a total of 150.00).

**Why a migration.** The same command that creates the tables creates the
products: nobody has to run SQL by hand to get started.

**When manual tests use up the stock.** `scripts/restock.sql` adds units to
every product (or to one product) without recreating the database.

- **Why it adds, instead of setting a value:** it can never lower the stock,
  whatever the stock was before.
- **Why it is safe while the API is running:** the update changes each
  row's `rowversion`, so an order that read the old stock fails with a 409
  and the code `Concurrency.Conflict`, instead of overwriting the new stock.
  The code tells the caller it may retry with the same `Idempotency-Key`,
  with no risk of a duplicate order.
- **Why a script, and not an endpoint:** a restock endpoint would be a
  feature the assessment does not ask for, and it would need
  administrator authorization. The script stays outside the API.
- **How it stays correct:** an integration test runs the script file
  itself against a migrated database, so a schema change that breaks it
  fails the tests.

The two 409 answers of order creation have different codes, so the caller
knows whether a retry can help:

| Code | When | Retry? |
|---|---|---|
| `Concurrency.Conflict` | Another request changed the stock between the read and the save. Nothing was saved. | Yes, with the same `Idempotency-Key`. If the first attempt did save, the retry returns that same order. |
| `Product.InsufficientStock` | There is not enough stock. | No: it fails the same way until someone restocks. |

## RabbitMQ.Client directly, without MassTransit

**Context.** MassTransit is the most widely used messaging library in .NET.
It ships an outbox, an inbox, retries and state machines for sagas.

**Decision.** The services use `RabbitMQ.Client` directly, with their own
outbox, inbox, manual acknowledgement after the commit, retries and a
dead-letter queue.

**Why.**

- **The license:** since version 9, MassTransit requires a commercial
  license, and support for version 8 ends on 2026-12-31. Starting a project
  today on v8 would mean starting on an unsupported version; starting on v9
  would add a cost this project does not justify.
- **The mechanism is visible:** the outbox, the inbox, the acknowledgement
  after the commit, the retries and the dead-letter queue are a few small
  classes. A reader sees how each guarantee is obtained, instead of trusting
  a configuration.

**The cost.** More code of our own to maintain. Features MassTransit would
provide ready-made (such as scheduled redelivery and per-message
observability) are simpler here, or left out.

**When to revisit.** In a real product with more services and messages, a
MassTransit license, or an alternative (Wolverine, MIT-licensed, or
NServiceBus, commercial), pays for itself in code nobody has to write.
