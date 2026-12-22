using System.Security.Cryptography;
using System.Text.Json;

namespace OrderManagement.Application.Orders.Commands.PlaceOrder;

/// <summary>
///     A short, fixed-size summary of a <see cref="PlaceOrderCommand"/>:
///     two requests have the same fingerprint when they ask for the same
///     order.
/// </summary>
/// <remarks>
///     Why it exists: a repeated <c>Idempotency-Key</c> with the same request
///     is a retry (the order already created is returned), but with a
///     different request it is a client bug (422). The hash is what tells
///     the two apart, without storing the whole request.
///     What counts as "the same": the customer id without surrounding
///     spaces, and the items in the order they were sent, with the product
///     ids in upper case (product ids ignore case). The key itself is not
///     part of it.
/// </remarks>
public static class RequestFingerprint
{
    /// <returns>A SHA-256 hash in hexadecimal: 64 characters.</returns>
    public static string Compute(PlaceOrderCommand command)
    {
        string customerId = command.CustomerId.Trim();
        List<CanonicalItem> orderItems = [.. command.Items.Select(ToCanonical)];
        CanonicalRequest canonical = new(customerId, orderItems);

        // JSON, and not values glued with separators: a product id may hold
        // any character, and JSON escapes them, so two different requests
        // can never produce the same text.
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(canonical);
        byte[] hash = SHA256.HashData(json);
        string fingerprint = Convert.ToHexString(hash);

        return fingerprint;
    }

    private static CanonicalItem ToCanonical(PlaceOrderItem orderItem)
    {
        string productId = orderItem.ProductId.Trim().ToUpperInvariant();
        CanonicalItem canonical = new(productId, orderItem.Quantity);

        return canonical;
    }

    private sealed record CanonicalRequest(
        string CustomerId,
        List<CanonicalItem> Items);

    private sealed record CanonicalItem(string ProductId, int Quantity);
}
