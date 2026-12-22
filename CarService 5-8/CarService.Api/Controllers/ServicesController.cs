using CarService.Api.Auth;
using CarService.Api.Dtos;
using CarService.Api.Errors;
using CarService.Api.Extensions;
using CarService.DAL.Data;
using CarService.DAL.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CarService.Api.Controllers;

[ApiController]
[Route("api/services")]
[Authorize(Policy = Policies.AdminOnly)]
public class ServicesController : ControllerBase
{
    private readonly AppDbContext _db;

    public ServicesController(AppDbContext db)
    {
        _db = db;
    }

    // GET /api/services?categoryId=2&search=масло&sortBy=price&desc=true&page=1
    [AllowAnonymous]
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<ServiceListItemDto>>> GetAll([FromQuery] ServiceQuery query, CancellationToken ct)
    {
        IQueryable<Service> services = _db.Services;

        if (query.CategoryId is not null)
        {
            services = services.Where(s => s.ServiceCategoryId == query.CategoryId);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim().ToLower();
            services = services.Where(s => s.Name.ToLower().Contains(search) || s.Code.ToLower().Contains(search));
        }

        services = (query.SortBy, query.Desc) switch
        {
            ("price", false) => services.OrderBy(s => s.Price).ThenBy(s => s.Id),
            ("price", true) => services.OrderByDescending(s => s.Price).ThenBy(s => s.Id),
            ("normHours", false) => services.OrderBy(s => s.NormHours).ThenBy(s => s.Id),
            ("normHours", true) => services.OrderByDescending(s => s.NormHours).ThenBy(s => s.Id),
            (_, true) => services.OrderByDescending(s => s.Code).ThenBy(s => s.Id),
            _ => services.OrderBy(s => s.Code).ThenBy(s => s.Id),
        };

        return await services
            .Select(s => new ServiceListItemDto(s.Id, s.Code, s.Name, s.ServiceCategory.Name, s.Price, s.NormHours))
            .ToPagedResultAsync(query, ct);
    }

    [AllowAnonymous]
    [HttpGet("{id:int}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ServiceDetailsDto>> GetById(int id, CancellationToken ct)
    {
        var service = await _db.Services
            .Where(s => s.Id == id)
            .Select(s => new ServiceDetailsDto(
                s.Id, s.Code, s.Name, s.Price, s.NormHours, s.ServiceCategoryId, s.ServiceCategory.Name))
            .FirstOrDefaultAsync(ct);

        return service ?? throw new NotFoundException("Послуга", id);
    }

    [AllowAnonymous]
    [HttpGet("by-code/{code}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ServiceDetailsDto>> GetByCode(string code, CancellationToken ct)
    {
        var normalized = code.Trim().ToUpperInvariant();
        var service = await _db.Services
            .Where(s => s.Code == normalized)
            .Select(s => new ServiceDetailsDto(
                s.Id, s.Code, s.Name, s.Price, s.NormHours, s.ServiceCategoryId, s.ServiceCategory.Name))
            .FirstOrDefaultAsync(ct);

        return service ?? throw new NotFoundException("Послуга з кодом", normalized);
    }

    [HttpPost]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ServiceDto>> Create(SaveServiceDto dto, CancellationToken ct)
    {
        await EnsureCategoryExistsAsync(dto.ServiceCategoryId, ct);
        await EnsureCodeIsFreeAsync(dto.Code, null, ct);

        var service = new Service
        {
            ServiceCategoryId = dto.ServiceCategoryId,
            Code = dto.Code,
            Name = dto.Name,
            Price = dto.Price,
            NormHours = dto.NormHours,
        };
        _db.Services.Add(service);
        await _db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(GetById), new { id = service.Id }, service.ToDto());
    }

    [HttpPut("{id:int}")]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(int id, SaveServiceDto dto, CancellationToken ct)
    {
        var service = await _db.Services.FindAsync([id], ct)
            ?? throw new NotFoundException("Послуга", id);
        await EnsureCategoryExistsAsync(dto.ServiceCategoryId, ct);
        await EnsureCodeIsFreeAsync(dto.Code, id, ct);

        service.ServiceCategoryId = dto.ServiceCategoryId;
        service.Code = dto.Code;
        service.Name = dto.Name;
        service.Price = dto.Price;
        service.NormHours = dto.NormHours;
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
        var service = await _db.Services.FindAsync([id], ct)
            ?? throw new NotFoundException("Послуга", id);

        if (await _db.WorkOrderLines.AnyAsync(l => l.ServiceId == id, ct))
        {
            throw new ConflictException($"Послугу {service.Code} не можна видалити: вона є в замовленнях на ремонт");
        }

        _db.Services.Remove(service);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task EnsureCategoryExistsAsync(int categoryId, CancellationToken ct)
    {
        if (!await _db.ServiceCategories.AnyAsync(c => c.Id == categoryId, ct))
        {
            throw new NotFoundException("Категорія", categoryId);
        }
    }

    private async Task EnsureCodeIsFreeAsync(string code, int? exceptId, CancellationToken ct)
    {
        if (await _db.Services.AnyAsync(s => s.Code == code && s.Id != exceptId, ct))
        {
            throw new ConflictException($"Послуга з кодом {code} уже існує");
        }
    }
}
