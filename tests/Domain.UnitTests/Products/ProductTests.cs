using FluentAssertions;
using OrderManagement.Domain.Common.DomainErrors;
using OrderManagement.Domain.Common.Results;
using OrderManagement.Domain.ProductAggregate;

namespace OrderManagement.Domain.UnitTests.Products;

public class ProductTests
{
    [Fact]
    [Trait("Category", "Domain")]
    public void Create_Should_Return_Product_With_Trimmed_Name()
    {
        // Act
        Result<Product> result =
            Product.Create("PROD-001", "  Keyboard ", 50.00m, 10);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.Id.Should().Be("PROD-001");
        result.Value.Name.Should().Be("Keyboard");
        result.Value.Price.Should().Be(50.00m);
        result.Value.StockQuantity.Should().Be(10);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Create_Should_Store_The_Id_In_Upper_Case()
    {
        // Act
        Product product =
            Product.Create("prod-001", "Keyboard", 50.00m, 10).Value;

        // Assert: prod-001 and PROD-001 are the same product.
        Product sameProduct = TestData.Product("PROD-001");
        product.Id.Should().Be("PROD-001");
        product.Should().Be(sameProduct);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Create_Should_Return_All_Errors_When_Values_Are_Invalid()
    {
        // Arrange
        string longId = new('P', Product.IdMaxLength + 1);

        // Act
        Result<Product> result = Product.Create(longId, " ", 0m, -1);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Should().BeEquivalentTo([
            Errors.Products.InvalidId,
            Errors.Products.InvalidName,
            Errors.Products.InvalidPrice,
            Errors.Products.InvalidStock]);
    }

    [Fact]
    [Trait("Category", "Domain")]
    public void Create_Should_Refuse_A_Price_With_More_Than_Two_Decimals()
    {
        // Act
        Result<Product> result =
            Product.Create("PROD-001", "Keyboard", 10.001m, 10);

        // Assert
        result.Errors.Should().ContainSingle()
            .Which.Should().Be(Errors.Products.InvalidPrice);
    }

    [Theory]
    [Trait("Category", "Domain")]
    [InlineData(9, true)]
    [InlineData(10, true)]
    [InlineData(11, false)]
    public void HasStockFor_Should_Compare_With_The_Stock(
        int quantity,
        bool expected)
    {
        // Arrange
        Product product = TestData.Product(stock: 10);

        // Act
        bool hasStock = product.HasStockFor(quantity);

        // Assert
        hasStock.Should().Be(expected);
    }
}
