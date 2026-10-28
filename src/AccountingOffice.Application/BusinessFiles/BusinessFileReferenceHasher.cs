using System.Security.Cryptography;
using System.Text;
using AccountingOffice.Domain.BusinessFiles;

namespace AccountingOffice.Application.BusinessFiles;

public static class BusinessFileReferenceHasher
{
    public const string NFeAccessKeyScheme = "NFE_ACCESS_KEY";
    public const string CTeAccessKeyScheme = "CTE_ACCESS_KEY";
    public const string MDFeAccessKeyScheme = "MDFE_ACCESS_KEY";

    public static BusinessFileReferenceData Create(
        string scheme,
        string value,
        BusinessFileReferenceRole role)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Informe o valor da referência fiscal.", nameof(value));
        }

        var normalized = value.Trim().ToUpperInvariant();
        var hash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))
            .ToLowerInvariant();
        return new BusinessFileReferenceData(scheme, hash, role);
    }
}
