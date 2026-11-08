using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Routines;

public sealed record FiscalChecklist
{
    public const int MaxTitleLength = 120;
    public const string DefaultReviewTitle = "Conferir documentos recebidos";
    public const string DefaultPendingTitle = "Resolver pendências e divergências";
    public const string DefaultReleaseTitle = "Liberar para apuração externa";

    public static FiscalChecklist Default { get; } =
        new(DefaultReviewTitle, DefaultPendingTitle, DefaultReleaseTitle);

    public FiscalChecklist(string? reviewTitle, string? pendingTitle, string? releaseTitle)
    {
        ReviewTitle = Validate(reviewTitle);
        PendingTitle = Validate(pendingTitle);
        ReleaseTitle = Validate(releaseTitle);
    }

    public string ReviewTitle { get; }
    public string PendingTitle { get; }
    public string ReleaseTitle { get; }

    public string TitleFor(FiscalRoutineStep step) => step switch
    {
        FiscalRoutineStep.ReviewDocuments => ReviewTitle,
        FiscalRoutineStep.ResolvePendingItems => PendingTitle,
        FiscalRoutineStep.ReleaseForExternalProcessing => ReleaseTitle,
        _ => throw new ArgumentOutOfRangeException(nameof(step)),
    };

    private static string Validate(string? title)
    {
        var value = title?.Trim();
        if (string.IsNullOrWhiteSpace(value) || value.Length > MaxTitleLength)
            throw new DomainValidationException("Informe um título de até 120 caracteres para cada etapa fiscal.");

        return value;
    }
}
