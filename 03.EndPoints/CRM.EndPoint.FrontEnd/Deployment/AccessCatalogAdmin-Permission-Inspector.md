# AccessCatalogAdmin: permission-centric management

## Implemented review findings

- Removed the 1440px workspace cap and kept compact page padding. Catalog and role lists use a bounded sidebar so the permission editor gets the remaining width.
- Replaced obsolete text claiming catalog permissions were not enforced. Added a page heading, permission search, loading/error/retry states and source guidance.
- Catalog initialization no longer waits for all model candidates. Model discovery is lazy when the entity editor opens. Permission reads are scoped to one entity; role/user validation reuses one catalog read instead of two/three.
- Added `PermissionAssignments` and a permission-centric modal for role grants, inherited user grants, individual allows/denies, selected owners, missing View warnings, search and pagination. All data is read-only until explicit Save.
- Added `SavePermissionGrant`, which changes exactly one role or user grant, preserves unrelated grants and memberships, validates supported scopes/selected employees, and supports returning to role inheritance. It uses existing authorization, antiforgery, history and targeted live invalidation.
- Shared role-union/override/deny resolution now lives in `AccessGrantRules`; authorization snapshots and the inspector use the same resolver. Inspector values describe permission grants; linked-document, account-type and record/business constraints remain enforced by the operation's server policy.
- Per-target revisions include metadata, current scope and selections. Single-grant edits compare them inside a serializable transaction. Role/user bulk editors also exchange and check state revisions in their transactions, so an older bulk editor cannot silently replace a newer single-grant edit. Old clients without revisions must reload.
- Kept dirty drafts on failed/conflicting saves; added discard/unload handling, avoided unnecessary unchanged saves, preserved selected entities across tabs and guarded enhanced-select disposal.
- Mobile assignment rows become compact cards rather than requiring horizontal table scrolling. Styling stays scoped to `#accessCatalog`; no shared shell or global palette was rewritten.

## Contracts

GET `PermissionAssignments?permissionId=...&filter=holders|direct|denied|all&search=...&page=...` returns permission metadata, summary counts, all role states and 25 users per page. Holder/source reads are batched; there is no query per user or permission card. Names/usernames are exposed only behind ASetting.View and ASetting.ManageAccess. No contact or financial data is returned.

POST `SavePermissionGrant` accepts `permissionId`, `targetType` (`role`/`user`), `targetId`, `expectedRevision`, `isAllowed`, `scope`, and `selectedUserIds`. Role scope 0 removes the grant. For users, null `isAllowed` removes the override; false denies; true applies the explicit validated scope. Selected scopes require 1–100 eligible employees, exclude self and reject duplicate targets. Inactive permissions can be removed/returned to inheritance but cannot receive a new allow.

The existing RolePermissions JSON remains an array, with its version in `X-Access-Revision`. UserAccess adds `revision`. Bulk save drafts now require `expectedRevision`, and successful save responses return the next `revision`. Active permissions remain the editable subset; historical inactive grants are preserved by the existing bulk workflow.

No new permission keys, database schema changes, migrations or registration SQL are required. Existing account/role lifecycle safeguards are preserved; this change does not redesign protected-account or last-administrator rules.

## Verification and limits

- Frontend Release build and the read-only project-reference checker passed; the reference checker alone is not a full architectural audit.
- JavaScript syntax checks passed.
- Read-only queries against the configured test databases retrieved holders and matched admin-account permission scopes against AccessScopeService. Per-target revisions were stable across unchanged reads.
- A local headless-browser fixture used the actual page markup, feature CSS, Bootstrap, TomSelect and feature scripts. It verified full-width desktop layout, lazy model loading, source display, returning a user to inheritance, role-only changes, selected-user payloads, conflict draft preservation, and version exchange in both existing bulk editors. Desktop/mobile screenshots were visually inspected.
- Browser Save calls were mocked. No real grants, memberships, user accounts or database records were changed by verification. No real SignalR notifications were sent by the checks. Authenticated end-to-end saves on the running application and the final full access simulation remain release acceptance work.

## Historical policy observation (superseded by the administration split)

The existing self/last-administrator safeguards still identify the protected role by `AppRoles.Admin` / its fixed name in `AccessCatalogAdministration.SaveUserProfileAsync`, `SaveUserAccessAsync` and `AdminUserRepository.SaveUserProfileAsync`. These are role-lifecycle restrictions, not a fallback that grants access, but they are inconsistent with treating roles solely as permission bundles. Their business policy was preserved in this UI/inspection change. A follow-up should define self-revocation and last-manager behavior using effective ASetting.View and ASetting.ManageAccess, then apply that policy consistently to role deletion, bulk edits, profile edits and single-grant edits; changing only one path would leave a bypass. No application-wide role-name elimination or last-manager policy acceptance is claimed here.

## Scope filters and assignment states

The role-only checkbox is replaced by a native scope select: all roles (default), holders, none, Own and All. User filtering additionally supports Own, All, selected owners, exclusions, personal settings and personal denies. Scope-only choices are unavailable for permissions whose catalog metadata does not support them. Search, filters and page position reset when opening a different permission; dirty-editor discard handling is preserved.

Granted roles are sorted before ungranted roles, with Persian name ordering within each group. Users are ordered before pagination: positive scopes first, personal allows before inherited grants, and personal denies after other ungranted users. This prevents a client-only page sort from hiding holders on later pages. Saving a grant reloads the same filters and order.

Role/inherited access uses the existing green tokens, personal allows purple, no access gray with dashed scope badges, and personal denies pink with dashed badges. Text labels and a compact legend accompany colors. Styling is limited to this inspector and preserves the existing mobile row-card layout. Read-only viewers no longer see ordinary accounts incorrectly labeled as protected accounts.

Verification for this update: Release frontend build passed with zero errors, JavaScript syntax passed, and a lightweight render check verified granted-role ordering, Own filtering and personal/none/deny row states. The project-reference architecture check passed. New browser screenshots were not produced; historical browser checks above refer to the earlier inspector implementation. No database or authorization-grant changes were made, and no SQL script or migration is required.
