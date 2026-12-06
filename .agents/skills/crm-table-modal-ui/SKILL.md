---
name: crm-table-modal-ui
description: Standardize Vazin CRM data tables, record lists, history grids, sorting, pagination, scroll containment and asynchronous nested modals across all modules.
---

# CRM table and modal UI

Apply by default to every new or modified data table, record list, history grid, sorting or pagination control, and modal with data records. Do not ask the user to repeat these defaults. Explicit task instructions take precedence. Scope changes to affected components, not unrelated legacy screens.

## Related skills

Read crm-frontend, crm-frontend-reusables, crm-responsive, crm-compact-form-ui, project-ui-design-system and relevant ERP clean-code rules. Reuse shared request, loading, scrolling, theme and modal infrastructure where compatible. Use existing assets; do not introduce dependencies or duplicate shared components.

## Layout and scrolling

- Keep page/modal title, statistics, search/filter toolbar, sort and page-size controls, column headers, pagination, summaries and footer visible and stationary.
- Only the record rows/card-list region scrolls vertically when needed. Use a constrained flex/grid layout with min-height: 0 and a sticky table header; do not add a competing full-page or modal-body scrollbar in normal viewports.
- Support horizontal table scrolling on narrow screens, RTL, readable column widths and keyboard/touch access. For very small viewports, ensure all controls remain reachable rather than clipping content.
- Reuse shared wheel-inertia behavior and respect reduced motion. Do not attach duplicate handlers.

## Sorting and pagination

- Provide useful sorting controls with visible direction or clearly labeled ascending/descending options. Use the actual field type for sorting, deterministic tie-breakers, and place missing values last where applicable.
- For audit/history grids, expose both the effective date (if present) and actual recorded date/time; never invent a time for date-only values. Display timestamps in the company business timezone and Persian date format.
- Default page-size options: 10, 20, 25, 50, 100, and All (Persian: همه). Default to 20 unless the feature already defines a different approved default.
- All means all matching authorized records, not just the current page or an arbitrary capped subset. A documented, explicitly approved performance exception may use a different behavior for very large datasets; never silently truncate.
- Show a numbered pagination control, previous/next actions, active page and total/range count. With All, use a single page and a correct range count; handle zero records and avoid division by zero.
- For server-paged data, apply authorization and filters, then sort the complete result set, count and page on the server. Do not sort only the visible page.
- Changing page size, sorting or filters resets the relevant page to 1; keep unrelated lists and controls independent. Preserve existing filters and scroll/state where meaningful.
- For explicit-submit search fields, automatically submit when the user clears a previously non-empty search (including keyboard deletion or the clear control). Preserve other active filters and page size; avoid repeated submissions on already-empty input.

## Local asynchronous loading and stacked modals

- Opening a detail/history child modal from an existing modal must keep the original open and preserve the active tab, scroll position, input values and unsaved edits.
- Open the child immediately and load its content asynchronously using the project's existing loading GIF or approved shared loader inside the child only. Do not show the global page-loading overlay, navigate the whole page, or close and reopen the parent.
- For search, sort, pagination and refresh, update only the affected content and keep the modal open. Show loading inside the affected region; preserve fixed controls where practical.
- Do not add a redundant back-to-parent or parent-tab navigation button to a child modal when its normal close action already returns the user to the preserved parent. Keep standard close controls.
- Closing a child modal (close button or Escape) returns focus to the parent trigger and does not close the parent. Respect focus trapping, inert background, backdrop stacking, keyboard behavior and cleanup. Avoid unsupported Bootstrap modal stacking.
- Handle errors locally with a clear message and retry. Prevent duplicate requests, stale results and leaked listeners; cancel outstanding requests when their owning UI is disposed.
- Retain server authorization, record scope and existing business rules for every request.

## Review checklist

- [ ] Fixed toolbar/header/footer and only the rows scroll on normal desktop/modal sizes; narrow viewports remain usable.
- [ ] Sorting, 10/20/25/50/100/All, numbered pagination, range and empty-state behavior work.
- [ ] All returns all matching authorized records; filters and deterministic sorting apply before pagination.
- [ ] Audit time is distinguished from effective date.
- [ ] Child modal preserves parent state, loads locally, closes independently, and supports retry and keyboard operation.
- [ ] Verify actual build and practical desktop/mobile browser checks where available; report unexecuted tests honestly.
