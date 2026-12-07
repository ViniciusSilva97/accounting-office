namespace AccountingOffice.Domain.Payroll;

public enum PayrollMonthDocumentKind
{
    Receipt,
    Guide,
}

public sealed class PayrollMonthDocument
{
    private PayrollMonthDocument() { }

    public Guid Id { get; private set; }
    public Guid ClientId { get; private set; }
    public DateOnly Period { get; private set; }
    public Guid VersionId { get; private set; }
    public PayrollMonthDocumentKind Kind { get; private set; }
    public Guid LinkedById { get; private set; }
    public DateTimeOffset LinkedAt { get; private set; }
    public Guid? RemovedById { get; private set; }
    public DateTimeOffset? RemovedAt { get; private set; }
}
