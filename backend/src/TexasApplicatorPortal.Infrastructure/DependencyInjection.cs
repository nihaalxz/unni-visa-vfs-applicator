using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TexasApplicatorPortal.Application.Common.Interfaces;
using TexasApplicatorPortal.Application.Common.Options;
using TexasApplicatorPortal.Application.Features.Applicator;
using TexasApplicatorPortal.Infrastructure.Persistence;
using TexasApplicatorPortal.Infrastructure.Services.Auth;
using TexasApplicatorPortal.Infrastructure.Services.Browser;
using TexasApplicatorPortal.Infrastructure.Services.Ocr;
using TexasApplicatorPortal.Infrastructure.Services.Payments;
using TexasApplicatorPortal.Infrastructure.Services.Sales;

namespace TexasApplicatorPortal.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddApplicatorInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=TexasApplicatorPortalDb;Trusted_Connection=True;TrustServerCertificate=True;";

        services.AddDbContext<ApplicatorDbContext>(options =>
            options.UseSqlServer(connectionString));

        services.AddScoped<IApplicatorDbContext>(sp => sp.GetRequiredService<ApplicatorDbContext>());

        services.Configure<DedicatedOcrOptions>(configuration.GetSection(DedicatedOcrOptions.SectionName));
        services.Configure<BrowserSessionOptions>(configuration.GetSection(BrowserSessionOptions.SectionName));
        services.Configure<ExtensionOptions>(configuration.GetSection(ExtensionOptions.SectionName));
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.Configure<SalesPortalOptions>(configuration.GetSection(SalesPortalOptions.SectionName));
        services.Configure<PaymentCardOptions>(configuration.GetSection(PaymentCardOptions.SectionName));

        services.AddHttpClient("DedicatedPassportOcr");
        services.AddHttpClient(SalesPortalPrintQueueClient.HttpClientName);

        services.AddScoped<IJwtTokenService, JwtTokenService>();
        services.AddScoped<IDedicatedPassportOcrService, DedicatedGeminiPassportOcrService>();
        services.AddScoped<ISalesVisaPrintQueueClient, SalesPortalPrintQueueClient>();
        services.AddScoped<IPrintPendingService, PrintPendingService>();
        services.AddScoped<IDraftService, DraftService>();
        services.AddScoped<IPresetService, PresetService>();
        services.AddScoped<IPaymentCardService, PaymentCardService>();
        services.AddScoped<IExtensionAuthService, ExtensionAuthService>();

        services.AddSingleton<IGuidedTargetAdapter, BahrainVisaApplicatorAdapter>();
        services.AddSingleton<IGuidedTargetAdapter, BahrainVisaCheckApplicatorAdapter>();
        services.AddSingleton<IGuidedTargetAdapter, BahrainVisaPayPrintApplicatorAdapter>();
        services.AddSingleton<IGuidedTargetAdapter, SaudiVfsApplicatorAdapter>();
        services.AddSingleton<IApplicatorBrowserSessionService, ApplicatorBrowserSessionService>();

        return services;
    }
}
