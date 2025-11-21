using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using CMCS.Data;
using CMCS.Services; // CHANGED NAMESPACE
using Microsoft.EntityFrameworkCore;
using CMCS.Models;

var builder = WebApplication.CreateBuilder(args);

// Configure DbContext
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection") ?? "Data Source=claims.db"));

// FIXED: Use correct namespace
builder.Services.AddScoped<IClaimService, ClaimService>();
builder.Services.AddControllersWithViews();

// Add session services
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

var app = builder.Build();

// SEED DEFAULT ADMIN USER
using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

    await context.Database.EnsureCreatedAsync();

    var existingAdmin = await context.Users.FirstOrDefaultAsync(u => u.Username == "admin");
    if (existingAdmin == null)
    {
        var adminUser = new User
        {
            Username = "admin",
            Password = "admin123",
            Role = "AcademicManager",
            IsApproved = true,
            Email = "admin@cmcs.com"
        };
        context.Users.Add(adminUser);
        await context.SaveChangesAsync();
        Console.WriteLine("? Default admin user created: Username: admin, Password: admin123");
    }
}

app.UseStaticFiles();
app.UseRouting();
app.UseSession();
app.MapDefaultControllerRoute();

app.Run();