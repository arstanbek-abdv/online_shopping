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
[Route("api/orders")]
// Заказ: проверка склада, снимок цен и очистка корзины в одной транзакции.
public class OrdersController : ControllerBase
{
    private readonly ApplicationDbContext _db;

    public OrdersController(ApplicationDbContext db)
    {
        _db = db;
    }

    [HttpPost]
    public async Task<ActionResult<OrderResponse>> Create()
    {
        var userId = User.GetUserId();
        await using var transaction = await _db.Database.BeginTransactionAsync();

        var cart = await _db.Carts
            .Include(existing => existing.Items)
            .FirstOrDefaultAsync(existing => existing.UserId == userId);

        if (cart is null || cart.Items.Count == 0)
        {
            return BadRequest(new { message = "The cart is empty." });
        }

        var productIds = cart.Items.Select(item => item.ProductId).ToList();
        var products = await _db.Products
            .AsNoTracking()
            .Where(product => productIds.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id);

        foreach (var item in cart.Items)
        {
            if (!products.TryGetValue(item.ProductId, out var product) || !product.IsListed)
            {
                return BadRequest(new { message = "A product in the cart is no longer available." });
            }

            if (item.Quantity <= 0)
            {
                return BadRequest(new { message = "Cart item quantity must be greater than zero." });
            }

            if (item.Quantity > product.StockQuantity)
            {
                return BadRequest(new { message = $"Not enough stock for '{product.Name}'." });
            }
        }

        var order = new Order
        {
            UserId = userId,
            CreatedAt = DateTime.UtcNow,
            Status = OrderStatus.Pending
        };

        foreach (var item in cart.Items)
        {
            var product = products[item.ProductId];
            order.Items.Add(new OrderItem
            {
                ProductId = item.ProductId,
                Quantity = item.Quantity,
                UnitPrice = product.Price
            });
        }

        order.TotalAmount = order.Items.Sum(item => item.Quantity * item.UnitPrice);
        _db.Orders.Add(order);

        foreach (var item in cart.Items)
        {
            var product = products[item.ProductId];
            var updated = await _db.Products
                .Where(existing => existing.Id == item.ProductId && existing.IsListed && existing.StockQuantity >= item.Quantity)
                .ExecuteUpdateAsync(setters =>
                    setters.SetProperty(
                        existing => existing.StockQuantity,
                        existing => existing.StockQuantity - item.Quantity));

            if (updated == 0)
            {
                await transaction.RollbackAsync();
                return BadRequest(new { message = $"Not enough stock for '{product.Name}'." });
            }
        }

        _db.CartItems.RemoveRange(cart.Items);
        await _db.SaveChangesAsync();
        await transaction.CommitAsync();

        var created = await OrderQuery().FirstAsync(existing => existing.Id == order.Id);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, Map(created));
    }

    [HttpGet]
    public async Task<ActionResult<List<OrderResponse>>> GetMine()
    {
        var userId = User.GetUserId();
        var orders = await OrderQuery()
            .Where(order => order.UserId == userId)
            .OrderByDescending(order => order.CreatedAt)
            .ToListAsync();

        return Ok(orders.Select(Map).ToList());
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<OrderResponse>> GetById(int id)
    {
        var userId = User.GetUserId();
        var isAdmin = User.IsInRole(DbSeeder.AdminRole);
        var order = await OrderQuery()
            .FirstOrDefaultAsync(existing => existing.Id == id && (isAdmin || existing.UserId == userId));

        if (order is null)
        {
            return NotFound(new { message = "Order not found." });
        }

        return Ok(Map(order));
    }

    [HttpGet("admin")]
    [Authorize(Roles = DbSeeder.AdminRole)]
    public async Task<ActionResult<List<OrderResponse>>> GetAll()
    {
        var orders = await OrderQuery()
            .OrderByDescending(order => order.CreatedAt)
            .ToListAsync();

        return Ok(orders.Select(Map).ToList());
    }

    [HttpPut("{id:int}/status")]
    [Authorize(Roles = DbSeeder.AdminRole)]
    public async Task<ActionResult<OrderResponse>> UpdateStatus(int id, UpdateOrderStatusRequest request)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync();
        var order = await _db.Orders
            .Include(existing => existing.Items)
            .FirstOrDefaultAsync(existing => existing.Id == id);
        if (order is null)
        {
            return NotFound(new { message = "Order not found." });
        }

        var nextStatus = request.Status!.Value;
        if (nextStatus == order.Status)
        {
            var unchanged = await OrderQuery().FirstAsync(existing => existing.Id == id);
            return Ok(Map(unchanged));
        }

        if (order.Status != OrderStatus.Cancelled && nextStatus == OrderStatus.Cancelled)
        {
            foreach (var item in order.Items)
            {
                await _db.Products
                    .Where(product => product.Id == item.ProductId)
                    .ExecuteUpdateAsync(setters =>
                        setters.SetProperty(product => product.StockQuantity, product => product.StockQuantity + item.Quantity));
            }
        }
        else if (order.Status == OrderStatus.Cancelled && nextStatus != OrderStatus.Cancelled)
        {
            foreach (var item in order.Items)
            {
                var updatedRows = await _db.Products
                    .Where(product => product.Id == item.ProductId && product.StockQuantity >= item.Quantity)
                    .ExecuteUpdateAsync(setters =>
                        setters.SetProperty(product => product.StockQuantity, product => product.StockQuantity - item.Quantity));
                if (updatedRows == 0)
                {
                    await transaction.RollbackAsync();
                    return BadRequest(new { message = "Not enough stock to reopen this order." });
                }
            }
        }

        order.Status = nextStatus;
        await _db.SaveChangesAsync();
        await transaction.CommitAsync();

        var updated = await OrderQuery().FirstAsync(existing => existing.Id == id);
        return Ok(Map(updated));
    }

    private IQueryable<Order> OrderQuery() =>
        _db.Orders
            .AsNoTracking()
            .Include(order => order.User)
            .Include(order => order.Items)
            .ThenInclude(item => item.Product);

    private static OrderResponse Map(Order order) => new()
    {
        Id = order.Id,
        UserId = order.UserId,
        UserEmail = order.User?.Email,
        CreatedAt = order.CreatedAt,
        Status = order.Status,
        TotalAmount = order.TotalAmount,
        Items = order.Items
            .OrderBy(item => item.Id)
            .Select(item => new OrderItemResponse
            {
                Id = item.Id,
                ProductId = item.ProductId,
                ProductName = item.Product.Name,
                Quantity = item.Quantity,
                UnitPrice = item.UnitPrice,
                LineTotal = item.Quantity * item.UnitPrice
            })
            .ToList()
    };
}
