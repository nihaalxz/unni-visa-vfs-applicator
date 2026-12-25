using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace TexasApplicatorPortal.Infrastructure.Services.Ocr;

public sealed record MrzParsedData(
    string Prefix,
    string FirstName,
    string LastName,
    string PassportNumber,
    string DateOfBirth,
    string ExpiryDate,
    string NationalityCode,
    string Nationality,
    string IssuingCountryCode,
    string Gender,
    string MrzLine1,
    string MrzLine2,
    bool PassportCheckValid,
    bool DobCheckValid,
    bool ExpiryCheckValid,
    bool CompositeCheckValid
)
{
    public bool AllCheckDigitsValid =>
        PassportCheckValid && DobCheckValid && ExpiryCheckValid && CompositeCheckValid;
}

/// <summary>
/// Deterministic ICAO 9303 TD3 passport MRZ parser and check-digit validator.
/// </summary>
public static class IcaoPassportMrzParser
{
    private static readonly int[] Weights = [7, 3, 1];

    private static readonly Dictionary<string, string> CountryMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["IND"] = "Indian",
        ["BHR"] = "Bahraini",
        ["SAU"] = "Saudi",
        ["ARE"] = "Emirati",
        ["KWT"] = "Kuwaiti",
        ["OMN"] = "Omani",
        ["QAT"] = "Qatari",
        ["PAK"] = "Pakistani",
        ["BGD"] = "Bangladeshi",
        ["NPL"] = "Nepalese",
        ["LKA"] = "Sri Lankan",
        ["PHL"] = "Filipino",
        ["EGY"] = "Egyptian",
        ["JOR"] = "Jordanian",
        ["LBN"] = "Lebanese",
        ["SYR"] = "Syrian",
        ["YEM"] = "Yemeni",
        ["GBR"] = "British",
        ["USA"] = "American",
        ["CAN"] = "Canadian",
        ["AUS"] = "Australian",
        ["DEU"] = "German",
        ["D"] = "German",
        ["FRA"] = "French",
        ["ITA"] = "Italian",
        ["ESP"] = "Spanish",
        ["IDN"] = "Indonesian",
        ["MYS"] = "Malaysian",
        ["SGP"] = "Singaporean",
        ["KEN"] = "Kenyan",
        ["NGA"] = "Nigerian",
        ["ETH"] = "Ethiopian",
        ["SDN"] = "Sudanese",
        ["MAR"] = "Moroccan",
        ["TUN"] = "Tunisian",
        ["TUR"] = "Turkish",
        ["CHN"] = "Chinese",
        ["JPN"] = "Japanese",
        ["KOR"] = "South Korean",
        ["RUS"] = "Russian",
        ["ZAF"] = "South African"
    };

    public static int ComputeCheckDigit(string input)
    {
        var sum = 0;
        for (var i = 0; i < input.Length; i++)
        {
            var ch = char.ToUpperInvariant(input[i]);
            int val;
            if (ch >= '0' && ch <= '9')
                val = ch - '0';
            else if (ch >= 'A' && ch <= 'Z')
                val = ch - 'A' + 10;
            else
                val = 0;

            sum += val * Weights[i % 3];
        }
        return sum % 10;
    }

    public static string NormalizeMrzLine(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        var sb = new StringBuilder(44);
        foreach (var ch in raw.Trim())
        {
            if (char.IsWhiteSpace(ch))
                continue;
            if (ch == '«' || ch == '<')
            {
                sb.Append('<');
                continue;
            }
            var upper = char.ToUpperInvariant(ch);
            if ((upper >= 'A' && upper <= 'Z') || (upper >= '0' && upper <= '9'))
                sb.Append(upper);
        }

        var cleaned = sb.ToString();
        if (cleaned.Length > 44)
            cleaned = cleaned[..44];
        else if (cleaned.Length < 44)
            cleaned = cleaned.PadRight(44, '<');

        return cleaned;
    }

    public static MrzParsedData? TryParse(string? rawLine1, string? rawLine2)
    {
        if (string.IsNullOrWhiteSpace(rawLine1) || string.IsNullOrWhiteSpace(rawLine2))
            return null;

        var l1 = NormalizeMrzLine(rawLine1);
        var l2 = NormalizeMrzLine(rawLine2);

        if (l1.Length != 44 || l2.Length != 44 || l1[0] != 'P')
            return null;

        var issuingCode = CleanFiller(l1.Substring(2, 3));
        var namesSection = l1.Substring(5, 39);
        var nameParts = namesSection.Split("<<", 2, StringSplitOptions.None);
        var lastName = ToTitleCaseName(CleanFiller(nameParts[0].Replace('<', ' ')));
        var firstName = nameParts.Length > 1
            ? ToTitleCaseName(CleanFiller(nameParts[1].Replace('<', ' ')))
            : string.Empty;

        var passportField = l2.Substring(0, 9);
        var passportCheckChar = l2[9];
        var passportValid = int.TryParse(passportCheckChar.ToString(), out var pCheck) &&
                            ComputeCheckDigit(passportField) == pCheck;

        var passportNumber = CleanFiller(passportField).Replace("<", string.Empty);

        var natCode = CleanFiller(l2.Substring(10, 3));
        var dobField = l2.Substring(13, 6);
        var dobCheckChar = l2[19];
        var dobValid = int.TryParse(dobCheckChar.ToString(), out var dCheck) &&
                       ComputeCheckDigit(dobField) == dCheck;

        var genderRaw = l2[20];
        var gender = genderRaw switch
        {
            'M' => "Male",
            'F' => "Female",
            _ => "Other"
        };

        var expField = l2.Substring(21, 6);
        var expCheckChar = l2[27];
        var expValid = int.TryParse(expCheckChar.ToString(), out var eCheck) &&
                       ComputeCheckDigit(expField) == eCheck;

        var optionalField = l2.Substring(28, 15);
        var compositeCheckChar = l2[43];
        var compositeInput = string.Concat(
            l2.AsSpan(0, 10),
            l2.AsSpan(13, 7),
            l2.AsSpan(21, 22));
        var compositeValid = int.TryParse(compositeCheckChar.ToString(), out var cCheck) &&
                             ComputeCheckDigit(compositeInput) == cCheck;

        _ = optionalField; // reserved for validation slice above

        var dobIso = ParseMrzDate(dobField, isExpiry: false);
        var expIso = ParseMrzDate(expField, isExpiry: true);
        var nationality = MapCountryCodeToNationality(natCode);
        var prefix = gender == "Male" ? "Mr." : gender == "Female" ? "Ms." : string.Empty;

        return new MrzParsedData(
            Prefix: prefix,
            FirstName: firstName,
            LastName: lastName,
            PassportNumber: passportNumber,
            DateOfBirth: dobIso,
            ExpiryDate: expIso,
            NationalityCode: natCode,
            Nationality: nationality,
            IssuingCountryCode: issuingCode,
            Gender: gender,
            MrzLine1: l1,
            MrzLine2: l2,
            PassportCheckValid: passportValid,
            DobCheckValid: dobValid,
            ExpiryCheckValid: expValid,
            CompositeCheckValid: compositeValid
        );
    }

    public static string MapCountryCodeToNationality(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
            return string.Empty;
        var clean = code.Trim().ToUpperInvariant();
        return CountryMap.TryGetValue(clean, out var nationality) ? nationality : clean;
    }

    public static (bool IsExpired, bool ExpiresWithinSixMonths) EvaluateExpiry(string? isoDate)
    {
        if (string.IsNullOrWhiteSpace(isoDate) ||
            !DateOnly.TryParseExact(isoDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var expiry))
        {
            return (false, false);
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (expiry < today)
            return (true, true);

        return (false, expiry <= today.AddMonths(6));
    }

    private static string ParseMrzDate(string yymmdd, bool isExpiry)
    {
        if (yymmdd.Length != 6 ||
            !int.TryParse(yymmdd.AsSpan(0, 2), out var yy) ||
            !int.TryParse(yymmdd.AsSpan(2, 2), out var mm) ||
            !int.TryParse(yymmdd.AsSpan(4, 2), out var dd))
        {
            return string.Empty;
        }

        var currentYear = DateTime.UtcNow.Year;
        var currentTwoDigit = currentYear % 100;

        int fullYear;
        if (isExpiry)
        {
            // Expiry is generally between -20 and +50 years from today
            fullYear = yy <= currentTwoDigit + 50 ? 2000 + yy : 1900 + yy;
        }
        else
        {
            // DOB cannot be in the future
            fullYear = yy > currentTwoDigit ? 1900 + yy : 2000 + yy;
        }

        if (mm < 1 || mm > 12 || dd < 1 || dd > 31)
            return string.Empty;

        try
        {
            var dt = new DateOnly(fullYear, mm, dd);
            return dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string CleanFiller(string input)
    {
        return input.Replace('<', ' ').Trim();
    }

    private static string ToTitleCaseName(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return string.Empty;

        var parts = input.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < parts.Length; i++)
        {
            var p = parts[i].ToLowerInvariant();
            parts[i] = char.ToUpperInvariant(p[0]) + (p.Length > 1 ? p[1..] : string.Empty);
        }
        return string.Join(' ', parts);
    }
}
