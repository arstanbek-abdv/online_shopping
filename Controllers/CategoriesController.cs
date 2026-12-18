using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using online_shopping.Data;
using online_shopping.Dtos;
using online_shopping.Models;

namespace online_shopping.Controllers;

[ApiController]
[Route("api/categories")]
// Категории. Читать может любой, менять — только Admin.
public class CategoriesController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly IWebHostEnvironment _environment;

    public CategoriesController(ApplicationDbContext db, IWebHostEnvironment environment)
    {
        _db = db;
        _environment = environment;
    }

    [HttpGet]
    public async Task<ActionResult<List<CategoryResponse>>> GetAll()
    {
        var categories = await _db.Categories
            .AsNoTracking()
            .OrderBy(category => category.Name)
            .Select(category => new CategoryResponse
            {
                Id = category.Id,
                Name = category.Name,
                Description = category.Description
            })
            .ToListAsync();

        return Ok(categories);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<CategoryResponse>> GetById(int id)
    {
        var category = await _db.Categories
            .AsNoTracking()
            .Where(category => category.Id == id)
            .Select(category => new CategoryResponse
            {
                Id = category.Id,
                Name = category.Name,
                Description = category.Description
            })
            .FirstOrDefaultAsync();

        if (category is null)
        {
            return NotFound(new { message = "Category not found." });
        }

        return Ok(category);
    }

    [HttpPost]
    [Authorize(Roles = DbSeeder.AdminRole)]
    public async Task<ActionResult<CategoryResponse>> Create(CategoryRequest request)
    {
        var category = new Category
        {
            Name = request.Name.Trim(),
            Description = Normalize(request.Description)
        };

        _db.Categories.Add(category);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetById), new { id = category.Id }, Map(category));
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = DbSeeder.AdminRole)]
    public async Task<ActionResult<CategoryResponse>> Update(int id, CategoryRequest request)
    {
        var category = await _db.Categories.FirstOrDefaultAsync(category => category.Id == id);
        if (category is null)
        {
            return NotFound(new { message = "Category not found." });
        }

        category.Name = request.Name.Trim();
        category.Description = Normalize(request.Description);
        await _db.SaveChangesAsync();

        return Ok(Map(category));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = DbSeeder.AdminRole)]
    public async Task<IActionResult> Delete(int id)
    {
        var category = await _db.Categories.FirstOrDefaultAsync(category => category.Id == id);
        if (category is null)
        {
            return NotFound(new { message = "Category not found." });
        }

        var products = await _db.Products.Where(product => product.CategoryId == id).ToListAsync();
        if (products.Count > 0)
        {
            var productIds = products.Select(product => product.Id).ToList();
            var orderedIds = await _db.OrderItems
                .Where(item => productIds.Contains(item.ProductId))
                .Select(item => item.ProductId)
                .Distinct()
                .ToListAsync();

            if (orderedIds.Count > 0)
            {
                var names = string.Join(", ", products.Where(product => orderedIds.Contains(product.Id)).Select(product => product.Name));
                return Conflict(new { message = $"Move these ordered products to another category first: {names}." });
            }

            var cartItems = await _db.CartItems.Where(item => productIds.Contains(item.ProductId)).ToListAsync();
            _db.CartItems.RemoveRange(cartItems);
            _db.Products.RemoveRange(products);
        }

        _db.Categories.Remove(category);
        await _db.SaveChangesAsync();
        foreach (var product in products)
        {
            DeleteStoredImage(product.ImageUrl);
        }

        return Ok(new { message = "Category deleted." });
    }

    private static CategoryResponse Map(Category category) => new()
    {
        Id = category.Id,
        Name = category.Name,
        Description = category.Description
    };

    private static string? Normalize(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    private void DeleteStoredImage(string? imageUrl)
    {
        if (string.IsNullOrWhiteSpace(imageUrl) ||
            !imageUrl.StartsWith("/images/products/", StringComparison.Ordinal))
        {
            return;
        }

        var root = Path.GetFullPath(Path.Combine(_environment.WebRootPath, "images", "products"));
        var fullPath = Path.GetFullPath(Path.Combine(root, imageUrl["/images/products/".Length..]));
        if (fullPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
            System.IO.File.Exists(fullPath))
        {
            System.IO.File.Delete(fullPath);
        }
    }
}
