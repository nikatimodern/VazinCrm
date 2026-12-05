using System;
using System.IO;
using CRM.Core.ApplicationServices.HumanResources.Queries.GetEducationDocument;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.HumanResources.Commands.SaveEmployeeProfile;
using CRM.Core.ApplicationServices.HumanResources.Commands.SaveEmploymentContract;
using CRM.Core.ApplicationServices.HumanResources.Commands.SaveHrOrganizationItem;
using CRM.Core.ApplicationServices.HumanResources.Commands.SaveHrCareerChange;
using CRM.Core.ApplicationServices.HumanResources.Commands.SaveHrWarningDays;
using CRM.Core.Domain.HumanResources.Services;
using CRM.Core.ApplicationServices.HumanResources.Queries.GetEmployeeDirectory;
using CRM.Core.ApplicationServices.Security;
using CRM.Core.Domain.HumanResources.Repositories;
using CRM.EndPoint.FrontEnd.Models.HumanResources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CRM.EndPoint.FrontEnd.Controllers;

// Senior-administrator-only HR access until Access Catalog integration.
// Application handlers independently enforce the server-resolved scopes.
[Authorize(Roles = AppRoles.Admin)]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class HumanResourcesController(ICqrsDispatcher dispatcher) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(string search, int page = 1, Guid? employeeId = null,
        int contractPage = 1, EmployeeDirectorySort sort = EmployeeDirectorySort.PersonnelCode,
        string editor = null, int historyPage = 1, HrDirectoryFilter filter = HrDirectoryFilter.All, CancellationToken ct = default) =>
        View(await dispatcher.QueryAsync(new GetEmployeeDirectoryQuery(search, page, employeeId, contractPage, sort, editor, historyPage, filter), ct));

    [HttpPost]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 6 * 1024 * 1024)]
    public async Task<IActionResult> SaveEmployee(EmployeeProfileForm input, CancellationToken ct, [FromQuery] string sort = null)
    {
        if (!ModelState.IsValid || !input.TryGetDetails(out var details))
        {
            return SaveResponse(400, "اطلاعات واردشده یا تاریخ تولد معتبر نیست.", input.Id, sort);
        }
        byte[] document = null;
        if (input.EducationDocument != null)
        {
            if (input.EducationDocument.Length is < 8 or > 5 * 1024 * 1024)
            {
                return SaveResponse(400, "حجم مدرک تحصیلی معتبر نیست (حداکثر ۵ مگابایت).", input.Id, sort);
            }
            using var buffer = new MemoryStream();
            await input.EducationDocument.CopyToAsync(buffer, ct);
            document = buffer.ToArray();
        }
        var result = await dispatcher.CommandAsync(new SaveEmployeeProfileCommand(input.Id,
            input.FirstName, input.LastName, input.AppUserId, input.RowVersion, details, document), ct);
        if (result.Status == EmployeeSaveStatus.Denied) return Forbid();
        if (result.Status == EmployeeSaveStatus.NotFound) return NotFound();
        var message = result.Status switch
        {
            EmployeeSaveStatus.Saved => "اطلاعات پرسنلی ذخیره شد.",
            EmployeeSaveStatus.Conflict => "کد پرسنلی، کد ملی یا حساب تکراری است، یا اطلاعات هم‌زمان تغییر کرده است. دوباره بررسی کنید.",
            _ => "اطلاعات پرسنلی معتبر نیست."
        };
        var status = result.Status == EmployeeSaveStatus.Saved ? 200 : result.Status == EmployeeSaveStatus.Conflict ? 409 : 400;
        return SaveResponse(status, message, result.Id ?? input.Id, sort);
    }
    [HttpGet]
    public async Task<IActionResult> DownloadEducationDocument(Guid employeeId, CancellationToken ct)
    {
        var document = await dispatcher.QueryAsync(new GetEducationDocumentQuery(employeeId), ct);
        if (document == null) return NotFound();
        var extension = document.ContentType switch
        {
            "application/pdf" => "pdf", "image/jpeg" => "jpg", "image/png" => "png", _ => null
        };
        if (extension == null) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(document.Content, "application/octet-stream", "education-document." + extension);
    }

    [HttpPost]
    public async Task<IActionResult> SaveContract(EmploymentContractForm input, CancellationToken ct, [FromQuery] string sort = null)
    {
        if (!ModelState.IsValid || !input.TryGetChange(out var change))
        {
            return SaveResponse(400, "اطلاعات قرارداد یا تاریخ‌ها معتبر نیست.", input.EmployeeId, sort);
        }
        var result = await dispatcher.CommandAsync(new SaveEmploymentContractCommand(change), ct);
        if (result.Status == ContractSaveStatus.Denied) return Forbid();
        if (result.Status == ContractSaveStatus.NotFound) return NotFound();
        var message = result.Status switch
        {
            ContractSaveStatus.Saved => "عملیات قرارداد با موفقیت ثبت شد.",
            ContractSaveStatus.Conflict => "شماره قرارداد تکراری است یا اطلاعات هم‌زمان تغییر کرده است؛ دوباره بررسی کنید.",
            ContractSaveStatus.Overlap => "بازه قرارداد با قرارداد تأییدشده دیگری هم‌پوشانی دارد.",
            ContractSaveStatus.InvalidPredecessor => "ارتباط با قرارداد قبلی یا تمدید موجود معتبر نیست.",
            _ => "اطلاعات یا وضعیت قرارداد برای این عملیات معتبر نیست."
        };
        var status = result.Status == ContractSaveStatus.Saved ? 200 : result.Status == ContractSaveStatus.Invalid ? 400 : 409;
        return SaveResponse(status, message, input.EmployeeId, sort);
    }
    [HttpPost]
    public async Task<IActionResult> SaveOrganizationItem(HrOrganizationChange input, CancellationToken ct, [FromQuery] string sort = null)
    {
        if (!ModelState.IsValid)
            return SaveResponse(400, "اطلاعات واحد یا سمت معتبر نیست.", null, sort);
        var result = await dispatcher.CommandAsync(new SaveHrOrganizationItemCommand(input), ct);
        return result switch
        {
            EmployeeSaveStatus.Saved => SaveResponse(200, "اطلاعات ساختار سازمانی ذخیره شد.", null, sort),
            EmployeeSaveStatus.Conflict => SaveResponse(409, "اطلاعات تغییر کرده، کد یا سمت متناظر تکراری است یا مورد انتخابی انتساب فعال دارد.", null, sort),
            EmployeeSaveStatus.NotFound => NotFound(),
            EmployeeSaveStatus.Denied => Forbid(),
            _ => SaveResponse(400, "نام، کد یا رابطهٔ انتخاب‌شده معتبر نیست.", null, sort)
        };
    }

    [HttpPost]
    public async Task<IActionResult> SaveCareerChange(Guid employeeId, HrCareerOperation operation, string effectiveDateText,
        string employmentType, string reason, Guid? departmentId, Guid? positionId, Guid? managerId,
        CancellationToken ct, [FromQuery] string sort = null)
    {
        if (!ModelState.IsValid || !HrPersianDate.TryParseOptional(effectiveDateText, out var date) || !date.HasValue)
            return SaveResponse(400, "تاریخ مؤثر یا اطلاعات واردشده معتبر نیست.", employeeId, sort);
        var result = await dispatcher.CommandAsync(new SaveHrCareerChangeCommand(new HrCareerChange(employeeId,
            operation, date.Value, employmentType, reason, departmentId, positionId, managerId)), ct);
        return result switch
        {
            EmployeeSaveStatus.Saved => SaveResponse(200, "تغییر در سوابق شغلی ثبت شد.", employeeId, sort),
            EmployeeSaveStatus.Conflict => SaveResponse(409, "این عملیات با آخرین وضعیت، تاریخ یا انتساب موجود سازگار نیست.", employeeId, sort),
            EmployeeSaveStatus.NotFound => NotFound(),
            EmployeeSaveStatus.Denied => Forbid(),
            _ => SaveResponse(400, "اطلاعات استخدامی یا رابطهٔ سازمانی نامعتبر است.", employeeId, sort)
        };
    }

    [HttpPost]
    public async Task<IActionResult> SaveWarningDays(int? days, CancellationToken ct, [FromQuery] string sort = null)
    {
        if (!ModelState.IsValid || !days.HasValue)
            return SaveResponse(400, "بازهٔ هشدار باید عددی بین صفر و ۳۶۵ روز باشد.", null, sort);
        var result = await dispatcher.CommandAsync(new SaveHrWarningDaysCommand(days.Value), ct);
        if (result == EmployeeSaveStatus.Denied) return Forbid();
        return result == EmployeeSaveStatus.Saved
            ? SaveResponse(200, "بازهٔ هشدار ذخیره شد.", null, sort)
            : SaveResponse(400, "بازهٔ هشدار باید عددی بین صفر و ۳۶۵ روز باشد.", null, sort);
    }

    private IActionResult SaveResponse(int status, string message, Guid? employeeId, string sort)
    {
        if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            return StatusCode(status, new { message });

        TempData["HrEmployeeMessage"] = message;
        TempData["HrEmployeeSuccess"] = status == 200;
        return RedirectToAction(nameof(Index), new { employeeId, sort });
    }
}
