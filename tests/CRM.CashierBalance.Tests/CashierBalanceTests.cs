using System.Reflection;
using CRM.Core.ApplicationServices.Abstractions.Services;
using CRM.Core.ApplicationServices.Cashes.Services;
using CRM.Core.ApplicationServices.RequestAmounts.Services;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Accountancies.Enum;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.Core.Domain.Cashes.Entities;
using CRM.Core.Domain.Cashes.Enums;
using CRM.Core.Domain.Cashes.Repositories;
using CRM.Core.Domain.RequestAmounts.Entities;
using CRM.Core.Domain.RequestAmounts.Enums;
using CRM.Core.Domain.RequestAmounts.Repositories;
using CRM.Infrastructures.Sql;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace CRM.CashierBalance.Tests;

public class CashierBalanceTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    [Fact]
    public void BalanceSeparatesApprovedAndPendingWithoutDoubleCounting()
    {
        var balance = new CashierBalanceDto { TotalCredit = 100, ApprovedDebit = 35, PendingDebit = 20 };
        Assert.Equal(55m, balance.TotalDebit);
        Assert.Equal(65m, balance.ApprovedBalance);
        Assert.Equal(45m, balance.Balance);
        Assert.False(balance.isAccepted);
        balance.ApprovedDebit += balance.PendingDebit;
        balance.PendingDebit = 0;
        Assert.Equal(45m, balance.Balance);
        Assert.True(balance.isAccepted);
    }

    [Fact]
    public void OverdraftPolicyAccountsForPreviousDebitAndAllowsReducingDebt()
    {
        var balance = new CashierBalanceDto { TotalCredit = 100, ApprovedDebit = 40, PendingDebit = 20, PreventOverdraft = true };
        Assert.True(balance.AllowsExpense(40));
        Assert.False(balance.AllowsExpense(41));
        Assert.True(balance.AllowsExpense(60, 20));
        Assert.False(balance.AllowsExpense(61, 20));
        balance.ApprovedDebit = 100;
        Assert.True(balance.AllowsExpense(19, 20));
        Assert.False(balance.AllowsExpense(21, 20));
        balance.PreventOverdraft = false;
        Assert.True(balance.AllowsExpense(500));
    }

    [Fact]
    public async Task CashWorkflowUsesSelectedCashierRatherThanCreatorAndUpdatesOneEntry()
    {
        var repository = DispatchProxy.Create<ICashRepository, LedgerProxy>();
        var store = (LedgerProxy)(object)repository;
        var workflow = new CashWorkflow(repository, new TestDates());
        var creator = new AppUser { Id = Guid.NewGuid().ToString(), FirstName = "Creator" };
        var cashier = Guid.NewGuid();
        var cash = new Cash { Id = Guid.NewGuid(), CashierId = cashier, UserCreatorID = creator.Id,
            Amount = 100, Fee = 5, Status = CashStatusEnum.ثبت_موقت };
        await workflow.SyncCashAccountancyDebit(cash, creator, Ct);
        Assert.Equal(cashier, store.Entry!.CashierId);
        Assert.Equal(105m, store.Entry.debit);
        Assert.Equal(AccStatusEnum.ثبت_اولیه, store.Entry.Status);
        Assert.False(store.Entry.Accepted == true);
        await workflow.ChangeCashStatus(CashStatusEnum.در_دست_تایید, cash, creator, Ct);
        cash.Amount = 120;
        await workflow.ChangeCashStatus(CashStatusEnum.تایید_شده, cash, creator, Ct);
        Assert.Equal(125m, store.Entry.debit);
        Assert.True(store.Entry.Accepted == true);
        await workflow.ChangeCashStatus(CashStatusEnum.ثبت_موقت, cash, creator, Ct);
        Assert.False(store.Entry.Accepted == true);
        Assert.Equal(1, store.Insertions);
    }

    [Fact]
    public async Task ChargeTracksActualPaymentsAndRemovesCreditWhenLastPaymentIsDeleted()
    {
        var repository = DispatchProxy.Create<IRequestAmountRepository, LedgerProxy>();
        var store = (LedgerProxy)(object)repository;
        var workflow = new RequestAmountWorkflow(repository, new TestDates(), null!, null!, null!);
        var user = new AppUser { Id = Guid.NewGuid().ToString(), FirstName = "Finance" };
        var cashier = Guid.NewGuid();
        var req = new RequestAmount { Id = Guid.NewGuid(), TargetPersonId = cashier, RequestAmountType = RequestAmountTypeEnum.تنخواه,
            RequestStatus = RequestStatusEnum.پرداخت_شده };
        store.Paid = 60;
        await workflow.SyncCashAccountancyCredit(req, user, Ct);
        Assert.Equal(cashier, store.Entry!.CashierId);
        Assert.Equal(60m, store.Entry.credit);
        store.Paid = 100;
        await workflow.SyncCashAccountancyCredit(req, user, Ct);
        Assert.Equal(100m, store.Entry.credit);
        store.Paid = 30;
        await workflow.SyncCashAccountancyCredit(req, user, Ct);
        Assert.Equal(30m, store.Entry.credit);
        store.Paid = 0;
        await workflow.SyncCashAccountancyCredit(req, user, Ct);
        Assert.Null(store.Entry);
        Assert.Equal(1, store.Insertions);
    }

    [Fact]
    public void ModelAndMigrationUseCashierForeignKeyAndGuardFinancialTotals()
    {
        using var db = new CRMContextDb(new DbContextOptionsBuilder<CRMContextDb>()
            .UseSqlServer("Server=unused;Database=model_only").Options);
        var entity = db.Model.FindEntityType(typeof(Accountancy))!;
        var fk = Assert.Single(entity.GetForeignKeys().Where(x => x.Properties.SingleOrDefault()?.Name == nameof(Accountancy.CashierId)));
        Assert.Equal(typeof(Cashier), fk.PrincipalEntityType.ClrType);
        Assert.Equal(DeleteBehavior.NoAction, fk.DeleteBehavior);
        var migrator = db.GetService<IMigrator>();
        var sql = migrator.GenerateScript("20261206110000_ExpandErpDecimalPrecision", "20261206140000_UseCashierEntityForBalance");
        Assert.Contains("unresolved or ambiguous source ownership", sql);
        Assert.Contains("financial totals changed", sql);
        Assert.Contains("FK_Accountancies_Cashiers_CashierId", sql);
        Assert.DoesNotContain("DROP TABLE", sql);
    }

    public class LedgerProxy : DispatchProxy
    {
        public Accountancy? Entry { get; set; }
        public decimal Paid { get; set; }
        public int Insertions { get; private set; }

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            switch (method?.Name)
            {
                case "GetDebitAsync":
                case "GetCashCreditAsync": return Task.FromResult(Entry);
                case "GetPaidAmountAsync": return Task.FromResult(Paid);
                case "GetCashierUserIdAsync": return Task.FromResult<Guid?>(Guid.NewGuid());
                case "AddDebit":
                case "AddCredit": Entry = (Accountancy)args![0]!; Insertions++; return null;
                case "RemoveCredit": Entry = null; return null;
                default: throw new NotSupportedException(method?.Name);
            }
        }
    }

    private sealed class TestDates : IApplicationDates
    {
        public DateTime? ParsePersian(string? value) => DateTime.Today;
        public string PersianNow() => "1405/09/15 12:00";
        public string PersianToday() => "1405/09/15";
        public string Elapsed(DateTime value) => "";
    }
}
