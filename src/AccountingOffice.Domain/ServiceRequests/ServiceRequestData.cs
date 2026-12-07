using System.Globalization;

namespace AccountingOffice.Domain.ServiceRequests;

public sealed record OpenServiceRequestData(
    ServiceRequestType Type,
    ServiceRequestPriority Priority,
    string Title,
    string Description,
    ServiceRequestKind? Kind = null,
    AdmissionIntakeData? Admission = null);

public sealed record AdmissionIntakeData(
    string WorkerName,
    string JobTitle,
    DateOnly ExpectedStartDate)
{
    public OpenServiceRequestData ToRequestData()
    {
        var name = WorkerName.Trim();
        var job = JobTitle.Trim();
        var date = ExpectedStartDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        return new OpenServiceRequestData(
            ServiceRequestType.Payroll,
            ServiceRequestPriority.Normal,
            $"Admissão — {job}",
            $"Trabalhador: {name}\nCargo previsto: {job}\nData prevista de início: {date}",
            ServiceRequestKind.PayrollAdmission,
            this);
    }
}

public sealed record AdmissionReceiptDeliveryData(
    string Recipient, DateOnly DeliveredOn, OfficeIntakeChannel Channel, string? EvidenceReference);

public sealed record TriageServiceRequestData(
    ServiceRequestStatus Status,
    ServiceRequestPriority Priority,
    DateOnly? DueDate);
