using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class FiscalRoutineEvidenceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Evidence_preserves_the_selected_version_author_and_time()
    {
        var routine = Routine();
        var actor = new TeamMember(routine.OfficeId, "reviewer@example.com", "Revisor", TeamRole.Admin, Now);
        var document = Document(routine);
        var version = document.Versions.Single();
        var id = Guid.NewGuid();
        var evidence = FiscalRoutineEvidence.Record(id, routine, document, version, actor.Id, Now);
        document.AddOfficeVersion(actor, File("new"), Now.AddMinutes(1));
        Assert.Equal(id, evidence.Id);
        Assert.Equal(routine.Id, evidence.RoutineId);
        Assert.Equal(version.Id, evidence.VersionId);
        Assert.Equal(actor.Id, evidence.RecordedById);
        Assert.Equal(Now, evidence.RecordedAt);
        Assert.Equal(2, document.Versions.Count);
        Assert.Equal(0, routine.CompletedSteps);
        Assert.Null(evidence.RemovedAt);
    }

    [Theory]
    [InlineData("office")]
    [InlineData("client")]
    [InlineData("period")]
    [InlineData("category")]
    [InlineData("version")]
    public void Evidence_requires_a_matching_fiscal_document_and_version(string mismatch)
    {
        var routine = Routine();
        var document = ClientDocument.Create(mismatch == "office" ? Guid.NewGuid() : routine.OfficeId,
            mismatch == "client" ? Guid.NewGuid() : routine.ClientId, ClientDocumentActorKind.OfficeMember,
            Guid.NewGuid(), "Documento fictício", mismatch == "category" ? ClientDocumentCategory.Accounting : ClientDocumentCategory.Fiscal,
            mismatch == "period" ? routine.Period.AddMonths(1) : routine.Period, File("original"), Now);
        var version = mismatch == "version" ? Document(routine).Versions.Single() : document.Versions.Single();
        Assert.Throws<DomainValidationException>(() => FiscalRoutineEvidence.Record(Guid.NewGuid(), routine,
            document, version, Guid.NewGuid(), Now));
    }

    [Fact]
    public void Withdrawal_preserves_the_original_and_is_idempotent()
    {
        var routine = Routine();
        var document = Document(routine);
        var evidence = FiscalRoutineEvidence.Record(Guid.NewGuid(), routine, document, document.Versions.Single(), Guid.NewGuid(), Now);
        var actor = Guid.NewGuid();
        Assert.True(evidence.Withdraw(routine, actor, Now.AddMinutes(1)));
        Assert.False(evidence.Withdraw(routine, Guid.NewGuid(), Now.AddMinutes(2)));
        Assert.Equal(actor, evidence.RemovedById);
        Assert.Equal(Now.AddMinutes(1), evidence.RemovedAt);
        Assert.Equal(Now, evidence.RecordedAt);
        Assert.Throws<DomainValidationException>(() => evidence.Withdraw(Routine(), actor, Now));
    }

    [Fact]
    public void Released_routines_reject_new_evidence_and_withdrawal()
    {
        var routine = Routine();
        var document = Document(routine);
        var version = document.Versions.Single();
        var evidence = FiscalRoutineEvidence.Record(Guid.NewGuid(), routine, document, version, Guid.NewGuid(), Now);
        foreach (var step in Enum.GetValues<FiscalRoutineStep>()) routine.Complete(step, false);
        Assert.Throws<DomainValidationException>(() => FiscalRoutineEvidence.Record(Guid.NewGuid(), routine, document, version, Guid.NewGuid(), Now));
        Assert.Throws<DomainValidationException>(() => evidence.Withdraw(routine, Guid.NewGuid(), Now));
    }

    [Fact]
    public void Operation_and_actor_identifiers_are_required()
    {
        var routine = Routine();
        var document = Document(routine);
        var version = document.Versions.Single();
        Assert.Throws<DomainValidationException>(() => FiscalRoutineEvidence.Record(Guid.Empty, routine, document, version, Guid.NewGuid(), Now));
        Assert.Throws<DomainValidationException>(() => FiscalRoutineEvidence.Record(Guid.NewGuid(), routine, document, version, Guid.Empty, Now));
        var evidence = FiscalRoutineEvidence.Record(Guid.NewGuid(), routine, document, version, Guid.NewGuid(), Now);
        Assert.Throws<DomainValidationException>(() => evidence.Withdraw(routine, Guid.Empty, Now));
    }

    private static FiscalRoutine Routine() => new(Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 11, 1));
    private static ClientDocument Document(FiscalRoutine routine) => ClientDocument.Create(routine.OfficeId, routine.ClientId,
        ClientDocumentActorKind.OfficeMember, Guid.NewGuid(), "Documento fictício", ClientDocumentCategory.Fiscal, routine.Period, File("original"), Now);
    private static StoredClientDocumentData File(string key) => new(key, "ficticio.pdf", "application/pdf", 42, new string('a', 64));
}

