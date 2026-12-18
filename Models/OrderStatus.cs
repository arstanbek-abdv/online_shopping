namespace online_shopping.Models;

// Статус заказа. Отмена возвращает товар на склад.
public enum OrderStatus
{
    Pending,
    Shipped,
    Delivered,
    Cancelled
}
