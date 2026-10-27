namespace AccountingOffice.Api.Security;

public sealed class PasswordResetDeliveryOptions
{
    public const string SectionName = "PasswordReset";

    public string Mode { get; set; } = "File";
    public string OutboxPath { get; set; } = "/app/password-reset-outbox";
    public string FromEmail { get; set; } = string.Empty;
    public string FromName { get; set; } = "Accounting Office";
    public SmtpOptions Smtp { get; set; } = new();

    public sealed class SmtpOptions
    {
        public string Host { get; set; } = string.Empty;
        public int Port { get; set; } = 587;
        public bool EnableSsl { get; set; } = true;
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }
}

