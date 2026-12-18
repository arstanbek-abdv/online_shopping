using System.ComponentModel.DataAnnotations;

namespace online_shopping.Dtos;

// Корзина в JSON. Сумма считается по текущей цене товара.
public class AddCartItemRequest
{
    [Range(1, int.MaxValue)]
    public int ProductId { get; set; }

    [Range(1, int.MaxValue)]
    public int Quantity { get; set; }
}

public class UpdateCartItemRequest
{
    [Range(1, int.MaxValue)]
    public int Quantity { get; set; }
}

public class CartItemResponse
{
    public int Id { get; set; }

    public int ProductId { get; set; }

    public string ProductName { get; set; } = string.Empty;

    public decimal UnitPrice { get; set; }

    public int StockQuantity { get; set; }

    public int Quantity { get; set; }

    public decimal LineTotal { get; set; }
}

public class CartResponse
{
    public int Id { get; set; }

    public decimal TotalAmount { get; set; }

    public List<CartItemResponse> Items { get; set; } = [];
}
