using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.ServiceRequests;

public sealed class PayrollWorker : Entity
{
    public PayrollWorker(Guid clientId, string name)
    {
        ClientId = clientId;
        Name = name;
    }

    public Guid ClientId { get; private set; }
    public string Name { get; private set; }
}
