using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using online_shopping.Data;
using online_shopping.Dtos;
using online_shopping.Models;

namespace online_shopping.Controllers;

[ApiController]
[Route("api/products")]
// Товары, картинки и скрытие из витрины. Проданные товары не стираются.
public class ProductsController : ControllerBase
{
    private const long MaxImageBytes = 2 * 1024 * 1024;

    private static readonly Dictionary<string, string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = ".jpg",
        ["image/png"] = ".png",
        ["image/webp"] = ".webp",
        ["image/gif"] = ".gif"
    };

    private readonly ApplicationDbContext _db;
    private readonly IWebHostEnvironment _environment;

    public ProductsController(ApplicationDbContext db, IWebHostEnvironment environment)
    {
        _db = db;
        _environment = environment;
    }

    [HttpGet]
    public async Task<ActionResult<List<ProductResponse>>> GetAll([FromQuery] bool includeHidden = false)
    {
        var productsQuery = _db.Products.AsNoTracking();
        if (!includeHidden || !User.IsInRole(DbSeeder.AdminRole))
        {
            productsQuery = productsQuery.Where(product => product.IsListed);
        }

        var products = await productsQuery
            .OrderBy(product => product.Name)
            .Select(product => new ProductResponse
            {
                Id = product.Id,
                Name = product.Name,
                Description = product.Description,
                Price = product.Price,
                StockQuantity = product.StockQuantity,
                ImageUrl = product.ImageUrl,
                IsListed = product.IsListed,
                CategoryId = product.CategoryId,
                CategoryName = product.Category.Name
            })
            .ToListAsync();

        return Ok(products);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ProductResponse>> GetById(int id)
    {
        var isAdmin = User.IsInRole(DbSeeder.AdminRole);
        var product = await _db.Products
            .AsNoTracking()
            .Where(product => product.Id == id && (product.IsListed || isAdmin))
            .Select(product => new ProductResponse
            {
                Id = product.Id,
                Name = product.Name,
                Description = product.Description,
                Price = product.Price,
                StockQuantity = product.StockQuantity,
                ImageUrl = product.ImageUrl,
                IsListed = product.IsListed,
                CategoryId = product.CategoryId,
                CategoryName = product.Category.Name
            })
            .FirstOrDefaultAsync();

        if (product is null)
        {
            return NotFound(new { message = "Product not found." });
        }

        return Ok(product);
    }

    [HttpPost]
    [Authorize(Roles = DbSeeder.AdminRole)]
    public async Task<ActionResult<ProductResponse>> Create(ProductRequest request)
    {
        if (!await _db.Categories.AnyAsync(category => category.Id == request.CategoryId))
        {
            return BadRequest(new { message = "Category not found." });
        }

        var product = new Product
        {
            Name = request.Name.Trim(),
            Description = request.Description.Trim(),
            Price = request.Price,
            StockQuantity = request.StockQuantity,
            ImageUrl = Normalize(request.ImageUrl),
            CategoryId = request.CategoryId
        };

        _db.Products.Add(product);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetById), new { id = product.Id }, await MapAsync(product.Id));
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = DbSeeder.AdminRole)]
    public async Task<ActionResult<ProductResponse>> Update(int id, ProductRequest request)
    {
        var product = await _db.Products.FirstOrDefaultAsync(product => product.Id == id);
        if (product is null)
        {
            return NotFound(new { message = "Product not found." });
        }

        if (!await _db.Categories.AnyAsync(category => category.Id == request.CategoryId))
        {
            return BadRequest(new { message = "Category not found." });
        }

        product.Name = request.Name.Trim();
        product.Description = request.Description.Trim();
        product.Price = request.Price;
        product.StockQuantity = request.StockQuantity;
        product.CategoryId = request.CategoryId;
        await _db.SaveChangesAsync();

        return Ok(await MapAsync(product.Id));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = DbSeeder.AdminRole)]
    public async Task<IActionResult> Delete(int id)
    {
        var product = await _db.Products.FirstOrDefaultAsync(product => product.Id == id);
        if (product is null)
        {
            return NotFound(new { message = "Product not found." });
        }

        var cartItems = await _db.CartItems.Where(item => item.ProductId == id).ToListAsync();
        _db.CartItems.RemoveRange(cartItems);

        var wasOrdered = await _db.OrderItems.AnyAsync(item => item.ProductId == id);
        if (wasOrdered)
        {
            if (!product.IsListed)
            {
                return Conflict(new { message = "This product is already hidden. Past orders still reference it, so it cannot be erased." });
            }

            product.IsListed = false;
            await _db.SaveChangesAsync();
            return Ok(new { message = "Removed from the shop. Past orders still show this product." });
        }

        var imageUrl = product.ImageUrl;
        _db.Products.Remove(product);
        await _db.SaveChangesAsync();
        DeleteStoredImage(imageUrl);
        return Ok(new { message = "Product deleted." });
    }

    [HttpPost("{id:int}/relist")]
    [Authorize(Roles = DbSeeder.AdminRole)]
    public async Task<ActionResult<ProductResponse>> Relist(int id)
    {
        var product = await _db.Products.FirstOrDefaultAsync(existing => existing.Id == id);
        if (product is null)
        {
            return NotFound(new { message = "Product not found." });
        }

        product.IsListed = true;
        await _db.SaveChangesAsync();
        return Ok(await MapAsync(product.Id));
    }

    [HttpPost("{id:int}/image")]
    [Authorize(Roles = DbSeeder.AdminRole)]
    [RequestSizeLimit(MaxImageBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxImageBytes)]
    public async Task<ActionResult<ProductResponse>> UploadImage(int id, IFormFile? file)
    {
        var product = await _db.Products.FirstOrDefaultAsync(product => product.Id == id);
        if (product is null)
        {
            return NotFound(new { message = "Product not found." });
        }

        if (file is null || file.Length == 0)
        {
            return BadRequest(new { message = "Choose an image file." });
        }

        if (file.Length > MaxImageBytes)
        {
            return BadRequest(new { message = "Image must be 2 MB or smaller." });
        }

        if (!ImageExtensions.TryGetValue(file.ContentType, out var extension))
        {
            return BadRequest(new { message = "Use a JPEG, PNG, WEBP, or GIF image." });
        }

        var directory = Path.Combine(_environment.WebRootPath, "images", "products");
        Directory.CreateDirectory(directory);
        var fileName = $"{id}-{Guid.NewGuid():N}{extension}";
        var physicalPath = Path.Combine(directory, fileName);

        await using (var stream = System.IO.File.Create(physicalPath))
        {
            await file.CopyToAsync(stream);
        }

        var previousUrl = product.ImageUrl;
        product.ImageUrl = $"/images/products/{fileName}";
        try
        {
            await _db.SaveChangesAsync();
        }
        catch
        {
            System.IO.File.Delete(physicalPath);
            throw;
        }

        DeleteStoredImage(previousUrl);
        return Ok(await MapAsync(product.Id));
    }

    [HttpDelete("{id:int}/image")]
    [Authorize(Roles = DbSeeder.AdminRole)]
    public async Task<IActionResult> DeleteImage(int id)
    {
        var product = await _db.Products.FirstOrDefaultAsync(product => product.Id == id);
        if (product is null)
        {
            return NotFound(new { message = "Product not found." });
        }

        var imageUrl = product.ImageUrl;
        product.ImageUrl = null;
        await _db.SaveChangesAsync();
        DeleteStoredImage(imageUrl);
        return NoContent();
    }

    private async Task<ProductResponse> MapAsync(int id)
    {
        return await _db.Products
            .AsNoTracking()
            .Where(product => product.Id == id)
            .Select(product => new ProductResponse
            {
                Id = product.Id,
                Name = product.Name,
                Description = product.Description,
                Price = product.Price,
                StockQuantity = product.StockQuantity,
                ImageUrl = product.ImageUrl,
                IsListed = product.IsListed,
                CategoryId = product.CategoryId,
                CategoryName = product.Category.Name
            })
            .FirstAsync();
    }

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
        var relative = imageUrl["/images/products/".Length..];
        var fullPath = Path.GetFullPath(Path.Combine(root, relative));
        if (!fullPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
            !System.IO.File.Exists(fullPath))
        {
            return;
        }

        System.IO.File.Delete(fullPath);
    }
}
