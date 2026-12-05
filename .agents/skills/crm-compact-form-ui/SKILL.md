---
name: crm-compact-form-ui
description: "Use for EVERY creation, change, redesign, review, or refactor of a form or form-like interface in the CRM UI: inputs, selects, textareas, labels, buttons, validation, filters, modal forms, drawers, wizards, and their Razor/HTML/CSS/JavaScript. Apply compact form density by default even when the user does not explicitly request it. Coordinate with existing responsive, typography, and component skills. Do not use for unrelated non-form pages."
---

# CRM Compact Form UI

## Objective

Create **compact, balanced, readable, usable** forms. A form is not better because its inputs, buttons, boxes, margins, or modal are large. Make each form occupy only the space that its content requires.

This skill applies to **new forms and changes to existing forms**. It applies whether a user explicitly asks for compact UI or merely asks to add an input, button, validation message, filter, or modal.

## Required workflow

1. Inspect relevant existing page/component and nearby styles **before** changing markup or CSS. Reuse the project's current form components and design tokens wherever possible.
2. Read `references/density-rules.md` when creating or editing form UI; use its sizing targets and exceptions.
3. Read `references/implementation-patterns.md` when a new layout or styling pattern is needed. Treat its code as an example, not a mandatory new framework.
4. Check existing responsive, font/typography, accessibility, and component skills. **Complement, do not duplicate or override** them. If there is a conflict, preserve functionality, accessibility, and responsive behavior while achieving the most compact reasonable result.
5. Scope any new CSS to the relevant component or a unique wrapper class. Prefer adjusting existing local styles rather than adding another competing styling system.
6. Review the result at desktop and mobile widths. Reduce needless whitespace without causing clipped text, errors, unreadable labels, tiny mobile touch targets, or horizontal overflow.

## Non-negotiable form design defaults

- **Compact by default**: inputs and buttons must not be visually oversized; card, section, and modal paddings must not be inflated.
- **No ornamental whitespace**: never add large empty rows or `min-height` solely to make the form look spacious.
- **No card per field by default**: label + control should be a simple field group. Put a border/background around a set of related fields only when it adds real structure.
- **Avoid double padding**: nested modal > section > card > field wrappers should not each contribute substantial spacing.
- **Short, consistent vertical rhythm**: align label, control, validation, and unit text closely; do not put a unit alone in a new tall row if it fits inline.
- **Modal size follows content**: do not use a nearly full-screen modal for a short form. If the form is genuinely long, make the body scrollable and keep header/footer practical.
- **Do not shrink everything indiscriminately**: preserve legibility, focus visibility, validation feedback, touch ergonomics, and content hierarchy.
- **No global styling blast radius**: do not apply new global rules to `input`, `button`, `.form-control`, `.btn`, or shared modal selectors unless the task explicitly requests an application-wide refactor.
- **Do not change JavaScript behaviors, field names, form submission, validation, permissions, or API contracts** just to compact the layout.
- **RTL first** for Persian forms; preserve readable number entry, icons, labels, and localized text. Use the project's existing font skill.

## Persian dates and date pickers

Apply these defaults whenever a CRM form, modal, filter, or other editable control contains a date. Keep the date picker, typed value, validation, and server-bound value in the same documented Persian-calendar format.

- Use the existing Persian date picker and shared `dateTimePicker(container)` initialization from `Layout.js`. Mark date fields with `.sdate` so they receive the shared Jalali calendar, Persian locale, existing keyboard/touch behavior, and cleanup lifecycle. Inspect the helper and script load order before relying on it. Do not add a competing date library or a one-off calendar implementation.
- Display and accept Jalali dates in **year/month/day** order with the visible mask **`----/--/--`**. Set `maxlength="10"`, `inputmode="numeric"`, and a clear hint where appropriate. Accept Persian and Latin digits, insert separators as the user types, and preserve caret position during edits. Keep the input's mask and the shared date picker format in sync.
- Add an accessible calendar icon button inside the date control when the user requests or the field pattern calls for an explicit picker affordance. It should open the existing picker, remain keyboard accessible, have an accessible Persian name, and respect disabled state. Keep it compact and preserve usable touch and focus targets.
- Validate the Jalali date itself, including month lengths and leap years. For a date range, label the endpoints clearly, normally `از تاریخ` and `تا تاریخ`, and reject an end date earlier than the start date. If the end date is selected by a picker, open its calendar after a valid start-date selection and prevent selecting days before that start. Disable the end date control for an open-ended range.
- Show an inline Persian validation message and connect it to the input with `aria-describedby` and `aria-invalid` as appropriate. Prevent invalid submission in the browser and repeat authoritative validation on the server. Never rely on picker restrictions alone.
- Keep date formats explicit at boundaries. Convert a Jalali input to the representation expected by the existing request model before submitting. Preserve existing field names and endpoint contracts, and keep edit values, renewal defaults, and picker selections consistent with the mask.
- Cover required and optional dates, empty values, Persian and Latin digits, malformed dates, leap days, range order, open-ended controls, edit/renew prefills, and final submitted format. Use existing date parsing utilities when their contract fits; do not copy hidden assumptions about a different calendar or date format.

Do not silently reformat unrelated date fields or change a page's public request format. Scope date controls and validation to the feature when general shared helpers cannot support the format without affecting other callers.

## Coordination and activation

- This skill is additive. Do not rename, remove, or rewrite existing project skills.
- Use the existing responsive skill for breakpoints and layout adaptation; this skill governs **form density and space usage**.
- Use the existing font skill for font family/typography decisions; this skill only sets practical size ranges when no design token exists.
- If a form is intentionally large for accessibility, a kiosk, a touch-first device, or a user-specified design, respect that context and document the exception.
- The `description` above supports implicit Codex activation, but implicit selection is not guaranteed. For strict project-wide enforcement, also add the snippet in `references/integration.md` to the repository's **existing** `AGENTS.md`, without replacing its content.

## Final self-check

Before declaring a form change complete, ask:

1. Can any oversized input, button, inner padding, outer margin, or empty vertical area be reduced without hurting usability?
2. Is there any unnecessary bordered card around an individual field?
3. Are units, helper text, and errors located close to their relevant fields?
4. Are desktop controls compact, while mobile controls remain sufficiently easy to tap?
5. Did I reuse current project styles, preserve RTL, and avoid global CSS regressions?

If any answer identifies wasted space, improve the layout before finishing.
