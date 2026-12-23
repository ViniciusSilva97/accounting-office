using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Accounting;

public enum LedgerAccountGroup
{
    Asset = 1,
    Liability = 2,
    Equity = 3,
    Revenue = 4,
    Expense = 5,
}

public sealed class LedgerAccount
{
    private LedgerAccount() { }

    public Guid ClientId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public LedgerAccountGroup Group { get; private set; }
    public bool IsActive { get; private set; }
    public Guid CreatedById { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static LedgerAccount Create(Guid clientId, string? code, string? name, LedgerAccountGroup group,
        Guid actorId, DateTimeOffset now)
    {
        var normalizedCode = NormalizeCode(code);
        var normalizedName = name?.Trim();
        if (string.IsNullOrEmpty(normalizedName) || normalizedName.Length > 120)
            throw new DomainValidationException("Informe o nome da conta com até 120 caracteres.");
        if (!Enum.IsDefined(group))
            throw new DomainValidationException("Selecione o grupo contábil da conta.");

        return new LedgerAccount
        {
            ClientId = clientId,
            Code = normalizedCode,
            Name = normalizedName,
            Group = group,
            IsActive = true,
            CreatedById = actorId,
            CreatedAt = now,
        };
    }

    public static string NormalizeCode(string? value)
    {
        var code = value?.Trim();
        if (string.IsNullOrEmpty(code) || code.Length > 24
            || code.Split('.').Any(segment => segment.Length == 0 || !segment.All(char.IsAsciiDigit)))
            throw new DomainValidationException("Informe um código com até 24 caracteres, usando números e pontos entre os grupos.");

        return code;
    }
}
