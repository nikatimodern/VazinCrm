using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.AccessCatalog.Repositories;

var checks = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException(name);
    Console.WriteLine("PASS " + name);
    checks++;
}
Check(new CartableAccessState { CanApproveDealFinancial = true }.PreferredTab == "TDealsId", "Deal-only capability opens the independent module");
Check(new CartableAccessState { CanApproveTransfer = true }.PreferredTab == "TTransfersId", "Transfer-only capability opens the independent module");
Check(new CartableAccessState { CanViewAccountancy = true, CanApproveAccountancy = true, CanApproveDealFinancial = true }.PreferredTab == "TInvoicesId", "Independent invoice module is preferred");
Check(new CartableAccessState { CanViewAccountancy = true, CanApproveAccountancy = true }.Invoice, "View plus any approval exposes the invoice module");
Check(!new CartableAccessState { CanViewAccountancy = true }.CanOpen, "Accountancy View alone cannot open a work queue");
Check(!new CartableAccessState { CanApproveAccountancy = true }.Invoice, "Approval without View cannot open invoices");
Check(!new CartableAccessState { CanPayRequestAmount = true }.Invoice, "Request payment does not expose invoices");
Check(new CartableAccessState { CanApproveRequestAmount = true, CanApproveTransfer = true }.PreferredTab == "TRequestAmountsId", "Unified request queue remains the default");
Check(new CartableAccessState { CanPayRequestAmount = true }.PreferredTab == "TRequestAmountsId", "Payment-only user opens unified requests");
Check(!new CartableAccessState().RequestAmount, "No request workflow capability means no request queue");
Check(new CartableAccessState().PreferredTab == null, "No work queue has no preferred tab");
Check(new CartableAccessState { PreFactor = true, CanApprovePreFactorSales = true, CanApproveTransfer = true }.PreferredTab == "TPrefactorFactorId", "Pre-factor approvals prefer the combined workspace");
Check(new CartableAccessState { Factor = true }.PreferredTab == "TPrefactorFactorId", "Factor-only users retain the combined workspace");
Check(new CartableAccessState { CanApprovePreFactorSales = true }.PreferredTab == null, "Pre-factor approval without View cannot open the combined workspace");
var me = Guid.NewGuid().ToString();
var selected = Guid.NewGuid().ToString();
var other = Guid.NewGuid().ToString();

foreach (var scope in new[] { AccessScopes.Own, AccessScopes.All, AccessScopes.SelectedUsers, AccessScopes.AllExceptSelectedUsers })
{
    Check(AccessScopes.IsOverrideGrant(scope), $"User override accepts {scope}");
    Check(AccessScopes.IsGrant(scope) == (scope is AccessScopes.Own or AccessScopes.All), $"Role grant restricts scope {scope}");
}
Check(!AccessScopes.IsGrant(AccessScopes.None) && !AccessScopes.IsOverrideGrant(AccessScopes.None), "Deny is not a grant");
Check(!AccessScopes.IsOverrideGrant(255), "Invalid scope denied");

var none = new DealOwnerAccess([], []);
var own = new DealOwnerAccess([me], []);
var all = new DealOwnerAccess(null, []);
var include = new DealOwnerAccess([me, selected], []);
var exclude = new DealOwnerAccess(null, [selected]);
var conflict = new DealOwnerAccess([me, selected], [selected]);

Check(!none.Allows(me), "No scope denies own");
Check(own.Allows(me) && !own.Allows(other), "Own isolates other records");
Check(all.Allows(me) && all.Allows(selected) && all.Allows(other), "All includes every owner");
Check(include.Allows(me) && include.Allows(selected) && !include.Allows(other), "Selected users includes only selected and self");
Check(exclude.Allows(me) && !exclude.Allows(selected) && exclude.Allows(other), "All except excludes selected user");
Check(conflict.Allows(me) && !conflict.Allows(selected), "Explicit exclusion wins");
Check(own.Allows(me.ToUpperInvariant()), "Identity matching is case insensitive");
Check(!own.Allows(null), "Own denies missing owner");

foreach (var entity in new[] { "PreFactor", "Factor", "OrderHead", "Supply", "SupplyFactor", "Accountancy",
    "RequestAmount", "Payment", "BankAccount", "Checkbook", "Check", "Transfer", "Cashier", "Cash", "BaseCash",
    "BaseCenterCash", "CashGroup", "Warehouse", "WarehouseProduct", "WarehouseTransaction", "WarehouseVoucher",
    "Contract", "Carizo", "Report", "CallRecording", "Contact", "Dashboard", "Agent", "Attachment" })
    Check(AccessScopes.SupportsDocumentOwners(entity) && AccessScopes.SupportsSelectedOwners(entity), entity + " owner resolver registered");
foreach (var entity in new[] { "Customer", "Deal" })
    Check(!AccessScopes.SupportsDocumentOwners(entity) && AccessScopes.SupportsSelectedOwners(entity), entity + " uses its dedicated owner resolver");
foreach (var entity in new[] { "QualityControl", "QualityControlQuestion", "Product", "ProductGroup", "ASetting", "Chat", "Email", "SentSms", "ReceivedSms", "ReleaseNote", "LogSystem", "SystemWarning", "Unknown" })
    Check(!AccessScopes.SupportsSelectedOwners(entity), entity + " cannot use arbitrary owner scopes");

var dashboardKeys = CRM.Core.Domain.AccessCatalog.Modules.Dashboard.ScopedKeys
    .Concat(CRM.Core.Domain.AccessCatalog.Modules.Dashboard.GlobalKeys).ToArray();
Check(dashboardKeys.Length == 13 && dashboardKeys.Distinct().Count() == 13, "Dashboard has 13 unique permission keys");
Check(CRM.Core.Domain.AccessCatalog.Modules.Dashboard.SupportsScope("ViewSales") &&
    !CRM.Core.Domain.AccessCatalog.Modules.Dashboard.SupportsScope("ViewBankBalance") &&
    !CRM.Core.Domain.AccessCatalog.Modules.Dashboard.SupportsScope("View"), "Dashboard scope rules distinguish aggregates and global gates");

var scopedPreFactor = new CRM.Core.Domain.PreFactors.Entities.PreFactor
{
    UserCreatorID = other,
    UserTaminId = Guid.Parse(me),
    Pftype = (int)CRM.Core.Domain.PreFactors.Enum.PreFactorEnum.در_انتظار_تایید_مسئول_تامین
};
foreach (var action in new[] { "RejectTamin", "EditSalesAmount" })
{
    var filter = CRM.Core.Domain.AccessCatalog.Policies.SalesDocumentAccessRules.PreFactor(own, action).Compile();
    Check(filter(scopedPreFactor), action + " retains assigned supply owner scope");
    Check(!CRM.Core.Domain.AccessCatalog.Policies.SalesDocumentAccessRules.PreFactor(none, action).Compile()(scopedPreFactor),
        action + " denies absent scope");
}
var workflowStages = new Dictionary<string, int>
{
    ["Complete"] = (int)CRM.Core.Domain.PreFactors.Enum.PreFactorEnum.در_انتظار_تولید,
    ["UndoComplete"] = (int)CRM.Core.Domain.PreFactors.Enum.PreFactorEnum.جنس_به_مشتری_تحویل_داده_شد,
    ["RestoreInvalid"] = (int)CRM.Core.Domain.PreFactors.Enum.PreFactorEnum.فاقد_اعتبار
};
foreach (var (action, stage) in workflowStages)
{
    var filter = CRM.Core.Domain.AccessCatalog.Policies.SalesDocumentAccessRules.PreFactor(all, action).Compile();
    foreach (var current in Enum.GetValues<CRM.Core.Domain.PreFactors.Enum.PreFactorEnum>())
    {
        scopedPreFactor.Pftype = (int)current;
        Check(filter(scopedPreFactor) == ((int)current == stage), action + " stage " + current);
    }
}

var contribution = CRM.Core.Domain.PreFactors.Rules.PreFactorPaymentRules.Contribution.Compile();
foreach (var (payType, settled, expected) in new[]
{
    (CRM.Core.Domain.Accountancies.Enum.PayTypeEnum.نقدی, false, 100m),
    (CRM.Core.Domain.Accountancies.Enum.PayTypeEnum.نقدی, true, 100m),
    (CRM.Core.Domain.Accountancies.Enum.PayTypeEnum.تهاتری, false, 100m),
    (CRM.Core.Domain.Accountancies.Enum.PayTypeEnum.تهاتری, true, 100m),
    (CRM.Core.Domain.Accountancies.Enum.PayTypeEnum.چکی, false, 0m),
    (CRM.Core.Domain.Accountancies.Enum.PayTypeEnum.چکی, true, 100m),
    (CRM.Core.Domain.Accountancies.Enum.PayTypeEnum.اعتباری, false, 100m),
    (CRM.Core.Domain.Accountancies.Enum.PayTypeEnum.اعتباری, true, 0m)
})
{
    foreach (var status in Enum.GetValues<CRM.Core.Domain.Accountancies.Enum.AccStatusEnum>())
    {
        var payment = new CRM.Core.Domain.Accountancies.Entities.Accountancy
        {
            PayType = payType, Vosoled = settled, credit = 100m, BackWard = 100m,
            AccType = CRM.Core.Domain.Accountancies.Enum.AcEnum.واریزی, Status = status
        };
        Check(contribution(payment).Amount == expected && !contribution(payment).IsReturn,
            $"PreFactor deposit {payType}/{settled}/{status}");
        payment.AccType = CRM.Core.Domain.Accountancies.Enum.AcEnum.برگشتی;
        Check(contribution(payment).Amount == expected && contribution(payment).IsReturn,
            $"PreFactor return {payType}/{settled}/{status}");
    }
}
var cardDetails = new CRM.Core.Domain.PreFactors.Repositories.PreFactorCardDetails(100m, 120m, 1,
    CRM.Core.Domain.PreFactors.Repositories.PreFactorStatementState.Approved, null, [], 0, 1, null, false);
Check(cardDetails.RemainingAmount == -20m, "PreFactor negative balance is preserved");
Check(cardDetails.HasInvoices && cardDetails.ErpInvoiceCount == 0, "External-only invoices enable the card without incrementing ERP count");
Check(new CRM.Core.Domain.PreFactors.Repositories.PreFactorSupplySummary(0, 3, 0, 0).State ==
    CRM.Core.Domain.PreFactors.Repositories.PreFactorSupplyState.Unregistered, "Missing supply state");
Check(new CRM.Core.Domain.PreFactors.Repositories.PreFactorSupplySummary(10, 3, 2, 4).State ==
    CRM.Core.Domain.PreFactors.Repositories.PreFactorSupplyState.Partial, "Partial supply state");
Check(new CRM.Core.Domain.PreFactors.Repositories.PreFactorSupplySummary(10, 3, 3, 4).State ==
    CRM.Core.Domain.PreFactors.Repositories.PreFactorSupplyState.Complete, "Complete supply state");


var wf = new CRM.Core.Domain.PreFactors.Entities.PreFactor();
var allowedStages = new Dictionary<string, int[]>
{
    ["AssignTamin"] = [0], ["ApproveTamin"] = [1], ["RejectTamin"] = [1,2,3], ["UndoTamin"] = [2,3],
    ["SendToCustomer"] = [2,3], ["ApproveCustomerManual"] = [3], ["ApproveSales"] = [4],
    ["RejectSales"] = [4], ["ApproveFinancial"] = [5], ["RejectFinancial"] = [5],
    ["Complete"] = [6], ["UndoComplete"] = [7], ["Close"] = [4,11], ["RestoreInvalid"] = [11],
    ["CreateOrder"] = [4,5,6], ["CreateFactor"] = [6,7], ["EditSalesAmount"] = [1,2,3,4,5,6,7]
};
foreach (var (operation, stages) in allowedStages)
    foreach (var stage in Enumerable.Range(0,12))
    {
        wf.Pftype = stage;
        Check(CRM.Core.Domain.PreFactors.Rules.PreFactorWorkflowRules.CanPerform(wf, operation) == stages.Contains(stage),
            $"PreFactor workflow {operation}/{stage}");
    }
wf.Pftype = 1; wf.UserTaminId = Guid.NewGuid();
Check(CRM.Core.Domain.PreFactors.Rules.PreFactorWorkflowRules.CanPerform(wf, "ResendTamin"), "Assigned supply expert can receive another notification");
wf.UserTaminId = null;
Check(!CRM.Core.Domain.PreFactors.Rules.PreFactorWorkflowRules.CanPerform(wf, "ResendTamin"), "No resend without assigned expert");
Check(CRM.Core.Domain.PreFactors.Rules.PreFactorWorkflowRules.SalesPaymentSatisfied(false, 0), "Optional sales payment does not block approval");
Check(!CRM.Core.Domain.PreFactors.Rules.PreFactorWorkflowRules.SalesPaymentSatisfied(true, 0), "Required deposit blocks sales approval");
Check(CRM.Core.Domain.PreFactors.Rules.PreFactorWorkflowRules.SalesPaymentSatisfied(true, 1), "Existing deposit satisfies sales approval requirement");
wf.Pftype = 6; wf.AcceptedFinancial = true;
Check(CRM.Core.Domain.PreFactors.Rules.PreFactorWorkflowRules.CanPerform(wf, "UndoFinancial"), "Undo financial only after approval");
wf.IsDeleted = true;
Check(!CRM.Core.Domain.PreFactors.Rules.PreFactorWorkflowRules.CanPerform(wf, "CreateFactor"), "Deleted parent cannot issue");
Check(!CRM.Core.Domain.PreFactors.Rules.PreFactorWorkflowRules.AllStatementsApproved(0,0), "No statements cannot approve");
Check(!CRM.Core.Domain.PreFactors.Rules.PreFactorWorkflowRules.AllStatementsApproved(3,2), "Pending statement prevents approval");
Check(CRM.Core.Domain.PreFactors.Rules.PreFactorWorkflowRules.AllStatementsApproved(3,3), "All statements approved");

var pricing = new CRM.Core.Domain.PreFactors.Entities.PreFactor
{
    OfficialType = 1,
    PreFactorItems =
    [
        new() { WeightCount = "2", UnitAmount = 100m, Discount = 20m },
        new() { WeightCount = "1", UnitAmount = 999m, IsDeleted = true }
    ]
};
CRM.Core.Domain.PreFactors.Rules.PreFactorAmounts.Recalculate(pricing, 12, true);
Check(pricing.SumTotalAmount == 200m && pricing.Discount == 20m && pricing.TotalTax == 21m &&
    pricing.PaymentAmount == 201m && pricing.SumTotalAmountTax == 201m && pricing.PercentTax == 12,
    "PreFactor tax after discount uses configured rate, ignores deleted items");
CRM.Core.Domain.PreFactors.Rules.PreFactorAmounts.Recalculate(pricing, 12, false);
Check(pricing.TotalTax == 24m && pricing.PaymentAmount == 204m, "PreFactor tax before discount");
pricing.OfficialType = 0;
CRM.Core.Domain.PreFactors.Rules.PreFactorAmounts.Recalculate(pricing, 12, true);
Check(pricing.TotalTax == 0 && pricing.PaymentAmount == 180m && pricing.PercentTax == 0, "Unofficial pre-factor has no tax");


Check(typeof(CRM.Core.Domain.PreFactors.Entities.PreFactor).GetProperty("TaminStep") == null &&
    typeof(CRM.Core.Domain.PreFactors.Entities.PreFactor).GetProperty("TaminStepTxt") == null,
    "Retired supply sub-stage is absent from the domain model");
var supplyStage = new CRM.Core.Domain.PreFactors.Entities.PreFactor { Pftype = 1 };
Check(CRM.Core.Domain.PreFactors.Rules.PreFactorWorkflowRules.CanPerform(supplyStage, "ApproveTamin"),
    "Supply approval depends on the primary workflow stage");
supplyStage.Pftype = 2;
Check(!CRM.Core.Domain.PreFactors.Rules.PreFactorWorkflowRules.CanPerform(supplyStage, "ApproveTamin") &&
    CRM.Core.Domain.PreFactors.Rules.PreFactorWorkflowRules.CanPerform(supplyStage, "UndoTamin"),
    "Supply approval and undo remain distinct after sub-stage removal");

Console.WriteLine($"{checks} access catalog domain checks passed. Database, endpoints and live revocation require integration tests.");
