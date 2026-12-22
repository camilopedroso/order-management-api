# API documentation

The endpoints of the orders API, what they answer and every error code. The
same information is interactive in Swagger UI, at
http://localhost:5080/swagger (see "Try it" in the [README](../README.md)),
and the files in `_requests/` have a ready example of almost every answer
below.

- **Base address:** `http://localhost:5080`
- **Format:** JSON, in the requests and in the responses.
- **OpenAPI document:** http://localhost:5080/openapi/v1.json

Swagger UI, the OpenAPI document and the token endpoint only exist in the
Development environment, which is the one that `docker compose up` and F5
start.

## Endpoints

| Endpoint | What it does | Success | Errors |
|---|---|---|---|
| `POST /api/orders` | Places an order | 201, or 200 for a repeated request | 400, 401, 403, 409, 413, 422 |
| `GET /api/orders/{id}` | One order, with its items | 200 | 401, 404 |
| `GET /api/orders?customerId=&page=&pageSize=` | A page of the customer's orders, newest first | 200 | 400, 401, 403 |
| `POST /api/orders/{id}/cancel` | Cancels an order and gives its stock back | 200, with the order | 401, 404, 409 |
| `POST /api/dev/token` | An access token, to try the API (Development only) | 200 | 400 |

## Authentication

Every orders endpoint needs an access token (a JWT, a signed text that says
who the customer is) in this header:

```http
Authorization: Bearer <accessToken>
```

To get one, in Development:

```http
POST /api/dev/token
Content-Type: application/json

{ "customerId": "CUST-1001" }
```

```json
{ "accessToken": "eyJhbGciOi...", "tokenType": "Bearer", "expiresIn": 3600 }
```

It is valid for one hour. Any customer id works, because the assessment has
no users. In real life, the token would come from an identity provider (see
"Assumptions" in [decisions.md](decisions.md)).

A customer only sees their own orders. Someone else's order answers 404, as
if it did not exist.

## Placing an order

```http
POST /api/orders
Authorization: Bearer <accessToken>
Idempotency-Key: 8985b078-cdfc-415e-a60f-520d46b29080
Content-Type: application/json

{
  "customerId": "CUST-1001",
  "items": [
    { "productId": "PROD-001", "quantity": 2 },
    { "productId": "PROD-002", "quantity": 1 }
  ]
}
```

The answer is a 201, with the address of the new order in the `Location`
header:

```json
{
  "id": "ORD-10001",
  "customerId": "CUST-1001",
  "status": "Pending",
  "totalAmount": 150.00,
  "createdAt": "2026-11-27T14:00:00Z",
  "items": [
    {
      "productId": "PROD-001",
      "quantity": 2,
      "unitPrice": 50.00,
      "subtotal": 100.00
    },
    {
      "productId": "PROD-002",
      "quantity": 1,
      "unitPrice": 50.00,
      "subtotal": 50.00
    }
  ]
}
```

The client sends only the products and the quantities. The prices and the
total come from the backend.

**The `Idempotency-Key` header is required.** It is a text of up to 100
characters, chosen by the client, that identifies the attempt to buy. If the
answer is lost on the way, the client sends the same request with the same
key, and no second order is created:

| Request | Answer |
|---|---|
| A new key | 201, with the new order |
| The same key and the same body | 200, with the order already created |
| The same key and a different body | 422 `Idempotency.KeyReused` |

**Products available:** the database starts with five, with 100 units each.

| Id | Name | Price |
|---|---|---|
| `PROD-001` | Wireless Mouse | 50.00 |
| `PROD-002` | USB-C Keyboard | 50.00 |
| `PROD-003` | 27-inch Monitor | 1299.90 |
| `PROD-004` | Laptop Stand | 89.90 |
| `PROD-005` | Noise-Cancelling Headphones | 349.00 |

## The status of an order

| Status | What it means | Can it be cancelled? |
|---|---|---|
| `Pending` | Created, with its stock reserved, waiting for the payment | Yes |
| `Confirmed` | Paid, and the warehouse is preparing it | Yes |
| `Shipped` | It has left the warehouse | No |
| `Cancelled` | Cancelled by the customer, or because no payment answer came within three minutes | No |
| `PaymentRejected` | The payment was refused, and the stock went back | No |

The status changes on its own after the order is placed. To follow it, send
`GET /api/orders/{id}` again. With all the services running, an order takes
about two seconds to be Confirmed and 15 more to be Shipped. The simulated
payment refuses orders above 1000.00, so an order with one `PROD-003` ends
as `PaymentRejected`.

## Listing the orders

`GET /api/orders?customerId=CUST-1001&page=1&pageSize=20`

| Parameter | Required? | Values |
|---|---|---|
| `customerId` | No; the token already says who the customer is | When sent, it must be the token's customer |
| `page` | No; 1 by default | 1 or greater |
| `pageSize` | No; 20 by default | 1 to 100 |
| `cursor` | No; only accepted when paging by cursor (see below) | The `nextCursor` of the previous page; nothing for the first page |

```json
{
  "items": [
    {
      "id": "ORD-10001",
      "customerId": "CUST-1001",
      "status": "Shipped",
      "totalAmount": 150.00,
      "createdAt": "2026-11-27T14:00:00Z",
      "itemCount": 2
    }
  ],
  "page": 1,
  "pageSize": 20,
  "totalCount": 1,
  "totalPages": 1
}
```

For a large volume of data, the setting `Paging:Mode` changes the list to
paging by cursor, and the answer becomes `{ items, pageSize, nextCursor }`.
The reasons are under "Paging" in [decisions.md](decisions.md).

## Errors

Every error has the same format, ProblemDetails (RFC 9457), with the
content type `application/problem+json`:

```json
{
  "type": "Product.InsufficientStock",
  "title": "There is not enough stock of product 'PROD-001'.",
  "status": 409,
  "errorCodes": ["Product.InsufficientStock"],
  "traceId": "00-4ca4a36c331c80b48b46f4550ab7c672-035b3f0d907e2c54-00"
}
```

- **`errorCodes`** is what a program should read: the codes do not change,
  while the messages may.
- **`errors`**, only in a 400, lists the messages by field
  (`Items[0].Quantity`).
- **`traceId`** finds the request in the logs. An unexpected error never
  shows its internal details to the client: only this id.

The only errors without this body are the ones that the web server answers
before the request reaches the API: an address that is too long (414),
headers that are too large (431), or a request that is not valid HTTP (400).

| Status | Code | When |
|---|---|---|
| 400 | `Request.Invalid` | The request could not be read: malformed JSON or HTTP, or text in the place of a number. |
| 400 | `Idempotency.InvalidKey` | The `Idempotency-Key` header is missing, or has more than 100 characters. |
| 400 | `Order.InvalidCustomerId` | The customer id is missing or too long. |
| 400 | `Order.NoItems` | The order has no items. |
| 400 | `Order.TooManyItems` | The order has more than 100 items. |
| 400 | `Order.MissingProductId` | An item has no product id. |
| 400 | `Product.InvalidId` | The product id is too long. |
| 400 | `Product.NotFound` | The product does not exist. |
| 400 | `Order.InvalidQuantity` | The quantity is zero or less. |
| 400 | `Order.QuantityTooLarge` | More than 1,000 units of one item. |
| 400 | `Paging.InvalidPage`, `Paging.InvalidPageSize` | The page or its size is out of the limits. |
| 400 | `Paging.InvalidCursor` | The cursor is not one that the API gave. |
| 400 | `Paging.PageNotSupported`, `Paging.CursorNotSupported` | The parameter belongs to the other way of paging. |
| 401 | `Request.Unauthorized` | The token is missing, invalid or expired. |
| 403 | `Auth.CustomerMismatch` | The `customerId` sent is not the token's. |
| 404 | `Order.NotFound` | The order does not exist, or belongs to another customer. |
| 404 | `Request.NotFound` | No endpoint has this address. |
| 405 | `Request.MethodNotAllowed` | The endpoint does not accept this HTTP method. |
| 409 | `Product.InsufficientStock` | There is not enough stock. Sending the request again does not help. |
| 409 | `Order.CannotBeCancelled` | The status of the order does not allow it. |
| 409 | `Concurrency.Conflict` | The data changed while the request was being processed, and nothing was saved. Try again after the seconds in the `Retry-After` header (when placing an order, with the same key). |
| 413 | `Request.TooLarge` | The body has more than 64 KB. The largest order takes about 11 KB. |
| 415 | `Request.UnsupportedMediaType` | The `Content-Type` is not `application/json`. |
| 422 | `Idempotency.KeyReused` | The key was already used for a different order. |
| 500 | `Request.Unexpected` | An unexpected error. The details are only in the logs. |
