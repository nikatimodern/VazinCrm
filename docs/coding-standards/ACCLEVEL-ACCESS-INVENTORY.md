# AccLevel access catalog coverage inventory

Source: the consolidated registration script, supplementary registration and split scripts, and application source on AccLevel. The declared list combines prerequisites and active registration and split entries.
A source reference is a navigation aid. A missing literal can be handled through a shared or dynamic call and requires manual tracing.
No entity is marked fully accepted from this scan. Source references do not establish authorization, runtime behavior, active grants, or rollout status.

Entities: 48. Distinct permission keys: 285. Literal reference candidates: 235.

| Entity | Permission keys with a literal reference candidate | Permission keys requiring a dynamic/manual trace |
|---|---|---|
| ASetting | ChangeUserStatus, CreateUser, DeleteUser, Edit, EditUser, ManageAccess, ManageRoles, ManageTaxation, ResetUserPassword, RestoreAccessHistory, RestoreRecycleBin, View, ViewAccess, ViewRecycleBin, ViewUsers |  |
| Accountancy | ChangeStatus, Create, Delete, Edit, ExportExternal, Settle, Transfer, View | ApproveDepositBarter, ApproveDepositCash, ApproveDepositCheque, ApproveDepositCredit, ApproveReturnBarter, ApproveReturnCash, ApproveReturnCheque, ApproveReturnCredit, DeleteExternal, EditExternal, SynchronizeExternal, UseWallet |
| Agent |  | Create, Delete, Edit, View |
| BankAccount | ChangeActive, Create, Delete, Edit, View |  |
| BaseCash | Create, Delete, Edit, View |  |
| BaseCenterCash | View | Create, Delete, Edit |
| BaseDescription | Create, Delete, Edit, View |  |
| BaseItem | Create, View | Delete, Edit |
| CallRecording | Listen, View |  |
| Carizo | Assign, ChangeStatus, Create, Delete, Edit, View |  |
| Cash | Approve, ChangeStatus, Create, Delete, Edit, ExportExternal, View |  |
| CashGroup | Approve, Create, Delete, Export, View | Edit |
| Cashier | Create, Delete, Edit, View |  |
| Chat | Create, Delete, Edit, View |  |
| Check | ChangeStatus, Create, Delete, Edit, View |  |
| Checkbook | Create, Delete, View | Edit |
| Company | Edit, View | Create, Delete |
| Contact |  | Create, Delete, Edit, View |
| Contract | Create, Delete, Edit, View |  |
| Customer | Approve, Edit, ManageExperts, View | AssignSelf, Create, Delete |
| Dashboard | View, ViewCustomers, ViewReports, ViewSales, ViewTasks | ViewBankBalance, ViewLogDetails, ViewLogs, ViewOrders, ViewPayables, ViewReceivables, ViewReportCount, ViewSalesDetails |
| Deal | ApproveFinancial, Assign, ChangeStatus, Delete, Edit, ManageFollowUp, View, ViewOverdue | Create |
| Email | MarkRead, View |  |
| ExternalMapping | Create, Delete, Edit, View |  |
| ExternalSoftware | Create, Delete, Edit, ManageSettings, View |  |
| Factor | Approve, Cancel, Create, Delete, DeleteExternal, Edit, EditExternal, EditFinancial, ExportExcel, ExportExternal, SynchronizeExternal, View, ViewExternal |  |
| LogSystem | View, ViewDetails, ViewUserEvents |  |
| OrderHead | ChangeStatus, Create, Delete, Edit, View |  |
| Payment | Create, Delete, Edit, View |  |
| PreFactor | ApproveCustomerManual, ApproveFinancial, ApproveSales, ApproveTamin, AssignTamin, ChangeSalesExpert, ChangeStatus, ChangeSupplyExpert, Create, Delete, DeleteExternal, Edit, EditExternal, EditSupply, ExportExcel, ExportExternal, SendToCustomer, SynchronizeExternal, View |  |
| Product | Create, ExportExternal, View | Delete, Edit |
| ProductAmount | Create, Delete, Edit, View |  |
| ProductGroup | View | Create, Delete, Edit |
| QualityControl | Create, Delete, Edit, ManageContactHistory, SetContactStatus, View |  |
| QualityControlQuestion | View | Create, Delete, Edit |
| ReceivedSms | Sync, View |  |
| ReleaseNote | Archive, Create, Delete, Edit, Publish, View |  |
| Report | Create, Delete, Edit, Export, View |  |
| RequestAmount | Approve, ChangeStatus, Create, Delete, Edit, Pay, View | ChangeDocType |
| SentSms | Sync, View |  |
| Supply | Create, Delete, Edit, View, ViewDemand, ViewProfit |  |
| SupplyFactor | Create, Delete, DeleteExternal, Edit, EditExternal, ExportExternal, ManageAllocations, SynchronizeExternal, View |  |
| SystemWarning | Delete, Refresh, View, ViewQualityControl |  |
| Transfer | Approve, ChangeStatus, Create, Delete, Edit, View |  |
| Warehouse | Create, Delete, Edit, ManageSystem, ManageUsers, View |  |
| WarehouseProduct | Create, Delete, Edit, View |  |
| WarehouseTransaction | Create, Delete, Edit, View |  |
| WarehouseVoucher | Approve, Create, Delete, Deliver, Edit, View |  |

## Focused review in this increment

- Deal: overdue list, counters, detail and follow-up use the shared record policy. The creator filter is shown only when SQL finds an authorized overdue deal created by another user. Status change retains the normal Deal.View prerequisite. Deal board, financial approval controls and suspended assignment use batched record capabilities.
- QualityControl: the factor query intersects the registered Factor, Deal and Customer record policies before projections. Its existing QC reader restriction still applies.
- Customer: list, search, phonebook, options, related records and counts use the registered record policy. The directory uses batched action checks. Record-level deletion is checked together with the affected pre-factors and invoices in the command transaction.
- Carizo: action capabilities and participant lists use the registered record policy. Shared status changes require authorization for every affected task. Updating a participant's own progress in a separately assigned task continues to require the exact task grant and verified membership of the parent task.
- ReleaseNote: publication audience filtering really controls which readers see a note, including SelectedRoles. Administrative permissions go through the catalog and read-only users do not receive the draft editor. Keep the approved publication contract until a distinct published-read grant and provisioning for existing/future users are agreed.
- ASetting: the permission inspector manages saved defaults and dependencies under ManageAccess. The writer validates the graph and current authority within the history transaction and publishes refreshes after commit.
- Warehouse, WarehouseProduct, WarehouseVoucher and WarehouseTransaction: destination checks use exact warehouse visibility and evaluate eligible owner/scope branches. SQL for persisted products, transactions and vouchers uses the central policy for related records. Proposed child fields and the full stock workflow require separate acceptance.
- Dashboard: owner-filtered widgets evaluate compatible configured branches and general dependencies. The authenticated MVC dashboard report endpoint used 11 SELECTs across 25, 150 and 500 rows, including Razor rendering. Target-environment timings remain unverified.
- PreFactor: the shared card and its operation partials batch record authorization for already loaded records. Cartable, Deal and Customer callers share this result. The complete authenticated Cartable pre-factor endpoint used 28 SELECTs for both 50 and 600 record-conditioned cards, down from 667 and 7,817 respectively. The test suite compares materialized batches with the SQL batch and verifies external customer linkage.
- ExternalMapping and ExternalSoftware: the mapping workspace checks the central full View of every existing source. Sepidar endpoint and data acceptance remains open.
- Chat, Email and Customer notifications: generic Chat recipients use the central View prerequisites in HTTP, push and SMS scheduling. Unread Email counts check the authenticated owner and all known record sources. Customer approval push delivery checks the exact Customer source before sending. The isolated notification fixture passed both eligible and denied-recipient scenarios.

## Role audit disposition

The broadened role audit returned 58 candidate lines, covering the original 48 plus three role-claim reads and seven SignalR audience sites. Some lines match more than one category. The static passes found no `IsInRole`, `Authorize` with `Roles`, or `RequireRole` checks in the application and controllers. Review indirect calls and runtime grants independently.

| Location | Role use |
| --- | --- |
| Access catalog administration, grant repository, account and admin repositories, admin role modal and `accessCatalog.js` | Resolve grant membership, select the assignment target, or manage and display Identity roles. |
| Current actor and account queries, `Layout.js` | Carry user membership data. The resolved legacy layout role list has no matching consumer in the inspected frontend sources. |
| Customer expert selection, related pre-factor query and Chat expert picker | Business candidate and destination selection for independently authorized actions. |
| Factor notifications, push background service and Carizo automated tasks | Role-based audience or assignee nomination. Factor notifications and role-targeted push delivery apply recipient source permissions. Additional background paths still require acceptance. |
| Release Note administration and publication repository | Manage audience metadata and restrict published-note visibility by the saved audience. SelectedRoles is an active publication restriction pending the separately agreed transition. |
| TaskHub role groups and `countOfPendingCartable` callers | Broadcast refresh signals without counts or record data. The count request has its own central authorization. Retained existing notification audience behavior. |

## Traced dynamic permission families

- Accountancy: the eight deposit/return approval variants resolve through `AccountancyApprovalAccessRules` and `AccountancyEntityPolicy`. `UseWallet` uses `AccountancyController.CanAcc`. This trace does not validate all financial transitions or Sepidar operations.
- Dashboard: all eight previously unmatched widget keys are used through `DashboardController.Can`, `DashboardEntityPolicy` and the Dashboard key list. Widget data has a separate source policy. Full endpoint and Razor verification remains open.
- Customer.AssignSelf and RequestAmount.ChangeDocType have application handlers and exact mutation checks. Customer.Create/Delete and Deal.Create use controller helpers with fixed catalog entity keys. BaseDescription.Edit/Delete use the controller's full catalog attributes. Record-level and presentation acceptance is still required for these individual actions.
- Agent and Contact have registered record policies, including Customer parent enforcement. Independent CRUD entry points were not confirmed. Company Create/Delete and unused-looking management actions on lookup entities still need disposition through the actual management workflows and tenant grant inventory.

## Outstanding acceptance

- Match declared permissions to each real handler and indirect read path, test direct requests and verify absence of denied HTML.
- Trace the local CRM identifiers used to build `CartableRepository.GetExternalInvoiceGroupsAsync` filters and `ParentIds` under the standalone Factor.ViewExternal contract. Verify exact local-record decisions for related links without changing the existing standalone Sepidar read entitlement.
- Verify deployed Identity registrations, current effective customer grants, authenticated browser flows, large-list SQL performance and Sepidar behavior in authorized environments.
- Resolve the remaining owner-only consumers before treating all record rules as end-to-end enforced. Trace remaining `WarehouseController` pre-insert decisions, background readers and related workspaces. Pre-insert conditions on child fields require a proposed-record contract when there is no persisted record to evaluate. No catalog-wide merge acceptance has been recorded.
