using CarService.Api.Auth;
using CarService.Api.Dtos;
using CarService.Api.Errors;
using CarService.DAL.Data;
using CarService.DAL.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CarService.Api.Controllers;

[ApiController]
[Route("api/service-categories")]
[Authorize(Policy = Policies.AdminOnly)]
public class ServiceCategoriesController : ControllerBase
{
    private readonly AppDbContext _db;

    public ServiceCategoriesController(AppDbContext db)
    {
        _db = db;
    }

    [AllowAnonymous]
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<List<ServiceCategoryDto>>> GetAll(CancellationToken ct)
    {
        return await _db.ServiceCategories
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new ServiceCategoryDto(c.Id, c.Name, c.Description))
            .ToListAsync(ct);
    }

    [AllowAnonymous]
    [HttpGet("{id:int}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ServiceCategoryDto>> GetById(int id, CancellationToken ct)
    {
        var category = await _db.ServiceCategories.FindAsync([id], ct)
            ?? throw new NotFoundException("Категорія", id);
        return category.ToDto();
    }

    [AllowAnonymous]
    [HttpGet("{id:int}/services")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<List<ServiceListItemDto>>> GetServices(int id, CancellationToken ct)
    {
        if (!await _db.ServiceCategories.AnyAsync(c => c.Id == id, ct))
        {
            throw new NotFoundException("Категорія", id);
        }

        return await _db.Services
            .Where(s => s.ServiceCategoryId == id)
            .OrderBy(s => s.Code)
            .Select(s => new ServiceListItemDto(s.Id, s.Code, s.Name, s.ServiceCategory.Name, s.Price, s.NormHours))
            .ToListAsync(ct);
    }

    [HttpPost]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ServiceCategoryDto>> Create(SaveServiceCategoryDto dto, CancellationToken ct)
    {
        await EnsureNameIsFreeAsync(dto.Name, null, ct);

        var category = new ServiceCategory { Name = dto.Name, Description = dto.Description };
        _db.ServiceCategories.Add(category);
        await _db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(GetById), new { id = category.Id }, category.ToDto());
    }

    [HttpPut("{id:int}")]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(int id, SaveServiceCategoryDto dto, CancellationToken ct)
    {
        var category = await _db.ServiceCategories.FindAsync([id], ct)
            ?? throw new NotFoundException("Категорія", id);
        await EnsureNameIsFreeAsync(dto.Name, id, ct);

        category.Name = dto.Name;
        category.Description = dto.Description;
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var category = await _db.ServiceCategories.FindAsync([id], ct)
            ?? throw new NotFoundException("Категорія", id);

        if (await _db.Services.AnyAsync(s => s.ServiceCategoryId == id, ct))
        {
            throw new ConflictException($"Категорію «{category.Name}» не можна видалити: у ній є послуги");
        }

        _db.ServiceCategories.Remove(category);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task EnsureNameIsFreeAsync(string name, int? exceptId, CancellationToken ct)
    {
        if (await _db.ServiceCategories.AnyAsync(c => c.Name == name && c.Id != exceptId, ct))
        {
            throw new ConflictException($"Категорія з назвою «{name}» уже існує");
        }
    }
}
