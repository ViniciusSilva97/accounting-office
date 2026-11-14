using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class FiscalChecklistRevisionTests
{
    [Fact]
    public void Revision_keeps_authorship_titles_and_origin_without_changing_the_workflow()
    {
        var now = new DateTimeOffset(2026, 11, 15, 2, 30, 0, TimeSpan.Zero);
        var actor = new TeamMember(Guid.NewGuid(), "admin@example.com", "Admin fictício", TeamRole.Admin, now);
        var titles = new FiscalChecklist("  Conferir notas  ", "Tratar pendências", "Liberar lote");
        var revision = new FiscalChecklistRevision(actor, 2, titles, now);
        Assert.Equal(actor.Id, revision.RecordedById);
        Assert.Equal(actor.OfficeId, revision.OfficeId);
        Assert.Equal(now, revision.RecordedAt);
        Assert.Equal(2, revision.Revision);
        var routine = new FiscalRoutine(actor.OfficeId, Guid.NewGuid(), new DateOnly(2026, 11, 1), revision: revision);
        Assert.Equal(revision.Id, routine.ChecklistRevisionId);
        Assert.Equal(titles, routine.GetChecklist());
        Assert.Equal(1, routine.WorkflowVersion);
        Assert.Equal(3, routine.TotalSteps);
        Assert.Equal(0, routine.CompletedSteps);
        var next = new FiscalChecklistRevision(actor, 3, FiscalChecklist.Default, now.AddDays(1));
        Assert.NotEqual(revision.Id, next.Id);
        Assert.Equal(titles, routine.GetChecklist());
        Assert.Equal(revision.Id, routine.ChecklistRevisionId);
    }

    [Fact]
    public void Invalid_revisions_and_cross_office_origin_are_rejected()
    {
        var actor = new TeamMember(Guid.NewGuid(), "admin@example.com", "Admin", TeamRole.Admin, DateTimeOffset.UtcNow);
        Assert.Throws<DomainValidationException>(() => new FiscalChecklistRevision(actor, 0, FiscalChecklist.Default, DateTimeOffset.UtcNow));
        var revision = new FiscalChecklistRevision(actor, 1, FiscalChecklist.Default, DateTimeOffset.UtcNow);
        Assert.Throws<DomainValidationException>(() => new FiscalRoutine(Guid.NewGuid(), Guid.NewGuid(),
            new DateOnly(2026, 11, 1), revision: revision));
        var legacy = new FiscalRoutine(actor.OfficeId, Guid.NewGuid(), new DateOnly(2026, 11, 1));
        Assert.Null(legacy.ChecklistRevisionId);
    }

    [Theory]
    [InlineData(TeamRole.Analyst)]
    [InlineData(TeamRole.Accountant)]
    [InlineData(TeamRole.Viewer)]
    public void Only_administrators_can_record_revisions(TeamRole role)
    {
        var actor = new TeamMember(Guid.NewGuid(), "member@example.com", "Membro", role, DateTimeOffset.UtcNow);
        Assert.Throws<DomainAuthorizationException>(() => new FiscalChecklistRevision(actor, 1,
            FiscalChecklist.Default, DateTimeOffset.UtcNow));
    }
}
