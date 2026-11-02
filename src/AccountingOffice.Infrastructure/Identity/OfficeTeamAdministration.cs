using System.Net.Mail;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Identity;

public sealed class OfficeTeamAdministration(
    AccountingOfficeDbContext db,
    UserManager<ApplicationUser> users,
    IApplicationClock clock) : IOfficeTeamAdministration
{
    private async Task<TeamMember> RequireAdminAsync(Guid actorId, CancellationToken ct)
    {
        var actor = await db.TeamMembers.SingleOrDefaultAsync(item => item.Id == actorId, ct);
        if (actor is null || !actor.IsActive || actor.Role != TeamRole.Admin)
            throw new DomainAuthorizationException("Somente administradores ativos podem gerenciar a equipe.");
        return actor;
    }

    public async Task<OfficeTeamSummary> ListAsync(Guid actorId, CancellationToken cancellationToken)
    {
        var actor = await RequireAdminAsync(actorId, cancellationToken);
        var members = await db.TeamMembers.AsNoTracking()
            .Where(item => item.OfficeId == actor.OfficeId).OrderBy(item => item.FullName)
            .ToListAsync(cancellationToken);
        var activated = await db.Users.AsNoTracking()
            .Where(item => item.OfficeId == actor.OfficeId && item.TeamMemberId != null
                && item.PasswordHash != null && item.UserKind == ApplicationUserKind.OfficeMember)
            .Select(item => item.TeamMemberId!.Value).ToListAsync(cancellationToken);
        var clients = await db.Clients.AsNoTracking().Include(item => item.Assignments)
            .Where(item => item.OfficeId == actor.OfficeId).OrderBy(item => item.LegalName)
            .ToListAsync(cancellationToken);
        return new OfficeTeamSummary(
            members.Select(item => new TeamMemberSummary(item.Id, item.FullName, item.Email,
                item.Role, item.IsActive, !activated.Contains(item.Id))).ToArray(),
            clients.Select(item => new TeamClientSummary(item.Id, item.LegalName,
                item.Assignments.Where(a => a.RevokedAt is null).Select(a => a.UserId).ToArray())).ToArray());
    }

    public async Task<TeamActivation> CreateAsync(Guid actorId, string name, string email,
        TeamRole role, CancellationToken cancellationToken)
    {
        var actor = await RequireAdminAsync(actorId, cancellationToken);
        name = name?.Trim() ?? "";
        email = email?.Trim().ToLowerInvariant() ?? "";
        if (name.Length is < 1 or > 180 || email.Length > 254
            || !MailAddress.TryCreate(email, out var address) || address.Address != email
            || !Enum.IsDefined(role))
            throw new DomainValidationException("Informe nome, e-mail e perfil válidos.");
        if (await users.FindByEmailAsync(email) is not null)
            throw new DomainConflictException("Não é possível cadastrar este e-mail.");

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var now = clock.UtcNow;
        var member = new TeamMember(actor.OfficeId, email, name, role, now);
        db.TeamMembers.Add(member);
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(), OfficeId = actor.OfficeId, TeamMemberId = member.Id,
            UserName = email, Email = email, EmailConfirmed = true, FullName = name,
            Role = role, UserKind = ApplicationUserKind.OfficeMember, PortalAccessEnabled = false,
        };
        // Sem senha inicial: o administrador não conhece a credencial do colaborador.
        var result = await users.CreateAsync(user);
        if (!result.Succeeded)
            throw new DomainValidationException("Não foi possível cadastrar o colaborador. Confira o e-mail.");
        db.AuditEvents.Add(new AuditEvent(actor.OfficeId, actor.Id, null,
            "team.member_created", "identity.team_member", member.Id, new { role }, now));
        await db.SaveChangesAsync(cancellationToken);
        var token = await users.GeneratePasswordResetTokenAsync(user);
        await transaction.CommitAsync(cancellationToken);
        return new TeamActivation(member.Id, email, token);
    }

    public async Task<TeamActivation> ReissueAsync(Guid actorId, Guid memberId,
        CancellationToken cancellationToken)
    {
        var actor = await RequireAdminAsync(actorId, cancellationToken);
        var member = await db.TeamMembers.SingleOrDefaultAsync(item => item.Id == memberId
            && item.OfficeId == actor.OfficeId && item.IsActive, cancellationToken)
            ?? throw new DomainNotFoundException("Colaborador ativo não encontrado.");
        var user = await users.Users.SingleOrDefaultAsync(item => item.TeamMemberId == member.Id
            && item.OfficeId == actor.OfficeId && item.UserKind == ApplicationUserKind.OfficeMember,
            cancellationToken) ?? throw new DomainNotFoundException("Identidade não encontrada.");
        if (await users.HasPasswordAsync(user))
            throw new DomainConflictException("Conta já ativada. O colaborador deve usar Esqueci minha senha.");
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var result = await users.UpdateSecurityStampAsync(user);
        if (!result.Succeeded)
            throw new DomainValidationException("Não foi possível renovar o link.");
        db.AuditEvents.Add(new AuditEvent(actor.OfficeId, actor.Id, null,
            "team.activation_reissued", "identity.team_member", member.Id, null, clock.UtcNow));
        await db.SaveChangesAsync(cancellationToken);
        var token = await users.GeneratePasswordResetTokenAsync(user);
        await transaction.CommitAsync(cancellationToken);
        return new TeamActivation(member.Id, member.Email, token);
    }

    public async Task AssignAsync(Guid actorId, Guid memberId, Guid clientId,
        CancellationToken cancellationToken)
    {
        var actor = await RequireAdminAsync(actorId, cancellationToken);
        var member = await db.TeamMembers.SingleOrDefaultAsync(item => item.Id == memberId
            && item.OfficeId == actor.OfficeId && item.IsActive, cancellationToken)
            ?? throw new DomainNotFoundException("Colaborador ativo não encontrado.");
        var client = await db.Clients.Include(item => item.Assignments)
            .SingleOrDefaultAsync(item => item.Id == clientId && item.OfficeId == actor.OfficeId,
                cancellationToken) ?? throw new DomainNotFoundException("Cliente não encontrado.");
        var now = clock.UtcNow;
        var assignment = client.AssignMember(actor, member, now);
        if (assignment is null) return;
        db.ClientAssignments.Add(assignment);
        db.AuditEvents.Add(new AuditEvent(actor.OfficeId, actor.Id, client.Id,
            "client.member_assigned", "clients.assignment", assignment.Id,
            new { member_id = member.Id }, now));
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAccessAsync(Guid actorId, Guid memberId, TeamRole role, bool isActive,
        CancellationToken cancellationToken)
    {
        var actor = await RequireAdminAsync(actorId, cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Serializa mudanças administrativas para impedir a remoção concorrente dos últimos admins.
        await db.Offices.FromSqlInterpolated(
            $"SELECT * FROM offices WHERE \"Id\" = {actor.OfficeId} FOR UPDATE")
            .ToListAsync(cancellationToken);
        await db.Entry(actor).ReloadAsync(cancellationToken);
        actor = await RequireAdminAsync(actorId, cancellationToken);
        var member = await db.TeamMembers.SingleOrDefaultAsync(m =>
            m.Id == memberId && m.OfficeId == actor.OfficeId, cancellationToken)
            ?? throw new DomainNotFoundException("Colaborador não encontrado.");
        await db.Entry(member).ReloadAsync(cancellationToken);
        if (!Enum.IsDefined(role)) throw new DomainValidationException("Perfil inválido.");
        if (member.Role == role && member.IsActive == isActive) return;
        var user = await users.Users.SingleOrDefaultAsync(u => u.TeamMemberId == member.Id
            && u.OfficeId == actor.OfficeId && u.UserKind == ApplicationUserKind.OfficeMember,
            cancellationToken) ?? throw new DomainNotFoundException("Identidade não encontrada.");
        if (member.IsActive && member.Role == TeamRole.Admin && (!isActive || role != TeamRole.Admin))
        {
            var anotherAdmin = await (from m in db.TeamMembers
                join u in db.Users on m.Id equals u.TeamMemberId
                where m.OfficeId == actor.OfficeId && u.OfficeId == actor.OfficeId
                    && m.Id != member.Id && m.IsActive && m.Role == TeamRole.Admin
                    && u.UserKind == ApplicationUserKind.OfficeMember && u.PasswordHash != null
                select m.Id).AnyAsync(cancellationToken);
            if (!anotherAdmin)
                throw new DomainConflictException("Mantenha pelo menos um administrador ativo com conta ativada.");
        }
        var previousRole = member.Role;
        var previouslyActive = member.IsActive;
        var now = clock.UtcNow;
        member.ChangeAccess(actor, role, isActive, now);
        user.Role = role;
        var result = await users.UpdateSecurityStampAsync(user);
        if (!result.Succeeded) throw new DomainConflictException("O acesso mudou. Recarregue a página.");
        db.AuditEvents.Add(new AuditEvent(actor.OfficeId, actor.Id, null,
            "team.access_changed", "identity.team_member", member.Id,
            new { previous_role = previousRole, role, previously_active = previouslyActive, is_active = isActive }, now));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task RevokeAsync(Guid actorId, Guid memberId, Guid clientId,
        CancellationToken cancellationToken)
    {
        var actor = await RequireAdminAsync(actorId, cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Offices.FromSqlInterpolated(
            $"SELECT * FROM offices WHERE \"Id\" = {actor.OfficeId} FOR UPDATE")
            .ToListAsync(cancellationToken);
        await db.Entry(actor).ReloadAsync(cancellationToken);
        actor = await RequireAdminAsync(actorId, cancellationToken);
        var member = await db.TeamMembers.SingleOrDefaultAsync(m =>
            m.Id == memberId && m.OfficeId == actor.OfficeId, cancellationToken)
            ?? throw new DomainNotFoundException("Colaborador não encontrado.");
        await db.Entry(member).ReloadAsync(cancellationToken);
        var client = await db.Clients.Include(c => c.Assignments).SingleOrDefaultAsync(c =>
            c.Id == clientId && c.OfficeId == actor.OfficeId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        var now = clock.UtcNow;
        var assignment = client.RevokeMember(actor, member, now);
        if (assignment is null) return;
        var user = await users.Users.SingleOrDefaultAsync(u => u.TeamMemberId == member.Id
            && u.OfficeId == actor.OfficeId && u.UserKind == ApplicationUserKind.OfficeMember,
            cancellationToken) ?? throw new DomainNotFoundException("Identidade não encontrada.");
        var result = await users.UpdateSecurityStampAsync(user);
        if (!result.Succeeded) throw new DomainConflictException("O acesso mudou. Recarregue a página.");
        db.AuditEvents.Add(new AuditEvent(actor.OfficeId, actor.Id, client.Id,
            "client.member_revoked", "clients.assignment", assignment.Id, new { member_id = member.Id }, now));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
