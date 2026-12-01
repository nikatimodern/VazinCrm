# Access state and rendering contract

## Current implementation (2026-12-01)

- `IAccessScopeService.GetSnapshotAsync` loads active permissions, role grants, individual overrides, owner selections and account flags once per user per request. The snapshot is immutable and request-scoped; there is no cross-request authorization cache. Existing role-union, explicit override/deny, selected-owner and exclusion semantics remain authoritative.
- `AccessClientState` derives presentation capabilities from that snapshot. Dashboard source dependencies reuse `DashboardAccess`; cartable availability reuses the central cartable policy. The client never receives owner lists or evaluates scope membership.
- The ERP, chat and customer layouts include `_AccessBootstrap`. Initial access state travels with the HTML response as safely serialized JSON. SPA page responses include their own snapshot. There is no initial `/AccessLive/State` request.
- Every data query and mutation must still enforce authorization on the server. Client capabilities are display metadata and cannot authorize a request.

## JSON responses

For client-rendered records, permissions are computed on the server and included as `capabilities` on each row. Legacy row fields stay at their existing paths. This contract is used by bank-account, check, cash/cashier/base-cash, transfer, deal, warehouse-product/transaction and request-payment responses changed in this refactor.

```json
{
  "data": [{ "id": "...", "capabilities": { "canEdit": true, "canDelete": false } }]
}
```

Page-level capabilities may sit next to `data`. Razor-rendered cards use server booleans and omit unauthorized controls; they do not need an additional browser permission request. Carizo card rights are calculated without additional SQL on already-visible rows, using `CarizoAccessRules` shared with SQL authorization. The list query still enforces View and linked-document visibility. Incremental multi-card updates reuse the same capability map. Warehouse transaction rights use two scoped page-wide ID queries instead of per-row queries.

## Live changes and editors

- Access changes target affected user connections. Role/catalog recipients are captured before deletion or mutation. Account-type edits also target users who selected that account as a scope owner.
- `/AccessLive/Sync` reloads the request snapshot, refreshes Identity role claims only if changed, and returns presentation state. Roles are not an authorization fallback.
- Per-entity revisions include effective grants, scopes, selected owners and account flags. Unchanged effective revisions do not refresh the page. A changed unrelated entity can invalidate its component cache without refreshing the current page.
- Page roots declare `data-access-entities` and optionally `data-access-primary`. A page with no unsaved input reloads only when its dependencies change. Revoking its primary View redirects to the dashboard.
- The coordinator tracks forms, standalone controls and contenteditable input. `data-access-editor` declares a shared editor boundary, such as a multi-step wizard. On a relevant change, unsaved values remain visible while mutations are locked and a reload notice is shown.
- Custom editors can use `AccessLive.registerEditor(element, { isDirty, lock })`; the returned handle exposes `markDirty`, `markSaved` and `dispose`. Successful saves/reset/closing an editor should clear its dirty state using the existing reset/modal hooks or `AccessLive.markSaved(editor)` / `erp:editor-saved`.
- Use `data-access-ignore-dirty` for filters that must not count as drafts. Use `data-access-cancel` only on controls that exit/cancel without saving.
- Components subscribe to `erp:access-state` and filter `event.detail.entities`. They must not reload the page or erase drafts themselves. Raw SignalR invalidations and reconnects are handled centrally.
- A socket outage retries with bounded backoff. An expired session stops retrying and redirects to login after the lightweight `/AccessLive/Session` probe.

## Account type and Carizo descriptions

Views now use the verified external-customer policy instead of `User.IsCustomer()` role inference. This covers the header, error layouts, customer financial summary, chat creation, cartable factors, factor cards and pre-factor action/progress partials.

User-entered Carizo descriptions are plain text. New descriptions and creator edits reject `<` before persistence, so user input cannot introduce HTML markup. Systematic/non-creator edits retain the original server-owned description. Trusted system HTML rendering, including links and onclick handlers, is unchanged. Existing stored descriptions are not migrated or sanitized by this change.

## Lightweight verification

Release build of the frontend project and dependent projects succeeded with zero errors; existing repository warnings remain. Changed JavaScript files and the Carizo inline script passed syntax checks. Temporary smoke checks passed for bootstrap without an HTTP request, unknown-action denial, unchanged/unrelated revision handling, relevant reload, preserving/locking contenteditable drafts, expired-session versus outage retry, immutable snapshots and JSON field compatibility.

No comprehensive access simulation, browser acceptance across all pages, load benchmark, database write or migration was performed. No speedup percentage is claimed. Final full access simulation remains a separate release step.

## Carizo follow-up: loading, reminders and archive

- Reminder polling now sends one invalidation per new task schedule/recipient, groups multiple reminders for the same recipient and prevents overlapping polls. Unchanged due reminders no longer cause continuous list refreshes. Deleted tasks are excluded.
- Single-task mutations publish `TaskChanged` for incremental card updates. Full-list reads skip absent containers, cancel older requests and reject stale responses. Archive selection survives filter changes and refreshes; the obsolete `showDeletedTask` onclick was removed in favor of the existing eye-toggle helper.
- Dashboard task handlers accept valid scoped `ViewTasks` grants consistently with the page/controller policy. Dashboard and shell access listeners no longer erase page content before the central coordinator can preserve drafts.
- Read-only smoke checks retrieved the pending/completed columns and rendered both Carizo and dashboard cards. A sample completed column contained 83 rows and loaded with capabilities in 86 ms on the checked connection; this is a sample, not a load benchmark or latency guarantee. A fake SignalR sink recorded 9 reminder recipients on the first poll and zero repeated sends on the second unchanged poll. No real notifications or database writes were sent by the check.
