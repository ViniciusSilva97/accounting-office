using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.ServiceRequests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class PayrollWorkerConfiguration : IEntityTypeConfiguration<PayrollWorker>
{
    public void Configure(EntityTypeBuilder<PayrollWorker> builder)
    {
        builder.ToTable("payroll_workers");
        builder.HasKey(worker => new { worker.ClientId, worker.Id });
        builder.Property(worker => worker.Name).HasMaxLength(180).IsRequired();
        builder.HasOne<Client>().WithMany().HasForeignKey(worker => worker.ClientId)
            .HasConstraintName("FK_payroll_workers_client").OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PayrollEmploymentConfiguration : IEntityTypeConfiguration<PayrollEmployment>
{
    public void Configure(EntityTypeBuilder<PayrollEmployment> builder)
    {
        builder.ToTable("payroll_employments", table =>
        {
            table.HasCheckConstraint(
                "CK_payroll_employments_external_status",
                """
                ("ExternalStatus" = 'AwaitingSend' AND "ExternalVersion" = 0 AND "ExternalReference" IS NULL)
                OR ("ExternalStatus" IN ('Sent', 'Accepted', 'Rejected') AND "ExternalVersion" > 0)
                """);
            table.HasCheckConstraint("CK_payroll_employments_termination", """
                ("TerminationDate" IS NULL AND "TerminationRecordedById" IS NULL AND "TerminationRecordedAt" IS NULL
                    AND "TerminationReference" IS NULL)
                OR ("TerminationDate" IS NOT NULL AND "TerminationDate" >= "ExpectedStartDate" AND "ExternalStatus" = 'Accepted'
                    AND "TerminationRecordedById" IS NOT NULL AND "TerminationRecordedAt" IS NOT NULL
                    AND ("TerminationReference" IS NULL OR length(btrim("TerminationReference")) > 0))
                """);
            table.HasCheckConstraint(
                "CK_payroll_employments_receipt",
                """
                "ReceiptVersionId" IS NULL OR "ExternalStatus" = 'Accepted'
                """);
        });
        builder.HasKey(employment => employment.RequestId);
        builder.Property(employment => employment.RequestId).ValueGeneratedNever();
        builder.Property(employment => employment.JobTitle).HasMaxLength(150).IsRequired();
        builder.Property(employment => employment.ExternalStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(employment => employment.ExternalReference).HasMaxLength(120);
        builder.Property(employment => employment.TerminationReference).HasMaxLength(120);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(employment => employment.TerminationRecordedById)
            .HasConstraintName("FK_payroll_employments_termination_actor").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ClientDocumentVersion>().WithMany().HasForeignKey(employment => employment.ReceiptVersionId)
            .HasConstraintName("FK_payroll_employments_receipt_version").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ServiceRequest>().WithMany()
            .HasForeignKey(employment => new { employment.ClientId, employment.RequestId })
            .HasPrincipalKey(request => new { request.ClientId, request.Id })
            .HasConstraintName("FK_payroll_employments_request").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PayrollWorker>().WithMany()
            .HasForeignKey(employment => new { employment.ClientId, employment.WorkerId })
            .HasConstraintName("FK_payroll_employments_worker").OnDelete(DeleteBehavior.Restrict);
    }
}
