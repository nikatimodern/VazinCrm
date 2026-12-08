# Stage 9.2 — operational pre-factor tab and toolbar

Baseline 05a0c881cf8d5750b66ee5b8f19da972eb1ff10e; CI 48000274105 succeeded. User reviewed the live standalone tab and requested the financial-tab-style approval radio filters, exact effective approval scopes and toolbar corrections.

- Pending: only nondeleted records in actual stage 1/4/5 where the same record is authorized by the corresponding existing ApproveTamin/ApproveSales/ApproveFinancial action policy, respectively; financial stage excludes AcceptedFinancial=true. Parent View, search, advanced filters, invoice filter and stage filter are intersected before count/page. Multiple permissions use OR of authorized IDs (no duplicates); no role names, client-provided permissions or broad fallback. A record waiting on financial statements or a deposit remains a pending task with the shared card's existing disabled reason; the command checks readiness. Manual customer confirmation is an exceptional customer stage operation, not a default internal approval queue.
- All = all authorized visible records under current search/advanced/stage/invoice filters. Approved history = relevant passed workflow gates (supply 2–7, sales 5–7, finance AcceptedFinancial=true or 6–7). Rejected = existing financial rejection flag, historical sales rejected status or active return from relevant approval levels. View-only users default to All and may filter final approved / all current rejection states. History is based on current record state within View, not a claim that the user personally approved/rejected it, and categories can overlap for multiple capabilities or a record returned for reapproval. No workflow mutation changes.
- Four counts use the same query before pagination; only selected status counted for Excel. Standalone export is filtered and scoped identically, including ExportExcel grant. Count queries bounded per request; no per-card SQL.
- Default pending when at least one internal approval capability exists, All otherwise. Existing stage/issued/size/advanced filters retained. Select and icon dimensions aligned; text color, spacing, scroll/pagination and mobile wrapping scoped to standalone tab. SVG icons use explicit dimensions and semantic colors, avoiding icon-font failures. Initialized independent filter popup config; zero result messaging and Persian counter formatting.
- Added frontend regression for radio status, stale responses, filtered export and badge counts. Need CI and actual SQL translation, deny/scope tests, multi-permission and browser responsive review. No old partial deletion, unrelated tab change, migration, grants or merge.


## Toolbar refinement (user review)

- Removed aggregate count from the heading and All radio; heading shows current page row count only. Other approval counts and server total for pagination remain.
- Moved page-size selector to the count area using Report/Index's inline “display [number] pre-factors” layout. Existing bounded sizes 25/50/100 remain; no unbounded All size.
- Stage filter offers ordinary Pftype stages 0–8 and 11 only; removed deleted and legacy/synthetic return/rejection options. The Rejected radio continues to use the existing queue rule.
- Removed issued/not-issued selector and its standalone query behavior (including Excel); combined workspace filters remain unchanged.
- Moved existing status radios beside search within the compact toolbar, with responsive wrapping. Approval scope and shared cards unchanged.

## Toolbar compact layout (second user review)

- Removed the redundant heading row, title and displayed-row badge. The inline page-size selector is the only size display; approval queue badges remain. Moved stage selector into the opposite-side action group next to advanced filter, with consistent RTL select styling. Reused the established project Excel SVG, isolated local icon sizing and corrected the refresh SVG. Pagination uses the project primary/secondary palette, RTL direction arrows, active-page chip and disabled controls; page navigation and server totals unchanged. No query, card or permission changes.

## Fixed page size (latest user decision)

Removed the page-size selector and its client/model/options input. Standalone repository uses a fixed 50-row page size with the existing server-side count, clamp, Skip/Take. Excel remains unpaged and scoped. Restored a single actual current-page count in a separate upper-left row, with no total or duplicate heading. Existing approval radios, toolbar controls and pagination styles unchanged.

## Count row and icon refinement

Moved refresh into the separate upper-left current-page count row. It retains the current page and filters, stretches to the adjacent count chip height, and uses the same purple surface/radius with a compact icon. Added a dedicated Excel SVG class (26px desktop / 22px mobile) without changing the icon-button outer dimensions or other icons. Changes limited to standalone tab styling/markup.

## Shared toolbar standard

Extracted Filter/Excel/Refresh SVGs into shared Razor icon partials and styles into site.css. Standalone and both combined PF/Factor panes use the same components. Each combined pane has a separate count-adjacent refresh calling its existing refresh path; selected factor context remains intact. Combined exports use their own advanced filter configuration instead of the globally last opened filter popup. Documented mandatory reuse for future toolbars in project-ui-design-system. No grant, card or query changes.

## Approval status exclusivity (latest user decision)

Replaced the overlapping permission-history predicates. Pending continues to be exact per-record ApproveTamin/ApproveSales/ApproveFinancial authority at the current stage. Approved now means final approval (Pftype 6 or 7), not passage of any earlier gate. Rejected means a current backward/rejection state in stages 0–5 (active return marker with last backwards transition, or AcceptedFinancial=false), excluding every authorized pending task. Legacy Pftype 10 is not a rejection queue member. Both history lists remain View-scoped; All is the complete visible list and may contain records from all categories. Pending, Approved and Rejected are mutually exclusive; a returned record that the current user can approve again appears only in Pending. Only Pending displays an aggregate badge; server counts selected result for pagination plus pending, not hidden history counts. Added domain and frontend regression cases. No workflow mutations or grant changes.

## Simplified approval queue (supersedes approval history)

User requested only All and Pending Approval. All uses the authorized base list; Pending is its intersection with the current-stage record-level ApproveTamin, ApproveSales or ApproveFinancial policy. The pending counter, stage/search filters, page size 50, scoped export and current-page count are preserved. Removed Approved/Rejected radio options, endpoint status values 2/3, obsolete history predicates and their dedicated tests. No workflow mutation changes or other cartable changes.

- Shared card responsive operations: CSS container query at 1200px promotes the same expandable operations panel into a third section next to customer/financial details. Narrow containers retain accordion and all fixed document buttons remain below. No permission/behavior changes, no duplicate buttons. See checkpoint.

- Wide shared-card refinement: equal customer/financial columns, narrower operations column (1:1:0.85), progress spans the first two columns, and the original fixed document buttons align in the remaining column beneath operations. Render a non-actionable empty-state section only for wide cards when no accordion actions exist. The compact layout and all permission gates remain unchanged.

- Wide-card document mini tiles (latest decision): the fixed document buttons return to the top of the stable Operations section, with a different visual hierarchy (icon/count, light semantic background and label). Keep existing workflow groups below and show no placeholder message. Full-width tracker; compact containers unaffected. Existing button conditions and handlers retained.

- User rejected the Mini Card styling. Restored the original shared document buttons across all widths. In the wide operations section only, a subtle group surface and divider distinguish the fixed top group from variable actions; no individual button restyling, extra labels or placeholder message.

- Remove the gray background behind the fixed document button group; keep only spacing and the divider from workflow actions.

- Wide operations section now spans the information and progress rows. Tracker is limited to the first two columns. Preserve the established top fixed-document group, button styles, and empty-state behavior for all cards; only the 1200px container layout changes.

- Final wide layout clarification: keep the row-spanning Operations column, with workflow actions above and the original fixed document group anchored to its bottom in every wide card. Use a divider only when both groups exist. No empty-state text or background; compact layout unchanged.

- Wide-card refinement: align the fixed document footer with the tracker via CSS row subgrid; use the approved teal accent on the operations outline and heading, and a stronger 2px accent separator for the fixed document group. Preserve original buttons and the compact layout. No empty-state text or group background.

- Restore the original heading placement and style in the wide Operations section. Use inherited card-specific accents, not a hardcoded green, and explicitly stretch the main subgrid item to prevent vertical centering. Preserve footer/tracker alignment and all button styles.

- Standalone pre-factor pagination now scrolls with the card list instead of occupying a fixed bottom strip. Keep the count/search/filter toolbar fixed. The scroll wrapper owns the cards, empty state and pager; the existing render target remains cards-only. A successful page change resets scroll to the top, while same-page refresh preserves it. Regression assertions cover both behaviors.
