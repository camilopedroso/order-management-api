namespace OrderManagement.Application.Common.Messaging;

/// <summary>Only reads state (the read side).</summary>
/// <remarks>
///     Its handler uses only the read interfaces (<c>IOrderQueries</c>),
///     never a repository or the unit of work: an architecture test checks
///     it. Queries live in a <c>.Queries.</c> namespace and are named
///     <c>*Query</c>.
/// </remarks>
/// <typeparam name="TResult">What the handler returns.</typeparam>
public interface IQuery<TResult> : IRequest<TResult>;
