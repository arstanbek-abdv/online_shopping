using Microsoft.AspNetCore.Identity;

namespace online_shopping.Models;

// Пользователь Identity. Пароль хранит сам Identity, здесь только связи.
public class ApplicationUser : IdentityUser<int>
{
    public Cart? Cart { get; set; }

    public ICollection<Order> Orders { get; set; } = new List<Order>();
}
