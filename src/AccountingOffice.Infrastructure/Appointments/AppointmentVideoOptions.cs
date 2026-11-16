using System.Text.RegularExpressions;

namespace AccountingOffice.Infrastructure.Appointments;

public sealed class AppointmentVideoOptions
{
    public const string SectionName = "AppointmentVideo";
    public bool Enabled { get; set; }
    public bool GroupEnabled { get; set; }
    public bool LocalTesting { get; set; }
    public string[] TurnUrls { get; set; } = [];
    public string TurnSharedSecret { get; set; } = "";

    public bool IsValid() => !Enabled || LocalTesting || (!string.IsNullOrWhiteSpace(TurnSharedSecret) && TurnSharedSecret.Length >= 32 && TurnUrls.Length is >= 1 and <= 4
        && TurnUrls.All(url => url.Length <= 256 && Regex.IsMatch(url,
            @"^turns?:([a-zA-Z0-9.-]+|\[[a-fA-F0-9:]+\])(:[0-9]{1,5})?(\?transport=(udp|tcp))?$",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))));
}

