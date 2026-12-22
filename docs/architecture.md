# Architecture

How the solution is built, from the outside in: the three services, the
layers of the orders service, and how a message travels between services
without being lost or applied twice. The reasons behind the main choices,
with the alternatives, are in [decisions.md](decisions.md); the tables are
in [database.md](database.md).

## The three services

```mermaid
flowchart LR
    client([Client]) -->|"HTTP + JWT"| api

    api["Orders API<br/>src/Api"]
    payment["Payment service<br/>src/PaymentService"]
    warehouse["Warehouse service<br/>src/WarehouseService"]
    broker{{"RabbitMQ"}}

    api <-->|messages| broker
    payment <-->|messages| broker
    warehouse <-->|messages| broker

    api --- ordersDb[("OrderManagement")]
    payment --- paymentsDb[("Payments")]
    warehouse --- warehouseDb[("Warehouse")]
```

| Service | What it does | Reads | Publishes |
|---|---|---|---|
| Orders API | Everything the assessment asks for: places, reads and cancels orders, and keeps the products and their stock. | `payment.approved`, `payment.rejected`, `order.shipped` | `order.created`, `order.confirmed`, `order.cancelled` |
| Payment | Charges each order, with a simulated provider. | `order.created` | `payment.approved`, `payment.rejected` |
| Warehouse | Prepares and ships each confirmed order (simulated). | `order.confirmed`, `order.cancelled` | `order.shipped` |

Each service is a process of its own, with a database of its own. They
never call each other over HTTP and share no code: they only exchange
messages. A service that is down delays its part of the work, and the
others keep going. The API, for example, still accepts orders while the
payment service is stopped; those orders wait as Pending, and are cancelled
only if no answer comes within three minutes.

Payment and Warehouse are single projects, without layers, because they
have little logic to organize. The next sections are about the orders
service, where the business rules are.

## The layers of the orders service

The orders service follows Clean Architecture: the business rules are at
the center and know nothing about the database, the web or RabbitMQ. The
arrows are the project references: the outer layers know the inner ones,
never the other way around.

```mermaid
flowchart TD
    api["Api<br/>controllers, JWT, ProblemDetails, Swagger"]
    contracts["Contracts<br/>JSON requests and responses"]
    infrastructure["Infrastructure<br/>EF Core, outbox, RabbitMQ"]
    application["Application<br/>use cases, validation, interfaces"]
    domain["Domain<br/>Order, Product, business rules"]

    api --> contracts
    api --> application
    api --> infrastructure
    infrastructure --> application
    application --> domain
```

| Layer | Responsibility |
|---|---|
| **Domain** | The rules: an order needs at least one item, its total comes from the products' prices, its stock is reserved, and only some statuses can be cancelled. References no package and no other project. |
| **Application** | The use cases, one handler each. Declares the interfaces it needs (`IOrderRepository`, `IUnitOfWork`...) without knowing who implements them. |
| **Infrastructure** | Implements those interfaces with EF Core and SQL Server, and runs the messaging. |
| **Contracts** | The shape of the JSON the clients see, separate from the domain, so an internal change does not break them. |
| **Api** | Turns HTTP into commands and queries, and their results into status codes. References Infrastructure only to register it at startup. |

**What it gains.** The rules are tested without a database or a web
server, in milliseconds. Replacing SQL Server or RabbitMQ changes only
Infrastructure.

**What keeps it that way.** The tests in `tests/Architecture.Tests` read
the compiled assemblies and fail if a layer uses something it should not
(EF Core in the Domain, for example), or if the payment or the warehouse
service depends on another service.

**Two models for each table.** EF Core maps plain classes
(`OrderDataModel`), not the domain's `Order`; a mapper converts between the
two. EF Core could map `Order` directly, with private setters and
constructors, and that would be simpler. Kept apart, each model changes
without dragging the other along: the idempotency key and the row version,
for example, exist only in the database model. The cost is the mapper: a
new column has to be added to it as well.

## CQRS: commands and queries apart

A *command* changes something (place an order); a *query* only reads
(list the orders). CQRS gives each kind its own path:

| | Command | Query |
|---|---|---|
| Example | `PlaceOrderCommand` | `GetCustomerOrdersQuery` |
| Goes through | The domain's `Order` and `Product`, with every rule | Straight from the tables to a DTO |
| Loads | The whole order and its products, tracked by EF | Only what the answer needs, untracked |
| Saves | Once, in one transaction | Never |

Both paths go through the same pipeline before they reach the handler:

```text
Controller or message consumer
└─ LoggingDecorator        logs the time and, on failure, the error codes
   └─ ValidationDecorator  invalid input? returns the errors and stops
      └─ Handler           does the work
```

A decorator is a class that wraps another one with the same interface, so
logging and validation are written once and no handler repeats them. There
is no MediatR: the registration in `src/Application/DependencyInjection.cs`
finds the handlers and wraps them.

Handlers return a `Result`, not exceptions, for what is expected to go
wrong (no stock, order not found). Each error has a stable code, such as
`Product.InsufficientStock`, and the API turns it into a status code.
Exceptions are left for the unexpected, and become a 500 with no internal
detail.

**When CQRS is worth it.** When reading and writing have different needs.
Here, writing has rules and concurrency, while listing needs a fast page
from an index. In a simple CRUD, where what is saved is what is read, it
would only add classes.

**What was left out.** The two sides share one database. Separate read and
write databases would scale the reads on their own, but the reads would
lag behind the writes, and nothing here justifies that cost.

## SOLID and dependency injection

SOLID is a set of five principles for code that is easy to change. Where
each one shows up here:

| Principle | In this solution |
|---|---|
| **S**ingle responsibility: a class has one reason to change. | Each use case has its own handler. Logging and validation are not in the handlers, but in the decorators. |
| **O**pen/closed: new behavior comes from new code, not from changing what works. | A new use case is a new handler, which the registration finds on its own. A new step for every use case is a new decorator. The existing handlers do not change. |
| **L**iskov substitution: any implementation of an interface can take the place of another. | The controller asks for an `IRequestHandler` and works the same with the handler, with the decorators around it, or with the fake one that a test provides. |
| **I**nterface segregation: nobody depends on methods they do not use. | Reading and writing have separate interfaces. The query handlers receive only `IOrderQueries`, which cannot change an order. |
| **D**ependency inversion: the business code does not depend on the technology. | The Application declares `IOrderRepository`, and Infrastructure implements it. The project reference points inwards. |

**Dependency injection** is what connects the pieces: a class receives what
it needs, instead of creating it. `PlaceOrderCommandHandler` asks for an
`IOrderRepository` and does not know that SQL Server is behind it. Each
layer registers its own classes, in its `DependencyInjection.cs`, and
`Program.cs` only calls the three registrations.

How long each object lives also matters:

- **One per request (*scoped*):** the EF Core `DbContext`, the repositories
  and the unit of work. All of them share the same `DbContext`, which is why
  the order, the stock and the outbox message are saved in one transaction.
- **One for the whole application (*singleton*):** the RabbitMQ connection
  and the clock, which keep nothing about a request.
- **The background workers** live as long as the application, so they cannot
  hold a `DbContext`. They open a new scope for each piece of work, such as
  a message, as if it were a request.

## From request to response: placing an order

What happens in `POST /api/orders`:

1. The API checks the token. The customer is the token's `sub`; a different
   `customerId` in the body is a 403.
2. The decorators log the request and validate it.
3. The handler looks for an order with the same `Idempotency-Key`. If the
   request is the same, it returns that order (200); if it is not, a 422.
4. It loads the products, and `Order.Place` checks the stock, reserves it
   and calculates the total.
5. One transaction saves the order, the new stock and the `OrderCreated`
   message. All of them, or none.
6. The API answers 201. The payment has not happened yet: the order is
   Pending, and the saga takes over.

Two requests can still collide at step 5. The database decides, and a
request that loses saves nothing:

- **The same request, sent twice:** the unique index on the customer and
  the key lets only one order in, and the other request returns that same
  order.
- **Two orders for the last units:** the stock is subtracted in the
  database, and only if there is enough at that moment. If there is stock for
  both, both succeed. If not, the second one gets a 409
  `Concurrency.Conflict`; sent again with the same key, it finds out that
  there is no stock.

## The order saga

An order involves three databases, and no transaction covers all three. A
*saga* replaces it with a sequence of local transactions: each service does
its part, saves it, and publishes the message that starts the next one.

```mermaid
sequenceDiagram
    actor Customer
    participant Orders
    participant Payment
    participant Warehouse

    Customer->>Orders: POST /api/orders
    Note over Orders: Reserves the stock<br/>Pending
    Orders-->>Customer: 201 Created
    Orders-)Payment: order.created
    Note over Payment: Charges the order

    alt payment approved
        Payment-)Orders: payment.approved
        Note over Orders: Confirmed
        Orders-)Warehouse: order.confirmed
        Note over Warehouse: Prepares for 15 seconds
        Warehouse-)Orders: order.shipped
        Note over Orders: Shipped
    else payment rejected
        Payment-)Orders: payment.rejected
        Note over Orders: Gives the stock back<br/>PaymentRejected
    else no answer within 3 minutes
        Note over Orders: Gives the stock back<br/>Cancelled
        Orders-)Warehouse: order.cancelled
    end
```

The statuses, and what moves an order from one to another:

```mermaid
stateDiagram-v2
    [*] --> Pending: order placed
    Pending --> Confirmed: payment approved
    Pending --> PaymentRejected: payment rejected
    Pending --> Cancelled: customer cancels,<br/>or no payment answer in time
    Confirmed --> Shipped: goods left
    Confirmed --> Cancelled: customer cancels
    Shipped --> [*]
    PaymentRejected --> [*]
    Cancelled --> [*]
```

- **Undoing a step.** The stock was reserved in a transaction that is
  already committed, so it cannot be rolled back. When the payment is
  rejected, a new transaction gives the stock back. This is called a
  *compensation*.
- **No order waits forever.** If the payment service never answers, the
  order would hold its stock with nobody to buy it. A background worker
  cancels the orders still Pending after `PaymentDeadline:Timeout` (three
  minutes, in `appsettings.json`). The time is short, to be easy to see in a
  demonstration, but longer than all the payment attempts together.
- **Nobody coordinates.** Each service reacts to the messages it cares
  about (*choreography*). With three services and five steps, the flow is
  still easy to follow. With many more, a central coordinator
  (*orchestration*) would make it clearer.
- **Messages can cross.** A customer may cancel while the payment is being
  processed. Each change accepts only the statuses it expects, so a late
  message never moves an order backwards: it is refused, and logged with
  what a person should do (a refund, a return).
- **A cancel also reaches the warehouse,** through `order.cancelled`. A
  shipment still being prepared stops there.

## Reliable messages

Two things can go wrong between services: a message that never arrives, and
one that arrives twice. The outbox handles the first, the inbox the second.

```mermaid
flowchart LR
    subgraph sender["Service that publishes"]
        change["Change +<br/>OutboxMessages row<br/>(one transaction)"]
        relay["Outbox relay<br/>(every second)"]
        change --> relay
    end

    exchange{{"Exchange"}}
    queue[["Consumer's queue"]]

    subgraph receiver["Service that consumes"]
        handler["ProcessedMessages row<br/>+ change<br/>(one transaction)"]
    end

    relay -->|"publish, wait<br/>for the confirm"| exchange
    exchange --> queue
    queue --> handler
    handler -.->|"ack after<br/>the commit"| queue
```

**Outbox: no message is lost.** Saving an order and publishing its message
are two operations, and the service may stop between them. So the message is
saved as a row, in the same transaction as the order. A background worker
(the *relay*) publishes the pending rows, oldest first, and marks each one
only after RabbitMQ confirms it stored the message.

A message that cannot be published is tried again later, with a growing
wait (5 to 30 seconds). Until then, only the next messages of **the same
order** wait behind it, so a cancel never overtakes its confirmation. The
other orders go on as usual.

**Inbox: no message is applied twice.** If the relay stops after publishing
and before marking, it publishes the message again. The consumer therefore
saves the id of each message in the same transaction as the change it
makes. When an id is already there, the message is ignored.

**Retries: a failure is not the end.** What happens depends on the error:

```mermaid
flowchart LR
    queue[["orders.payment-approved"]] --> attempt{"Handled?"}
    attempt -->|yes| ack["Ack"]
    attempt -->|"no: may work later"| retry[["Wait queues<br/>.retry.1: 5 s<br/>.retry.2: 30 s<br/>.retry.3: 2 min"]]
    retry -->|"time is up"| queue
    attempt -->|"no: can never work,<br/>or the retries ran out"| dlq[["Dead-letter queue<br/>.dlq"]]
```

- **May work later** (the database is down, two changes collided): the
  message waits and comes back, three times at most, with a longer wait each
  time.
- **Can never work** (invalid JSON, an order that does not exist): it goes
  straight to the dead-letter queue, with the error in the `x-error` header.
  The queue keeps it until someone looks at it.
- **Someone is told.** Each service checks its dead-letter queues every 10
  seconds and, when a message arrives in one, writes a `Critical` log that
  starts with `ALERT`. In production, the log platform would turn it into a
  notification for whoever is on call.

## Security

The orders API is the only service that clients call. The payment service has
only the endpoints that control its simulation, available only in
Development, and the warehouse service has none.

| Risk | Protection |
|---|---|
| Someone calls the API without signing in. | Every endpoint requires a valid token, even one that a developer forgets to mark: only `[AllowAnonymous]` opens an endpoint. The only open ones are the token endpoint, the OpenAPI document and Swagger UI, all available only in Development. |
| Someone forges a token. | The API checks the signature, the issuer, the audience and the expiration. It accepts only the algorithm it uses (HMAC-SHA256), so a token without a signature is refused. |
| A customer reads or cancels someone else's order. | The customer always comes from the token; a different `customerId` in the body or in the URL is a 403. Someone else's order is a 404, so the answer does not even confirm that it exists. |
| The client sends its own price. | The request has no price. The total is calculated from the products in the database. |
| An error reveals how the system works inside. | An unexpected error is always the same 500, with an id that finds the details in the logs. An integration test checks it. |
| SQL injection: text from the client runs as SQL. | EF Core sends the values as parameters. No SQL is built from what the client sends. |
| A huge request holds the stock or the server. | An order has at most 100 items, with 1,000 units of each, and a page has at most 100 orders. Kestrel, the web server, refuses a body above 64 KB (413) before it takes up memory. |
| The responses tell an attacker which server to study. | The orders API does not send the `Server: Kestrel` header. |
| A password leaks through the repository. | The repository has only the passwords of the local environment. Outside Development, the API does not start without a signing key of its own (see "Configuration" in the [README](../README.md#configuration)). |
| Someone takes control of a container. | The three services run as a user without administrator privileges, which limits the damage. |

**What production still needs:**

- **HTTPS.** Locally, the API answers over plain HTTP. In production, a
  gateway or a load balancer in front of it would provide HTTPS. Without it,
  a token could be read on the way.
- **An identity provider,** to sign customers in and issue the tokens (see
  "Assumptions" in [decisions.md](decisions.md#assumptions)).
- **A database user for each service,** with access only to its own
  database. Locally, all of them use the administrator, `sa`.
- **A rate limit** (see "Known limitations" in
  [decisions.md](decisions.md#known-limitations)).

## Tests on the real web server

ASP.NET Core integration tests usually run on the *TestServer*, which
replaces the web server and works in memory. It is fast, and most of our API
tests use it. But no HTTP travels through a network, and the limits of
**Kestrel**, the web server that runs in production, are ignored. A whole
class of problems can therefore never show up in those tests.

So we also tested the API on Kestrel, and that is how we found a problem that
the other tests could not show: a body that was too large, or malformed
HTTP, was answered with a 500, as if the API were broken. The mistake is the
client's. Now the answer is a 413 or a 400, with its error code, and the log
has a warning instead of an error.

`KestrelTests` keeps it that way. It starts the same API on Kestrel, on a
real port, and checks that:

| Case | Expected answer |
|---|---|
| A body declares a size above the limit | 413 `Request.TooLarge` |
| A body sent in chunks, with no declared size, grows past the limit | 413 `Request.TooLarge` |
| The HTTP of the body is malformed | 400 `Request.Invalid` |
| The largest order allowed, with 100 items | 201: the limit does not get in the way of a real order |
| Any response | No `Server` header |

Two of these requests are invalid on purpose, and .NET's `HttpClient` only
sends valid ones. The tests write them byte by byte, on a TCP connection.

## Where to find it in the code

| Topic | Where |
|---|---|
| The business rules and the saga's overview | `src/Domain/OrderAggregate/Order.cs` |
| Placing an order, with idempotency | `src/Application/Orders/Commands/PlaceOrder/` |
| The decorators | `src/Application/Common/Decorators/` |
| One transaction for the order, the stock and the message | `src/Infrastructure/Persistence/UnitOfWork.cs` |
| Which class implements each interface | `src/Infrastructure/DependencyInjection.cs` |
| The authentication | `src/Api/DependencyInjection.cs` |
| The unexpected errors | `src/Api/Common/Errors/GlobalExceptionHandler.cs` |
| The limits of the web server | `src/Api/Program.cs` |
| The outbox relay | `src/Infrastructure/Outbox/OutboxMessagePublisherWorker.cs` |
| The inbox, retries and dead letters | `src/Infrastructure/Messaging/MessageConsumerHost.cs` |
| The dead-letter alert | `src/Infrastructure/Messaging/DeadLetterMonitor.cs` |
| The payment deadline | `src/Infrastructure/PaymentDeadline/PaymentDeadlineWorker.cs` |
| Exchanges and queues | `src/Infrastructure/Messaging/MessagingTopology.cs` |
| The preparation and the shipping | `src/WarehouseService/Shipments/` |
| The simulated payment provider | `src/PaymentService/Simulation/` |
