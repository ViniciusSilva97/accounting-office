using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Appointments;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Infrastructure.Recordings;

public sealed class AppointmentRecordingCaptureService(AccountingOfficeDbContext db, IApplicationClock clock,
    IAppointmentRoomAccess rooms, IAppointmentRecordingConsentService consents, IRecordingPresence presence,
    RecordingChunkStorage storage, IOptions<RecordingCaptureOptions> options) : IAppointmentRecordingCaptureService
{
    private sealed record Guard(string ConnectionId, Guid UserId, Guid ActorId, bool Portal, string Stamp, string Role, DateTimeOffset AuthExpires);
    private static string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    private RecordingCaptureView View(AppointmentRecordingCapture row, bool mine = true) => new(row.Id, row.AppointmentId,
        row.State.ToString(), row.LeaseUntil, row.EndsAt, row.UploadUntil, row.Chunks, row.Bytes, mine, clock.UtcNow);
    private void Enabled()
    {
        if (!options.Value.Enabled) throw new DomainValidationException("A gravação ainda não foi habilitada neste ambiente.");
    }
    private async Task LockAsync(Guid office, Guid appointment, CancellationToken ct)
    {
        // Stable order: office quota first, then the shared appointment lock. Other appointment mutations never take the office lock.
        var key = $"recording-quota:{office:N}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
        await AppointmentLocks.ForRequestAsync(db, appointment, ct);
    }
    public async Task<RecordingCaptureView> StartAsync(Guid userId, Guid appointmentId, Guid operationId, Guid consentId, string connectionId, CancellationToken ct)
    {
        Enabled();
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new DomainAuthorizationException("Sessão encerrada.");
        if (user.TeamMemberId is null || user.UserKind != ApplicationUserKind.OfficeMember) throw new DomainAuthorizationException("Somente o responsável pode gravar.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(user.OfficeId, appointmentId, ct);
        var room = await rooms.RequireOfficeAsync(user.TeamMemberId.Value, appointmentId, ct);
        if (!room.CanManageParticipants) throw new DomainAuthorizationException("Somente o responsável pode gravar.");
        var approval = await consents.ReadConsentOfficeAsync(user.TeamMemberId.Value, appointmentId, ct);
        if (approval.RequestId != consentId || approval.State != RecordingConsentState.Confirmed || !approval.IsCurrent)
            throw new DomainConflictException("Solicite e aguarde as confirmações atuais de todos os participantes.");
        var consent = await db.Set<AppointmentRecordingConsent>().AsNoTracking().Include(c => c.Participants).SingleAsync(c => c.Id == consentId, ct);
        var snapshot = await presence.ReadAsync(appointmentId, true, ct);
        if (snapshot.Actors.Count != consent.Participants.Count || snapshot.Actors.Count is < 2 or > 4
            || !snapshot.Actors.Any(a => a.UserId == userId && a.ConnectionId == connectionId && !a.IsPortal))
            throw new DomainConflictException("Todos os participantes confirmados devem estar conectados à chamada, inclusive o responsável.");
        List<Guard> guards = [];
        foreach (var actor in snapshot.Actors)
        {
            if (!consent.Participants.Any(c => c.ActorId == actor.ActorId && (c.Kind == AppointmentActorKind.ClientContact) == actor.IsPortal))
                throw new DomainAuthorizationException("A composição da chamada mudou. Solicite novas confirmações.");
            var identity = await db.Users.AsNoTracking().SingleAsync(u => u.Id == actor.UserId, ct);
            guards.Add(new(actor.ConnectionId, actor.UserId, actor.ActorId, actor.IsPortal, Digest(identity.SecurityStamp ?? ""), identity.Role?.ToString() ?? "", actor.AuthenticationExpiresAt));
        }
        if (guards.Select(g => g.UserId).Distinct().Count() != guards.Count) throw new DomainConflictException("Participantes duplicados.");
        var proposed = new AppointmentRecordingCapture(operationId, consent, userId, connectionId, snapshot.Version, JsonSerializer.Serialize(guards), clock.UtcNow);
        var previous = await db.Set<AppointmentRecordingCapture>().SingleOrDefaultAsync(c => c.Id == operationId, ct);
        if (previous is not null)
        {
            if (previous.RecorderUserId != userId || previous.AppointmentId != appointmentId || previous.ConsentId != consentId || previous.ConnectionId != connectionId)
                throw new DomainConflictException("Atualize a página antes de iniciar outra gravação.");
            await ValidateAsync(previous, ct); await transaction.CommitAsync(ct); return View(previous);
        }
        if (await db.Set<AppointmentRecordingCapture>().AnyAsync(c => c.AppointmentId == appointmentId
            && (c.State == RecordingCaptureState.Capturing || c.State == RecordingCaptureState.Closing), ct))
            throw new DomainConflictException("Já existe uma gravação ativa neste atendimento.");
        var rows = await db.Set<AppointmentRecordingCapture>().AsNoTracking().Where(c => c.OfficeId == user.OfficeId).ToArrayAsync(ct);
        var reserved = rows.Sum(c => c.State is RecordingCaptureState.Capturing or RecordingCaptureState.Closing
            ? Math.Max(options.Value.MaximumRecordingBytes, c.Bytes + RecordingCaptureOptions.MaximumChunkBytes) : c.Bytes + (c.State == RecordingCaptureState.Interrupted ? RecordingCaptureOptions.MaximumChunkBytes : 0));
        if (reserved + options.Value.MaximumRecordingBytes > options.Value.OfficeQuotaBytes || rows.Count(c => c.AppointmentId == appointmentId) >= 10)
            throw new DomainConflictException("O limite privado de gravações foi atingido. Continue pelo chat/vídeo sem gravar.");
        await ValidateAsync(proposed, ct);
        db.Add(proposed); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); return View(proposed);
    }

    public async Task<RecordingCaptureView?> StatusOfficeAsync(Guid memberId, Guid id, CancellationToken ct)
    {
        await rooms.RequireOfficeAsync(memberId, id, ct); return await StatusAsync(id, memberId, ct);
    }
    public async Task<RecordingCaptureView?> StatusPortalAsync(Guid clientId, Guid contactId, Guid id, CancellationToken ct)
    {
        await rooms.RequirePortalAsync(clientId, contactId, id, ct); return await StatusAsync(id, null, ct);
    }
    private async Task<RecordingCaptureView?> StatusAsync(Guid id, Guid? memberId, CancellationToken ct)
    {
        var row = await db.Set<AppointmentRecordingCapture>().AsNoTracking().Where(c => c.AppointmentId == id)
            .OrderByDescending(c => c.State == RecordingCaptureState.Capturing || c.State == RecordingCaptureState.Closing)
            .ThenByDescending(c => c.StartedAt).ThenByDescending(c => c.Id).FirstOrDefaultAsync(ct);
        return row is null ? null : View(row, row.RecorderMemberId == memberId);
    }
    public Task<RecordingCaptureView> HeartbeatAsync(Guid userId, Guid id, CancellationToken ct) =>
        OwnedAsync(userId, id, row => { row.Renew(clock.UtcNow); return Task.FromResult(View(row)); }, ct);
    public Task<RecordingCaptureView> SealAsync(Guid userId, Guid id, CancellationToken ct) =>
        OwnedAsync(userId, id, row => { row.Seal(clock.UtcNow); return Task.FromResult(View(row)); }, ct);

    public Task AppendAsync(Guid userId, Guid id, int sequence, string hash, Stream body, CancellationToken ct) =>
        OwnedAsync(userId, id, async row =>
        {
            row.RequireOpen(clock.UtcNow);
            if (!RecordingChunkStorage.IsHash(hash) || sequence < 0 || sequence > row.Chunks || sequence >= 2048)
                throw new DomainValidationException("Sequência ou hash de bloco inválido.");
            var existing = await db.Set<AppointmentRecordingChunk>().AsNoTracking().SingleOrDefaultAsync(c => c.CaptureId == id && c.Sequence == sequence, ct);
            if (existing is not null && existing.Hash != hash) throw new DomainConflictException("O bloco já foi recebido com outro hash.");
            var bytes = await storage.PutAsync(id, sequence, hash, body, ct);
            if (existing is not null)
            {
                if (bytes != existing.Bytes) throw new DomainConflictException("Tamanho divergente no reenvio.");
                await ValidateAsync(row, ct); return true;
            }
            AppointmentRecordingChunk? receipt = null;
            try
            {
                await ValidateAsync(row, ct); // Recheck revocation/time after reading the request body.
                row.Appended(sequence, bytes, options.Value.MaximumRecordingBytes, clock.UtcNow);
                receipt = new(id, sequence, bytes, hash); db.Add(receipt);
                await db.SaveChangesAsync(ct);
            }
            catch
            {
                storage.Delete(id, sequence, hash);
                if (receipt is not null) db.Entry(receipt).State = EntityState.Detached;
                throw;
            }
            return true;
        }, ct);

    public Task CompleteAsync(Guid userId, Guid id, int chunks, long bytes, string manifestHash, CancellationToken ct) =>
        OwnedAsync(userId, id, async row =>
        {
            if (!RecordingChunkStorage.IsHash(manifestHash)) throw new DomainValidationException("Manifesto inválido.");
            var receipts = await db.Set<AppointmentRecordingChunk>().AsNoTracking().Where(c => c.CaptureId == id).OrderBy(c => c.Sequence).ToArrayAsync(ct);
            var manifest = string.Concat(receipts.Select(c => $"{c.Sequence}:{c.Bytes}:{c.Hash}\n"));
            if (receipts.Length != chunks || receipts.Sum(c => c.Bytes) != bytes || Digest(manifest) != manifestHash
                || receipts.Where((r, i) => r.Sequence != i).Any()) throw new DomainConflictException("Manifesto incompleto ou divergente.");
            foreach (var receipt in receipts) await storage.VerifyAsync(id, receipt.Sequence, receipt.Hash, receipt.Bytes, ct);
            await ValidateAsync(row, ct);
            row.Complete(chunks, bytes, manifestHash, clock.UtcNow); return true;
        }, ct);

    public Task InterruptAsync(Guid userId, Guid id, CancellationToken ct) =>
        OwnedAsync(userId, id, row => { row.Interrupt(clock.UtcNow); return Task.FromResult(true); }, ct, validate: false);

    private async Task<T> OwnedAsync<T>(Guid userId, Guid id, Func<AppointmentRecordingCapture, Task<T>> action, CancellationToken ct, bool validate = true)
    {
        var known = await db.Set<AppointmentRecordingCapture>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new DomainNotFoundException("Gravação não encontrada.");
        if (known.RecorderUserId != userId) throw new DomainAuthorizationException("Esta gravação pertence a outro responsável.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(known.OfficeId, known.AppointmentId, ct);
        var row = await db.Set<AppointmentRecordingCapture>().SingleAsync(c => c.Id == id, ct); await db.Entry(row).ReloadAsync(ct);
        if (validate)
        {
            try { await ValidateAsync(row, ct); }
            catch (DomainException)
            {
                row.Interrupt(clock.UtcNow); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); throw;
            }
        }
        var result = await action(row); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); return result;
    }

    private async Task ValidateAsync(AppointmentRecordingCapture row, CancellationToken ct)
    {
        Enabled();
        if (row.State != RecordingCaptureState.AwaitingValidation) row.RequireOpen(clock.UtcNow);
        var appointment = await db.Set<Appointment>().AsNoTracking().SingleAsync(a => a.Id == row.AppointmentId, ct);
        var client = await db.Clients.AsNoTracking().Include(c => c.Contacts).Include(c => c.Assignments).SingleAsync(c => c.Id == row.ClientId, ct);
        if (client.OfficeId != row.OfficeId || client.Status is not (ClientStatus.Active or ClientStatus.Onboarding)
            || appointment.AssigneeId != row.RecorderMemberId || appointment.Status != AppointmentStatus.Confirmed)
            throw new DomainAuthorizationException("O atendimento não permite continuar a gravação.");
        var consent = await db.Set<AppointmentRecordingConsent>().AsNoTracking().SingleAsync(c => c.Id == row.ConsentId, ct);
        var closed = appointment.FinishedAt.HasValue || clock.UtcNow >= appointment.EndsAt;
        var sealedClosing = row.SealedAt.HasValue && row.State is RecordingCaptureState.Closing or RecordingCaptureState.AwaitingValidation;
        var consentValid = consent.State == RecordingConsentState.Confirmed || (sealedClosing
            && consent.State == RecordingConsentState.Cancelled && consent.Cancellation == RecordingConsentCancellation.AppointmentFinished
            && consent.CancelledAt >= row.SealedAt);
        if (!consentValid || consent.PolicyVersion != AppointmentRecordingConsent.CurrentPolicyVersion || (closed && !sealedClosing))
            throw new DomainAuthorizationException("As confirmações foram retiradas ou o atendimento terminou antes de parar a captura.");
        var guards = JsonSerializer.Deserialize<Guard[]>(row.Guards) ?? throw new DomainAuthorizationException("Sessão inválida.");
        foreach (var guard in guards)
        {
            var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == guard.UserId, ct);
            if (user is null || user.OfficeId != row.OfficeId || Digest(user.SecurityStamp ?? "") != guard.Stamp
                || (user.Role?.ToString() ?? "") != guard.Role || guard.AuthExpires <= DateTimeOffset.UtcNow)
                throw new DomainAuthorizationException("Uma sessão participante foi revogada ou expirou.");
            if (guard.Portal)
            {
                if (user.UserKind != ApplicationUserKind.ClientContact || !user.PortalAccessEnabled || user.ClientId != row.ClientId
                    || user.ClientContactId != guard.ActorId || !client.Contacts.Any(c => c.Id == guard.ActorId && c.IsActive))
                    throw new DomainAuthorizationException("Um contato não está mais disponível.");
            }
            else
            {
                var member = await db.TeamMembers.AsNoTracking().SingleOrDefaultAsync(m => m.Id == guard.ActorId, ct);
                if (member is null || user.UserKind != ApplicationUserKind.OfficeMember || user.TeamMemberId != guard.ActorId
                    || user.Role != member.Role || !client.CanChange(member)) throw new DomainAuthorizationException("Um integrante perdeu o acesso.");
            }
        }
        var snapshot = await presence.ReadAsync(row.AppointmentId, !closed, ct);
        if ((!closed && snapshot.Version != row.PresenceVersion)
            || (closed && snapshot.Actors.Any(a => !guards.Any(g => g.ConnectionId == a.ConnectionId))))
            throw new DomainAuthorizationException("A composição da chamada mudou. Pare e solicite novas confirmações.");
        if (!closed)
        {
            var approval = await consents.ReadConsentOfficeAsync(row.RecorderMemberId, row.AppointmentId, ct);
            if (approval.RequestId != row.ConsentId || !approval.IsCurrent) throw new DomainAuthorizationException("Confirmações desatualizadas.");
        }
    }
    public async Task RevalidateAsync(CancellationToken ct)
    {
        var rows = await db.Set<AppointmentRecordingCapture>().AsNoTracking().Where(c => c.State == RecordingCaptureState.Capturing || c.State == RecordingCaptureState.Closing)
            .OrderBy(c => c.StartedAt).Take(64).Select(c => new { c.Id, c.RecorderUserId }).ToArrayAsync(ct);
        foreach (var row in rows)
        {
            try { await OwnedAsync(row.RecorderUserId, row.Id, _ => Task.FromResult(true), ct); }
            catch (DomainException) { /* The failed guard persisted Interrupted. No receipt becomes published. */ }
        }
    }
}
