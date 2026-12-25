using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TexasApplicatorPortal.Application.Common.Interfaces;
using TexasApplicatorPortal.Application.Common.Options;
using TexasApplicatorPortal.Application.Features.Applicator;
using TexasApplicatorPortal.Contracts.Applicator;
using TexasApplicatorPortal.Domain.Entities;

namespace TexasApplicatorPortal.Infrastructure.Services.Ocr;

/// <summary>
/// Dedicated Gemini Passport OCR service for the External Applicator Portal.
/// Strictly uses DedicatedOcr:Gemini:ApiKey or APPLICATOR_OCR_GEMINI_API_KEY
/// so quota never shares with Sales or Operations portals.
/// </summary>
public sealed class DedicatedGeminiPassportOcrService : IDedicatedPassportOcrService
{
    private const string DedicatedEnvVarName = "APPLICATOR_OCR_GEMINI_API_KEY";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly DedicatedOcrOptions _options;
    private readonly IApplicatorDbContext _db;
    private readonly ILogger<DedicatedGeminiPassportOcrService> _logger;

    public DedicatedGeminiPassportOcrService(
        IHttpClientFactory httpClientFactory,
        IOptions<DedicatedOcrOptions> options,
        IApplicatorDbContext db,
        ILogger<DedicatedGeminiPassportOcrService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _db = db;
        _logger = logger;
    }

    /// <summary>
    /// Resolves ONLY the isolated applicator OCR API key. Never falls back to GEMINI_API_KEY.
    /// </summary>
    public string? ResolveDedicatedApiKey()
    {
        if (!string.IsNullOrWhiteSpace(_options.Gemini.ApiKey))
            return _options.Gemini.ApiKey.Trim();

        var envVal = Environment.GetEnvironmentVariable(DedicatedEnvVarName);
        return string.IsNullOrWhiteSpace(envVal) ? null : envVal.Trim();
    }

    public string ResolveEndpointUrl(string? apiKey, string model)
    {
        var baseUrl = _options.Gemini.BaseUrl?.Trim();
        var defaultStudioBase = "https://generativelanguage.googleapis.com/v1beta";

        if (!string.IsNullOrWhiteSpace(baseUrl) &&
            !string.Equals(baseUrl.TrimEnd('/'), defaultStudioBase, StringComparison.OrdinalIgnoreCase))
        {
            var trimmed = baseUrl.TrimEnd('/');
            if (trimmed.Contains("aiplatform.googleapis.com", StringComparison.OrdinalIgnoreCase) &&
                !trimmed.Contains("/publishers/", StringComparison.OrdinalIgnoreCase))
            {
                return $"{trimmed}/publishers/google/models/{model}:generateContent";
            }
            return $"{trimmed}/models/{model}:generateContent";
        }

        if (!string.IsNullOrWhiteSpace(apiKey) && apiKey.StartsWith("AQ.", StringComparison.Ordinal))
        {
            return $"https://aiplatform.googleapis.com/v1/publishers/google/models/{model}:generateContent";
        }

        return $"{defaultStudioBase}/models/{model}:generateContent";
    }

    public async Task<PassportOcrStatusDto> GetStatusAsync(CancellationToken ct = default)
    {
        var apiKey = ResolveDedicatedApiKey();
        var model = string.IsNullOrWhiteSpace(_options.Gemini.Model) ? "gemini-3.5-flash-lite" : _options.Gemini.Model.Trim();
        var endpoint = ResolveEndpointUrl(apiKey, model);

        var utcToday = DateTime.UtcNow.Date;
        var callsToday = await _db.OcrUsageLogs
            .AsNoTracking()
            .CountAsync(x => x.CreatedAtUtc >= utcToday, ct);

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return new PassportOcrStatusDto(
                IsAvailable: false,
                Engine: $"dedicated-gemini:{model}",
                Endpoint: endpoint,
                HasSeparateApiKey: false,
                CallsToday: callsToday,
                DailySoftLimit: _options.DailySoftLimit,
                Error: $"Separate API key not configured. Set DedicatedOcr:Gemini:ApiKey or env {DedicatedEnvVarName}."
            );
        }

        return new PassportOcrStatusDto(
            IsAvailable: true,
            Engine: $"dedicated-gemini:{model}",
            Endpoint: endpoint,
            HasSeparateApiKey: true,
            CallsToday: callsToday,
            DailySoftLimit: _options.DailySoftLimit,
            Error: null
        );
    }

    public async Task<PassportOcrResultDto> ExtractAndRecordAsync(
        long userId,
        long? draftId,
        byte[] fileBytes,
        string fileName,
        string? contentType,
        CancellationToken ct = default)
    {
        var model = string.IsNullOrWhiteSpace(_options.Gemini.Model) ? "gemini-3.5-flash-lite" : _options.Gemini.Model.Trim();
        var engineLabel = $"dedicated-gemini:{model}";
        var apiKey = ResolveDedicatedApiKey();

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            await RecordUsageAsync(userId, draftId, engineLabel, false, $"Missing {DedicatedEnvVarName}", ct);
            throw new InvalidOperationException(
                $"Dedicated OCR API key is missing. Configure DedicatedOcr:Gemini:ApiKey or {DedicatedEnvVarName} (never shares Sales Portal key).");
        }

        if (fileBytes == null || fileBytes.Length == 0)
        {
            await RecordUsageAsync(userId, draftId, engineLabel, false, "Empty file uploaded.", ct);
            throw new ArgumentException("Passport file is empty.", nameof(fileBytes));
        }

        var detectedMime = DetectMimeType(fileBytes, fileName, contentType);
        if (detectedMime is null)
        {
            await RecordUsageAsync(userId, draftId, engineLabel, false, "Unsupported passport file format.", ct);
            throw new InvalidOperationException("Unsupported file format. Please upload JPG, PNG, WebP, or PDF.");
        }

        try
        {
            var rawJson = await CallGeminiVisionAsync(apiKey, model, fileBytes, detectedMime, ct);
            var result = ReconcileAndValidate(rawJson, engineLabel);
            await RecordUsageAsync(userId, draftId, engineLabel, true, null, ct);
            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Dedicated Gemini Passport OCR failed for draft {DraftId}", draftId);
            await RecordUsageAsync(userId, draftId, engineLabel, false, Truncate(ex.Message, 480), ct);
            throw;
        }
    }

    private async Task RecordUsageAsync(
        long userId,
        long? draftId,
        string engine,
        bool success,
        string? errorSummary,
        CancellationToken ct)
    {
        _db.OcrUsageLogs.Add(new ApplicatorOcrUsageLog
        {
            UserId = userId,
            DraftId = draftId,
            EngineUsed = engine,
            Success = success,
            ErrorSummary = errorSummary,
            CreatedAtUtc = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(ct);
    }

    private async Task<GeminiPassportPayload> CallGeminiVisionAsync(
        string apiKey,
        string model,
        byte[] fileBytes,
        string mimeType,
        CancellationToken ct)
    {
        var primaryUrl = ResolveEndpointUrl(apiKey, model);
        var studioFallbackUrl = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent";

        var prompt =
            "Read this passport page carefully. Extract biographical fields, Passport Issue Date (labeled Date of Issue / Issued / تاريخ الإصدار), Passport Expiry Date (labeled Date of Expiry / Valid Until / تاريخ الانتهاء), Gender/Sex (Male/Female/Other from Sex M/F field), place of birth, place of issue, passport type, additional given names (only if clearly identifiable), and the exact 2-line ICAO TD3 Machine Readable Zone (MRZ) if present. " +
            "Return null or empty string for any field not explicitly visible on this document. Never invent or guess missing fields. " +
            "Never infer religion, occupation, marital status, education, Arabic passport status, address, or purpose of visit. " +
            "Never assume a second given name is a father's name or grandfather's name. " +
            "Return all dates (dateOfBirth, issueDate, expiryDate) strictly as YYYY-MM-DD, gender as Male/Female/Other, country codes as 3-letter ISO 3166-1 alpha-3, and preserve literal '<' characters in MRZ lines.";

        var payload = new
        {
            contents = new[]
            {
                new
                {
                    role = "user",
                    parts = new object[]
                    {
                        new { text = prompt },
                        new
                        {
                            inline_data = new
                            {
                                mime_type = mimeType,
                                data = Convert.ToBase64String(fileBytes)
                            }
                        }
                    }
                }
            },
            generationConfig = new
            {
                temperature = 0.0,
                responseMimeType = "application/json",
                responseSchema = new
                {
                    type = "OBJECT",
                    properties = new
                    {
                        firstName = new { type = "STRING" },
                        lastName = new { type = "STRING" },
                        additionalGivenNames = new { type = "STRING" },
                        passportNumber = new { type = "STRING" },
                        dateOfBirth = new { type = "STRING" },
                        issueDate = new { type = "STRING" },
                        expiryDate = new { type = "STRING" },
                        placeOfBirth = new { type = "STRING" },
                        placeOfIssue = new { type = "STRING" },
                        passportType = new { type = "STRING" },
                        nationalityCode = new { type = "STRING" },
                        issuingCountryCode = new { type = "STRING" },
                        gender = new { type = "STRING" },
                        mrzLine1 = new { type = "STRING" },
                        mrzLine2 = new { type = "STRING" }
                    },
                    required = new[]
                    {
                        "firstName", "lastName", "passportNumber"
                    }
                }
            }
        };

        var payloadJson = JsonSerializer.Serialize(payload);
        var client = _httpClientFactory.CreateClient("DedicatedPassportOcr");
        client.Timeout = TimeSpan.FromSeconds(Math.Clamp(_options.Gemini.TimeoutSeconds, 10, 120));

        var (statusCode, body) = await SendGeminiRequestAsync(client, primaryUrl, apiKey, payloadJson, ct);

        if ((statusCode == 401 || statusCode == 403 || statusCode == 404) &&
            !string.Equals(primaryUrl, studioFallbackUrl, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogInformation("Primary Gemini endpoint returned {StatusCode}; retrying AI Studio fallback endpoint.", statusCode);
            (statusCode, body) = await SendGeminiRequestAsync(client, studioFallbackUrl, apiKey, payloadJson, ct);
        }

        if (statusCode < 200 || statusCode >= 300)
        {
            throw new InvalidOperationException(
                $"Dedicated Gemini OCR returned {statusCode}: {Truncate(body, 250)}");
        }

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        if (!root.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
            throw new InvalidOperationException("Dedicated Gemini OCR returned no candidates.");

        var text = candidates[0]
            .GetProperty("content")
            .GetProperty("parts")[0]
            .GetProperty("text")
            .GetString();

        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException("Dedicated Gemini OCR returned empty response text.");

        return JsonSerializer.Deserialize<GeminiPassportPayload>(text, JsonOptions)
               ?? throw new InvalidOperationException("Unable to deserialize passport JSON.");
    }

    private static async Task<(int StatusCode, string Body)> SendGeminiRequestAsync(
        HttpClient client,
        string url,
        string apiKey,
        string payloadJson,
        CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Add("x-goog-api-key", apiKey);
        request.Content = new StringContent(payloadJson, Encoding.UTF8, "application/json");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await client.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        return ((int)response.StatusCode, body);
    }

    public static PassportOcrResultDto ReconcileAndValidate(GeminiPassportPayload raw, string engineLabel)
    {
        var warnings = new List<string>();
        var mrz = IcaoPassportMrzParser.TryParse(raw.MrzLine1, raw.MrzLine2);

        var firstName = CleanText(raw.FirstName);
        var lastName = CleanText(raw.LastName);
        var additionalGivenNames = CleanText(raw.AdditionalGivenNames);
        var passportNumber = NormalizePassportNumber(raw.PassportNumber);
        var dob = TryNormalizePassportDate(raw.DateOfBirth, out var normDob) ? normDob : string.Empty;
        var issueDate = TryNormalizePassportDate(raw.IssueDate, out var normIssue) ? normIssue : string.Empty;
        var expiry = TryNormalizePassportDate(raw.ExpiryDate, out var normExp) ? normExp : string.Empty;
        var placeOfBirth = CleanText(raw.PlaceOfBirth);
        var placeOfIssue = CleanText(raw.PlaceOfIssue);
        var passportType = CleanText(raw.PassportType);
        var natCode = CleanText(raw.NationalityCode).ToUpperInvariant();
        var issuingCode = CleanText(raw.IssuingCountryCode).ToUpperInvariant();
        var gender = NormalizeGender(raw.Gender);

        var provenance = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(firstName)) provenance["firstName"] = "Visual OCR";
        if (!string.IsNullOrWhiteSpace(lastName)) provenance["lastName"] = "Visual OCR";
        if (!string.IsNullOrWhiteSpace(passportNumber)) provenance["passportNumber"] = "Visual OCR";
        if (!string.IsNullOrWhiteSpace(dob)) provenance["dateOfBirth"] = "Visual OCR";
        if (!string.IsNullOrWhiteSpace(issueDate)) provenance["issueDate"] = "Visual OCR";
        if (!string.IsNullOrWhiteSpace(expiry)) provenance["expiryDate"] = "Visual OCR";
        if (!string.IsNullOrWhiteSpace(placeOfBirth)) provenance["placeOfBirth"] = "Visual OCR";
        if (!string.IsNullOrWhiteSpace(placeOfIssue)) provenance["placeOfIssue"] = "Visual OCR";
        if (!string.IsNullOrWhiteSpace(passportType)) provenance["passportType"] = "Visual OCR";
        if (!string.IsNullOrWhiteSpace(natCode)) provenance["nationalityCode"] = "Visual OCR";
        if (!string.IsNullOrWhiteSpace(issuingCode)) provenance["issuingCountryCode"] = "Visual OCR";
        if (!string.IsNullOrWhiteSpace(raw.Gender)) provenance["gender"] = "Visual OCR";

        var passportValid = false;
        var dobValid = false;
        var expValid = false;
        var compositeValid = false;
        var mrzVerified = false;
        var mrzLine1 = CleanText(raw.MrzLine1);
        var mrzLine2 = CleanText(raw.MrzLine2);

        if (mrz != null)
        {
            mrzLine1 = mrz.MrzLine1;
            mrzLine2 = mrz.MrzLine2;
            passportValid = mrz.PassportCheckValid;
            dobValid = mrz.DobCheckValid;
            expValid = mrz.ExpiryCheckValid;
            compositeValid = mrz.CompositeCheckValid;
            mrzVerified = mrz.AllCheckDigitsValid;

            if (mrz.PassportCheckValid && !string.IsNullOrWhiteSpace(mrz.PassportNumber))
            {
                if (!string.IsNullOrWhiteSpace(passportNumber) &&
                    !string.Equals(passportNumber, mrz.PassportNumber, StringComparison.OrdinalIgnoreCase))
                {
                    warnings.Add($"Passport number adjusted from visual '{passportNumber}' to verified MRZ '{mrz.PassportNumber}'.");
                }
                passportNumber = mrz.PassportNumber;
                provenance["passportNumber"] = "MRZ";
            }
            else if (!mrz.PassportCheckValid)
            {
                warnings.Add("MRZ passport check digit failed — please verify passport number carefully.");
            }

            if (mrz.DobCheckValid && !string.IsNullOrWhiteSpace(mrz.DateOfBirth))
            {
                if (!string.IsNullOrWhiteSpace(dob) && !string.Equals(dob, mrz.DateOfBirth, StringComparison.Ordinal))
                {
                    warnings.Add($"Date of Birth adjusted from visual '{dob}' to verified MRZ '{mrz.DateOfBirth}'.");
                }
                dob = mrz.DateOfBirth;
                provenance["dateOfBirth"] = "MRZ";
            }
            else if (!mrz.DobCheckValid)
            {
                warnings.Add("MRZ birth date check digit failed — please verify Date of Birth.");
            }

            if (mrz.ExpiryCheckValid && !string.IsNullOrWhiteSpace(mrz.ExpiryDate))
            {
                if (!string.IsNullOrWhiteSpace(expiry) && !string.Equals(expiry, mrz.ExpiryDate, StringComparison.Ordinal))
                {
                    warnings.Add($"Expiry Date adjusted from visual '{expiry}' to verified MRZ '{mrz.ExpiryDate}'.");
                }
                expiry = mrz.ExpiryDate;
                provenance["expiryDate"] = "MRZ";
            }
            else if (!mrz.ExpiryCheckValid)
            {
                warnings.Add("MRZ expiry check digit failed — please verify Expiry Date.");
            }

            if (!string.IsNullOrWhiteSpace(mrz.NationalityCode))
            {
                if (!string.IsNullOrWhiteSpace(natCode) && !string.Equals(natCode, mrz.NationalityCode, StringComparison.OrdinalIgnoreCase))
                {
                    warnings.Add($"Nationality code adjusted from visual '{natCode}' to MRZ '{mrz.NationalityCode}'.");
                }
                natCode = mrz.NationalityCode;
                provenance["nationalityCode"] = "MRZ";
            }
            if (!string.IsNullOrWhiteSpace(mrz.IssuingCountryCode))
            {
                issuingCode = mrz.IssuingCountryCode;
                provenance["issuingCountryCode"] = "MRZ";
            }
            if (!string.IsNullOrWhiteSpace(mrz.Gender) && mrz.Gender != "Other")
            {
                gender = mrz.Gender;
                provenance["gender"] = "MRZ";
            }
            if (string.IsNullOrWhiteSpace(firstName) && !string.IsNullOrWhiteSpace(mrz.FirstName))
            {
                firstName = mrz.FirstName;
                provenance["firstName"] = "MRZ";
            }
            if (string.IsNullOrWhiteSpace(lastName) && !string.IsNullOrWhiteSpace(mrz.LastName))
            {
                lastName = mrz.LastName;
                provenance["lastName"] = "MRZ";
            }
        }
        else
        {
            warnings.Add("MRZ lines could not be parsed cleanly — human review recommended.");
        }

        var nationality = IcaoPassportMrzParser.MapCountryCodeToNationality(natCode);
        if (!string.IsNullOrWhiteSpace(raw.IssueDate) && string.IsNullOrWhiteSpace(issueDate))
        {
            warnings.Add("Passport issue date could not be parsed cleanly — please verify Issue Date.");
        }
        if (string.IsNullOrWhiteSpace(issueDate))
        {
            warnings.Add("Passport issue date was not detected — please verify or enter Issue Date.");
        }

        var (isExpired, withinSixMonths) = IcaoPassportMrzParser.EvaluateExpiry(expiry);
        if (isExpired)
            warnings.Add("Passport is EXPIRED.");
        else if (withinSixMonths)
            warnings.Add("Passport expires within 6 months — check destination rule.");

        var confidence = mrzVerified
            ? "High"
            : passportValid || dobValid || expValid
                ? "Medium"
                : "Low";

        var prefix = gender == "Male" ? "Mr." : gender == "Female" ? "Ms." : string.Empty;
        var fullName = string.Join(' ', new[] { firstName, lastName }, 0, 2).Trim();

        return new PassportOcrResultDto(
            Prefix: prefix,
            FirstName: firstName,
            LastName: lastName,
            FullName: fullName,
            PassportNumber: passportNumber,
            DateOfBirth: dob,
            IssueDate: issueDate,
            ExpiryDate: expiry,
            NationalityCode: natCode,
            Nationality: nationality,
            IssuingCountryCode: issuingCode,
            Gender: gender,
            MrzLine1: mrzLine1,
            MrzLine2: mrzLine2,
            MrzVerified: mrzVerified,
            PassportCheckValid: passportValid,
            DobCheckValid: dobValid,
            ExpiryCheckValid: expValid,
            CompositeCheckValid: compositeValid,
            Confidence: confidence,
            IsExpired: isExpired,
            ExpiresWithinSixMonths: withinSixMonths,
            Warnings: warnings,
            EngineUsed: engineLabel,
            PlaceOfBirth: string.IsNullOrWhiteSpace(placeOfBirth) ? null : placeOfBirth,
            PlaceOfIssue: string.IsNullOrWhiteSpace(placeOfIssue) ? null : placeOfIssue,
            PassportType: string.IsNullOrWhiteSpace(passportType) ? null : passportType,
            AdditionalGivenNames: string.IsNullOrWhiteSpace(additionalGivenNames) ? null : additionalGivenNames,
            FieldProvenance: provenance
        );
    }

    public static string? DetectMimeType(byte[] bytes, string fileName, string? declaredContentType)
    {
        if (bytes.Length >= 4 && bytes[0] == 0x25 && bytes[1] == 0x50 && bytes[2] == 0x44 && bytes[3] == 0x46)
            return "application/pdf";
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return "image/jpeg";
        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
            return "image/png";
        if (bytes.Length >= 12 && bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
            bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50)
            return "image/webp";

        var ext = System.IO.Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        return ext switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".pdf" => "application/pdf",
            _ => declaredContentType is "image/jpeg" or "image/png" or "image/webp" or "application/pdf"
                ? declaredContentType
                : null
        };
    }

    private static string CleanText(string? val) => string.IsNullOrWhiteSpace(val) ? string.Empty : val.Trim();

    private static string NormalizePassportNumber(string? val)
    {
        if (string.IsNullOrWhiteSpace(val)) return string.Empty;
        var sb = new StringBuilder(val.Length);
        foreach (var ch in val.Trim())
        {
            if (char.IsLetterOrDigit(ch))
                sb.Append(char.ToUpperInvariant(ch));
        }
        return sb.ToString();
    }

    private static readonly string[] PassportDateFormats =
    [
        "yyyy-MM-dd",
        "yyyy/MM/dd",
        "dd/MM/yyyy",
        "d/M/yyyy",
        "dd-MM-yyyy",
        "d-M-yyyy",
        "dd MMM yyyy",
        "d MMM yyyy",
        "dd-MMM-yyyy",
        "d-MMM-yyyy",
        "dd.MM.yyyy"
    ];

    public static bool TryNormalizePassportDate(string? raw, out string isoDate)
    {
        isoDate = string.Empty;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        var trimmed = raw.Trim();
        if (trimmed.Length >= 10 && DateOnly.TryParseExact(trimmed[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var isoParsed))
        {
            isoDate = isoParsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return true;
        }

        if (DateOnly.TryParseExact(trimmed, PassportDateFormats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var fmtParsed))
        {
            isoDate = fmtParsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return true;
        }

        if (DateOnly.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var fallback))
        {
            isoDate = fallback.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return true;
        }

        return false;
    }

    private static string NormalizeGender(string? val)
    {
        var s = (val ?? string.Empty).Trim().ToUpperInvariant();
        if (s is "M" or "MALE" or "M." or "MALE (M)" or "M / MALE" or "ذكر") return "Male";
        if (s is "F" or "FEMALE" or "F." or "FEMALE (F)" or "F / FEMALE" or "أنثى") return "Female";
        if (s.StartsWith("MALE", StringComparison.Ordinal)) return "Male";
        if (s.StartsWith("FEMALE", StringComparison.Ordinal)) return "Female";
        return "Other";
    }

    private static string Truncate(string input, int maxLen)
        => string.IsNullOrEmpty(input) || input.Length <= maxLen ? input : input[..maxLen];

    public sealed class GeminiPassportPayload
    {
        public string? FirstName { get; set; }
        public string? LastName { get; set; }
        public string? AdditionalGivenNames { get; set; }
        public string? PassportNumber { get; set; }
        public string? DateOfBirth { get; set; }
        public string? IssueDate { get; set; }
        public string? ExpiryDate { get; set; }
        public string? PlaceOfBirth { get; set; }
        public string? PlaceOfIssue { get; set; }
        public string? PassportType { get; set; }
        public string? NationalityCode { get; set; }
        public string? IssuingCountryCode { get; set; }
        public string? Gender { get; set; }
        public string? MrzLine1 { get; set; }
        public string? MrzLine2 { get; set; }
    }
}
