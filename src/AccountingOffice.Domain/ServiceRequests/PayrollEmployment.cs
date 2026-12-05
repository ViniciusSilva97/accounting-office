namespace AccountingOffice.Domain.ServiceRequests;

public sealed class PayrollEmployment
{
    public PayrollEmployment(Guid requestId, Guid clientId, Guid workerId, string jobTitle, DateOnly expectedStartDate)
    {
        RequestId = requestId;
        ClientId = clientId;
        WorkerId = workerId;
        JobTitle = jobTitle;
        ExpectedStartDate = expectedStartDate;
    }

    public Guid RequestId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid WorkerId { get; private set; }
    public string JobTitle { get; private set; }
    public DateOnly ExpectedStartDate { get; private set; }
}
