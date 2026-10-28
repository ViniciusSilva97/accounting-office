using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Application.Documents;
using AccountingOffice.Application.Notifications;
using AccountingOffice.Application.Offices;
using AccountingOffice.Application.Portal;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Application.Search;
using AccountingOffice.Application.Support;
using AccountingOffice.Application.UnifiedFiles;
using Microsoft.Extensions.DependencyInjection;

namespace AccountingOffice.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton<IApplicationClock, SystemApplicationClock>();
        services.AddSingleton<IBusinessFileHandler, Afd004BusinessFileHandler>();
        services.AddSingleton<IBusinessFileHandler, MDFeXmlBusinessFileHandler>();
        services.AddSingleton<IBusinessFileHandler, CTeXmlBusinessFileHandler>();
        services.AddSingleton<IBusinessFileHandler, NFeEventXmlBusinessFileHandler>();
        services.AddSingleton<IBusinessFileHandler, NationalNfseXmlBusinessFileHandler>();
        services.AddSingleton<IBusinessFileHandler, NFeXmlBusinessFileHandler>();
        services.AddSingleton<IBusinessFileHandler, GenericXmlBusinessFileHandler>();
        services.AddSingleton<BusinessFileHandlerCatalog>();
        services.AddSingleton<IBusinessFilePreviewBuilder, Afd004BusinessFilePreviewBuilder>();
        services.AddSingleton<IBusinessFilePreviewBuilder, MDFeXmlBusinessFilePreviewBuilder>();
        services.AddSingleton<IBusinessFilePreviewBuilder, CTeXmlBusinessFilePreviewBuilder>();
        services.AddSingleton<IBusinessFilePreviewBuilder, NFeEventXmlBusinessFilePreviewBuilder>();
        services.AddSingleton<IBusinessFilePreviewBuilder, NationalNfseXmlBusinessFilePreviewBuilder>();
        services.AddSingleton<IBusinessFilePreviewBuilder, NFeXmlBusinessFilePreviewBuilder>();
        services.AddSingleton<BusinessFilePreviewBuilderCatalog>();
        services.AddScoped<UploadBusinessFileHandler>();
        services.AddScoped<ProcessBusinessFileHandler>();
        services.AddScoped<ReanalyzeBusinessFileHandler>();
        services.AddScoped<ListBusinessFilesHandler>();
        services.AddScoped<DownloadBusinessFileHandler>();
        services.AddScoped<BuildBusinessFilePreviewHandler>();
        services.AddScoped<UnifiedFileIntakeHandler>();
        services.AddScoped<BootstrapOfficeHandler>();
        services.AddScoped<OfficeTimeZoneResolver>();
        services.AddScoped<RegisterClientHandler>();
        services.AddScoped<CompleteOnboardingTaskHandler>();
        services.AddScoped<AddClientContactHandler>();
        services.AddScoped<IssuePortalInvitationHandler>();
        services.AddScoped<GetPortalInvitationHandler>();
        services.AddScoped<ActivatePortalInvitationHandler>();
        services.AddScoped<GetPortalClientHandler>();
        services.AddScoped<GetClientHandler>();
        services.AddScoped<ListClientsHandler>();
        services.AddScoped<ListClientAuditHandler>();
        services.AddScoped<OpenServiceRequestHandler>();
        services.AddScoped<ListPortalServiceRequestsHandler>();
        services.AddScoped<ListClientServiceRequestsHandler>();
        services.AddScoped<TriageServiceRequestHandler>();
        services.AddScoped<AddPortalRequestCommentHandler>();
        services.AddScoped<AddOfficeRequestCommentHandler>();
        services.AddScoped<RequestServiceRequestApprovalHandler>();
        services.AddScoped<DecideServiceRequestApprovalHandler>();
        services.AddScoped<LinkRequestDocumentHandler>();
        services.AddScoped<UploadOfficeRequestDocumentHandler>();
        services.AddScoped<OpenSupportConversationHandler>();
        services.AddScoped<ListPortalSupportConversationsHandler>();
        services.AddScoped<ListClientSupportConversationsHandler>();
        services.AddScoped<AddPortalSupportMessageHandler>();
        services.AddScoped<AddOfficeSupportMessageHandler>();
        services.AddScoped<SetSupportConversationClosedHandler>();
        services.AddScoped<UploadPortalDocumentHandler>();
        services.AddScoped<UploadOfficeDocumentHandler>();
        services.AddScoped<ListPortalDocumentsHandler>();
        services.AddScoped<ListClientDocumentsHandler>();
        services.AddScoped<ClassifyClientDocumentHandler>();
        services.AddScoped<CompleteClientDocumentReviewHandler>();
        services.AddScoped<UploadOfficeDocumentVersionHandler>();
        services.AddScoped<DeliverClientDocumentHandler>();
        services.AddScoped<DownloadClientDocumentHandler>();
        services.AddScoped<InternalNotificationPublisher>();
        services.AddScoped<ListInternalNotificationsHandler>();
        services.AddScoped<MarkInternalNotificationReadHandler>();
        services.AddScoped<GetOperationsDashboardHandler>();
        services.AddScoped<GetPortalDashboardHandler>();
        services.AddScoped<SearchGlobalHandler>();
        return services;
    }
}
