using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class FiscalRoutineTemplateOriginTests
{
    [Fact]
    public void Template_origin_is_scoped_monthly_and_cannot_be_combined_with_standard_origin()
    {
        var now = DateTimeOffset.UtcNow;
        var actor = new TeamMember(Guid.NewGuid(), "admin@example.com", "Admin", TeamRole.Admin, now);
        var titles = new FiscalChecklist("Conferir lote", "Conferir pendências", "Liberar lote");
        var template = new FiscalTemplateRevision(actor, Guid.NewGuid(), null, "Nome", "Fiscal", "Comércio",
            new(2045, 1, 1), titles, now);
        var standard = new FiscalChecklistRevision(actor, 1, FiscalChecklist.Default, now);
        var clientId = Guid.NewGuid();
        FiscalRoutine Make(Guid office, DateOnly period, FiscalChecklistRevision? revision = null) =>
            new(office, clientId, period, revision: revision, templateRevision: template);
        Assert.Throws<DomainValidationException>(() => Make(Guid.NewGuid(), new(2045, 1, 1)));
        Assert.Throws<DomainValidationException>(() => Make(actor.OfficeId, new(2044, 12, 1)));
        Assert.Throws<DomainValidationException>(() => Make(actor.OfficeId, new(2045, 1, 2)));
        Assert.Throws<DomainValidationException>(() => Make(actor.OfficeId, new(2045, 1, 1), standard));
        var routine = Make(actor.OfficeId, new(2045, 1, 1));
        Assert.Equal(template.Id, routine.TemplateRevisionId);
        Assert.Null(routine.ChecklistRevisionId);
        Assert.Equal(titles, routine.GetChecklist());
        Assert.Equal(1, routine.WorkflowVersion);
        Assert.Equal(3, routine.TotalSteps);
        var next = new FiscalTemplateRevision(actor, template.TemplateId, template, "Revisado", "Fiscal", "Comércio",
            new(2045, 2, 1), FiscalChecklist.Default, now.AddDays(1));
        Assert.NotEqual(template.Id, next.Id);
        Assert.Equal(template.Id, routine.TemplateRevisionId);
        Assert.Equal(titles, routine.GetChecklist());
        var legacy = new FiscalRoutine(actor.OfficeId, clientId, new(2045, 1, 1), revision: standard);
        Assert.Null(legacy.TemplateRevisionId);
        Assert.Equal(standard.Id, legacy.ChecklistRevisionId);
    }
}
