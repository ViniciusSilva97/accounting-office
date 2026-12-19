using AccountingOffice.Infrastructure.Recordings;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Application.Offices;
using AccountingOffice.Infrastructure.Appointments;
using AccountingOffice.Application.Support;
using AccountingOffice.Infrastructure.Support;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Search;
using AccountingOffice.Application.Routines;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Application.Payroll;
using AccountingOffice.Application.Accounting;
using AccountingOffice.Infrastructure.Routines;
using AccountingOffice.Infrastructure.Persistence;
using AccountingOffice.Infrastructure.Persistence.Repositories;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Storage;
using AccountingOffice.Infrastructure.Search;
using AccountingOffice.Infrastructure.BusinessFiles;
using Meilisearch;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        string connectionString,
        IConfiguration configuration)
    {
        services.AddDbContext<AccountingOfficeDbContext>(
            options => options.UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsAssembly(typeof(AccountingOfficeDbContext).Assembly.FullName)));
        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedAccount = true;
                options.Password.RequiredLength = 10;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddSignInManager()
            .AddEntityFrameworkStores<AccountingOfficeDbContext>()
            .AddDefaultTokenProviders();
        services.AddScoped<IUserClaimsPrincipalFactory<ApplicationUser>, AccountingClaimsPrincipalFactory>();
        services.AddScoped<IUserConfirmation<ApplicationUser>, ActiveOfficeMemberConfirmation>();
        services.AddScoped<IOfficeTeamAdministration, OfficeTeamAdministration>();
        services.AddScoped<IOfficePortalRequestSettings, OfficePortalRequestSettings>();
        services.AddScoped<IIdentityProvisioner, IdentityProvisioner>();
        services.AddScoped<IExternalIdentityProvisioner, ExternalIdentityProvisioner>();
        services.AddScoped<IClientRepository, ClientRepository>();
        services.AddScoped<IAppointmentService, AppointmentService>();
        services.AddScoped<IAppointmentReceptionService, AppointmentService>();
        services.AddScoped<IAppointmentRoomAccess, AppointmentService>();
        services.AddScoped<IAppointmentParticipantService, AppointmentService>();
        services.AddScoped<IAppointmentRecordingConsentService, AppointmentService>();
        services.AddOptions<AppointmentVideoOptions>()
            .Bind(configuration.GetSection(AppointmentVideoOptions.SectionName))
            .Validate(options => options.IsValid(), "Configure TURN URLs e um segredo compartilhado de pelo menos 32 caracteres antes de ativar o vídeo.")
            .ValidateOnStart();
        services.AddSingleton<IAppointmentVideoMediaAdapter, WebRtcMediaAdapter>();
        services.AddOptions<RecordingCaptureOptions>().Bind(configuration.GetSection("Recordings"))
            .Validate(o => o.RetentionDays is >= 1 and <= 3650, "Configure retenção entre 1 e 3650 dias.")
            .Validate(o => o.ValidationTimeoutSeconds is >= 5 and <= 600, "Configure um prazo de validação entre 5 e 600 segundos.")
            .Validate(o => o.MaximumRecordingBytes is >= 8388608 and <= 536870912 && o.OfficeQuotaBytes >= o.MaximumRecordingBytes && o.OfficeQuotaBytes <= 10737418240,
                "Configure limites válidos para as gravações privadas.").ValidateOnStart();
        services.AddSingleton<RecordingChunkStorage>();
        services.AddSingleton<RecordingFinalizationStorage>();
        services.AddSingleton<IRecordingMediaStorage, LocalRecordingMediaStorage>();
        services.AddScoped<IRecordingHistoryService, RecordingHistoryService>();
        services.AddSingleton<RecordingCleanupStorage>();
        services.AddScoped<RecordingRetentionService>();
        services.AddScoped<IRecordingRetentionService>(provider => provider.GetRequiredService<RecordingRetentionService>());
        services.AddHostedService<RecordingRetentionWorker>();
        services.AddSingleton<IRecordingMediaValidator, FfmpegRecordingMediaValidator>();
        services.AddScoped<RecordingFinalizationService>();
        services.AddHostedService<RecordingFinalizationWorker>();
        services.AddScoped<IAppointmentRecordingCaptureService, AppointmentRecordingCaptureService>();
        services.AddHostedService<RecordingCaptureWorker>();
        services.AddScoped<FiscalRoutineService>();
        services.AddScoped<IFiscalRoutineSlaService>(provider => provider.GetRequiredService<FiscalRoutineService>());
        services.AddScoped<IFiscalRoutineDependencyService>(provider => provider.GetRequiredService<FiscalRoutineService>());
        services.AddScoped<IFiscalRoutineService>(provider => provider.GetRequiredService<FiscalRoutineService>());
        services.AddScoped<IFiscalRecurrenceService, FiscalRecurrenceService>();
        services.AddScoped<IFiscalAutomationApprovalService, FiscalAutomationApprovalService>();
        services.AddScoped<IFiscalAutomationService, FiscalAutomationService>();
        services.AddScoped<FiscalAutomationEngine>();
        services.AddScoped<FiscalAutomationProcessor>();
        services.AddOptions<FiscalAutomationOptions>().Bind(configuration.GetSection(FiscalAutomationOptions.SectionName))
            .Validate(o => o.PollIntervalSeconds is >= 1 and <= 3600 && o.BatchSize is >= 1 and <= 100,
                "Configure intervalo de 1 a 3600 segundos e lote de 1 a 100 políticas fiscais.").ValidateOnStart();
        services.AddHostedService<FiscalAutomationWorker>();
        services.AddScoped<IOfficeMessageReadService, OfficeMessageReadStore>();
        services.AddScoped<IPortalMessageReadService, PortalMessageReadStore>();
        services.AddScoped<IFiscalRoutineEvidenceService, FiscalRoutineEvidenceService>();
        services.AddScoped<FiscalDeadlineAlertService>();
        services.AddOptions<FiscalDeadlineAlertOptions>()
            .Bind(configuration.GetSection(FiscalDeadlineAlertOptions.SectionName))
            .Validate(options => options.PollIntervalSeconds is >= 1 and <= 3600,
                "FiscalDeadlineAlerts:PollIntervalSeconds deve estar entre 1 e 3600.")
            .Validate(options => options.BatchSize is >= 1 and <= 100,
                "FiscalDeadlineAlerts:BatchSize deve estar entre 1 e 100.")
            .ValidateOnStart();
        services.AddHostedService<FiscalDeadlineAlertWorker>();
        services.AddScoped<IFiscalChecklistSettings, FiscalChecklistSettings>();
        services.AddScoped<IFiscalTemplateCatalog, FiscalTemplateCatalog>();
        services.AddScoped<IFiscalPortfolioQuery, FiscalPortfolioQuery>();
        services.AddScoped<IFiscalMetricsQuery, FiscalMetricsQuery>();
        services.AddScoped<IFiscalObligationService, FiscalObligationService>();
        services.AddScoped<IFiscalRoutineHistoryQuery, FiscalRoutineHistoryQuery>();
        services.AddScoped<ITeamMemberRepository, TeamMemberRepository>();
        services.AddScoped<IOfficeRepository, OfficeRepository>();
        services.AddScoped<IAuditRepository, AuditRepository>();
        services.AddScoped<ISecurityAuditRepository, SecurityAuditRepository>();
        services.AddScoped<IServiceRequestRepository, ServiceRequestRepository>();
        services.AddScoped<IAdmissionReviewService, AdmissionReviewService>();
        services.AddScoped<IAdmissionEmploymentService, AdmissionEmploymentService>();
        services.AddScoped<IClientPayrollMonthService, ClientPayrollMonthService>();
        services.AddScoped<IAccountingMonthService, AccountingMonthService>();
        services.AddScoped<IChartOfAccountsService, ChartOfAccountsService>();
        services.AddScoped<ISupportConversationRepository, SupportConversationRepository>();
        services.AddScoped<IClientDocumentRepository, ClientDocumentRepository>();
        services.AddScoped<IBusinessFileRepository, BusinessFileRepository>();
        services.AddSingleton<IBusinessFileProcessingLeaseProvider>(provider =>
            new PostgreSqlBusinessFileProcessingLeaseProvider(
                connectionString,
                provider.GetRequiredService<
                    Microsoft.Extensions.Logging.ILogger<
                        PostgreSqlBusinessFileProcessingLeaseProvider>>()));
        services.AddScoped<IInternalNotificationRepository, InternalNotificationRepository>();
        services.AddSingleton<IClientDocumentStorage, LocalClientDocumentStorage>();
        services.AddSingleton<IBusinessFileStorage, LocalBusinessFileStorage>();
        services.AddOptions<BusinessFileProcessingOptions>()
            .Bind(configuration.GetSection(BusinessFileProcessingOptions.SectionName))
            .Validate(
                options => options.PollIntervalSeconds is >= 1 and <= 300,
                "BusinessFileProcessing:PollIntervalSeconds deve estar entre 1 e 300.")
            .Validate(
                options => options.BatchSize is >= 1 and <= 100,
                "BusinessFileProcessing:BatchSize deve estar entre 1 e 100.")
            .ValidateOnStart();
        services.AddHostedService<BusinessFileProcessingWorker>();
        services.AddOptions<MeilisearchOptions>()
            .Bind(configuration.GetSection(MeilisearchOptions.SectionName))
            .Validate(
                options => !options.Enabled || Uri.TryCreate(
                    options.Url,
                    UriKind.Absolute,
                    out _),
                "Search:Url deve ser uma URL absoluta quando a pesquisa estiver habilitada.")
            .Validate(
                options => !options.Enabled
                    || (!string.IsNullOrWhiteSpace(options.MasterKey)
                        && options.MasterKey.Length >= 16),
                "Search:MasterKey deve ter pelo menos 16 caracteres em ambientes habilitados.")
            .Validate(
                options => !options.Enabled || !string.IsNullOrWhiteSpace(options.IndexUid),
                "Search:IndexUid é obrigatório quando a pesquisa estiver habilitada.")
            .ValidateOnStart();
        services.AddSingleton<MeilisearchClient>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<MeilisearchOptions>>().Value;
            return new MeilisearchClient(options.Url, options.MasterKey);
        });
        services.AddSingleton<ISystemSearchIndex, MeilisearchSystemSearchIndex>();
        services.AddScoped<ISearchProjectionSource, SearchProjectionSource>();
        services.AddScoped<SearchIndexSynchronizer>();
        services.AddHostedService<SearchIndexWorker>();
        services.AddScoped<IUnitOfWork>(provider =>
            provider.GetRequiredService<AccountingOfficeDbContext>());
        return services;
    }
}






