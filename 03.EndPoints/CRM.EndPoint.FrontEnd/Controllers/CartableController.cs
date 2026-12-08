using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Workspaces.Queries.GetWorkspacePage;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.Cartables.Repositories;
using CRM.Core.Domain.Factors.Entities;
using CRM.EndPoint.FrontEnd.Models;
using CRM.EndPoint.FrontEnd.Models.Cartable;
using CRM.EndPoint.FrontEnd.Services;
using CRM.EndPoint.FrontEnd.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using CRM.Core.ApplicationServices.Cartables.Queries.GetCartablePreFactors;
using CRM.Core.ApplicationServices.Cartables.Queries.GetCartableFactors;
using CRM.Core.ApplicationServices.Cartables.Queries.GetCartableSupply;
using CRM.Core.ApplicationServices.Cartables.Queries.GetCartableFinancial;
using CRM.Core.ApplicationServices.Cartables.Queries.GetCartableSales;
using CRM.Core.ApplicationServices.Cartables.Queries.GetCartableOwnPreFactors;
using CRM.Core.ApplicationServices.Cartables.Queries.GetCartableModalFactors;
using CRM.Core.ApplicationServices.Cartables.Queries.GetCartableEnvelope;
using CRM.Core.ApplicationServices.Cartables.Queries.GetCartablePreFactorsHtml;
using CRM.Core.ApplicationServices.Cartables.Queries.GetCartableFactorsHtml;
using CRM.Core.ApplicationServices.Cartables.Queries.GetCartableModalFactorsHtml;
using CRM.Core.ApplicationServices.Cartables.Queries.GetCartableSupplyHtml;
using CRM.Core.ApplicationServices.Cartables.Queries.GetCartableFinancialHtml;
using CRM.Core.ApplicationServices.Cartables.Queries.GetCartableSalesHtml;

namespace CRM.EndPoint.FrontEnd.Controllers;
[Authorize]
public class CartableController(ICqrsDispatcher dispatcher, DocumentAccessPolicy documentAccess) : Controller
{
    [Authorize(Policy = "NotCustomerOnly")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (!(await documentAccess.GetCartableAccessAsync(ct)).CanOpen) return Forbid();
        var data = await dispatcher.QueryAsync(new GetWorkspacePageQuery("Cartable"), ct);
        ViewBag.SubTitle = "کارتابل من";
        ViewBag.Head = "Cartable";
        return View(data);
    }

    [Authorize(Policy = "NotCustomerOnly"), HttpGet]
    public async Task<IActionResult> GetCountEnvelope(CancellationToken ct) => Ok(await dispatcher.QueryAsync(new GetCartableEnvelopeQuery(), ct));
    [HttpPost, Authorize]
    public async Task<IActionResult> PreFactorAcceptedPartial([FromBody] FilterVModel model, CancellationToken ct)
    {
        if (!await documentAccess.HasViewAsync("PreFactor", ct)) return Forbid();
        return Ok(await dispatcher.QueryAsync(new GetCartablePreFactorsHtmlQuery(model.ToApplicationFilter()), ct));
    }
    [HttpPost, Authorize]
    public async Task<IActionResult> PreFactorListPartial([FromBody] PreFactorListFilterVModel model, CancellationToken ct)
    {
        if (!await documentAccess.HasViewAsync("PreFactor", ct)) return Forbid();
        if (model == null || !ValidPreFactorListStage(model.Stage) || !ValidPreFactorApprovalStatus(model.ApprovalStatus)) return BadRequest();
        return Ok(await dispatcher.QueryAsync(new GetCartablePreFactorsHtmlQuery(model.ToApplicationFilter(),
            new CartablePreFactorListOptions(model.Stage, model.Page, model.PageSize, model.ApprovalStatus)), ct));
    }

    private static bool ValidPreFactorListStage(int? stage) => !stage.HasValue || stage.Value is >= 0 and <= 13 and not 9;
    private static bool ValidPreFactorApprovalStatus(int status) => status is -1 or 1 or 2 or 3;

    [HttpPost, Authorize]
    public async Task<IActionResult> PrefactorExportToExcel([FromBody] PreFactorListFilterVModel model, CancellationToken ct)
    {
        if (!await documentAccess.CanExportExcelAsync("PreFactor", ct)) return Forbid();
        if (model == null || !ValidPreFactorListStage(model.Stage) || !ValidPreFactorApprovalStatus(model.ApprovalStatus)) return BadRequest();
        var listOptions = model.Standalone ? new CartablePreFactorListOptions(model.Stage, model.Page, model.PageSize, model.ApprovalStatus) : null;
        var preFactors = (await dispatcher.QueryAsync(new GetCartablePreFactorsQuery(model.ToApplicationFilter(),
            ExportExcel: true, ListOptions: listOptions), ct)).Data;
        var columns = new List<ExcelColumnConfig<PreFactor>>
        {
            new()
            {
                Header = "شماره سریال",
                ValueSelector = x => x.SerialNumber
            },
            new()
            {
                Header = "نوع",
                ValueSelector = x => x.OfficialType == 1 ? "رسمی" : "غیر رسمی"
            },
            new()
            {
                Header = "تاریخ صدور",
                ValueSelector = x => TextService.ToEnglishNumber(x.Date)
            },
            new()
            {
                Header = "تاریخ اعتبار",
                ValueSelector = x => TextService.ToEnglishNumber(x.ValidityDade)
            },
            new()
            {
                Header = "جمع کل",
                ValueSelector = x => x.SumTotalAmount,
                NumberFormat = "#,##0_-ريال"
            },
            new()
            {
                Header = "جمع کل با ارزش افزوده",
                ValueSelector = x => x.SumTotalAmount + x.TotalTax - x.Discount,
                NumberFormat = "#,##0_-ريال"
            },
            new()
            {
                Header = "مشتری",
                ValueSelector = x => $"{x.Customer} {x.AgentName}"},
            new()
            {
                Header = "کارشناس فروش",
                ValueSelector = x => x.UserCreator
            },
            new()
            {
                Header = "وضعیت",
                ValueSelector = x => x.PftypeTxt
            },
            new()
            {
                Header = "تایید",
                ValueSelector = x => x.Accepted == true ? "بله" : "خیر"
            },
            new()
            {
                Header = "صادراتی",
                ValueSelector = x => x.Export == true ? "بله" : "خیر"
            }
        };
        return ExcelExportService.ExportToExcel(preFactors, columns, "PreFactors");
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> FactorExportToExcel([FromBody] FactorVModel model, CancellationToken ct)
    {
        if (!await documentAccess.CanExportExcelAsync("Factor", ct)) return Forbid();
        var factors = (await dispatcher.QueryAsync(new GetCartableFactorsQuery(model.FModel.ToApplicationFilter(), model.CustomerId, ExportExcel: true), ct)).Factors;
        var columns = new List<ExcelColumnConfig<Factor>>
        {
            new()
            {
                Header = "شماره سریال",
                ValueSelector = x => x.SerialNumber
            },
            new()
            {
                Header = "نوع",
                ValueSelector = x => x.OfficialType == 1 ? "رسمی" : "غیر رسمی"
            },
            new()
            {
                Header = "تاریخ",
                ValueSelector = x => TextService.ToEnglishNumber(x.Date)
            },
            new()
            {
                Header = "شماره پیش فاکتور",
                ValueSelector = x => x.PfactorSerialNumber
            },
            new()
            {
                Header = "جمع کل",
                ValueSelector = x => x.SumTotalAmount,
                NumberFormat = "#,##0_-ريال"
            },
            new()
            {
                Header = "جمع کل با ارزش افزوده",
                ValueSelector = x => x.PaymentAmount,
                NumberFormat = "#,##0_-ريال"
            },
            new()
            {
                Header = "مشتری",
                ValueSelector = x => $"{x.Customer} {x.AgentName}"},
            new()
            {
                Header = "کارشناس فروش",
                ValueSelector = x => x.SelerFullName
            },
            new()
            {
                Header = "شماره فاکتور مالی",
                ValueSelector = x => x.SnFinancial
            },
            new()
            {
                Header = "وضعیت",
                ValueSelector = x => x.statusTxt
            },
            new()
            {
                Header = "صادراتی",
                ValueSelector = x => x.Export == true ? "بله" : "خیر"
            },
            new()
            {
                Header = "ثبت شده توسط",
                ValueSelector = x => x.UserCreator
            }
        };
        return ExcelExportService.ExportToExcel(factors, columns, "PreFactors");
    }

    [HttpGet, Authorize]
    public async Task<IActionResult> GetPreFactorTaminExpert(string serVal, int type, CancellationToken ct)
    {
        if (!(await documentAccess.GetCartableAccessAsync(ct)).SupplyPreFactor) return Forbid();
        return Ok(await dispatcher.QueryAsync(new GetCartableSupplyHtmlQuery(serVal, type), ct));
    }
    [HttpGet, Authorize]
    public async Task<IActionResult> GetPreFactorFinancialExpert(string serVal, int type = 1, CancellationToken ct = default)
    {
        if (!(await documentAccess.GetCartableAccessAsync(ct)).FinancialPreFactor) return Forbid();
        return Ok(await dispatcher.QueryAsync(new GetCartableFinancialHtmlQuery(serVal, type), ct));
    }
    [HttpGet]
    public async Task<IActionResult> GetSelesExpertPartial(CancellationToken ct)
    {
        if (!await documentAccess.HasViewAsync("PreFactor", ct)) return Forbid();
        return PartialView(await dispatcher.QueryAsync(new GetCartableOwnPreFactorsQuery(), ct));
    }
    [HttpGet, Authorize]
    public async Task<IActionResult> GetPreFactorSalesAdmin(string serVal, int type, CancellationToken ct)
    {
        if (!(await documentAccess.GetCartableAccessAsync(ct)).SalesPreFactor) return Forbid();
        return Ok(await dispatcher.QueryAsync(new GetCartableSalesHtmlQuery(serVal, type), ct));
    }
    [HttpPost]
    public async Task<IActionResult> FactorPartial([FromBody] FactorVModel model, CancellationToken ct)
    {
        if (!await documentAccess.HasViewAsync("Factor", ct)) return Forbid();
        return Ok(await dispatcher.QueryAsync(new GetCartableFactorsHtmlQuery(model.FModel.ToApplicationFilter(), model.CustomerId, model.PassType, model.IncludeExternal), ct));
    }
    [HttpGet]
    public async Task<IActionResult> GetPreFactorInvoicesModal(Guid id, CancellationToken ct, bool customerProfile = false)
    {
        if (id == Guid.Empty || !await documentAccess.CanAsync("PreFactor", "View", id, ct)) return Forbid();
        if (!await documentAccess.HasViewAsync("Factor", ct) &&
            !await documentAccess.CanViewExternalInvoicesAsync(ct)) return Forbid();

        var filter = new FilterVModel { EntityId = id.ToString() };
        var customerPresentation = customerProfile || await documentAccess.IsExternalCustomerAsync(ct);
        return Ok(await dispatcher.QueryAsync(new GetCartableFactorsHtmlQuery(filter.ToApplicationFilter(), null,
            customerPresentation ? 1 : 4, true, RespectCustomerSettings: customerPresentation), ct));
    }

    [HttpGet]
    public async Task<IActionResult> GetAllFactorsPartialModal(Guid id, int type, CancellationToken ct)
    {
        if (!await documentAccess.HasViewAsync("Factor", ct)) return Forbid();
        return Ok(await dispatcher.QueryAsync(new GetCartableModalFactorsHtmlQuery(id, type), ct));
    }
}
