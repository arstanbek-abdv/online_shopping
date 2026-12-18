using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using online_shopping.Data;
using online_shopping.Dtos;
using online_shopping.Extensions;
using online_shopping.Models;

namespace online_shopping.Controllers;

[ApiController]
[Authorize]
[Route("api/cart")]
// Корзина текущего пользователя. Id берётся из JWT, не из запроса.
public class CartController : ControllerBase
{
    private readonly ApplicationDbContext _db;

    public CartController(ApplicationDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<ActionResult<CartResponse>> Get()
    {
        var cart = await GetOrCreateCartAsync(User.GetUserId());
        return Ok(await BuildResponseAsync(cart.Id));
    }

    [HttpPost("items")]
    public async Task<ActionResult<CartResponse>> AddItem(AddCartItemRequest request)
    {
        var product = await _db.Products.FirstOrDefaultAsync(product => product.Id == request.ProductId);
        if (product is null || !product.IsListed)
        {
            return NotFound(new { message = "Product not found." });
        }

        var cart = await GetOrCreateCartAsync(User.GetUserId());
        var existing = await _db.CartItems
            .FirstOrDefaultAsync(item => item.CartId == cart.Id && item.ProductId == product.Id);

        var newQuantity = (existing?.Quantity ?? 0) + request.Quantity;
        if (newQuantity > product.StockQuantity)
        {
            return BadRequest(new { message = "Requested quantity exceeds available stock." });
        }

        if (existing is null)
        {
            _db.CartItems.Add(new CartItem
            {
                CartId = cart.Id,
                ProductId = product.Id,
                Quantity = request.Quantity
            });
        }
        else
        {
            existing.Quantity = newQuantity;
        }

        await _db.SaveChangesAsync();
        return Ok(await BuildResponseAsync(cart.Id));
    }

    [HttpPut("items/{id:int}")]
    public async Task<ActionResult<CartResponse>> UpdateItem(int id, UpdateCartItemRequest request)
    {
        var userId = User.GetUserId();
        var item = await _db.CartItems
            .Include(cartItem => cartItem.Product)
            .Include(cartItem => cartItem.Cart)
            .FirstOrDefaultAsync(cartItem => cartItem.Id == id && cartItem.Cart.UserId == userId);

        if (item is null)
        {
            return NotFound(new { message = "Cart item not found." });
        }

        if (request.Quantity > item.Product.StockQuantity)
        {
            return BadRequest(new { message = "Requested quantity exceeds available stock." });
        }

        item.Quantity = request.Quantity;
        await _db.SaveChangesAsync();
        return Ok(await BuildResponseAsync(item.CartId));
    }

    [HttpDelete("items/{id:int}")]
    public async Task<ActionResult<CartResponse>> RemoveItem(int id)
    {
        var userId = User.GetUserId();
        var item = await _db.CartItems
            .Include(cartItem => cartItem.Cart)
            .FirstOrDefaultAsync(cartItem => cartItem.Id == id && cartItem.Cart.UserId == userId);

        if (item is null)
        {
            return NotFound(new { message = "Cart item not found." });
        }

        var cartId = item.CartId;
        _db.CartItems.Remove(item);
        await _db.SaveChangesAsync();
        return Ok(await BuildResponseAsync(cartId));
    }

    private async Task<Cart> GetOrCreateCartAsync(int userId)
    {
        var cart = await _db.Carts.FirstOrDefaultAsync(existing => existing.UserId == userId);
        if (cart is not null)
        {
            return cart;
        }

        cart = new Cart { UserId = userId };
        _db.Carts.Add(cart);
        await _db.SaveChangesAsync();
        return cart;
    }

    private async Task<CartResponse> BuildResponseAsync(int cartId)
    {
        var cart = await _db.Carts
            .AsNoTracking()
            .Include(existing => existing.Items)
            .ThenInclude(item => item.Product)
            .FirstAsync(existing => existing.Id == cartId);

        var items = cart.Items
            .OrderBy(item => item.Id)
            .Select(item => new CartItemResponse
            {
                Id = item.Id,
                ProductId = item.ProductId,
                ProductName = item.Product.Name,
                UnitPrice = item.Product.Price,
                StockQuantity = item.Product.StockQuantity,
                Quantity = item.Quantity,
                LineTotal = item.Product.Price * item.Quantity
            })
            .ToList();

        return new CartResponse
        {
            Id = cart.Id,
            TotalAmount = items.Sum(item => item.LineTotal),
            Items = items
        };
    }
}
