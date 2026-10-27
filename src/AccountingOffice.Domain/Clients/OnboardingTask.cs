using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Clients;

public sealed class OnboardingTask : Entity
{
    private OnboardingTask()
    {
    }

    internal OnboardingTask(
        Guid clientId,
        string code,
        string title,
        DateOnly dueDate,
        Guid assignedTo,
        DateTimeOffset now)
    {
        ClientId = clientId;
        Code = code;
        Title = title;
        DueDate = dueDate;
        AssignedTo = assignedTo;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid ClientId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public bool IsRequired { get; private set; } = true;
    public OnboardingTaskStatus Status { get; private set; } = OnboardingTaskStatus.Pending;
    public DateOnly DueDate { get; private set; }
    public Guid AssignedTo { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    internal bool Complete(DateTimeOffset now)
    {
        if (Status == OnboardingTaskStatus.Done)
        {
            return false;
        }

        Status = OnboardingTaskStatus.Done;
        CompletedAt = now;
        UpdatedAt = now;
        return true;
    }
}

