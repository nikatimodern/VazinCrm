# PreFactor card consolidation — phase 1 inventory

Baseline AccLevel: ee82b261261662cea0a41a41bb92582c51a6dfd6. This is a static inventory, not a change to authorization or workflow. The legacy sales expert workspace is disabled in Cartable/Index; its behaviors are recorded for migration, not re-enabled.

## Sources
- Views/PreFactor/_PreFactorCards.cshtml, _PreFactorActions.cshtml, _PreFactorProgressTracker.cshtml, _PreFactorFactorsCountPartial.cshtml, _PreFactorSideLabels.cshtml, _PreFactorDescription.cshtml
- Views/Cartable/GetPreFactorFinancialExpert.cshtml, GetPreFactorSalesAdmin.cshtml, GetPreFactorTaminExpert.cshtml, GetSelesExpertPartial.cshtml, PreFactorAcceptedPartial.cshtml
- Views/Customer/GetAllPreFactorPartial.cshtml; Services/Cartables/CartableAdapters.cs; Controllers/CartableController.cs
- wwwroot/js/preFactor.js, cartable/cartable.js, cartable/cartable-supply.js; CartableRepository.cs; SalesDocumentAccessRules.cs; DocumentAccessService.Workspaces.cs

## Data and rendering inventory
| Area | General | Financial | Sales approval | Supply |
|---|---|---|---|---|
| Facts | SerialNumber, DealSerialNumber (nullable), Date, ValidityDade | SerialNumber, DealSerialNumber, Date, AcceptedDateTxt | same financial | same financial |
| Customer | CustomerEntity.CustomerCode, Customer, AgentName, UserCreator; UserTamin in tracker | CustomerCode fallback, UserTaminTxt | same financial | same financial |
| Amounts | SumTotalAmountTax for customer/deal; otherwise SumTotalAmount + TotalTax; ReciveAmount and PaymentAmount only when totals allowed | PaymentAmount, ReceiveAmount when CanShowAccountancyTotals | SumTotalAmountTax, ReceiveAmount and approximate PaymentAmount when CanShowAccountancyTotals | PaymentAmount; TotalSupplyAmount when CanShowSupplyTotals, Supply.View and pricing setting != Sales |
| Status | PftypeTxt, progress 0–7, financial rejection indicator, closed reason, deleted overlay in deal/customer | PftypeTxt | AcceptedFinancial == false overrides status | PftypeTxt; SupplyMismatch warning when CanShowSupplyTotals, NoSupply and SupplyMismatch button styling; TaminStep tracker when pricing setting != Sales |
| Related documents | statements count; ERP/external invoice buttons based on permissions/settings; counts and disabled zero | visible statement count, pending finance/MD counts | none | scoped order numbers |
| Other | OfficialType == 1, Export == true, CommentText and financially approved deal notice (internal only) | shared labels, CommentText | shared labels, CommentText | shared labels, CommentText |

Do not silently treat PaymentAmount as the same amount in every query; verify projection semantics. Preserve separate visibility rules for totals and underlying linked records.

## Action matrix (current Razor conditions, not complete server authorization)
| Source | Action / JS | Existing gates |
|---|---|---|
| General | assign / regUtamin | deal/customer context, PfType 0, AssignTamin, deal not financially approved; UserTamin options |
| General | resendRegUtamin | deal/customer, stage 1, AssignTamin, open deal |
| General | showMobileModal | deal/customer, stage 2 or 3, SendToCustomer, open deal |
| General | HandAccepting | deal/customer, stage 3, ApproveCustomerManual, open deal |
| General | showModalCreateOrder | deal/customer, stages 4/5/6, OrderHead.Create (HasAny), open deal, pricing settings, customer/deal arguments |
| General | showModalDeliver | deal/customer, stage 6; no explicit permission gate in this Razor branch (verify endpoint) |
| General | delivered | deal/customer, stage 6, ChangeStatus, open deal |
| General | backDelivered | deal/customer, stage 7, ChangeStatus, open deal |
| General | ShowModalListInvoice | Accountancy.View; disabled without customer; creation suppressed when invalid (8/9/10/11), closed deal or no Accountancy.Create |
| General | showPreFactorInvoices | Factor.View or external invoice view, not customer profile; disabled zero ERP count; selected label outside deal |
| Factors count | GetFactorPartial / showSepidarFactors | respective visibility plus CrmFactors/Sepidar setting, external count non-null, disabled zero |
| Actions | deletePreFactor / upPfactor | Edit/Delete scoped, open deal, policy stage 0/1, additional Razor exclusion stage 7 |
| Actions | ShowPreviewPfactor | PfType > 1 |
| Actions | openCustomerProfile | Customer.View scoped ID, passType != 1 |
| Actions | showPreFactorExternalSotwaresModal | accepted card + any ExportExternal/EditExternal/SynchronizeExternal/DeleteExternal |
| Actions | AttachDoc | internal user and Attachment.View |
| Actions | order dropdown | internal user, OrderHead.View and PfType >= 4 |
| Actions | AddFactor | internal user, Factor.Create, open deal, stage 6/7 |
| Actions | Backward | internal user, ChangeStatus and stage 11 |
| Actions | showModalChangeUsersPf | internal user, ChangeSalesExpert or ChangeSupplyExpert, open deal |
| Actions | showLogEntity | internal user and LogSystem.View |
| Financial | ShowModalListInvoice | TotalAccCount > 0, passType 5, hideAddInvoiceBtns false; review permission gating upstream |
| Financial | acceptFinancial | ApproveFinancial, stage 5, AllStatementsApproved, AcceptedFinancial != true |
| Financial | showModalNotAccept(id,12) | ApproveFinancial, stage 5, AcceptedFinancial == null |
| Financial | rejectPreFactor(id,12) / showModalNotAccept(id,12) | ApproveFinancial, AcceptedFinancial == true, stage != 7 |
| Financial | preview / customer / attachment | preview unconditional here; scoped Customer.View; internal and Attachment.View |
| Sales approval | acceptSalesAdmin / showModalNotAccept(id,14) | ApproveSales and stage 4 |
| Sales approval | ShowModalExpireDescription | ChangeStatus (no additional stage gate in this view) |
| Sales approval | preview / customer / attachment | stage > 1; scoped Customer.View; internal and Attachment.View |
| Supply | showSetSupplyModal | EditSupply, PfType > 1, Supply.View, SetAmountByRoleType != Sales; pass SetSupplyAmountByTamin and SetSupplyByTamin |
| Supply | showModalSetAmount(id,false) | EditSupply, PfType > 1, pricing setting != Sales |
| Supply | showModalSetAmount(id) / showModalNotAccept(id,13) | ApproveTamin, stage 1 |
| Supply | rejectPreFactor(id,13) / showModalNotAccept(id,13) | ApproveTamin, stage 2 or 3 |
| Supply | showModalCreateOrder | OrderHead.Create HasAny, stage 4/5/6/7; pricing setting |
| Supply | preview / customer / attachment | preview unconditional here; scoped Customer.View; internal and Attachment.View |
| Disabled legacy sales | ShowModalListInvoice | rejected financial list (AcceptedFinancial == false), passType 3 |
| Disabled legacy sales | showMobileModal / HandAccepting | stage 3 list, passType 3, no explicit per-action permission in view |
| Disabled legacy sales | ShowModalExpireDescription | stage 11 list, passType 4, no explicit per-action permission in view |
| Disabled legacy sales | preview / customer / attachment | preview all groups, customer if CustomerId != null, attachments in rejected list; no explicit per-action permission in view |

Legacy groups: financial rejected, stage 3, stage 4, stage 11. Never copy legacy permissive Razor checks into the shared card. Re-evaluate conditions and enforce at server endpoints. The table records current markup; it is not an authorization specification.

## Consolidation dependencies and risks
- General card consumes PrefactorViewModel (data/UserTamin/_Setting); finance consumes PreFactorFinancialExpertVModel (pending counters, AllStatementsApproved, totals); sales uses PreFactorSalesAdminViewModel; supply uses TaminViewModel (settings, order numbers).
- CartableAdapters renders separate views; CartableRepository supplies different projections and filters. Keep authorization, scoped totals, counts and stage filters when building one card model. AllStatementsApproved must not be inferred from just visible statements.
- Cartable/Index and _CartableTaminExpert provide page-specific modals and scripts. Move or register shared modal hosts once per page in a later phase.
- preFactor.js and cartable-supply.js call GetPreFactorFinancialExpert/GetPreFactorSalesAdmin/GetPreFactorTaminExpert after mutations; passType also controls refresh. Replace with shared event/refresh later.
- Current UI has inconsistent preview, close, production and workflow conditions across sources. Audit backend policies before harmonizing; do not broaden access merely by merging Razor.
- Current operation bar change is layout only for the four modern card views. Existing disabled legacy markup, rules, handlers, tabs, models and endpoint contracts are unchanged.
- Verify Razor build, responsive layout, green/purple themes, no-actions cards, counters and existing workflows in a real environment before release.
