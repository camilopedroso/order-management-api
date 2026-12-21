namespace OrderManagement.Application.Common.Messaging;

/// <summary>Changes state (the write side).</summary>
/// <remarks>
///     Its handler loads aggregates through the repositories and commits
///     with <c>IUnitOfWork</c>. It still returns a read model (for example
///     <c>OrderDto</c>), never a domain entity. Commands live in a
///     <c>.Commands.</c> namespace and are named <c>*Command</c>.
/// </remarks>
/// <typeparam name="TResult">What the handler returns.</typeparam>
public interface ICommand<TResult> : IRequest<TResult>;
