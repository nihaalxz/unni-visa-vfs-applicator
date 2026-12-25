using System;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using TexasApplicatorPortal.Application.Features.Applicator;
using TexasApplicatorPortal.Domain.Entities;
using TexasApplicatorPortal.Infrastructure;
using TexasApplicatorPortal.Infrastructure.Persistence;
using TexasApplicatorPortal.Infrastructure.Services.Auth;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddApplicatorInfrastructure(builder.Configuration);

var jwtSection = builder.Configuration.GetSection(JwtOptions.SectionName);
var jwtOptions = jwtSection.Get<JwtOptions>() ?? new JwtOptions();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.Key))
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/ws/sessions"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
                     ?? ["http://localhost:5173", "http://localhost:5180", "http://localhost:3000"];

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.SetIsOriginAllowed(origin =>
            {
                if (Array.Exists(allowedOrigins, o => string.Equals(o, origin, StringComparison.OrdinalIgnoreCase)))
                    return true;
                return origin.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase) ||
                       origin.StartsWith("extension://", StringComparison.OrdinalIgnoreCase);
            })
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors();
app.UseWebSockets(new WebSocketOptions
{
    KeepAliveInterval = TimeSpan.FromSeconds(20)
});

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "TexasApplicatorPortal.Api" }));

app.Map("/ws/sessions/{draftId:long}", async (
    long draftId,
    HttpContext context,
    IApplicatorBrowserSessionService browserService) =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }

    if (context.User.Identity?.IsAuthenticated != true)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }

    long.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId);
    var role = context.User.FindFirstValue(ClaimTypes.Role) ?? "Operator";

    using var webSocket = await context.WebSockets.AcceptWebSocketAsync();
    await browserService.AttachWebSocketAsync(draftId, userId, role, webSocket, context.RequestAborted);
}).RequireAuthorization();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicatorDbContext>();
    if (app.Environment.IsDevelopment() || builder.Configuration.GetValue<bool>("Database:AutoMigrate"))
    {
        await db.Database.MigrateAsync();
        await SeedUsersAsync(db);
        await SeedPresetsAsync(db);
    }

    // Touch singleton on startup so normalized non-sensitive ApplicatorBrowser configuration is logged immediately.
    _ = scope.ServiceProvider.GetRequiredService<IApplicatorBrowserSessionService>();
}

app.Run();

static async Task SeedPresetsAsync(ApplicatorDbContext db)
{
    if (!await db.Presets.AnyAsync())
    {
        var now = DateTime.UtcNow;
        db.Presets.Add(new ApplicatorPreset
        {
            Name = "Bahrain - Tourism - Individual",
            TargetType = ApplicatorTargets.SaudiVfs,
            ApplicationCountryCode = "Bahrain",
            VisaType = "Tourism",
            EntryCount = "Single",
            VisaValidity = "90 Days",
            ApplicationFor = "Individual",
            VfsCenter = "Manama - Dana Mall",
            SaudiMission = "Saudi Mission in Manama",
            IsDefault = true,
            IsActive = true,
            CreatedBy = "System Seed",
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        });
        await db.SaveChangesAsync();
    }
}

static async Task SeedUsersAsync(ApplicatorDbContext db)
{
    if (!await db.Users.AnyAsync())
    {
        db.Users.AddRange(
            new ApplicatorUser
            {
                Name = "Portal Admin",
                Email = "admin@texasapplicator.local",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin@12345"),
                Role = "Admin",
                IsActive = true
            },
            new ApplicatorUser
            {
                Name = "Visa Operator",
                Email = "operator@texasapplicator.local",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Operator@12345"),
                Role = "Operator",
                IsActive = true
            }
        );
        await db.SaveChangesAsync();
    }
}
