using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Routines;

namespace AccountingOffice.Domain.Offices;

public sealed class Office : Entity
{
    private Office()
    {
    }

    public Office(
        string legalName,
        string? tradeName,
        string taxId,
        string email,
        DateTimeOffset now,
        string timezone = "America/Sao_Paulo")
    {
        LegalName = Required(legalName, "A razão social do escritório é obrigatória.");
        TradeName = tradeName?.Trim() ?? string.Empty;
        TaxId = DocumentNumber.ForEntity(taxId, isCompany: true);
        Email = Required(email, "O e-mail do escritório é obrigatório.").ToLowerInvariant();
        Timezone = Required(timezone, "O fuso horário do escritório é obrigatório.");
        CreatedAt = now;
        UpdatedAt = now;
    }

    public string LegalName { get; private set; } = string.Empty;
    public string TradeName { get; private set; } = string.Empty;
    public string TaxId { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;
    public string Phone { get; private set; } = string.Empty;
    public string Timezone { get; private set; } = "America/Sao_Paulo";
    public bool IsActive { get; private set; } = true;
    public bool PortalRequestsEnabled { get; private set; } = true;
    public bool PortalRequestOpeningEnabled { get; private set; } = true;
    public bool PortalFileUploadEnabled { get; private set; } = true;
    public bool PortalDocumentsEnabled { get; private set; } = true;
    public bool PortalConversationsEnabled { get; private set; } = true;
    public bool PortalMeetingsEnabled { get; private set; } = true;
    // Legacy column kept for databases that used the local assistant.
    public bool AssistantEnabled { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public string FiscalReviewTitle { get; private set; } = FiscalChecklist.DefaultReviewTitle;
    public string FiscalPendingTitle { get; private set; } = FiscalChecklist.DefaultPendingTitle;
    public string FiscalReleaseTitle { get; private set; } = FiscalChecklist.DefaultReleaseTitle;

    public FiscalChecklist GetFiscalChecklist() => new(FiscalReviewTitle, FiscalPendingTitle, FiscalReleaseTitle);

    public bool SetFiscalChecklist(FiscalChecklist checklist, DateTimeOffset now)
    {
        if (GetFiscalChecklist() == checklist)
            return false;

        FiscalReviewTitle = checklist.ReviewTitle;
        FiscalPendingTitle = checklist.PendingTitle;
        FiscalReleaseTitle = checklist.ReleaseTitle;
        UpdatedAt = now;
        return true;
    }

    public void SetPortalRequestOpening(bool enabled, DateTimeOffset now)
    {
        PortalRequestOpeningEnabled = enabled;
        UpdatedAt = now;
    }

    public void SetPortalFileUpload(bool enabled, DateTimeOffset now)
    {
        PortalFileUploadEnabled = enabled;
        UpdatedAt = now;
    }

    public void SetPortalDocuments(bool enabled, DateTimeOffset now)
    {
        PortalDocumentsEnabled = enabled;
        UpdatedAt = now;
    }

    public void SetPortalConversations(bool enabled, DateTimeOffset now)
    {
        PortalConversationsEnabled = enabled;
        UpdatedAt = now;
    }

    public void SetPortalMeetings(bool enabled, DateTimeOffset now)
    {
        PortalMeetingsEnabled = enabled;
        UpdatedAt = now;
    }

    public void SetPortalRequests(bool enabled, DateTimeOffset now)
    {
        PortalRequestsEnabled = enabled;
        UpdatedAt = now;
    }

    private static string Required(string value, string message)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainValidationException(message);
        }

        return value.Trim();
    }
}
