using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;

namespace AccountingOffice.Domain.Routines;

public sealed class FiscalAutomationAuthorization : Entity
{
    public const string PolicyName = "monthly-generation-v1";
    private FiscalAutomationAuthorization() { }
    public FiscalAutomationAuthorization(FiscalRecurrence rule, FiscalAutomationApproval preparation, TeamMember actor,
        int day, int hour, int minute, int maximumOverdueMonths, string reason, DateTimeOffset now)
    {
        if (!actor.IsActive || actor.Role != TeamRole.Admin || actor.OfficeId != rule.OfficeId)
            throw new DomainAuthorizationException("A automação exige autorização administrativa do escritório.");
        if (!preparation.Matches(rule, preparation.TemplateRevisionId, preparation.ChecklistRevisionId, preparation.Timezone))
            throw new DomainConflictException("Confira uma nova preparação antes de autorizar a operação.");
        ValidateSchedule(day, hour, minute, maximumOverdueMonths);
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 500)
            throw new DomainValidationException("Informe um motivo de até 500 caracteres.");
        OfficeId = rule.OfficeId; ClientId = rule.ClientId; RecurrenceId = rule.Id;
        PreparationId = preparation.Id; AuthorizedById = actor.Id; ResponsibleId = rule.ResponsibleId;
        TemplateRevisionId = preparation.TemplateRevisionId; ChecklistRevisionId = preparation.ChecklistRevisionId;
        Timezone = preparation.Timezone; FirstPeriod = rule.NextPeriod; InitialControlVersion = rule.Version;
        Day = day; Hour = hour; Minute = minute; MaximumOverdueMonths = maximumOverdueMonths;
        Reason = reason.Trim(); RecordedAt = now;
    }
    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid RecurrenceId { get; private set; }
    public Guid PreparationId { get; private set; }
    public Guid AuthorizedById { get; private set; }
    public Guid ResponsibleId { get; private set; }
    public Guid? TemplateRevisionId { get; private set; }
    public Guid? ChecklistRevisionId { get; private set; }
    public string Timezone { get; private set; } = "";
    public string Policy { get; private set; } = PolicyName;
    public DateOnly FirstPeriod { get; private set; }
    public int InitialControlVersion { get; private set; }
    public int Day { get; private set; }
    public int Hour { get; private set; }
    public int Minute { get; private set; }
    public int MaximumOverdueMonths { get; private set; }
    public string Reason { get; private set; } = "";
    public DateTimeOffset RecordedAt { get; private set; }
    public static void ValidateSchedule(int day, int hour, int minute, int months)
    {
        if (day is < 1 or > 28 || hour is < 0 or > 23 || minute is < 0 or > 59 || months is < 0 or > 2)
            throw new DomainValidationException("Use dia de 1 a 28, horário válido e limite de zero a dois meses atrasados.");
    }
}
