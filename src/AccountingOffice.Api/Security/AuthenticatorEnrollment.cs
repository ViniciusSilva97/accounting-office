using QRCoder;

namespace AccountingOffice.Api.Security;

public static class AuthenticatorEnrollment
{
    public static string FormatKey(string key) => string.Join(
        ' ',
        Enumerable.Range(0, (key.Length + 3) / 4)
            .Select(index => key.Substring(index * 4, Math.Min(4, key.Length - index * 4))));

    public static string BuildQrCodeImageData(string key, string accountName)
    {
        const string issuer = "Accounting Office";
        var label = $"{issuer}:{accountName}";
        var uri = $"otpauth://totp/{Uri.EscapeDataString(label)}"
            + $"?secret={Uri.EscapeDataString(key)}"
            + $"&issuer={Uri.EscapeDataString(issuer)}&digits=6&period=30";
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(uri, QRCodeGenerator.ECCLevel.Q);
        using var qrCode = new PngByteQRCode(data);
        return $"data:image/png;base64,{Convert.ToBase64String(qrCode.GetGraphic(8))}";
    }
}
