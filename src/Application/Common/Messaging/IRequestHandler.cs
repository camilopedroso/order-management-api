namespace OrderManagement.Application.Common.Messaging;

/// <summary>
///     Handles one type of request. Callers depend on this interface
///     directly; the instance they get is wrapped in the decorators
///     registered by <c>AddApplication</c> (logging, then validation).
/// </summary>
/// <remarks>
///     <para>
///         The project's own replacement for MediatR: there is no mediator.
///         An endpoint receives the handler it needs as a parameter, so
///         every dependency is explicit and "go to implementation" works.
///     </para>
///     <para>
///         The decorators implement this same interface, which is what lets
///         them wrap a handler without the caller noticing. Handlers are
///         found by scanning the assembly: creating a class that implements
///         this interface is enough; nothing is registered by hand.
///     </para>
///     <para>
///         A handler returns the expected failures (validation, not found,
///         conflict) as errors in the result, and lets unexpected exceptions
///         go up to the global exception handler.
///     </para>
/// </remarks>
/// <typeparam name="TRequest">The command or query handled.</typeparam>
/// <typeparam name="TResult">
///     The request's result type, from <see cref="IRequest{TResult}"/>.
/// </typeparam>
public interface IRequestHandler<in TRequest, TResult>
    where TRequest : IRequest<TResult>
{
    /// <summary>Runs the use case.</summary>
    /// <param name="request">
    ///     The input. When it reaches the real handler, its validator (if
    ///     there is one) has already passed.
    /// </param>
    /// <param name="cancellationToken">
    ///     The request's token, passed on to the database calls.
    /// </param>
    Task<TResult> Handle(TRequest request, CancellationToken cancellationToken);
}
