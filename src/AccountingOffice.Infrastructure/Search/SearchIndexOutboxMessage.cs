using AccountingOffice.Application.Search;

namespace AccountingOffice.Infrastructure.Search;

public sealed class SearchIndexOutboxMessage
{
    private SearchIndexOutboxMessage()
    {
    }

    public Guid Id { get; private set; }
    public SearchEntityType EntityType { get; private set; }
    public Guid EntityId { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    public DateTimeOffset? ProcessedAt { get; private set; }
    public DateTimeOffset? NextAttemptAt { get; private set; }
    public int Attempts { get; private set; }
    public string? LastError { get; private set; }

    public static SearchIndexOutboxMessage Create(
        SearchEntityType entityType,
        Guid entityId,
        DateTimeOffset occurredAt) =>
        new()
        {
            Id = Guid.NewGuid(),
            EntityType = entityType,
            EntityId = entityId,
            OccurredAt = occurredAt,
        };

    public void MarkProcessed(DateTimeOffset now)
    {
        ProcessedAt = now;
        NextAttemptAt = null;
        LastError = null;
    }

    public void MarkFailed(string error, DateTimeOffset now)
    {
        Attempts++;
        LastError = error.Length <= 1000 ? error : error[..1000];
        var delaySeconds = Math.Min(300, Math.Pow(2, Math.Min(Attempts, 8)));
        NextAttemptAt = now.AddSeconds(delaySeconds);
    }
}
