using FluentValidation;
using FluentValidation.Results;
using OrderManagement.Application.Common.Messaging;
using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Application.Common.Decorators;

/// <summary>
///     Runs the request's validator, if it has one, and returns its errors as
///     a failed result instead of calling the handler.
/// </summary>
/// <remarks>
///     <para>
///         The innermost decorator (<c>LoggingDecorator →
///         ValidationDecorator → handler</c>), so an invalid request never
///         reaches the handler, and the logging decorator still records it
///         as a failure, with its error codes.
///     </para>
///     <para>
///         Invalid input is an expected failure, so it is returned, not
///         thrown. <c>TResult.Failure(errors)</c> is a static abstract
///         member, which lets the decorator build a failed
///         <c>Result&lt;T&gt;</c> without knowing <c>T</c> (no exception, no
///         reflection, no <c>dynamic</c>).
///     </para>
///     <para>
///         This only checks the shape of the input. The domain's factories
///         (<c>Order.Place</c>) still protect the invariants, with the same
///         error codes.
///     </para>
/// </remarks>
public sealed class ValidationDecorator<TRequest, TResult>(
    IRequestHandler<TRequest, TResult> innerHandler,
    IValidator<TRequest>? validator = null)
    : IRequestHandler<TRequest, TResult>
    where TRequest : IRequest<TResult>
    where TResult : IFailureResult<TResult>
{
    // The validator is optional: a request without one has nothing
    // registered, and ActivatorUtilities then uses the default, null.

    public async Task<TResult> Handle(
        TRequest request,
        CancellationToken cancellationToken)
    {
        if (validator is null)
        {
            TResult unvalidated =
                await innerHandler.Handle(request, cancellationToken);

            return unvalidated;
        }

        ValidationResult validationResult =
            await validator.ValidateAsync(request, cancellationToken);

        if (validationResult.IsValid)
        {
            TResult handled =
                await innerHandler.Handle(request, cancellationToken);

            return handled;
        }

        // Invalid: the handler is skipped and the failures become errors.
        List<Error> errors = validationResult.Errors.ConvertAll(ToError);
        TResult failure = TResult.Failure(errors);

        return failure;

        // The rules set the ErrorCode with WithErrorCode (Area.Name, the
        // same code the domain uses); the property name becomes the field,
        // by which the 400 response groups the errors.
        static Error ToError(ValidationFailure validationFailure)
        {
            Error error = Error.Validation(
                validationFailure.ErrorCode,
                validationFailure.ErrorMessage,
                validationFailure.PropertyName);

            return error;
        }
    }
}
