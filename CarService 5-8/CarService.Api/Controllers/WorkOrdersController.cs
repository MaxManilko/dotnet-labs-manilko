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
[Route("api/work-orders")]
[Authorize]
public class WorkOrdersController : ControllerBase
{
    private static readonly WorkOrderStatus[] EditableStatuses = [WorkOrderStatus.New, WorkOrderStatus.InProgress];

    private readonly AppDbContext _db;

    public WorkOrdersController(AppDbContext db)
    {
        _db = db;
    }

    // Customer отримує лише свої замовлення, інші фільтри діють як звичайно
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<PagedResult<WorkOrderListItemDto>>> GetAll([FromQuery] WorkOrderQuery query, CancellationToken ct)
    {
        var ownClientId = await GetOwnClientIdAsync(ct);
        return await QueryOrdersAsync(query, ownClientId, ct);
    }

    [HttpGet("/api/me/work-orders")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<PagedResult<WorkOrderListItemDto>>> GetMine([FromQuery] WorkOrderQuery query, CancellationToken ct)
    {
        var clientId = await FindCurrentClientIdAsync(ct);
        if (clientId is null)
        {
            return new PagedResult<WorkOrderListItemDto>([], query.Page, query.PageSize, 0);
        }

        return await QueryOrdersAsync(query, clientId, ct);
    }

    [HttpGet("/api/clients/{clientId:int}/work-orders")]
    [Authorize(Policy = Policies.StaffOnly)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResult<WorkOrderListItemDto>>> GetByClient(
        int clientId, [FromQuery] WorkOrderQuery query, CancellationToken ct)
    {
        if (!await _db.Clients.AnyAsync(c => c.Id == clientId, ct))
        {
            throw new NotFoundException("Клієнт", clientId);
        }

        return await QueryOrdersAsync(query, clientId, ct);
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<WorkOrderDetailsDto>> GetById(int id, CancellationToken ct)
    {
        var order = await LoadDetailsAsync(id, ct) ?? throw new NotFoundException("Замовлення на ремонт", id);
        await EnsureOwnerAsync(order.ClientId, ct);
        return order;
    }

    // Клієнт оформлює замовлення на себе, майстер — на вказаного клієнта
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<WorkOrderDetailsDto>> Create(CreateWorkOrderDto dto, CancellationToken ct)
    {
        // Для Customer профіль береться з токена, поле з тіла ігнорується
        var clientId = await GetOwnClientIdAsync(ct) ?? dto.ClientId;
        if (clientId is null)
        {
            ModelState.AddModelError(nameof(dto.ClientId), "Вкажіть клієнта");
            return ValidationProblem();
        }

        if (!await _db.Clients.AnyAsync(c => c.Id == clientId, ct))
        {
            throw new NotFoundException("Клієнт", clientId);
        }

        var order = new WorkOrder
        {
            ClientId = clientId.Value,
            CarModel = dto.CarModel.Trim(),
            PlateNumber = dto.PlateNumber.Trim().ToUpper(),
            CreatedAt = DateTime.UtcNow,
            Status = WorkOrderStatus.New,
        };
        _db.WorkOrders.Add(order);
        await _db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(GetById), new { id = order.Id }, await LoadDetailsAsync(order.Id, ct));
    }

    // Роботи в замовлення додає лише майстер
    [HttpPost("{id:int}/services")]
    [Authorize(Policy = Policies.StaffOnly)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<WorkOrderLineDto>> AddLine(int id, AddWorkOrderLineDto dto, CancellationToken ct)
    {
        var order = await FindOrderAsync(id, ct);
        EnsureLinesEditable(order);

        var service = await _db.Services.FindAsync([dto.ServiceId], ct)
            ?? throw new NotFoundException("Послуга", dto.ServiceId);

        if (await _db.WorkOrderLines.AnyAsync(l => l.WorkOrderId == order.Id && l.ServiceId == service.Id, ct))
        {
            throw new ConflictException($"Послуга {service.Code} уже є в замовленні {order.Id}");
        }

        var line = new WorkOrderLine
        {
            WorkOrderId = order.Id,
            ServiceId = service.Id,
            Price = service.Price,
            Comment = dto.Comment,
        };
        _db.WorkOrderLines.Add(line);
        await _db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(GetById), new { id = order.Id },
            new WorkOrderLineDto(line.Id, service.Id, service.Code, service.Name, line.Price, line.Comment));
    }

    [HttpPut("{id:int}/services/{lineId:int}")]
    [Authorize(Policy = Policies.StaffOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateLine(int id, int lineId, UpdateWorkOrderLineDto dto, CancellationToken ct)
    {
        var order = await FindOrderAsync(id, ct);
        EnsureLinesEditable(order);

        var line = await FindLineAsync(order.Id, lineId, ct);
        line.Comment = dto.Comment;
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("{id:int}/services/{lineId:int}")]
    [Authorize(Policy = Policies.StaffOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RemoveLine(int id, int lineId, CancellationToken ct)
    {
        var order = await FindOrderAsync(id, ct);
        EnsureLinesEditable(order);

        var line = await FindLineAsync(order.Id, lineId, ct);
        _db.WorkOrderLines.Remove(line);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("{id:int}/start")]
    [Authorize(Policy = Policies.StaffOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Start(int id, CancellationToken ct) =>
        ChangeStatusAsync(id, [WorkOrderStatus.New], WorkOrderStatus.InProgress, ct);

    [HttpPost("{id:int}/complete")]
    [Authorize(Policy = Policies.StaffOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Complete(int id, CancellationToken ct) =>
        ChangeStatusAsync(id, [WorkOrderStatus.InProgress], WorkOrderStatus.Done, ct);

    [HttpPost("{id:int}/pay")]
    [Authorize(Policy = Policies.StaffOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Pay(int id, CancellationToken ct) =>
        ChangeStatusAsync(id, [WorkOrderStatus.Done], WorkOrderStatus.Paid, ct);

    // Клієнт скасовує своє замовлення, майстер — будь-яке
    [HttpPost("{id:int}/cancel")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Cancel(int id, CancellationToken ct) =>
        ChangeStatusAsync(id, [WorkOrderStatus.New, WorkOrderStatus.InProgress], WorkOrderStatus.Cancelled, ct);

    private async Task<PagedResult<WorkOrderListItemDto>> QueryOrdersAsync(
        WorkOrderQuery query, int? clientId, CancellationToken ct)
    {
        IQueryable<WorkOrder> orders = _db.WorkOrders;

        if (query.Status is not null)
        {
            orders = orders.Where(o => o.Status == query.Status);
        }

        if (!string.IsNullOrWhiteSpace(query.PlateNumber))
        {
            var plate = query.PlateNumber.Trim().ToUpper();
            orders = orders.Where(o => o.PlateNumber == plate);
        }

        if (clientId is not null)
        {
            orders = orders.Where(o => o.ClientId == clientId);
        }

        orders = query.Desc
            ? orders.OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id)
            : orders.OrderBy(o => o.CreatedAt).ThenBy(o => o.Id);

        return await orders
            .Select(o => new WorkOrderListItemDto(
                o.Id, o.Client.FullName, o.CarModel, o.PlateNumber, o.CreatedAt, o.Status,
                o.Lines.Count,
                o.Lines.Sum(l => l.Price)))
            .ToPagedResultAsync(query, ct);
    }

    private async Task<int?> FindCurrentClientIdAsync(CancellationToken ct)
    {
        var userId = User.GetUserId();
        return await _db.Clients
            .Where(c => c.UserId == userId)
            .Select(c => (int?)c.Id)
            .FirstOrDefaultAsync(ct);
    }

    // Обмеження «власник»: null — без обмеження (Staff, Admin), інакше id профілю клієнта
    private async Task<int?> GetOwnClientIdAsync(CancellationToken ct)
    {
        if (User.IsStaff())
        {
            return null;
        }

        return await FindCurrentClientIdAsync(ct)
            ?? throw new ForbiddenException("Обліковий запис не має профілю клієнта");
    }

    private async Task EnsureOwnerAsync(int clientId, CancellationToken ct)
    {
        var ownClientId = await GetOwnClientIdAsync(ct);
        if (ownClientId is not null && ownClientId != clientId)
        {
            throw new ForbiddenException("Замовлення належить іншому клієнту");
        }
    }

    private async Task<WorkOrderDetailsDto?> LoadDetailsAsync(int id, CancellationToken ct)
    {
        return await _db.WorkOrders
            .Where(o => o.Id == id)
            .Select(o => new WorkOrderDetailsDto(
                o.Id, o.ClientId, o.Client.FullName, o.CarModel, o.PlateNumber, o.CreatedAt, o.Status,
                o.Lines
                    .OrderBy(l => l.Id)
                    .Select(l => new WorkOrderLineDto(l.Id, l.ServiceId, l.Service.Code, l.Service.Name, l.Price, l.Comment))
                    .ToList(),
                o.Lines.Sum(l => l.Price)))
            .FirstOrDefaultAsync(ct);
    }

    // 404, якщо замовлення немає; 403, якщо воно чуже
    private async Task<WorkOrder> FindOrderAsync(int id, CancellationToken ct)
    {
        var order = await _db.WorkOrders.FindAsync([id], ct)
            ?? throw new NotFoundException("Замовлення на ремонт", id);
        await EnsureOwnerAsync(order.ClientId, ct);
        return order;
    }

    private async Task<WorkOrderLine> FindLineAsync(int orderId, int lineId, CancellationToken ct)
    {
        return await _db.WorkOrderLines.FirstOrDefaultAsync(l => l.Id == lineId && l.WorkOrderId == orderId, ct)
            ?? throw new NotFoundException("Робота в замовленні", lineId);
    }

    private static void EnsureLinesEditable(WorkOrder order)
    {
        if (!EditableStatuses.Contains(order.Status))
        {
            throw new ConflictException(
                $"Роботи можна змінювати лише в замовленні зі статусом New або InProgress, поточний статус — {order.Status}");
        }
    }

    private async Task<IActionResult> ChangeStatusAsync(
        int id, WorkOrderStatus[] allowedFrom, WorkOrderStatus to, CancellationToken ct)
    {
        var order = await FindOrderAsync(id, ct);
        if (!allowedFrom.Contains(order.Status))
        {
            throw new ConflictException($"Перехід {order.Status} → {to} недопустимий");
        }

        order.Status = to;
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }
}
