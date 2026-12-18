using System.ComponentModel.DataAnnotations;
using online_shopping.Models;

namespace online_shopping.Dtos;

// Заказ в JSON. Клиент не передаёт цены и итог.
public class UpdateOrderStatusRequest
{
    [Required]
    public OrderStatus? Status { get; set; }
}

public class OrderItemResponse
{
    public int Id { get; set; }

    public int ProductId { get; set; }

    public string ProductName { get; set; } = string.Empty;

    public int Quantity { get; set; }

    public decimal UnitPrice { get; set; }

    public decimal LineTotal { get; set; }
}

public class OrderResponse
{
    public int Id { get; set; }

    public int UserId { get; set; }

    public string? UserEmail { get; set; }

    public DateTime CreatedAt { get; set; }

    public OrderStatus Status { get; set; }

    public decimal TotalAmount { get; set; }

    public List<OrderItemResponse> Items { get; set; } = [];
}
