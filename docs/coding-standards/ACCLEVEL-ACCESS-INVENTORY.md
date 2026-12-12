# AccLevel access catalog coverage inventory

Source: the consolidated registration script, supplementary registration and split scripts, and application source on AccLevel. The declared list combines prerequisites and active registration and split entries.
A source reference is a navigation aid. A missing literal can be handled through a shared or dynamic call and requires manual tracing.
No entity is marked fully accepted from this scan. Source references do not establish authorization, runtime behavior, active grants, or rollout status.

Baseline: 48 entities and 285 permission keys. The baseline has 235 literal reference candidates and 50 keys requiring a dynamic trace. `ReleaseNote.ReadPublished` adds one key, for 286 total. Full operational acceptance has been recorded for 0/48 entities and 0/285 baseline permission keys. The focused evidence below covers individual paths.

| Entity | Permission keys with a literal reference candidate | Permission keys requiring a dynamic/manual trace |
|---|---|---|
| ASetting | ChangeUserStatus, CreateUser, DeleteUser, Edit, EditUser, ManageAccess, ManageRoles, ManageTaxation, ResetUserPassword, RestoreAccessHistory, RestoreRecycleBin, View, ViewAccess, ViewRecycleBin, ViewUsers |  |
| Accountancy | SendToFinancial, Create, Delete, Edit, ExportExternal, Settle, Transfer, View | ApproveDepositBarter, ApproveDepositCash, ApproveDepositCheque, ApproveDepositCredit, ApproveReturnBarter, ApproveReturnCash, ApproveReturnCheque, ApproveReturnCredit, DeleteExternal, EditExternal, SynchronizeExternal, UseWallet |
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
| ReleaseNote | Archive, Create, Delete, Edit, Publish, View, ReadPublished (follow-up) |  |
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

## Pending catalog additions

The inventory tracks 49 entities in total: the 48 historical baseline entities above and one pending addition below. The consolidated script now declares Attachment with three keys (289 total including ReleaseNote.ReadPublished). Pending keys are excluded from deployed registration and acceptance counts until applied and verified.

| Entity | Domain model | Status | Permission design |
|---|---|---|---|
| Attachment | `CRM.Core.Domain.Attachments.Entities.Attachment` | Central policy, owner Scope, shared reads and principal write paths implemented; registration script prepared, UI audit and runtime acceptance pending (entity 49) | Independent View, Create and Delete permissions, with exact parent-record authorization and parent entity/type conditions through the shared rule infrastructure. No implicit grant from parent Edit. Receipt movement requires source Delete and destination Create. |

- Inventory every attachment type, parent relationship, shared upload/read/delete route, embedded attachment editor and private file delivery path. Preserve existing record Scope, explicit denials, and business constraints. Do not equate the ability to manage attachments with the ability to edit the parent document.
- Follow `crm-access-control` and the mandatory entity acceptance workflow in `AGENTS.md`. Keep the registered baseline counts unchanged until registration is complete; update the inventory and checkpoint with verified results.

## Focused review in this increment

- Deal: overdue list, counters, detail and follow-up use the shared record policy. The creator filter is shown only when SQL finds an authorized overdue deal created by another user. Status change retains the normal Deal.View prerequisite. Deal board, financial approval controls and suspended assignment use batched record capabilities.
- QualityControl: the factor query intersects the registered Factor, Deal and Customer record policies before projections. Its existing QC reader restriction still applies.
- Customer: list, search, phonebook, options, related records and counts use the registered record policy. The directory uses batched action checks. Record-level deletion is checked together with the affected pre-factors and invoices in the command transaction.
- Carizo: action capabilities and participant lists use the registered record policy. Shared status changes require authorization for every affected task. Updating a participant's own progress in a separately assigned task continues to require the exact task grant and verified membership of the parent task.
- ReleaseNote: `ReadPublished` is required for public history, unseen releases and acknowledgement. The authenticated baseline grant preserves existing audiences. `SelectedRoles` is a publication filter and explicit denial wins. Administration keeps its independent permissions.
- ASetting: the permission inspector manages saved defaults and dependencies under ManageAccess. The writer validates the graph and current authority within the history transaction and publishes refreshes after commit.
- Warehouse, WarehouseProduct, WarehouseVoucher and WarehouseTransaction: destination checks use exact warehouse visibility and evaluate eligible owner/scope branches. SQL for persisted products, transactions and vouchers uses the central policy for related records. Proposed child fields and the full stock workflow require separate acceptance.
- Dashboard: owner-filtered widgets evaluate compatible configured branches and general dependencies. The authenticated MVC dashboard report endpoint used 11 SELECTs across 25, 150 and 500 rows, including Razor rendering. Target-environment timings remain unverified.
- PreFactor: the shared card and its operation partials batch record authorization for already loaded records. Cartable, Deal and Customer callers share this result. The complete authenticated Cartable pre-factor endpoint used 28 SELECTs for both 50 and 600 record-conditioned cards, down from 667 and 7,817 respectively. The test suite compares materialized batches with the SQL batch and verifies external customer linkage.
- ExternalMapping and ExternalSoftware: the mapping workspace checks the central full View of every existing source. Sepidar endpoint and data acceptance remains open.
- Chat, Email and Customer notifications: generic Chat recipients use the central View prerequisites in HTTP, push and SMS scheduling. Unread Email counts check the authenticated owner and all known record sources. Customer approval push delivery checks the exact Customer source before sending. The isolated notification fixture passed both eligible and denied-recipient scenarios.

## Role audit disposition

The current role audit returned 49 candidate lines after removing seven role-addressed refresh sites and two role-claim reads in the Hub. Some lines match more than one category. The static passes found no `IsInRole`, `Authorize` with `Roles`, or `RequireRole` checks in the application and controllers. Review indirect calls and runtime grants independently.

| Location | Role use |
| --- | --- |
| Access catalog administration, grant repository, account and admin repositories, admin role modal and `accessCatalog.js` | Resolve grant membership, select the assignment target, or manage and display Identity roles. |
| Current actor and account queries, `Layout.js` | Carry user membership data. The resolved legacy layout role list has no matching consumer in the inspected frontend sources. |
| Customer expert selection, related pre-factor query and Chat expert picker | Business candidate and destination selection for independently authorized actions. |
| Factor notifications, push background service and Carizo automated tasks | Role-based audience or assignee nomination. Factor notifications and role-targeted push delivery apply recipient source permissions. Additional background paths still require acceptance. |
| Release Note administration and publication repository | Manage audience metadata and filter notes among readers with effective published-read permission. |
| `AccessLiveController` | Synchronizes role claims with stored roles after an authorization update. The catalog evaluates grants on the server. |
| `countOfPendingCartable` and `TaskChanged` | Payload-free invalidation; the receiving browser requests counts or records through authorized endpoints. These no longer use role groups. |

## Disposition of the 50 trace candidates

The keys in this section are the original manual-trace column. Twenty-five reach implemented operations. The other twenty-five have no matching product operation in the traced entry points, commands, repositories, and UI. Existing grants and catalog entries are preserved.

| Entity | Keys | Operation or supporting evidence |
|---|---|---|
| Accountancy | ApproveDepositBarter, ApproveDepositCash, ApproveDepositCheque, ApproveDepositCredit, ApproveReturnBarter, ApproveReturnCash, ApproveReturnCheque, ApproveReturnCredit | `AcceptAccountancy` resolves the exact kind and payment method. The shared approval filter now evaluates each exact permission branch with configured conditions and dependencies, including in the batch used by Razor. |
| Accountancy | DeleteExternal, EditExternal, SynchronizeExternal, UseWallet | `DepositFinancialController` applies the exact maintenance or synchronization action. Wallet Razor batches UseWallet decisions and checks the destination before exposing the action. The antiforgery-protected POST and its command check the source permission and destination access. |
| Customer | AssignSelf, Create, Delete | Create checks the proposed customer. AssignSelf preserves the full-View prerequisite and checks the exact customer. Delete checks the target and affected documents. |
| Dashboard | ViewBankBalance, ViewLogDetails, ViewLogs, ViewOrders, ViewPayables, ViewReceivables, ViewReportCount, ViewSalesDetails | The controller's widget dispatcher checks each dynamic key. Data reads apply the relevant source policies. |
| Deal | Create | `AddDeal` authorizes the server-stamped deal and its linked customer before persistence. |
| RequestAmount | ChangeDocType | The command applies the exact record policy before changing the document type. |
| Agent, Contact | Create, Delete, Edit, View (each) | The registered policies describe relationships. Agent View is a dependency of Contact policy, but no standalone screens or endpoints use these records. Customer name and contact fields belong to the separate Customer operation. |
| BaseCenterCash | Create, Delete, Edit | Cash workflows select existing centers and write the center reference on Cash. |
| BaseItem | Delete, Edit | The item action creates a new row and generates its ID. Lookup endpoints read existing rows. |
| CashGroup | Edit | The group workflow creates, approves, rejects, or exports. Approval and rejection have separate keys and do not implement general editing. |
| Checkbook | Edit | The create route rejects an existing ID. Deletion and check-level editing have their own permissions. |
| Company | Create, Delete | The misleadingly named `addCompany` edits the existing company and rejects a mismatched ID. |
| Product | Delete, Edit | Product creation is distinct from editing or deleting a WarehouseProduct. No matching catalog-product mutation was found. |
| ProductGroup, QualityControlQuestion | Create, Delete, Edit (each) | Application callers read group and question definitions. No matching management mutations were found. |

## Follow-up verification

| Entity and keys | Evidence | Still open |
|---|---|---|
| Carizo.View | LocalDB and a real MVC/SignalR loopback fixture verify that a denied shared ID cannot be used to resolve a sibling. The payload-free event leads to an authorized list with the revoked task removed. Reminder and assignment delivery use the exact task grant. | Two-client acceptance in the complete browser workspace and post-commit push transport. |
| CallRecording.View | Incoming-call authorization uses the registered Scope and rule bindings for the proposed record. | Live Asterisk delivery and recording playback under grant and revocation. |
| WarehouseVoucher.Create, Approve, Deliver | LocalDB and real MVC verify custom status, linked warehouse, mixed-warehouse product denial, a forged warehouse, same-cookie revocation, and one stock movement from concurrent delivery. The persisted check uses the same assignment and conditions. | Browser controls and production-equivalent warehouse rules on the restored target dataset. Other Warehouse pre-insert operations remain open. |
| ReleaseNote.ReadPublished | LocalDB seed/replay and explicit denial, eight authenticated MVC checks, Chrome coverage of public and admin controls. | Restored target tenant grants and production-equivalent authentication lifecycle. |
| Factor.ViewExternal, Factor.View, PreFactor.View, Customer.View | The real Cartable repository and a synthetic local invoice view verified the authorized CRM parent, independent external search with the denied parent omitted, and denial of both CRM filters. | Sepidar sandbox integration, tenant-specific mappings and partial-failure recovery. |

## Outstanding acceptance

- Match declared permissions to each real handler and indirect read path, test direct requests and verify absence of denied HTML.
- The Cartable external invoice path applies exact Factor View to local mappings and exact Customer/PreFactor View to CRM-derived filters. Verify direct external queries, local-link omission and both authorized Sepidar contexts on integration data.
- Verify deployed Identity registrations, current effective customer grants, authenticated browser flows, large-list SQL performance and Sepidar behavior in authorized environments.
- Voucher creation, manual stock receipts, stock movements from delivery, new warehouse products, and the identified Carizo, Customer and Deal creation paths now use proposed-record authorization. Broader workspace and background behavior remains part of simulation. No catalog-wide acceptance has been recorded.
