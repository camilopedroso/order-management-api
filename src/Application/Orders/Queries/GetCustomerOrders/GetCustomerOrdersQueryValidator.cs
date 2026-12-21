using FluentValidation;
using OrderManagement.Application.Common.Paging;
using OrderManagement.Domain.Common.DomainErrors;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.OrderAggregate;

namespace OrderManagement.Application.Orders.Queries.GetCustomerOrders;

/// <summary>
///     The customer is required, and the page stays within the limits: page
///     1 or greater, at most <see cref="PagedResult{T}.MaxPageSize"/> orders
///     per page.
/// </summary>
public sealed class GetCustomerOrdersQueryValidator
    : AbstractValidator<GetCustomerOrdersQuery>
{
    public GetCustomerOrdersQueryValidator()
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

        Error invalidPage = PagingErrors.InvalidPage;
        RuleFor(query => query.Page)
            .GreaterThanOrEqualTo(PagedResult<OrderSummaryDto>.FirstPage)
            .WithErrorCode(invalidPage.Code)
            .WithMessage(invalidPage.Description);

        const int maxPageSize = PagedResult<OrderSummaryDto>.MaxPageSize;
        Error invalidPageSize = PagingErrors.InvalidPageSize(maxPageSize);
        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, maxPageSize)
            .WithErrorCode(invalidPageSize.Code)
            .WithMessage(invalidPageSize.Description);
    }
}
