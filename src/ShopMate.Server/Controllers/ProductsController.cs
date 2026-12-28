using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

using ShopMate.Business.Auth;
using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Products;
using ShopMate.Server.Contracts.Products;
using ShopMate.Server.Extensions;

namespace ShopMate.Server.Controllers;

[ApiController]
[Route("api/products")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public class ProductsController(ProductService productService) : ControllerBase
{

    /// <summary>Adds a product to the catalogue. Shopkeeper only.</summary>
    [HttpPost]
    [Authorize(Roles = UserRoles.Shopkeeper)]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(SaveProductRequest request, CancellationToken cancellationToken)
    {
        Product product = await productService.CreateAsync(
            request.Name, request.Unit ?? MeasurementUnit.Piece, request.SellingPrice!.Value, User.GetCaller(), cancellationToken);
        return CreatedAtAction(nameof(GetById), new { productId = product.Id }, ProductResponse.From(product));
    }

    /// <summary>Active products available for credit sales, ordered by name. Optional name filter. Shopkeeper and Staff.</summary>
    [HttpGet]
    [Authorize(Roles = RoleSets.ShopkeeperOrStaff)]
    [ProducesResponseType<IReadOnlyList<ProductResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListActive([FromQuery] string? search, CancellationToken cancellationToken)
    {
        IReadOnlyList<Product> products = await productService.ListActiveAsync(search, cancellationToken);
        return Ok(products.Select(ProductResponse.From).ToList());
    }

    /// <summary>A single product, including deactivated ones. Shopkeeper and Staff.</summary>
    [HttpGet("{productId:int}")]
    [Authorize(Roles = RoleSets.ShopkeeperOrStaff)]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int productId, CancellationToken cancellationToken)
    {
        return Ok(ProductResponse.From(await productService.GetAsync(productId, cancellationToken)));
    }

    /// <summary>Updates name, unit and price. Earlier sales keep their original details. Shopkeeper only.</summary>
    [HttpPut("{productId:int}")]
    [Authorize(Roles = UserRoles.Shopkeeper)]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(int productId, SaveProductRequest request, CancellationToken cancellationToken)
    {
        Product current = await productService.GetAsync(productId, cancellationToken);
        Product product = await productService.UpdateAsync(
            productId, request.Name, request.Unit ?? current.Unit, request.SellingPrice!.Value, User.GetCaller(), cancellationToken);
        return Ok(ProductResponse.From(product));
    }

    /// <summary>Deactivates a product: it is no longer offered for new sales. Shopkeeper only.</summary>
    [HttpPost("{productId:int}/deactivate")]
    [Authorize(Roles = UserRoles.Shopkeeper)]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Deactivate(int productId, CancellationToken cancellationToken)
    {
        return Ok(ProductResponse.From(await productService.DeactivateAsync(productId, User.GetCaller(), cancellationToken)));
    }
}
