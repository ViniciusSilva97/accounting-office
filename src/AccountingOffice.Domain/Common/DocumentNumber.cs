namespace AccountingOffice.Domain.Common;

public static class DocumentNumber
{
    public static string Normalize(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return string.Concat(value.Where(char.IsDigit));
    }

    public static string ForEntity(string value, bool isCompany)
    {
        var normalized = Normalize(value);
        var expectedLength = isCompany ? 14 : 11;

        if (normalized.Length != expectedLength)
        {
            throw new DomainValidationException(
                "O documento não corresponde ao tipo de pessoa selecionado.");
        }

        return normalized;
    }
}

