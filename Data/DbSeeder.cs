using Microsoft.AspNetCore.Identity;
using online_shopping.Models;

namespace online_shopping.Data;

// Создаёт роли и администратора из AdminSeed. Регистрация админом не делает.
public static class DbSeeder
{
    public const string AdminRole = "Admin";
    public const string CustomerRole = "Customer";

    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<int>>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();

        foreach (var role in new[] { AdminRole, CustomerRole })
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                var roleResult = await roleManager.CreateAsync(new IdentityRole<int>(role));
                if (!roleResult.Succeeded)
                {
                    throw new InvalidOperationException(FormatErrors(roleResult));
                }
            }
        }

        var email = configuration["AdminSeed:Email"];
        var userName = configuration["AdminSeed:UserName"];
        var password = configuration["AdminSeed:Password"];
        if (string.IsNullOrWhiteSpace(email) ||
            string.IsNullOrWhiteSpace(userName) ||
            string.IsNullOrWhiteSpace(password))
        {
            return;
        }

        var admin = await userManager.FindByEmailAsync(email);
        if (admin is null)
        {
            admin = new ApplicationUser
            {
                UserName = userName,
                Email = email,
                EmailConfirmed = true
            };

            var createResult = await userManager.CreateAsync(admin, password);
            if (!createResult.Succeeded)
            {
                throw new InvalidOperationException(FormatErrors(createResult));
            }

            db.Carts.Add(new Cart { UserId = admin.Id });
            await db.SaveChangesAsync();
        }

        if (!await userManager.IsInRoleAsync(admin, AdminRole))
        {
            var addRoleResult = await userManager.AddToRoleAsync(admin, AdminRole);
            if (!addRoleResult.Succeeded)
            {
                throw new InvalidOperationException(FormatErrors(addRoleResult));
            }
        }
    }

    private static string FormatErrors(IdentityResult result) =>
        string.Join("; ", result.Errors.Select(error => error.Description));
}
