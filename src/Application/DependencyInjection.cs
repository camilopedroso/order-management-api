using System.Globalization;
using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrderManagement.Application.Common.Decorators;
using OrderManagement.Application.Common.Messaging;
using Implementation = (System.Type Interface, System.Type Type);

namespace OrderManagement.Application;

/// <summary>
///     Registers the Application layer: the request handlers (wrapped in the
///     decorators) and the validators. Everything is found by scanning the
///     assembly, so creating the class is enough; nothing is registered by
///     hand.
/// </summary>
/// <remarks>
///     There is no mediator library: this class is what connects an
///     endpoint that asks for an <c>IRequestHandler&lt;TRequest,
///     TResult&gt;</c> to the handler that implements it.
/// </remarks>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(
        this IServiceCollection services)
    {
        Assembly assembly = typeof(DependencyInjection).Assembly;

        AddRequestHandlers(services, assembly);

        // Every IValidator<T> of the assembly; the ValidationDecorator picks
        // the one of its request, if there is one.
        services.AddValidatorsFromAssembly(assembly);

        // The clock of the handlers. TryAdd, so that a test can register a
        // fake one first.
        services.TryAddSingleton(TimeProvider.System);

        // Every rule sets its own message (WithMessage); this culture only
        // matters for a rule that forgets to, and keeps even that one in
        // English, whatever the culture of the machine.
        CultureInfo english = CultureInfo.GetCultureInfo("en");
        ValidatorOptions.Global.LanguageManager.Culture = english;

        return services;
    }

    /// <summary>
    ///     Registers every <see cref="IRequestHandler{TRequest,TResult}"/>
    ///     wrapped in the decorators, from the outermost to the innermost:
    ///     logging → validation → handler. The closed decorator types are
    ///     built here, so a handler that breaks their constraints fails at
    ///     startup, not on the first request.
    /// </summary>
    private static void AddRequestHandlers(
        IServiceCollection services,
        Assembly assembly)
    {
        // *decorator*
        // From the innermost to the outermost: each decorator wraps the
        // previous one, so the last one (LoggingDecorator) is what the
        // endpoint receives.
        // HOW IT WORKS
        // Endpoint
        // └─ LoggingDecorator      starts the clock
        //      └─ ValidationDecorator   invalid? returns the errors, stops
        //           └─ Handler          does the work
        //       ←  ←  the Result comes back the same way
        //  ← LoggingDecorator logs the time and, on failure, the codes
        Type[] decoratorsInnermostFirst =
        [
            typeof(ValidationDecorator<,>),
            typeof(LoggingDecorator<,>)
        ];

        Type openHandlerInterface = typeof(IRequestHandler<,>);

        // Pairs (interface, class), for example
        // (IRequestHandler<PlaceOrderCommand, Result<PlacedOrder>>,
        //  PlaceOrderCommandHandler).
        List<Implementation> handlers =
            FindImplementations(assembly, openHandlerInterface);

        foreach ((Type handlerInterface, Type handlerType) in handlers)
        {
            // [TRequest, TResult].
            Type[] typeArguments = handlerInterface.GetGenericArguments();

            // MakeGenericType checks the decorators' constraints (TResult
            // must be a Result<T>) now, at startup.
            Type[] decoratorTypes =
            [
                .. decoratorsInnermostFirst.Select(
                    decorator => decorator.MakeGenericType(typeArguments))
            ];

            // The concrete handler is registered by its own type, so the
            // factory below can resolve it with its dependencies.
            services.AddScoped(handlerType);

            // Whoever asks for the interface gets the outermost decorator.
            services.AddScoped(handlerInterface, BuildDecoratedHandler);

            object BuildDecoratedHandler(IServiceProvider serviceProvider)
            {
                object handler =
                    serviceProvider.GetRequiredService(handlerType);

                foreach (Type decoratorType in decoratorTypes)
                {
                    // The current handler becomes the decorator's inner
                    // handler; the other constructor parameters (ILogger,
                    // IValidator) come from the container.
                    object decorator = ActivatorUtilities.CreateInstance(
                        serviceProvider, decoratorType, handler);
                    handler = decorator;
                }

                return handler;
            }
        }
    }

    /// <summary>
    ///     The concrete classes that close
    ///     <paramref name="openGenericInterface"/>, as pairs (interface,
    ///     class). The decorators are open generics, so they are left out.
    /// </summary>
    private static List<Implementation> FindImplementations(
        Assembly assembly,
        Type openGenericInterface)
    {
        Type[] types = assembly.GetTypes();

        // Lists, not lazy queries, so each step can be inspected in the
        // debugger.
        List<Type> concreteClasses = [.. types.Where(IsConcreteClass)];

        List<Implementation> implementations =
            [.. concreteClasses.SelectMany(ImplementationsOf)];

        return implementations;

        static bool IsConcreteClass(Type type)
        {
            bool isConcrete = type is
            {
                IsClass: true,
                IsAbstract: false,
                IsGenericTypeDefinition: false
            };

            return isConcrete;
        }

        bool ClosesOpenGenericInterface(Type @interface)
        {
            bool closes = @interface.IsGenericType
                && @interface.GetGenericTypeDefinition()
                    == openGenericInterface;

            return closes;
        }

        IEnumerable<Implementation> ImplementationsOf(Type type)
        {
            Type[] interfaces = type.GetInterfaces();
            List<Implementation> pairs =
            [
                .. interfaces
                    .Where(ClosesOpenGenericInterface)
                    .Select(@interface => (@interface, type))
            ];

            return pairs;
        }
    }
}
