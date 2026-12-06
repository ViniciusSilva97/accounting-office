using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.ServiceRequests;

[Flags]
public enum AdmissionChecklistItem
{
    None = 0,
    WorkerDetails = 1,
    EmploymentTerms = 2,
    MedicalExam = 4,
    ConditionalDocuments = 8,
}

public static class AdmissionChecklist
{
    public static IReadOnlyList<AdmissionChecklistItem> Items { get; } = Array.AsReadOnly(new[]
    {
        AdmissionChecklistItem.WorkerDetails,
        AdmissionChecklistItem.EmploymentTerms,
        AdmissionChecklistItem.MedicalExam,
        AdmissionChecklistItem.ConditionalDocuments,
    });

    public static string Label(AdmissionChecklistItem item) => item switch
    {
        AdmissionChecklistItem.WorkerDetails => "Cadastro do trabalhador",
        AdmissionChecklistItem.EmploymentTerms => "Condições da contratação",
        AdmissionChecklistItem.MedicalExam => "Exame admissional",
        AdmissionChecklistItem.ConditionalDocuments => "Comprovantes condicionais",
        _ => throw new DomainValidationException("Selecione um item do checklist de admissão."),
    };
}
