using System;

namespace TexasApplicatorPortal.Domain.Entities;

public sealed class ApplicatorApplicant
{
    public long Id { get; set; }
    public long DraftId { get; set; }
    public int SortOrder { get; set; }

    public string? Prefix { get; set; }
    public string? FirstName { get; set; }
    public string? SecondName { get; set; }
    public string? OtherName { get; set; }
    public string? LastName { get; set; }
    public string? PassportNumber { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public DateOnly? IssueDate { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    public string? PlaceOfBirth { get; set; }
    public string? PlaceOfIssue { get; set; }
    public string? PassportType { get; set; }
    public bool? HasArabicPassport { get; set; }
    public string? NationalityCode { get; set; }
    public string? Nationality { get; set; }
    public string? IssuingCountryCode { get; set; }
    public string? Gender { get; set; }
    public string? MaritalStatus { get; set; }
    public string? Religion { get; set; }

    public string? Occupation { get; set; }
    public string? Qualification { get; set; }
    public string? SourceOfDegree { get; set; }

    public string? PhoneCountryCode { get; set; }
    public string? PhoneNumber { get; set; }
    public string? Email { get; set; }

    public string? PortOfEntry { get; set; }
    public string? PurposeOfVisit { get; set; }
    public string? TransportMode { get; set; }

    public string? City { get; set; }
    public string? District { get; set; }
    public string? AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public string? PostalCode { get; set; }

    public bool MrzVerified { get; set; }
    public string? OcrConfidence { get; set; }
    public string? OcrWarningsJson { get; set; }
    public string? FieldProvenanceJson { get; set; }
    public bool IsHumanVerified { get; set; }

    public string? PassportFileName { get; set; }
    public string? PassportFilePath { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public ApplicatorDraft Draft { get; set; } = null!;
}
