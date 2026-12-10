using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using CRM.Core.Domain;
using CRM.Core.Domain.AccessCatalog.Repositories;
using Microsoft.Extensions.Configuration;
using System.Threading;
using CRM.Core.Domain.Accountancies.Enum;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.Core.Domain.Customers.Entities;
using CRM.Core.Domain.Customers.Enum;
using CRM.Core.Domain.Emails.Entities;
using CRM.Core.Domain.Factors;
using CRM.Core.Domain.Factors.Enum;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.PreFactors.Enum;
using CRM.Core.Domain.PreFactors.Rules;
using CRM.Core.Domain.Reports.Enum;
using CRM.Core.Domain.RequestAmounts.Enums;
using CRM.Core.Domain.RequestAmounts.Repositories;
using CRM.Core.Domain.SystemWarnings.Entities;
using CRM.Core.Domain.Supplies.Rules;
using CRM.Core.Domain.SystemWarnings.Enums;
using CRM.Core.Domain.Transfers.Entities;
using FactorEntity = CRM.Core.Domain.Factors.Entities.Factor;
using CRM.EndPoint.FrontEnd.Models.Cartable;
using CRM.EndPoint.FrontEnd.Security;
using CRM.EndPoint.FrontEnd.Services.Extensions;
using CRM.EndPoint.FrontEnd.Services.SetInterval;
using CRM.Infrastructures.Sql;
using CRM.Infrastructures.Sql.Accountancies.QueryExtensions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;


namespace CRM.EndPoint.FrontEnd.Services {
    public class Service : Controller {
        private readonly CRMContextDb db;
        private readonly IAccessSubject accessSubject;
        private readonly UserManager<AppUser> userManager;
        private readonly TimedHostedService hostService;
        private readonly DateTimeServices dtService;
        private readonly DocumentAccessPolicy documentAccess;
        private readonly IRequestAmountRepository requestAmounts;

        public Service(CRMContextDb db, UserManager<AppUser> userManager, TimedHostedService hostService, DateTimeServices dtService, IAccessSubject accessSubject, DocumentAccessPolicy documentAccess, IRequestAmountRepository requestAmounts)
        {
            this.db = db;
            this.userManager = userManager;
            this.hostService = hostService;
            this.dtService = dtService;
            this.accessSubject = accessSubject;
            this.documentAccess = documentAccess;
            this.requestAmounts = requestAmounts;
        }


        public async Task AddEmail(string title, string message, AppUser fromUser, string toUserId, string toUserName, EntityTypeEnum? entityName,
            Guid? entityId)
        {
            var newEmail = new Email {
                Title = title,
                Message = message,
                FromId = Guid.Parse(fromUser?.Id),
                FromName = fromUser?.FullName,
                ToId = Guid.Parse(toUserId),
                ToName = toUserName,
                EntityId = entityId,
                EntityName = entityName?.ToString(),
                UserCreator = fromUser?.FullName,
                UserCreatorID = fromUser?.Id
            };

            db.Emails.Add(newEmail);
        }


        public async Task<IQueryable<Email>> VisibleNotificationEmailsAsync(IQueryable<Email> emails, CancellationToken ct)
        {
            var customers = await documentAccess.ApplyAsync(db.Customers.AsNoTracking(), "View", ct);
            var preFactors = (await documentAccess.ApplyAsync(db.PreFactors.AsNoTracking(), "View", ct))
                .Where(row => !row.CustomerId.HasValue || customers.Any(customer => customer.Id == row.CustomerId.Value));
            var factors = (await documentAccess.ApplyAsync(db.Factors.AsNoTracking(), "View", ct))
                .Where(row => (!row.CustomerId.HasValue || customers.Any(customer => customer.Id == row.CustomerId.Value)) &&
                    (row.PfactorID == Guid.Empty || preFactors.Any(parent => parent.Id == row.PfactorID)));
            var accountancies = (await documentAccess.ApplyAsync(db.Accountancies.AsNoTracking(), "View", ct))
                .Where(row => (!row.CustomerId.HasValue || customers.Any(customer => customer.Id == row.CustomerId.Value)) &&
                    (!row.pfid.HasValue || preFactors.Any(parent => parent.Id == row.pfid.Value)));
            return emails.Where(email => (email.EntityName != "Factor" || factors.Any(row => row.Id == email.EntityId)) &&
                (email.EntityName != "Accountancy" || accountancies.Any(row => row.Id == email.EntityId)));
        }

        [NonAction]
        public async Task<int> GetEmailsNotSeenCount(Guid userId)
        {
            if (!accessSubject.IsAuthenticated || !Guid.TryParse(accessSubject.UserId, out var currentUserId) || currentUserId != userId ||
                !await documentAccess.HasAsync("Email", "View", CancellationToken.None)) return 0;
            var emails = await VisibleNotificationEmailsAsync(db.Emails.AsNoTracking(), CancellationToken.None);
            var emailsCount = await emails.CountAsync(e => !e.IsDeleted && e.ToId == userId && !e.Seen);
            return emailsCount;
        }


        public async Task UpdateChildEntityDeal(Guid? dealId, Customer customer, string dealCustomerName = "", string dealMobileNumber = "")
        {
            var pFactors = await db.PreFactors.Where(f => f.DealId == dealId).ToListAsync();
            foreach (var p in pFactors)
            {
                p.CustomerId = customer?.Id;
                p.CustomerCode = customer?.CustomerCode;
                p.Customer = customer?.CompanyName;
                p.AgentName = customer != null ? customer.AgentName : dealCustomerName;
                p.Cus_Mobile = customer != null ? customer.Mobile : dealMobileNumber;
            }

            var factors = await db.Factors.Where(f => f.DealId == dealId).ToListAsync();
            foreach (var f in factors)
            {
                f.CustomerId = customer?.Id;
                f.CustomerCode = customer?.CustomerCode;
                f.Customer = customer?.CompanyName;
                f.AgentName = customer != null ? customer.AgentName : dealCustomerName;
                f.Cus_Mobile = customer != null ? customer.Mobile : dealMobileNumber;
            }

            var reports = await db.Reports.Where(f => f.DealId == dealId).ToListAsync();
            foreach (var f in reports)
            {
                f.CustomerId = customer?.Id;
                f.CustomerCode = customer?.CustomerCode;
                if (customer != null)
                {
                    f.CustomerTxt = $"{customer.CompanyName ?? ""} {customer.AgentName ?? ""}".Trim() + "(کد مشتری " + customer.CustomerCode + ")";
                    f.RepTel = customer.Mobile;
                } else
                {
                    f.CustomerTxt = dealCustomerName;
                    f.RepTel = dealMobileNumber;
                }
            }

            var ordersHeads = await db.OrderHeads.Where(f => f.DealId == dealId).ToListAsync();
            foreach (var f in ordersHeads)
            {
                f.Customer = customer?.Id;
                f.CustomerCode = customer?.CustomerCode;
                f.CustomerTxt = customer != null ? $"{customer.CompanyName ?? ""} {customer.AgentName ?? ""}".Trim() : dealCustomerName;
            }

            var acc = await db.Accountancies.Where(f => f.DealId == dealId).ToListAsync();
            foreach (var f in acc)
            {
                f.CustomerId = customer?.Id;
                f.CustomerCode = customer?.CustomerCode;
                f.CustomerName = customer != null ? $"{customer.CompanyName ?? ""} {customer.AgentName ?? ""}".Trim() : dealCustomerName;
            }
        }

        public async Task<CartableCountObjVModel> GetCartableCountObj(AppUser user, CancellationToken ct = default)
        {
            var countObj = new CartableCountObjVModel();
            var permissions = await documentAccess.GetCartableAccessAsync(ct);
            if (!permissions.CanOpen) return countObj;

            // The pending stages are mutually exclusive. Concatenate ID projections
            // and count on SQL Server once, without loading rows or weakening any grant.
            if (permissions.PreFactor && (permissions.CanApprovePreFactorSales ||
                permissions.CanApprovePreFactorSupply || permissions.CanApprovePreFactorFinancial))
            {
                var pf = await documentAccess.PreFactorsAsync(db.PreFactors.AsNoTracking(), "View", ct);
                IQueryable<Guid> pending = null;
                void Add(IQueryable<PreFactor> rows)
                {
                    var ids = rows.Select(row => row.Id);
                    pending = pending == null ? ids : pending.Concat(ids);
                }

                if (permissions.CanApprovePreFactorSales)
                    Add((await documentAccess.PreFactorsAsync(pf, "ApproveSales", ct)).Where(f => f.Pftype == (int)PreFactorEnum.در_انتظار_تایید_مدیر_فروش));
                if (permissions.CanApprovePreFactorSupply)
                    Add((await documentAccess.PreFactorsAsync(pf, "ApproveTamin", ct)).Where(f => f.Pftype == (int)PreFactorEnum.در_انتظار_تایید_مسئول_تامین));
                if (permissions.CanApprovePreFactorFinancial)
                    Add((await documentAccess.PreFactorsAsync(pf, "ApproveFinancial", ct)).Where(f => f.Pftype == (int)PreFactorEnum.در_انتظار_تایید_مالی && f.AcceptedFinancial != true));
                countObj.PreFactorCount = pending == null ? 0 : await pending.CountAsync(ct);
            }

            if (permissions.Invoice)
            {
                var accPf = await documentAccess.ApplyAsync(db.Accountancies.AsNoTracking().ForPreFactor(), "View", ct);
                countObj.InvoiceCount = await accPf.CountAsync(a => a.Status == AccStatusEnum.در_دست_تایید || a.Status == AccStatusEnum.ثبت_اولیه, ct);
            }
            if (permissions.RequestAmount)
                countObj.RequestAmountCount = await requestAmounts.GetPendingCartableCountAsync(ct);
            if (permissions.CanApproveTransfer)
            {
                var transfers = await documentAccess.ApplyAsync(db.Transfers.AsNoTracking(), "View", ct);
                countObj.TransferCount = await (await documentAccess.ApplyAsync(transfers, "Approve", ct))
                    .CountAsync(f => f.Status == TransferStatusEnum.در_دست_تایید, ct);
            }

            return countObj;
        }


        public async Task<FinancialStepEnum> GetFinancialStep(PreFactor pf)
        {
            var accList = await db.Accountancies.AsNoTracking().ForPreFactor(pf.Id).ToArrayAsync();

            var mdAcc = accList.Where(f => f.PayType == PayTypeEnum.اعتباری || f.PayType == PayTypeEnum.تهاتری).ToArray();
            var financialAcc = accList.Where(f => f.PayType == PayTypeEnum.نقدی || f.PayType == PayTypeEnum.چکی).ToArray();


            bool waitingMd =
                mdAcc.Any()
                && (mdAcc.Any(f => f.Status != AccStatusEnum.تایید_شده) || pf.AcceptedManagingDirector != true);

            bool waitingFinancial =
                financialAcc.Any()
                && (financialAcc.Any(f => f.Status != AccStatusEnum.تایید_شده) || pf.AcceptedFinancial != true);

            if (waitingMd && waitingFinancial)
                return FinancialStepEnum.در_انتظار_تایید_مالی_و_مدیرعامل;

            if (waitingMd)
                return FinancialStepEnum.در_انتظار_تایید_مدیرعامل;

            if (waitingFinancial)
                return FinancialStepEnum.در_انتظار_تایید_مالی;

            if (mdAcc.Any() && financialAcc.Any())
                return FinancialStepEnum.در_انتظار_تایید_مالی_و_مدیرعامل;

            if (mdAcc.Any())
                return FinancialStepEnum.در_انتظار_تایید_مدیرعامل;

            return FinancialStepEnum.در_انتظار_تایید_مالی;
        }

        public async Task<object> getDetailAmountFactor(Guid? cusId, Guid? pfid)
        {
            var ct = ControllerContext.HttpContext?.RequestAborted ?? CancellationToken.None;
            var factors = db.Factors.AsNoTracking().Where(f => f.CustomerId == cusId);
            if (pfid.HasValue) factors = factors.Where(f => f.PfactorID == pfid);
            var factorIds = factors.Select(f => f.Id);
            var totals = await db.Accountancies.AsNoTracking()
                .Where(row => row.fid.HasValue && factorIds.Contains(row.fid.Value))
                .GroupBy(_ => 1)
                .Select(group => new
                {
                    Debit = group.Sum(row => row.AccType == AcEnum.بدهکاری ? row.debit ?? 0m : 0m),
                    Credit = group.Sum(row => row.AccType == AcEnum.واریزی ? row.credit ?? 0m : 0m),
                    // The former nullable addition propagated an unknown receipt amount.
                    HasUnknownCredit = group.Any(row => row.AccType == AcEnum.واریزی && row.credit == null)
                }).SingleOrDefaultAsync(ct);
            decimal? FacAmount = totals?.Debit ?? 0m;
            decimal? FacPayment = totals?.HasUnknownCredit == true ? null : totals?.Credit ?? 0m;
            decimal? Remained = FacAmount - FacPayment;
            return new { Remained, FacAmount, FacPayment };
        }


        public static T UpdatePaymentAmount<T>(T model, int taxPercent, bool taxAfterDiscount = false) where T : class
        {
            if (model is FactorEntity factor)
            {
                var items = factor.FactorItems.Where(x => !x.IsDeleted);

                var isOfficial = factor.OfficialType == 1;

                decimal sumTotalAmount = 0;
                decimal totalDiscount = 0;
                decimal totalTax = 0;
                decimal paymentAmount = 0;

                foreach (var item in items)
                {
                    if (!SupplyAllocationRules.TryParseSalesWeight(item.WeightCount, out var weightCount)
                        || !SupplyAllocationRules.IsValidWeight(weightCount))
                        throw new InvalidOperationException("مقدار قلم باید مثبت و حداکثر چهار رقم اعشار داشته باشد.");

                    // مبلغ قبل از تخفیف و مالیات
                    var amountBeforeDiscount = InvoiceAmounts.Gross(weightCount, item.UnitAmount);

                    // تخفیف آیتم
                    item.Discount = Math.Min(Math.Max(0, Math.Round(item.Discount)), amountBeforeDiscount);

                    // مبلغ بعد از تخفیف
                    var amountAfterDiscount = Math.Max(0, amountBeforeDiscount - item.Discount);

                    // مالیات آیتم
                    if (isOfficial)
                    {
                        item.TaxAmount = InvoiceAmounts.Tax(amountBeforeDiscount, item.Discount, taxPercent, taxAfterDiscount);
                    } else
                    {
                        item.TaxAmount = 0;
                    }

                    // مبلغ نهایی آیتم = بعد از تخفیف + مالیات
                    item.TotalAmount = Math.Max(0, amountAfterDiscount + item.TaxAmount);

                    sumTotalAmount += amountBeforeDiscount;
                    totalDiscount += item.Discount;
                    totalTax += item.TaxAmount;
                    paymentAmount += item.TotalAmount;
                }

                factor.SumTotalAmount = Math.Round(sumTotalAmount);
                factor.Discount = Math.Round(totalDiscount);
                factor.PercentTax = isOfficial ? taxPercent : 0;
                factor.TotalTax = Math.Round(totalTax);
                factor.PaymentAmount = Math.Round(paymentAmount);
            } else if (model is PreFactor preFactor)
            {
                PreFactorAmounts.Recalculate(preFactor, taxPercent, taxAfterDiscount);
            }

            return model;
        }

        public static string GetTypeTxtPfactor(int type)
        {
            return Enum.GetName(typeof(PreFactorEnum), type)?.Replace("_", " ") ?? "";
        }


        public static string getTypetxtPayType(int type)
        {
            var s = Enum.GetValues(typeof(PayTypeEnum))
                .Cast<PayTypeEnum>().FirstOrDefault(f => (int)f == type).ToString().Replace("_", " ");
            return s;
        }

        public static string getTypetxtInvoiceType(int type)
        {
            var s = Enum.GetValues(typeof(InvoiceTypeEnum))
                .Cast<InvoiceTypeEnum>().FirstOrDefault(f => (int)f == type).ToString().Replace("_", " ");
            return s;
        }

        public static string getTypetxtReportType(int type)
        {
            var s = Enum.GetValues(typeof(ReportTypeEnum))
                .Cast<ReportTypeEnum>().FirstOrDefault(f => (int)f == type).ToString().Replace("_", " ");
            return s;
        }

        public static string GetTypeTxtRoleType(int type)
        {
            var s = Enum.GetValues<RoleTypeEnum>()
                .FirstOrDefault(f => (int)f == type).ToString().Replace("_", " ");
            return s;
        }


        public async Task<bool> IsCustomerExport(Guid? customerId)
        {
            var isExport = await db.Factors.AsNoTracking().AnyAsync(f => f.CustomerId == customerId && f.Export == true);

            return isExport;
        }

        public async Task<bool> IsCustomerActive(Guid? customerId)
        {
            var isActive = await db.Factors.AsNoTracking().AnyAsync(f => f.CustomerId == customerId && f.status == FactorStatus.تایید_شده);

            return isActive;
        }

        public async Task AddWarning(Guid entityId, EntityTypeEnum entityType, WarningTypeEnum warningType, string comment = null)
        {
            var warning = await db.SystemWarnings.FirstOrDefaultAsync(x => x.EntityId == entityId && x.WarningType == warningType);

            if (warning != null)
            {
                warning.CommentText = comment;
                warning.ModifyDate = DateTime.Now;
                warning.ModifyDateTxt = dtService.GetDateTimePersian(warning.ModifyDate.Value);
                return;
            }


            string message = null;
            switch (warningType)
            {
                case WarningTypeEnum.مغایرت_مبلغ_فاکتور_با_فاکتور_سپیدار:
                    var serialConflict = await db.Factors.AsNoTracking().Where(f => f.Id == entityId).Select(f => f.SerialNumber)
                        .FirstOrDefaultAsync();
                    message = "مبلغ ثبت شده در فاکتور شماره " + serialConflict + " با فاکتور سپیدار آن مطابقت ندارند.";
                    break;

                case WarningTypeEnum.عدم_ارسال_پیامک_کنترل_کیفیت:

                    var serialQc = await db.Factors.AsNoTracking().Where(f => f.Id == entityId).Select(f => new {
                        f.SerialNumber,
                        f.CustomerCode
                    }).FirstOrDefaultAsync();

                    message = $"پیامک کنترل کیفیت برای فاکتور {serialQc.SerialNumber} (کد مشتری {serialQc.CustomerCode}) ارسال نشد.";

                    break;
            }

            db.SystemWarnings.Add(new SystemWarning {
                Message = message,
                CommentText = comment,
                EntityType = entityType,
                EntityTypeTxt = entityType.ToString(),
                EntityId = entityId,
                WarningType = warningType,
                WarningTypeTxt = warningType.ToString().Replace("_", " "),
            });
        }

        private async Task<IQueryable<SystemWarning>> VisibleWarningsAsync(ClaimsPrincipal user, CancellationToken ct)
        {
            var query = db.SystemWarnings.AsNoTracking().Where(w => !w.IsDeleted);

            if (!await documentAccess.HasAsync("SystemWarning", "View", ct) ||
                !documentAccess.IsEnforced("Factor")) return query.Where(w => false);
            var factors = await documentAccess.FactorsAsync(db.Factors.AsNoTracking(), "View", ct);
            var canQualityWarnings = await documentAccess.HasAsync("SystemWarning", "ViewQualityControl", ct);
            return query.Where(w => w.EntityType == EntityTypeEnum.Factor && factors.Any(f => f.Id == w.EntityId) &&
                (w.WarningType == WarningTypeEnum.مغایرت_مبلغ_فاکتور_با_فاکتور_سپیدار ||
                (canQualityWarnings && w.WarningType == WarningTypeEnum.عدم_ارسال_پیامک_کنترل_کیفیت)));
        }

        public async Task<bool> CanReadWarningAsync(SystemWarning warning, ClaimsPrincipal user, CancellationToken ct) =>
            await (await VisibleWarningsAsync(user, ct)).AnyAsync(w => w.Id == warning.Id, ct);

        public async Task<List<SystemWarning>> GetAllWarnings(ClaimsPrincipal user, bool isRefresh = false)
        {
            var ct = CancellationToken.None;
            if (documentAccess.IsEnforced("SystemWarning") && !await documentAccess.HasAsync("SystemWarning", "View", ct))
                return [];
            if (isRefresh && (!documentAccess.IsEnforced("SystemWarning") ||
                (await documentAccess.HasAsync("SystemWarning", "Refresh", ct) &&
                documentAccess.IsEnforced("Factor") && await documentAccess.HasAsync("Factor", "View", ct))))
                await hostService.CompareSepidarCrmFactors();

            var query = await VisibleWarningsAsync(user, ct);
            return await query.OrderByDescending(w => w.CreateDate).ToListAsync(ct);
        }
    }
}
