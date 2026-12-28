using Moq;

using ShopMate.Business.Auth;
using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Persistence;
using ShopMate.Business.Products;

namespace ShopMate.Tests.Unit;

public class ProductServiceTests
{
    private static readonly Caller Shopkeeper = new(10, UserRoles.Shopkeeper);

    private readonly Mock<IProductRepository> _products = new();
    private readonly Mock<IAuditTrail> _audit = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly ProductService _service;

    public ProductServiceTests()
    {
        _service = new ProductService(_products.Object, _audit.Object, _unitOfWork, TimeProvider.System);
    }

    [Fact]
    public async Task Create_saves_an_active_product_and_audits()
    {
        Product product = await _service.CreateAsync(" Rice 1kg ", MeasurementUnit.Packet, 65.00m, Shopkeeper, CancellationToken.None);

        Assert.Equal("Rice 1kg", product.Name);
        Assert.True(product.IsActive);
        Assert.Equal(MeasurementUnit.Packet, product.Unit);
        _products.Verify(r => r.Add(product), Times.Once);
        _audit.Verify(a => a.Record(Shopkeeper.UserId, "Product.Created", "Product", It.IsAny<string>(), It.IsAny<object>()), Times.Once);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("10.999")]
    public async Task Create_rejects_invalid_prices(string price)
    {
        await Assert.ThrowsAsync<BusinessException>(() => _service.CreateAsync(
            "Sugar", MeasurementUnit.Kg, decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture), Shopkeeper, CancellationToken.None));
        _products.Verify(r => r.Add(It.IsAny<Product>()), Times.Never);
    }

    [Fact]
    public async Task Create_rejects_an_undefined_unit()
    {
        await Assert.ThrowsAsync<BusinessException>(() =>
            _service.CreateAsync("Sugar", (MeasurementUnit)99, 10m, Shopkeeper, CancellationToken.None));
    }

    [Fact]
    public async Task Create_rejects_a_duplicate_active_name()
    {
        _products.Setup(r => r.ActiveNameExistsAsync("Sugar", null, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        BusinessException error = await Assert.ThrowsAsync<BusinessException>(() =>
            _service.CreateAsync("Sugar", MeasurementUnit.Kg, 40m, Shopkeeper, CancellationToken.None));
        Assert.Equal("An active product with this name already exists.", error.Message);
    }

    [Fact]
    public async Task Concurrent_duplicate_detected_by_the_database_gets_the_same_message()
    {
        _unitOfWork.FailNextSaveWith = new DuplicateValueException("UX_Products_Name_Active");

        BusinessException error = await Assert.ThrowsAsync<BusinessException>(() =>
            _service.CreateAsync("Sugar", MeasurementUnit.Kg, 40m, Shopkeeper, CancellationToken.None));
        Assert.Equal("An active product with this name already exists.", error.Message);
    }

    [Fact]
    public async Task Price_update_changes_the_product_only()
    {
        Product product = Existing(isActive: true);

        await _service.UpdateAsync(product.Id, "Rice 1kg", MeasurementUnit.Packet, 70m, Shopkeeper, CancellationToken.None);

        Assert.Equal(70m, product.SellingPrice);
        Assert.NotNull(product.UpdatedAt);
        _products.Verify(r => r.ActiveNameExistsAsync("Rice 1kg", product.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Deactivate_is_idempotent()
    {
        Product product = Existing(isActive: true);

        await _service.DeactivateAsync(product.Id, Shopkeeper, CancellationToken.None);
        await _service.DeactivateAsync(product.Id, Shopkeeper, CancellationToken.None);

        Assert.False(product.IsActive);
        Assert.Equal(1, _unitOfWork.SaveCount);
        _audit.Verify(a => a.Record(Shopkeeper.UserId, "Product.Deactivated", "Product", "3", null), Times.Once);
    }

    private Product Existing(bool isActive)
    {
        Product product = new() { Id = 3, Name = "Rice 1kg", Unit = MeasurementUnit.Packet, SellingPrice = 65m, IsActive = isActive };
        _products.Setup(r => r.GetByIdAsync(3, It.IsAny<CancellationToken>())).ReturnsAsync(product);
        return product;
    }
}
