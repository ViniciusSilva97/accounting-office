using AccountingOffice.Api.Security;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Api.Configuration;

public static class OfficeIdentityConfiguration
{
    public static IServiceCollection AddOfficeIdentityPolicies(this IServiceCollection services)
    {
        services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = IdentityConstants.ApplicationScheme;
                options.DefaultChallengeScheme = IdentityConstants.ApplicationScheme;
                options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
            })
            .AddIdentityCookies();
        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = "accounting-office.session";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = true;
            options.LoginPath = "/account/login";
            options.AccessDeniedPath = "/account/access-denied";
            options.Events.OnSigningOut = async context =>
            {
                var id = context.HttpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                if (Guid.TryParse(id, out var userId))
                {
                    var db = context.HttpContext.RequestServices.GetRequiredService<AccountingOfficeDbContext>();
                    await db.BrowserPushSubscriptions.Where(s => s.UserId == userId).ExecuteDeleteAsync();
                    var users = context.HttpContext.RequestServices.GetRequiredService<UserManager<ApplicationUser>>();
                    var user = await users.FindByIdAsync(userId.ToString());
                    if (user is not null) await users.UpdateSecurityStampAsync(user);
                }
            };
            options.Events.OnRedirectToLogin = context =>
            {
                if (context.Request.Path.StartsWithSegments("/api"))
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                }

                context.Response.Redirect(context.RedirectUri);
                return Task.CompletedTask;
            };
            options.Events.OnRedirectToAccessDenied = context =>
            {
                if (context.Request.Path.StartsWithSegments("/api"))
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return Task.CompletedTask;
                }

                context.Response.Redirect(context.RedirectUri);
                return Task.CompletedTask;
            };
        });
        services.AddAuthorizationBuilder()
            .AddPolicy("AppointmentRoom", policy => policy.RequireAuthenticatedUser()
                .RequireClaim(AccountingClaimTypes.OfficeId)
                .RequireAssertion(context =>
                    (context.User.HasClaim(AccountingClaimTypes.UserKind, ApplicationUserKind.OfficeMember.ToString())
                        && context.User.HasClaim(claim => claim.Type == AccountingClaimTypes.TeamMemberId))
                    || (context.User.HasClaim(AccountingClaimTypes.UserKind, ApplicationUserKind.ClientContact.ToString())
                        && context.User.HasClaim(AccountingClaimTypes.PortalAccessEnabled, "true")
                        && context.User.HasClaim(claim => claim.Type == AccountingClaimTypes.ClientId)
                        && context.User.HasClaim(claim => claim.Type == AccountingClaimTypes.ClientContactId))))
            .AddPolicy(
                "OfficeMember",
                policy => policy.RequireAuthenticatedUser()
                    .RequireClaim(
                        AccountingClaimTypes.UserKind,
                        ApplicationUserKind.OfficeMember.ToString())
                    .RequireClaim(AccountingClaimTypes.TeamMemberId)
                    .RequireClaim(AccountingClaimTypes.OfficeId))
            .AddPolicy(
                "CanRegisterClients",
                policy => policy.RequireAuthenticatedUser()
                    .RequireClaim(AccountingClaimTypes.TeamMemberId)
                    .RequireClaim(AccountingClaimTypes.OfficeId)
                    .RequireRole(TeamRole.Admin.ToString(), TeamRole.Accountant.ToString()))
            .AddPolicy(
                "ClientPortal",
                policy => policy.RequireAuthenticatedUser()
                    .RequireClaim(
                        AccountingClaimTypes.UserKind,
                        ApplicationUserKind.ClientContact.ToString())
                    .RequireClaim(AccountingClaimTypes.PortalAccessEnabled, "true")
                    .RequireClaim(AccountingClaimTypes.OfficeId)
                    .RequireClaim(AccountingClaimTypes.ClientId)
                    .RequireClaim(AccountingClaimTypes.ClientContactId));
        return services;
    }
}

