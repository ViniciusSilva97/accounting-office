using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class FiscalTemplateRevisionTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 18, 23, 0, 0, TimeSpan.Zero);
    private static TeamMember Admin() => new(Guid.NewGuid(), "admin@example.com", "Admin fictício", TeamRole.Admin, Now);

    [Fact]
    public void Revisions_preserve_identity_scope_authorship_and_three_step_titles()
    {
        var actor = Admin();
        var templateId = Guid.NewGuid();
        var first = new FiscalTemplateRevision(actor, templateId, null, "  Comércio  ", " Fiscal ",
            " Comércio local ", new(2027, 1, 1), FiscalChecklist.Default, Now);
        var titles = new FiscalChecklist("Conferir lote", "Tratar lote", "Liberar lote");
        var next = new FiscalTemplateRevision(actor, templateId, first, "Comércio revisado", "Fiscal",
            "Comércio local", new(2027, 3, 1), titles, Now.AddDays(1));
        Assert.Equal(1, first.Revision);
        Assert.Equal(2, next.Revision);
        Assert.NotEqual(first.Id, next.Id);
        Assert.Equal(templateId, next.TemplateId);
        Assert.Equal(actor.OfficeId, next.OfficeId);
        Assert.Equal(actor.Id, next.RecordedById);
        Assert.Equal(Now.AddDays(1), next.RecordedAt);
        Assert.Equal("Comércio", first.Name);
        Assert.Equal(FiscalChecklist.Default, first.GetChecklist());
        Assert.Equal(titles, next.GetChecklist());
        Assert.Equal(new DateOnly(2027, 1, 1), first.EffectiveFrom);
    }

    [Theory]
    [InlineData("", "Fiscal", "Comércio")]
    [InlineData("Nome", " ", "Comércio")]
    [InlineData("Nome", "Fiscal", "")]
    public void Labels_are_required(string name, string service, string profile) =>
        Assert.Throws<DomainValidationException>(() => new FiscalTemplateRevision(Admin(), Guid.NewGuid(), null,
            name, service, profile, new(2027, 1, 1), FiscalChecklist.Default, Now));

    [Fact]
    public void Invalid_identity_period_labels_and_previous_scope_are_rejected()
    {
        var actor = Admin();
        var id = Guid.NewGuid();
        FiscalTemplateRevision Make(Guid key, FiscalTemplateRevision? previous, DateOnly date,
            string name = "Nome", string service = "Fiscal", string profile = "Comércio") =>
            new(actor, key, previous, name, service, profile, date, FiscalChecklist.Default, Now);
        Assert.Throws<DomainValidationException>(() => Make(Guid.Empty, null, new(2027, 1, 1)));
        Assert.Throws<DomainValidationException>(() => Make(id, null, new(2027, 1, 2)));
        Assert.Throws<DomainValidationException>(() => Make(id, null, DateOnly.MinValue));
        Assert.Throws<DomainValidationException>(() => Make(id, null, new(2027, 1, 1), new string('a', 121)));
        Assert.Throws<DomainValidationException>(() => Make(id, null, new(2027, 1, 1), service: new string('a', 121)));
        Assert.Throws<DomainValidationException>(() => Make(id, null, new(2027, 1, 1), profile: new string('a', 121)));
        var first = Make(id, null, new(2027, 1, 1));
        Assert.Throws<DomainValidationException>(() => Make(id, first, new(2027, 1, 1)));
        Assert.Throws<DomainValidationException>(() => Make(id, first, new(2026, 12, 1)));
        Assert.Throws<DomainValidationException>(() => Make(Guid.NewGuid(), first, new(2027, 2, 1)));
        Assert.Throws<DomainValidationException>(() => Make(id, first, new(2027, 2, 1), service: "Outro"));
        Assert.Throws<DomainValidationException>(() => Make(id, first, new(2027, 2, 1), profile: "Outro"));
        Assert.Throws<DomainValidationException>(() => new FiscalTemplateRevision(Admin(), id, first,
            "Nome", "Fiscal", "Comércio", new(2027, 2, 1), FiscalChecklist.Default, Now));
    }

    [Theory]
    [InlineData(TeamRole.Analyst)]
    [InlineData(TeamRole.Accountant)]
    [InlineData(TeamRole.Viewer)]
    public void Publication_requires_an_active_administrator(TeamRole role)
    {
        var actor = new TeamMember(Guid.NewGuid(), "member@example.com", "Membro", role, Now);
        Assert.Throws<DomainAuthorizationException>(() => new FiscalTemplateRevision(actor, Guid.NewGuid(), null,
            "Nome", "Fiscal", "Comércio", new(2027, 1, 1), FiscalChecklist.Default, Now));
    }
}
