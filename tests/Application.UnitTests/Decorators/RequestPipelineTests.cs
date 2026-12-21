using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Moq;
using OrderManagement.Application.Common.Decorators;
using OrderManagement.Application.Common.Interfaces.Persistence;
using OrderManagement.Application.Common.Messaging;
using OrderManagement.Application.Orders.Commands.PlaceOrder;
using OrderManagement.Domain.Common.DomainErrors;
using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Application.UnitTests.Decorators;

/// <summary>
///     The handler an endpoint receives from the container: wrapped in the
///     decorators, in the right order, logging and validating.
/// </summary>
public class RequestPipelineTests
{
    private readonly FakeLogCollector _logs;
    private readonly Mock<IOrderQueries> _orderQueries = new();
    private readonly ServiceProvider _provider;

    public RequestPipelineTests()
    {
        ServiceCollection services = new();
        services.AddFakeLogging();
        services.AddScoped(_ => Mock.Of<IOrderRepository>());
        services.AddScoped(_ => Mock.Of<IProductRepository>());
        services.AddScoped(_ => Mock.Of<IOrderIdGenerator>());
        services.AddScoped(_ => Mock.Of<IUnitOfWork>());
        services.AddScoped(_ => _orderQueries.Object);
        services.AddApplication();

        _provider = services.BuildServiceProvider(validateScopes: true);
        _logs = _provider.GetFakeLogCollector();
    }

    [Fact]
    [Trait("Category", "Decorator")]
    public void The_Endpoint_Should_Receive_The_Outermost_Decorator()
    {
        // Act
        using IServiceScope scope = _provider.CreateScope();
        IRequestHandler<PlaceOrderCommand, Result<PlacedOrder>> handler =
            scope.ServiceProvider.GetRequiredService<
                IRequestHandler<PlaceOrderCommand, Result<PlacedOrder>>>();

        // Assert
        handler.Should().BeOfType<
            LoggingDecorator<PlaceOrderCommand, Result<PlacedOrder>>>();
    }

    [Fact]
    [Trait("Category", "Decorator")]
    public async Task An_Invalid_Request_Should_Stop_Before_The_Handler()
    {
        // Arrange: no items.
        using IServiceScope scope = _provider.CreateScope();
        IRequestHandler<PlaceOrderCommand, Result<PlacedOrder>> handler =
            scope.ServiceProvider.GetRequiredService<
                IRequestHandler<PlaceOrderCommand, Result<PlacedOrder>>>();
        PlaceOrderCommand command =
            TestData.PlaceOrderCommand() with { Items = [] };

        // Act
        Result<PlacedOrder> result = await handler.Handle(command, default);

        // Assert: the handler never ran, so the database was never asked.
        result.Errors.Should().ContainSingle()
            .Which.Code.Should().Be(Errors.Orders.NoItems.Code);
        _orderQueries.VerifyNoOtherCalls();

        FakeLogRecord record = _logs.LatestRecord;
        record.Level.Should().Be(LogLevel.Warning);
        record.Message.Should().StartWith("PlaceOrderCommand failed in")
            .And.Contain(Errors.Orders.NoItems.Code);
    }

    [Fact]
    [Trait("Category", "Decorator")]
    public async Task The_Log_Should_Not_Contain_The_Request_Data()
    {
        // Arrange
        using IServiceScope scope = _provider.CreateScope();
        IRequestHandler<PlaceOrderCommand, Result<PlacedOrder>> handler =
            scope.ServiceProvider.GetRequiredService<
                IRequestHandler<PlaceOrderCommand, Result<PlacedOrder>>>();
        PlaceOrderCommand command =
            TestData.PlaceOrderCommand() with { Items = [] };

        // Act
        await handler.Handle(command, default);

        // Assert
        _logs.LatestRecord.Message.Should().NotContain(TestData.CustomerId);
    }
}
