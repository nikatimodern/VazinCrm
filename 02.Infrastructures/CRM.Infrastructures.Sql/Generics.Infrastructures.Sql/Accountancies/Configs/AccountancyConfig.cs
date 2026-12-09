using CRM.Core.Domain.Accountancies.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CRM.Infrastructures.Sql.Accountancies.Configs
{
    public class AccountancyConfig : IEntityTypeConfiguration<Accountancy>
    {
        public void Configure(EntityTypeBuilder<Accountancy> builder)
        {
            builder.HasKey(x => x.Id);
            builder.HasOne<CRM.Core.Domain.Cashes.Entities.Cashier>()
                .WithMany()
                .HasForeignKey(x => x.CashierId)
                .OnDelete(DeleteBehavior.NoAction);

            builder.Property(f => f.SerialNum).ValueGeneratedOnAdd();
            builder.Property(f => f.credit).HasPrecision(20, 0);
            builder.Property(f => f.debit).HasPrecision(20, 0);
            builder.Property(f => f.discount).HasPrecision(20, 0);
            builder.Property(f => f.tax).HasPrecision(20, 0);
            
            builder.HasOne(x => x.Deal)
                .WithMany(x => x.Accountancies)
                .HasForeignKey(x => x.DealId)
                .OnDelete(DeleteBehavior.NoAction);
            
            builder.HasOne(f => f.AccountancyTransfer)
                .WithOne()
                .HasForeignKey<AccountancyTransfer>(f => f.AccountancyId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}
