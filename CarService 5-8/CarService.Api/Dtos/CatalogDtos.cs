using System.ComponentModel.DataAnnotations;
using CarService.DAL.Entities;

namespace CarService.Api.Dtos;

public record ServiceCategoryDto(int Id, string Name, string? Description);

public record SaveServiceCategoryDto(
    [StringLength(100, MinimumLength = 2)] string Name,
    [StringLength(500)] string? Description);

public record ServiceDto(int Id, int ServiceCategoryId, string Code, string Name, decimal Price, decimal NormHours);

public record SaveServiceDto(
    [Range(1, int.MaxValue)] int ServiceCategoryId,
    [RegularExpression(@"^[A-Z]{2}-\d{3}$", ErrorMessage = "Код має формат XX-000, наприклад EN-001")] string Code,
    [StringLength(100, MinimumLength = 2)] string Name,
    [Range(0.01, 1_000_000, ErrorMessage = "Ціна має бути більшою за 0")] decimal Price,
    [Range(0.1, 40, ErrorMessage = "Нормогодини мають бути в межах 0,1–40")] decimal NormHours);

public record ServiceListItemDto(int Id, string Code, string Name, string CategoryName, decimal Price, decimal NormHours);

public record ServiceDetailsDto(
    int Id, string Code, string Name, decimal Price, decimal NormHours, int ServiceCategoryId, string CategoryName);

public class ServiceQuery : PageQuery
{
    public int? CategoryId { get; set; }

    [StringLength(100)]
    public string? Search { get; set; }

    [RegularExpression("^(price|normHours)$", ErrorMessage = "sortBy: price або normHours")]
    public string? SortBy { get; set; }

    public bool Desc { get; set; }
}

public static class MappingExtensions
{
    public static ServiceCategoryDto ToDto(this ServiceCategory category) =>
        new(category.Id, category.Name, category.Description);

    public static ServiceDto ToDto(this Service service) =>
        new(service.Id, service.ServiceCategoryId, service.Code, service.Name, service.Price, service.NormHours);
}
