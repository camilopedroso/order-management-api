using System.ComponentModel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using OrderManagement.Api.Common.Authentication;
using OrderManagement.Api.Common.Errors;
using OrderManagement.Api.Common.Mapping;
using OrderManagement.Api.Common.Paging;
using OrderManagement.Application.Common.Messaging;
using OrderManagement.Application.Common.Paging;
using OrderManagement.Application.Orders;
using OrderManagement.Application.Orders.Commands.CancelOrder;
using OrderManagement.Application.Orders.Commands.PlaceOrder;
using OrderManagement.Application.Orders.Queries.GetCustomerOrders;
using OrderManagement.Application.Orders.Queries.GetCustomerOrdersByCursor;
using OrderManagement.Application.Orders.Queries.GetOrderById;
using OrderManagement.Contracts.Common;
using OrderManagement.Contracts.Orders;
using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Api.Controllers;

/// <summary>
///     The orders endpoints (<c>/api/orders</c>), as listed in the
///     assessment.
/// </summary>
/// <remarks>
///     Every action follows the same steps: build a command or a query from
///     the route, the body and the token; call the handler; turn the result
///     into a contract (success) or a ProblemDetails (errors).
///     Why each action receives its handler (<c>[FromServices]</c>), and
///     not through the constructor: a request builds only the handler it
///     uses, and the signature shows which use case the action runs.
///     Who the customer is: always the access token's. A customer id in
///     the body or the query string must match it (or the answer is a 403
///     <c>Auth.CustomerMismatch</c>).
/// </remarks>
[Route("api/orders")]
[Authorize]
[ProducesResponseType<ProblemDetails>(
    StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(
    StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class OrdersController : ApiControllerBase
{
    /// <summary>The header that makes a POST safe to repeat.</summary>
    public const string IdempotencyKeyHeader = "Idempotency-Key";

    private const string IdempotencyKeyDescription =
        "Required. Unique per order (a GUID, for example); repeat it to "
        + "retry.";

    /// <summary>
    ///     Places an order: validates it, checks the stock, reserves it and
    ///     computes the total from the catalog's prices.
    /// </summary>
    /// <remarks>
    ///     Send a new <c>Idempotency-Key</c> (a GUID, for example) for each
    ///     new order, and the same key when retrying it.
    ///
    ///     - 201: the order was created.
    ///     - 200: a retry with the same key and body; the same order
    ///       returns, and nothing new is created.
    ///     - 400: invalid input, or no <c>Idempotency-Key</c>.
    ///     - 403: <c>Auth.CustomerMismatch</c>, the body's customer is not
    ///       the token's.
    ///     - 409: <c>Product.InsufficientStock</c> (no retry helps), or
    ///       <c>Concurrency.Conflict</c> (retry with the same key, after
    ///       the seconds in the <c>Retry-After</c> header).
    ///     - 413: <c>Request.TooLarge</c>, the body has more than 64 KB.
    ///     - 422: <c>Idempotency.KeyReused</c>, the key was used for
    ///       another order.
    ///
    ///     Every error is a ProblemDetails with an <c>errorCodes</c> list.
    /// </remarks>
    /// <param name="idempotencyKey">
    ///     Required. Unique per order (a GUID, for example); repeat it to
    ///     retry.
    /// </param>
    /// <param name="handler">The use case (not part of the request).</param>
    /// <param name="cancellationToken">Cancelled if the client leaves.</param>
    /// <param name="request">The customer and the products.</param>
    // "request" comes last: the OpenAPI generator describes the body with
    // the last <param> that is not an HTTP parameter.
    [HttpPost]
    [ProducesResponseType<OrderResponse>(
        StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<OrderResponse>(
        StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(
        StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> PlaceOrder(
        PlaceOrderRequest request,
        // Why [Description] too: the OpenAPI generator matches a <param>
        // by the parameter's name, and the header has another one.
        [FromHeader(Name = IdempotencyKeyHeader)]
        [Description(IdempotencyKeyDescription)]
        string? idempotencyKey,
        [FromServices]
        IRequestHandler<PlaceOrderCommand, Result<PlacedOrder>> handler,
        CancellationToken cancellationToken)
    {
        string authenticatedCustomerId = User.GetCustomerId();
        string requestedCustomerId = request.CustomerId ?? string.Empty;
        bool isOtherCustomer = requestedCustomerId.Length > 0
            && requestedCustomerId.Trim() != authenticatedCustomerId;
        if (isOtherCustomer)
        {
            IActionResult forbidden = Problem([AuthErrors.CustomerMismatch]);
            return forbidden;
        }

        // A missing list or a null item reaches the validator as empty,
        // so the client gets a 400 with a code, never a 500.
        IReadOnlyList<PlaceOrderItemRequest?> requestItems =
            request.Items ?? [];
        List<PlaceOrderItem> orderItems = [.. requestItems.Select(ToItem)];
        PlaceOrderCommand command = new(
            idempotencyKey ?? string.Empty, requestedCustomerId, orderItems);

        Result<PlacedOrder> result =
            await handler.Handle(command, cancellationToken);
        IActionResult response =
            result.Match<IActionResult>(ToResponse, ToProblem);
        return response;

        IActionResult ToResponse(PlacedOrder placed)
        {
            OrderResponse order = placed.Order.ToResponse();
            if (placed.IsReplay)
            {
                OkObjectResult replay = Ok(order);
                return replay;
            }

            // Location: /api/orders/ORD-10001. An anonymous type, so var.
            var routeValues = new { id = order.Id };
            CreatedAtActionResult created =
                CreatedAtAction(nameof(GetOrder), routeValues, order);
            return created;
        }
    }

    /// <summary>One order of the authenticated customer.</summary>
    /// <remarks>
    ///     404 when the order does not exist or belongs to another customer:
    ///     the answer never confirms that someone else's order exists.
    /// </remarks>
    /// <param name="id">The order id: ORD-10001.</param>
    /// <param name="handler">The use case (not part of the request).</param>
    /// <param name="cancellationToken">Cancelled if the client leaves.</param>
    [HttpGet("{id}")]
    [ProducesResponseType<OrderResponse>(
        StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> GetOrder(
        string id,
        [FromServices]
        IRequestHandler<GetOrderByIdQuery, Result<OrderDto>> handler,
        CancellationToken cancellationToken)
    {
        string customerId = User.GetCustomerId();
        GetOrderByIdQuery query = new(id, customerId);

        Result<OrderDto> result =
            await handler.Handle(query, cancellationToken);
        IActionResult response =
            result.Match<IActionResult>(ToOkResponse, ToProblem);
        return response;
    }

    /// <summary>
    ///     A page of the customer's orders, newest first.
    /// </summary>
    /// <remarks>
    ///     <c>customerId</c> is optional: the token already says who the
    ///     customer is. When given, as in the assessment's URL, it must be
    ///     the token's (or the answer is a 403).
    ///     <c>page</c> starts at 1; <c>pageSize</c> is 20 by default, at most
    ///     100 (a 400 otherwise).
    ///
    ///     For a large volume of data, the setting <c>Paging:Mode</c> can be
    ///     changed to <c>Cursor</c>. The answer is then
    ///     <c>{ items, pageSize, nextCursor }</c>, and the next page is
    ///     asked for with <c>cursor</c>, instead of <c>page</c>.
    /// </remarks>
    /// <param name="customerId">
    ///     Optional; when given, the token's customer.
    /// </param>
    /// <param name="handler">The use case (not part of the request).</param>
    /// <param name="cursorHandler">
    ///     The use case when paging by cursor (not part of the request).
    /// </param>
    /// <param name="paging">The setting (not part of the request).</param>
    /// <param name="cancellationToken">Cancelled if the client leaves.</param>
    /// <param name="cursor">
    ///     Only when paging by cursor: the <c>nextCursor</c> of the previous
    ///     page.
    /// </param>
    /// <param name="page">The page, from 1.</param>
    /// <param name="pageSize">Orders per page: 1 to 100.</param>
    [HttpGet]
    [ProducesResponseType<PagedResponse<OrderSummaryResponse>>(
        StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ValidationProblemDetails>(
        StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> GetOrders(
        [FromQuery] string? customerId,
        [FromServices]
        IRequestHandler<GetCustomerOrdersQuery,
            Result<PagedResult<OrderSummaryDto>>> handler,
        [FromServices]
        IRequestHandler<GetCustomerOrdersByCursorQuery,
            Result<CursorPage<OrderSummaryDto>>> cursorHandler,
        [FromServices] IOptions<PagingOptions> paging,
        CancellationToken cancellationToken,
        [FromQuery] string? cursor = null,
        [FromQuery] int page = PagedResult<OrderSummaryDto>.FirstPage,
        [FromQuery] int pageSize =
            PagedResult<OrderSummaryDto>.DefaultPageSize)
    {
        string authenticated = User.GetCustomerId();
        bool isOtherCustomer = !string.IsNullOrWhiteSpace(customerId)
            && customerId.Trim() != authenticated;
        if (isOtherCustomer)
        {
            IActionResult forbidden = Problem([AuthErrors.CustomerMismatch]);
            return forbidden;
        }

        // A parameter of the other mode is refused, and not ignored: the
        // client would get the first page again and again.
        IActionResult response;
        switch (paging.Value.Mode)
        {
            case PagingMode.Cursor
                when page != PagedResult<OrderSummaryDto>.FirstPage:
                response = Problem([PagingErrors.PageNotSupported]);
                break;
            case PagingMode.Cursor:
                response = await GetByCursorAsync();
                break;
            default:
                response = cursor is null
                    ? await GetByNumberAsync()
                    : Problem([PagingErrors.CursorNotSupported]);
                break;
        }

        return response;

        async Task<IActionResult> GetByNumberAsync()
        {
            GetCustomerOrdersQuery query = new(authenticated, page, pageSize);
            Result<PagedResult<OrderSummaryDto>> result =
                await handler.Handle(query, cancellationToken);
            IActionResult numbered =
                result.Match<IActionResult>(ToNumberedResponse, ToProblem);
            return numbered;
        }

        async Task<IActionResult> GetByCursorAsync()
        {
            GetCustomerOrdersByCursorQuery query =
                new(authenticated, cursor, pageSize);
            Result<CursorPage<OrderSummaryDto>> result =
                await cursorHandler.Handle(query, cancellationToken);
            IActionResult next =
                result.Match<IActionResult>(ToCursorResponse, ToProblem);
            return next;
        }

        IActionResult ToNumberedResponse(PagedResult<OrderSummaryDto> orders)
        {
            PagedResponse<OrderSummaryResponse> body = orders.ToResponse();
            OkObjectResult ok = Ok(body);
            return ok;
        }

        IActionResult ToCursorResponse(CursorPage<OrderSummaryDto> orders)
        {
            CursorPagedResponse<OrderSummaryResponse> body =
                orders.ToResponse();
            OkObjectResult ok = Ok(body);
            return ok;
        }
    }

    /// <summary>
    ///     Cancels an order and gives its stock back, while its status
    ///     allows it.
    /// </summary>
    /// <remarks>
    ///     Pending and Confirmed orders can be cancelled. A Shipped,
    ///     Cancelled or PaymentRejected order is a 409
    ///     <c>Order.CannotBeCancelled</c>. 404 as in GET /api/orders/{id}.
    ///     Why POST, and not DELETE: the order is not deleted; it changes
    ///     status, and stays readable.
    /// </remarks>
    /// <param name="id">The order id: ORD-10001.</param>
    /// <param name="handler">The use case (not part of the request).</param>
    /// <param name="cancellationToken">Cancelled if the client leaves.</param>
    [HttpPost("{id}/cancel")]
    [ProducesResponseType<OrderResponse>(
        StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> CancelOrder(
        string id,
        [FromServices]
        IRequestHandler<CancelOrderCommand, Result<OrderDto>> handler,
        CancellationToken cancellationToken)
    {
        string customerId = User.GetCustomerId();
        CancelOrderCommand command = new(id, customerId);

        Result<OrderDto> result =
            await handler.Handle(command, cancellationToken);
        IActionResult response =
            result.Match<IActionResult>(ToOkResponse, ToProblem);
        return response;
    }

    // A name of its own: "Problem" alone has several overloads in
    // ControllerBase, and Match could not tell which one is meant.
    private IActionResult ToProblem(IReadOnlyList<Error> errors)
    {
        IActionResult problem = Problem(errors);
        return problem;
    }

    private static PlaceOrderItem ToItem(PlaceOrderItemRequest? requestItem)
    {
        string productId = requestItem?.ProductId ?? string.Empty;
        int quantity = requestItem?.Quantity ?? 0;
        PlaceOrderItem orderItem = new(productId, quantity);
        return orderItem;
    }

    private OkObjectResult ToOkResponse(OrderDto order)
    {
        OrderResponse body = order.ToResponse();
        OkObjectResult ok = Ok(body);
        return ok;
    }
}
