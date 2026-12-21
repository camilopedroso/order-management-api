using System.Reflection;

namespace OrderManagement.Architecture.Tests;

/// <summary>
///     The compiled assembly of each layer, loaded by name.
/// </summary>
/// <remarks>
///     Loading by name needs no type from the layer, so the rules hold
///     from the first commit, before the layers have any code.
/// </remarks>
internal static class Layers
{
    public static readonly Assembly Domain = Load("Domain");
    public static readonly Assembly Application = Load("Application");
    public static readonly Assembly Infrastructure = Load("Infrastructure");
    public static readonly Assembly Contracts = Load("Contracts");
    public static readonly Assembly Api = Load("Api");

    /// <summary>
    ///     Not a layer: the payment service, a separate process.
    /// </summary>
    public static readonly Assembly PaymentService = Load("PaymentService");

    /// <summary>
    ///     Not a layer: the warehouse service, a separate process.
    /// </summary>
    public static readonly Assembly WarehouseService =
        Load("WarehouseService");

    private static Assembly Load(string layer)
    {
        string name = $"OrderManagement.{layer}";
        Assembly assembly = Assembly.Load(name);

        return assembly;
    }
}
