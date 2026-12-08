using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.ApplicationServices.Cartables.Abstractions;
using CRM.Core.ApplicationServices.Cartables.Queries.GetCartableFactors;
using CRM.Core.ApplicationServices.Cartables.Queries.GetCartableSupply;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.Core.Domain.AppUsers.Repositories;
using CRM.Core.Domain.PreFactors.Rules;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.Cartables.Repositories;
using CRM.EndPoint.FrontEnd.Models.Cartable;
using CRM.EndPoint.FrontEnd.Models.PreFactors;
using CRM.EndPoint.FrontEnd.Models.Factor;
using CRM.EndPoint.FrontEnd.IServices.ViewRender;

namespace CRM.EndPoint.FrontEnd.Services.Cartables;
public sealed class CartableEffects(Service service, PreFactorService factors, CRM.EndPoint.FrontEnd.Security.DocumentAccessPolicy access) : ICartableEffects
{
    public int ParseNumber(string value) => TextService.convertToInt(TextService.ToEnglishNumber(value ?? ""));
    public Task FillPreFactorDetailsAsync(IList<PreFactor> data, CancellationToken ct) => factors.FillDetailsAsync(data, combinedCartable: true);
    public async Task<object> GetEnvelopeAsync(AppUser user, int chats, CancellationToken ct) => new
    {
        cartableTab = (await access.GetCartableAccessAsync(ct)).PreferredTab,
        countObj = await service.GetCartableCountObj(user, ct),
        emailsCount = await service.GetEmailsNotSeenCount(Guid.Parse(user.Id)),
        chatsCount = chats
    };
}

public sealed class CartablePresentation(IViewRenderService views, IAccountUserRepository users, CRM.EndPoint.FrontEnd.Security.DocumentAccessPolicy access) : ICartablePresentation
{
    public async Task<object> PreFactorsAsync(CartablePreFactors data, CancellationToken ct)
    {
        var supplyUsers = new List<AppUser>();
        if (data.Data.Any(p => PreFactorWorkflowRules.CanPerform(p, "AssignTamin")) &&
            await access.HasAnyAsync("PreFactor", "AssignTamin", ct))
            supplyUsers = (await users.GetInRoleAsync("کارشناس تامین", ct)).ToList();
        return new
        {
            count = data.Data.Count,
            totalCount = data.Page?.TotalCount ?? data.Data.Count,
            page = data.Page?.Page ?? 1,
            pageSize = data.Page?.PageSize ?? data.Data.Count,
            filterCounts = data.Page?.FilterCounts,
            html = await views.RenderToStringAsync("PreFactorAcceptedPartial",
                new PrefactorViewModel { data = data.Data, _Setting = data.Setting, UserTamin = supplyUsers },
                new Dictionary<string, object> { ["StandalonePreFactorCards"] = data.Page != null })
        };
    }
    public async Task<object> FactorsAsync(CartableFactorData data, int passType, CancellationToken ct) => new
    {
        count = (data.Factors?.Count ?? 0) + (data.ExternalGroups?.Sum(group => group.Invoices.Count) ?? 0),
        autoOpenFactorId = data.AutoOpenFactorId,
        html = await views.RenderToStringAsync("FactorPartial", new FactorsViewModel { Factors = data.Factors, _Setting = data.Setting, ExternalGroups = data.ExternalGroups }, new Dictionary<string, object> { { "PassType", passType } })
    };
    public async Task<object> SupplyAsync(CartableSupplyResult data, CancellationToken ct) => new
    {
        count = data.Data.PreFactors.Count,
        html = await views.RenderToStringAsync("GetPreFactorTaminExpert", new TaminViewModel { PreFactors = data.Data.PreFactors, Setting = data.Setting, UserId = data.UserId, IsAdmin = data.IsAdmin, OrderNumbers = data.Data.OrderNumbers }),
        filterCounts = data.Data.FilterCounts
    };
    public async Task<object> FinancialAsync(CartableFinancialData data, CancellationToken ct) => new
    {
        count = data.Data.Count,
        html = await views.RenderToStringAsync("GetPreFactorFinancialExpert", data.Data.Select(x => new PreFactorFinancialExpertVModel { PreFactor = x.PreFactor, NotAcceptedFiAccCount = x.NotAcceptedFiAccCount, NotAcceptedMdAccCount = x.NotAcceptedMdAccCount, TotalAccCount = x.TotalAccCount, AllStatementsApproved = x.AllStatementsApproved, CanShowAccountancyTotals = x.CanShowAccountancyTotals, ReceiveAmount = x.ReceiveAmount }).ToList()),
        filterCounts = data.FilterCounts
    };
    public async Task<object> SalesAsync(CartableSalesData data, CancellationToken ct) => new
    {
        count = data.Data.Count,
        html = await views.RenderToStringAsync("GetPreFactorSalesAdmin", data.Data.Select(x => new PreFactorSalesAdminViewModel { PreFactor = x.PreFactor, CanShowAccountancyTotals = x.CanShowAccountancyTotals, ReceiveAmount = x.ReceiveAmount, SumTotalAmountTax = x.SumTotalAmountTax, PaymentAmount = x.PaymentAmount }).ToList()),
        filterCounts = data.FilterCounts
    };
}
