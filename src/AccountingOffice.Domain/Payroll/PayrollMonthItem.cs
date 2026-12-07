namespace AccountingOffice.Domain.Payroll;

public sealed class PayrollMonthItem
{
    private PayrollMonthItem() { }

    public Guid Id { get; private set; }
    public Guid ClientId { get; private set; }
    public DateOnly Period { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public Guid OpenedById { get; private set; }
    public DateTimeOffset OpenedAt { get; private set; }
    public Guid? ResolvedById { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }
}
