using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TexasApplicatorPortal.Application.Common.Options;
using TexasApplicatorPortal.Application.Features.Applicator;
using TexasApplicatorPortal.Contracts.Applicator;

namespace TexasApplicatorPortal.Infrastructure.Services.Sales;

public sealed class SalesPortalPrintQueueClient : ISalesVisaPrintQueueClient
{
    public const string HttpClientName = "SalesPortalPrintQueueClient";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptionsMonitor<SalesPortalOptions> _options;
    private readonly ILogger<SalesPortalPrintQueueClient> _logger;

    public SalesPortalPrintQueueClient(
        IHttpClientFactory httpClientFactory,
        IOptionsMonitor<SalesPortalOptions> options,
        ILogger<SalesPortalPrintQueueClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
        _logger = logger;
    }

    public bool IsConfigured
    {
        get
        {
            var opts = _options.CurrentValue;
            return !string.IsNullOrWhiteSpace(opts.BaseUrl) && !string.IsNullOrWhiteSpace(opts.ApiKey);
        }
    }

    public async Task<SalesPrintPendingFetchResult> GetApprovedBahrainApplicantsAsync(
        string? search = null,
        int page = 1,
        int pageSize = 200,
        CancellationToken ct = default)
    {
        var opts = _options.CurrentValue;
        var baseUrl = opts.BaseUrl?.Trim().TrimEnd('/');
        var apiKey = opts.ApiKey?.Trim();

        if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(apiKey))
        {
            return new SalesPrintPendingFetchResult(
                Configured: false,
                Reachable: false,
                Items: Array.Empty<PrintPendingVisaItemDto>(),
                ErrorMessage: "SalesPortal:BaseUrl or SalesPortal:ApiKey is not configured.");
        }

        try
        {
            var timeoutSec = Math.Clamp(opts.TimeoutSeconds, 5, 60);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));

            var url = $"{baseUrl}/api/internal/operations/visas/bahrain-print-pending?page={Math.Max(1, page)}&pageSize={Math.Clamp(pageSize, 1, 500)}";
            if (!string.IsNullOrWhiteSpace(search))
            {
                url += $"&search={Uri.EscapeDataString(search.Trim())}";
            }

            var client = _httpClientFactory.CreateClient(HttpClientName);
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Add("X-OPS-KEY", apiKey);

            using var resp = await client.SendAsync(req, timeoutCts.Token);
            if (!resp.IsSuccessStatusCode)
            {
                _logger.LogWarning("Sales print-pending endpoint returned HTTP {StatusCode}", (int)resp.StatusCode);
                return new SalesPrintPendingFetchResult(
                    Configured: true,
                    Reachable: false,
                    Items: Array.Empty<PrintPendingVisaItemDto>(),
                    ErrorMessage: $"Sales Portal returned HTTP {(int)resp.StatusCode}.");
            }

            var paged = await resp.Content.ReadFromJsonAsync<SalesPagedWire<SalesPrintPendingApplicantWire>>(JsonOptions, timeoutCts.Token);
            var items = new List<PrintPendingVisaItemDto>(paged?.Items?.Count ?? 0);
            if (paged?.Items != null)
            {
                foreach (var row in paged.Items)
                {
                    items.Add(new PrintPendingVisaItemDto(
                        VisaApplicationId: row.VisaApplicationId,
                        ApplicantId: row.ApplicantId,
                        DocumentNumber: row.DocumentNumber ?? $"#{row.VisaApplicationId}",
                        HeadName: row.HeadName ?? string.Empty,
                        ClientType: row.ClientType ?? "customer",
                        SalesmanName: row.SalesmanName ?? string.Empty,
                        VisaPackName: row.VisaPackName,
                        ProcessingStatus: row.ProcessingStatus ?? "Approved",
                        PaymentStatus: row.PaymentStatus ?? string.Empty,
                        Prefix: row.Prefix,
                        FirstName: row.FirstName,
                        LastName: row.LastName,
                        ApplicantFullName: row.ApplicantFullName ?? "Unknown Applicant",
                        Gender: row.Gender,
                        PassportNo: row.PassportNo,
                        Nationality: row.Nationality,
                        DateOfBirth: row.Dob?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        GovtFeeReference: row.GovtFeeReference,
                        CreatedAtUtc: row.CreatedAtUtc));
                }
            }

            return new SalesPrintPendingFetchResult(Configured: true, Reachable: true, Items: items);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to query Sales print-pending Bahrain visas.");
            return new SalesPrintPendingFetchResult(
                Configured: true,
                Reachable: false,
                Items: Array.Empty<PrintPendingVisaItemDto>(),
                ErrorMessage: "Sales Portal is temporarily unreachable.");
        }
    }

    public async Task<SalesVisaApplicationDetailForPrintDto?> GetVisaApplicationDetailAsync(
        long visaApplicationId,
        CancellationToken ct = default)
    {
        var opts = _options.CurrentValue;
        var baseUrl = opts.BaseUrl?.Trim().TrimEnd('/');
        var apiKey = opts.ApiKey?.Trim();

        if (visaApplicationId <= 0 || string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(apiKey))
            return null;

        try
        {
            var timeoutSec = Math.Clamp(opts.TimeoutSeconds, 5, 60);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));

            var client = _httpClientFactory.CreateClient(HttpClientName);
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/api/internal/operations/visas/{visaApplicationId}");
            req.Headers.Add("X-OPS-KEY", apiKey);

            using var resp = await client.SendAsync(req, timeoutCts.Token);
            if (!resp.IsSuccessStatusCode)
                return null;

            return await resp.Content.ReadFromJsonAsync<SalesVisaApplicationDetailForPrintDto>(JsonOptions, timeoutCts.Token);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load Sales visa detail #{VisaId} for print preparation.", visaApplicationId);
            return null;
        }
    }

    private sealed class SalesPagedWire<T>
    {
        public List<T>? Items { get; set; }
    }

    private sealed class SalesPrintPendingApplicantWire
    {
        public long VisaApplicationId { get; set; }
        public long ApplicantId { get; set; }
        public string? DocumentNumber { get; set; }
        public string? HeadName { get; set; }
        public string? ClientType { get; set; }
        public string? SalesmanName { get; set; }
        public string? VisaPackName { get; set; }
        public string? ProcessingStatus { get; set; }
        public string? PaymentStatus { get; set; }
        public string? Prefix { get; set; }
        public string? FirstName { get; set; }
        public string? LastName { get; set; }
        public string? ApplicantFullName { get; set; }
        public string? Gender { get; set; }
        public string? PassportNo { get; set; }
        public string? Nationality { get; set; }
        public DateTime? Dob { get; set; }
        public string? GovtFeeReference { get; set; }
        public DateTime? CreatedAtUtc { get; set; }
    }
}
