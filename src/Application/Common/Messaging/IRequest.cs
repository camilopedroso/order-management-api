namespace OrderManagement.Application.Common.Messaging;

/// <summary>
///     The input of a use case whose handler returns
///     <typeparamref name="TResult"/>.
/// </summary>
/// <remarks>
///     A marker with no members. <typeparamref name="TResult"/> only ties a
///     request to its result type, so that an
///     <see cref="IRequestHandler{TRequest, TResult}"/> cannot be declared
///     with another one (the constraint
///     <c>TRequest : IRequest&lt;TResult&gt;</c> does not compile).
///     In practice <typeparamref name="TResult"/> is always a
///     <c>Result&lt;T&gt;</c>: the decorators require it, and a handler that
///     breaks the rule stops the application from starting.
///     Requests implement <see cref="ICommand{TResult}"/> or
///     <see cref="IQuery{TResult}"/>, never this interface directly.
/// </remarks>
/// <typeparam name="TResult">
///     What the handler returns, for example <c>Result&lt;OrderDto&gt;</c>.
/// </typeparam>
public interface IRequest<TResult>;
