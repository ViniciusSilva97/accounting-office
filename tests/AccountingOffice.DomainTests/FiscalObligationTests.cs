using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Routines;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class FiscalObligationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 22, 12, 0, 0, TimeSpan.Zero);
    private static FiscalObligation Create() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
        new(2074, 1, 1), " Obrigação informada ", new(2074, 2, 10), null, " Referência ", Now);
    [Fact]
    public void Planning_and_status_changes_require_reason_and_preserve_identity_and_competence()
    {
        var item = Create(); var id = item.Id; var actor = item.CreatedById;
        Assert.Equal("Obrigação informada", item.Title); Assert.Equal("Referência", item.Reference);
        Assert.Equal(1, item.Version); Assert.Equal(FiscalObligationStatus.Pending, item.Status);
        Assert.False(item.Edit(actor, item.Title, item.DueDate, null, item.Reference, "", Now));
        Assert.Throws<DomainValidationException>(() => item.Edit(actor, "Alterado", item.DueDate, null, "", "", Now));
        Assert.True(item.Edit(actor, "Alterado", item.DueDate.AddDays(1), actor, "Outra", "Conferência", Now.AddMinutes(1)));
        Assert.Equal(2, item.Version); Assert.Equal(new DateOnly(2074, 1, 1), item.Period); Assert.Equal(id, item.Id);
        Assert.True(item.Transition(actor, FiscalObligationStatus.Completed, "Comprovante informado", Now.AddMinutes(2)));
        Assert.False(item.Transition(actor, FiscalObligationStatus.Completed, "Repetido", Now));
        Assert.Throws<DomainConflictException>(() => item.Edit(actor, "Outro", item.DueDate, null, "", "Motivo", Now));
        Assert.Throws<DomainConflictException>(() => item.Transition(actor, FiscalObligationStatus.Cancelled, "Revisão", Now));
        Assert.True(item.Transition(actor, FiscalObligationStatus.Pending, "Reabertura conferida", Now));
        Assert.True(item.Transition(actor, FiscalObligationStatus.Cancelled, "Cadastro indevido", Now));
        Assert.Equal(5, item.Version); Assert.Equal(actor, item.CreatedById); Assert.Equal(Now, item.CreatedAt);
    }
    [Fact]
    public void Invalid_fields_identifiers_dates_and_reasons_do_not_change_the_record()
    {
        var item = Create();
        Assert.Throws<DomainValidationException>(() => item.Edit(Guid.Empty, "Alterado", item.DueDate, null, "", "Motivo", Now));
        Assert.Throws<DomainValidationException>(() => item.Transition(Guid.Empty, FiscalObligationStatus.Completed, "Motivo", Now));
        Assert.Equal("Obrigação informada", item.Title);
        foreach (var title in new[] { "", " ", new string('x', 161) })
            Assert.Throws<DomainValidationException>(() => item.Edit(item.CreatedById, title, item.DueDate, null, "", "Motivo", Now));
        Assert.Throws<DomainValidationException>(() => item.Edit(item.CreatedById, "Título", DateOnly.MinValue, null, "", "Motivo", Now));
        Assert.Throws<DomainValidationException>(() => item.Edit(item.CreatedById, "Título", item.DueDate, Guid.Empty, "", "Motivo", Now));
        Assert.Throws<DomainValidationException>(() => item.Edit(item.CreatedById, "Título", item.DueDate, null, new string('x', 501), "Motivo", Now));
        Assert.Throws<DomainValidationException>(() => item.Transition(item.CreatedById, (FiscalObligationStatus)99, "Motivo", Now));
        Assert.Throws<DomainValidationException>(() => item.Transition(item.CreatedById, FiscalObligationStatus.Completed, "", Now));
        Assert.Throws<DomainValidationException>(() => FiscalObligation.NormalizeReason(new string('x', 1001)));
        Assert.Equal(1, item.Version);
        foreach (var period in new[] { DateOnly.MinValue, new DateOnly(2074, 1, 2), new DateOnly(9999, 1, 1) })
            Assert.Throws<DomainValidationException>(() => new FiscalObligation(Guid.NewGuid(), item.OfficeId, item.ClientId, item.CreatedById,
                period, "Título", item.DueDate, null, null, Now));
        Assert.Throws<DomainValidationException>(() => new FiscalObligation(Guid.Empty, item.OfficeId, item.ClientId,
            item.CreatedById, item.Period, item.Title, item.DueDate, null, null, Now));
    }
}
