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

## RabbitMQ: how messages travel between the services

**Context.** Orders, Payment and Warehouse talk through messages: an order
is created, its payment is approved or rejected, it is shipped. Each
service has its own database, so no transaction spans two of them.

**Why RabbitMQ, and not Kafka or Azure Service Bus.** All three offer what
this project needs: durable queues, acknowledgements, retries and dead
letters.

- **RabbitMQ** runs in a container, so whoever evaluates the project starts
  everything with one command.
- **Kafka** is an event log, built for replaying history and for very high
  volumes. Here it would add operational weight with nothing to gain.
- **Azure Service Bus** would be the natural choice on Azure. Moving to it
  later changes only the publisher and the consumers: the domain and the
  Application know nothing about the broker.

**The cost of RabbitMQ.** One more container (in production, a few more
pods) to run and monitor. It is an acceptable price.

**Topology.**

- Each service that publishes has its own *topic* exchange: `orders`,
  `payments` and `warehouse`. The routing key is the message type, for
  example `order.created`.
- Each consumer has its own durable queue (for example,
  `payment.order-created`), bound only to the keys it cares about. A
  stopped consumer delays no one else, and a new service subscribes without
  any change to the publisher.

**Publishing without losing a message (outbox).**

- **Why:** saving the order and publishing the message are two operations.
  If the API stops between them, the message is lost.
- **How:** the message is saved in the `OutboxMessages` table, in the same
  transaction as the order. A background worker reads the pending ones,
  publishes them with *publisher confirms* (the broker acknowledges that it
  stored the message), and only then sets `ProcessedAt`.
- **What happens if it stops after publishing and before marking:** the
  message is published again. Delivery is therefore *at least once*, and
  every consumer must tolerate duplicates.

**Consuming without processing twice (inbox).**

- **How:** the consumer saves the message's `MessageId` in the
  `ProcessedMessages` table, in the same transaction as its change to the
  order. Only after the commit does it send the *ack* (telling the broker
  the message can be deleted).
- **A repeated message** is already in the inbox: the consumer sends the
  ack and ignores it.

**Failures.**

- **A transient error** (the database is down, a `Concurrency.Conflict`):
  the message goes to a wait queue with a TTL and comes back after a
  growing delay (5 s, 30 s, 2 min). After three attempts, it goes to the
  dead-letter queue (`.dlq`) for someone to investigate.
- **A message that can never succeed** (invalid JSON, an order that does
  not exist): it goes straight to the dead-letter queue, with no retries.

**Contracts without a shared library.** Each service declares the records
of the messages it publishes and consumes, as camelCase JSON. A shared
library would couple the services' deployments and hide code that nobody
checks when it changes.

**When to revisit.** When the hand-written retries, outbox and inbox become
a maintenance burden, a framework (MassTransit, Wolverine,
NServiceBus) takes their place, as the entry above explains.

## Order lifecycle: why Shipped is the non-cancellable state

**Context.** The assessment asks that an order not be cancelled "after
reaching a non-cancellable state", without saying which state that is.

**Decision.** An order starts as Pending, with its stock already reserved.
An approved payment takes it to Confirmed, and the shipment to Shipped. The
customer can cancel while the order is Pending or Confirmed.

**Why Shipped.** Before that, the goods have not left: cancelling only gives
the stock back. After Shipped, cancelling is no longer a change of status
but a return, a different process, with transport and inspection. That is
why Shipped is final, as are Cancelled and PaymentRejected.

**Races.** The customer and the services act at the same time, so a
message may arrive for an order that has already changed:

- a payment approved for an order already cancelled;
- a shipment of a cancelled order.

Neither breaks anything: the order stays as it is, and the log warns that
the payment must be refunded or the goods collected.

## The payment and warehouse services

**Context.** The assessment asks for asynchronous processing, but does not
say what happens after an order is created.

**Decision.** The payment and warehouse services close the saga. Each one
is a separate microservice, as the orders service is:

- its own process, deployed and scaled on its own;
- its own database, which no other service reads;
- no shared code: each keeps its own copy of the messages it reads and
  writes;
- it talks to the others only through RabbitMQ messages, never over HTTP.

**Why in one repository.** Only so the whole solution can be read, run and
evaluated in one place. No project of one service references a project of
another, and an architecture test fails if one ever does. Moving a
service to a repository of its own would change no code.

**Running them together.** In VS Code, F5 with "All services" selected
(`.vscode/launch.json`) starts SQL Server and RabbitMQ in Docker
(`compose.yaml`) and the three services in the debugger, with breakpoints
in each.

**Why the payment service is simulated.** There is no real provider. What
matters is showing its three outcomes: approved, rejected, and a provider
that is down.

**Why it has no layers.** It is a single project: one consumer, one table
and two control endpoints, available only in Development. Layers there
would add files without separating anything.

**Why the warehouse service is simulated too.** There is no physical stock
and no carrier. What matters is the preparation time: during those 15
seconds, the customer can still cancel, and the shipment stops. It is a
worker, with no HTTP endpoint, because nobody calls it: it only reacts to
messages.

**Confirmation and cancel through different queues.** Each message has its
own queue, so a cancel may arrive before the confirmation of the same
order. The warehouse records a shipment that is already cancelled, and the
late confirmation prepares nothing. If both try to create the shipment at
the same time, the loser goes back through the retry queue instead of
being dropped.

**When to revisit.** If either service became real (a payment provider
with refunds and chargebacks, a warehouse with real stock and carriers), it
would get layers, like the orders service.
