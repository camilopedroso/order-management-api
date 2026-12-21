namespace OrderManagement.Contracts.Auth;

/// <summary>
///     The body of <c>POST /api/dev/token</c>: the customer to sign in as.
/// </summary>
/// <param name="CustomerId">The customer: CUST-1001.</param>
public sealed record TokenRequest(string? CustomerId);
