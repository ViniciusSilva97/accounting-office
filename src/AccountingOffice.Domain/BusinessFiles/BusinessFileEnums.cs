namespace AccountingOffice.Domain.BusinessFiles;

public enum BusinessFileStatus
{
    Received,
    Queued,
    Processing,
    Completed,
    Unsupported,
    Failed,
}

public enum BusinessFileAnalysisStatus
{
    Running,
    Succeeded,
    Unsupported,
    Failed,
}

public enum BusinessFileFindingSeverity
{
    Error,
    Warning,
    Information,
    Divergence,
    SuggestedCorrection,
}

public enum BusinessFileActorKind
{
    ClientContact,
    OfficeMember,
    System,
}

public enum BusinessFileArtifactType
{
    AnalysisReport,
    CorrectedDraft,
    Export,
}

public enum BusinessFileReferenceRole
{
    PrimaryDocument,
    RelatedDocument,
}

