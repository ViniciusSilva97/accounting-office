namespace AccountingOffice.Domain.Clients;

public enum EntityType
{
    Company,
    Individual,
}

public enum ClientStatus
{
    Onboarding,
    Active,
    Suspended,
    Closed,
}

public enum ServiceScope
{
    Services,
    Commerce,
    Mixed,
}

public enum AccessLevel
{
    Responsible,
    Contributor,
    Viewer,
}

public enum OnboardingTaskStatus
{
    Pending,
    InProgress,
    Done,
    Blocked,
}

public enum ClientContactRole
{
    Owner,
    Finance,
    HumanResources,
    Operational,
    Other,
}

