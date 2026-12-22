using System.ComponentModel.DataAnnotations;
using CarService.DAL.Entities;

namespace CarService.Api.Dtos;

public record WorkOrderListItemDto(
    int Id, string ClientName, string CarModel, string PlateNumber, DateTime CreatedAt,
    WorkOrderStatus Status, int LinesCount, decimal Total);

public record WorkOrderLineDto(int Id, int ServiceId, string ServiceCode, string ServiceName, decimal Price, string? Comment);

public record WorkOrderDetailsDto(
    int Id, int ClientId, string ClientName, string CarModel, string PlateNumber, DateTime CreatedAt,
    WorkOrderStatus Status, List<WorkOrderLineDto> Lines, decimal Total);

public class WorkOrderQuery : PageQuery
{
    public WorkOrderStatus? Status { get; set; }

    [StringLength(10)]
    public string? PlateNumber { get; set; }

    public bool Desc { get; set; } = true;
}

public record CreateWorkOrderDto(
    [Range(1, int.MaxValue)] int? ClientId,
    [StringLength(100, MinimumLength = 2)] string CarModel,
    [RegularExpression(@"^[A-ZА-ЯІЇЄ]{2}\d{4}[A-ZА-ЯІЇЄ]{2}$", ErrorMessage = "Держномер має формат АВ1234ВК")] string PlateNumber);

public record AddWorkOrderLineDto(
    [Range(1, int.MaxValue)] int ServiceId,
    [StringLength(500)] string? Comment);

public record UpdateWorkOrderLineDto(
    [StringLength(500)] string? Comment);
