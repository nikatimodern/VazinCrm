using System;
using System.IO;
using CRM.Core.ApplicationServices.HumanResources.Queries.GetEducationDocument;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.HumanResources.Commands.SaveEmployeeProfile;
using CRM.Core.ApplicationServices.HumanResources.Commands.SetHrAccountStatus;
using CRM.Core.ApplicationServices.HumanResources.Commands.ManageHrAccount;
using CRM.Core.ApplicationServices.HumanResources.Queries.GetHrAccountCandidates;
using CRM.Core.ApplicationServices.HumanResources.Commands.SaveEmploymentContract;
using CRM.Core.ApplicationServices.HumanResources.Commands.SaveHrOrganizationItem;
using CRM.Core.ApplicationServices.HumanResources.Commands.SaveHrCareerChange;
using CRM.Core.ApplicationServices.HumanResources.Commands.SaveHrWarningDays;
using CRM.Core.Domain.HumanResources.Services;
using CRM.Core.ApplicationServices.HumanResources.Queries.GetEmployeeDirectory;
using CRM.Core.ApplicationServices.HumanResources.Queries.GetHrCareerHistory;
using CRM.Core.ApplicationServices.HumanResources.Queries.GetHrOrganizationPage;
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
        string editor = null, int historyPage = 1, HrDirectoryFilter filter = HrDirectoryFilter.All, int pageSize = 20, CancellationToken ct = default,
        int historyPageSize = 20, HrCareerHistorySort historySort = HrCareerHistorySort.EffectiveNewest,
        int employmentHistoryPage = 1, int assignmentHistoryPage = 1, bool lazyEditor = false)
    {
        ViewData["HrLazyEditor"] = lazyEditor;
        return View(await dispatcher.QueryAsync(new GetEmployeeDirectoryQuery(search, page, employeeId, contractPage, sort, editor, historyPage, filter, pageSize,
            historyPageSize, historySort, employmentHistoryPage, assignmentHistoryPage, LazyEditor: lazyEditor), ct));
    }

    [HttpGet]
    public async Task<IActionResult> EmployeeEditor(Guid employeeId, string editor = "employee",
        string search = null, int page = 1, int pageSize = 20,
        EmployeeDirectorySort sort = EmployeeDirectorySort.PersonnelCode, HrDirectoryFilter filter = HrDirectoryFilter.All,
        CancellationToken ct = default)
    {
        if (employeeId == Guid.Empty || editor is not ("employee" or "employment" or "organization" or "account"))
            return BadRequest();
        var result = await dispatcher.QueryAsync(new GetEmployeeDirectoryQuery(search, page, employeeId,
            Sort: sort, Editor: editor, Filter: filter, PageSize: pageSize,
            IncludeCreateCandidates: false, EditorOnly: true, LazyEditor: true), ct);
        if (!result.CanView || result.Selected == null) return Forbid();
        ViewData["HrEditorMode"] = "edit";
        ViewData["HrLazyEditor"] = true;
        return PartialView("_EmployeeEditor", result);
    }

    [HttpGet]
    public async Task<IActionResult> ContractDossier(Guid employeeId, int contractPage = 1, string search = null,
        int page = 1, int pageSize = 20, EmployeeDirectorySort sort = EmployeeDirectorySort.PersonnelCode,
        HrDirectoryFilter filter = HrDirectoryFilter.All, CancellationToken ct = default)
    {
        if (employeeId == Guid.Empty) return BadRequest();
        var result = await dispatcher.QueryAsync(new GetEmployeeDirectoryQuery(search, page, employeeId,
            ContractPage: contractPage, Sort: sort, Editor: "contracts", Filter: filter, PageSize: pageSize,
            IncludeCreateCandidates: false, EditorOnly: true), ct);
        if (!result.CanView || result.Selected == null) return Forbid();
        return PartialView("_ContractDossier", result);
    }

    [HttpGet]
    public async Task<IActionResult> DirectorySearch(string search, int page = 1, int pageSize = 20,
        EmployeeDirectorySort sort = EmployeeDirectorySort.PersonnelCode, HrDirectoryFilter filter = HrDirectoryFilter.All,
        CancellationToken ct = default)
    {
        var result = await dispatcher.QueryAsync(new GetEmployeeDirectoryQuery(search, page, null,
            Sort: sort, Filter: filter, PageSize: pageSize, IncludeCreateCandidates: false), ct);
        return result.CanView ? PartialView("_DirectorySearch", result) : Forbid();
    }

    [HttpGet]
    public async Task<IActionResult> CareerHistory(Guid employeeId, string search = null, int page = 1, int pageSize = 20,
        EmployeeDirectorySort sort = EmployeeDirectorySort.PersonnelCode, HrDirectoryFilter filter = HrDirectoryFilter.All,
        int historyPage = 1, int historyPageSize = 20, HrCareerHistorySort historySort = HrCareerHistorySort.EffectiveNewest,
        int employmentHistoryPage = 1, int assignmentHistoryPage = 1, CancellationToken ct = default)
    {
        var result = await dispatcher.QueryAsync(new GetHrCareerHistoryQuery(employeeId, search, page, pageSize, sort, filter,
            historyPage, historyPageSize, historySort, employmentHistoryPage, assignmentHistoryPage), ct);
        return result == null ? Forbid() : PartialView("_Career", result);
    }

    [HttpGet]
    public Task<IActionResult> Departments(string search, CancellationToken ct) =>
        OrganizationPage(HrOrganizationPageKind.Departments, "OrganizationCatalog", search, ct);

    [HttpGet]
    public Task<IActionResult> Positions(string search, CancellationToken ct) =>
        OrganizationPage(HrOrganizationPageKind.Positions, "OrganizationCatalog", search, ct);

    [HttpGet]
    public Task<IActionResult> OrganizationChart(CancellationToken ct) =>
        OrganizationPage(HrOrganizationPageKind.Chart, "OrganizationChart", null, ct);

    [HttpGet]
    public Task<IActionResult> Settings(CancellationToken ct) =>
        OrganizationPage(HrOrganizationPageKind.Settings, "Settings", null, ct);

    private async Task<IActionResult> OrganizationPage(HrOrganizationPageKind kind, string view, string search, CancellationToken ct)
    {
        var page = await dispatcher.QueryAsync(new GetHrOrganizationPageQuery(kind, search), ct);
        return page == null ? Forbid() : View(view, page);
    }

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
            input.FirstName, input.LastName, null, input.RowVersion, details, document), ct);
        if (result.Status == EmployeeSaveStatus.Denied) return Forbid();
        if (result.Status == EmployeeSaveStatus.NotFound) return NotFound();
        var message = result.Status switch
        {
            EmployeeSaveStatus.Saved => "اطلاعات پرسنلی ذخیره شد.",
            EmployeeSaveStatus.Conflict => EmployeeConflictMessage(result),
            _ => "اطلاعات پرسنلی معتبر نیست."
        };
        var status = result.Status == EmployeeSaveStatus.Saved ? 200 : result.Status == EmployeeSaveStatus.Conflict ? 409 : 400;
        return SaveResponse(status, message, result.Id ?? input.Id, sort);
    }
    [HttpGet]
    public async Task<IActionResult> AccountCandidates(Guid employeeId, string search, CancellationToken ct)
    {
        var result = await dispatcher.QueryAsync(new GetHrAccountCandidatesQuery(employeeId, search), ct);
        return result == null ? Forbid() : Json(result);
    }

    [HttpPost]
    public async Task<IActionResult> ManageAccount(Guid employeeId, HrAccountOperation operation, byte[] rowVersion,
        string accountId, string userName, string phoneNumber, string email, string password, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return SaveResponse(400, "اطلاعات حساب معتبر نیست.", employeeId, null);
        var result = await dispatcher.CommandAsync(new ManageHrAccountCommand(new HrAccountChange(employeeId,
            operation, rowVersion, accountId, userName, phoneNumber, email, password)), ct);
        var successMessage = operation switch
        {
            HrAccountOperation.Create => "حساب کاربری ایجاد شد. برای اتصال، ثبت اتصال را بزنید.",
            HrAccountOperation.Link => "حساب کاربری متصل شد.",
            _ => "ارتباط حساب قطع شد. حساب کاربری حذف نشده است."
        };
        if (result.Status == EmployeeSaveStatus.Saved && Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            return Json(new { message = successMessage, employeeId, account = result.Account, rowVersion = result.RowVersion });
        return result.Status switch
        {
            EmployeeSaveStatus.Saved => SaveResponse(200, successMessage, employeeId, null),
            EmployeeSaveStatus.Denied => Forbid(),
            EmployeeSaveStatus.NotFound => NotFound(),
            EmployeeSaveStatus.Conflict => SaveResponse(409, result.Message ?? "اطلاعات تغییر کرده است. پرونده را دوباره باز کنید.", employeeId, null),
            _ => SaveResponse(400, result.Message ?? "اطلاعات حساب معتبر نیست.", employeeId, null)
        };
    }

    [HttpPost]
    public async Task<IActionResult> SetAccountStatus(Guid employeeId, bool? enabled, CancellationToken ct)
    {
        if (!ModelState.IsValid || employeeId == Guid.Empty || !enabled.HasValue)
            return SaveResponse(400, "وضعیت حساب کاربری معتبر نیست.", employeeId, null);
        var result = await dispatcher.CommandAsync(new SetHrAccountStatusCommand(employeeId, enabled.Value), ct);
        if (result == EmployeeSaveStatus.Denied) return Forbid();
        if (result == EmployeeSaveStatus.NotFound) return NotFound();
        return result == EmployeeSaveStatus.Saved
            ? SaveResponse(200, enabled.Value ? "حساب کاربری فعال شد." : "حساب کاربری غیرفعال شد.", employeeId, null)
            : SaveResponse(409, "تغییر وضعیت حساب انجام نشد. اطلاعات حساب را دوباره بررسی کنید.", employeeId, null);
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
    public async Task<IActionResult> SaveOrganizationItem(HrOrganizationChange input, CancellationToken ct)
    {
        var redirect = input?.Kind == HrOrganizationItemKind.Position ? nameof(Positions) : nameof(Departments);
        if (!ModelState.IsValid)
            return SaveResponse(400, "اطلاعات واحد یا سمت معتبر نیست.", null, null, redirect);
        var result = await dispatcher.CommandAsync(new SaveHrOrganizationItemCommand(input), ct);
        return result switch
        {
            EmployeeSaveStatus.Saved => SaveResponse(200, "اطلاعات ساختار سازمانی ذخیره شد.", null, null, redirect),
            EmployeeSaveStatus.Conflict => SaveResponse(409, "اطلاعات تغییر کرده، کد تکراری است یا مورد انتخابی انتساب فعال دارد.", null, null, redirect),
            EmployeeSaveStatus.NotFound => NotFound(),
            EmployeeSaveStatus.Denied => Forbid(),
            _ => SaveResponse(400, "نام یا رابطهٔ انتخاب‌شده معتبر نیست.", null, null, redirect)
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
    public async Task<IActionResult> SaveWarningDays(int? days, CancellationToken ct)
    {
        if (!ModelState.IsValid || !days.HasValue)
            return SaveResponse(400, "بازهٔ هشدار باید عددی بین صفر و ۳۶۵ روز باشد.", null, null, nameof(Settings));
        var result = await dispatcher.CommandAsync(new SaveHrWarningDaysCommand(days.Value), ct);
        if (result == EmployeeSaveStatus.Denied) return Forbid();
        return result == EmployeeSaveStatus.Saved
            ? SaveResponse(200, "بازهٔ هشدار ذخیره شد.", null, null, nameof(Settings))
            : SaveResponse(400, "بازهٔ هشدار باید عددی بین صفر و ۳۶۵ روز باشد.", null, null, nameof(Settings));
    }

    private static string EmployeeConflictMessage(EmployeeSaveResult result)
    {
        var field = result.ConflictField switch
        {
            EmployeeConflictField.NationalCode => "کد ملی",
            EmployeeConflictField.BirthCertificateNumber => "شماره شناسنامه",
            EmployeeConflictField.PersonnelCode => "کد پرسنلی",
            EmployeeConflictField.Account => "حساب کاربری ERP",
            _ => null
        };
        if (field != null)
        {
            var profile = string.IsNullOrEmpty(result.ConflictingEmployeeName)
                ? "پرونده دیگری" : $"پرونده «{result.ConflictingEmployeeName}» با کد پرسنلی {result.ConflictingPersonnelCode}";
            return $"{field} در {profile} ثبت شده است. لطفاً اطلاعات را بررسی کنید.";
        }
        return result.ConflictField switch
        {
            EmployeeConflictField.ConcurrentChange => "این پرونده پس از باز شدن فرم تغییر کرده است. فرم را ببندید و دوباره باز کنید.",
            EmployeeConflictField.Retry => "ذخیره به دلیل عملیات هم‌زمان انجام نشد. دوباره تلاش کنید.",
            _ => "ذخیره به دلیل تعارض اطلاعات انجام نشد. لطفاً اطلاعات را دوباره بررسی کنید."
        };
    }

    private IActionResult SaveResponse(int status, string message, Guid? employeeId, string sort, string action = nameof(Index))
    {
        if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            return StatusCode(status, new { message, employeeId = status == 200 ? employeeId : null });

        TempData["HrEmployeeMessage"] = message;
        TempData["HrEmployeeSuccess"] = status == 200;
        return RedirectToAction(action, new { employeeId, sort });
    }
}
