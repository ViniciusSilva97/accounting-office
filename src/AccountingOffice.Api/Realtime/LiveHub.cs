using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Api.Realtime;

[Authorize]
public sealed class LiveHub(IServiceScopeFactory scopes) : Hub
{
    public async IAsyncEnumerable<LiveState> Watch(
        Guid? clientId,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // Exactly one stream per connection. Never let callers join arbitrary tenant groups.
        if (Context.Items.ContainsKey("watch")) throw new HubException("Já conectado.");
        Context.Items["watch"] = true;
        var authentication = await Context.GetHttpContext()!.AuthenticateAsync();
        var expiry = authentication.Properties?.ExpiresUtc ?? DateTimeOffset.UtcNow;
        string? previous = null;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                if (DateTimeOffset.UtcNow >= expiry) { Context.Abort(); yield break; }
                LiveState state;
                await using (var scope = scopes.CreateAsyncScope())
                {
                    try
                    {
                        state = await scope.ServiceProvider.GetRequiredService<LiveStateReader>()
                            .ReadAsync(Context.User!, clientId, cancellationToken);
                    }
                    catch (DomainException)
                    {
                        Context.Abort();
                        yield break;
                    }
                }
                if (previous != state.Revision)
                {
                    previous = state.Revision;
                    yield return state;
                }
                await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
            }
        }
        finally { Context.Items.Remove("watch"); }
    }
}
