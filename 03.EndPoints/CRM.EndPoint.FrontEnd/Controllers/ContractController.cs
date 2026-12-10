using CRM.Core.Domain.AppUsers.Entities;
using CRM.Core.Domain.Attachments.Enum;
using CRM.Core.Domain.Attachments.Entities;
using System.Collections.Generic;
using System.IO;
using CRM.Core.Domain.Contracts.Entities;
using CRM.EndPoint.FrontEnd.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authorization;
using CRM.EndPoint.FrontEnd.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading.Tasks;
using CRM.Infrastructures.Sql;

namespace CRM.EndPoint.FrontEnd.Controllers {
    [Authorize(Policy = "NotCustomerOnly")]
    public class ContractController : Controller {
        private readonly UserManager<AppUser> userManager;
        private readonly Service genService;
        private readonly FileSaver fileSaver;
        private readonly DateTimeServices dtService;
        private readonly CRMContextDb db;
        private readonly DocumentAccessPolicy access;
        private static readonly HashSet<string> AllowedContractExtensions = new(StringComparer.OrdinalIgnoreCase)
        { "pdf", "doc", "docx", "xls", "xlsx", "ppt", "pptx", "txt", "jpg", "jpeg", "png", "gif", "webp", "jfif", "zip", "rar", "7z" };

        public ContractController(UserManager<AppUser> userManager, Service GenService, FileSaver fileSaver, DateTimeServices dtService,
            CRMContextDb db, DocumentAccessPolicy access)
        {
            this.userManager = userManager;
            genService = GenService;
            this.fileSaver = fileSaver;
            this.dtService = dtService;
            this.db = db;
            this.access = access;
        }

        public async Task<IActionResult> Index()
        {
            if (!await access.HasViewAsync("Contract", HttpContext.RequestAborted)) return Forbid();
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> GetContract(Guid id)
        {
            if (!await access.CanAsync("Contract", "View", id, HttpContext.RequestAborted)) return Forbid();
            var data = await db.Contracts.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id && !f.IsDeleted, HttpContext.RequestAborted);
            if (data == null) return NotFound();
            var attachments = db.Attachments.AsNoTracking().Where(a => a.EntityId == id &&
                a._AttachType == _AttachType.ContractAttach && !a.IsDeleted);
            data.Attachments = await (await access.ApplyAsync(attachments, "View", HttpContext.RequestAborted)).ToListAsync(HttpContext.RequestAborted);
            ViewBag.CanEdit = await access.AllowsRowAsync(data, "Edit", HttpContext.RequestAborted);
            return Ok(new { data.Id, data.CTitle, data.Employer, data.Contractor, data.fromDate, data.fromDateSh, data.toDate, data.toDateSh, data.description, data.Attachments, canEdit = (bool)ViewBag.CanEdit });
        }

        public async Task<IActionResult> GetAllContract()
        {
            if (!await access.HasViewAsync("Contract", HttpContext.RequestAborted)) return Forbid();
            var data = await (await access.ApplyAsync(db.Contracts.AsNoTracking().Where(contract => !contract.IsDeleted), "View", HttpContext.RequestAborted)).ToListAsync(HttpContext.RequestAborted);
            return PartialView(data);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> delContract(Guid id)
        {
            if (!await access.CanAsync("Contract", "Delete", id, HttpContext.RequestAborted)) return Forbid();
            var data = await db.Contracts.FirstOrDefaultAsync(f => f.Id == id && !f.IsDeleted, HttpContext.RequestAborted);
            if (data == null) return NotFound();
            var user = await userManager.GetUserAsync(User);
            if (user == null) return Unauthorized();
            data.IsDeleted = true;
            data.UserModifyID = user.Id;
            data.UserModify = user.FullName;
            data.ModifyDate = DateTime.Now;
            data.ModifyDateTxt = dtService.GetDateTimePersian();
            await db.SaveChangesAsync(HttpContext.RequestAborted);
            return Ok();
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> AddContract(Contract model)
        {
            if (model == null) return BadRequest();
            var ct = HttpContext.RequestAborted;
            if (!await access.HasViewAsync("Contract", ct)) return Forbid();
            if (model.Id == Guid.Empty)
            {
                if (!await access.HasAsync("Contract", "Create", ct)) return Forbid();
            }
            else if (!await access.CanAsync("Contract", "Edit", model.Id, ct)) return Forbid();
            if (!ModelState.IsValid) return Ok(new { Status = false, Result = new { } });
            var user = await userManager.GetUserAsync(User);
            if (user == null) return Unauthorized();

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            try
            {
                var create = model.Id == Guid.Empty;
                var existing = create ? null : await db.Contracts.FirstOrDefaultAsync(c => c.Id == model.Id && !c.IsDeleted, ct);
                if (!create && existing == null) return NotFound();
                var target = existing ?? new Contract
                {
                    Id = Guid.NewGuid(), UserCreatorID = user.Id, UserCreator = user.FullName
                };
                target.CTitle = model.CTitle;
                target.Employer = model.Employer;
                target.Contractor = model.Contractor;
                target.fromDate = model.fromDate;
                target.fromDateSh = model.fromDateSh;
                target.toDate = model.toDate;
                target.toDateSh = model.toDateSh;
                target.description = model.description;
                target.UserModifyID = user.Id;
                target.UserModify = user.FullName;
                target.ModifyDate = DateTime.Now;
                target.ModifyDateTxt = dtService.GetDateTimePersian();

                if (create) db.Contracts.Add(target);
                await db.SaveChangesAsync(ct);
                var changes = await access.PrepareAttachmentChangesAsync(target.Id, _AttachType.ContractAttach, model.Attachments, user.FullName, ct, parentCreated: create);
                if (changes == null) return Forbid();
                db.Attachments.UpdateRange(fileSaver.SaveAttachments(changes, _AttachType.ContractAttach, removeFile: false));
                if (!await access.IsWriteAuthorityCurrentAsync(ct)) return Forbid();
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                return Ok(new { Status = true, Result = new { } });
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception)
            {
                return BadRequest();
            }
        }
    }
}