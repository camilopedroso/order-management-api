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
- **Why it is safe while the API is running:** the API also adds to and
  subtracts from the current stock, instead of saving a value it read
  before, so neither one erases the other's change.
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
| `Concurrency.Conflict` | Other orders took the last units between the read and the save. Nothing was saved. | Yes, with the same `Idempotency-Key`. The retry creates the order if units came back, or gets `Product.InsufficientStock` if not. No duplicate is possible. |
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
- **What happens if a message cannot be published** (no queue is bound to
  its key yet, for example): it is tried again after a growing wait (5 to 30
  seconds), and only the next messages of the same order wait behind it.
  The order of the messages matters within one order; between two orders, it
  does not, so one stuck message never stops the others.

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
  growing delay (5 s, 30 s, 2 min). After three retries, it goes to the
  dead-letter queue (`.dlq`) for someone to investigate.
- **A message that can never succeed** (invalid JSON, an order that does
  not exist): it goes straight to the dead-letter queue, with no retries.
- **Someone has to know:** each service watches its own dead-letter queues
  and writes a `Critical` log, starting with `ALERT`, when a message arrives
  in one.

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

**When no payment answer arrives.** The order would stay Pending forever,
holding its stock. After three minutes (`PaymentDeadline:Timeout`), the API
cancels it and gives the stock back. The time must be longer than all the
payment attempts together (about 2 min 35 s), or orders that could still be
paid would be cancelled.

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

**Why the provider receives the order id as an idempotency key.** The charge
happens outside our database, so no transaction covers it. If the service
stops after the charge and before saving it, the message comes back, and the
order would be charged twice. With the key, the provider recognizes the
repeated charge and returns the first answer. It is the same protection our
own API offers its clients, and the inbox gives the consumers.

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

## Paging: page numbers by default, a cursor for large volumes

**Context.** The assessment asks for
`GET /api/orders?customerId=&page=&pageSize=`, that is, paging by number.

**Decision.** That is the default. A setting, `Paging:Mode` in
`src/Api/appsettings.json`, changes it to a cursor, which is our suggestion
for a large volume of data.

**The problem with page numbers.** They become an `OFFSET` in SQL: to reach
page 5,000, the database reads and discards the 4,999 pages before it. It
also counts the whole list at every request, to return the total. And if a
new order arrives while the client is paging, it pushes the others down, and
one of them shows up on two pages.

**How the cursor solves it.** Each page returns a `nextCursor`, a text that
marks the last order sent. The next request sends it back, and the index
takes the database straight to the order that follows.

Measured with 200,000 orders of one customer, 20 per page, on a development
machine (approximate times):

| Mode | Page 1 | Page 5,000 |
|---|---|---|
| `Offset` | 48 ms | 407 ms |
| `Cursor` | 9 ms | 10 ms |

**The cost of the cursor.** It only offers "next page": there is no jump to
a page, and no total. That is why both exist, and why the choice is a
setting.

## Assumptions

The assessment leaves some points open. This is what we assumed for each one:

| Open point | What we assumed |
|---|---|
| How to recognize a repeated request | By the `Idempotency-Key` header, which is required: without it, the API answers 400. The assessment's example does not have this header. Comparing only the content would not be enough, because a customer may really want two identical orders. |
| Who the customer is | The `sub` of the JWT access token. The `customerId` in the body or in the URL must be the same; otherwise, the answer is a 403. |
| Where the token comes from | From an identity provider. In real life, it would be a separate service (Microsoft Entra ID, Auth0 or Keycloak, for example), with the users, their passwords and the sign-in; this API would only check the tokens it issues. Here, `POST /api/dev/token` stands in for it, only in Development. |
| When the stock is reserved | When the order is created, before the payment, so two customers never pay for the same last unit. |
| How late an order can be cancelled | Until it is shipped (see "Order lifecycle", above). |
| How long an order waits for its payment | Three minutes; then it is cancelled, and its stock goes back. A short time, so it can be seen in a demonstration (`PaymentDeadline:Timeout`). |
| The same product in two items | The quantities are added up in a single item. |
| A product that does not exist | A 400, not a 404: the URL exists; the mistake is in the body. |
| The size of an order | At most 100 items, and 1,000 units of each, so that a typo or an attack cannot reserve the whole stock. |
| Currency | A single one. The amounts carry no currency. |
| Products and customers | No endpoints for them. The products come from a migration, and a customer is only the id in the token. |

## Known limitations

This is a test project with a short deadline, and we chose to leave some
things out of its scope. None of them affects what the assessment asks for.
In a real product, each one would have to be solved, and the last column
says how.

**Payment and shipping.** The assessment does not ask for a payment. We
added a simulated one to close the saga, and it is incomplete: **it never
gives money back.**

| Limitation | Consequence | What we would do |
|---|---|---|
| Cancelling an order that is already paid does not refund it. | The order becomes Cancelled and its stock goes back, but the payment stays Approved. | The payment service would read `order.cancelled` and ask the provider for a refund. |
| A payment approved after its order was cancelled, by the customer or by the deadline, is not refunded either. | The order stays Cancelled, and the log warns that the payment must be refunded. Someone has to read it. | The same consumer would solve it. |
| A shipment of an order that was cancelled at the last moment is only logged. | Someone has to arrange the return of the goods. | Publish a message that starts the return. |

**Orders and stock.**

| Limitation | Consequence | What we would do |
|---|---|---|
| The unit of work is coupled to the products: it knows how their stock is saved (`src/Infrastructure/Persistence/UnitOfWork.cs`). | The business rules stay in the domain, but another aggregate with its own way of being saved would mean changing this class. | A class of its own to save the stock, called in the same transaction. It would be an item in the backlog. |
| Two identical requests, sent at the same instant, compete for the last units. | One creates the order, and the other may get a 409 `Product.InsufficientStock` instead of that order. No duplicate is created, and sending the request again with the same key returns the order. | Look for the key once more before answering that there is not enough stock. |

**Messages.**

| Limitation | Consequence | What we would do |
|---|---|---|
| The outbox and inbox tables only grow. | Finding the pending messages stays fast, because its indexes contain only them, but the tables take up more and more space. | A periodic job that deletes the rows processed more than a few days ago. The inbox must keep an id for as long as its message could still be delivered again. |
| A message in a dead-letter queue is not sent again automatically. | The alert calls someone, who fixes the cause and moves the message back by hand. | A command, or a small screen, to send the messages back to their queue. |

**Performance and operation.**

| Limitation | Consequence | What we would do |
|---|---|---|
| Paging by number is slow on distant pages. | See "Paging", above. | Change `Paging:Mode` to `Cursor`. |
| There is no rate limit. | A single client can overload the API. | ASP.NET Core's rate limiter, or one in an API gateway. |
| There are no health checks, metrics or tracing. | An orchestrator such as Kubernetes cannot tell whether a service is healthy, and following an order across the three services means searching three logs. | ASP.NET Core's health checks, and OpenTelemetry for metrics and tracing. |
