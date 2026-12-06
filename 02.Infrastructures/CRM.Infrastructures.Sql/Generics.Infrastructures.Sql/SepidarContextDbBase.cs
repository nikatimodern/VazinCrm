using CRM.Core.Domain.Sepidar.Deposits.Entities;
using CRM.Core.Domain.Sepidar.Accounts.Entites;
using CRM.Core.Domain.Sepidar.Banks.Entites;
using CRM.Core.Domain.Sepidar.Cashes.Entities;
using CRM.Core.Domain.Sepidar.Configurations.Entities;
using CRM.Core.Domain.Sepidar.Currencies.Entites;
using CRM.Core.Domain.Sepidar.DLs.Entites;
using CRM.Core.Domain.Sepidar.ExtraDataes.Entities;
using CRM.Core.Domain.Sepidar.FiscalYears.Entities;
using CRM.Core.Domain.Sepidar.Invoices.Entities;
using CRM.Core.Domain.Sepidar.InventoryDeliveries.Entities;
using CRM.Core.Domain.Sepidar.Items.Entities;
using CRM.Core.Domain.Sepidar.Parties.Entities;
using CRM.Core.Domain.Sepidar.Purchases.Entities;
using CRM.Core.Domain.Sepidar.Payments.Entites;
using CRM.Core.Domain.Sepidar.Quotations.Entites;
using CRM.Core.Domain.Sepidar.SaleTypes.Entities;
using CRM.Core.Domain.Sepidar.Stocks.Entities;
using CRM.Core.Domain.Sepidar.Units.Entities;
using CRM.Core.Domain.Sepidar.Users.Entities;
using CRM.Core.Domain.Sepidar.Vouchers.Entites;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql;

public abstract class SepidarContextDbBase : DbContext {
    protected SepidarContextDbBase(DbContextOptions options) : base(options) { }


    public DbSet<ExtraData> ExtraData { get; set; }
    public DbSet<SepidarConfiguration> SepidarConfigurations { get; set; }
    public DbSet<Invoice> vwInvoice { get; set; }
    public DbSet<SalesInvoiceRecord> SalesInvoices { get; set; }
    public DbSet<InvoiceBrokerRecord> InvoiceBrokers { get; set; }
    public DbSet<SalesInvoiceItemRecord> SalesInvoiceItems { get; set; }
    public DbSet<InventoryDeliveryRecord> InventoryDeliveries { get; set; }
    public DbSet<InventoryDeliveryItemRecord> InventoryDeliveryItems { get; set; }
    public DbSet<InventoryPurchaseInvoice> InventoryPurchaseInvoices { get; set; }
    public DbSet<InventoryPurchaseInvoiceItem> InventoryPurchaseInvoiceItems { get; set; }
    public DbSet<InventoryReceipt> InventoryReceipts { get; set; }
    public DbSet<InventoryReceiptItem> InventoryReceiptItems { get; set; }
    public DbSet<InvoiceItem> vwInvoiceItem { get; set; }
    public DbSet<PaymentHeader> PaymentHeaders { get; set; }
    public DbSet<FiscalYear> FiscalYears { get; set; }
    public DbSet<Currency> Currencies { get; set; }
    public DbSet<DL> DLs { get; set; }
    public DbSet<Account> Accounts { get; set; }
    public DbSet<ReceiptHeader> ReceiptHeaders { get; set; }
    public DbSet<ReceiptDraft> ReceiptDrafts { get; set; }
    public DbSet<ReceiptCheque> ReceiptCheques { get; set; }
    public DbSet<ReceiptChequeHistory> ReceiptChequeHistory { get; set; }
    public DbSet<ReceiptChequeBanking> ReceiptChequeBankings { get; set; }
    public DbSet<ReceiptChequeBankingItem> ReceiptChequeBankingItems { get; set; }
    public DbSet<PaymentChequeOther> PaymentChequeOthers { get; set; }
    public DbSet<DebitCreditNote> DebitCreditNotes { get; set; }
    public DbSet<DebitCreditNoteItem> DebitCreditNoteItems { get; set; }
    public DbSet<PaymentDraft> PaymentDrafts { get; set; }
    public DbSet<SepidarBankAccount> SepidarBankAccounts { get; set; }
    public DbSet<Voucher> Vouchers { get; set; }
    public DbSet<VoucherItem> VoucherItems { get; set; }
    public DbSet<SepidarBank> SepidarBanks { get; set; }
    public DbSet<SepidarBankBranch> SepidarBankBranches { get; set; }
    public DbSet<SepidarCash> SepidarCash { get; set; }

    public DbSet<Quotation> Quotations { get; set; }
    public DbSet<QuotationItem> QuotationItems { get; set; }
    public DbSet<Item> Items { get; set; }
    public DbSet<Party> Parties { get; set; }
    public DbSet<SepidarUser> SepidarUsers { get; set; }
    public DbSet<PartyAddress> PartyAddresses { get; set; }
    public DbSet<SaleType> SaleTypes { get; set; }
    public DbSet<Stock> Stocks { get; set; }
    public DbSet<ItemStock> ItemStocks { get; set; }
    public DbSet<ItemStockSummary> ItemStockSummaries { get; set; }
    public DbSet<Unit> Units { get; set; }


    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(this.GetType().Assembly);

        modelBuilder.Entity<Invoice>().ToView("vwInvoice", "SLS").Ignore(f => f.DateTXT);
        modelBuilder.Entity<InvoiceItem>().ToView("vwInvoiceItem", "SLS");
        modelBuilder.Entity<SalesInvoiceRecord>().ToTable("Invoice", "SLS");
        modelBuilder.Entity<InvoiceBrokerRecord>().ToTable("InvoiceBroker", "SLS");
        // Match Sepidar's monetary function inputs/outputs rather than EF's default decimal(18,2).
        modelBuilder.Entity<InvoiceBrokerRecord>().Property(x => x.Commission).HasPrecision(19, 4);
        modelBuilder.Entity<InvoiceBrokerRecord>().Property(x => x.Rate).HasPrecision(26, 16);
        modelBuilder.Entity<InvoiceBrokerRecord>().Property(x => x.CommissionInBaseCurrency).HasPrecision(19, 4);
        modelBuilder.Entity<SalesInvoiceItemRecord>().ToTable("InvoiceItem", "SLS");
        modelBuilder.Entity<ExtraData>().ToTable("ExtraData", "FMK");
        modelBuilder.Entity<SepidarConfiguration>().ToTable("Configuration", "FMK");


        modelBuilder.Entity<PaymentDraft>().ToTable("PaymentDraft", "RPA");
        modelBuilder.Entity<PaymentHeader>().ToTable("PaymentHeader", "RPA");
        modelBuilder.Entity<FiscalYear>().ToTable("FiscalYear", "FMK");
        modelBuilder.Entity<Currency>().ToTable("Currency", "GNR");
        modelBuilder.Entity<DL>().ToTable("DL", "ACC");
        modelBuilder.Entity<Account>().ToTable("Account", "ACC");
        modelBuilder.Entity<Voucher>().ToTable("Voucher", "ACC");
        modelBuilder.Entity<VoucherItem>().ToTable("VoucherItem", "ACC");


        modelBuilder.Entity<SepidarBank>().ToTable("Bank", "RPA");
        modelBuilder.Entity<SepidarBankBranch>().ToTable("BankBranch", "RPA");
        modelBuilder.Entity<SepidarBankAccount>().ToTable("BankAccount", "RPA");
        modelBuilder.Entity<SepidarCash>().ToTable("Cash", "RPA");

        modelBuilder.Entity<Quotation>().ToTable("Quotation", "SLS");
        modelBuilder.Entity<QuotationItem>().ToTable("QuotationItem", "SLS");
        // Use the same four-place parameter precision as the Sepidar purchase/quotation
        // quantity fields. This changes EF mappings only, never the external database schema.
        foreach (var type in new[] { typeof(Quotation), typeof(QuotationItem),
                     typeof(SalesInvoiceRecord), typeof(SalesInvoiceItemRecord), typeof(Invoice), typeof(InvoiceItem) })
        {
            var entity = modelBuilder.Entity(type);
            foreach (var property in entity.Metadata.GetProperties())
            {
                if ((property.ClrType == typeof(decimal) || property.ClrType == typeof(decimal?))
                    && !property.Name.Contains("Rate") && !property.Name.Contains("Percent")
                    && property.GetPrecision() == null && property.GetColumnType() == null)
                    entity.Property(property.Name).HasPrecision(19, 4);
            }
        }

        modelBuilder.Entity<Item>().ToTable("Item", "INV");
        modelBuilder.Entity<Party>().ToTable("Party", "GNR");
        modelBuilder.Entity<SepidarUser>().ToTable("User", "FMK");
        modelBuilder.Entity<PartyAddress>().ToTable("PartyAddress", "GNR");
        modelBuilder.Entity<SaleType>().ToTable("SaleType", "SLS");
        modelBuilder.Entity<Stock>().ToTable("Stock", "INV");
        modelBuilder.Entity<ItemStock>().ToTable("ItemStock", "INV");
        modelBuilder.Entity<ItemStockSummary>().ToTable("ItemStockSummary", "INV");
        modelBuilder.Entity<Unit>().ToTable("Unit", "INV");
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        base.OnConfiguring(optionsBuilder);
    }
}
