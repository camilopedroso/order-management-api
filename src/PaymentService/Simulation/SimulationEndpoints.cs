namespace OrderManagement.PaymentService.Simulation;

/// <summary>
///     The control panel of the simulation: <c>GET</c> shows the current
///     behavior, and <c>PUT</c> replaces it whole, with the service running.
/// </summary>
/// <remarks>
///     Why: to show each path of the saga without restarting anything, for
///     example every payment rejected or the provider down for a while.
///     Where it is mapped: in Program.cs, in Development only. In any other
///     environment, anyone who reached it would be able to reject every
///     payment.
/// </remarks>
internal static class SimulationEndpoints
{
    public const string Route = "/api/simulation";

    public static IEndpointRouteBuilder MapSimulationEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder group = endpoints.MapGroup(Route);

        group.MapGet("/", GetSimulation);
        group.MapPut("/", ChangeSimulation);

        return endpoints;
    }

    private static IResult GetSimulation(PaymentSimulator simulator)
    {
        SimulationSettings settings = simulator.Settings;
        IResult result = TypedResults.Ok(settings);
        return result;
    }

    // A field left out of the body gets its default (null, 0): the PUT
    // replaces the whole behavior, not only the fields it names.
    private static IResult ChangeSimulation(
        SimulationSettings settings,
        PaymentSimulator simulator)
    {
        Dictionary<string, string[]> errors = settings.Validate();
        if (errors.Count > 0)
        {
            IResult invalid = TypedResults.ValidationProblem(errors);
            return invalid;
        }

        simulator.Change(settings);

        IResult result = TypedResults.Ok(settings);
        return result;
    }
}
