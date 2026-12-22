using Microsoft.EntityFrameworkCore;
using ToyStore.Api.Models;

namespace ToyStore.Api;

// Тестовые аккаунты администратора и менеджера (создаются при запуске в режиме Development).
// Логины и пароли можно переопределить в appsettings.Development.json, секция "Seed".
// Обычная регистрация по-прежнему выдаёт только роль client.
public static class DevSeed
{
    public static async Task RunAsync(WebApplication app)
    {
        var cfg = app.Configuration;
        if (!app.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(cfg["Seed:AdminEmail"])) return;

        try
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ToyStoreContext>();
            var accounts = new[]
            {
                (Email: cfg["Seed:AdminEmail"] ?? "admin@toystore.test", Password: cfg["Seed:AdminPassword"] ?? "Admin123!",
                    Name: "Администратор", Role: "admin"),
                (Email: cfg["Seed:ManagerEmail"] ?? "manager@toystore.test", Password: cfg["Seed:ManagerPassword"] ?? "Manager123!",
                    Name: "Менеджер", Role: "manager"),
            };

            foreach (var a in accounts)
            {
                var role = await db.Roles.FirstOrDefaultAsync(r => r.Name == a.Role);
                if (role == null)
                {
                    role = new Role { Name = a.Role };
                    db.Roles.Add(role);
                    await db.SaveChangesAsync();
                }

                var email = a.Email.Trim().ToLower();
                var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
                if (user == null)
                {
                    db.Users.Add(new User
                    {
                        Email = email,
                        FullName = a.Name,
                        PasswordHash = BCrypt.Net.BCrypt.HashPassword(a.Password),
                        RoleId = role.Id
                    });
                    await db.SaveChangesAsync();
                    app.Logger.LogInformation("Создан тестовый аккаунт ({Role}): {Email}", a.Role, email);
                }
                else if (user.RoleId != role.Id)
                {
                    user.RoleId = role.Id;
                    await db.SaveChangesAsync();
                }
            }
        }
        catch (Exception ex)
        {
            app.Logger.LogWarning("Не удалось создать тестовые аккаунты: {Message}", ex.Message);
        }
    }
}
