namespace AccountingOffice.Domain.Payroll;

public sealed class PayrollMonth
{
    private PayrollMonth() { }

    public Guid ClientId { get; private set; }
    public DateOnly Period { get; private set; }
    public Guid OpenedById { get; private set; }
    public DateTimeOffset OpenedAt { get; private set; }
    public Guid? ProcessedById { get; private set; }
    public DateTimeOffset? ProcessedAt { get; private set; }
    public string? ExternalReference { get; private set; }
    public Guid? ClosedById { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
}
