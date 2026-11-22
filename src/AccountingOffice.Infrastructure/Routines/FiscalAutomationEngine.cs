using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Routines;

public sealed class FiscalAutomationEngine(AccountingOfficeDbContext db, IApplicationClock clock, FiscalRoutineService routines)
{
    internal Task<Guid[]> CandidatesAsync(int size, CancellationToken ct)
    {
        var now = clock.UtcNow;
        return db.Set<FiscalAutomationPolicy>().AsNoTracking().Where(row =>
            (row.Status == FiscalAutomationStatus.Active && row.NextDueAt <= now && (row.NextAttemptAt == null || row.NextAttemptAt <= now))
            || (row.Status == FiscalAutomationStatus.Processing && row.LeaseUntil <= now))
            .OrderBy(row => row.NextDueAt).ThenBy(row => row.Id).Take(size).Select(row => row.Id).ToArrayAsync(ct);
    }
    internal async Task<Guid?> ClaimAsync(Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var policy = await LockPolicyAsync(id, ct);
        if (policy is null) return null;
        var now = clock.UtcNow;
        if (policy.Status == FiscalAutomationStatus.Processing && policy.LeaseUntil <= now && policy.AttemptId is { } oldId)
        {
            var old = await db.Set<FiscalAutomationAttempt>().AsNoTracking().SingleAsync(row => row.Id == oldId, ct);
            if (!await db.Set<FiscalAutomationRun>().AnyAsync(row => row.AttemptId == oldId, ct))
                db.Add(new FiscalAutomationRun(old, FiscalAutomationOutcome.LeaseExpired, FiscalAutomationFailure.LeaseExpired, null, now));
            policy.Complete(old, FiscalAutomationOutcome.LeaseExpired, FiscalAutomationFailure.LeaseExpired, now,
                policy.ExpectedControlVersion, policy.NextDueAt);
            await db.SaveChangesAsync(ct);
        }
        if (policy.Status != FiscalAutomationStatus.Active || policy.NextDueAt > now || policy.NextAttemptAt > now)
        { await tx.CommitAsync(ct); return null; }
        var rule = await db.Set<FiscalRecurrence>().AsNoTracking().SingleAsync(row => row.Id == policy.RecurrenceId, ct);
        var attempt = policy.Claim(rule.NextPeriod, now);
        db.Add(attempt);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return attempt.Id;
    }
    internal async Task ExecuteAsync(Guid attemptId, CancellationToken ct)
    {
        var attempt = await db.Set<FiscalAutomationAttempt>().AsNoTracking().SingleAsync(row => row.Id == attemptId, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var policy = await LockPolicyAsync(attempt.PolicyId, ct) ?? throw new DomainNotFoundException("Política não encontrada.");
        if (await db.Set<FiscalAutomationRun>().AnyAsync(row => row.AttemptId == attemptId, ct)) return;
        var rule = await db.Set<FiscalRecurrence>().SingleAsync(row => row.Id == attempt.RecurrenceId, ct);
        await db.Entry(rule).ReloadAsync(ct);
        var authorization = await db.Set<FiscalAutomationAuthorization>().AsNoTracking().SingleAsync(row => row.Id == attempt.AuthorizationId, ct);
        var failure = !policy.Owns(attempt) || policy.LeaseUntil <= clock.UtcNow
            ? FiscalAutomationFailure.ConfigurationChanged : await ValidateAsync(rule, policy, authorization, ct);
        FiscalRoutine? routine = null;
        var created = false;
        if (failure == FiscalAutomationFailure.None)
        {
            var client = await db.Clients.AsNoTracking().SingleAsync(row => row.Id == rule.ClientId, ct);
            try
            {
                (routine, created, failure) = await routines.CreateAutomaticallyAsync(client, attempt.Period, authorization,
                    token => ValidateAsync(rule, policy, authorization, token), ct);
            }
            catch (DomainException error) when (error is DomainConflictException or DomainValidationException or DomainNotFoundException)
            { failure = FiscalAutomationFailure.SourceChanged; }
        }
        var outcome = failure != FiscalAutomationFailure.None ? FiscalAutomationOutcome.Blocked
            : created ? FiscalAutomationOutcome.Created : FiscalAutomationOutcome.Existing;
        var run = new FiscalAutomationRun(attempt, outcome, failure, routine, clock.UtcNow);
        db.Add(run);
        if (policy.Owns(attempt))
        {
            if (failure == FiscalAutomationFailure.None) rule.AdvanceAutomatically(run);
            policy.Complete(attempt, outcome, failure, run.RecordedAt, rule.Version,
                failure == FiscalAutomationFailure.None ? FiscalAutomationSchedule.DueAt(rule.NextPeriod, authorization) : policy.NextDueAt);
        }
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    internal async Task RecordFailureAsync(Guid attemptId, CancellationToken ct)
    {
        var attempt = await db.Set<FiscalAutomationAttempt>().AsNoTracking().SingleAsync(row => row.Id == attemptId, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var policy = await LockPolicyAsync(attempt.PolicyId, ct);
        // A lost response after commit must never overwrite success or rewind the shared cursor.
        if (await db.Set<FiscalAutomationRun>().AnyAsync(row => row.AttemptId == attemptId, ct)) return;
        db.Add(new FiscalAutomationRun(attempt, FiscalAutomationOutcome.TechnicalFailure, FiscalAutomationFailure.TechnicalFailure, null, clock.UtcNow));
        if (policy?.Owns(attempt) == true)
            policy.Complete(attempt, FiscalAutomationOutcome.TechnicalFailure, FiscalAutomationFailure.TechnicalFailure,
                clock.UtcNow, policy.ExpectedControlVersion, policy.NextDueAt);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    private async Task<FiscalAutomationPolicy?> LockPolicyAsync(Guid id, CancellationToken ct)
    {
        var clientId = await db.Set<FiscalAutomationPolicy>().AsNoTracking().Where(row => row.Id == id).Select(row => (Guid?)row.ClientId).SingleOrDefaultAsync(ct);
        if (clientId is null) return null;
        await FiscalRecurrenceLock.AcquireAsync(db, clientId.Value, ct);
        var policy = await db.Set<FiscalAutomationPolicy>().SingleAsync(row => row.Id == id, ct);
        await db.Entry(policy).ReloadAsync(ct);
        return policy;
    }
    private async Task<FiscalAutomationFailure> ValidateAsync(FiscalRecurrence rule, FiscalAutomationPolicy policy,
        FiscalAutomationAuthorization authorization, CancellationToken ct)
    {
        if (policy.LeaseUntil <= clock.UtcNow || authorization.Policy != FiscalAutomationAuthorization.PolicyName || rule.Status != FiscalRecurrenceStatus.Active
            || rule.Version != policy.ExpectedControlVersion || rule.ResponsibleId != authorization.ResponsibleId)
            return FiscalAutomationFailure.ConfigurationChanged;
        if (rule.NextPeriod.Year >= 9999) return FiscalAutomationFailure.PeriodLimit;
        var office = await db.Offices.AsNoTracking().SingleAsync(row => row.Id == rule.OfficeId, ct);
        if (!office.IsActive) return FiscalAutomationFailure.OfficeUnavailable;
        if (office.Timezone != authorization.Timezone) return FiscalAutomationFailure.TimezoneChanged;
        var today = clock.Today(authorization.Timezone);
        if ((today.Year - rule.NextPeriod.Year) * 12 + today.Month - rule.NextPeriod.Month > authorization.MaximumOverdueMonths)
            return FiscalAutomationFailure.BacklogExceeded;
        var latest = await db.Set<FiscalAutomationApproval>().AsNoTracking().Where(row => row.RecurrenceId == rule.Id)
            .OrderByDescending(row => row.Sequence).FirstAsync(ct);
        if (latest.Id != authorization.PreparationId || latest.Decision != FiscalAutomationDecision.Approved)
            return FiscalAutomationFailure.PreparationChanged;
        if (!await db.TeamMembers.AsNoTracking().AnyAsync(row => row.Id == authorization.AuthorizedById && row.OfficeId == rule.OfficeId
                && row.IsActive && row.Role == TeamRole.Admin, ct)
            || !await db.TeamMembers.AsNoTracking().AnyAsync(row => row.Id == latest.ActorId && row.OfficeId == rule.OfficeId
                && row.IsActive && row.Role == TeamRole.Admin, ct)) return FiscalAutomationFailure.ActorUnavailable;
        if (!await db.Clients.AsNoTracking().AnyAsync(row => row.Id == rule.ClientId && row.OfficeId == rule.OfficeId
            && (row.Status == ClientStatus.Active || row.Status == ClientStatus.Onboarding), ct)) return FiscalAutomationFailure.ClientUnavailable;
        if (!await db.TeamMembers.AsNoTracking().AnyAsync(row => row.Id == authorization.ResponsibleId && row.OfficeId == rule.OfficeId
                && row.IsActive && row.Role != TeamRole.Viewer && (row.Role == TeamRole.Admin || db.ClientAssignments.Any(link =>
                    link.ClientId == rule.ClientId && link.UserId == row.Id && link.RevokedAt == null)), ct))
            return FiscalAutomationFailure.ResponsibleUnavailable;
        return FiscalAutomationFailure.None;
    }
}
