using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Notifications;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Notifications;
using AccountingOffice.Domain.ServiceRequests;

namespace AccountingOffice.Application.ServiceRequests;

public sealed class AddOfficeRequestCommentHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    IServiceRequestRepository requests,
    InternalNotificationPublisher notificationPublisher,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task<ServiceRequestSnapshot> HandleAsync(
        AddOfficeRequestCommentCommand command,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(command.ActorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(command.ClientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        client.EnsureCanChange(actor);

        var request = await requests.GetAsync(command.RequestId, cancellationToken)
            ?? throw new DomainNotFoundException("Solicitação não encontrada.");
        if (request.ClientId != client.Id || request.OfficeId != client.OfficeId)
        {
            throw new DomainAuthorizationException(
                "A solicitação não pertence ao cliente informado.");
        }

        var mentionedMember = command.MentionedTeamMemberId.HasValue
            ? await members.GetAsync(command.MentionedTeamMemberId.Value, cancellationToken)
                ?? throw new DomainNotFoundException("Colega mencionado não encontrado.")
            : null;
        if (mentionedMember is not null)
        {
            if (mentionedMember.Id == actor.Id)
            {
                throw new DomainValidationException(
                    "Selecione outro membro da equipe para a menção.");
            }

            client.EnsureCanView(mentionedMember);
        }

        var now = clock.UtcNow;
        request.AddComment(
            ServiceRequestActorKind.OfficeMember,
            actor.Id,
            command.Message,
            now,
            mentionedMember?.Id);
        var activity = request.Activities.Last();
        requests.AddActivity(activity);
        if (mentionedMember is not null)
        {
            await notificationPublisher.PublishToMemberAsync(
                client.OfficeId,
                mentionedMember.Id,
                client.Id,
                InternalNotificationType.ServiceRequestMentioned,
                request.Id,
                now,
                cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceRequestSnapshotFactory.Create(request);
    }
}

