using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using WebPush;

namespace AccountingOffice.Api.Realtime;

public sealed record PushInput(string Endpoint, string P256dh, string Auth);
public sealed record ProtectedPush(PushInput Subscription, string Stamp);

public sealed class BrowserPushService(AccountingOfficeDbContext db, IDataProtectionProvider protection,
    UserManager<ApplicationUser> users, IUserClaimsPrincipalFactory<ApplicationUser> principals,
    LiveStateReader reader, IConfiguration configuration, IHttpClientFactory http)
{
    private readonly IDataProtector protector = protection.CreateProtector("BrowserPush.v1");
    public bool Enabled => configuration.GetValue<bool>("WebPush:Enabled")
        && !string.IsNullOrWhiteSpace(configuration["WebPush:PublicKey"])
        && !string.IsNullOrWhiteSpace(configuration["WebPush:PrivateKey"])
        && !string.IsNullOrWhiteSpace(configuration["WebPush:Subject"]);
    public string? PublicKey => Enabled ? configuration["WebPush:PublicKey"] : null;
    public static string EndpointHash(string endpoint) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(endpoint)));

    public static bool IsValid(PushInput input)
    {
        if (string.IsNullOrEmpty(input.Endpoint) || input.Endpoint.Length > 2048
            || !Uri.TryCreate(input.Endpoint, UriKind.Absolute, out var uri)
            || uri.Scheme != "https" || uri.Port != 443 || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0)
            return false;
        var host = uri.IdnHost.ToLowerInvariant();
        if (!(host == "fcm.googleapis.com" || host == "updates.push.services.mozilla.com"
            || host == "web.push.apple.com" || host.EndsWith(".notify.windows.com", StringComparison.Ordinal))) return false;
        try
        {
            if (input.P256dh?.Length > 100 || input.Auth?.Length > 32) return false;
            var key = WebEncoders.Base64UrlDecode(input.P256dh ?? "");
            return key.Length == 65 && key[0] == 4 && WebEncoders.Base64UrlDecode(input.Auth ?? "").Length == 16;
        }
        catch (FormatException) { return false; }
    }

    public async Task SubscribeAsync(ClaimsPrincipal principal, PushInput input, CancellationToken ct)
    {
        if (!Enabled) throw new DomainValidationException("Notificações externas ainda não configuradas no servidor.");
        if (!IsValid(input)) throw new DomainValidationException("Inscrição do navegador inválida ou provedor não suportado.");
        var state = await reader.ReadAsync(principal, null, ct);
        var user = await users.GetUserAsync(principal) ?? throw new DomainAuthorizationException("Sessão encerrada.");
        var hash = EndpointHash(input.Endpoint);
        var subscription = await db.BrowserPushSubscriptions.SingleOrDefaultAsync(s => s.EndpointHash == hash, ct);
        if (subscription is not null && subscription.UserId != user.Id)
            throw new DomainValidationException("Desative as notificações neste navegador antes de trocar de conta.");
        if (subscription is null)
        {
            if (await db.BrowserPushSubscriptions.CountAsync(s => s.UserId == user.Id, ct) >= 10)
                throw new DomainValidationException("Limite de dispositivos atingido. Saia da conta para limpar as inscrições.");
            subscription = new() { UserId = user.Id, EndpointHash = hash, LastAlertAt = state.AlertAt };
            db.BrowserPushSubscriptions.Add(subscription);
        }
        subscription.ProtectedData = protector.Protect(JsonSerializer.Serialize(new ProtectedPush(input, user.SecurityStamp!)));
        subscription.ExpiresAt = DateTimeOffset.UtcNow.AddDays(30);
        subscription.NextAttemptAt = DateTimeOffset.UtcNow;
        subscription.Failures = 0;
        await db.SaveChangesAsync(ct);
    }

    public async Task UnsubscribeAsync(ClaimsPrincipal principal, string endpoint, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(endpoint) || endpoint.Length > 2048) throw new DomainValidationException("Inscrição inválida.");
        var user = await users.GetUserAsync(principal) ?? throw new DomainAuthorizationException("Sessão encerrada.");
        var hash = EndpointHash(endpoint);
        await db.BrowserPushSubscriptions.Where(s => s.UserId == user.Id && s.EndpointHash == hash).ExecuteDeleteAsync(ct);
    }

    // The persisted cursor coalesces changes into a generic alert. Row locks coordinate replicas.
    public async Task DispatchOneAsync(CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var now = DateTimeOffset.UtcNow;
        var subscription = (await db.BrowserPushSubscriptions.FromSqlInterpolated($"""
            SELECT * FROM browser_push_subscriptions WHERE "NextAttemptAt" <= {now}
            ORDER BY "NextAttemptAt" LIMIT 1 FOR UPDATE SKIP LOCKED
            """).ToListAsync(ct)).SingleOrDefault();
        if (subscription is null) return;
        try
        {
            var data = JsonSerializer.Deserialize<ProtectedPush>(protector.Unprotect(subscription.ProtectedData))!;
            var user = await users.FindByIdAsync(subscription.UserId.ToString());
            if (user is null || user.SecurityStamp != data.Stamp || subscription.ExpiresAt <= now)
                db.BrowserPushSubscriptions.Remove(subscription);
            else
            {
                var principal = await principals.CreateAsync(user);
                var state = await reader.ReadAsync(principal, null, ct);
                if (state.AlertAt is not null && (subscription.LastAlertAt is null || state.AlertAt > subscription.LastAlertAt))
                {
                    using var client = new WebPushClient(http.CreateClient("web-push"));
                    var payload = JsonSerializer.Serialize(new { title = "EmpreendeConecta", body = "Há uma atualização no sistema.", tag = "conecta-update" });
                    await client.SendNotificationAsync(new PushSubscription(data.Subscription.Endpoint, data.Subscription.P256dh, data.Subscription.Auth),
                        payload, new Dictionary<string, object> { ["TTL"] = 60,
                            ["vapidDetails"] = new VapidDetails(configuration["WebPush:Subject"], configuration["WebPush:PublicKey"], configuration["WebPush:PrivateKey"]) }, ct);
                    subscription.LastAlertAt = state.AlertAt;
                }
                subscription.Failures = 0;
                subscription.NextAttemptAt = now.AddSeconds(30);
            }
        }
        catch (Exception error) when (error is DomainException or CryptographicException or JsonException
            || error is WebPushException { StatusCode: HttpStatusCode.Gone or HttpStatusCode.NotFound })
        { db.BrowserPushSubscriptions.Remove(subscription); }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            subscription.Failures++;
            if (subscription.Failures >= 5) db.BrowserPushSubscriptions.Remove(subscription);
            else subscription.NextAttemptAt = now.AddMinutes(Math.Pow(2, subscription.Failures));
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}

public sealed class BrowserPushWorker(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<BrowserPushWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue<bool>("WebPush:Enabled")) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var service = scope.ServiceProvider.GetRequiredService<BrowserPushService>();
                if (service.Enabled) await service.DispatchOneAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception) { logger.LogWarning("Falha temporária no processamento de notificações externas."); }
        }
    }
}
