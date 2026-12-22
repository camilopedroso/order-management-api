# Order Management API

A REST API to place, read, list and cancel orders, built with .NET 10,
ASP.NET Core, Entity Framework Core and SQL Server.

After an order is placed, two other services take over: one charges the
payment and the other ships the goods. Both are simulated, and the three
services talk only through messages, with RabbitMQ.

## Run it

You only need **Docker** (Docker Desktop on Windows or Mac), open and
running. The .NET SDK is not necessary.

1. Open a terminal in the folder of the repository, the one with
   `compose.yaml`.
2. Run:

   ```bash
   docker compose up --build
   ```

   The first time takes a few minutes, because it downloads SQL Server,
   RabbitMQ and .NET. This terminal stays busy, showing the logs of all the
   services.
3. When a line of `api-1` shows `Now listening on: http://[::]:8080`, open
   http://localhost:5080/swagger in the browser. The page is Swagger UI, which
   lists the endpoints and lets you call them.

Nothing else has to be prepared: each service creates its own database, and
the API adds five products, with 100 units each.

The ports 1433, 5080, 5081, 5672 and 15672 must be free. If one is taken (by
a SQL Server installed on the machine, for example), Docker says so when it
starts.

**To stop:** press Ctrl+C in that terminal. The data stays for the next time.
To erase it too, run `docker compose down -v`.

## Try it

This places the order of the assessment's example, in Swagger UI.

**1. Get a token.** The API needs to know who the customer is.

- Click **POST /api/dev/token**, and then **Try it out**, on the right.
- In the *Request body*, replace the text with:

  ```json
  { "customerId": "CUST-1001" }
  ```

- Click **Execute**. Below, under *Server response*, the code is 200. Copy
  the value of `accessToken`, without the quotes.

**2. Use the token.**

- At the top of the page, click **Authorize**.
- Paste the token into the *Value* field, click **Authorize** and then
  **Close**. Every request now sends it, for one hour.

**3. Place the order.**

- Click **POST /api/orders**, and then **Try it out**.
- In *Idempotency-Key*, type any text, such as `my-first-order`. It identifies
  this order, so that sending the request twice does not create two.
- Replace the *Request body* with:

  ```json
  {
    "customerId": "CUST-1001",
    "items": [
      { "productId": "PROD-001", "quantity": 2 },
      { "productId": "PROD-002", "quantity": 1 }
    ]
  }
  ```

- Click **Execute**. The code is 201, and the order is `ORD-10001`, with the
  status `Pending` and a total of 150.
- Click **Execute** again. The code is now 200, with the same order: no
  second one was created.

**4. Watch it move.**

- Click **GET /api/orders/{id}**, and then **Try it out**.
- Type `ORD-10001` in *id* and click **Execute**. The status is no longer
  `Pending`. It becomes `Confirmed` when the payment service charges the
  order, about two seconds after it is placed, and `Shipped` when the
  warehouse ships it, about 15 seconds later. If it is still `Confirmed`,
  click **Execute** again after a few seconds.

**More cases.** The files in `_requests/` are guided tours, with each case
and its expected answer: errors, retries, cancelling, a rejected payment and
a payment provider that is down. To use them, open the folder in VS Code,
install the extension "REST Client" (`humao.rest-client`) and click *Send
Request* above each request, from top to bottom.

| File | What it shows |
|---|---|
| `_requests/orders.rest` | The orders API, from the token to the messages |
| `_requests/payments.rest` | Approved and rejected payments, and a provider that is down |
| `_requests/warehouse.rest` | Shipping, and cancelling before the goods leave |

If the stock runs out, `scripts/restock.sql` adds more units. The comment at
the top of the file says how to run it.

To see everything that happened to an order, run `scripts/order-timeline.sql`
in the same way, with the number of the order in its first line of code. It
only reads, and lists each step in the three services, with its time.

**No refund yet.** If an order is cancelled after its payment was approved, or
just before the approval arrives, the script shows the order as `Cancelled`
and the payment as `Approved`: the money is not given back. The assessment
does not ask for a payment. The one here is simulated, only to show the whole
flow of an order, and refunds were left out because of the short deadline. In
a real product, the payment service would react to the cancelled order and ask
the provider for the refund: see the
[known limitations](docs/decisions.md#known-limitations).

## Run it in the debugger

This needs Docker, the [.NET 10 SDK](https://dotnet.microsoft.com/download)
and VS Code, with the extension "C#" (`ms-dotnettools.csharp`).

1. If the services are running in Docker, stop them, because they use the
   same ports: `docker compose stop api payment warehouse`.
2. Open the folder of the repository in VS Code.
3. Open the *Run and Debug* view (Ctrl+Shift+D), choose **All services** in
   the list at the top, and press F5.

It starts SQL Server and RabbitMQ in Docker and the three services in the
debugger, and opens Swagger UI.

Without VS Code, use one terminal for the infrastructure and one for each
service:

```bash
docker compose up -d --wait sqlserver rabbitmq
dotnet run --project src/Api
dotnet run --project src/PaymentService
dotnet run --project src/WarehouseService
```

## Configuration

To run it locally, there is nothing to configure: the addresses, the
passwords and the signing key for development are already in `compose.yaml`
and in the `appsettings.Development.json` files. They only protect local
data.

Outside Development, those files are not read, and each environment must
give its own values, as environment variables:

| Setting | Service | What it is |
|---|---|---|
| `ConnectionStrings__OrderManagement` | Orders API | Its SQL Server database |
| `ConnectionStrings__Payments` | Payment | Its SQL Server database |
| `ConnectionStrings__Warehouse` | Warehouse | Its SQL Server database |
| `ConnectionStrings__RabbitMq` | All three | The address of RabbitMQ |
| `Jwt__SigningKey` | Orders API | The key that checks the tokens, with at least 32 bytes. Without it, the API does not start. |

The services also create their tables at startup only in Development.
Elsewhere, the EF Core migrations are applied as a step of the deployment.

These settings have a default value, in each `appsettings.json`, and can be
changed to try other behaviors:

| Setting | Service | Default | What it changes |
|---|---|---|---|
| `PaymentDeadline__Timeout` | Orders API | `00:03:00` | How long an order waits for its payment before it is cancelled |
| `Paging__Mode` | Orders API | `Offset` | `Cursor` pages the list of orders by cursor |
| `Simulation__DeclineAbove` | Payment | `1000.00` | Payments above this amount are rejected |
| `Simulation__PreparationTime` | Warehouse | `00:00:15` | How long an order takes to be shipped |

To look inside, with the services running:

- **SQL Server:** `localhost,1433`, user `sa`, password
  `OrderManagement_Dev1!`.
- **RabbitMQ:** http://localhost:15672, user `guest`, password `guest`.

## Run the tests

They need the .NET 10 SDK, and Docker running: the integration tests start
their own SQL Server and RabbitMQ in temporary containers, and remove them at
the end.

```bash
dotnet test
```

| Projects in `tests/` | What they check | Need Docker? |
|---|---|---|
| `*.UnitTests` | The business rules, the use cases and the validation | No |
| `Architecture.Tests` | That no layer or service depends on something it should not | No |
| `*.IntegrationTests` | The API, the database and the messages, for real | Yes |

The API is also tested on **Kestrel**, the web server that runs in
production. Integration tests usually replace it with an in-memory server,
the TestServer, which hides some problems: a body that is too large, for
example. [What these tests cover](docs/architecture.md#tests-on-the-real-web-server)
is in the architecture document.

## What is in the repository

| Folder | What it has |
|---|---|
| `src/Domain` | The business rules: orders, products and stock |
| `src/Application` | The use cases (commands and queries) |
| `src/Infrastructure` | The database and the messages |
| `src/Contracts` | The JSON that clients send and receive |
| `src/Api` | The HTTP endpoints of the orders API |
| `src/PaymentService` | The payment service (simulated) |
| `src/WarehouseService` | The warehouse service (simulated) |
| `tests` | The automated tests |
| `docs` | The documents below |

## Documentation

- [API](docs/api.md): the endpoints, with examples, status codes and every
  error code.
- [Architecture](docs/architecture.md): the services, the layers, CQRS,
  SOLID, security, the tests on Kestrel, and how no message is lost or
  applied twice.
- [Database](docs/database.md): the tables, the indexes and how the data
  stays correct.
- [Decisions](docs/decisions.md): why each choice was made, what we assumed
  where the assessment is open, and the known limitations.
