using System.ComponentModel.DataAnnotations;

namespace CarService.Api.Dtos;

public record RegisterDto(
    [EmailAddress, StringLength(100)] string Email,
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Пароль має містити щонайменше 8 символів")] string Password,
    [StringLength(100, MinimumLength = 2)] string FullName,
    [RegularExpression(@"^\+380\d{9}$", ErrorMessage = "Телефон має формат +380XXXXXXXXX")] string Phone);

public record LoginDto(
    [EmailAddress] string Email,
    string Password);

public record TokenDto(string AccessToken, DateTime ExpiresAt);

// ClientId і FullName — null для майстра й адміністратора: профілю клієнта в них немає
public record MeDto(int UserId, string Email, string Role, int? ClientId, string? FullName);
