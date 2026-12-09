using CRM.Core.Domain.Payments.Entities;
using CRM.Core.Domain.RequestAmounts.Entities;
using CRM.Infrastructures.Sql;
using CRM.Infrastructures.Sql.RequestAmounts.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CRM.CashierBalance.Tests;

public class RequestAmountPaymentTrackingTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void EditingPaymentReusesTrackedJunctions(int count)
    {
        using var db = new CRMContextDb(new DbContextOptionsBuilder<CRMContextDb>()
            .UseSqlServer("Server=unused;Database=model_only").Options);
        var repo = new RequestAmountRepository(db, null!);
        var id = Guid.NewGuid();
        var originalDate = new DateTime(2026, 12, 1);
        var current = new Payment
        {
            Id = id, PaymentNumber = 42, UserCreatorID = "creator", CreateDate = originalDate,
            Amount = 100m * count,
            RequestAmountPayments = Enumerable.Range(0, count).Select(_ => new RequestAmountPayment
            {
                PaymentId = id, RequestAmountId = Guid.NewGuid(), Amount = 100m, CreateDate = originalDate
            }).ToList()
        };
        db.Attach(current);
        var links = current.RequestAmountPayments.ToArray();
        var input = new Payment
        {
            Id = id, PaymentNumber = 99, UserCreatorID = "different", Amount = 150m * count,
            RequestAmountPayments = links.Select(x => new RequestAmountPayment
            {
                PaymentId = x.PaymentId, RequestAmountId = x.RequestAmountId, Amount = 150m
            }).ToList()
        };

        repo.ApplyPayment(current, input);
        db.ChangeTracker.DetectChanges();

        Assert.Equal(42, current.PaymentNumber);
        Assert.Equal("creator", current.UserCreatorID);
        Assert.Equal(originalDate, current.CreateDate);
        Assert.Equal(150m * count, current.Amount);
        Assert.Single(db.ChangeTracker.Entries<Payment>());
        Assert.Equal(count, db.ChangeTracker.Entries<RequestAmountPayment>().Count());
        foreach (var link in links)
        {
            Assert.Same(link, current.RequestAmountPayments.Single(x => x.RequestAmountId == link.RequestAmountId));
            Assert.Equal(150m, link.Amount);
            Assert.Equal(originalDate, link.CreateDate);
            Assert.Equal(EntityState.Modified, db.Entry(link).State);
        }

        input.RequestAmountPayments[0].RequestAmountId = Guid.NewGuid();
        Assert.Throws<InvalidOperationException>(() => repo.ApplyPayment(current, input));
    }
}
