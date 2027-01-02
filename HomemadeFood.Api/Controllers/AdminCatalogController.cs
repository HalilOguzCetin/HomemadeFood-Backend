using HomemadeFood.Api.Constants;
using HomemadeFood.Api.Data;
using HomemadeFood.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HomemadeFood.Api.Controllers;

[ApiController]
[Route("api/Admin/catalog")]
[Authorize(Roles = UserRoles.Admin)]
public sealed class AdminCatalogController(AppDbContext db) : ControllerBase
{
    public sealed record CategoryInput(string Name, string Description, bool IsActive);

    [HttpGet("categories")]
    public async Task<IActionResult> Categories() => Ok(new { success = true, data = await db.Categories.AsNoTracking()
        .OrderBy(x => x.Name).Select(x => new { x.Id, x.Name, x.Description, x.IsActive, foodCount = x.Foods.Count })
        .ToListAsync() });

    [HttpPost("categories")]
    public async Task<IActionResult> CreateCategory([FromBody] CategoryInput input)
    {
        var error = Validate(input);
        if (error != null) return BadRequest(new { message = error });
        var name = input.Name.Trim();
        if (await db.Categories.AnyAsync(x => x.Name == name)) return Conflict(new { message = "Bu kategori adı kullanılıyor." });
        var category = new Category { Name = name, Description = input.Description.Trim(), IsActive = input.IsActive };
        db.Categories.Add(category);
        await db.SaveChangesAsync();
        return Ok(new { success = true, data = new { category.Id, category.Name, category.Description, category.IsActive, foodCount = 0 } });
    }

    [HttpPut("categories/{id:int:min(1)}")]
    public async Task<IActionResult> UpdateCategory(int id, [FromBody] CategoryInput input)
    {
        var error = Validate(input);
        if (error != null) return BadRequest(new { message = error });
        var category = await db.Categories.FirstOrDefaultAsync(x => x.Id == id);
        if (category == null) return NotFound(new { message = "Kategori bulunamadı." });
        var name = input.Name.Trim();
        if (await db.Categories.AnyAsync(x => x.Id != id && x.Name == name)) return Conflict(new { message = "Bu kategori adı kullanılıyor." });
        category.Name = name;
        category.Description = input.Description.Trim();
        category.IsActive = input.IsActive;
        await db.SaveChangesAsync();
        return Ok(new { success = true, data = new { category.Id, category.Name, category.Description, category.IsActive, foodCount = await db.Foods.CountAsync(x => x.CategoryId == id) } });
    }

    [HttpGet("foods")]
    public async Task<IActionResult> Foods([FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null, [FromQuery] int? categoryId = null, [FromQuery] bool? isAvailable = null)
    {
        if (page is < 1 or > 1000000 || pageSize is < 1 or > 50 || search?.Length > 100 || categoryId is <= 0)
            return BadRequest(new { message = "Geçersiz liste filtresi." });
        var query = db.Foods.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search)) query = query.Where(x => x.Name.Contains(search.Trim()));
        if (categoryId.HasValue) query = query.Where(x => x.CategoryId == categoryId);
        if (isAvailable.HasValue) query = query.Where(x => x.IsAvailable == isAvailable);
        var total = await query.CountAsync();
        var rows = await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new { x.Id, x.Name, x.Price, x.UnitType, x.DailyCapacity, x.IsAvailable, x.ImageUrl,
                x.ProducerProfileId, businessName = x.ProducerProfile.BusinessName, x.CategoryId, categoryName = x.Category.Name })
            .ToListAsync();
        return Ok(new { success = true, data = new { rows, total, page, pageSize } });
    }

    [HttpGet("foods/{id:int:min(1)}")]
    public async Task<IActionResult> Food(int id)
    {
        var item = await db.Foods.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.Id, x.Name, x.Description, x.Ingredients, x.Price, x.UnitType, x.DailyCapacity,
                x.IsAvailable, x.ImageUrl, x.PreparationTimeMinutes, x.MinimumOrderLeadTimeMinutes,
                x.ProducerProfileId, businessName = x.ProducerProfile.BusinessName, x.CategoryId, categoryName = x.Category.Name,
                allergens = x.Allergens.Select(a => a.AllergenCode).ToList() })
            .FirstOrDefaultAsync();
        return item == null ? NotFound(new { message = "Yemek bulunamadı." }) : Ok(new { success = true, data = item });
    }

    private static string? Validate(CategoryInput? input)
    {
        if (input == null || string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > 100)
            return "Kategori adı 1–100 karakter olmalıdır.";
        if (input.Description == null || input.Description.Trim().Length > 500)
            return "Açıklama en fazla 500 karakter olmalıdır.";
        return null;
    }
}
