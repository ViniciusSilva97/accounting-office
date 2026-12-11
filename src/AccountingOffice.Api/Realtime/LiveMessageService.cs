using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using AccountingOffice.Api.Security;
using AccountingOffice.Application.Support;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Api.Realtime;

public sealed record LiveMessageInput(Guid RequestId, Guid? ClientId, Guid ConversationId, string Message, Guid? AppointmentId = null);

public sealed class LiveMessageService(AccountingOfficeDbContext db, LiveStateReader reader,
    AddPortalSupportMessageHandler portal, AddOfficeSupportMessageHandler office, IAppointmentRoomAccess rooms,
    PortalConversationAccess conversationAccess)
{
    public async Task SendAsync(ClaimsPrincipal principal, LiveMessageInput input, CancellationToken ct)
    {
        if (input.RequestId == Guid.Empty || string.IsNullOrWhiteSpace(input.Message) || input.Message.Length > 4000)
            throw new DomainValidationException("Informe uma mensagem de até 4.000 caracteres.");
        var external = principal.HasClaim(AccountingClaimTypes.UserKind, ApplicationUserKind.ClientContact.ToString());
        var clientId = external ? CurrentUser.ClientId(principal) : input.ClientId
            ?? throw new DomainValidationException("Cliente não informado.");
        await reader.ReadAsync(principal, clientId, ct);
        if (external)
        {
            await conversationAccess.RequireAsync(principal, ct);
        }

        var userId = Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input.Message)));
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (input.AppointmentId is { } appointmentId)
        {
            // Appointment first, receipt second. Finish takes the same appointment lock.
            await rooms.LockForMessageAsync(appointmentId, ct);
            var room = external
                ? await rooms.RequirePortalAsync(clientId, CurrentUser.ClientContactId(principal), appointmentId, ct)
                : await rooms.RequireOfficeAsync(CurrentUser.TeamMemberId(principal), appointmentId, ct);
            if (room.ClientId != clientId || room.ConversationId != input.ConversationId)
                throw new DomainAuthorizationException("A mensagem não pertence à conversa desta sala.");
        }
        // Serialize retries of this operation, including concurrent requests on different replicas.
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({input.RequestId.ToString()}, 0))", ct);
        var receipt = await db.Set<LiveMessageReceipt>().SingleOrDefaultAsync(r => r.Id == input.RequestId, ct);
        if (receipt is not null)
        {
            if (receipt.UserId != userId || receipt.ClientId != clientId || receipt.ConversationId != input.ConversationId || receipt.MessageHash != hash)
                throw new DomainValidationException("Identificador de envio já utilizado.");
            return;
        }
        if (external)
            await portal.HandleAsync(new(clientId, CurrentUser.ClientContactId(principal), input.ConversationId, input.Message), ct);
        else
            await office.HandleAsync(new(CurrentUser.TeamMemberId(principal), clientId, input.ConversationId, input.Message), ct);
        db.Set<LiveMessageReceipt>().Add(new() { Id = input.RequestId, UserId = userId, ClientId = clientId,
            ConversationId = input.ConversationId, MessageHash = hash });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}

