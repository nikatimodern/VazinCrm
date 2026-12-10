using CRM.Core.Domain;
using CRM.EndPoint.FrontEnd.Security;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Accountancies.Enum;
using CRM.Core.Domain.Accountancies.Repositories;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.Core.Domain.ASettings.Entities;
using CRM.Core.Domain.Attachments.Entities;
using CRM.Core.Domain.Attachments.Enum;
using CRM.Core.Domain.Customers.Entities;
using CRM.Core.Domain.Customers.Enum;
using CRM.Core.Domain.Deals.Entities;
using CRM.Core.Domain.Factors.Entities;
using CRM.Core.Domain.Factors.Enum;
using CRM.Core.Domain.Factors.Repositories;
using CRM.Core.Domain.LogSystems.Entities;
using CRM.Core.Domain.Orders.Enums;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.PreFactors.Enum;
using CRM.Core.Domain.PreFactors.Repositories;
using CRM.Core.Domain.PreFactors.Rules;
using CRM.EndPoint.FrontEnd.Models;
using CRM.EndPoint.FrontEnd.Models.Factor;
using CRM.EndPoint.FrontEnd.Services;
using CRM.EndPoint.FrontEnd.Services.Cartables;
using CRM.EndPoint.FrontEnd.Services.SaveChangeCustom;
using CRM.EndPoint.FrontEnd.Services.SignalR;
using CRM.Infrastructures.Sql;
using Generics.Infrastructures.Sql;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.BaseItems.Enums;
using CRM.Core.Domain.Deals.Enums;
using CRM.Core.Domain.ExternalSoftwares.Entites;
using CRM.Core.Domain.ExternalSoftwares.Enums;
using CRM.Core.Domain.Sepidar.Invoices.Entities;
using CRM.Core.Domain.Sepidar.Invoices.Models;
using CRM.Core.Domain.Sepidar.Parties.Entities;
using CRM.Core.Domain.Sepidar.Quotations.Entites;
using CRM.Core.Domain.Sepidar.Invoices.Repositories;
using CRM.Infrastructures.Sql.Sepidar.Invoices.Repositories;
using CRM.Core.Domain.Sms.Enums;
using CRM.Core.Domain.Supplies.Enums;
using CRM.Core.Domain.SystemWarnings.Enums;
using CRM.EndPoint.FrontEnd.IServices.DocumentRender;
using CRM.EndPoint.FrontEnd.IServices.PushNotification;
using CRM.EndPoint.FrontEnd.IServices.Sms;
using CRM.EndPoint.FrontEnd.Models.Accountancy;
using CRM.EndPoint.FrontEnd.Models.DocumentRender;
using CRM.EndPoint.FrontEnd.Models.ExternalSoftwares;
using CRM.EndPoint.FrontEnd.Models.PreFactors;
using CRM.EndPoint.FrontEnd.Models.PushNotification;
using CRM.EndPoint.FrontEnd.Models.Sepidar;
using CRM.EndPoint.FrontEnd.Models.Sms;
using CRM.EndPoint.FrontEnd.Services.Carizo;
using CRM.EndPoint.FrontEnd.Services.Extensions;
using CRM.EndPoint.FrontEnd.Services.LogSystem;
using CRM.EndPoint.FrontEnd.Services.SepidarServices;
using CRM.Infrastructures.Sql.Accountancies.QueryExtensions;
using Microsoft.Playwright;

using static CRM.Core.Domain.ExternalSoftwares.ExternalSoftwareIds;

namespace CRM.EndPoint.FrontEnd.Controllers {
    public partial class FactorController : Controller {
        private readonly Service genService;
        private readonly FileSaver fileSaver;
        private readonly DateTimeServices dtService;
        private readonly CRMContextDb db;
        private readonly UserContextDb udb;
        private readonly IHubContext<TaskHub> hub;
        private readonly LogSystemService _logSystemService;
        private readonly IPushQueue pushQueue;
        private readonly ISmsQueue smsQueue;
        private readonly IDocumentRenderService documentRender;
        private readonly ILogger<FactorController> logger;
        private readonly PreFactorService preFactorService;
        private readonly CrmSaveCahngeAsync crmSaveCahngeAsync;
        private readonly TaskServices ts;
        private readonly Sepidar1Service sepidar1Service;
        private readonly Sepidar2Service sepidar2Service;
        private readonly Sepidar1InvoiceExportRepository sepidar1InvoiceExportRepository;
        private readonly Sepidar2InvoiceExportRepository sepidar2InvoiceExportRepository;
        private readonly UserManager<AppUser> userManager;
        private readonly SignInManager<AppUser> signInManager;

        private readonly SepidarUserResolver sepidarUsers;
        private readonly DocumentAccessPolicy documentAccess;

        private static RecordAccessTarget[] PreFactorNotificationSources(PreFactor pf) =>
            pf.CustomerId is Guid customerId ? [new("PreFactor", pf.Id), new("Customer", customerId)] : [new("PreFactor", pf.Id)];

        private async Task NotifyPreFactorAsync(PreFactor pf, string userId, string audience, string eventName, string message, string url)
        {
            var candidates = audience == null ? new[] { userId } :
                (await userManager.GetUsersInRoleAsync(audience)).Select(user => user.Id);
            var recipients = await documentAccess.AllowedRecipientsAsync(candidates, PreFactorNotificationSources(pf), AccessCt);
            if (recipients.Count != 0) await hub.Clients.Users(recipients.ToArray()).SendAsync(eventName, message, url, AccessCt);
        }

        private CancellationToken AccessCt => HttpContext.RequestAborted;

        private Task<bool> CanPf(string action, Guid id) => documentAccess.CanAsync("PreFactor", action, id, AccessCt);
        private Task<bool> CanF(string action, Guid id) => documentAccess.CanAsync("Factor", action, id, AccessCt);
        private Task<bool> HasDocument(string entity, string action) => documentAccess.HasAsync(entity, action, AccessCt);

        private Task<bool> CanLinkedDealAsync(Guid id) =>
            documentAccess.CanDealAsync(id, "View", AccessCt);

        private Task<bool> CanLinkedCustomerAsync(Guid id) =>
            documentAccess.CanCustomerAsync(id, "View", AccessCt);

        private IDataProtector PublicPreFactorProtector => HttpContext.RequestServices
            .GetRequiredService<IDataProtectionProvider>().CreateProtector("ERP.PublicPreFactor.v1");

        private string PublicPreFactorToken(Guid id) =>
            PublicPreFactorProtector.Protect(id.ToString("N") + ":" + DateTimeOffset.UtcNow.AddHours(2).ToUnixTimeSeconds());

        private bool ValidPublicPreFactorToken(Guid id, string token)
        {
            if (id == Guid.Empty || string.IsNullOrWhiteSpace(token)) return false;
            try
            {
                var parts = PublicPreFactorProtector.Unprotect(token).Split(':');
                return parts.Length == 2 && parts[0] == id.ToString("N") &&
                    long.TryParse(parts[1], out var expires) && expires >= DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            }
            catch (System.Security.Cryptography.CryptographicException) { return false; }
        }

        private async Task<bool> IsEmployeeSessionAsync()
        {
            var user = await userManager.GetUserAsync(User);
            return user?.IsEmployee == true;
        }

        private async Task<bool> CanExportAnyDocumentAsync()
        {
            foreach (var entity in new[] { "PreFactor", "Factor" })
                foreach (var action in new[] { "ExportExternal", "EditExternal", "SynchronizeExternal" })
                    if (await documentAccess.HasCapabilityAsync(entity, action, AccessCt)) return true;
            return false;
        }

        private async Task<bool> CanWriteAccountancyAsync(Accountancy row)
        {
            if (row == null) return false;
            if (row.BankAccountId.HasValue && !await documentAccess.CanAsync("BankAccount", "View", row.BankAccountId.Value, AccessCt)) return false;
            if (!documentAccess.IsEnforced("Accountancy")) return true;
            if (row.Id == Guid.Empty)
            {
                if (!await documentAccess.HasAsync("Accountancy", "Create", AccessCt)) return false;
                row.IsDeleted = false;
                row.FirstAcc = false;
                row.Vosoled = false;
                row.Accepted = null;
                row.AcceptedUser = null;
                row.AcceptedUserId = null;
                row.Status = AccStatusEnum.ثبت_اولیه;
                row.AccountancyTransfer = null;
                row.Deal = null;
                if (row.ParentId.HasValue && !await documentAccess.CanAsync("Accountancy", "Settle", row.ParentId.Value, AccessCt)) return false;
                if (row.CustomerId.HasValue && !await CanLinkedCustomerAsync(row.CustomerId.Value)) return false;
            }
            else
            {
                var old = await db.Accountancies.AsNoTracking().Include(x => x.Deal)
                    .SingleOrDefaultAsync(x => x.Id == row.Id, AccessCt);
                if (old == null || !await documentAccess.AllowsRowAsync(old, "Edit", AccessCt)) return false;
                row.pfid = old.pfid;
                row.fid = old.fid;
                row.CustomerId = old.CustomerId;
                row.DealId = old.DealId;
                row.InvoiceType = old.InvoiceType;
                row.ParentId = old.ParentId;
                row.AccType = old.AccType;
            }
            return await CanReadInvoiceReferenceAsync(row.pfid, row.fid);
        }

        private async Task<bool> CanReadInvoiceReferenceAsync(Guid? pfId, Guid? factorId)
        {
            if (pfId.HasValue && !await CanPf("View", pfId.Value)) return false;
            if (factorId.HasValue && !await CanF("View", factorId.Value)) return false;
            return true;
        }

        public FactorController(CrmSaveCahngeAsync crmSaveCahngeAsync, TaskServices ts, Sepidar1Service sepidar1Service,
            Sepidar2Service sepidar2Service,
            Sepidar1InvoiceExportRepository sepidar1InvoiceExportRepository,
            Sepidar2InvoiceExportRepository sepidar2InvoiceExportRepository,
            UserManager<AppUser> userManager, SignInManager<AppUser> signInManager, Service GenService,
            FileSaver fileSaver,
            DateTimeServices dtService, CRMContextDb db, UserContextDb Udb,
            IHubContext<TaskHub> hub, LogSystemService logSystemService, IPushQueue pushQueue, ISmsQueue smsQueue,
            IDocumentRenderService documentRender, PreFactorService preFactorService,
            ILogger<FactorController> logger, SepidarUserResolver sepidarUsers, DocumentAccessPolicy documentAccess)
        {
            this.crmSaveCahngeAsync = crmSaveCahngeAsync;
            this.ts = ts;
            this.sepidarUsers = sepidarUsers;
            this.sepidar1Service = sepidar1Service;
            this.sepidar2Service = sepidar2Service;
            this.sepidar1InvoiceExportRepository = sepidar1InvoiceExportRepository;
            this.sepidar2InvoiceExportRepository = sepidar2InvoiceExportRepository;
            this.userManager = userManager;
            this.signInManager = signInManager;
            genService = GenService;
            this.fileSaver = fileSaver;
            this.dtService = dtService;
            this.db = db;
            udb = Udb;
            this.hub = hub;
            _logSystemService = logSystemService;
            this.pushQueue = pushQueue;
            this.smsQueue = smsQueue;
            this.documentRender = documentRender;
            this.logger = logger;
            this.preFactorService = preFactorService;
            this.documentAccess = documentAccess;
        }

        [Authorize(Policy = "NotCustomerOnly")]
        public async Task<IActionResult> Index()
        {
            if (!await documentAccess.HasViewAsync("Factor", AccessCt) &&
                !await documentAccess.HasViewAsync("PreFactor", AccessCt)) return Forbid();
            return View();
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> GetFactorCount(Guid pfid, string desc)
        {
            if (!await CanPf("View", pfid)) return Forbid();
            return Ok(10);
        }

        [NonAction]
        public async Task UpdateAllCustomerSuccess()
        {
            var customers = await db.Customers.ToListAsync();

            foreach (var customer in customers)
            {
                var isActive = await genService.IsCustomerActive(customer.Id);

                customer.Success = isActive;
            }

            await db.SaveChangesAsync();
        }

        [NonAction]
        public async Task UpdateAllCustomerExport()
        {
            var customers = await db.Customers.ToListAsync();

            foreach (var customer in customers)
            {
                var isExport = await genService.IsCustomerExport(customer.Id);

                customer.Export = isExport;
            }

            await db.SaveChangesAsync();
        }

        private const string ExternalFactorStatusLockedMessage = "این فاکتور دارای فاکتور مرتبط در نرم‌افزارهای حسابداری است. ابتدا وضعیت فاکتورهای مرتبط را تعیین تکلیف کنید.";

        private async Task<bool> IsExternalFactorStatusLockedAsync(Guid factorId, CancellationToken ct = default)
        {
            if (!await db.ASettings.AsNoTracking().AnyAsync(x => x.EnforceExternalFactorApproval, ct))
                return false;
            return await db.ExternalMappings.AsNoTracking().AnyAsync(x =>
                x.EntityId == factorId && x.EntityName == nameof(Factor)
                && x.MapType == ExternalMappingTypeEnum.فاکتور, ct);
        }

        [Authorize]
        [HttpGet]
        public async Task<IActionResult> AcceptFactor(Guid id, int type)
        {
            if (type is < 1 or > 3) return BadRequest();
            if (!await CanF(type == 2 ? "Approve" : "Cancel", id)) return Forbid();
            try
            {
                var user = await userManager.GetUserAsync(HttpContext.User);

                if (user == null)
                    return Forbid();
                await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
                var oldFac = await db.Factors.AsNoTracking().Where(f => f.Id == id).FirstOrDefaultAsync();
                var fac = await db.Factors.Where(f => f.Id == id).FirstOrDefaultAsync();

                if (fac == null) return NotFound("فاکتور پیدا نشد.");
                if (type != 2 && await IsExternalFactorStatusLockedAsync(id))
                    return Conflict(ExternalFactorStatusLockedMessage);

                switch (type)
                {
                    case 1:
                        fac.status = FactorStatus.در_دست_تایید;
                        fac.statusTxt = nameof(FactorStatus.در_دست_تایید).Replace("_", " ");
                        break;
                    case 2:
                        // Approval is allowed only after at least one confirmed external invoice mapping.
                        var sentToFinancialSoftware = await db.ExternalMappings.AsNoTracking().AnyAsync(x =>
                            x.EntityId == fac.Id && x.EntityName == nameof(Factor)
                            && x.MapType == ExternalMappingTypeEnum.فاکتور
                            && x.ExEntityId != null && x.ExEntityId != "");
                        if (!sentToFinancialSoftware)
                            return BadRequest("ابتدا فاکتور را به حداقل یک نرم‌افزار مالی ارسال کنید.");

                        fac.status = FactorStatus.تایید_شده;
                        fac.statusTxt = nameof(FactorStatus.تایید_شده).Replace("_", " ");
                        break;
                    case 3:
                        fac.status = FactorStatus.ابطال_شده;
                        fac.statusTxt = nameof(FactorStatus.ابطال_شده).Replace("_", " ");
                        break;
                }

                fac.UserModify = user.FullName;
                fac.UserModifyID = user.Id;
                fac.ModifyDate = DateTime.Now;
                fac.ModifyDateTxt = dtService.GetDateTimePersian();

                await db.SaveChangesAsync();

                if (fac.CustomerId != null)
                {
                    var cus = await db.Customers.Where(f => f.Id == fac.CustomerId).FirstOrDefaultAsync();
                    cus.Success = await genService.IsCustomerActive(fac.CustomerId);
                    cus.Export = await genService.IsCustomerExport(fac.CustomerId);
                }

                var action = fac.status switch {
                    FactorStatus.تایید_شده => LogActionEnum.تایید_و_تغییر_وضعیت,
                    FactorStatus.ابطال_شده => LogActionEnum.رد_و_تغییر_وضعیت,
                    _ => LogActionEnum.تغییر_وضعیت
                };

                await _logSystemService.LogChange(oldFac, fac, action, user);

                await db.SaveChangesAsync();
                await transaction.CommitAsync();
                return Ok();
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
                throw;
            }
        }


        [Authorize]
        [HttpGet]
        public async Task<IActionResult> AcceptSalesAdmin(Guid id)
        {
            if (!await CanPf("ApproveSales", id)) return Forbid();
            if (id == Guid.Empty) return null;

            var user = await userManager.GetUserAsync(HttpContext.User);

            var oldPf = await db.PreFactors.AsNoTracking().Where(f => f.Id == id).FirstOrDefaultAsync();
            var pf = await db.PreFactors.Where(f => f.Id == id).FirstOrDefaultAsync();
            if (pf == null) return NotFound("پیش‌فاکتور یافت نشد.");
            if (!PreFactorWorkflowRules.CanPerform(pf, "ApproveSales")) return Conflict("مرحله پیش‌فاکتور برای این عملیات مجاز نیست.");
            var set = await db.ASettings.FirstOrDefaultAsync();

            if (set.AccountancyRequired == true &&
                !await db.Accountancies.ForPreFactor(id).AnyAsync(f => !f.IsDeleted && f.AccType == AcEnum.واریزی, AccessCt))
                return BadRequest("برای این پیش فاکتور هنوز پرداختی ثبت نشده است!");

            var accS = await db.Accountancies.ForPreFactor(pf.Id).Where(acc => acc.Status != AccStatusEnum.تایید_شده).ToListAsync();
            foreach (var acc in accS)
                acc.Status = AccStatusEnum.در_دست_تایید;

            pf.AcceptedFinancial = null;
            pf.CommentText = null;

            pf.UserModify = user.FullName;
            pf.UserModifyID = user.Id;
            pf.ModifyDate = DateTime.Now;
            pf.ModifyDateTxt = dtService.GetDateTimePersian();

            pf = await preFactorService.AcceptOrRejectPreFactor(pf, 1);

            await _logSystemService.LogChange(oldPf, pf, LogActionEnum.تایید_و_تغییر_وضعیت, user);

            await db.SaveChangesAsync();

            string cusMobile;
            string cusText;

            if (pf.CustomerId != null)
            {
                var cus = await db.Customers.AsNoTracking().Where(f => f.Id == pf.CustomerId).FirstOrDefaultAsync();
                cusMobile = cus.Mobile;
                cusText = $"{cus.CustomerCode} {cus.CompanyName} ({cus.AgentName})".Trim();
            } else
            {
                cusMobile = pf.Cus_Mobile;
                cusText = pf.AgentName;
            }

            //await smsServ.SendAcceptedSalesAdminToCustomer(cusMobile, pf.SerialNumber);
            await smsQueue.QueueAsync(new SmsJob {
                PatternType = SmsPatternType.AcceptedSalesAdminToCustomer,
                Mobile = cusMobile,
                SerialNumber = pf.SerialNumber.ToString(),
            });

            await NotifyPreFactorAsync(pf, pf.UserCreatorID, null, "notifInfo",
                $"پیش‌فاکتور <b>{pf.SerialNumber}</b> برای مشتری {cusText} توسط <b>{user.FullName}</b> تایید شد و در انتظار تایید مالی قرار گرفت",
                $"/Customer/CustomerProfile?Id={pf.CustomerId}");

            pushQueue.Enqueue(new PushQueueItem {

                Sources = PreFactorNotificationSources(pf),
                UserId = pf.UserCreatorID,
                Title = "تایید پیش‌فاکتور",
                Body = $"پیش‌فاکتور {pf.SerialNumber} توسط {user.FullName} تایید شد.",
                Url = $"/Customer/CustomerProfile?Id={pf.CustomerId}",
                Tag = "pf" + pf.SerialNumber
            });

            await NotifyPreFactorAsync(pf, null, "کارشناس مالی", "notifActionRequired",
                $"پیش‌فاکتور <b>{pf.SerialNumber}</b> برای مشتری {cusText} توسط <b>{user.FullName}</b> تایید شد و در کارتابل شما قرار گرفت.",
                CartableLinks.PreFactorsPath);
            pushQueue.Enqueue(new PushQueueItem {
                Sources = PreFactorNotificationSources(pf),
                RoleName = "کارشناس مالی",
                Title = "تایید پیش‌فاکتور",
                Body = $"پیش‌فاکتور {pf.SerialNumber} برای تایید در کارتابل شما قرار گرفت.",
                Url = CartableLinks.PreFactorsPath,
                Tag = "pf" + pf.SerialNumber
            });

            return Ok();
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> NotAcceptSalesAdmin([FromBody] DescriptionIdVModel model)
        {
            if (model == null || string.IsNullOrWhiteSpace(model.Description)) return BadRequest("دلیل عملیات الزامی است.");
            if (!await CanPf("RejectSales", model.Id)) return Forbid();
            try
            {
                var user = await userManager.GetUserAsync(HttpContext.User);
                var oldPf = await db.PreFactors.AsNoTracking().FirstOrDefaultAsync(f => f.Id == model.Id);
                var pf = await db.PreFactors.Include(f => f.CustomerEntity).FirstOrDefaultAsync(f => f.Id == model.Id);
                if (pf == null) return NotFound("پیش‌فاکتور یافت نشد.");
                if (!PreFactorWorkflowRules.CanPerform(pf, "RejectSales")) return Conflict("مرحله پیش‌فاکتور برای این عملیات مجاز نیست.");

                if (user == null) return Unauthorized();
                var attachments = await GetDeletablePreFactorAttachmentsAsync(pf.Id, AccessCt);
                if (attachments == null) return Forbid();

                pf.CommentText = string.IsNullOrWhiteSpace(pf.CommentText)
                    ? model.Description?.Trim()
                    : pf.CommentText + "\n" + model.Description?.Trim();

                pf.ModifyDate = DateTime.Now;
                pf.ModifyDateTxt = dtService.GetDateTimePersian();
                pf.UserModify = user.FullName;
                pf.UserModifyID = user.Id;

                pf.AcceptedFinancial = null;
                if (pf.AcceptedTerms == true) pf.AcceptedTerms = false;
                pf.Accepted = false;
                pf.Signature = null;
                pf.SignatureDes = "";
                MarkWorkflowAttachmentsDeleted(attachments, user);

                pf = await preFactorService.AcceptOrRejectPreFactor(pf, 2);

                await _logSystemService.LogChange(oldPf, pf, LogActionEnum.رد_و_تغییر_وضعیت, user);
                if (!await documentAccess.IsWriteAuthorityCurrentAsync(AccessCt)) return Forbid();
                await db.SaveChangesAsync();
                var cusText = string.IsNullOrWhiteSpace(pf.Customer)
                    ? $"{pf.CustomerCode} ({pf.AgentName})"
                    : $"{pf.CustomerCode} {pf.Customer} ({pf.AgentName})";
                await NotifyPreFactorAsync(pf, pf.UserCreatorID, null, "notifInfo",
                    $"پیش فاکتور <b>{pf.SerialNumber}</b> برای مشتری {cusText} توسط <b>{user.FullName}</b>، <b style='font-size: 15px; color:darkred'>عدم تایید</b> خورد!",
                    $"/Customer/CustomerProfile?Id={pf.CustomerId}"
                );
                pushQueue.Enqueue(new PushQueueItem {
                    Sources = PreFactorNotificationSources(pf),
                    UserId = pf.UserCreatorID,
                    Title = "عدم تایید پیش‌فاکتور",
                    Body = $"پیش فاکتور {pf.SerialNumber} توسط {user.FullName}، عدم تایید خورد!",
                    Url = $"/Customer/CustomerProfile?Id={pf.CustomerId}",
                    Tag = "pf" + pf.SerialNumber
                });
                return Ok();
            }
            catch (Exception)
            {
                return BadRequest();
            }
        }


        [Authorize]
        [HttpGet]
        public async Task<IActionResult> Backward(Guid id)
        {
            if (!await CanPf("RestoreInvalid", id)) return Forbid();
            await using var tran = await db.Database.BeginTransactionAsync();
            var user = await userManager.GetUserAsync(HttpContext.User);

            var set = await db.ASettings.FirstOrDefaultAsync();

            var oldPf = await db.PreFactors.AsNoTracking().Where(f => f.Id == id).FirstOrDefaultAsync();
            var pf = await db.PreFactors.Where(f => f.Id == id).FirstOrDefaultAsync();
            if (pf == null) return NotFound();
            if (!PreFactorWorkflowRules.CanPerform(pf, "RestoreInvalid")) return Conflict("پیش‌فاکتور فاقد اعتبار نیست.");
            if (user == null) return Unauthorized();
            var attachments = await GetDeletablePreFactorAttachmentsAsync(pf.Id, AccessCt);
            if (attachments == null) return Forbid();

            pf.ModifyDate = DateTime.Now;
            pf.ModifyDateTxt = dtService.GetDateTimePersian();
            pf.UserModify = user.FullName;
            pf.UserModifyID = user.Id;

            var targetPftype = set.SmallOffice
                ? (int)PreFactorEnum.در_انتظار_ارسال_به_مشتری
                : (int)PreFactorEnum.در_انتظار_واگذاری_به_مسئول_تامین;
            pf.RecordReturn(targetPftype);
            pf.PrePftype = pf.Pftype;
            pf.Pftype = targetPftype;
            pf.PftypeTxt = Service.GetTypeTxtPfactor(pf.Pftype);

            if (pf.AcceptedTerms == true) pf.AcceptedTerms = false;
            pf.Accepted = false;
            pf.Signature = null;
            pf.SignatureDes = "";
            pf.AcceptedFinancial = null;
            pf.CommentText = null;
            pf.UserTaminId = null;
            pf.UserTaminTxt = null;

            /*if (pf.ValidityDateMiladi < dtService.GetDateMiladi())
            {
                pf.ValidityDateMiladi = dtService.GetDateMiladi();
                pf.ValidityDade = dtService.GetDatePersian();
            }*/

            MarkWorkflowAttachmentsDeleted(attachments, user);

            /*var accS = await db.Accountancies.Where(f =>
                f.pfid == pf.Id &&
                ((f.InvoiceType == InvoiceTypeEnum.پیش_فاکتور && f.AccType != AcEnum.بدهکاری) || f.InvoiceType == InvoiceTypeEnum.فاکتور)
            ).ToListAsync();
            if (accS.Count != 0)
            {
                foreach (var item in accS)
                {
                    item.IsDeleted = true;
                }
            }*/

            await _logSystemService.LogChange(oldPf, pf, LogActionEnum.تغییر_وضعیت, user);
            if (!await documentAccess.IsWriteAuthorityCurrentAsync(AccessCt)) return Forbid();
            await db.SaveChangesAsync();
            await tran.CommitAsync();
            return Ok();
        }


        [Authorize]
        [HttpGet]
        public async Task<IActionResult> GetFactor(Guid id)
        {
            if (!await CanF("View", id)) return Forbid();
            var data = await db.Factors
                .Include(f => f.FactorItems)
                .Include(f => f.Descriptions)
                .Where(f => f.Id == id).FirstOrDefaultAsync();
            return Ok(data);
        }

        [Authorize]
        [HttpGet]
        public async Task<IActionResult> GetPartialAllItemFactor(Guid pfId)
        {
            if (!await CanPf("View", pfId)) return Forbid();
            var pFac = await db.PreFactors.Include(f => f.PreFactorItems)
                .Where(f => f.Id == pfId)
                .FirstOrDefaultAsync();

            var Fac = await (await documentAccess.FactorsAsync(db.Factors
                .Include(f => f.FactorItems)
                .Where(f => f.PfactorID == pfId && f.status == FactorStatus.تایید_شده), "View", AccessCt))
                .ToListAsync(AccessCt);

            var model = new List<AllItemsViewModel>();

            foreach (var item in pFac.PreFactorItems)
            {
                decimal Sum_WeightCount = 0;
                var preFactorWeight = decimal.Parse(item.WeightCount, NumberStyles.Number, CultureInfo.InvariantCulture);
                foreach (var f in Fac)
                {
                    foreach (var fitem in f.FactorItems)
                    {
                        if (fitem.PfItemId == item.Id)
                        {
                            Sum_WeightCount += decimal.Parse(fitem.WeightCount, NumberStyles.Number, CultureInfo.InvariantCulture);
                        }
                    }
                }

                model.Add(new AllItemsViewModel {
                    PfId = pfId,
                    PfItemid = item.Id,
                    Product = item.ProductSmallName + " " + item.Product,
                    PfWeightCount = item.WeightCount + " " + item.UnitTxt,
                    FWeightCount = Sum_WeightCount + " " + item.UnitTxt,
                    Remained = preFactorWeight - Sum_WeightCount + " " + item.UnitTxt,
                    RemainedFlag = preFactorWeight <= Sum_WeightCount
                });
            }

            return PartialView(model);
        }


        [Authorize]
        [HttpGet]
        public async Task<IActionResult> GetPartialAllItemFactorDetail(Guid pfId, Guid pfItemId)
        {
            if (!await CanPf("View", pfId)) return Forbid();
            var factors = await (await documentAccess.FactorsAsync(db.Factors.Include(f => f.FactorItems)
                .Where(f => f.PfactorID == pfId), "View", AccessCt)).ToListAsync(AccessCt);


            IList<AllItemsDetailViewModel> model = new List<AllItemsDetailViewModel>();

            foreach (var f in factors)
            {
                foreach (var FItem in f.FactorItems)
                {
                    if (FItem.PfItemId == pfItemId)
                    {
                        model.Add(new AllItemsDetailViewModel() {
                            facId = f.Id,
                            Product = FItem.ProductSmallName + " " + FItem.Product,
                            FserialNumber = f.SerialNumber,
                            Date = f.Date,
                            FWeightCount = FItem.WeightCount + " " + FItem.UnitTxt,
                            Amount = FItem.TotalAmount
                        });
                    }
                }
            }

            return PartialView(model);
        }


        [Authorize]
        [HttpGet]
        public async Task<IActionResult> GetCustomerPhone(Guid id)
        {
            if (!await CanPf("View", id)) return Forbid();
            if (id == Guid.Empty)
            {
                return BadRequest();
            }

            var pf = await db.PreFactors.Where(f => f.Id == id).FirstOrDefaultAsync();
            if (pf == null) return NotFound("پیش‌فاکتور یافت نشد!");

            string cusMobile;
            if (pf.CustomerId != null)
            {
                var cus = await db.Customers.Where(f => f.Id == pf.CustomerId).FirstOrDefaultAsync();
                cusMobile = cus.Mobile?.Split("\n")[0];
            } else
            {
                cusMobile = pf.Cus_Mobile?.Split("\n")[0];
            }

            return Ok(cusMobile);
        }

        [Authorize]
        [HttpGet]
        public async Task<IActionResult> AcceptTaminExpert(Guid id)
        {
            if (!await CanPf("ApproveTamin", id)) return Forbid();
            if (id == Guid.Empty) return null;

            var user = await userManager.GetUserAsync(HttpContext.User);
            var oldPf = await db.PreFactors.AsNoTracking().Where(f => f.Id == id).FirstOrDefaultAsync();
            var pf = await db.PreFactors.Where(f => f.Id == id).Include(f => f.CustomerEntity).FirstOrDefaultAsync();
            if (pf == null) return NotFound("پیش‌فاکتور یافت نشد.");
            if (!PreFactorWorkflowRules.CanPerform(pf, "ApproveTamin")) return Conflict("مرحله پیش‌فاکتور برای این عملیات مجاز نیست.");

            pf.UserModify = user.FullName;
            pf.UserModifyID = user.Id;
            pf.ModifyDate = DateTime.Now;
            pf.ModifyDateTxt = dtService.GetDateTimePersian();

            pf.CommentText = null;

            pf = await preFactorService.AcceptOrRejectPreFactor(pf, 1);

            await _logSystemService.LogChange(oldPf, pf, LogActionEnum.تایید_و_تغییر_وضعیت, user);
            await db.SaveChangesAsync();

            string cusTxt = pf.CustomerEntity != null
                ? $"{pf.CustomerEntity.CustomerCode} {pf.CustomerEntity.CompanyName} ({pf.CustomerEntity.AgentName})"
                : pf.AgentName;

            await NotifyPreFactorAsync(pf, pf.UserCreatorID, null, "notifInfo",
                $"پیش‌فاکتور <b>{pf.SerialNumber}</b> برای مشتری {cusTxt} توسط <b>{user.FullName}</b> تایید شد",
                pf.CustomerId != null ? $"/Customer/CustomerProfile?Id={pf.CustomerId}" : ""
            );

            pushQueue.Enqueue(new PushQueueItem {

                Sources = PreFactorNotificationSources(pf),
                UserId = pf.UserCreatorID,
                Title = "تایید پیش‌فاکتور",
                Body = $"پیش‌فاکتور {pf.SerialNumber} توسط {user.FullName} تایید شد",
                Url = pf.CustomerId != null ? $"/Customer/CustomerProfile?Id={pf.CustomerId}" : "/Deal/Index",
                Tag = "pf" + pf.SerialNumber
            });
            return Ok(true);
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> NotAcceptTaminExpert([FromBody] DescriptionIdVModel model)
        {
            if (model == null || string.IsNullOrWhiteSpace(model.Description)) return BadRequest("دلیل عملیات الزامی است.");
            if (!await CanPf("RejectTamin", model.Id)) return Forbid();
            try
            {
                await using var tran = await db.Database.BeginTransactionAsync();
                var user = await userManager.GetUserAsync(HttpContext.User);

                var oldPf = await db.PreFactors.AsNoTracking().Where(f => f.Id == model.Id).FirstOrDefaultAsync();
                var pf = await db.PreFactors.Where(f => f.Id == model.Id).Include(f => f.CustomerEntity).FirstOrDefaultAsync();
                if (pf == null) return NotFound("پیش‌فاکتور یافت نشد.");
                if (!PreFactorWorkflowRules.CanPerform(pf, "RejectTamin")) return Conflict("مرحله پیش‌فاکتور برای این عملیات مجاز نیست.");

                /*pf.PrePftype = pf.Pftype;
                pf.Pftype = (int)PreFactorEnum.در_انتظار_واگذاری_به_مسئول_تامین;
                pf.PftypeTxt = Service.GetTypeTxtPfactor(pf.Pftype);*/

                pf.UserTaminId = null;
                pf.UserTaminTxt = null;
                pf.ModifyDate = DateTime.Now;
                pf.ModifyDateTxt = dtService.GetDateTimePersian();
                pf.UserModify = user.FullName;
                pf.UserModifyID = user.Id;
                pf.CommentText = string.IsNullOrWhiteSpace(pf.CommentText)
                    ? model.Description?.Trim()
                    : pf.CommentText + "\n" + model.Description?.Trim();


                /*var accS = await db.Accountancies.Where(f =>
                    f.pfid == pf.Id &&
                    ((f.InvoiceType == InvoiceTypeEnum.پیش_فاکتور && f.AccType != AcEnum.بدهکاری) || f.InvoiceType == InvoiceTypeEnum.فاکتور)
                ).ToListAsync();
                if (accS.Count != 0)
                {
                    foreach (var item in accS)
                        item.IsDeleted = true;
                }*/

                pf = await preFactorService.AcceptOrRejectPreFactor(pf, 2);

                await _logSystemService.LogChange(oldPf, pf, LogActionEnum.رد_و_تغییر_وضعیت, user);

                await db.SaveChangesAsync();
                await tran.CommitAsync();


                var cusTxt = pf.CustomerEntity != null
                    ? $"{pf.CustomerEntity.CustomerCode} {pf.CustomerEntity.CompanyName} ({pf.CustomerEntity.AgentName})"
                    : pf.AgentName;
                await NotifyPreFactorAsync(pf, pf.UserCreatorID, null, "notifInfo",
                    $"پیش فاکتور <b>{pf.SerialNumber}</b> برای مشتری {cusTxt} توسط <b>{user.FullName}</b>، <b style='font-size: 15px; color:darkred'>عدم تایید</b> خورد!",
                    pf.CustomerId != null ? $"/Customer/CustomerProfile?Id={pf.CustomerId}" : ""
                );

                pushQueue.Enqueue(new PushQueueItem {

                    Sources = PreFactorNotificationSources(pf),
                    UserId = pf.UserCreatorID,
                    Title = "عدم تایید پیش‌فاکتور",
                    Body = $"پیش فاکتور {pf.SerialNumber} توسط {user.FullName}، عدم تایید خورد!",
                    Url = pf.CustomerId != null ? $"/Customer/CustomerProfile?Id={pf.CustomerId}" : "/Deal/Index",
                    Tag = "pf" + pf.SerialNumber
                });
                return Ok();
            }
            catch (Exception)
            {
                return BadRequest();
            }
        }

        [Authorize]
        public async Task<IActionResult> RejectTaminExpert(Guid id) // رد تایید
        {
            if (!await CanPf("RejectTamin", id)) return Forbid();
            try
            {
                var user = await userManager.GetUserAsync(HttpContext.User);
                var oldPf = await db.PreFactors.AsNoTracking().Where(f => f.Id == id).FirstOrDefaultAsync();
                var pf = await db.PreFactors.Where(f => f.Id == id).Include(f => f.CustomerEntity).FirstOrDefaultAsync();
                if (pf == null) return NotFound("پیش‌فاکتور یافت نشد.");
                if (!PreFactorWorkflowRules.CanPerform(pf, "UndoTamin")) return Conflict("مرحله پیش‌فاکتور برای این عملیات مجاز نیست.");

                pf.RecordReturn((int)PreFactorEnum.در_انتظار_تایید_مسئول_تامین);
                pf.PrePftype = pf.Pftype;
                pf.Pftype = (int)PreFactorEnum.در_انتظار_تایید_مسئول_تامین;
                pf.PftypeTxt = nameof(PreFactorEnum.در_انتظار_تایید_مسئول_تامین).Replace("_", " ");

                pf.UserModify = user.FullName;
                pf.UserModifyID = user.Id;
                pf.ModifyDate = DateTime.Now;
                pf.ModifyDateTxt = dtService.GetDateTimePersian();

                await _logSystemService.LogChange(oldPf, pf, LogActionEnum.رد_و_تغییر_وضعیت, user);

                await db.SaveChangesAsync();

                await hub.Clients.All.SendAsync("countOfPendingCartable");
                return Ok();
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
                throw;
            }
        }


        [Authorize]
        [HttpGet]
        public async Task<IActionResult> AcceptFinancial(Guid id)
        {
            if (!await CanPf("ApproveFinancial", id)) return Forbid();
            if (id == Guid.Empty) return BadRequest();

            var user = await userManager.GetUserAsync(HttpContext.User);
            var oldPf = await db.PreFactors.AsNoTracking().Where(f => f.Id == id).FirstOrDefaultAsync();
            var pf = await db.PreFactors.Where(f => f.Id == id).FirstOrDefaultAsync();
            if (pf == null) return NotFound("پیش‌فاکتور یافت نشد.");
            if (!PreFactorWorkflowRules.CanPerform(pf, "ApproveFinancial")) return Conflict("مرحله پیش‌فاکتور برای این عملیات مجاز نیست.");

            var statementStatus = await db.Accountancies.ForPreFactor(id).Where(f => !f.IsDeleted)
                .GroupBy(_ => 1).Select(g => new { Count = g.Count(), Approved = g.Count(f => f.Status == AccStatusEnum.تایید_شده) })
                .FirstOrDefaultAsync(AccessCt);
            if (!PreFactorWorkflowRules.AllStatementsApproved(statementStatus?.Count ?? 0, statementStatus?.Approved ?? 0))
                return BadRequest("حداقل یک صورتحساب لازم است و تمام صورتحساب‌ها باید تایید شده باشند.");


            pf.AcceptedFinancial = true;

            pf.CommentText = null;
            pf.UserModify = user.FullName;
            pf.UserModifyID = user.Id;
            pf.ModifyDate = DateTime.Now;
            pf.ModifyDateTxt = dtService.GetDateTimePersian();

            pf = await preFactorService.AcceptOrRejectPreFactor(pf, 1);

            await _logSystemService.LogChange(oldPf, pf, LogActionEnum.تایید_و_تغییر_وضعیت, user);
            await db.SaveChangesAsync();

            var cusText = string.IsNullOrWhiteSpace(pf.Customer)
                ? $"{pf.CustomerCode} ({pf.AgentName})"
                : $"{pf.CustomerCode} {pf.Customer} ({pf.AgentName})";

            await NotifyPreFactorAsync(pf, pf.UserCreatorID, null, "notifInfo",
                $"پیش فاکتور <b>{pf.SerialNumber}</b> برای مشتری {cusText} توسط <b>{user.FullName}</b> تایید شد.",
                $"/Customer/CustomerProfile?Id={pf.CustomerId}");

            pushQueue.Enqueue(new PushQueueItem {

                Sources = PreFactorNotificationSources(pf),
                UserId = pf.UserCreatorID,
                Title = "تایید مالی پیش‌فاکتور",
                Body = $"پیش‌فاکتور {pf.SerialNumber} توسط {user.FullName} تایید شد.",
                Url = $"/Customer/CustomerProfile?Id={pf.CustomerId}",
                Tag = "pf" + pf.SerialNumber
            });

            return Ok();
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> NotAcceptFinancial([FromBody] DescriptionIdVModel model)
        {
            if (model == null || string.IsNullOrWhiteSpace(model.Description)) return BadRequest("دلیل عملیات الزامی است.");
            if (!await CanPf("RejectFinancial", model.Id)) return Forbid();
            try
            {
                var user = await userManager.GetUserAsync(HttpContext.User);
                var oldPf = await db.PreFactors.AsNoTracking().Where(f => f.Id == model.Id).FirstOrDefaultAsync();
                var pf = await db.PreFactors.Where(f => f.Id == model.Id).FirstOrDefaultAsync();
                if (pf == null) return NotFound("پیش‌فاکتور یافت نشد.");
                if (!PreFactorWorkflowRules.CanPerform(pf, "RejectFinancial")) return Conflict("مرحله پیش‌فاکتور برای این عملیات مجاز نیست.");
                pf.AcceptedFinancial = false;

                pf.CommentText = string.IsNullOrWhiteSpace(pf.CommentText)
                    ? model.Description?.Trim()
                    : pf.CommentText + "\n" + model.Description?.Trim();

                pf.UserModify = user.FullName;
                pf.UserModifyID = user.Id;
                pf.ModifyDate = DateTime.Now;
                pf.ModifyDateTxt = dtService.GetDateTimePersian();

                pf = await preFactorService.AcceptOrRejectPreFactor(pf, 2);

                await _logSystemService.LogChange(oldPf, pf, LogActionEnum.رد_و_تغییر_وضعیت, user);
                await db.SaveChangesAsync();

                var cusText = string.IsNullOrWhiteSpace(pf.Customer)
                    ? $"{pf.CustomerCode} ({pf.AgentName})"
                    : $"{pf.CustomerCode} {pf.Customer} ({pf.AgentName})";
                var msg =
                    $"پیش فاکتور <b>{pf.SerialNumber}</b> برای مشتری {cusText} توسط <b>{user.FullName}</b>، <b style='font-size: 15px; color:darkred'>عدم تایید</b> خورد!";

                await NotifyPreFactorAsync(pf, pf.UserCreatorID, null, "notifInfo", msg, CartableLinks.PreFactorsPath);
                await NotifyPreFactorAsync(pf, null, "مدیر فروش", "notifInfo", msg, CartableLinks.PreFactorsPath);

                pushQueue.Enqueue(new PushQueueItem {

                    Sources = PreFactorNotificationSources(pf),
                    UserId = pf.UserCreatorID,
                    Title = "عدم تایید پیش‌فاکتور",
                    Body = $"پیش فاکتور {pf.SerialNumber} توسط {user.FullName}، عدم تایید خورد!",
                    Url = $"/Customer/CustomerProfile?Id={pf.CustomerId}",
                    Tag = "pf" + pf.SerialNumber
                });
                pushQueue.Enqueue(new PushQueueItem {
                    Sources = PreFactorNotificationSources(pf),
                    RoleName = "مدیر فروش",
                    Title = "عدم تایید پیش‌فاکتور",
                    Body = $"پیش فاکتور {pf.SerialNumber} توسط {user.FullName}، عدم تایید خورد!",
                    Url = CartableLinks.PreFactorsPath,
                    Tag = "pf" + pf.SerialNumber
                });
                return Ok();
            }
            catch (Exception)
            {
                return BadRequest();
            }
        }


        [Authorize]
        public async Task<IActionResult> RejectFinancial(Guid id)
        {
            if (!await CanPf("RejectFinancial", id)) return Forbid();
            try
            {
                var user = await userManager.GetUserAsync(HttpContext.User);
                var oldPf = await db.PreFactors.AsNoTracking().Where(f => f.Id == id).FirstOrDefaultAsync();
                var pf = await db.PreFactors.Where(f => f.Id == id).Include(f => f.CustomerEntity).FirstOrDefaultAsync();
                if (pf == null) return NotFound("پیش‌فاکتور یافت نشد.");
                if (!PreFactorWorkflowRules.CanPerform(pf, "UndoFinancial")) return Conflict("مرحله پیش‌فاکتور برای این عملیات مجاز نیست.");

                pf.AcceptedFinancial = null;

                pf.RecordReturn((int)PreFactorEnum.در_انتظار_تایید_مالی);
                pf.PrePftype = pf.Pftype;
                pf.Pftype = (int)PreFactorEnum.در_انتظار_تایید_مالی;
                pf.PftypeTxt = Service.GetTypeTxtPfactor(pf.Pftype);

                pf.UserModify = user.FullName;
                pf.UserModifyID = user.Id;
                pf.ModifyDate = DateTime.Now;
                pf.ModifyDateTxt = dtService.GetDateTimePersian();

                await _logSystemService.LogChange(oldPf, pf, LogActionEnum.رد_و_تغییر_وضعیت, user);

                await db.SaveChangesAsync();

                await hub.Clients.All.SendAsync("countOfPendingCartable");
                return Ok();
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
                throw;
            }
        }


        [Authorize]
        [HttpGet]
        public async Task<IActionResult> PreviewFactorSepidarPrint(int id, Guid? softwareId = null)
        {
            if (!await documentAccess.CanViewExternalInvoicesAsync(AccessCt)) return Forbid();
            try
            {
                //var factor = await db.Factors
                //                    .Include(f => f.FactorItems)
                //                    .Include(f => f.Descriptions)
                //                    .Where(f => f.Id == id).FirstOrDefaultAsync();
                //var customer = await db.Customers.Where(f => f.Id == factor.CustomerId).FirstOrDefaultAsync();

                var service = softwareId.HasValue ? GetSepidarService(softwareId.Value) : sepidar1Service;
                if (service == null) return BadRequest("نرم‌افزار مالی انتخاب‌شده پشتیبانی نمی‌شود.");

                var s1 = await service.GetInvoiceWithItemsAsync(id);

                if (s1 == null) return NotFound();

                s1.ExtraDescription = await service.GetNoteInvoiceAsync(s1.InvoiceId, HttpContext.RequestAborted);

                var myCompany = await db.Companies.Include(f => f.CompanyFiles).FirstOrDefaultAsync();
                SepidarFactorViewModel model = new SepidarFactorViewModel() {
                    invoice = s1,
                    Company = myCompany,
                    Siq = null,
                    Mohr = fileSaver.GetStringImage(myCompany.CompanyFiles.Where(f => f.Filename == "Mohr").FirstOrDefault() == null
                        ? null
                        : myCompany.CompanyFiles.Where(f => f.Filename == "Mohr").FirstOrDefault().file),
                    MohrR = fileSaver.GetStringImage(myCompany.CompanyFiles.Where(f => f.Filename == "MohrR").FirstOrDefault() == null
                        ? null
                        : myCompany.CompanyFiles.Where(f => f.Filename == "MohrR").FirstOrDefault().file),
                    Logo = fileSaver.GetStringImage(myCompany.CompanyFiles.Where(f => f.Filename == "Logo").FirstOrDefault() == null
                        ? null
                        : myCompany.CompanyFiles.Where(f => f.Filename == "Logo").FirstOrDefault().file),
                    priceTxt = TextService.ConvertDecimalToWords(s1.NetPrice)
                };


                return View(model);
            }
            catch
            {
                return BadRequest();
            }
        }


        [Authorize]
        [HttpGet]
        public async Task<IActionResult> PreviewPreFactorSepidarPrint([FromQuery] PreFactorDestinationKey key,
            [FromServices] IPreFactorDestinationRepository repository, CancellationToken ct)
        {
            if (key == null) return BadRequest();
            if (!await CanPf("View", key.SourceId)) return Forbid();
            var row = await db.PreFactors.AsNoTracking().FirstOrDefaultAsync(p => p.Id == key.SourceId, ct);
            if (row == null) return NotFound();
            if (!PreFactorWorkflowRules.CanPreview(row)) return Conflict("پیش‌فاکتور هنوز تایید تامین نشده است.");
            try
            {
                var document = await repository.GetPrintAsync(key, ct);
                return document == null
                    ? NotFound("پیش‌فاکتور در نرم‌افزار مقصد پیدا نشد.")
                    : View(document);
            }
            catch (PreFactorDestinationException ex)
            {
                return Conflict(ex.Message);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError("Sepidar pre-factor print failed ({ErrorType}).", ex.GetType().Name);
                return StatusCode(500, "دریافت پیش‌فاکتور از نرم‌افزار مقصد انجام نشد.");
            }
        }

        [HttpGet]
        public async Task<IActionResult> PreviewFactorPrint(Guid id)
        {
            if (!await CanF("View", id)) return Forbid();
            try
            {
                var factor = await db.Factors
                    .Include(f => f.FactorItems)
                    .Include(f => f.Descriptions)
                    .Where(f => f.Id == id).FirstOrDefaultAsync();

                if (factor == null) return NotFound();

                var customer = await db.Customers.Where(f => f.Id == factor.CustomerId).FirstOrDefaultAsync();
                var myCompany = await db.Companies.Include(f => f.CompanyFiles).FirstOrDefaultAsync();
                PreviewFactorVModel model = new PreviewFactorVModel() {
                    Factor = factor,
                    Company = myCompany,
                    _Customer = customer,
                    Siq = fileSaver.GetStringImage(factor.Signature),
                    Mohr = fileSaver.GetStringImage(myCompany.CompanyFiles.FirstOrDefault(f => f.Filename == "Mohr") == null
                        ? null
                        : myCompany.CompanyFiles.FirstOrDefault(f => f.Filename == "Mohr").file),
                    MohrR = fileSaver.GetStringImage(myCompany.CompanyFiles.FirstOrDefault(f => f.Filename == "MohrR") == null
                        ? null
                        : myCompany.CompanyFiles.FirstOrDefault(f => f.Filename == "MohrR").file),
                    Logo = fileSaver.GetStringImage(myCompany.CompanyFiles.FirstOrDefault(f => f.Filename == "Logo") == null
                        ? null
                        : myCompany.CompanyFiles.FirstOrDefault(f => f.Filename == "Logo").file)
                };
                return View(model);
            }
            catch
            {
                return BadRequest();
            }
        }

        [HttpGet]
        public async Task<IActionResult> PreviewPfactorPrint(Guid id, string publicToken = null)
        {
            if (!await CanPf("View", id) &&
                (await IsEmployeeSessionAsync() || !ValidPublicPreFactorToken(id, publicToken))) return Forbid();
            try
            {
                var pfactor = await db.PreFactors
                    .IgnoreQueryFilters()
                    .Include(f => f.PreFactorItems.Where(f => f.IsDeleted == false))
                    .Include(f => f.Descriptions.Where(f => f.IsDeleted == false))
                    .Where(f => f.Id == id).FirstOrDefaultAsync();


                if (pfactor == null) return NotFound();
                if (!PreFactorWorkflowRules.CanPreview(pfactor)) return Conflict("پیش‌فاکتور هنوز تایید تامین نشده است.");


                var set = await db.ASettings.FirstOrDefaultAsync();
                var myCompany = await db.Companies.Include(f => f.CompanyFiles).FirstOrDefaultAsync();

                pfactor.ReciveAmount = await db.Accountancies
                    .Where(f =>
                        f.pfid == pfactor.Id
                        && f.AccType == AcEnum.واریزی
                        && f.InvoiceType == InvoiceTypeEnum.پیش_فاکتور
                        && (f.PayType != PayTypeEnum.اعتباری && f.PayType != PayTypeEnum.چکی)
                        && f.Status == AccStatusEnum.تایید_شده
                    ).SumAsync(f => f.credit.Value);

                pfactor.SumTotalAmountTax = pfactor.SumTotalAmount + pfactor.TotalTax - pfactor.Discount;
                pfactor.PaymentAmount = pfactor.SumTotalAmountTax - pfactor.ReciveAmount;


                var terms = //pfactor.Accepted &&
                    //pfactor.AcceptedDate >= new DateTime(2026, 7, 11, 11, 0, 0) // تاریخی که شرایط پیش فاکتور قرار گرفته
                    pfactor.AcceptedTerms != null
                        ? await GetBaseDescriptions(BaseDescriptionTypeEnum.PrefactorTerms)
                        : [];


                var model = new PreviewPrePfactorVModel {
                    PreFactor = pfactor,
                    Company = myCompany,
                    TermsPreFactor = terms,
                    _Setting = set,
                    Siq = fileSaver.GetStringImage(pfactor.Signature),
                    Mohr = fileSaver.GetStringImage(myCompany?.CompanyFiles?.FirstOrDefault(f => f.Filename == "Mohr")?.file),
                    MohrR = fileSaver.GetStringImage(myCompany?.CompanyFiles?.FirstOrDefault(f => f.Filename == "MohrR")?.file),
                    Logo = fileSaver.GetStringImage(myCompany?.CompanyFiles?.FirstOrDefault(f => f.Filename == "Logo")?.file),
                };

                return View(model);
            }
            catch
            {
                return null;
            }
        }

        public async Task<IActionResult> DownloadPreFactorPdf(Guid id)
        {
            if (!await CanPf("View", id)) return Forbid();
            var row = await db.PreFactors.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, AccessCt);
            if (row == null) return NotFound();
            if (!PreFactorWorkflowRules.CanPreview(row)) return Conflict("پیش‌فاکتور هنوز تایید تامین نشده است.");
            try
            {
                var url = Url.Action(nameof(PreviewPfactorPrint), "Factor", new { id }, Request.Scheme);
                var pdf = await documentRender.GeneratePdfAsync(Request, url);

                return File(pdf, "application/pdf", "PreFactor.pdf");
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to render pre-factor PDF {PreFactorId}", id);
                return BadRequest();
            }
        }

        public async Task<IActionResult> DownloadPreFactorImage(Guid id)
        {
            if (!await CanPf("View", id)) return Forbid();
            var row = await db.PreFactors.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, AccessCt);
            if (row == null) return NotFound();
            if (!PreFactorWorkflowRules.CanPreview(row)) return Conflict("پیش‌فاکتور هنوز تایید تامین نشده است.");
            try
            {
                var url = Url.Action(nameof(PreviewPfactorPrint), "Factor", new { id }, Request.Scheme);
                var image = await documentRender.GenerateImageAsync(Request, url, new DocumentRenderImageOptions {
                    Viewport = ViewportPresets.A4Portrait,
                    Selectors = ["body.A4"]
                });

                return File(image, "image/png", "PreFactor.png");
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to render pre-factor images {PreFactorId}", id);
                return BadRequest();
            }
        }

        public async Task<IActionResult> DownloadFactorPdf(Guid id)
        {
            if (!await CanF("View", id)) return Forbid();
            try
            {
                var url = Url.Action(nameof(PreviewFactorPrint), "Factor", new { id }, Request.Scheme);
                var pdf = await documentRender.GeneratePdfAsync(Request, url, new PagePdfOptions { Landscape = true });

                return File(pdf, "application/pdf", "Factor.pdf");
            }
            catch (Exception)
            {
                return BadRequest();
            }
        }

        public async Task<IActionResult> DownloadFactorImage(Guid id)
        {
            if (!await CanF("View", id)) return Forbid();
            try
            {
                var url = Url.Action(nameof(PreviewFactorPrint), "Factor", new { id }, Request.Scheme);
                var image = await documentRender.GenerateImageAsync(Request, url, new DocumentRenderImageOptions {
                        Viewport = ViewportPresets.A4Landscape,
                        Selectors = [".sheet"]
                    }
                );

                return File(image, "image/png", "Factor.png");
            }
            catch (Exception)
            {
                return BadRequest();
            }
        }


        //[HttpGet]
        //public async Task<IActionResult> AcceptingSMS(Guid id)
        //{
        //    if (id == Guid.Empty)
        //    {
        //        return null;
        //    }

        //    PreFactor preFactors = await db.PreFactors.Where(f => f.Id == id).FirstOrDefaultAsync();

        //    var model = new UpdateCustomerVModel() {
        //        PreFactor = preFactors,
        //        WorkSenf = null
        //    };
        //    return View(model);
        //}


        private async Task<UpdateCustomerVModel> BuildAcceptingSmsViewModel(PreFactor pf, Customer cus, ASetting setting)
        {
            var workSenf = await db.BaseItems.Where(f => f.TypeCode == BaseItemEnum.صنف).OrderBy(f => f.Title).ToListAsync();
            var bankAccList = await db.BankAccounts.Where(f =>
                f.BankAccountType == BankAccountTypeEnum.شرکت
                && f.OfficialType == pf.OfficialType
                && f.Active
                && f.ShowToCustomer
            ).ToListAsync();

            ViewBag.isLogin = User.Identity?.Name == pf.Cus_Mobile ? 1 : 0;

            if (ViewBag.isLogin == 0)
                await signInManager.SignOutAsync();

            return new UpdateCustomerVModel {
                PreFactor = pf,
                WorkSenf = workSenf,
                Customer = cus,
                BankAccounts = bankAccList,
                Setting = setting
            };
        }

        [AllowAnonymous]
        [Route("{se}")]
        [HttpGet("{se}")]
        public async Task<IActionResult> AcceptingSMS(string se)
        {
            if (string.IsNullOrWhiteSpace(se)) return BadRequest();
            try
            {
                PreFactor pf;
                if (documentAccess.IsEnforced("PreFactor"))
                {
                    // The SMS providers currently send exactly seven hex characters.
                    // Reject arbitrary shorter prefixes and collisions. A full GUID
                    // is also supported for future link formats.
                    if (Guid.TryParse(se, out var fullId))
                        pf = await db.PreFactors.FirstOrDefaultAsync(f => f.Id == fullId, AccessCt);
                    else
                    {
                        if (se.Length != 7 || !se.All(Uri.IsHexDigit)) return NotFound();
                        var matches = await db.PreFactors.Where(f => f.Id.ToString().StartsWith(se.ToLower()))
                            .Take(2).ToListAsync(AccessCt);
                        pf = matches.Count == 1 ? matches[0] : null;
                    }
                }
                else pf = await db.PreFactors.FirstOrDefaultAsync(f => f.Id.ToString().StartsWith(se));
                if (pf == null) return NotFound("پیش‌فاکتور یافت نشد!");
                if (!PreFactorWorkflowRules.CanPreview(pf)) return Conflict("پیش‌فاکتور هنوز تایید تامین نشده است.");
                if (documentAccess.IsEnforced("PreFactor") && await IsEmployeeSessionAsync() &&
                    !await CanPf("View", pf.Id)) return Forbid();
                ViewData["PublicPreFactorToken"] = PublicPreFactorToken(pf.Id);

                var cus = await db.Customers.Where(f => f.Id == pf.CustomerId).FirstOrDefaultAsync();
                var setting = await db.ASettings.AsNoTracking().FirstOrDefaultAsync();

                var model = await BuildAcceptingSmsViewModel(pf, cus, setting);
                ViewData["PreFactorTerms"] = await GetBaseDescriptions(BaseDescriptionTypeEnum.PrefactorTerms);
                return View(model);
            }
            catch
            {
                return BadRequest("خطای سرور");
            }
        }


        [AllowAnonymous]
        [HttpPost]
        public async Task<IActionResult> AcceptingSMS([FromBody] PreFactor model)
        {
            if (model == null) return BadRequest();
            if (documentAccess.IsEnforced("PreFactor"))
            {
                if (!ValidPublicPreFactorToken(model.Id, Request.Headers["X-PreFactor-Token"].ToString())) return Forbid();
                if (await IsEmployeeSessionAsync() && !await CanPf("ApproveCustomerManual", model.Id)) return Forbid();
            }
            ViewData["PublicPreFactorToken"] = PublicPreFactorToken(model.Id);
            await using var transAction = await db.Database.BeginTransactionAsync();
            try
            {
                var setting = await db.ASettings.AsNoTracking().FirstOrDefaultAsync();
                var oldPf = await db.PreFactors.AsNoTracking().FirstOrDefaultAsync(f => f.Id == model.Id);
                var pf = await db.PreFactors.Include(f => f.PreFactorItems).FirstOrDefaultAsync(f => f.Id == model.Id);
                if (pf == null) return NotFound("پیش‌فاکتور یافت نشد.");
                if (!PreFactorWorkflowRules.CanPerform(pf, "ApproveCustomerManual"))
                    return Conflict("پیش‌فاکتور در مرحله تایید مشتری نیست.");

                pf.AgentName = model.AgentName?.Trim();

                // Reprice before the approval path creates/updates the initial debit.
                if (setting.CustomerCanChooseInvoiceType && pf.OfficialType != model.OfficialType)
                {
                    if (model.OfficialType > 1) return BadRequest("نوع فاکتور معتبر نیست.");
                    pf.OfficialType = model.OfficialType;
                    PreFactorService.UpdateTaxAmountPreFactor(pf, setting.TaxPercent, setting.TaxAfterDiscount);
                }

                (pf, var cus) = await AcceptCustomerPreFactor(pf, setting.SmallOffice);
                var user = await CreateUserForCustomer(cus, pf.Cus_Mobile);

                pf.Signature = Convert.FromBase64String(model.Emza?.Split(',')[1]);
                pf.SignatureDes = $"پیش فاکتور شماره {pf.SerialNumber} توسط اینجانب {model.AgentName} مورد تایید می باشد";
                pf.UserModify = user.FullName;
                pf.UserModifyID = user.Id;

                await _logSystemService.LogChange(oldPf, pf, LogActionEnum.تایید_و_تغییر_وضعیت, user, null, "تایید پیش‌فاکتور توسط مشتری");

                cus.AgentName = model.AgentName;

                await db.SaveChangesAsync();
                await transAction.CommitAsync();

                if (pf.Pftype == (int)PreFactorEnum.در_انتظار_تایید_مدیر_فروش)
                {
                    var cusText = string.IsNullOrWhiteSpace(cus.CompanyName) ? $"({cus.AgentName})" : $"{cus.CompanyName} ({cus.AgentName})";
                    await NotifyPreFactorAsync(pf, null, "مدیر فروش", "notifActionRequired",
                        $"پیش فاکتور <b>{pf.SerialNumber}</b> توسط مشتری <b>{cusText}</b> تایید شد و در کارتابل شما قرار گرفت",
                        CartableLinks.PreFactorsPath
                    );
                    pushQueue.Enqueue(new PushQueueItem {
                        Sources = PreFactorNotificationSources(pf),
                        RoleName = "مدیر فروش",
                        Title = "تایید پیش‌فاکتور",
                        Body = $"پیش‌فاکتور {pf.SerialNumber} برای تایید در کارتابل شما قرار گرفت.",
                        Url = CartableLinks.PreFactorsPath,
                        Tag = "pf" + pf.SerialNumber
                    });

                    await NotifyPreFactorAsync(pf, pf.UserCreatorID, null, "notifInfo",
                        $"پیش فاکتور <b>{pf.SerialNumber}</b> توسط مشتری <b>{cusText}</b> تایید شد و در انتظار تایید مدیر فروش قرار گرفت",
                        $"/Customer/CustomerProfile?Id={pf.CustomerId}"
                    );
                    pushQueue.Enqueue(new PushQueueItem {
                        Sources = PreFactorNotificationSources(pf),
                        UserId = pf.UserCreatorID,
                        Title = "تایید پیش‌فاکتور",
                        Body = $"پیش فاکتور {pf.SerialNumber} توسط مشتری {cusText} تایید شد.",
                        Url = $"/Customer/CustomerProfile?Id={pf.CustomerId}",
                        Tag = "pf" + pf.SerialNumber
                    });
                }

                var modelView = await BuildAcceptingSmsViewModel(pf, cus, setting);
                return View(modelView);
            }
            catch (Exception e)
            {
                await transAction.RollbackAsync();
                Console.WriteLine(e);
                throw;
            }
        }


        [HttpGet]
        public async Task<IActionResult> AcceptPreFactorManual(Guid id)
        {
            if (!await CanPf("ApproveCustomerManual", id)) return Forbid();
            await using var transAction = await db.Database.BeginTransactionAsync();
            try
            {
                var user = await userManager.GetUserAsync(HttpContext.User);
                var set = await db.ASettings.FirstOrDefaultAsync();
                var oldPf = await db.PreFactors.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id);
                var pf = await db.PreFactors.FirstOrDefaultAsync(f => f.Id == id);
                if (pf == null) return NotFound("پیش‌فاکتور یافت نشد.");
                if (!PreFactorWorkflowRules.CanPerform(pf, "ApproveCustomerManual"))
                    return Conflict("پیش‌فاکتور در مرحله تایید مشتری نیست.");
                if (set.AttAcceptHanding && !await db.Attachments.AnyAsync(file => !file.IsDeleted &&
                    file.EntityId == id && file._AttachType == _AttachType.AcceptedCusPreFactor, AccessCt))
                    return Conflict("تایید انجام نشد؛ فایل تایید باید ضمیمه شود.");

                (pf, var cus) = await AcceptCustomerPreFactor(pf, set.SmallOffice);
                pf.UserModify = user.FullName;
                pf.UserModifyID = user.Id;


                await _logSystemService.LogChange(oldPf, pf, LogActionEnum.تایید_و_تغییر_وضعیت, user, null, "تایید پیش‌فاکتور به صورت دستی");
                await db.SaveChangesAsync();
                await transAction.CommitAsync();


                if (pf.Pftype == (int)PreFactorEnum.در_انتظار_تایید_مدیر_فروش)
                {
                    var cusText = string.IsNullOrWhiteSpace(cus.CompanyName) ? $"({cus.AgentName})" : $"{cus.CompanyName} ({cus.AgentName})";
                    await NotifyPreFactorAsync(pf, null, "مدیر فروش", "notifActionRequired",
                        $"پیش فاکتور <b>{pf.SerialNumber}</b> برای مشتری {cusText} توسط <b>{user.FullName}</b> به صورت دستی تایید و در کارتابل شما قرار گرفت",
                        CartableLinks.PreFactorsPath
                    );
                    pushQueue.Enqueue(new PushQueueItem {
                        Sources = PreFactorNotificationSources(pf),
                        RoleName = "مدیر فروش",
                        Title = "تایید پیش‌فاکتور",
                        Body = $"پیش‌فاکتور {pf.SerialNumber} برای تایید در کارتابل شما قرار گرفت.",
                        Url = CartableLinks.PreFactorsPath,
                        Tag = "pf" + pf.SerialNumber
                    });
                }

                return Ok();
            }
            catch (Exception)
            {
                return BadRequest();
            }
        }


        private async Task<(PreFactor, Customer)> AcceptCustomerPreFactor(PreFactor pf, bool isSmallOffice)
        {
            var cus = await db.Customers.FirstOrDefaultAsync(x => x.Id == pf.CustomerId);
            var deal = pf.DealId != null ? await db.Deals.FirstOrDefaultAsync(f => f.Id == pf.DealId) : null;

            if (cus == null)
            {
                cus = await CreateCustomer(pf, deal, isSmallOffice);

                if (deal != null)
                {
                    await genService.UpdateChildEntityDeal(pf.DealId, cus);
                    deal.CustomerId = cus.Id;
                    deal.CustomerName = cus.AgentName;
                    deal.CustomerCode = cus.CustomerCode;
                }

                pf.CustomerId = cus.Id;
                pf.CustomerCode = cus.CustomerCode;
            } else if (cus.RoleType == RoleTypeEnum.تامین_کننده)
            {
                cus.RoleType = RoleTypeEnum.تامین_کننده_مشتری;
                cus.RoleTypeTxt = cus.RoleType.ToString().Replace("_", " ");
            }

            pf.Accepted = true;
            pf.AcceptedDate = DateTime.Now;
            pf.AcceptedDateTxt = dtService.GetDateTimePersian();
            pf.AcceptedTerms = true;

            pf.ModifyDate = DateTime.Now;
            pf.ModifyDateTxt = dtService.GetDateTimePersian();

            deal?.CustomerName = pf.AgentName;

            if (isSmallOffice)
            {
                pf.PrePftype = pf.Pftype;
                pf.Pftype = (int)PreFactorEnum.در_انتظار_تولید;
                pf.PftypeTxt = Service.GetTypeTxtPfactor(pf.Pftype);
                pf.AcceptedFinancial = true;
            } else
            {
                pf = await preFactorService.AcceptOrRejectPreFactor(pf, 1);
            }

            await regAccountancy(pf);
            return (pf, cus);
        }


        private async Task<AppUser> CreateUserForCustomer(Customer cus, string mobile)
        {
            var user = await userManager.FindByNameAsync(mobile);
            if (user != null) return user;

            user = new AppUser {
                UserName = mobile,
                PhoneNumber = mobile,
                FirstName = cus.CompanyName,
                LastName = cus.AgentName,
                PersonId = cus.Id
            };

            var result = await userManager.CreateAsync(user);
            if (result.Succeeded)
            {
                await userManager.AddToRoleAsync(user, "مشتری");
                await _logSystemService.LogChange(user, null, LogActionEnum.ثبت, user, null, "ثبت یوزر مشتری");
            }

            return user;
        }

        private async Task<Customer> CreateCustomer(PreFactor pf, Deal deal, bool isSmallOffice)
        {
            var cus = new Customer {
                AgentName = pf.AgentName,
                NormalizedAgentName = TextService.NormalizeText(pf.AgentName),
                Mobile = pf.Cus_Mobile,
                RoleType = RoleTypeEnum.مشتری,
                RoleTypeTxt = Service.GetTypeTxtRoleType((int)RoleTypeEnum.مشتری),
                UserCreator = pf.UserCreator,
                UserCreatorID = pf.UserCreatorID,
                Accepted = isSmallOffice,

                NumberRegister = deal?.CusNumberRegister ?? pf.Cus_NumberRegister,
                EghtesadiCode = deal?.CusEghtesadiCode ?? pf.Cus_EghtesadiCode,
                ShenaseMeli = deal?.CusShenaseMeli ?? pf.Cus_ShenaseMeli,
                AgentMeliCode = deal?.CusMelliCode ?? pf.AgentMeliCode,
                PostalCode = deal?.CusPostalCode ?? pf.Cus_PostalCode,
                Juridical = deal?.CusJuridical ?? pf.Cus_Juridical,
                CompanyName = deal?.CusCompanyName ?? pf.Customer,
                NormalizedCompanyName = TextService.NormalizeText(deal?.CusCompanyName ?? pf.Customer),
                Address = deal?.CusAddress ?? pf.Cus_Address,
                Tel = deal?.CusTel ?? pf.Cus_Tel,
                Sex = deal?.CusSex ?? 1,
                Province = deal?.CusProvince,
                City = deal?.CusCity,
                WorkSenf = deal?.CusWorkSenf,
                WorkSenfTxt = deal?.CusWorkSenfTxt,
                WorkSenfDescription = deal?.CusWorkSenfDescription,
                AcquaintanceWay = deal?.CusAcquaintanceWay,
                AcquaintanceWayTxt = deal?.CusAcquaintanceWayTxt,
            };

            db.Customers.Add(cus);
            await db.SaveChangesAsync();

            var userCustomer = new UserCustomer {
                UserId = Guid.Parse(pf.UserCreatorID),
                CustomerId = cus.Id
            };

            await _logSystemService.LogChange(cus, null, LogActionEnum.ثبت, new AppUser { FirstName = "سیستم" });
            db.UserCustomers.Add(userCustomer);
            return cus;
        }

        [Authorize, HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> SendToCustomer(Guid id, string toNumber)
        {
            if (!await CanPf("SendToCustomer", id)) return Forbid();
            toNumber = TextService.NormalizeIranMobile(toNumber);
            if (!TextService.IsValidPhoneNumber(toNumber)) return BadRequest("شماره موبایل نامعتبر است.");
            var user = await userManager.GetUserAsync(HttpContext.User);
            var oldPfactor = await db.PreFactors.AsNoTracking().Where(f => f.Id == id).FirstOrDefaultAsync();
            var pfactor = await db.PreFactors.Where(f => f.Id == id).FirstOrDefaultAsync();
            if (pfactor == null) return NotFound("پیش‌فاکتور یافت نشد.");

            if (!PreFactorWorkflowRules.CanPerform(pfactor, "SendToCustomer"))
                return Conflict("پیش‌فاکتور در مرحله ارسال یا تایید مشتری نیست.");

            pfactor.PrePftype = pfactor.Pftype;
            pfactor.Pftype = (int)PreFactorEnum.در_انتظار_تایید_مشتری;
            pfactor.PftypeTxt = Service.GetTypeTxtPfactor(pfactor.Pftype);
            pfactor.Accepted = false;
            if (pfactor.AcceptedTerms == true) pfactor.AcceptedTerms = false;
            pfactor.CommentText = null;


            await _logSystemService.LogChange(oldPfactor, pfactor, LogActionEnum.تغییر_وضعیت, user);
            if (!await documentAccess.IsWriteAuthorityCurrentAsync(AccessCt)) return Forbid();
            await db.SaveChangesAsync(AccessCt);

            await smsQueue.QueueAsync(new SmsJob {
                PatternType = pfactor.HasReturned && pfactor.ReturnFromPftype > (int)PreFactorEnum.در_انتظار_تایید_مشتری
                    ? SmsPatternType.ReacceptEditedPfactorToCustomer
                    : SmsPatternType.AcceptPfactorToCustomer,
                Mobile = toNumber,
                SerialNumber = pfactor.SerialNumber.ToString(),
                PfactorId = id,
                ConnectionId = Request.GetSignalRConnectionId()
            });

            return Ok();
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> ExpirePreFactor([FromBody] DescriptionIdVModel model)
        {
            if (model == null || string.IsNullOrWhiteSpace(model.Description)) return BadRequest("دلیل عملیات الزامی است.");
            if (!await CanPf("Close", model.Id)) return Forbid();
            try
            {
                var user = await userManager.GetUserAsync(HttpContext.User);

                var pf = await db.PreFactors.FindAsync(model.Id);
                if (pf == null) return NotFound("پیش‌فاکتور یافت نشد.");
                if (!PreFactorWorkflowRules.CanPerform(pf, "Close")) return Conflict("مرحله پیش‌فاکتور برای این عملیات مجاز نیست.");

                pf.PrePftype = pf.Pftype;
                pf.Pftype = (int)PreFactorEnum.بسته_شده;
                pf.PftypeTxt = Service.GetTypeTxtPfactor(pf.Pftype);
                pf.PftypeChangeDate = DateTime.Now;
                pf.PftypeChangeDateTxt = dtService.GetDateTimePersian();
                pf.ExpireValidateDesc = model.Description;

                pf.UserModify = user.FullName;
                pf.UserModifyID = user.Id;
                pf.ModifyDate = DateTime.Now;
                pf.ModifyDateTxt = dtService.GetDateTimePersian();

                var oldPf = (PreFactor)db.Entry(pf).OriginalValues.ToObject();
                await _logSystemService.LogChange(oldPf, pf, LogActionEnum.تغییر_وضعیت, user);
                await db.SaveChangesAsync();
                return Ok();
            }
            catch
            {
                return BadRequest();
            }
        }


        [Authorize]
        [HttpGet]
        public async Task<IActionResult> GetAttachment(Guid id, int? type = null)
        {
            if (id == Guid.Empty || (type.HasValue && !System.Enum.IsDefined(typeof(_AttachType), type.Value)))
                return BadRequest();
            if (type.HasValue ? !await documentAccess.HasAttachmentCapabilityAsync((_AttachType)type.Value, "View", AccessCt)
                : !await documentAccess.HasViewAsync("Attachment", AccessCt)) return Forbid();
            var query = db.Attachments.AsNoTracking().Where(file => file.EntityId == id && !file.IsDeleted);
            if (type.HasValue) query = query.Where(file => file._AttachType == (_AttachType)type.Value);
            return Ok(await (await documentAccess.ApplyAsync(query, "View", AccessCt)).ToListAsync(AccessCt));
        }


        [HttpGet]
        public async Task<IActionResult> GetAttachmentsInvoiceUploaded(Guid id)
        {
            if (!await CanPf("View", id)) return Forbid();
            try
            {
                var accountancies = await (await documentAccess.ApplyAsync(db.Accountancies.Where(f => f.pfid == id), "View", AccessCt)).ToListAsync(AccessCt);

                var accIdsList = accountancies.Select(g => g.Id);
                var attachmentQuery = db.Attachments.AsNoTracking().Where(f => !f.IsDeleted &&
                        ((f.EntityId == id && (f._AttachType == _AttachType.UploadCustomerPf || f._AttachType == _AttachType.UploadSalesExpertPf))
                        || accIdsList.Contains((Guid)f.EntityId) && f._AttachType == _AttachType.DocPayPreFactor));
                var attachments = await (await documentAccess.ApplyAsync(attachmentQuery, "View", AccessCt)).ToListAsync(AccessCt);

                var accCredits = accountancies.Where(f => f.PayType == PayTypeEnum.اعتباری);
                var model = new { attachments, accCredits };

                return Ok(model);
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
                throw;
            }
        }


        [Authorize]
        [HttpPost]
        public async Task<IActionResult> AddPayAttachmentBack(Accountancy model, List<Attachment> ListAtt,
            [FromServices] IDepositFinancialRepository depositFinancial, CancellationToken ct)
        {
            if (model == null) return BadRequest();
            if (!Enum.IsDefined(typeof(PayTypeEnum), model.PayType))
                return BadRequest("روش پرداخت نامعتبر است.");
            if (!await CanWriteAccountancyAsync(model)) return Forbid();
            if (!await CanReadInvoiceReferenceAsync(model.pfid, model.fid)) return Forbid();
            var sourceId = model.Id != Guid.Empty ? model.Id : model.ParentId.GetValueOrDefault();
            await using var guard = sourceId != Guid.Empty ? await depositFinancial.LockAsync(sourceId, ct) : null;
            if (!await IsAccountancyBankSelectionValidAsync(model, ct))
                return BadRequest("حساب بانکی انتخاب‌شده فعال یا معتبر نیست.");
            if (model.Id != Guid.Empty &&
                (await depositFinancial.GetDepositAsync(model.Id, ct))?.GetChequeModificationRestriction() is { } restriction)
                return Conflict(restriction);
            using var transAction = db.Database.BeginTransaction(); //شروع
            try
            {
                var user = await userManager.GetUserAsync(HttpContext.User); //یوزر جاری میخواند

                string fileN = ""; //اگر تصویر واریزی باشه ایجا نام جدید با ساختار جدید برایش ساخته میشود


                if (model.InvoiceType == InvoiceTypeEnum.پیش_فاکتور) //پیش فاکتور
                {
                    var pf = await db.PreFactors.Where(f => f.Id == model.pfid).FirstOrDefaultAsync();
                    model.pfSerialNumber = pf.SerialNumber;
                    model.CustomerId = pf.CustomerId;
                    //pf.ReciveAmount += model.ReciveAmount;

                    fileN = pf.SerialNumber + "_BPayPrefactor_";
                } else if (model.InvoiceType == InvoiceTypeEnum.فاکتور) // فاکتور
                {
                    var f = await db.Factors.Where(f => f.Id == model.fid).FirstOrDefaultAsync();
                    model.fSerialNumber = f.SerialNumber;
                    model.CustomerId = f.CustomerId;
                    //f.ReciveAmount += model.ReciveAmount;

                    fileN = f.SerialNumber + "_BPayfactor_";
                }

                var cus = await db.Customers.Where(f => f.Id == model.CustomerId).FirstOrDefaultAsync();
                //صورت حساب ثبت میشود
                var parentCreated = model.Id == Guid.Empty;
                var accountancyID = await regAccountancy(model, user);
                if (accountancyID == null) return BadRequest("صورتحساب ثبت نشد.");


                if (!accountancyID.HasValue) return BadRequest();
                await db.SaveChangesAsync(ct);
                var attachType = model.InvoiceType == InvoiceTypeEnum.پیش_فاکتور ? _AttachType.DocPayPreFactor : _AttachType.DocPayFactor;
                var changes = await documentAccess.PrepareAttachmentChangesAsync(accountancyID.Value, attachType, ListAtt, user.FullName, ct, parentCreated);
                if (changes == null) return Forbid();
                SavePreparedFinancialAttachments(changes, fileN);

                cus.ModifyDate = DateTime.Now;
                cus.ModifyDateTxt = dtService.GetDateTimePersian();


                await crmSaveCahngeAsync.SaveChange();
                //await db.SaveChangesAsync();


                //await UpdatefAmount(model.FactorId);
                if (!await documentAccess.IsWriteAuthorityCurrentAsync(ct)) return Forbid();
                await transAction.CommitAsync();
                return Ok(new { status = "200", error = "", data = "" });
            }
            catch
            {
                await transAction.RollbackAsync();
                return BadRequest();
            }
        }


        [Authorize]
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> VosolCheckInvoice([FromBody] Accountancy model,
            [FromServices] IDepositFinancialRepository depositFinancial,
            CancellationToken ct)
        {
            if (model == null || model.Id == Guid.Empty) return BadRequest();
            if (!await documentAccess.CanAsync("Accountancy", "Settle", model.Id, AccessCt)) return Forbid();
            await using var guard = await depositFinancial.LockAsync(model.Id, ct);
            var item = await db.Accountancies.FirstOrDefaultAsync(f => f.Id == model.Id);
            if (item == null) return NotFound();
            if (!await CanReadInvoiceReferenceAsync(item.pfid, item.fid)) return Forbid();
            var collectionDate = dtService.GetDateMiladi(model.VosolDate);
            if (item.PayType == PayTypeEnum.چکی &&
                !await db.AccountancyTransfers.AnyAsync(x => x.AccountancyId == item.Id && !x.IsDeleted, ct))
            {
                if (!collectionDate.HasValue)
                    return BadRequest("تاریخ وصول چک را وارد کنید.");
                if (model.BankAccountId is not Guid bankId || bankId == Guid.Empty ||
                    (!(item.Vosoled && item.BankAccountId == bankId) &&
                     !await depositFinancial.HasAvailableCollectionBankAsync(bankId, ct)))
                    return BadRequest("حساب بانکی مقصد وصول چک را از حساب‌های فعال شرکت انتخاب کنید.");
            }


            item.credit = model.ReciveAmount;
            item.VosolDate = model.VosolDate;
            item.VosolDateM = collectionDate;
            if (model.BankAccountId.HasValue && !await documentAccess.CanAsync("BankAccount", "View", model.BankAccountId.Value, AccessCt)) return Forbid();
            item.BankAccountId = model.BankAccountId;
            item.BankAccountTxt = model.BankAccountTxt;
            item.Vosoled = true;


            await db.SaveChangesAsync();
            return Ok();
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> AddPayAttachment([FromBody] AccViewModel model,
            [FromServices] IDepositFinancialRepository depositFinancial,
            CancellationToken ct)
        {
            if (model?.AccData == null) return BadRequest();
            if (!Enum.IsDefined(typeof(PayTypeEnum), model.AccData.PayType))
                return BadRequest("روش پرداخت نامعتبر است.");
            if (!await CanWriteAccountancyAsync(model.AccData)) return Forbid();
            if (!await CanReadInvoiceReferenceAsync(model.AccData.pfid, model.AccData.fid)) return Forbid();
            var sourceId = model.AccData.Id != Guid.Empty ? model.AccData.Id : model.AccData.ParentId.GetValueOrDefault();
            await using var guard = sourceId != Guid.Empty ? await depositFinancial.LockAsync(sourceId, ct) : null;
            if (!await IsAccountancyBankSelectionValidAsync(model.AccData, ct))
                return BadRequest("حساب بانکی انتخاب‌شده فعال یا معتبر نیست.");
            if (model.AccData.Id != Guid.Empty)
            {
                var original = await depositFinancial.GetDepositAsync(model.AccData.Id, ct);
                if (original?.GetChequeModificationRestriction() is { } restriction)
                    return Conflict(restriction);
                var mappings = await depositFinancial.GetMappingsAsync(model.AccData.Id, null, null, ct);
                if (mappings.Any(x => x.HasPendingExternalId()))
                    return Conflict("ابتدا انتقال مالی در حال انجام این واریزی را تکمیل کنید.");
                if (mappings.Count > 0)
                {
                    if (original == null || original.PayType != model.AccData.PayType || original.AccType != model.AccData.AccType)
                        return Conflict("نوع صورت‌حساب و نوع واریزی پس از انتقال به نرم‌افزار مالی قابل تغییر نیست.");
                }
            }
            await using var transAction = await db.Database.BeginTransactionAsync(); //شروع
            try
            {
                var acc = model.AccData;
                var user = await userManager.GetUserAsync(HttpContext.User); //یوزر جاری میخواند
                var fileN = ""; //اگر تصویر واریزی باشه ایجا نام جدید با ساختار جدید برایش ساخته میشود
                Deal deal = null;

                if (acc.InvoiceType == InvoiceTypeEnum.پیش_فاکتور)
                {
                    var pf = await db.PreFactors.AsNoTracking().Where(f => f.Id == acc.pfid).FirstOrDefaultAsync();
                    if (pf != null)
                    {
                        deal = await db.Deals.Where(f => f.Id == pf.DealId).FirstOrDefaultAsync();
                        if (deal?.FinancialStatus == DealFinancialStausEnum.تایید_شده)
                        {
                            return Conflict("سفارش مربوط به این پیش‌فاکتور تایید مالی شده است");
                        }

                        acc.CustomerId = pf.CustomerId;
                        acc.pfSerialNumber = pf.SerialNumber;
                        acc.DealId = pf.DealId;
                        acc.DealSerialNumber = pf.DealSerialNumber;

                        pf.ModifyDate = DateTime.Now;
                        pf.ModifyDateTxt = dtService.GetDateTimePersian();

                        fileN = pf.SerialNumber + "_APayPrefactor_";
                    }
                } else if (acc.InvoiceType == InvoiceTypeEnum.فاکتور)
                {
                    var f = await db.Factors.Where(f => f.Id == acc.fid).FirstOrDefaultAsync();
                    acc.fSerialNumber = f.SerialNumber;
                    acc.CustomerId = f.CustomerId;

                    fileN = f.SerialNumber + "_APayfactor_";
                } else if (acc.InvoiceType == InvoiceTypeEnum.مشتری)
                {
                    acc.fSerialNumber = null;
                    acc.pfSerialNumber = null;
                    acc.pfid = null;
                    acc.fid = null;
                }

                var cus = await db.Customers.Where(f => f.Id == acc.CustomerId).FirstOrDefaultAsync();
                acc.CustomerCode = cus?.CustomerCode;
                acc.CustomerName = cus != null
                    ? $"{cus.AgentName} {cus.CompanyName}".Trim()
                    : $"{deal?.CustomerName} {deal?.CusCompanyName}".Trim();


                if (acc.InvoiceType == InvoiceTypeEnum.مشتری)
                    fileN = cus?.CustomerCode + "_APayCustomer_";

                //صورت حساب ثبت میشود
                var parentCreated = acc.Id == Guid.Empty;
                var accountancyId = await regAccountancy(acc, user);
                if (accountancyId == null)
                {
                    throw new Exception("خطا: صورتحساب ثبت نشد");
                }

                await db.SaveChangesAsync(ct);
                var attachType = acc.InvoiceType == InvoiceTypeEnum.پیش_فاکتور ? _AttachType.DocPayPreFactor : _AttachType.DocPayFactor;
                var inputs = model.ListAttach ?? [];
                if (inputs.Any(file => file == null)) return BadRequest();

                // Conversion of a pending receipt is an accounting workflow, not
                // an independent Delete: require exact source visibility and destination authority.
                var referencedIds = inputs.Where(file => file.Id != Guid.Empty).Select(file => file.Id).Distinct().ToArray();
                var referenced = await db.Attachments.AsNoTracking().Where(file => !file.IsDeleted && referencedIds.Contains(file.Id)).ToListAsync(ct);
                if (referenced.Count != referencedIds.Length) return Forbid();
                var moving = referenced.Where(file => file.EntityId != accountancyId).ToArray();
                if (moving.Length != 0)
                {
                    if (attachType != _AttachType.DocPayPreFactor || !acc.pfid.HasValue ||
                        moving.Any(file => file.EntityId != acc.pfid ||
                            file._AttachType is not (_AttachType.UploadCustomerPf or _AttachType.UploadSalesExpertPf) ||
                            inputs.Any(input => input.Id == file.Id && input.IsDeleted))) return Forbid();
                    var allowed = await documentAccess.AllowedIdsAsync("Attachment", "View", moving.Select(file => file.Id), ct);
                    if (moving.Any(file => !allowed.Contains(file.Id))) return Forbid();
                    foreach (var file in moving)
                    {
                        var proposal = new Attachment { EntityId = accountancyId, _AttachType = attachType, UserCreatorID = file.UserCreatorID };
                        if (!await documentAccess.CanCreateAttachmentAsync(proposal, parentCreated, ct)) return Forbid();
                    }
                }
                var movingIds = moving.Select(file => file.Id).ToHashSet();
                if (referenced.Any(file => !movingIds.Contains(file.Id) && file._AttachType != attachType)) return Forbid();
                var changes = await documentAccess.PrepareAttachmentChangesAsync(accountancyId.Value, attachType,
                    inputs.Where(file => !movingIds.Contains(file.Id)), user.FullName, ct, parentCreated);
                if (changes == null) return Forbid();
                SavePreparedFinancialAttachments(changes, fileN);
                foreach (var file in moving)
                {
                    file.EntityId = accountancyId;
                    file._AttachType = attachType;
                    file._AttachTypeTxt = attachType.ToString();
                    file.ModifyDate = DateTime.Now;
                    file.ModifyDateTxt = dtService.GetDateTimePersian();
                    file.UserModifyID = user.Id;
                    file.UserModify = user.FullName;
                    db.Attachments.Update(file);
                }

                if (cus != null)
                {
                    cus.ModifyDate = DateTime.Now;
                    cus.ModifyDateTxt = dtService.GetDateTimePersian();
                }

                if (deal != null)
                {
                    deal.ModifyDate = DateTime.Now;
                    deal.ModifyDateTxt = dtService.GetDateTimePersian();
                }

                await crmSaveCahngeAsync.SaveChange();
                if (!await documentAccess.IsWriteAuthorityCurrentAsync(ct)) return Forbid();
                await transAction.CommitAsync();
                return Ok();
            }
            catch
            {
                await transAction.RollbackAsync();
                return BadRequest();
            }
        }

        public async Task<IActionResult> HasAnyEtebari(Guid pfId)
        {
            if (!await CanPf("View", pfId)) return Forbid();
            var hasAnyEtebari = await db.Accountancies.AnyAsync(a =>
                a.pfid == pfId
                && a.InvoiceType == InvoiceTypeEnum.پیش_فاکتور
                && (a.AccType == AcEnum.واریزی || a.AccType == AcEnum.برگشتی)
                && a.PayType == PayTypeEnum.اعتباری
                && a.Vosoled == false
            );

            return Ok(hasAnyEtebari);
        }

        private async Task CheckPayment(Guid preFactor)
        {
            var ac = await db.Accountancies
                .Where(f => f.pfid == preFactor && f.InvoiceType == InvoiceTypeEnum.پیش_فاکتور && f.AccType == AcEnum.واریزی).ToListAsync();
            var factors = await db.Factors.Where(f => f.PfactorID == preFactor).ToListAsync();
        }

        [Authorize]
        [HttpGet]
        public async Task<IActionResult> GetAcceptedPreFactorAttachmentEditor(Guid id)
        {
            if (await documentAccess.IsExternalCustomerAsync(AccessCt) ||
                !await CanPf("View", id) || !await documentAccess.HasAttachmentCapabilityAsync(_AttachType.AcceptedCusPreFactor, "View", AccessCt)) return Forbid();
            var user = await userManager.GetUserAsync(User);
            if (user == null) return Forbid();
            var proposal = new Attachment { EntityId = id, _AttachType = _AttachType.AcceptedCusPreFactor, UserCreatorID = user.Id };
            var canCreate = await documentAccess.CanCreateAsync(proposal, AccessCt);
            var query = db.Attachments.AsNoTracking().Where(file => !file.IsDeleted &&
                file.EntityId == id && file._AttachType == _AttachType.AcceptedCusPreFactor);
            var rows = await (await documentAccess.ApplyAsync(query, "View", AccessCt)).ToListAsync(AccessCt);
            var deletable = await documentAccess.AllowedIdsAsync("Attachment", "Delete", rows.Select(file => file.Id), AccessCt);
            if (!canCreate && rows.Count == 0 &&
                !await documentAccess.CanAccessProposedAsync(proposal, "View", AccessCt)) return Forbid();
            return Ok(new { canCreate, attachments = rows, deletableIds = deletable });
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> AddAcPrefacAttachment([FromBody] AttachmentModel model)
        {
            if (model == null || model.Id == Guid.Empty || model.ListAttach == null ||
                model.ListAttach.Any(file => file == null)) return BadRequest();
            if (await documentAccess.IsExternalCustomerAsync(AccessCt) || !await CanPf("View", model.Id))
                return Forbid();
            try
            {
                var user = await userManager.GetUserAsync(User);
                if (user == null) return Forbid();
                var pf = await db.PreFactors.AsNoTracking().FirstOrDefaultAsync(f => f.Id == model.Id && !f.IsDeleted, AccessCt);
                if (pf == null) return NotFound();

                var submitted = model.ListAttach.Where(file => file.Id == Guid.Empty && !file.IsDeleted).ToArray();
                var deleteIds = model.ListAttach.Where(file => file.Id != Guid.Empty && file.IsDeleted)
                    .Select(file => file.Id).Distinct().ToArray();
                if (submitted.Length == 0 && deleteIds.Length == 0) return Ok();

                // Authorize every mutation before performing any file or database write.
                var proposal = new Attachment { EntityId = model.Id, _AttachType = _AttachType.AcceptedCusPreFactor,
                    UserCreatorID = user.Id };
                if (submitted.Length != 0 && !await documentAccess.CanCreateAsync(proposal, AccessCt)) return Forbid();
                var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                    { "jpg", "jpeg", "png", "gif", "webp", "jfif", "pdf", "doc", "docx", "xls", "xlsx", "txt", "zip", "rar", "7z", "bmp", "tif", "tiff" };
                if (submitted.Any(file => file.File == null || file.File.Length == 0 || file.File.Length > 20 * 1024 * 1024 ||
                    string.IsNullOrWhiteSpace(file.fileExten) || !extensions.Contains(file.fileExten))) return BadRequest("نوع یا حجم فایل مجاز نیست.");
                var toDelete = await db.Attachments.Where(file => !file.IsDeleted && file.EntityId == model.Id &&
                    file._AttachType == _AttachType.AcceptedCusPreFactor && deleteIds.Contains(file.Id)).ToListAsync(AccessCt);
                if (toDelete.Count != deleteIds.Length) return Forbid();
                var allowed = await documentAccess.AllowedIdsAsync("Attachment", "Delete", deleteIds, AccessCt);
                if (deleteIds.Any(id => !allowed.Contains(id))) return Forbid();
                if (!await documentAccess.IsWriteAuthorityCurrentAsync(AccessCt)) return Forbid();

                foreach (var input in submitted)
                {
                    var item = new Attachment
                    {
                        Id = Guid.NewGuid(), EntityId = model.Id, _AttachType = _AttachType.AcceptedCusPreFactor,
                        _AttachTypeTxt = nameof(_AttachType.AcceptedCusPreFactor), UserCreatorID = user.Id, UserCreator = user.FullName,
                        Filename = $"Accepted_AcPfactor_{Guid.NewGuid():N}",
                        OriginalFilename = System.IO.Path.GetFileName((input.Filename ?? "").Replace('\\', '/')),
                        FileSize = input.File.LongLength, fileExten = input.fileExten.ToLowerInvariant(),
                        CreateDate = DateTime.Now, CreateDateTxt = dtService.GetDatePersian(),
                        AttachDate = DateTime.Now, AttachDateTxt = dtService.GetDateTimePersian()
                    };
                    item.Url = fileSaver.SaveAcceptedPreFactorImg(input.File, item.Filename, item.fileExten);
                    db.Attachments.Add(item);
                    await _logSystemService.LogChange(item, null, LogActionEnum.ثبت, user, null,
                        $"پیوست تایید برای پیش‌فاکتور {pf.SerialNumber}");
                }
                foreach (var item in toDelete)
                {
                    await _logSystemService.LogChange(item, null, LogActionEnum.حذف, user, null,
                        $"پیوست تایید برای پیش‌فاکتور {pf.SerialNumber}");
                    item.IsDeleted = true;
                }
                if (!await documentAccess.IsWriteAuthorityCurrentAsync(AccessCt)) return Forbid();
                await db.SaveChangesAsync(AccessCt);
                return Ok();
            }
            catch (Exception)
            {
                return BadRequest();
            }
        }


        private async Task<List<Attachment>> GetDeletablePreFactorAttachmentsAsync(Guid id, CancellationToken ct)
        {
            var types = CRM.Core.Domain.AccessCatalog.Policies.AttachmentAccessRules.TypesForParent("PreFactor");
            var attachments = await db.Attachments.Where(file => !file.IsDeleted && file.EntityId == id &&
                types.Contains(file._AttachType)).ToListAsync(ct);
            // RejectSales/RestoreInvalid already authorize the exact parent workflow.
            // Its receipt cleanup is intrinsic; independent approval files still
            // require the dedicated attachment Delete permission and scope.
            var independent = attachments.Where(file =>
                CRM.Core.Domain.AccessCatalog.Policies.AttachmentAccessRules.HasIndependentPermission(file._AttachType)).ToArray();
            var allowed = await documentAccess.AllowedIdsAsync("Attachment", "Delete", independent.Select(file => file.Id), ct);
            return independent.All(file => allowed.Contains(file.Id)) ? attachments : null;
        }

        private void MarkWorkflowAttachmentsDeleted(IEnumerable<Attachment> attachments, AppUser user)
        {
            foreach (var file in attachments)
            {
                file.IsDeleted = true;
                file.ModifyDate = DateTime.Now;
                file.ModifyDateTxt = dtService.GetDateTimePersian();
                file.UserModifyID = user.Id;
                file.UserModify = user.FullName;
            }
        }

        private async Task<bool> IsAccountancyBankSelectionValidAsync(Accountancy model, CancellationToken ct)
        {
            if (model.Id != Guid.Empty &&
                await db.Accountancies.AsNoTracking().AnyAsync(x => x.Id == model.Id &&
                    x.BankAccountId == model.BankAccountId && x.PayType == model.PayType, ct))
                return true;
            if (!model.BankAccountId.HasValue)
                return model.PayType != PayTypeEnum.نقدی;
            return await db.BankAccounts.AsNoTracking().AnyAsync(x => x.Id == model.BankAccountId &&
                x.Active && x.BankAccountType == BankAccountTypeEnum.شرکت, ct);
        }

        private void SavePreparedFinancialAttachments(IList<Attachment> changes, string filenamePrefix)
        {
            foreach (var file in changes)
            {
                if (file.Id == Guid.Empty)
                {
                    file.OriginalFilename = file.Filename;
                    // Prefix is from an existing document, not the submitted attachment.
                    var safePrefix = string.Concat((filenamePrefix ?? "").Where(ch => char.IsLetterOrDigit(ch) || ch == '_'));
                    file.Filename = safePrefix + Guid.NewGuid().ToString("N");
                    file.Url = fileSaver.CreateFileAtt1(file.File, file.Filename, file.fileExten, "AcceptedPreFactorImg");
                    file.File = null;
                    file.CreateDate = DateTime.Now;
                    file.CreateDateTxt = dtService.GetDatePersian();
                    file.AttachDate = DateTime.Now;
                    file.AttachDateTxt = dtService.GetDateTimePersian();
                    db.Attachments.Add(file);
                }
                else
                {
                    file.ModifyDateTxt = dtService.GetDateTimePersian();
                    db.Attachments.Update(file);
                }
            }
        }

        [Authorize]
        private async Task<Guid?> regAccountancy(Accountancy model, AppUser user)
        {
            try
            {
                var setting = await db.ASettings.AsNoTracking().FirstOrDefaultAsync();
                // ================= UPDATE =================
                if (model.Id != Guid.Empty)
                {
                    var oldAcc = await db.Accountancies.AsNoTracking().FirstOrDefaultAsync(f => f.Id == model.Id);
                    var acc = await db.Accountancies.FirstOrDefaultAsync(f => f.Id == model.Id);

                    acc = await InitBaseFieldsAsync(acc);

                    acc.ModifyDate = DateTime.Now;
                    acc.ModifyDateTxt = dtService.GetDateTimePersian();
                    acc.UserModify = user.FullName;
                    acc.UserModifyID = user.Id;

                    await _logSystemService.LogChange(oldAcc, acc, LogActionEnum.ویرایش, user);

                    if (setting?.FinancialConfirm != true)
                    {
                        await ts.CreatePreFactorAccountancyTasks(acc, AccessCt);
                    }

                    return acc.Id;
                }

                // ================= CREATE =================

                model.UserCreatorID = user.Id;
                model = await InitBaseFieldsAsync(model);

                model.UserCreator = user.FullName;
                model.UserCreatorID = user.Id;

                if (model.ParentId != null)
                {
                    var parent = await db.Accountancies.FirstOrDefaultAsync(f => f.Id == model.ParentId);
                    parent?.Vosoled = true;

                    var carizos = await db.Carizos.Where(f => f.EntityId == model.ParentId).ToListAsync();

                    if (carizos.Any())
                        db.Carizos.RemoveRange(carizos);
                }

                await db.Accountancies.AddAsync(model);

                await db.SaveChangesAsync();
                await db.Entry(model).ReloadAsync();
                await _logSystemService.LogChange(model, null, LogActionEnum.ثبت, user);

                if (setting?.FinancialConfirm != true)
                {
                    await ts.CreatePreFactorAccountancyTasks(model, AccessCt);
                }

                return model.Id;

                async Task<Accountancy> InitBaseFieldsAsync(Accountancy ac)
                {
                    ac.AccType = model.AccType;
                    ac.AccTypeTxt = Enum.GetName(model.AccType);

                    ac.CustomerId = model.CustomerId;
                    ac.CustomerCode = model.CustomerCode;
                    ac.CustomerName = model.CustomerName;

                    ac.pfid = model.pfid;
                    ac.fid = model.fid;
                    ac.pfSerialNumber = model.pfSerialNumber ?? ac.pfSerialNumber;
                    ac.fSerialNumber = model.fSerialNumber;

                    ac.InvoiceType = model.InvoiceType; //پیش فاکتور - فاکتور
                    ac.InvoiceTypeTxt = Service.getTypetxtInvoiceType((int)model.InvoiceType);

                    ac.PayType = model.PayType; //نقدی - چکی -اعتباری
                    ac.PayTypeTxt = Service.getTypetxtPayType((int)model.PayType);

                    ac.BankAccountId = model.BankAccountId;
                    ac.BankAccountTxt = model.BankAccountTxt;
                    ac.FromBankAccountTxt = model.FromBankAccountTxt;

                    ac.VosolDate = model.VosolDate;
                    ac.ReciveDate = model.ReciveDate;

                    ac.VosolDateM = dtService.GetDateMiladi(model.VosolDate);
                    ac.ReciveDateM = dtService.GetDateMiladi(model.ReciveDate);

                    ac.DealId = model.DealId ?? ac.DealId;
                    ac.DealSerialNumber = model.DealSerialNumber ?? ac.DealSerialNumber;

                    ac.Beneficiary = model.Beneficiary;
                    ac.ToName = model.ToName;

                    ac.Status = await documentAccess.AllowsRowAsync(ac, "Approve", AccessCt) || model.AccType == AcEnum.برگشتی
                        ? AccStatusEnum.در_دست_تایید
                        : AccStatusEnum.ثبت_اولیه;

                    switch (model.AccType)
                    {
                        case AcEnum.واریزی:
                            ac.credit = model.ReciveAmount;
                            break;
                        case AcEnum.بدهکاری:
                            ac.debit = model.ReciveAmount;
                            break;
                        case AcEnum.برگشتی:
                            ac.BackWard = model.ReciveAmount;
                            break;
                    }

                    return ac;
                }
            }
            catch
            {
                return null;
            }
        }


        private async Task UpdatefAmount(Guid fid)
        {
            try
            {
                Factor fac = await db.Factors.Where(f => f.Id == fid).FirstOrDefaultAsync();
                decimal? FacAmount = 0;
                decimal? FacPayment = 0;
                decimal? Remained = 0;
                var payfac = await db.Accountancies.Where(f => f.fid == fac.Id).ToListAsync();
                FacAmount += payfac.Where(f => f.AccType == AcEnum.بدهکاری).Sum(f => f.debit);
                foreach (var p in payfac.Where(f => f.AccType == AcEnum.واریزی).ToList())
                {
                    FacPayment += p.credit;
                }

                Remained = FacAmount - FacPayment;
                fac.ReciveAmount = decimal.Parse(FacPayment.ToString());
                fac.PaymentAmount = decimal.Parse(Remained.ToString());
                await db.SaveChangesAsync();
            }
            catch { }
        }


        // Financial summary for issuing a new invoice; existing customer statements are unchanged.
        [Authorize]
        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> GetFactorIssueCustomerBalance(Guid pfId, CancellationToken ct)
        {
            if (!await CanPf("View", pfId) || !await HasDocument("Factor", "Create") ||
                !await documentAccess.HasViewAsync("Accountancy", ct) || !await documentAccess.HasViewAsync("Factor", ct)) return Forbid();

            var pf = await db.PreFactors.AsNoTracking()
                .Where(x => x.Id == pfId && !x.IsDeleted)
                .Select(x => new { x.CustomerId, x.UserCreatorID, x.CurrencyType })
                .FirstOrDefaultAsync(ct);
            if (pf == null) return NotFound();

            if (!pf.CustomerId.HasValue)
                return BadRequest("برای این پیش‌فاکتور مشتری مشخص نشده است.");

            if (!await documentAccess.CanCustomerAsync(pf.CustomerId.Value, "View", ct)) return Forbid();

            var payments = db.Accountancies.AsNoTracking()
                .Where(x => x.CustomerId == pf.CustomerId && !x.IsDeleted
                    && x.CurrencyType == pf.CurrencyType && x.Status == AccStatusEnum.تایید_شده
                    && (x.PayType == PayTypeEnum.نقدی || x.PayType == PayTypeEnum.تهاتری
                        || (x.PayType == PayTypeEnum.چکی && x.Vosoled)));

            var visiblePayments = await documentAccess.ApplyAsync(payments, "View", ct);
            if (await payments.AnyAsync(row => !visiblePayments.Any(visible => visible.Id == row.Id), ct)) return Forbid();

            // Include wallet deposits once: assigning a wallet entry to a pre-factor updates the same record.
            var received = await payments.Where(x => x.AccType == AcEnum.واریزی)
                .SumAsync(x => x.credit ?? 0m, ct);
            var refunded = await payments.Where(x => x.AccType == AcEnum.برگشتی)
                .SumAsync(x => x.BackWard ?? 0m, ct);
            var totalPayments = received - refunded;

            // Match the existing ERP treatment of returned invoices.
            var invoices = db.Factors.AsNoTracking()
                .Where(x => x.CustomerId == pf.CustomerId && !x.IsDeleted
                    && x.CurrencyType == pf.CurrencyType && x.status == FactorStatus.تایید_شده
                    && !x.Returned && x.ParentReturnedId == null);
            var visibleInvoices = await documentAccess.FactorsAsync(invoices, "View", ct);
            if (await invoices.AnyAsync(row => !visibleInvoices.Any(visible => visible.Id == row.Id), ct)) return Forbid();
            var totalInvoices = await invoices.SumAsync(x => x.SumTotalAmount + x.TotalTax - x.Discount, ct);

            return Ok(new { totalPayments, customerBalance = totalInvoices - totalPayments });
        }

        [Authorize]
        public async Task<IActionResult> GetDetailAmount(Guid? cusId)
        {
            if (documentAccess.IsEnforced("PreFactor") || documentAccess.IsEnforced("Factor"))
            {
                if (!cusId.HasValue || !await CanLinkedCustomerAsync(cusId.Value)) return Forbid();
                var pfs = db.PreFactors.AsNoTracking().Where(p => p.CustomerId == cusId);
                var fs = db.Factors.AsNoTracking().Where(f => f.CustomerId == cusId);
                var visiblePfs = await documentAccess.PreFactorsAsync(pfs, "View", AccessCt);
                var visibleFs = await documentAccess.FactorsAsync(fs, "View", AccessCt);
                // A balance is an all-record total. Never present a partial ledger as the real balance.
                if (await pfs.AnyAsync(p => !visiblePfs.Any(v => v.Id == p.Id), AccessCt) ||
                    await fs.AnyAsync(f => !visibleFs.Any(v => v.Id == f.Id), AccessCt)) return Forbid();
            }
            try
            {
                // var date = Convert.ToDateTime("2026-03-21");
                // var pfs = await db.PreFactors.Where(f => f.DateMiladi > date).Select(f => f.Id).ToListAsync();
                var accountancies = await db.Accountancies
                    .NotVosoled()
                    .Where(f => f.CustomerId == cusId)
                    //    .Where(f => pfs.Contains(f.pfid.Value))
                    .ToListAsync();

                var pFacPayment = accountancies.Where(f =>
                    f.InvoiceType == InvoiceTypeEnum.پیش_فاکتور
                    && f.AccType == AcEnum.واریزی
                    && (f.PayType == PayTypeEnum.نقدی || f.PayType == PayTypeEnum.تهاتری)
                    && f.Status == AccStatusEnum.تایید_شده
                    && !f.Wallet
                ).Sum(f => f.credit) ?? 0;

                var returnPayment = accountancies.Where(f =>
                    f.InvoiceType == InvoiceTypeEnum.پیش_فاکتور
                    && f.AccType == AcEnum.برگشتی
                    && f.Status == AccStatusEnum.تایید_شده
                    && !f.Wallet
                ).Sum(f => f.BackWard) ?? 0;

                var allPrePayment = pFacPayment - returnPayment;

                var facIds = await db.Factors.Where(f =>
                        f.CustomerId == cusId
                        && f.status == FactorStatus.تایید_شده
                        && !f.Returned
                        && f.ParentReturnedId == null
                    )
                    //.Where(f => pfs.Contains(f.PfactorID))
                    .Select(f => f.Id)
                    .ToListAsync();

                /*var facAmount = await db.Accountancies.Where(f =>
                    f.InvoiceType == InvoiceTypeEnum.فاکتور
                    && f.fid != null
                    && facIds.Contains(f.fid.Value)
                ).SumAsync(f => f.debit) ?? 0;*/

                var facAmount = accountancies.Where(f =>
                    f.InvoiceType == InvoiceTypeEnum.فاکتور
                    && f.fid != null
                    && facIds.Contains(f.fid.Value)
                ).Sum(f => f.debit) ?? 0;


                var remained = facAmount - allPrePayment > 0 ? facAmount - allPrePayment : 0;

                var wallet = accountancies.Where(f => f.Wallet && f.Status == AccStatusEnum.تایید_شده).Sum(f => f.credit) ?? 0;

                return Ok(new { remained, facAmount, allPrePayment, wallet });
            }
            catch (Exception)
            {
                return BadRequest();
            }
        }


        [Authorize]
        private async Task regAccountancy(PreFactor model)
        {
            try
            {
                var acou = await db.Accountancies.Where(f => f.pfid == model.Id && f.FirstAcc).FirstOrDefaultAsync();
                var cus = await db.Customers.AsNoTracking().Where(f => f.Id == model.CustomerId).FirstOrDefaultAsync();


                if (acou != null)
                {
                    acou.debit = model.PaymentAmount;
                    acou.taxPercent = model.PercentTax;
                    acou.tax = model.TotalTax;
                    acou.discount = model.Discount;
                    acou.ModifyDate = DateTime.Now;
                    acou.ModifyDateTxt = dtService.GetDateTimePersian();

                    //                db.Accountancies.RemoveRange(acou);
                } else
                {
                    Accountancy acD = new Accountancy() {
                        FirstAcc = true,
                        InvoiceType = InvoiceTypeEnum.پیش_فاکتور,
                        InvoiceTypeTxt = InvoiceTypeEnum.پیش_فاکتور.ToString(),
                        AccType = AcEnum.بدهکاری,
                        AccTypeTxt = AcEnum.بدهکاری.ToString(),
                        CustomerId = model.CustomerId != null ? Guid.Parse(model.CustomerId.ToString()) : null,
                        CustomerCode = cus?.CustomerCode,
                        CustomerName = cus != null ? cus.AgentName + ' ' + cus.CompanyName : model.AgentName,
                        debit = model.PaymentAmount,
                        taxPercent = model.PercentTax,
                        tax = model.TotalTax,
                        discount = model.Discount,
                        date = DateTime.Now.ToLocalTime(),
                        dateSh = dtService.GetDateTimePersian(),
                        pfid = model.Id,
                        pfSerialNumber = model.SerialNumber,
                        UserCreatorID = model.UserCreatorID,
                        UserCreator = model.UserCreator,
                        DealId = model.DealId,
                        DealSerialNumber = model.DealSerialNumber,
                    };
                    await db.Accountancies.AddAsync(acD);
                }
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
                throw;
            }
        }

        [Authorize]
        private async Task regAccountancy(Factor model)
        {
            var acou = await db.Accountancies.Where(f => f.fid == model.Id && f.AccType == AcEnum.بدهکاری).FirstOrDefaultAsync();
            var cus = await db.Customers.AsNoTracking().Where(f => f.Id == model.CustomerId).FirstOrDefaultAsync();
            var pf = await db.PreFactors.AsNoTracking().Where(f => f.Id == model.PfactorID).FirstOrDefaultAsync();

            if (acou != null)
            {
                //db.Accountancies.RemoveRange(acou);

                acou.debit = model.SumTotalAmount + model.TotalTax - model.Discount;
                acou.taxPercent = 10;
                acou.tax = model.TotalTax;
                acou.discount = model.Discount;
                acou.ModifyDate = DateTime.Now.ToLocalTime();
                acou.ModifyDateTxt = dtService.GetDateTimePersian();
            } else
            {
                var acD = new Accountancy() {
                    AccType = AcEnum.بدهکاری,
                    AccTypeTxt = AcEnum.بدهکاری.ToString(),
                    InvoiceType = InvoiceTypeEnum.فاکتور,
                    InvoiceTypeTxt = InvoiceTypeEnum.فاکتور.ToString(),

                    CustomerId = model.CustomerId != null ? Guid.Parse(model.CustomerId.ToString()) : null,
                    CustomerCode = cus?.CustomerCode,
                    CustomerName = cus != null ? cus.AgentName + ' ' + cus?.CompanyName : model.AgentName,

                    debit = model.SumTotalAmount + model.TotalTax - model.Discount,
                    taxPercent = 10,
                    tax = model.TotalTax,
                    discount = model.Discount,

                    date = DateTime.Now.ToLocalTime(),
                    dateSh = dtService.GetDateTimePersian(),
                    fid = model.Id,
                    fSerialNumber = model.SerialNumber,

                    pfid = model.PfactorID,
                    pfSerialNumber = model.PfactorSerialNumber,
                    UserCreator = pf.UserCreator,
                    UserCreatorID = pf.UserCreatorID,
                    DealId = model.DealId,
                    DealSerialNumber = model.DealSerialNumber,
                };
                await db.Accountancies.AddAsync(acD);
            }
        }


        [Authorize]
        [HttpGet]
        public async Task<IActionResult> ChangeStatePf(Guid id, int code)
        {
            var action = code switch
            {
                (int)PreFactorEnum.جنس_به_مشتری_تحویل_داده_شد => "Complete",
                (int)PreFactorEnum.در_انتظار_تولید => "UndoComplete",
                _ => null
            };
            if (action == null) return BadRequest();
            if (!await CanPf(action, id)) return Forbid();
            try
            {
                var user = userManager.GetUserAsync(HttpContext.User).Result;

                var oldPf = await db.PreFactors.AsNoTracking().Where(f => f.Id == id).FirstOrDefaultAsync();
                var pf = await db.PreFactors.Where(f => f.Id == id).FirstOrDefaultAsync();
                if (pf == null) return NotFound("پیش‌فاکتور یافت نشد.");
                if (!PreFactorWorkflowRules.CanPerform(pf, action)) return Conflict("مرحله پیش‌فاکتور تغییر کرده است.");
                switch (code)
                {
                    case (int)PreFactorEnum.جنس_به_مشتری_تحویل_داده_شد: // 7
                    {
                        var orderHeads = await db.OrderHeads.Where(f => !f.IsDeleted && f.Prefactor == id && f.Status != OrderHeadStatusEnum.تحویل_شده).ToListAsync(AccessCt);
                        // Complete authorizes the parent transition, not independent child mutations.
                        // Validate the entire affected set before touching any row; ChangeStatus also enforces the financial lock.
                        if (orderHeads.Count > 0)
                        {
                            var allowed = await documentAccess.AllowedIdsAsync("OrderHead", "ChangeStatus", orderHeads.Select(row => row.Id), AccessCt);
                            if (orderHeads.Any(row => !allowed.Contains(row.Id)))
                                return Forbid();
                        }
                        foreach (var oh in orderHeads)
                        {
                            var oldOh = (CRM.Core.Domain.Orders.Entities.OrderHead)db.Entry(oh).OriginalValues.ToObject();
                            oh.Status = OrderHeadStatusEnum.تحویل_شده;
                            oh.ModifyDate = DateTime.Now;
                            oh.ModifyDateTxt = dtService.GetDateTimePersian();
                            oh.UserModify = user.FullName;
                            oh.UserModifyID = user.Id;

                            await _logSystemService.LogChange(oldOh, oh, LogActionEnum.ویرایش, user);
                        }

                        break;
                    }
                }


                pf.PrePftype = pf.Pftype;
                pf.Pftype = code;
                pf.PftypeTxt = Service.GetTypeTxtPfactor(code);

                pf.UserModify = user.FullName;
                pf.UserModifyID = user.Id;
                pf.ModifyDate = DateTime.Now;
                pf.ModifyDateTxt = dtService.GetDateTimePersian();


                await _logSystemService.LogChange(oldPf, pf, LogActionEnum.تغییر_وضعیت, user);

                await db.SaveChangesAsync();

                return Ok();
            }
            catch
            {
                return BadRequest();
            }
        }

        [HttpGet]
        public async Task<IActionResult> UpHeadF(Guid Fid)
        {
            if (!await CanF("Edit", Fid)) return Forbid();
            var model = await db.Factors.Where(f => f.Id == Fid).FirstOrDefaultAsync();
            var cus = await db.Customers.AsNoTracking().Where(f => f.Id == model.CustomerId).FirstOrDefaultAsync();
            model.AgentName = cus.AgentName;
            model.AgentMeliCode = cus.AgentMeliCode;
            model.Customer = cus.CompanyName;
            model.Cus_EghtesadiCode = cus.EghtesadiCode;
            model.Cus_NumberRegister = cus.NumberRegister;
            model.Cus_ShenaseMeli = cus.ShenaseMeli;
            model.Cus_PostalCode = cus.PostalCode;
            model.Cus_Mobile = cus.Mobile;
            model.Cus_Tel = cus.Tel;
            model.Cus_Address = cus.Address;

            await db.SaveChangesAsync();
            return Ok();
        }

        [HttpGet]
        public async Task<IActionResult> UpHeadPf(Guid Pfid)
        {
            if (!await CanPf("Edit", Pfid)) return Forbid();
            var model = await db.PreFactors.Where(f => f.Id == Pfid).FirstOrDefaultAsync();
            var cus = await db.Customers.AsNoTracking().Where(f => f.Id == model.CustomerId).FirstOrDefaultAsync();
            if (cus != null)
            {
                model.AgentName = cus.AgentName?.Trim();
                model.AgentMeliCode = cus.AgentMeliCode;
                model.Customer = cus.CompanyName?.Trim();
                model.CustomerCode = cus.CustomerCode;
                model.Cus_EghtesadiCode = cus.EghtesadiCode;
                model.Cus_NumberRegister = cus.NumberRegister;
                model.Cus_ShenaseMeli = cus.ShenaseMeli;
                model.Cus_PostalCode = cus.PostalCode;
                model.Cus_Mobile = cus.Mobile;
                model.Cus_Tel = cus.Tel;
                model.Cus_Address = cus.Address;
                model.Cus_Juridical = cus.Juridical;
            } else
            {
                var deal = await db.Deals.AsNoTracking().Where(f => f.Id == model.DealId).FirstOrDefaultAsync();
                if (deal == null) return Ok();

                model.AgentName = deal.CustomerName?.Trim();
                model.Cus_Mobile = deal.MobileNumber;
                model.Cus_Juridical = deal.CusJuridical;
                model.Customer = deal.CusCompanyName;
                model.AgentMeliCode = deal.CusMelliCode;
                model.Cus_Tel = deal.CusTel;
                model.Cus_EghtesadiCode = deal.CusEghtesadiCode;
                model.Cus_NumberRegister = deal.CusNumberRegister;
                model.Cus_ShenaseMeli = deal.CusShenaseMeli;
                model.Cus_Address = deal.CusAddress;
                model.Cus_PostalCode = deal.CusPostalCode;
            }

            await db.SaveChangesAsync();
            return Ok();
        }


        [Authorize]
        [HttpPost]
        public async Task<IActionResult> AddPrefactor([FromBody] PreFactor model)
        {
            if (model == null) return BadRequest();
            if (documentAccess.IsEnforced("PreFactor"))
            {
                if (model.Id == Guid.Empty)
                {
                    if (!await HasDocument("PreFactor", "Create")) return Forbid();
                    // A client cannot create a document already assigned, approved or deleted.
                    model.IsDeleted = false;
                    model.UserTaminId = null;
                    model.UserTaminTxt = null;
                    model.AcceptedFinancial = null;
                    model.AcceptedManagingDirector = null;
                    model.AcceptedDate = null;
                    model.AcceptedDateTxt = null;
                    model.Signature = null;
                    model.SignatureDes = null;
                    model.Emza = null;
                    model.HasReturned = false;
                    model.ReturnFromPftype = null;
                }
                else
                {
                    if (!await CanPf("Edit", model.Id)) return Forbid();
                    var persisted = await db.PreFactors.AsNoTracking().SingleOrDefaultAsync(p => p.Id == model.Id, AccessCt);
                    if (persisted == null) return NotFound();
                    // General Edit must never be used to change owners, approvals, workflow or identity.
                    model.UserCreatorID = persisted.UserCreatorID;
                    model.UserCreator = persisted.UserCreator;
                    model.UserTaminId = persisted.UserTaminId;
                    model.UserTaminTxt = persisted.UserTaminTxt;
                    model.CustomerId = persisted.CustomerId;
                    model.CustomerCode = persisted.CustomerCode;
                    model.DealId = persisted.DealId;
                    model.DealSerialNumber = persisted.DealSerialNumber;
                    model.IsDeleted = persisted.IsDeleted;
                    model.Pftype = persisted.Pftype;
                    model.PftypeTxt = persisted.PftypeTxt;
                    model.PrePftype = persisted.PrePftype;
                    model.PftypeChangeDate = persisted.PftypeChangeDate;
                    model.PftypeChangeDateTxt = persisted.PftypeChangeDateTxt;
                    model.FinancialStep = persisted.FinancialStep;
                    model.Accepted = persisted.Accepted;
                    model.AcceptedTerms = persisted.AcceptedTerms;
                    model.AcceptedFinancial = persisted.AcceptedFinancial;
                    model.AcceptedManagingDirector = persisted.AcceptedManagingDirector;
                    model.AcceptedDate = persisted.AcceptedDate;
                    model.AcceptedDateTxt = persisted.AcceptedDateTxt;
                    model.Signature = persisted.Signature;
                    model.SignatureDes = persisted.SignatureDes;
                    model.Emza = persisted.Emza;
                    model.HasReturned = persisted.HasReturned;
                    model.ReturnFromPftype = persisted.ReturnFromPftype;
                }
                // A submitted existing ID must belong to an active child of this document.
                model.Deal = null;
                model.CustomerEntity = null;
                model.Factors = null;
                var descriptionIds = model.Descriptions?.Where(x => x.Id.HasValue && x.Id.Value > 0).Select(x => x.Id.Value).Distinct().ToArray() ?? Array.Empty<int>();
                if (descriptionIds.Length > 0 && await db.PreFactorDescriptions.AsNoTracking().CountAsync(x =>
                    x.Id.HasValue && descriptionIds.Contains(x.Id.Value) && x.PrefactorId == model.Id, AccessCt) != descriptionIds.Length) return Forbid();
                if (model.PreFactorItems == null) return BadRequest();
                var existingItemIds = model.PreFactorItems.Where(x => x.Id != Guid.Empty).Select(x => x.Id).Distinct().ToArray();
                if (existingItemIds.Length > 0 && await db.PreFactorItems.AsNoTracking().CountAsync(
                        x => existingItemIds.Contains(x.Id) && x.PrefactorId == model.Id, AccessCt) != existingItemIds.Length)
                    return Forbid();
                if (model.Id == Guid.Empty)
                {
                    if (model.DealId.HasValue && !await CanLinkedDealAsync(model.DealId.Value)) return Forbid();
                    if (model.CustomerId.HasValue && !await CanLinkedCustomerAsync(model.CustomerId.Value)) return Forbid();
                }
            }
            await using var transAction = await db.Database.BeginTransactionAsync();
            try
            {
                var user = await userManager.GetUserAsync(HttpContext.User);
                var cus = await db.Customers.Where(f => f.Id == model.CustomerId).FirstOrDefaultAsync();
                var deal = await db.Deals.Where(f => f.Id == model.DealId).FirstOrDefaultAsync();
                var setting = await db.ASettings.AsNoTracking().FirstAsync();

                if (deal?.FinancialStatus == DealFinancialStausEnum.تایید_شده)
                {
                    return Conflict("سفارش مربوط به این پیش‌فاکتور تایید مالی شده است");
                }

                var isNewPrefactor = false;
                PreFactor oldModel = null;


                // Existing document snapshots remain editable with document permissions.
                // New or changed catalog links require the corresponding catalog view grant.
                var activeItems = model.PreFactorItems.Where(item => !item.IsDeleted).ToList();
                var existingItems = model.Id == Guid.Empty
                    ? new System.Collections.Generic.Dictionary<Guid, PreFactorItem>()
                    : await db.PreFactorItems.AsNoTracking().Where(item => item.PrefactorId == model.Id && !item.IsDeleted)
                        .ToDictionaryAsync(item => item.Id, AccessCt);
                var canSelectProduct = await HasDocument("Product", "View");
                var canSelectGroup = await HasDocument("ProductGroup", "View");
                var productIds = activeItems.Where(item => item.ProductCode.HasValue)
                    .Select(item => item.ProductCode.Value).Distinct().ToArray();
                var groupIds = activeItems.Where(item => item.ProductGroup.HasValue)
                    .Select(item => item.ProductGroup.Value).Distinct().ToArray();
                var products = await db.Products.AsNoTracking().Where(product => !product.IsDeleted && productIds.Contains(product.Id))
                    .Select(product => new { product.Id, product.IsInProduction, product.Title }).ToDictionaryAsync(product => product.Id, AccessCt);
                var groups = await db.ProductGroups.AsNoTracking().Where(group => groupIds.Contains(group.Id))
                    .Select(group => new { group.Id, group.GroupName }).ToDictionaryAsync(group => group.Id, AccessCt);
                foreach (var item in activeItems)
                {
                    existingItems.TryGetValue(item.Id, out var previous);
                    var changedProduct = previous == null || previous.ProductCode != item.ProductCode;
                    var changedGroup = previous == null || previous.ProductGroup != item.ProductGroup;
                    if (changedProduct && item.ProductCode.HasValue && !canSelectProduct) return Forbid();
                    if (changedGroup && item.ProductGroup.HasValue && !canSelectGroup) return Forbid();
                    if (documentAccess.IsEnforced("Product") && !changedProduct && previous != null && !canSelectProduct)
                        item.ProductSmallName = previous.ProductSmallName;
                    if (item.ProductCode.HasValue && products.TryGetValue(item.ProductCode.Value, out var product))
                    {
                        item.IsInProduction = !canSelectProduct && previous != null ? previous.IsInProduction : product.IsInProduction;
                        if (documentAccess.IsEnforced("Product") && changedProduct)
                            item.ProductSmallName = product.Title;
                    }
                    else if (!changedProduct && previous != null)
                        item.IsInProduction = previous.IsInProduction;
                    else
                        return BadRequest("کالای انتخاب‌شده معتبر نیست.");
                    if (!documentAccess.IsEnforced("ProductGroup")) continue;
                    if (item.ProductGroup.HasValue && canSelectGroup && groups.TryGetValue(item.ProductGroup.Value, out var group))
                        item.ProductGroupTxt = group.GroupName;
                    else if (!changedGroup && previous != null)
                        item.ProductGroupTxt = previous.ProductGroupTxt;
                    else if (item.ProductGroup.HasValue)
                        return BadRequest("گروه کالای انتخاب‌شده معتبر نیست.");
                    else
                        item.ProductGroupTxt = null;
                }


                var deletedItems = model.PreFactorItems.Where(f => f.IsDeleted).Select(f => f.Id).ToList();
                if (deletedItems.Count > 0)
                {
                    var supplies = await db.Supplies.Where(f => deletedItems.Contains(f.PfItemId.Value)).ToListAsync();
                    foreach (var supply in supplies)
                        supply?.IsDeleted = true;
                }


                if (model.Id == Guid.Empty)
                {
                    isNewPrefactor = true;

                    model.UserCreatorID = user.Id;
                    model.UserCreator = user.FullName;

                    if (model.PreFactorItems.Any(f => f.Printable == 1))
                    {
                        model.Descriptions?.Add(new PreFactorDescription() {
                            Text = "اختلاف رنگ 10 الی 15 درصدی در چاپ طبیعی می باشد.",
                            PrefactorId = model.Id
                        });
                    }

                    if (cus != null)
                    {
                        model.AgentName = cus.AgentName?.Trim();
                        model.AgentMeliCode = cus.AgentMeliCode;
                        model.Customer = cus.CompanyName?.Trim();
                        model.CustomerCode = cus.CustomerCode;
                        model.Cus_EghtesadiCode = cus.EghtesadiCode;
                        model.Cus_NumberRegister = cus.NumberRegister;
                        model.Cus_ShenaseMeli = cus.ShenaseMeli;
                        model.Cus_PostalCode = cus.PostalCode;
                        model.Cus_Mobile = cus.Mobile;
                        model.Cus_Tel = cus.Tel;
                        model.Cus_Address = cus.Address;
                        model.Cus_Juridical = cus.Juridical;
                    } else if (deal != null)
                    {
                        model.AgentName = deal.CustomerName?.Trim();
                        model.AgentMeliCode = deal.CusMelliCode;
                        model.Customer = deal.CusCompanyName;
                        model.Cus_Mobile = deal.MobileNumber;
                        model.Cus_Juridical = deal.CusJuridical;
                        model.Cus_Tel = deal.CusTel;
                        model.Cus_EghtesadiCode = deal.CusEghtesadiCode;
                        model.Cus_NumberRegister = deal.CusNumberRegister;
                        model.Cus_ShenaseMeli = deal.CusShenaseMeli;
                        model.Cus_Address = deal.CusAddress;
                        model.Cus_PostalCode = deal.CusPostalCode;
                    }
                } else
                {
                    oldModel = await db.PreFactors.AsNoTracking().Where(f => f.Id == model.Id)
                        .Include(f => f.PreFactorItems)
                        .Include(f => f.Descriptions)
                        .FirstOrDefaultAsync();

                    model.UserModifyID = user.Id;
                    model.UserModify = user.FullName;
                    model.ModifyDate = DateTime.Now;
                    model.ModifyDateTxt = dtService.GetDateTimePersian();
                }


                model.DateMiladi = dtService.GetDateMiladi(model.Date);
                model.ValidityDateMiladi = dtService.GetDateMiladi(model.ValidityDade);


                model = await checkPrefactor(model);
                model = Service.UpdatePaymentAmount(model, setting.TaxPercent, setting.TaxAfterDiscount);
                if (!isNewPrefactor && (model.Pftype is (int)PreFactorEnum.در_انتظار_تایید_مدیر_فروش or (int)PreFactorEnum.در_انتظار_تولید
                    or (int)PreFactorEnum.جنس_به_مشتری_تحویل_داده_شد))
                    await regAccountancy(model);

                db.PreFactors.Update(model);
                db.Entry(model).Property(f => f.SerialNumber).IsModified = false;

                model.ModifyDate = DateTime.Now;
                model.ModifyDateTxt = dtService.GetDateTimePersian();

                if (cus != null)
                {
                    cus.ModifyDate = DateTime.Now;
                    cus.ModifyDateTxt = dtService.GetDateTimePersian();
                }

                if (deal != null)
                {
                    deal.ModifyDate = DateTime.Now;
                    deal.ModifyDateTxt = dtService.GetDateTimePersian();
                }

                if (isNewPrefactor)
                {
                    await db.SaveChangesAsync();
                    await db.Entry(model).ReloadAsync();
                    await _logSystemService.LogChange(model, null, LogActionEnum.ثبت, user);
                } else
                {
                    await _logSystemService.LogChange(oldModel, model, LogActionEnum.ویرایش, user, ["Descriptions", "PreFactorItems"]);
                }


                await db.SaveChangesAsync();
                await transAction.CommitAsync();
                return Ok(new { id = model.Id });
            }
            catch (Exception e)
            {
                await transAction.RollbackAsync();
                return BadRequest();
            }
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> AddFactor([FromBody] Factor model, [FromQuery] bool unlinkSepidar = false)
        {
            if (!ModelState.IsValid) return ValidationProblem(ModelState);
            if (model == null) return BadRequest("اطلاعات فاکتور دریافت نشد یا نامعتبر است.");
            if (model.FactorItems == null || !model.FactorItems.Any(item => !item.IsDeleted))
                return BadRequest("فاکتور خالی است.");
            if (documentAccess.IsEnforced("Factor"))
            {
                if (model.Id == Guid.Empty)
                {
                    if (!await HasDocument("Factor", "Create")) return Forbid();
                }
                else
                {
                    if (!await CanF("Edit", model.Id)) return Forbid();
                    var persisted = await db.Factors.AsNoTracking().SingleOrDefaultAsync(f => f.Id == model.Id, AccessCt);
                    if (persisted == null) return NotFound();
                    model.PfactorID = persisted.PfactorID;
                    model.PfactorSerialNumber = persisted.PfactorSerialNumber;
                    model.CustomerId = persisted.CustomerId;
                    model.CustomerCode = persisted.CustomerCode;
                    model.DealId = persisted.DealId;
                    model.DealSerialNumber = persisted.DealSerialNumber;
                    model.SelerId = persisted.SelerId;
                    model.SelerFullName = persisted.SelerFullName;
                    model.UserCreatorID = persisted.UserCreatorID;
                    model.UserCreator = persisted.UserCreator;
                    model.UserTaminId = persisted.UserTaminId;
                    model.UserTaminTxt = persisted.UserTaminTxt;
                    model.IsDeleted = persisted.IsDeleted;
                    model.status = persisted.status;
                    model.statusTxt = persisted.statusTxt;
                    model.Returned = persisted.Returned;
                    model.ParentReturnedId = persisted.ParentReturnedId;
                    if (!await HasDocument("Factor", "EditFinancial"))
                    {
                        model.SepidarId = persisted.SepidarId;
                        model.SnFinancial = persisted.SnFinancial;
                    }
                }
                if (model.Id == Guid.Empty)
                {
                    model.IsDeleted = false;
                    model.Returned = false;
                    model.status = FactorStatus.در_دست_تایید;
                    model.statusTxt = nameof(FactorStatus.در_دست_تایید).Replace("_", " ");
                    model.SepidarId = null;
                    model.SnFinancial = null;
                }
                if (model.ParentReturnedId.HasValue && !await CanF("Edit", model.ParentReturnedId.Value)) return Forbid();
                if (unlinkSepidar && !await HasDocument("Factor", "EditFinancial")) return Forbid();
                model.Deal = null;
                var descriptionIds = model.Descriptions?.Where(x => x.Id.HasValue && x.Id.Value > 0).Select(x => x.Id.Value).Distinct().ToArray() ?? Array.Empty<int>();
                if (descriptionIds.Length > 0 && await db.FactorDescriptions.AsNoTracking().CountAsync(x =>
                    x.Id.HasValue && descriptionIds.Contains(x.Id.Value) && x.factorId == model.Id, AccessCt) != descriptionIds.Length) return Forbid();
                if (model.FactorItems == null) return BadRequest();
                var existingItemIds = model.FactorItems.Where(x => x.Id != Guid.Empty).Select(x => x.Id).Distinct().ToArray();
                if (existingItemIds.Length > 0 && await db.FactorItems.AsNoTracking().CountAsync(
                        x => existingItemIds.Contains(x.Id) && x.factorId == model.Id, AccessCt) != existingItemIds.Length)
                    return Forbid();
                if (model.Id == Guid.Empty)
                {
                    if (model.DealId.HasValue && !await CanLinkedDealAsync(model.DealId.Value)) return Forbid();
                    if (model.CustomerId.HasValue && !await CanLinkedCustomerAsync(model.CustomerId.Value)) return Forbid();
                }
            }
            if (model.Id == Guid.Empty && !await CanPf("View", model.PfactorID)) return Forbid();
            if (model == null) return BadRequest();

            await using var transAction = await db.Database.BeginTransactionAsync();


            try
            {
                var user = await userManager.GetUserAsync(HttpContext.User);
                var setting = await db.ASettings.AsNoTracking().FirstOrDefaultAsync();
                var cus = await db.Customers.AsTracking().FirstOrDefaultAsync(f => f.Id == model.CustomerId);
                var pf = await db.PreFactors.AsNoTracking().FirstOrDefaultAsync(f => f.Id == model.PfactorID);
                if (documentAccess.IsEnforced("Factor") && pf == null) return NotFound("پیش‌فاکتور یافت نشد.");
                if (model.Id == Guid.Empty && (pf == null || !PreFactorWorkflowRules.CanPerform(pf, "CreateFactor")))
                    return Conflict("صدور فاکتور پیش از تایید مالی پیش‌فاکتور مجاز نیست.");
                if (documentAccess.IsEnforced("Factor") && pf != null)
                {
                    if (model.CustomerId != pf.CustomerId || model.DealId != pf.DealId) return Forbid();
                    model.PfactorSerialNumber = pf.SerialNumber;
                    model.UserTaminId = pf.UserTaminId;
                    model.UserTaminTxt = pf.UserTaminTxt;
                }

                //deal Not Tracking
                var deal = await db.Deals.AsNoTracking().FirstOrDefaultAsync(f => f.Id == model.DealId);

                bool isNewFactor;
                Factor oldModel = null;
                var isReturnFactor = model.ParentReturnedId != null;

                if (setting.FactorTowStep == false)
                {
                    model.status = FactorStatus.تایید_شده;
                    model.statusTxt = nameof(FactorStatus.تایید_شده).Replace("_", " ");
                }

                if (model.Id == Guid.Empty)
                {
                    isNewFactor = true;

                    if (isReturnFactor)
                    {
                        var parent = await db.Factors.Where(f => f.Id == model.ParentReturnedId).FirstOrDefaultAsync();
                        parent?.Returned = true;
                    }

                    model.CountNum = 0;
                    model.UserCreatorID = user.Id;
                    model.UserCreator = user.FullName;
                    model.CreateDate = DateTime.Now;
                    model.CreateDateTxt = dtService.GetDateTimePersian();
                    if (string.IsNullOrEmpty(model.Date))
                    {
                        model.Date = dtService.GetDatePersian();
                    }

                    if (cus != null)
                    {
                        model.AgentName = cus.AgentName;
                        model.AgentMeliCode = cus.AgentMeliCode;
                        model.Customer = cus.CompanyName;
                        model.CustomerCode = cus.CustomerCode;
                        model.Cus_EghtesadiCode = cus.EghtesadiCode;
                        model.Cus_NumberRegister = cus.NumberRegister;
                        model.Cus_ShenaseMeli = cus.ShenaseMeli;
                        model.Cus_PostalCode = cus.PostalCode;
                        model.Cus_Mobile = cus.Mobile;
                        model.Cus_Tel = cus.Tel;
                        model.Cus_Address = cus.Address;
                    } else
                    {
                        model.AgentName = deal.CustomerName;
                        model.Cus_Mobile = deal.MobileNumber;
                    }
                } else
                {
                    isNewFactor = false;
                    oldModel = await db.Factors.AsNoTracking().Where(f => f.Id == model.Id)
                        .Include(f => f.FactorItems)
                        .Include(f => f.Descriptions)
                        .FirstOrDefaultAsync();

                    if (oldModel == null) return NotFound("فاکتور پیدا نشد.");
                    if (model.status != oldModel.status && model.status != FactorStatus.تایید_شده
                        && await IsExternalFactorStatusLockedAsync(model.Id))
                        return Conflict(ExternalFactorStatusLockedMessage);

                    model.UserModifyID = user.Id;
                    model.UserModify = user.FullName;


                    if (unlinkSepidar)
                    {
                        model.SepidarId = null;
                        model.SnFinancial = null;
                    }

                    if (setting.Sepidar == true && model.SepidarId != null)
                    {
                        var sF = await sepidar1Service.GetInvoiceAsync(model.SepidarId);
                        if (sF == null) return Ok(new { status = 201 });

                        model.DateMiladi = sF.Date;
                        model.Date = sF.DateTXT;
                    }
                }

                if (pf != null)
                {
                    model.SelerFullName = pf.UserCreator;
                    model.SelerId = pf.UserCreatorID;
                    model.DealId = pf.DealId;
                    model.DealSerialNumber = pf.DealSerialNumber;
                }

                model.ModifyDate = DateTime.Now;
                model.ModifyDateTxt = dtService.GetDateTimePersian();
                model.DateMiladi = dtService.GetDateMiladi(model.Date);

                model = Service.UpdatePaymentAmount(model, setting.TaxPercent, setting.TaxAfterDiscount);

                if (deal.Status == DealStatusEnum.باز || deal.Status == DealStatusEnum.بسته || deal.Status == DealStatusEnum.ناموفق)
                {
                    //deal Tracking
                    deal = await db.Deals.FirstOrDefaultAsync(f => f.Id == model.DealId);
                    deal.Status = DealStatusEnum.موفق;
                    deal.ModifyDate = DateTime.Now;
                    deal.ModifyDateTxt = dtService.GetDateTimePersian();
                }


                db.Factors.Update(model);
                db.Entry(model).Property(f => f.SerialNumber).IsModified = false;

                await db.SaveChangesAsync();
                await db.Entry(model).ReloadAsync();
                if (!isReturnFactor)
                {
                    await regAccountancy(model);
                }

                if (cus != null)
                {
                    cus.ModifyDate = DateTime.Now;
                    cus.ModifyDateTxt = dtService.GetDateTimePersian();
                    cus.Success = await genService.IsCustomerActive(model.CustomerId);
                    cus.Export = await genService.IsCustomerExport(model.CustomerId);
                }

                if (isNewFactor)
                {
                    await _logSystemService.LogChange(model, null, LogActionEnum.ثبت, user);

                    var title = isReturnFactor ? "فاکتور برگشتی" : "فاکتور جدید";
                    var cusTxt = $"{model.Customer} ({model.AgentName})".Trim();
                    var message =
                        $"یک {title} به شماره سریال {model.SerialNumber} برای پیش‌فاکتور {model.PfactorSerialNumber} ،مشتری {cusTxt} ثبت شد.";
                    var sources = new List<RecordAccessTarget> { new("Factor", model.Id) };
                    if (model.PfactorID != Guid.Empty) sources.Add(new("PreFactor", model.PfactorID));
                    if (model.CustomerId is Guid customerId) sources.Add(new("Customer", customerId));
                    var recipients = await documentAccess.AllowedRecipientsAsync([model.SelerId], sources, AccessCt);
                    if (recipients.Count != 0)
                    {
                        if ((await documentAccess.AllowedRecipientsAsync([model.SelerId], [new("Email")], AccessCt)).Count != 0)
                            await genService.AddEmail(title, message, user, model.SelerId, model.SelerFullName, EntityTypeEnum.Factor, model.Id);
                        await hub.Clients.User(model.SelerId).SendAsync("notifInfo", message, "/Email/Index", AccessCt);
                    }

                    pushQueue.Enqueue(new PushQueueItem {
                        UserId = pf?.UserCreatorID ?? model.SelerId,
                        Sources = sources.ToArray(),
                        Title = title,
                        Body = $"{title} شماره {model.SerialNumber} برای مشتری {cusTxt} ثبت شد.",
                        Url = "/Email/Index",
                        Tag = "f" + model.SerialNumber
                    });
                } else
                {
                    await _logSystemService.LogChange(oldModel, model, LogActionEnum.ویرایش, user, ["Descriptions", "FactorItems"]);
                }

                if (deal != null)
                {
                    deal.ModifyDate = DateTime.Now;
                    deal.ModifyDateTxt = dtService.GetDateTimePersian();
                }

                await db.SaveChangesAsync();
                await transAction.CommitAsync();
                return Ok(new { status = 200 });
            }
            catch (Exception e)
            {
                await transAction.RollbackAsync();
                return BadRequest();
            }
        }

        [Authorize, HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> UtaminReg(Guid pfId, Guid usId)
        {
            if (!await CanPf("AssignTamin", pfId)) return Forbid();
            var user = await userManager.GetUserAsync(HttpContext.User);
            var oldPf = await db.PreFactors.AsNoTracking().Where(f => f.Id == pfId).FirstOrDefaultAsync();
            var pf = await db.PreFactors.Where(f => f.Id == pfId).Include(f => f.CustomerEntity).FirstOrDefaultAsync();
            if (pf == null) return NotFound("پیش‌فاکتور یافت نشد.");
            if (!PreFactorWorkflowRules.CanPerform(pf, "AssignTamin")) return Conflict("مرحله پیش‌فاکتور برای این عملیات مجاز نیست.");
            var userTamin = await udb.Users.AsNoTracking().Where(f => f.Id == usId.ToString()).FirstOrDefaultAsync();
            if (userTamin == null) return BadRequest("کارشناس تامین یافت نشد.");

            pf.PrePftype = pf.Pftype;
            pf.Pftype = (int)PreFactorEnum.در_انتظار_تایید_مسئول_تامین;
            pf.PftypeTxt = Service.GetTypeTxtPfactor(pf.Pftype);

            pf.UserTaminId = usId;
            pf.UserTaminTxt = userTamin.FullName;
            pf.ModifyDate = DateTime.Now;
            pf.ModifyDateTxt = dtService.GetDateTimePersian();
            pf.UserModify = user.FullName;
            pf.UserModifyID = user.Id;

            pf.CommentText = null;

            await _logSystemService.LogChange(oldPf, pf, LogActionEnum.تغییر_وضعیت, user);

            if (!await documentAccess.IsWriteAuthorityCurrentAsync(AccessCt)) return Forbid();
            await db.SaveChangesAsync(AccessCt);

            await smsQueue.QueueAsync(new SmsJob {
                PatternType = SmsPatternType.AcceptPfactorToTamin,
                RecipientUserId = userTamin.Id,
                PfactorId = pf.Id,
                Mobile = userTamin.PhoneNumber,
                SerialNumber = pf.SerialNumber.ToString(),
                ConnectionId = Request.GetSignalRConnectionId()
            });


            await hub.Clients.All.SendAsync("countOfPendingCartable");
            var cusTxt = pf.CustomerEntity != null ? $"{pf.CustomerEntity.CompanyName} ({pf.CustomerEntity.AgentName})".Trim() : pf.AgentName;

            await NotifyPreFactorAsync(pf, pf.UserTaminId.ToString(), null, "notifActionRequired",
                $"پیش فاکتور <b>{pf.SerialNumber}</b> برای مشتری {cusTxt} توسط <b>{pf.UserCreator}</b> جهت تایید در کارتابل شما قرار گرفت",
                CartableLinks.PreFactorsPath
            );

            pushQueue.Enqueue(new PushQueueItem {

                Sources = PreFactorNotificationSources(pf),
                UserId = pf.UserTaminId.ToString(),
                Title = "تایید پیش‌فاکتور",
                Body = $"پیش‌فاکتور {pf.SerialNumber} برای تایید در کارتابل شما قرار گرفت.",
                Url = CartableLinks.PreFactorsPath,
                Tag = "pf" + pf.SerialNumber
            });
            return Ok();
        }

        [Authorize, HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ResendRegUtamin(Guid pfId, Guid usId)
        {
            if (!await CanPf("AssignTamin", pfId)) return Forbid();
            try
            {
                var pf = await db.PreFactors.AsNoTracking().Where(f => f.Id == pfId).Include(f => f.CustomerEntity).FirstOrDefaultAsync();
                if (pf == null) return NotFound("پیش‌فاکتور یافت نشد.");
                if (!PreFactorWorkflowRules.CanPerform(pf, "ResendTamin")) return Conflict("مرحله پیش‌فاکتور برای این عملیات مجاز نیست.");
                if (pf.UserTaminId != usId) return BadRequest("کارشناس تامین با پیش‌فاکتور مطابقت ندارد.");
                var userTamin = await udb.Users.AsNoTracking().Where(f => f.Id == usId.ToString()).FirstOrDefaultAsync();
                if (userTamin == null) return BadRequest("کارشناس تامین یافت نشد.");

                //await smsServ.SendAcceptPfactorToTamin(userTamin.PhoneNumber, pf.SerialNumber);
                if (!await documentAccess.IsWriteAuthorityCurrentAsync(AccessCt)) return Forbid();
                await smsQueue.QueueAsync(new SmsJob {
                    PatternType = SmsPatternType.AcceptPfactorToTamin,
                    RecipientUserId = userTamin.Id,
                    PfactorId = pf.Id,
                    Mobile = userTamin.PhoneNumber,
                    SerialNumber = pf.SerialNumber.ToString(),
                    ConnectionId = Request.GetSignalRConnectionId()
                });

                var cusTxt = pf.CustomerEntity != null ? $"{pf.CustomerEntity.CompanyName} ({pf.CustomerEntity.AgentName})".Trim() : pf.AgentName;
                await NotifyPreFactorAsync(pf, pf.UserTaminId.ToString(), null, "notifActionRequired",
                    $"پیش فاکتور <b>{pf.SerialNumber}</b> برای مشتری {cusTxt} توسط <b>{pf.UserCreator}</b> جهت تایید در کارتابل شما قرار گرفت",
                    CartableLinks.PreFactorsPath
                );
                pushQueue.Enqueue(new PushQueueItem {
                    Sources = PreFactorNotificationSources(pf),
                    UserId = pf.UserTaminId.ToString(),
                    Title = "تایید پیش‌فاکتور",
                    Body = $"پیش‌فاکتور {pf.SerialNumber} برای تایید در کارتابل شما قرار گرفت.",
                    Url = CartableLinks.PreFactorsPath,
                    Tag = "pf" + pf.SerialNumber
                });
                return Ok();
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
                throw;
            }
        }

        [Authorize]
        [NonAction]
        public async Task<PreFactor> checkPrefactor(PreFactor model)
        {
            if (model.Id == Guid.Empty)
            {
                var set = await db.ASettings.FirstOrDefaultAsync();
                if (set.SmallOffice)
                {
                    model.PrePftype = (int)PreFactorEnum.در_انتظار_ارسال_به_مشتری;
                    model.Pftype = (int)PreFactorEnum.در_انتظار_ارسال_به_مشتری;
                } else
                {
                    model.PrePftype = (int)PreFactorEnum.در_انتظار_واگذاری_به_مسئول_تامین;
                    model.Pftype = (int)PreFactorEnum.در_انتظار_واگذاری_به_مسئول_تامین;
                }

                model.PftypeTxt = Service.GetTypeTxtPfactor(model.Pftype);
                model.Accepted = false;
                model.AcceptedTerms = false;
            }


            if (!model.Accepted && model.ValidityDateMiladi < DateTime.Parse(DateTime.Now.ToShortDateString()))
            {
                model.PrePftype = model.Pftype;
                model.Pftype = (int)PreFactorEnum.فاقد_اعتبار;
                model.PftypeTxt = Service.GetTypeTxtPfactor(model.Pftype);
                model.Accepted = false;
                if (model.AcceptedTerms == true) model.AcceptedTerms = false;
            }


            return model;
        }

        [Authorize]
        [HttpGet]
        public async Task<IActionResult> GetDocumentDescriptionDefaults(BaseDescriptionTypeEnum? type, Guid? documentId = null)
        {
            if (!ModelState.IsValid || type is not (BaseDescriptionTypeEnum.Prefactor or BaseDescriptionTypeEnum.Factor) || documentId == Guid.Empty)
                return BadRequest();
            var entity = type == BaseDescriptionTypeEnum.Prefactor ? "PreFactor" : "Factor";
            if (!await documentAccess.CanReadDescriptionDefaultsAsync(entity, documentId, AccessCt)) return Forbid();
            return Ok(await GetBaseDescriptions(type));
        }

        [Authorize]
        [HttpGet]
        [CatalogPermission("BaseDescription", "View")]
        public async Task<IActionResult> GetItemsDescription(BaseDescriptionTypeEnum? type = null)
        {
            try
            {
                var items = await GetBaseDescriptions(type);
                return Ok(items);
            }
            catch (Exception)
            {
                return BadRequest();
            }
        }


        [CatalogPermission("BaseDescription", "View")]
        public async Task<IActionResult> GetPrefactorTerms()
        {
            try
            {
                var items = await GetBaseDescriptions(BaseDescriptionTypeEnum.PrefactorTerms);
                return Ok(items);
            }
            catch (Exception)
            {
                return BadRequest();
            }
        }

        private async Task<List<BaseDescriptionVModel>> GetBaseDescriptions(BaseDescriptionTypeEnum? type)
        {
            var query = db.BaseDescriptions.AsQueryable();

            if (type.HasValue)
            {
                query = query.Where(f => f.Type == type);
            }

            var items = await query
                .OrderBy(f => f.Order)
                .ThenBy(f => f.Id)
                .Select(f => new BaseDescriptionVModel {
                    Text = f.Text,
                    Official = f.Official,
                    Type = f.Type
                })
                .ToListAsync();

            return items;
        }

        [Authorize]
        public async Task<IActionResult> DelFactor(Guid id)
        {
            if (!await CanF("Delete", id)) return Forbid();
            AppUser user = await userManager.GetUserAsync(HttpContext.User);
            var item = await db.Factors.Where(f => f.Id == id).FirstOrDefaultAsync();

            if (item == null) return NotFound("فاکتور پیدا نشد.");
            if (await IsExternalFactorStatusLockedAsync(id))
                return Conflict(ExternalFactorStatusLockedMessage);
            await _logSystemService.LogChange(item, null, LogActionEnum.حذف, user);

            item.IsDeleted = true;
            item.UserModify = user.FullName;
            item.UserModifyID = user.Id;
            item.ModifyDate = DateTime.Now;
            item.ModifyDateTxt = dtService.GetDateTimePersian();

            if (item.ParentReturnedId != null)
            {
                var returnedF = await db.Factors.FirstOrDefaultAsync(f => f.Id == item.ParentReturnedId);
                returnedF?.Returned = false;
            }

            var ac = await db.Accountancies.Where(f => f.fid == id).FirstOrDefaultAsync();
            if (ac != null)
                ac.IsDeleted = true;
            await db.SaveChangesAsync();
            var preFactorId = item.PfactorID != Guid.Empty && await CanPf("View", item.PfactorID)
                ? (Guid?)item.PfactorID : null;
            return Ok(new { preFactorId });
        }


        [Authorize]
        [HttpGet]
        public async Task<IActionResult> GetPreFactorDeleteImpact(Guid id)
        {
            if (!await CanPf("Delete", id)) return Forbid();
            var impact = await db.PreFactors.AsNoTracking().Where(p => p.Id == id && !p.IsDeleted)
                .Select(p => new
                {
                    factors = db.Factors.Count(f => f.PfactorID == p.Id && !f.IsDeleted),
                    orders = db.OrderHeads.Count(o => o.Prefactor == p.Id && !o.IsDeleted),
                    statements = db.Accountancies.Count(a => a.pfid == p.Id && !a.IsDeleted &&
                        a.InvoiceType == InvoiceTypeEnum.پیش_فاکتور &&
                        (a.AccType == AcEnum.واریزی || a.AccType == AcEnum.برگشتی))
                }).FirstOrDefaultAsync(AccessCt);
            return impact == null ? NotFound() : Ok(impact);
        }

        [Authorize]
        [HttpDelete]
        public async Task<IActionResult> DelPreFactor(Guid id)
        {
            if (!await CanPf("Delete", id)) return Forbid();
            var user = await userManager.GetUserAsync(HttpContext.User);
            var pf = await db.PreFactors.Where(f => f.Id == id).FirstOrDefaultAsync();
            if (pf == null) return NotFound();
            if (!await documentAccess.AllowsPreFactorAsync(pf, "Delete", AccessCt) ||
                !await documentAccess.IsWriteAuthorityCurrentAsync(AccessCt)) return Forbid();

            await preFactorService.DeletePreFactor(pf, user);
            await db.SaveChangesAsync();
            return Ok();
        }


        [Authorize]
        [HttpGet]
        public async Task<IActionResult> GetPFactor(Guid id, bool includePricingActions = false)
        {
            if (!await CanPf("View", id)) return Forbid();
            var data = await db.PreFactors
                .Include(f => f.PreFactorItems)
                .Include(f => f.Descriptions)
                .Where(f => f.Id == id).FirstOrDefaultAsync();
            if (includePricingActions && data != null)
            {
                var canEditSalesAmount = await CanPf("EditSalesAmount", id) && PreFactorWorkflowRules.CanPerform(data, "EditSalesAmount");
                var canApproveTamin = await CanPf("ApproveTamin", id) && PreFactorWorkflowRules.CanPerform(data, "ApproveTamin");
                return Ok(new { preFactor = data, canEditSalesAmount, canApproveTamin });
            }
            return Ok(data);
        }


        [Authorize]
        [HttpGet]
        public async Task<IActionResult> GetPFactorItems(Guid id)
        {
            if (!await CanPf("View", id)) return Forbid();
            var preFactor = await db.PreFactors.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id);

            var data = await db.PreFactorItems.AsNoTracking()
                .Where(f => f.PrefactorId == id && f.IsInProduction)
                .Select(i => new {
                    preFactorItemId = i.Id,
                    i.Product,
                    i.ProductSmallName,
                    i.UnitTxt,
                    i.Unit,
                    i.ProductCode,
                    i.ProductGroup,
                    i.ProductGroupTxt,
                    weight = i.WeightCount
                })
                .ToListAsync();

            var model = new {
                Orders = data,
                CustomerTxt = $"{preFactor.Customer} {preFactor.AgentName}".Trim(),
                prefactorSer = preFactor.SerialNumber,
                preFactor.UserCreator,
                preFactor.UserTaminTxt,
                preFactor.UserTaminId,
                preFactor.CustomerCode,
                OrderDate = dtService.GetDatePersian(),
            };

            return Ok(new[] { model });
        }

        [Authorize]
        [HttpGet]
        public async Task<IActionResult> GetPFactorItemsGroupBySuppliers(Guid id)
        {
            if (!await CanPf("View", id)) return Forbid();
            try
            {
                var preFactor = await db.PreFactors.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id);


                var customerTxt = $"{preFactor.Customer} {preFactor.AgentName}".Trim();
                var prefactorSer = preFactor.SerialNumber;
                var userCreator = preFactor.UserCreator;
                var userTaminTxt = preFactor.UserTaminTxt;
                var userTaminId = preFactor.UserTaminId;
                var customerCode = preFactor.CustomerCode;
                var orderDate = dtService.GetDatePersian();

                var data = await (
                    from i in db.PreFactorItems.AsNoTracking()
                    join s in db.Supplies.AsNoTracking()
                        on i.Id equals s.PfItemId
                    where s.PfId == id && i.IsInProduction
                    group new { i, s } by new { s.SupplierId, s.SupplierTxt }
                    into g
                    select new {
                        g.Key.SupplierId,
                        g.Key.SupplierTxt,
                        CustomerTxt = customerTxt,
                        PrefactorSer = prefactorSer,
                        UserCreator = userCreator,
                        UserTaminTxt = userTaminTxt,
                        UserTaminId = userTaminId,
                        CustomerCode = customerCode,
                        OrderDate = orderDate,
                        Orders = g.Select(x => new {
                            preFactorItemId = x.i.Id,
                            x.i.Product,
                            x.i.ProductSmallName,
                            x.i.UnitTxt,
                            x.i.Unit,
                            x.i.ProductCode,
                            x.i.ProductGroup,
                            x.i.ProductGroupTxt,
                            x.s.Weight
                        }).ToList(),
                    }
                ).ToListAsync();

                return Ok(data);
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
                throw;
            }
        }


        [Authorize]
        [HttpPost]
        public async Task<IActionResult> UpdateFactorFinancial([FromBody] FactorFinancialVModel model)
        {
            if (model == null) return BadRequest();
            if (!await CanF("EditFinancial", model.CrmFactorId)) return Forbid();
            try
            {
                var user = await userManager.GetUserAsync(HttpContext.User);

                var sepidar = await sepidar1Service.GetInvoiceSummaryAsync(model.SepidarId);
                var factor = await db.Factors.FirstOrDefaultAsync(f => f.Id == model.CrmFactorId);

                factor.DateMiladi = sepidar.Date;
                factor.Date = sepidar.DateTXT;
                factor.SepidarId = sepidar.InvoiceId;
                factor.SnFinancial = sepidar.Number.ToString();

                factor.UserModify = user.FullName;
                factor.UserModifyID = user.Id;
                factor.ModifyDate = DateTime.Now;
                factor.ModifyDateTxt = dtService.GetDateTimePersian();


                var customer = await db.Customers.FirstOrDefaultAsync(f => f.Id == factor.CustomerId);
                if (customer == null) return NotFound("خطا: مشتری این فاکتور در سیستم یافت نشد. لطفاً با پشتیبانی فنی تماس بگیرید.");

                customer.FinancialCustomerId = sepidar.CustomerPartyRef;
                customer.FinancialCustomerName = sepidar.CustomerPartyName;

                var oldFactor = (Factor)db.Entry(factor).OriginalValues.ToObject();
                await _logSystemService.LogChange(oldFactor, factor, LogActionEnum.ویرایش, user);
                await db.SaveChangesAsync();
                return Ok();
            }
            catch (Exception)
            {
                return BadRequest();
            }
        }


        [Authorize]
        [HttpPost]
        public async Task<IActionResult> UpdatePrefactorItems([FromBody] List<PreFactorItem> model)
        {
            if (model == null || model.Count == 0 || model.Any(item => item == null)) return BadRequest();
            var pfId = model[0].PrefactorId;
            if (pfId == Guid.Empty || model.Any(x => x.PrefactorId != pfId || x.Id == Guid.Empty || x.UnitAmount < 0))
                return BadRequest("اطلاعات اقلام معتبر نیست.");
            if (!await CanPf("EditSalesAmount", pfId)) return Forbid();
            var prices = model.GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.First().UnitAmount);
            if (prices.Count != model.Count) return BadRequest("اقلام تکراری هستند.");

            var setting = await db.ASettings.AsNoTracking().FirstOrDefaultAsync(AccessCt);
            if (setting == null) return BadRequest("تنظیمات مالی یافت نشد.");
            var user = await userManager.GetUserAsync(HttpContext.User);
            if (user == null) return Unauthorized();
            var oldPreFactor = await db.PreFactors.AsNoTracking().Include(p => p.PreFactorItems)
                .FirstOrDefaultAsync(p => p.Id == pfId, AccessCt);
            var preFactor = await db.PreFactors.Include(p => p.PreFactorItems)
                .FirstOrDefaultAsync(p => p.Id == pfId, AccessCt);
            if (preFactor == null) return NotFound();
            if (!PreFactorWorkflowRules.CanPerform(preFactor, "EditSalesAmount"))
                return Conflict("مرحله پیش‌فاکتور برای تعیین بهای فروش مجاز نیست.");

            var items = preFactor.PreFactorItems.Where(x => !x.IsDeleted).ToDictionary(x => x.Id);
            if (prices.Keys.Any(id => !items.ContainsKey(id))) return Forbid();
            // The modal edits the unit selling price only. Preserve the authoritative quantity,
            // discount, product and relationship fields rather than attaching the client graph.
            foreach (var (id, price) in prices)
            {
                var item = items[id];
                item.UnitAmount = price;
                item.UserModify = user.FullName;
                item.UserModifyID = user.Id;
                item.ModifyDate = DateTime.Now;
                item.ModifyDateTxt = dtService.GetDateTimePersian();
            }
            PreFactorService.UpdateTaxAmountPreFactor(preFactor, setting.TaxPercent, setting.TaxAfterDiscount);
            preFactor.UserModify = user.FullName;
            preFactor.UserModifyID = user.Id;
            preFactor.ModifyDate = DateTime.Now;
            preFactor.ModifyDateTxt = dtService.GetDateTimePersian();
            // Do not create a new debit for a draft. Update an existing initial debit consistently.
            if (await db.Accountancies.AnyAsync(a => a.pfid == pfId && a.FirstAcc && !a.IsDeleted, AccessCt))
                await regAccountancy(preFactor);
            if (!await documentAccess.IsWriteAuthorityCurrentAsync(AccessCt)) return Forbid();
            await _logSystemService.LogChange(oldPreFactor, preFactor, LogActionEnum.ویرایش, user, ["PreFactorItems"]);
            await db.SaveChangesAsync(AccessCt);
            return Ok(true);
        }


        [HttpPost] // وقتی در تنظیمات "تایید مالی" فعال است
        public async Task<IActionResult> UploadAttachmentInvoice(List<Attachment> list, Guid pFactorId, int type) // 5:توسط مشتری / 6:توسط کارشناس
        {
            if (type is not (5 or 6) || list == null) return BadRequest();
            if (!await CanPf("View", pFactorId)) return Forbid();
            var employee = await IsEmployeeSessionAsync();
            if ((type == 5 && employee) || (type == 6 && !employee)) return Forbid();
            try
            {
                var user = await userManager.GetUserAsync(HttpContext.User);
                var pf = await db.PreFactors.Where(f => f.Id == pFactorId).FirstOrDefaultAsync();
                if (pf == null) return NotFound("پیش فاکتور یافت نشد");

                if (user == null || pf.IsDeleted) return Forbid();
                var changes = await documentAccess.PrepareAttachmentChangesAsync(pFactorId, (_AttachType)type, list, user.FullName, AccessCt);
                if (changes == null) return Forbid();
                var fileNameTag = type == 5 ? "_AcPfactorByCustomer_" : "_AcPfactorBySalesExpert_";
                var hasNewFiles = changes.Any(file => file.Id == Guid.Empty);
                SavePreparedFinancialAttachments(changes, pf.SerialNumber + fileNameTag);
                foreach (var file in changes)
                    await _logSystemService.LogChange(file, null, file.IsDeleted ? LogActionEnum.حذف : LogActionEnum.ثبت, user, null,
                        "پیوست ضمیمه پیش پرداخت از طرف " + (type == 5 ? "مشتری" : "کارشناس"));

                if (hasNewFiles && pf.Pftype > (int)PreFactorEnum.در_انتظار_تایید_مالی &&
                    pf.Pftype <= (int)PreFactorEnum.جنس_به_مشتری_تحویل_داده_شد)
                {
                    pf.PrePftype = pf.Pftype;
                    pf.Pftype = (int)PreFactorEnum.در_انتظار_تایید_مالی;
                    pf.AcceptedFinancial = null;
                    pf.PftypeTxt = Service.GetTypeTxtPfactor(pf.Pftype);
                }

                if (!await documentAccess.IsWriteAuthorityCurrentAsync(AccessCt)) return Forbid();
                await db.SaveChangesAsync(AccessCt);
                if (hasNewFiles)
                    await NotifyPreFactorAsync(pf, null, "کارشناس مالی", "notifActionRequired",
                        $"<b>واریزی</b> برای پیش‌فاکتور <b>{pf.SerialNumber}</b> پیوست شد و جهت ثبت در کارتابل شما قرار گرفت",
                        CartableLinks.PreFactorsPath);

                if (pf.Pftype == (int)PreFactorEnum.در_انتظار_تایید_مالی)
                {
                    await hub.Clients.All.SendAsync("countOfPendingCartable");
                }

                return Ok();
            }
            catch (Exception)
            {
                return BadRequest();
            }
        }


        private readonly Dictionary<int, (string Title, string Message)> errorsDict = new() {
            { 11, ("هشدارهای سیستم", "تمام هشدارهای سیستم را در بخش هشدارها بررسی و رفع نمایید.") },
            { 21, ("بهای تمام شده", "بهای تامین این پیش‌فاکتور ثبت نشده است.") },
            { 22, ("بهای تمام شده", "بهای تامین این پیش‌فاکتور به صورت ناقص ثبت شده است.") },
            { 31, ("واریزی", "پرداختی برای این پیش‌فاکتور ثبت نشده است.") },
            { 32, ("واریزی", "تمام واریزی های این پیش‌فاکتور تایید نشده اند.") },
        };

        private ErrorVModel MapError(int code)
        {
            if (errorsDict == null || !errorsDict.TryGetValue(code, out var err))
                return null;

            return new ErrorVModel {
                Code = code,
                Title = err.Title,
                Message = err.Message
            };
        }

        public async Task<IActionResult> IsAllowedToAddFactor(Guid pfId)
        {
            if (!await CanPf("View", pfId)) return Forbid();
            if (!await HasDocument("Factor", "Create")) return Forbid();
            var errorList = new List<ErrorVModel>();

            var hasAnyWarnings = await db.SystemWarnings.AnyAsync(f => f.WarningType == WarningTypeEnum.مغایرت_مبلغ_فاکتور_با_فاکتور_سپیدار);
            if (hasAnyWarnings)
            {
                errorList.Add(MapError(11));
            }

            var supplies = await db.Supplies
                .Where(f => f.PfId == pfId && f.SupplyType == SupplyTypeEnum.هزینه_تولید)
                .GroupBy(g => g.PfItemId)
                .ToListAsync();

            if (supplies.Count == 0)
            {
                errorList.Add(MapError(21));
            } /*else
            {
                var pfItemsCount = await db.PreFactors.Where(f => f.Id == pfId).SumAsync(f => f.PreFactorItems.Count);
                if (pfItemsCount != supplies.Count)
                {
                    errorList.Add(MapError(22));
                }
            }*/

            var accS = db.Accountancies.Where(a => a.pfid == pfId && a.AccType == AcEnum.واریزی && a.InvoiceType == InvoiceTypeEnum.پیش_فاکتور);
            var hasAnyAcc = await accS.AnyAsync();
            if (!hasAnyAcc)
            {
                errorList.Add(MapError(31));
            } else
            {
                var hasAnyNotAcceptedAcc = await accS.AnyAsync(f => f.Status != AccStatusEnum.تایید_شده);
                if (hasAnyNotAcceptedAcc)
                {
                    errorList.Add(MapError(32));
                }
            }

            return Ok(new ReturnVModel {
                Status = errorList.Count == 0,
                Errors = errorList
            });
        }


        public async Task<IActionResult> GetAllPreFactorList(string search = "")
        {
            if (!await documentAccess.HasViewAsync("PreFactor", AccessCt)) return Forbid();
            try
            {
                var query = await documentAccess.PreFactorsAsync(db.PreFactors
                    .OrderByDescending(f => f.CreateDate)
                    .AsNoTracking(), "View", AccessCt);

                if (!string.IsNullOrEmpty(search))
                {
                    query = query.Where(f =>
                        f.Customer.Contains(search) ||
                        f.AgentName.Contains(search) ||
                        f.SerialNumber == TextService.convertToInt(search) ||
                        f.CustomerCode == TextService.convertToInt(search)
                    );
                } else
                {
                    query = query.Take(50);
                }

                var preFactors = await query.ToListAsync();
                return PartialView(preFactors);
            }
            catch (Exception)
            {
                return BadRequest();
            }
        }

        /* ------------------------------------------------ sendToExternalSoftware ------------------------------------------------ */


        private SepidarService GetSepidarService(Guid softwareId)
        {
            if (softwareId == Sepidar1SoftwareId)
                return sepidar1Service;

            if (softwareId == Sepidar2SoftwareId)
                return sepidar2Service;

            return null;
        }



        private ISepidarInvoiceExportRepository GetSepidarInvoiceExportRepository(Guid softwareId)
        {
            if (softwareId == Sepidar1SoftwareId)
                return sepidar1InvoiceExportRepository;
            if (softwareId == Sepidar2SoftwareId)
                return sepidar2InvoiceExportRepository;
            return null;
        }

        private async Task<(Factor factor, PreFactor preFactor, int quotationId, string softwareTitle)>
            GetMappedFactorForExportAsync(SendFactorToExternalSoftwareRequest request, CancellationToken ct)
        {
            if (request == null || request.FactorId == Guid.Empty || request.ExternalSoftwareId == Guid.Empty)
                throw new InvalidOperationException("شناسه فاکتور یا نرم‌افزار مقصد معتبر نیست.");

            if (GetSepidarInvoiceExportRepository(request.ExternalSoftwareId) == null)
                throw new InvalidOperationException("نرم‌افزار مقصد پشتیبانی نمی‌شود.");

            var software = await db.ExternalSoftwares.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == request.ExternalSoftwareId, ct);
            if (software == null)
                throw new InvalidOperationException("نرم‌افزار مقصد پیدا نشد.");

            var factor = await db.Factors.AsNoTracking()
                .Include(x => x.FactorItems)
                .SingleOrDefaultAsync(x => x.Id == request.FactorId, ct);

            if (factor == null)
                throw new InvalidOperationException("فاکتور CRM پیدا نشد.");

            // Sending precedes final CRM approval; prevent canceled and returned invoices.
            if (factor.status == FactorStatus.ابطال_شده || factor.Returned || factor.ParentReturnedId.HasValue)
                throw new InvalidOperationException("فاکتور ابطال‌شده یا برگشتی قابل انتقال نیست.");

            var preFactor = await db.PreFactors.AsNoTracking()
                .Include(x => x.PreFactorItems)
                .SingleOrDefaultAsync(x => x.Id == factor.PfactorID, ct);
            if (preFactor == null)
                throw new InvalidOperationException("پیش‌فاکتور مربوط به فاکتور CRM پیدا نشد.");

            var mapping = await db.ExternalMappings.AsNoTracking()
                .Where(x => x.EntityId == preFactor.Id
                    && x.EntityName == nameof(PreFactor)
                    && x.ExternalSoftwareId == request.ExternalSoftwareId
                    && x.MapType == ExternalMappingTypeEnum.پیش_فاکتور)
                .Select(x => new { x.ExEntityName, x.ExEntityId })
                .SingleOrDefaultAsync(ct);

            if (mapping == null || mapping.ExEntityName != nameof(Quotation)
                || !int.TryParse(mapping.ExEntityId, out var quotationId) || quotationId <= 0)
                throw new InvalidOperationException("پیش‌فاکتور این فاکتور در نرم‌افزار انتخاب‌شده ثبت نشده است.");

            ApplyExternalInvoiceDate(factor, request);
            return (factor, preFactor, quotationId, software.Title);
        }


        private async Task<(Factor Factor, string SoftwareTitle)> GetDirectFactorForExportAsync(
            SendFactorToExternalSoftwareRequest request, CancellationToken ct)
        {
            if (request == null || request.FactorId == Guid.Empty || request.ExternalSoftwareId == Guid.Empty)
                throw new InvalidOperationException("فاکتور یا نرم‌افزار مالی معتبر نیست.");
            if (GetSepidarInvoiceExportRepository(request.ExternalSoftwareId) == null)
                throw new InvalidOperationException("نرم‌افزار مالی انتخاب‌شده پشتیبانی نمی‌شود.");
            var title = await db.ExternalSoftwares.AsNoTracking()
                .Where(x => x.Id == request.ExternalSoftwareId)
                .Select(x => x.Title).SingleOrDefaultAsync(ct)
                ?? throw new InvalidOperationException("نرم‌افزار مالی پیدا نشد.");
            var factor = await db.Factors.AsNoTracking().Include(x => x.FactorItems)
                .SingleOrDefaultAsync(x => x.Id == request.FactorId, ct)
                ?? throw new InvalidOperationException("فاکتور CRM پیدا نشد.");
            if (factor.status == FactorStatus.ابطال_شده || factor.Returned || factor.ParentReturnedId.HasValue)
                throw new InvalidOperationException("فاکتور ابطال‌شده یا برگشتی قابل انتقال نیست.");
            // Some older CRM invoices keep the customer only on their CRM pre-factor.
            if (!factor.CustomerId.HasValue)
                factor.CustomerId = await db.PreFactors.AsNoTracking()
                    .Where(x => x.Id == factor.PfactorID)
                    .Select(x => x.CustomerId).SingleOrDefaultAsync(ct);
            ApplyExternalInvoiceDate(factor, request);
            return (factor, title);
        }

        private void ApplyExternalInvoiceDate(Factor factor, SendFactorToExternalSoftwareRequest request)
        {
            if (request.InvoiceDateText == null) return;
            var text = TextService.ToEnglishNumber(request.InvoiceDateText.Trim());
            if (!System.Text.RegularExpressions.Regex.IsMatch(text, @"^[0-9]{4}/[0-9]{2}/[0-9]{2}$"))
                throw new InvalidOperationException("تاریخ فاکتور را به صورت سال/ماه/روز وارد کنید.");
            try
            {
                var parts = text.Split('/');
                factor.DateMiladi = new System.Globalization.PersianCalendar()
                    .ToDateTime(int.Parse(parts[0]), int.Parse(parts[1]), int.Parse(parts[2]), 0, 0, 0, 0);
                factor.Date = text;
            }
            catch (ArgumentOutOfRangeException)
            {
                throw new InvalidOperationException("تاریخ فاکتور معتبر نیست.");
            }
        }

        private static string GetDirectInvoicePreviewToken(SepidarInvoiceExportPreview preview)
        {
            var snapshot = System.Text.Json.JsonSerializer.SerializeToNode(preview);
            // Date and fiscal year are validated again during final submission.
            snapshot.AsObject().Remove(nameof(SepidarInvoiceExportPreview.InvoiceDate));
            snapshot.AsObject().Remove(nameof(SepidarInvoiceExportPreview.InvoiceDateText));
            snapshot.AsObject().Remove(nameof(SepidarInvoiceExportPreview.FiscalYearRef));
            var bytes = System.Text.Encoding.UTF8.GetBytes(snapshot.ToJsonString());
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        }

        private async Task<SepidarInvoiceExportPreview> PrepareDirectInvoicePreviewAsync(
            Factor factor, SendFactorToExternalSoftwareRequest request, CancellationToken ct)
        {
            if (request.SaleTypeId <= 0 || request.ExternalCustomerId <= 0)
                throw new InvalidOperationException("نوع فروش و مشتری مقصد را انتخاب کنید.");
            if (!factor.CustomerId.HasValue)
                throw new InvalidOperationException("مشتری CRM این فاکتور مشخص نشده است.");
            var mappedCustomer = await db.ExternalMappings.AsNoTracking()
                .Where(x => x.EntityId == factor.CustomerId.Value
                    && x.EntityName == nameof(Customer)
                    && x.ExternalSoftwareId == request.ExternalSoftwareId
                    && x.MapType == ExternalMappingTypeEnum.مشتری
                    && x.ExEntityName == nameof(Party))
                .Select(x => x.ExEntityId).SingleOrDefaultAsync(ct);
            if (!int.TryParse(mappedCustomer, out var mappedId) || mappedId != request.ExternalCustomerId)
                throw new InvalidOperationException("ارتباط مشتری این فاکتور با نرم‌افزار مالی مشخص نیست یا تغییر کرده است.");
            var mappings = (request.ItemMappings ?? []).Select(x =>
                (x.FactorItemId, x.ExternalItemId, x.ExternalStockId)).ToList();
            return await GetSepidarInvoiceExportRepository(request.ExternalSoftwareId)
                .PreviewDirectAsync(factor, request.SaleTypeId, request.ExternalCustomerId, mappings, ct);
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> PrepareExternalFactorModes(
            [FromBody] SendFactorToExternalSoftwareRequest request, CancellationToken ct)
        {
            if (request == null) return BadRequest();
            if (!await CanF("ExportExternal", request.FactorId)) return Forbid();
            try
            {
                var (factor, softwareTitle) = await GetDirectFactorForExportAsync(request, ct);
                var mapped = await db.ExternalMappings.AsNoTracking()
                    .Where(x => x.EntityId == factor.PfactorID
                        && x.EntityName == nameof(PreFactor)
                        && x.ExternalSoftwareId == request.ExternalSoftwareId
                        && x.MapType == ExternalMappingTypeEnum.پیش_فاکتور)
                    .Select(x => new { x.ExEntityName, x.ExEntityId }).SingleOrDefaultAsync(ct);
                var quotationId = mapped?.ExEntityName == nameof(Quotation)
                    && int.TryParse(mapped.ExEntityId, out var id) && id > 0 ? id : 0;
                var hasQuotation = quotationId > 0
                    && await GetSepidarService(request.ExternalSoftwareId).GetQuotationAsync(quotationId, ct) != null;
                var alreadySent = await db.ExternalMappings.AsNoTracking().AnyAsync(x =>
                    x.EntityId == factor.Id && x.EntityName == nameof(Factor)
                    && x.ExternalSoftwareId == request.ExternalSoftwareId
                    && x.MapType == ExternalMappingTypeEnum.فاکتور, ct);
                if (alreadySent) return Conflict("این فاکتور قبلاً در نرم‌افزار مالی ثبت شده است.");
                return Ok(new { softwareTitle, hasQuotation });
            }
            catch (InvalidOperationException ex) { return BadRequest(ex.Message); }
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> PrepareExternalFactorCustomer(
            [FromBody] SendFactorToExternalSoftwareRequest request, CancellationToken ct)
        {
            if (request == null) return BadRequest();
            if (!await CanF("ExportExternal", request.FactorId)) return Forbid();
            try
            {
                var (factor, title) = await GetDirectFactorForExportAsync(request, ct);
                if (!factor.CustomerId.HasValue)
                    return BadRequest("برای این فاکتور مشتری CRM مشخص نشده است.");
                var service = GetSepidarService(request.ExternalSoftwareId);
                var customers = await service.GetSepidarCustomersAsync(ct);
                var mapped = await db.ExternalMappings.AsNoTracking()
                    .Where(x => x.EntityId == factor.CustomerId.Value
                        && x.EntityName == nameof(Customer)
                        && x.ExternalSoftwareId == request.ExternalSoftwareId
                        && x.MapType == ExternalMappingTypeEnum.مشتری)
                    .Select(x => x.ExEntityId).SingleOrDefaultAsync(ct);
                var selected = int.TryParse(mapped, out var id) && id > 0 ? (int?)id : null;
                return Ok(new {
                    externalSoftwareTitle = title,
                    crmCustomerId = factor.CustomerId,
                    crmCustomerTitle = $"{factor.Customer} {factor.AgentName}".Trim(),
                    mappedExternalCustomerId = selected,
                    customers
                });
            }
            catch (InvalidOperationException ex) { return BadRequest(ex.Message); }
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveExternalFactorCustomer(
            [FromBody] SendFactorToExternalSoftwareRequest request, CancellationToken ct)
        {
            if (request == null) return BadRequest();
            if (!await CanF("ExportExternal", request.FactorId)) return Forbid();
            try
            {
                var (factor, _) = await GetDirectFactorForExportAsync(request, ct);
                if (!factor.CustomerId.HasValue)
                    return BadRequest("مشتری CRM فاکتور مشخص نشده است.");
                var service = GetSepidarService(request.ExternalSoftwareId);
                if (request.ExternalCustomerId <= 0
                    || await service.GetSepidarCustomerByIdAsync(request.ExternalCustomerId, ct) == null)
                    return BadRequest("مشتری انتخاب‌شده در سپیدار معتبر نیست.");
                var mapping = await db.ExternalMappings.SingleOrDefaultAsync(x =>
                    x.EntityId == factor.CustomerId.Value
                    && x.EntityName == nameof(Customer)
                    && x.ExternalSoftwareId == request.ExternalSoftwareId
                    && x.MapType == ExternalMappingTypeEnum.مشتری, ct);
                if (mapping == null)
                {
                    var user = await userManager.GetUserAsync(HttpContext.User);
                    mapping = new ExternalMapping {
                        EntityId = factor.CustomerId.Value, EntityName = nameof(Customer),
                        ExternalSoftwareId = request.ExternalSoftwareId,
                        ExEntityName = nameof(Party), ExEntityId = request.ExternalCustomerId.ToString(),
                        MapType = ExternalMappingTypeEnum.مشتری,
                        MapTypeTxt = nameof(ExternalMappingTypeEnum.مشتری),
                        UserCreatorID = user.Id, UserCreator = user.FullName
                    };
                    db.ExternalMappings.Add(mapping);
                }
                else
                {
                    mapping.ExEntityName = nameof(Party);
                    mapping.ExEntityId = request.ExternalCustomerId.ToString();
                }
                await db.SaveChangesAsync(ct);
                return Ok(new { saved = true });
            }
            catch (InvalidOperationException ex) { return BadRequest(ex.Message); }
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> PrepareExternalFactorQuotationItems(
            [FromBody] SendFactorToExternalSoftwareRequest request, CancellationToken ct)
        {
            if (request == null) return BadRequest();
            if (!await CanF("ExportExternal", request.FactorId)) return Forbid();
            try
            {
                var (factor, preFactor, quotationId, _) = await GetMappedFactorForExportAsync(request, ct);
                if (await db.ExternalMappings.AsNoTracking().AnyAsync(x =>
                        x.EntityId == factor.Id && x.EntityName == nameof(Factor)
                        && x.ExternalSoftwareId == request.ExternalSoftwareId
                        && x.MapType == ExternalMappingTypeEnum.فاکتور, ct))
                    return Conflict("این فاکتور قبلاً در نرم‌افزار مالی ثبت شده است.");

                var repository = GetSepidarInvoiceExportRepository(request.ExternalSoftwareId);
                var preview = await repository.PreviewAsync(factor, preFactor, quotationId, ct);
                var service = GetSepidarService(request.ExternalSoftwareId)
                    ?? throw new InvalidOperationException("سرویس نرم‌افزار مالی پیدا نشد.");
                await service.CompleteInvoiceExportPreviewAsync(preview, ct);

                var items = factor.FactorItems.Where(x => !x.IsDeleted).OrderBy(x => x.Row)
                    .Select((item, index) => new
                    {
                        factorItemId = item.Id,
                        productTitle = preview.Items[index].CrmProductTitle,
                        item.WeightCount,
                        item.UnitTxt,
                        externalItemId = preview.Items[index].ItemRef,
                        externalStockId = preview.Items[index].StockRef,
                        defaultItemTitle = preview.Items[index].ItemTitle,
                        defaultStockTitle = preview.Items[index].StockTitle
                    }).ToList();
                var sepidarItems = await service.GetSepidarItemsAsync(ct);
                return Ok(new { items, sepidarItems });
            }
            catch (InvalidOperationException ex) { return BadRequest(ex.Message); }
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> PrepareExternalFactorItems(
            [FromBody] SendFactorToExternalSoftwareRequest request, CancellationToken ct)
        {
            if (request == null) return BadRequest();
            if (!await CanF("ExportExternal", request.FactorId)) return Forbid();
            try
            {
                var (factor, _) = await GetDirectFactorForExportAsync(request, ct);
                var items = factor.FactorItems.Where(x => !x.IsDeleted).OrderBy(x => x.Row)
                    .Select(x => new {
                        factorItemId = x.Id,
                        productTitle = $"{x.ProductSmallName} {x.Product}".Trim(),
                        x.WeightCount, x.UnitTxt
                    }).ToList();
                if (items.Count == 0) return BadRequest("فاکتور ردیف معتبری ندارد.");
                var sepidarItems = await GetSepidarService(request.ExternalSoftwareId).GetSepidarItemsAsync(ct);
                return Ok(new { items, sepidarItems });
            }
            catch (InvalidOperationException ex) { return BadRequest(ex.Message); }
        }

        private static Guid GetFactorSalespersonId(Factor factor)
        {
            if (!Guid.TryParse(factor.SelerId, out var salespersonId) || salespersonId == Guid.Empty)
                throw new InvalidOperationException("کارشناس فروش این فاکتور در CRM مشخص نیست یا شناسه معتبری ندارد.");
            return salespersonId;
        }

        private async Task<int?> ResolveExternalBrokerPartyIdAsync(
            Factor factor, Guid softwareId, bool includeBroker, SepidarService service, CancellationToken ct)
        {
            // The user's per-invoice choice never creates or changes an external mapping.
            if (!includeBroker)
                return null;

            var salespersonId = GetFactorSalespersonId(factor);
            var mapping = await db.ExternalMappings.AsNoTracking()
                .Where(x => x.EntityId == salespersonId
                    && x.EntityName == nameof(AppUser)
                    && x.ExternalSoftwareId == softwareId
                    && x.MapType == ExternalMappingTypeEnum.کارشناسان)
                .Select(x => new { x.ExEntityName, x.ExEntityId })
                .SingleOrDefaultAsync(ct);

            if (mapping == null)
                throw new InvalidOperationException("ارتباط کارشناس فروش این فاکتور با نرم‌افزار مالی انتخاب‌شده مشخص نشده است");

            if (mapping.ExEntityName != nameof(Party)
                || !int.TryParse(mapping.ExEntityId, out var brokerPartyId) || brokerPartyId <= 0)
                throw new InvalidOperationException("اطلاعات کارشناس فروش در نرم‌افزار مالی معتبر نیست.");

            // First verify that the mapped external person exists, then verify
            // whether Sepidar allows that person to act as an invoice broker.
            var isBroker = await service.GetSepidarPartyIsBrokerAsync(brokerPartyId, ct);
            if (!isBroker.HasValue)
                throw new InvalidOperationException("شخص مربوط به کارشناس فروش در سپیدار پیدا نشد.");
            if (!isBroker.Value)
                throw new InvalidOperationException("این کارشناس در سپیدار به‌عنوان واسط فروش تعریف نشده است.");

            var broker = await service.GetSepidarBrokerByIdAsync(brokerPartyId, ct);
            if (broker == null || broker.DlRef <= 0)
                throw new InvalidOperationException("برای واسط فروش این فاکتور در سپیدار کد تفصیلی فعال وجود ندارد.");

            return brokerPartyId;
        }

        // The salesperson shown before enabling broker registration comes from
        // the CRM invoice, independently of external mappings or IsBroker.
        private async Task<string> GetFactorSalespersonNameAsync(Factor factor, CancellationToken ct)
        {
            if (!string.IsNullOrWhiteSpace(factor.SelerFullName))
                return factor.SelerFullName.Trim();

            if (!string.IsNullOrWhiteSpace(factor.SelerId))
            {
                var user = await userManager.Users.AsNoTracking()
                    .Where(x => x.Id == factor.SelerId)
                    .Select(x => new { x.FirstName, x.LastName })
                    .FirstOrDefaultAsync(ct);
                var name = (user?.FirstName + " " + user?.LastName).Trim();
                if (!string.IsNullOrWhiteSpace(name))
                    return name;
            }

            return "نامشخص";
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> PrepareExternalFactor([FromBody] SendFactorToExternalSoftwareRequest request, CancellationToken ct)
        {
            if (request == null) return BadRequest();
            if (!await CanF("ExportExternal", request.FactorId)) return Forbid();
            try
            {
                Factor factor;
                PreFactor preFactor = null;
                var quotationId = 0;
                string softwareTitle;
                if (request?.UsePreFactor == false)
                {
                    (factor, softwareTitle) = await GetDirectFactorForExportAsync(request, ct);
                }
                else
                {
                    (factor, preFactor, quotationId, softwareTitle) = await GetMappedFactorForExportAsync(request, ct);
                }

                var alreadySent = await db.ExternalMappings.AsNoTracking().AnyAsync(x =>
                    x.EntityId == factor.Id && x.EntityName == nameof(Factor)
                    && x.ExternalSoftwareId == request.ExternalSoftwareId
                    && x.MapType == ExternalMappingTypeEnum.فاکتور, ct);

                if (alreadySent)
                    return Conflict("این فاکتور قبلاً در نرم‌افزار انتخاب‌شده ثبت شده است.");

                var repository = GetSepidarInvoiceExportRepository(request.ExternalSoftwareId);
                var preview = request.UsePreFactor
                    ? request.ItemMappings?.Count > 0
                        ? await repository.PreviewWithQuotationMappingsAsync(factor, preFactor, quotationId,
                            request.ItemMappings.Select(x =>
                                (x.FactorItemId, x.ExternalItemId, x.ExternalStockId)).ToList(), ct)
                        : await repository.PreviewAsync(factor, preFactor, quotationId, ct)
                    : await PrepareDirectInvoicePreviewAsync(factor, request, ct);
                var previewToken = GetDirectInvoicePreviewToken(preview);
                var sepidarService = GetSepidarService(request.ExternalSoftwareId)
                    ?? throw new InvalidOperationException("سرویس سپیدار انتخاب‌شده پیدا نشد.");
                await sepidarService.CompleteInvoiceExportPreviewAsync(preview, ct);
                var brokerPartyId = await ResolveExternalBrokerPartyIdAsync(
                    factor, request.ExternalSoftwareId, request.IncludeBroker, sepidarService, ct);
                var broker = await sepidarService.GetInvoiceBrokerPreviewAsync(brokerPartyId, preview, ct);
                var salespersonName = await GetFactorSalespersonNameAsync(factor, ct);
                return Ok(new { softwareTitle, preview, broker, salespersonName, previewToken });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(ex.Message);
            }
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> CheckExternalFactorInvoiceNumber(
            [FromBody] SendFactorToExternalSoftwareRequest request, CancellationToken ct)
        {
            if (request == null) return BadRequest();
            if (!await CanF("ExportExternal", request.FactorId)) return Forbid();
            try
            {
                if (request?.InvoiceNumber is not int invoiceNumber || invoiceNumber <= 0)
                    return BadRequest("شماره فاکتور سپیدار باید عدد صحیح بزرگ‌تر از صفر باشد.");

                int quotationId = 0;
                Factor directFactor = null;
                if (request.UsePreFactor)
                    (_, _, quotationId, _) = await GetMappedFactorForExportAsync(request, ct);
                else
                    (directFactor, _) = await GetDirectFactorForExportAsync(request, ct);
                var sepidarService = GetSepidarService(request.ExternalSoftwareId)
                    ?? throw new InvalidOperationException("سرویس سپیدار انتخاب‌شده پیدا نشد.");

                if (request.UsePreFactor)
                    (directFactor, _, _, _) = await GetMappedFactorForExportAsync(request, ct);
                var available = await sepidarService.IsDirectInvoiceNumberAvailableAsync(
                    directFactor.DateMiladi ?? throw new InvalidOperationException("تاریخ فاکتور معتبر نیست."),
                    invoiceNumber, ct);
                return Ok(new {
                    available,
                    message = available
                        ? "شماره فاکتور در سال مالی مقصد قابل استفاده است."
                        : $"شماره فاکتور {invoiceNumber} قبلاً در این سال مالی سپیدار ثبت شده است."
                });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(ex.Message);
            }
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendFactorToExternalSoftware([FromBody] SendFactorToExternalSoftwareRequest request, CancellationToken ct)
        {
            if (request == null) return BadRequest();
            if (!await CanF("ExportExternal", request.FactorId)) return Forbid();
            try
            {
                await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
                Factor factor;
                PreFactor preFactor = null;
                var quotationId = 0;
                if (request?.UsePreFactor == false)
                    (factor, _) = await GetDirectFactorForExportAsync(request, ct);
                else
                    (factor, preFactor, quotationId, _) = await GetMappedFactorForExportAsync(request, ct);

                var alreadySent = await db.ExternalMappings.AsNoTracking().AnyAsync(x =>
                    x.EntityId == factor.Id && x.EntityName == nameof(Factor)
                    && x.ExternalSoftwareId == request.ExternalSoftwareId
                    && x.MapType == ExternalMappingTypeEnum.فاکتور, ct);

                if (alreadySent)
                    return Conflict("این فاکتور قبلاً در نرم‌افزار انتخاب‌شده ثبت شده است.");

                var repository = GetSepidarInvoiceExportRepository(request.ExternalSoftwareId);
                var sepidarService = GetSepidarService(request.ExternalSoftwareId)
                    ?? throw new InvalidOperationException("سرویس سپیدار انتخاب‌شده پیدا نشد.");
                var preview = request.UsePreFactor
                    ? request.ItemMappings?.Count > 0
                        ? await repository.PreviewWithQuotationMappingsAsync(factor, preFactor, quotationId,
                            request.ItemMappings.Select(x =>
                                (x.FactorItemId, x.ExternalItemId, x.ExternalStockId)).ToList(), ct)
                        : await repository.PreviewAsync(factor, preFactor, quotationId, ct)
                    : await PrepareDirectInvoicePreviewAsync(factor, request, ct);
                if ((!request.UsePreFactor || request.ItemMappings?.Count > 0)
                    && (string.IsNullOrEmpty(request.PreviewToken)
                        || request.PreviewToken != GetDirectInvoicePreviewToken(preview)))
                    throw new InvalidOperationException("اطلاعات فاکتور پس از پیش‌نمایش تغییر کرده است؛ دوباره بررسی کنید.");
                var brokerPartyId = await ResolveExternalBrokerPartyIdAsync(
                    factor, request.ExternalSoftwareId, request.IncludeBroker, sepidarService, ct);
                // A mapping change after Preview requires a fresh confirmation.
                if (request.IncludeBroker && request.PreviewBrokerPartyId != brokerPartyId)
                    throw new InvalidOperationException("شخص مربوط به کارشناس فروش پس از پیش‌نمایش تغییر کرده است. دوباره پیش‌نمایش فاکتور را بررسی کنید.");
                var creator = await sepidarUsers.GetCurrentExternalUserIdAsync(request.ExternalSoftwareId, sepidarService, ct);
                var user = await userManager.GetUserAsync(HttpContext.User);
                if (user == null) return Forbid();
                var enforceApproval = await db.ASettings.AsNoTracking().AnyAsync(x => x.EnforceExternalFactorApproval, ct);
                var parent = await db.Factors.SingleOrDefaultAsync(x => x.Id == factor.Id, ct);
                if (parent == null || parent.status == FactorStatus.ابطال_شده || parent.Returned || parent.ParentReturnedId.HasValue)
                    return Conflict("وضعیت فاکتور تغییر کرده است؛ انتقال امکان‌پذیر نیست.");
                if (enforceApproval && parent.status != FactorStatus.تایید_شده && !await CanF("Approve", parent.Id))
                    return Forbid();
                var invoiceId = await sepidarService.AddInvoiceAsync(factor, preview, creator,
                    request.InvoiceNumber, ct, brokerPartyId: brokerPartyId);


                // The Sepidar insert commits before the CRM mapping is saved.
                // If CRM mapping save fails, review the Sepidar invoice before retrying to avoid duplication.
                var mappingId = Guid.NewGuid();
                db.ExternalMappings.Add(new ExternalMapping {
                    Id = mappingId,
                    ExternalSoftwareId = request.ExternalSoftwareId,
                    EntityName = nameof(Factor),
                    EntityId = factor.Id,
                    MapType = ExternalMappingTypeEnum.فاکتور,
                    MapTypeTxt = nameof(ExternalMappingTypeEnum.فاکتور),
                    UserCreatorID = user.Id,
                    UserCreator = user.FullName,
                    ExEntityName = nameof(Invoice),
                    ExEntityId = invoiceId.ToString()
                });
                var approved = enforceApproval && parent.status != FactorStatus.تایید_شده;
                if (approved)
                {
                    var oldParent = (Factor)db.Entry(parent).CurrentValues.ToObject();
                    parent.status = FactorStatus.تایید_شده;
                    parent.statusTxt = nameof(FactorStatus.تایید_شده).Replace("_", " ");
                    parent.UserModify = user.FullName;
                    parent.UserModifyID = user.Id;
                    parent.ModifyDate = DateTime.Now;
                    parent.ModifyDateTxt = dtService.GetDateTimePersian();
                    var log = await _logSystemService.LogChange(oldParent, parent, LogActionEnum.تایید_و_تغییر_وضعیت, user,
                        null, "تأیید خودکار پس از انتقال موفق به نرم‌افزار حسابداری");
                    if (log == null) throw new InvalidOperationException("ثبت تاریخچه تأیید انجام نشد؛ وضعیت فاکتور مقصد را بررسی کنید.");
                }
                await db.SaveChangesAsync(ct);
                if (approved && parent.CustomerId.HasValue)
                {
                    var customer = await db.Customers.FirstOrDefaultAsync(x => x.Id == parent.CustomerId, ct);
                    if (customer != null)
                    {
                        customer.Success = await genService.IsCustomerActive(parent.CustomerId);
                        customer.Export = await genService.IsCustomerExport(parent.CustomerId);
                        await db.SaveChangesAsync(ct);
                    }
                }
                await transaction.CommitAsync(ct);
                // The transfer is already committed. A failed date lookup must not
                // turn a successful financial export into a retryable transfer error.
                try
                {
                    var invoice = await sepidarService.GetInvoiceAsync(invoiceId);
                    if (invoice?.Date is not DateTime destinationDate)
                        return Ok(new { invoiceId, approved, dateCheckFailed = true });

                    var erpDate = GetFactorCalendarDate(parent);
                    if (erpDate == destinationDate.Date)
                        return Ok(new { invoiceId, approved });

                    return Ok(new {
                        invoiceId, approved,
                        dateMismatch = new {
                            mappingId,
                            erpDate = erpDate.HasValue ? dtService.GetDatePersian(erpDate.Value) : parent.Date,
                            externalDate = dtService.GetDatePersian(destinationDate),
                            expectedErpDate = parent.Date,
                            expectedErpDateMiladi = parent.DateMiladi,
                            canUpdateErpDate = await CanF("ExportExternal", parent.Id) && await CanF("EditFinancial", parent.Id)
                        }
                    });
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Date comparison after successful factor export failed for {FactorId}", parent.Id);
                    return Ok(new { invoiceId, approved, dateCheckFailed = true });
                }
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(ex.Message);
            }
            catch (DbUpdateException ex)
            {
                logger.LogError(ex, "Sepidar factor export CRM mapping save failed");
                return BadRequest("ثبت فاکتور انجام شده یا وضعیت آن نامشخص است؛ قبل از تلاش مجدد، ارتباط مالی را بررسی کنید.");
            }
        }

        private DateTime? GetFactorCalendarDate(Factor factor) =>
            factor.DateMiladi?.Date ?? dtService.GetDateMiladi(factor.Date)?.Date;

        public sealed record ExternalFactorDateRequest(Guid FactorId, Guid ExternalSoftwareId, Guid MappingId,
            string ExpectedErpDate, DateTime? ExpectedErpDateMiladi, string ExternalDate);

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateFactorDateFromExternalSoftware(
            [FromBody] ExternalFactorDateRequest request, CancellationToken ct)
        {
            if (!ModelState.IsValid || request == null || request.FactorId == Guid.Empty
                || request.ExternalSoftwareId == Guid.Empty || request.MappingId == Guid.Empty
                || string.IsNullOrWhiteSpace(request.ExternalDate))
                return BadRequest("اطلاعات تغییر تاریخ معتبر نیست.");
            if (!await CanF("ExportExternal", request.FactorId) || !await CanF("EditFinancial", request.FactorId))
                return Forbid();

            try
            {
                var user = await userManager.GetUserAsync(HttpContext.User);
                if (user == null) return Forbid();

                await using var transaction = await db.Database.BeginTransactionAsync(
                    System.Data.IsolationLevel.Serializable, ct);
                var mapping = await db.ExternalMappings.AsNoTracking().SingleOrDefaultAsync(x =>
                    x.Id == request.MappingId && x.EntityId == request.FactorId
                    && x.EntityName == nameof(Factor) && x.ExternalSoftwareId == request.ExternalSoftwareId
                    && x.MapType == ExternalMappingTypeEnum.فاکتور && x.ExEntityName == nameof(Invoice)
                    && x.UserCreatorID == user.Id, ct);
                if (mapping == null || !int.TryParse(mapping.ExEntityId, out var invoiceId) || invoiceId <= 0)
                    return Conflict("ارتباط مالی فاکتور معتبر نیست.");

                var factor = await db.Factors.SingleOrDefaultAsync(x => x.Id == request.FactorId, ct);
                if (factor == null) return NotFound("فاکتور پیدا نشد.");
                if (factor.status == FactorStatus.ابطال_شده || factor.Returned || factor.ParentReturnedId.HasValue)
                    return Conflict("وضعیت فاکتور اجازه تغییر تاریخ را نمی‌دهد.");

                var service = GetSepidarService(mapping.ExternalSoftwareId);
                if (service == null) return BadRequest("نرم‌افزار مالی مقصد معتبر نیست.");
                var invoice = await service.GetInvoiceAsync(invoiceId);
                if (invoice?.Date is not DateTime destinationDate)
                    return Conflict("تاریخ فاکتور مقصد قابل دریافت نیست.");
                var destinationText = dtService.GetDatePersian(destinationDate);
                if (destinationText != request.ExternalDate)
                    return Conflict("تاریخ فاکتور مقصد تغییر کرده است.");
                if (GetFactorCalendarDate(factor) == destinationDate.Date)
                    return Ok(new { date = destinationText });
                if (factor.Date != request.ExpectedErpDate || factor.DateMiladi != request.ExpectedErpDateMiladi)
                    return Conflict("تاریخ فاکتور ERP تغییر کرده است؛ اطلاعات را دوباره بررسی کنید.");

                // A queued or issued tax document must not silently acquire a different invoice date.
                if (await db.TaxDispatches.AnyAsync(x => x.FactorId == factor.Id &&
                    x.Status != CRM.Core.Domain.Taxation.TaxDispatchStatus.Rejected, ct))
                    return Conflict("فاکتور دارای سابقه ارسال فعال به سامانه مؤدیان است؛ تغییر تاریخ امکان‌پذیر نیست.");

                if (!await CanF("ExportExternal", factor.Id) || !await CanF("EditFinancial", factor.Id) ||
                    !await documentAccess.IsWriteAuthorityCurrentAsync(ct)) return Forbid();

                var oldFactor = (Factor)db.Entry(factor).CurrentValues.ToObject();
                factor.Date = destinationText;
                factor.DateMiladi = destinationDate.Date;
                factor.UserModify = user.FullName;
                factor.UserModifyID = user.Id;
                factor.ModifyDate = DateTime.Now;
                factor.ModifyDateTxt = dtService.GetDateTimePersian();
                var log = await _logSystemService.LogChange(oldFactor, factor, LogActionEnum.ویرایش, user,
                    null, "تغییر تاریخ فاکتور پس از انتقال به نرم‌افزار مالی");
                if (log == null)
                    return BadRequest("ثبت تاریخچه تغییر تاریخ انجام نشد.");

                await db.SaveChangesAsync(ct);
                if (!await documentAccess.IsWriteAuthorityCurrentAsync(ct)) return Forbid();
                await transaction.CommitAsync(ct);
                return Ok(new { date = destinationText });
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogError(ex, "Updating ERP factor date from financial destination failed");
                return BadRequest("تغییر تاریخ ERP انجام نشد؛ انتقال مالی همچنان ثبت شده است.");
            }
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> GetAllSepidarStocksPartial([FromBody] SendToExternalSoftwaresDto request)
        {
            if (!await CanExportAnyDocumentAsync()) return Forbid();
            try
            {
                if (request.ExternalSoftwareIds == null || request.ExternalSoftwareIds.Count == 0)
                    return BadRequest("هیچ نرم‌افزاری انتخاب نشده است.");

                var softwareId = request.ExternalSoftwareIds[0];

                var sepidarService = GetSepidarService(softwareId);

                if (sepidarService == null)
                {
                    return BadRequest("شناسه نرم‌افزار نامعتبر است.");
                }


                var stocks = await sepidarService.GetStocks();

                return PartialView(stocks);
            }
            catch (Exception)
            {
                return BadRequest();
            }
        }


        [Authorize]
        [HttpPost]
        public async Task<IActionResult> PrepareExternalSaleType([FromBody] SendToExternalSoftwaresDto request)
        {
            if (!await CanExportAnyDocumentAsync()) return Forbid();
            if (request.ExternalSoftwareIds == null || request.ExternalSoftwareIds.Count == 0)
                return BadRequest("هیچ نرم‌افزاری انتخاب نشده است.");

            var softwareId = request.ExternalSoftwareIds[0];

            var software = await db.ExternalSoftwares.AsNoTracking().FirstOrDefaultAsync(f => f.Id == softwareId);
            if (software == null)
            {
                return BadRequest("نرم‌افزار انتخاب شده یافت نشد.");
            }

            var sepidarService = GetSepidarService(softwareId);

            if (sepidarService == null)
            {
                return BadRequest("شناسه نرم‌افزار نامعتبر است.");
            }

            var saleTypes = await sepidarService.GetSaleTypes();


            var result = new {
                ExternalSoftwareId = softwareId,
                ExternalSoftwareTitle = software.Title,
                SaleTypes = saleTypes
            };

            return Ok(result);
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> PrepareExternalCustomerMapping([FromBody] SendToExternalSoftwaresDto request)
        {
            if (request?.Ids == null || request.Ids.Count != 1) return BadRequest();
            if (!await CanPf("ExportExternal", request.Ids[0])) return Forbid();
            if (request.Ids == null || request.Ids.Count != 1)
                return BadRequest("فعلاً فقط یک پیش‌فاکتور را می‌توان ارسال کرد.");

            if (request.ExternalSoftwareIds == null || request.ExternalSoftwareIds.Count == 0)
                return BadRequest("هیچ نرم‌افزاری انتخاب نشده است.");

            var preFactorId = request.Ids[0];

            var preFactor = await db.PreFactors
                .AsNoTracking()
                .Where(x => x.Id == preFactorId)
                .Select(x => new {
                    x.Id,
                    x.CustomerId,
                    CustomerTitle = x.CustomerEntity != null
                        ? $"{x.CustomerEntity.CompanyName} {x.CustomerEntity.AgentName}"
                        : $"{x.Customer} {x.AgentName}"
                })
                .SingleOrDefaultAsync();

            if (preFactor == null)
                return NotFound("پیش‌فاکتور CRM پیدا نشد.");

            if (!preFactor.CustomerId.HasValue)
                return BadRequest("برای این پیش‌فاکتور مشتری CRM ثبت نشده است.");

            var result = new List<ExternalSoftwareCustomerSelectionDto>();

            foreach (var softwareId in request.ExternalSoftwareIds.Distinct())
            {
                var software = await db.ExternalSoftwares.AsNoTracking().FirstOrDefaultAsync(f => f.Id == softwareId);
                if (software == null)
                {
                    return BadRequest("نرم‌افزاری انتخاب شده یافت نشد.");
                }

                var sepidarService = GetSepidarService(softwareId);
                if (sepidarService == null)
                {
                    return BadRequest("شناسه نرم‌افزار نامعتبر است.");
                }

                var customers = await sepidarService.GetSepidarCustomersAsync();

                var mapping = await db.ExternalMappings
                    .AsNoTracking()
                    .Where(x =>
                        x.EntityId == preFactor.CustomerId.Value &&
                        x.EntityName == nameof(Customer) &&
                        x.ExternalSoftwareId == softwareId &&
                        x.MapType == ExternalMappingTypeEnum.مشتری
                    )
                    .Select(x => x.ExEntityId)
                    .FirstOrDefaultAsync();

                int? mappedCustomerId = null;

                if (!string.IsNullOrWhiteSpace(mapping) && int.TryParse(mapping, out var parsedId))
                {
                    mappedCustomerId = parsedId;
                }

                result.Add(new ExternalSoftwareCustomerSelectionDto {
                    ExternalSoftwareId = softwareId,
                    ExternalSoftwareTitle = software.Title,
                    CrmCustomerId = preFactor.CustomerId.Value,
                    CrmCustomerTitle = preFactor.CustomerTitle ?? string.Empty,
                    MappedExternalCustomerId = mappedCustomerId,
                    Customers = customers
                });
            }

            return Ok(result);
        }


        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveExternalCustomerMapping([FromBody] SaveExternalCustomerMappingRequest request)
        {
            if (request == null) return BadRequest();
            if (!await CanPf("ExportExternal", request.PreFactorId)) return Forbid();
            var preFactor = await db.PreFactors
                .AsNoTracking()
                .Where(x => x.Id == request.PreFactorId)
                .Select(x => new {
                    x.Id,
                    x.CustomerId
                })
                .SingleOrDefaultAsync();

            if (preFactor == null)
                return NotFound("پیش‌فاکتور یافت نشد.");

            if (!preFactor.CustomerId.HasValue)
                return BadRequest("مشتری CRM مشخص نشده است.");

            var sepidarService = GetSepidarService(request.ExternalSoftwareId);

            if (sepidarService == null)
            {
                return BadRequest("شناسه نرم‌افزار نامعتبر است.");
            }


            var customer = await sepidarService.GetSepidarCustomerByIdAsync(request.ExternalCustomerId);

            if (customer == null)
                return BadRequest("مشتری انتخاب‌شده در نرم‌افزار مالی پیدا نشد.");


            var mapping = await db.ExternalMappings
                .SingleOrDefaultAsync(x =>
                    x.EntityId == preFactor.CustomerId.Value &&
                    x.EntityName == nameof(Customer) &&
                    x.ExternalSoftwareId == request.ExternalSoftwareId &&
                    x.MapType == ExternalMappingTypeEnum.مشتری
                );

            if (mapping == null)
            {
                var user = await userManager.GetUserAsync(HttpContext.User);
                mapping = new ExternalMapping {
                    EntityId = preFactor.CustomerId.Value,
                    EntityName = nameof(Customer),
                    ExternalSoftwareId = request.ExternalSoftwareId,
                    ExEntityName = nameof(Party),
                    ExEntityId = request.ExternalCustomerId.ToString(),
                    MapType = ExternalMappingTypeEnum.مشتری,
                    MapTypeTxt = nameof(ExternalMappingTypeEnum.مشتری),
                    UserCreatorID = user.Id,
                    UserCreator = user.FullName,
                };

                db.ExternalMappings.Add(mapping);
            } else
            {
                mapping.ExEntityId = request.ExternalCustomerId.ToString();
            }

            await db.SaveChangesAsync();

            return Ok();
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> PrepareExternalItemMapping([FromBody] PrepareExternalItemMappingRequest request, CancellationToken ct)
        {
            if (request == null) return BadRequest();
            if (!await CanPf("ExportExternal", request.PreFactorId)) return Forbid();
            var preFactor = await db.PreFactors
                .AsNoTracking()
                .Where(x => x.Id == request.PreFactorId)
                .Select(x => new {
                    x.Id,
                    x.SerialNumber,
                    x.Date,
                    x.SumTotalAmount,
                    x.PaymentAmount,
                    x.Discount,
                    x.TotalTax,

                    Items = x.PreFactorItems.Select(item => new {
                        PreFactorItemId = item.Id,
                        ProductTitle = $"{item.ProductSmallName} {item.Product}",
                        item.WeightCount,
                        item.Unit,
                        item.UnitTxt,
                        item.UnitAmount,
                        item.TotalAmount,
                        item.Discount,
                        item.TaxAmount
                    }).ToList()
                })
                .SingleOrDefaultAsync(ct);

            if (preFactor == null)
                return NotFound("پیش‌فاکتور CRM پیدا نشد.");

            if (preFactor.Items.Count == 0)
                return BadRequest("این پیش‌فاکتور هیچ آیتمی ندارد.");

            var service = GetSepidarService(request.ExternalSoftwareId);

            if (service == null)
                return BadRequest("شناسه نرم‌افزار نامعتبر است.");

            var sepidarItems = await service.GetSepidarItemsAsync(ct);

            return Ok(new {
                preFactor,
                sepidarItems
            });
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> PrepareExternalStockMapping([FromBody] PrepareExternalItemMappingRequest request)
        {
            if (!await CanExportAnyDocumentAsync()) return Forbid();
            var service = GetSepidarService(request.ExternalSoftwareId);

            if (service == null)
            {
                return BadRequest("شناسه نرم‌افزار نامعتبر است.");
            }

            var stocksByItem = await service.GetStocksByItemIds(request.ItemIds);

            return Ok(new {
                stocksByItem
            });
        }


        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendPreFactorsToExternalSoftware([FromBody] ExternalSoftwarePreFactorRequest request, CancellationToken ct)
        {
            if (request == null) return BadRequest();
            if (!await CanPf("ExportExternal", request.PreFactorId)) return Forbid();
            if (request == null)
                return BadRequest("اطلاعات ارسال نشده است.");

            try
            {
                if (request.PreFactorId == Guid.Empty)
                    return BadRequest("پیش‌فاکتور معتبر نیست.");

                if (request.ExternalSoftwareId == Guid.Empty)
                    return BadRequest("نرم‌افزار مقصد مشخص نشده است.");

                if (request.ExternalCustomerId <= 0)
                    return BadRequest("مشتری مقصد معتبر نیست.");

                if (request.SaleTypeId <= 0)
                    return BadRequest("نوع فروش معتبر نیست.");

                if (request.ItemMappings == null || request.ItemMappings.Count == 0)
                    return BadRequest("کالای متناظر در نرم‌افزار مالی برای اقلام پیش‌فاکتور انتخاب نشده است.");

                var service = GetSepidarService(request.ExternalSoftwareId);

                if (service == null)
                    return BadRequest("شناسه نرم‌افزار نامعتبر است.");

                // جلوگیری از ثبت تکراری
                var alreadySent = await db.ExternalMappings.AsNoTracking().AnyAsync(x =>
                    x.EntityId == request.PreFactorId &&
                    x.ExternalSoftwareId == request.ExternalSoftwareId &&
                    x.MapType == ExternalMappingTypeEnum.پیش_فاکتور, ct);

                if (alreadySent)
                    return Conflict("این پیش‌فاکتور قبلا در این نرم‌افزار ثبت شده است.");

                // PreFactor
                var pf = await db.PreFactors
                    .Include(x => x.PreFactorItems)
                    .FirstOrDefaultAsync(x => x.Id == request.PreFactorId, ct);

                if (pf == null)
                    return NotFound("پیش‌فاکتور یافت نشد.");

                if (pf.PreFactorItems == null || pf.PreFactorItems.Count == 0)
                    return BadRequest("پیش‌فاکتور باید حداقل یک ردیف کالا داشته باشد.");


                // Item mappings
                var expectedItemIds = pf.PreFactorItems.Select(x => x.Id).ToHashSet();

                if (request.ItemMappings.Count != expectedItemIds.Count)
                    return BadRequest("تطبیق کالاها ناقص است.");

                if (request.ItemMappings.Any(x => !expectedItemIds.Contains(x.PreFactorItemId) || x.ExternalItemId <= 0 || x.ExternalStockId <= 0))
                {
                    return BadRequest("تطبیق کالاها نامعتبر است.");
                }

                if (request.ItemMappings.GroupBy(x => x.PreFactorItemId).Any(x => x.Count() != 1))
                {
                    return BadRequest("برای هر کالای پیش‌فاکتور باید دقیقا یک تطبیق ثبت شده باشد.");
                }


                // Send
                var creator = await sepidarUsers.GetCurrentExternalUserIdAsync(request.ExternalSoftwareId, service, ct);
                var result = await service.SendPreFactorToSepidar(pf, request.ExternalCustomerId, request.SaleTypeId, request.ItemMappings, creator, ct);

                if (!result.HasValue)
                    return BadRequest("ثبت پیش‌فاکتور در نرم‌افزار مالی انجام نشد.");

                // Save external mapping
                var user = await userManager.GetUserAsync(HttpContext.User);

                db.ExternalMappings.Add(new ExternalMapping {
                    ExternalSoftwareId = request.ExternalSoftwareId,
                    EntityName = nameof(PreFactor),
                    EntityId = pf.Id,
                    MapType = ExternalMappingTypeEnum.پیش_فاکتور,
                    MapTypeTxt = nameof(ExternalMappingTypeEnum.پیش_فاکتور),
                    UserCreatorID = user.Id,
                    UserCreator = user.FullName,
                    ExEntityName = result.Value.entityName,
                    ExEntityId = result.Value.entityId
                });

                await db.SaveChangesAsync(ct);
                return Ok();
            }
            catch (Exception e)
            {
                return BadRequest(e.Message);
            }
        }


        /* ---------------------------------------------------- Add Item In Sepidar ---------------------------------------------------- */

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> PrepareExternalUnits([FromBody] SendToExternalSoftwaresDto request)
        {
            if (!await HasDocument("Product", "View") || !await HasDocument("Product", "ExportExternal")) return Forbid();
            try
            {
                if (request.ExternalSoftwareIds == null || request.ExternalSoftwareIds.Count == 0)
                    return BadRequest("هیچ نرم‌افزاری انتخاب نشده است.");

                var softwareId = request.ExternalSoftwareIds[0];

                var sepidarService = GetSepidarService(softwareId);

                if (sepidarService == null)
                {
                    return BadRequest("شناسه نرم‌افزار نامعتبر است.");
                }

                var units = await sepidarService.GetSepidarUnitsAsync();

                return Ok(units);
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
                throw;
            }
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> GetLastSepidarItemCode([FromBody] SendToExternalSoftwaresDto request)
        {
            if (!await HasDocument("Product", "View") || !await HasDocument("Product", "ExportExternal")) return Forbid();
            try
            {
                if (request.ExternalSoftwareIds == null || request.ExternalSoftwareIds.Count == 0)
                    return BadRequest("هیچ نرم‌افزاری انتخاب نشده است.");

                var softwareId = request.ExternalSoftwareIds[0];

                var sepidarService = GetSepidarService(softwareId);

                if (sepidarService == null)
                {
                    return BadRequest("شناسه نرم‌افزار نامعتبر است.");
                }

                var code = await sepidarService.GetLastItemCodeAsync();

                return Ok(code);
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
                throw;
            }
        }


        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendItemToExternalSoftware([FromBody] ExternalSoftwareAddItemRequest request, CancellationToken ct)
        {
            if (!await HasDocument("Product", "View") || !await HasDocument("Product", "ExportExternal")) return Forbid();
            if (request == null)
                return BadRequest("اطلاعات ارسال نشده است.");

            try
            {
                if (request.ItemUnit < 0)
                    return BadRequest("واحد محصول معتبر نیست.");

                if (string.IsNullOrEmpty(request.ItemTitle))
                    return BadRequest("عنوان محصول معتبر نیست.");

                if (string.IsNullOrEmpty(request.ItemCode))
                    return BadRequest("کد محصول معتبر نیست.");

                if (request.ItemTaxRate is null or < 0)
                    return BadRequest("نرخ مالیات معتبر نیست.");

                if (request.StockIds == null || request.StockIds.Count == 0)
                    return BadRequest("انباری ارسال نشده است.");


                var service = GetSepidarService(request.ExternalSoftwareId);

                if (service == null)
                    return BadRequest("شناسه نرم‌افزار نامعتبر است.");

                // Send
                var creator = await sepidarUsers.GetCurrentExternalUserIdAsync(request.ExternalSoftwareId, service, ct);
                await service.SendItemToSepidar(request, creator, ct);

                return Ok();
            }
            catch (Exception e)
            {
                return BadRequest(e.Message);
            }
        }


        [Authorize]
        [HttpGet]
        public async Task<IActionResult> GetExternalSoftwareFactors(Guid factorId,
            [FromServices] ISalesInvoiceDestinationRepository destinationRepository, CancellationToken ct)
        {
            if (!await CanF("View", factorId)) return Forbid();
            if (factorId == Guid.Empty)
                return BadRequest("شناسه فاکتور معتبر نیست.");

            var factor = await db.Factors.AsNoTracking()
                .Where(x => x.Id == factorId)
                .Select(x => new { x.Id, x.Customer })
                .SingleOrDefaultAsync(ct);

            if (factor == null)
                return NotFound("فاکتور پیدا نشد.");

            var mappings = await db.ExternalMappings.AsNoTracking()
                .Where(x => x.EntityId == factorId && x.EntityName == nameof(Factor)
                    && x.MapType == ExternalMappingTypeEnum.فاکتور
                    && (x.ExEntityId == null || !x.ExEntityId.StartsWith(ExternalMapping.PendingIdPrefix)))
                .OrderByDescending(x => x.CreateDate)
                .Select(x => new {
                    MappingId = x.Id,
                    x.ExternalSoftwareId,
                    SoftwareTitle = x.ExternalSoftware.Title,
                    x.ExEntityId,
                    x.UserCreator,
                    x.CreateDateTxt
                })
                .ToListAsync(ct);

            var canEditDestination = await CanF("EditExternal", factorId);
            var canSynchronizeDestination = await CanF("SynchronizeExternal", factorId);
            var canDeleteDestination = await CanF("DeleteExternal", factorId);
            var canDeleteMissing = await HasDocument("ExternalMapping", "View") && await HasDocument("ExternalMapping", "Delete");
            var result = new List<object>();
            foreach (var mapping in mappings)
            {
                var service = GetSepidarService(mapping.ExternalSoftwareId);
                if (service == null)
                    return BadRequest("نرم‌افزار مالی این سابقه قابل بررسی نیست.");
                var invoiceIdValid = int.TryParse(mapping.ExEntityId, out var invoiceId) && invoiceId > 0;
                var invoice = service != null && invoiceIdValid
                    ? await service.GetInvoiceSummaryAsync(invoiceId)
                    : null;
                var requiresSynchronization = false;
                if (invoice != null)
                {
                    try
                    {
                        requiresSynchronization = await destinationRepository.HasSyncDifferenceAsync(
                            new(factorId, mapping.ExternalSoftwareId, mapping.MappingId), ct);
                    }
                    catch (SalesInvoiceDestinationException)
                    {
                        // Preserve the existing history card when the mapping cannot be maintained.
                    }
                }

                result.Add(new {
                    mapping.ExternalSoftwareId,
                    mapping.MappingId,
                    IsMissing = invoice == null,
                    CanDeleteMissing = canDeleteMissing,
                    CanMaintainDestination = invoice != null && canEditDestination,
                    CanSynchronizeDestination = invoice != null && canSynchronizeDestination,
                    CanDeleteDestination = invoice != null && canDeleteDestination,
                    RequiresSynchronization = requiresSynchronization,
                    ExternalSoftwareTitle = mapping.SoftwareTitle,
                    ExternalFactorNumber = invoice?.Number.ToString() ?? "—",
                    NetPrice = invoice?.NetPrice,
                    CreationDate = mapping.CreateDateTxt,
                    RegisteredBy = mapping.UserCreator,
                    CustomerName = invoice?.CustomerPartyName ?? factor.Customer ?? "—",
                    ViewUrl = invoice != null && service != null
                        ? Url.Action("PreviewFactorSepidarPrint", "Factor", new {
                            id = invoiceId, softwareId = mapping.ExternalSoftwareId
                        })
                        : null
                });
            }

            return Ok(new { items = result, capabilities = new { canExport = await CanF("ExportExternal", factorId) } });
        }

        [Authorize]
        [HttpGet]
        public Task<IActionResult> PreviewExternalFactorDeletion([FromQuery] SalesInvoiceDestinationKey key,
            [FromServices] ISalesInvoiceDestinationRepository repository, CancellationToken ct) =>
            RespondToExternalFactorDeletionAsync(async () =>
            {
                if (key == null || !await CanF("DeleteExternal", key.SourceId)) return Forbid();
                return Ok(await repository.PreviewAsync(key, ct));
            });

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> DeleteExternalFactor(
            [FromBody] SalesInvoiceDeletionRequest request, [FromServices] ISalesInvoiceDestinationRepository repository,
            CancellationToken ct) => RespondToExternalFactorDeletionAsync(async () =>
        {
            if (!ModelState.IsValid || request?.Key == null || string.IsNullOrWhiteSpace(request.Token))
                return BadRequest("تأیید حذف فاکتور معتبر نیست.");
            if (!await CanF("DeleteExternal", request.Key.SourceId)) return Forbid();
            var destination = GetSepidarService(request.Key.ExternalSoftwareId);
            if (destination == null)
                return BadRequest("نرم‌افزار مالی مقصد معتبر نیست.");
            var user = await userManager.GetUserAsync(User);
            if (user == null)
                return Forbid();
            await sepidarUsers.GetCurrentExternalUserIdAsync(request.Key.ExternalSoftwareId, destination, ct);
            await repository.DeleteAsync(request.Key, request.Token, user.Id, user.FullName, ct);
            return Ok(new { deleted = true });
        });

        private async Task<IActionResult> RespondToExternalFactorDeletionAsync(Func<Task<IActionResult>> operation)
        {
            try { return await operation(); }
            catch (SalesInvoiceDestinationException ex) { return Conflict(ex.Message); }
            catch (SepidarTransferValidationException ex) { return BadRequest(ex.Message); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError("Sepidar sales invoice deletion failed ({ErrorType}).", ex.GetType().Name);
                return StatusCode(500, "نتیجهٔ عملیات قابل تأیید نیست. سوابق ارسال را دوباره بررسی کنید.");
            }
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> DeleteMissingExternalFactorMapping(
            [FromBody] DeleteMissingExternalFinancialMappingRequest request,
            [FromServices] ISalesInvoiceDestinationRepository repository, CancellationToken ct) =>
            DeleteMissingFinancialMappingAsync(request, ExternalMappingTypeEnum.فاکتور, nameof(Factor), ct,
                () => repository.CompleteInterruptedDeletionAsync(new(request.SourceId, request.ExternalSoftwareId, request.MappingId), ct));

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> DeleteMissingExternalPreFactorMapping(
            [FromBody] DeleteMissingExternalFinancialMappingRequest request,
            [FromServices] IPreFactorDestinationRepository destinationRepository,
            CancellationToken ct) =>
            DeleteMissingFinancialMappingAsync(request, ExternalMappingTypeEnum.پیش_فاکتور, nameof(PreFactor), ct,
                () => destinationRepository.CompleteInterruptedDeletionAsync(new(request.SourceId, request.ExternalSoftwareId, request.MappingId), ct));

        private async Task<IActionResult> DeleteMissingFinancialMappingAsync(
            DeleteMissingExternalFinancialMappingRequest request, ExternalMappingTypeEnum mapType,
            string entityName, CancellationToken ct,
            Func<Task<bool>> completeInterruptedDeletion)
        {
            if (request == null || request.SourceId == Guid.Empty ||
                request.ExternalSoftwareId == Guid.Empty || request.MappingId == Guid.Empty)
                return BadRequest("شناسه سابقه ارسال معتبر نیست.");

            if (!await documentAccess.CanAsync(entityName, "View", request.SourceId, ct) ||
                !await HasDocument("ExternalMapping", "View") || !await HasDocument("ExternalMapping", "Delete")) return Forbid();
            var service = GetSepidarService(request.ExternalSoftwareId);
            if (service == null)
                return BadRequest("نرم‌افزار مالی این سابقه قابل بررسی نیست.");

            // Match the exact CRM source, destination, mapping type and mapping row.
            var mapping = await db.ExternalMappings.SingleOrDefaultAsync(x =>
                x.Id == request.MappingId && x.EntityId == request.SourceId &&
                x.EntityName == entityName && x.ExternalSoftwareId == request.ExternalSoftwareId &&
                x.MapType == mapType, ct);
            if (mapping == null)
                return NotFound("سابقه ارسال پیدا نشد.");
            if (mapping.HasPendingExternalId())
                return Conflict("این سابقه در حال ثبت است و قابل حذف نیست.");

            // Verify that the destination document is still missing at the moment of deletion.
            var validId = int.TryParse(mapping.ExEntityId, out var externalId) && externalId > 0;
            if (validId)
            {
                var stillExists = mapType == ExternalMappingTypeEnum.فاکتور
                    ? await service.EntityExistsAsync(nameof(Invoice), mapping.ExEntityId) == true
                    : await service.GetQuotationAsync(externalId, ct) != null;
                if (stillExists)
                    return Conflict("این سند هنوز در نرم‌افزار مالی وجود دارد و سابقه آن قابل حذف نیست.");
            }

            if (await completeInterruptedDeletion())
                return Ok(new { deleted = true });

            db.ExternalMappings.Remove(mapping);
            await db.SaveChangesAsync(ct);
            return Ok(new { deleted = true });
        }

        [Authorize]
        [HttpGet]
        public async Task<IActionResult> GetExternalSoftwarePreFactors(Guid preFactorId,
            [FromServices] IPreFactorDestinationRepository destinationRepository, CancellationToken ct)
        {
            if (!await CanPf("View", preFactorId)) return Forbid();
            try
            {
                if (preFactorId == Guid.Empty)
                    return BadRequest("شناسه پیش‌فاکتور معتبر نیست.");

                var preFactor = await db.PreFactors.AsNoTracking().FirstOrDefaultAsync(x => x.Id == preFactorId, ct);

                if (preFactor == null)
                    return NotFound("پیش‌فاکتور پیدا نشد.");


                var mappings = await db.ExternalMappings
                    .AsNoTracking()
                    .Where(x => x.EntityId == preFactorId && x.EntityName == nameof(PreFactor)
                        && x.MapType == ExternalMappingTypeEnum.پیش_فاکتور
                        && (x.ExEntityId == null || !x.ExEntityId.StartsWith(ExternalMapping.PendingIdPrefix)))
                    .Select(x => new {
                        MappingId = x.Id,
                        x.ExternalSoftwareId,
                        SoftwareTitle = x.ExternalSoftware.Title,
                        x.ExEntityId,
                        x.ExEntityName,
                        x.UserCreator,
                        x.CreateDateTxt
                    })
                    .ToListAsync(ct);

                var result = new List<ExternalSoftwarePreFactorDto>();
                var canMaintain = await CanPf("EditExternal", preFactorId);
                var canSynchronize = await CanPf("SynchronizeExternal", preFactorId);
                var canDeleteDestination = await CanPf("DeleteExternal", preFactorId);

                foreach (var mapping in mappings)
                {
                    var service = GetSepidarService(mapping.ExternalSoftwareId);
                    if (service == null)
                        return BadRequest("نرم‌افزار مالی این سابقه قابل بررسی نیست.");

                    var validId = int.TryParse(mapping.ExEntityId, out var externalId) && externalId > 0;
                    var externalPreFactor = validId ? await service.GetQuotationAsync(externalId, ct) : null;
                    var canMaintainDestination = canMaintain && mapping.ExEntityName == nameof(Quotation);
                    var requiresSynchronization = false;
                    if (externalPreFactor != null)
                    {
                        try
                        {
                            requiresSynchronization = await destinationRepository.HasSyncDifferenceAsync(
                                new(preFactorId, mapping.ExternalSoftwareId, mapping.MappingId), ct);
                        }
                        catch (PreFactorDestinationException)
                        {
                            // A card with an invalid mapping can still display its existing history.
                        }
                    }

                    result.Add(new ExternalSoftwarePreFactorDto {
                        MappingId = mapping.MappingId,
                        IsMissing = externalPreFactor == null,
                        CanDeleteMissing = await HasDocument("ExternalMapping", "View") && await HasDocument("ExternalMapping", "Delete"),
                        CanDeleteDestination = canDeleteDestination && mapping.ExEntityName == nameof(Quotation) && externalPreFactor != null,
                        CanMaintainDestination = canMaintainDestination && externalPreFactor != null,
                        CanSynchronizeDestination = canSynchronize && mapping.ExEntityName == nameof(Quotation) && externalPreFactor != null,
                        RequiresSynchronization = requiresSynchronization,
                        ExternalSoftwareId = mapping.ExternalSoftwareId,
                        ExternalSoftwareTitle = mapping.SoftwareTitle,
                        PreFactorNumber = preFactor.SerialNumber.ToString(),
                        ExternalPreFactorNumber = externalPreFactor?.Number.ToString() ?? "—",
                        CreationDate = mapping.CreateDateTxt,
                        RegisteredBy = mapping.UserCreator,
                        CustomerName = externalPreFactor?.CustomerRealName ?? "—",
                        InvoicesCount = 0,
                        ViewUrl = externalPreFactor == null ? string.Empty
                            : Url.Action(nameof(PreviewPreFactorSepidarPrint), "Factor", new {
                                sourceId = preFactorId, externalSoftwareId = mapping.ExternalSoftwareId, mappingId = mapping.MappingId
                            }) ?? string.Empty
                    });
                }

                return Ok(new { items = result, capabilities = new { canExport = await CanPf("ExportExternal", preFactorId) } });
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return BadRequest();
            }
        }
    }
}
