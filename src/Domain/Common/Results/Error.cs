namespace OrderManagement.Domain.Common.Results;

/// <summary>
///     The kind of failure; the API turns it into a status code.
/// </summary>
public enum ErrorType
{
    /// <summary>A business rule refused the operation: 422.</summary>
    Failure,

    /// <summary>Something the code did not expect: 500.</summary>
    Unexpected,

    /// <summary>The input is invalid: 400.</summary>
    Validation,

    /// <summary>The current state does not allow the operation: 409.</summary>
    Conflict,

    /// <summary>The resource does not exist: 404.</summary>
    NotFound,

    /// <summary>The caller is not authenticated: 401.</summary>
    Unauthorized,

    /// <summary>
    ///     The caller is authenticated, but may not do this: 403.
    /// </summary>
    Forbidden
}

/// <summary>
///     Why an operation failed, as a value instead of an exception: expected
///     domain failures come back inside a result. Create it through the
///     factory methods (<c>Error.Validation</c>, <c>Error.NotFound</c>...),
///     which set the type.
/// </summary>
/// <param name="Code">
///     A stable identifier in the <c>Area.Name</c> format, for example
///     <c>Order.NoItems</c>. API clients can rely on it.
/// </param>
/// <param name="Description">A message for people to read.</param>
/// <param name="Type">The kind of failure.</param>
/// <param name="Field">
///     The input field the error refers to, when there is one (validation
///     errors), for example <c>Items[0].Quantity</c>.
/// </param>
public sealed record Error(
    string Code,
    string Description,
    ErrorType Type,
    string? Field = null)
{
    public static Error Failure(string code, string description)
    {
        Error error = new(code, description, ErrorType.Failure);
        return error;
    }

    public static Error Unexpected(string code, string description)
    {
        Error error = new(code, description, ErrorType.Unexpected);
        return error;
    }

    public static Error Validation(
        string code,
        string description,
        string? field = null)
    {
        Error error = new(code, description, ErrorType.Validation, field);
        return error;
    }

    public static Error Conflict(string code, string description)
    {
        Error error = new(code, description, ErrorType.Conflict);
        return error;
    }

    public static Error NotFound(string code, string description)
    {
        Error error = new(code, description, ErrorType.NotFound);
        return error;
    }

    public static Error Unauthorized(string code, string description)
    {
        Error error = new(code, description, ErrorType.Unauthorized);
        return error;
    }

    public static Error Forbidden(string code, string description)
    {
        Error error = new(code, description, ErrorType.Forbidden);
        return error;
    }
}
