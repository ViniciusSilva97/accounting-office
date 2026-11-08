using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Routines;

public sealed class FiscalPendingItem : Entity
{
    public const int MaxTitleLength = 180;

    private FiscalPendingItem()
    {
    }

    internal FiscalPendingItem(Guid id, Guid routineId, string title, DateTimeOffset openedAt) : base(id)
    {
        RoutineId = routineId;
        Title = title;
        OpenedAt = openedAt;
    }

    public Guid RoutineId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public DateTimeOffset OpenedAt { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }

    public static string NormalizeTitle(string? title)
    {
        var normalized = title?.Trim();
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > MaxTitleLength)
            throw new DomainValidationException("Informe a pendência com até 180 caracteres.");

        return normalized;
    }

    public bool Resolve(DateTimeOffset resolvedAt)
    {
        if (ResolvedAt.HasValue)
            return false;

        ResolvedAt = resolvedAt;
        return true;
    }
}
