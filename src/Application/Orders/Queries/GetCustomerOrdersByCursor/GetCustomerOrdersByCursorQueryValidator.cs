using FluentValidation;
using OrderManagement.Application.Common.Paging;
using OrderManagement.Domain.Common.DomainErrors;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;

namespace OrderManagement.Application.Orders.Queries.GetCustomerOrdersByCursor;

/// <summary>
///     The customer is required, and a page has at most
///     <see cref="PagedResult{T}.MaxPageSize"/> orders. The handler checks
///     the cursor, because it is the one that decodes it.
/// </summary>
public sealed class GetCustomerOrdersByCursorQueryValidator
    : AbstractValidator<GetCustomerOrdersByCursorQuery>
{
    public GetCustomerOrdersByCursorQueryValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        Error invalidCustomer = Errors.Orders.InvalidCustomerId;
        RuleFor(query => query.CustomerId)
            .NotEmpty()
            .WithErrorCode(invalidCustomer.Code)
            .WithMessage(invalidCustomer.Description)
            .MaximumLength(Order.CustomerIdMaxLength)
            .WithErrorCode(invalidCustomer.Code)
            .WithMessage(invalidCustomer.Description);

        const int maxPageSize = PagedResult<OrderSummaryDto>.MaxPageSize;
        Error invalidPageSize = PagingErrors.InvalidPageSize(maxPageSize);
        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, maxPageSize)
            .WithErrorCode(invalidPageSize.Code)
            .WithMessage(invalidPageSize.Description);
    }
}
