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
[Route("api/users")]
[Authorize(Policy = Policies.AdminOnly)]
public class UsersController : ControllerBase
{
    private readonly AppDbContext _db;

    public UsersController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PagedResult<UserListItemDto>>> GetAll([FromQuery] PageQuery query, CancellationToken ct)
    {
        return await _db.Users
            .OrderBy(u => u.Id)
            .Select(u => new UserListItemDto(u.Id, u.Email, u.Role.Name, u.IsActive, u.CreatedAt))
            .ToPagedResultAsync(query, ct);
    }

    [HttpPut("{id:int}/role")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ChangeRole(int id, ChangeRoleDto dto, CancellationToken ct)
    {
        var user = await _db.Users.FindAsync([id], ct)
            ?? throw new NotFoundException("Користувач", id);

        // Інакше в системі може не лишитися жодного адміністратора
        if (id == User.GetUserId() && dto.Role != RoleNames.Admin)
        {
            throw new ConflictException("Не можна зняти роль Admin із себе");
        }

        var role = await _db.Roles.FirstAsync(r => r.Name == dto.Role, ct);
        user.RoleId = role.Id;
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }
}
