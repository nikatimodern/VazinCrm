using CRM.Core.Domain.HumanResources.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CRM.Infrastructures.Sql.HumanResources.Configs;

internal sealed class EmployeeCareerEventConfig : IEntityTypeConfiguration<EmployeeCareerEvent>
{
    public void Configure(EntityTypeBuilder<EmployeeCareerEvent> builder)
    {
        builder.ToTable("HrEmployeeCareerEvents", table =>
            table.HasCheckConstraint("CK_HrEmployeeCareerEvents_Kind", "[Kind] BETWEEN 1 AND 8"));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.PreviousValue).HasMaxLength(1000);
        builder.Property(x => x.NewValue).HasMaxLength(1000);
        builder.Property(x => x.RecordedByUserId).HasMaxLength(450).IsRequired();
        builder.HasOne<EmployeeProfile>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.EmployeeId, x.EffectiveDate, x.Id });
    }
}
