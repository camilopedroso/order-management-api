namespace OrderManagement.Domain.Common.Results;

/// <summary>
///     Lets generic code (for example, the handler decorators) inspect a
///     result and create a failed one without knowing the type of the value.
/// </summary>
/// <typeparam name="TSelf">
///     The implementing type itself (CRTP), so that <see cref="Failure"/> can
///     return it.
/// </typeparam>
public interface IFailureResult<TSelf> where TSelf : IFailureResult<TSelf>
{
    /// <summary>True when the result holds errors instead of a value.</summary>
    bool IsError { get; }

    /// <summary>The errors of a failed result; empty on success.</summary>
    IReadOnlyList<Error> Errors { get; }

    /// <summary>
    /// *factory*
    ///     Creates a failed result. It is static abstract so that a decorator
    ///     can call <c>TResponse.Failure(errors)</c> on a generic type, without
    ///     reflection or <c>dynamic</c>.
    /// </summary>
    static abstract TSelf Failure(IReadOnlyList<Error> errors);
}

/// <summary>
///     Either a value or a non-empty list of errors. Expected failures come
///     back as errors; exceptions are kept for the unexpected ones.
/// </summary>
/// <remarks>
///     Code rarely calls <see cref="Success"/> or <see cref="Failure"/>
///     directly: the implicit conversions allow <c>return order;</c>,
///     <c>return Errors.Orders.NoItems;</c> or <c>return errors;</c>. Callers
///     consume the result with <see cref="Match{TResult}"/>, which forces
///     them to handle both outcomes.
/// </remarks>
/// <typeparam name="TValue">The type of the value on success.</typeparam>
public sealed class Result<TValue> : IFailureResult<Result<TValue>>
{
    // Default (null for reference types) in a failed result; only read by
    // Value or Match.
    private readonly TValue? _value;

    private Result(TValue value)
    {
        _value = value;
        Errors = [];
    }

    private Result(IReadOnlyList<Error> errors)
    {
        // An empty list would leave IsError false in a result with no value.
        if (errors.Count == 0)
        {
            throw new ArgumentException(
                "A failed result needs at least one error.", nameof(errors));
        }

        Errors = errors;
    }

    /// <summary>True when the result holds errors instead of a value.</summary>
    public bool IsError => Errors.Count > 0;

    /// <summary>
    ///     The errors of a failed result (at least one); empty on success.
    /// </summary>
    public IReadOnlyList<Error> Errors { get; }

    /// <summary>The value of a successful result.</summary>
    /// <exception cref="InvalidOperationException">
    ///     The result failed: check <see cref="IsError"/> first, or use
    ///     <see cref="Match{TResult}"/>.
    /// </exception>
    public TValue Value => IsError
        ? throw new InvalidOperationException(
            "A failed result has no value. Check IsError first.")
        : _value!;

    /// <summary>A successful result holding <paramref name="value"/>.</summary>
    public static Result<TValue> Success(TValue value)
    {
        Result<TValue> result = new(value);
        return result;
    }

    /// <summary>
    ///     A failed result holding <paramref name="errors"/>, which cannot be
    ///     empty.
    /// </summary>
    /// <exception cref="ArgumentException">
    ///     <paramref name="errors"/> is empty.
    /// </exception>
    public static Result<TValue> Failure(IReadOnlyList<Error> errors)
    {
        Result<TValue> result = new(errors);
        return result;
    }

    /// <summary>
    ///     Turns the result into a <typeparamref name="TResult"/> by calling
    ///     exactly one of the functions: <paramref name="onValue"/> on
    ///     success, <paramref name="onError"/> on failure. Unlike reading
    ///     <see cref="Value"/>, the failure case cannot be forgotten.
    /// </summary>
    public TResult Match<TResult>(
        Func<TValue, TResult> onValue,
        Func<IReadOnlyList<Error>, TResult> onError)
    {
        TResult matched = IsError ? onError(Errors) : onValue(_value!);
        return matched;
    }

    /// <summary>Lets code write <c>return value;</c> for a success.</summary>
    public static implicit operator Result<TValue>(TValue value)
    {
        Result<TValue> result = new(value);
        return result;
    }

    /// <summary>
    ///     Lets code write <c>return error;</c> for a failure with one error.
    /// </summary>
    public static implicit operator Result<TValue>(Error error)
    {
        Result<TValue> result = new([error]);
        return result;
    }

    /// <summary>
    ///     Lets code write <c>return errors;</c> for a failure with several
    ///     errors (the list cannot be empty).
    /// </summary>
    public static implicit operator Result<TValue>(List<Error> errors)
    {
        Result<TValue> result = new(errors);
        return result;
    }
}
