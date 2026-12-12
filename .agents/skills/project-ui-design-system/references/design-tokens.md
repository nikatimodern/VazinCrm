# Official design tokens and component guidance

## Palette

This is the approved specification for new UI, not a claim that these variables are already shipped in application CSS. Earlier mockups are not authoritative where they differ from this palette.

```css
:root {
    /* Primary */
    --color-primary: #004944;
    --color-primary-action: #00665C;
    --color-primary-light: #E7F3F0;

    /* Secondary */
    --color-secondary: #5811B4;
    --color-secondary-light: #F3EDFC;

    /* Danger, errors, and discrepancies */
    --color-danger: #A41350;
    --color-danger-light: #FCE8F0;

    /* Warning / awaiting financial approval (readable gold text) */
    --color-warning: #946200;

    /* Neutrals */
    --color-gray: #6C757D;
    --color-gray-dark: #545961;
    --color-gray-light: #838E98;

    /* Text */
    --color-text: #212529;
    --color-text-muted: #545961;

    /* Backgrounds and surfaces */
    --color-background: #F0F1F7;
    --color-surface: #FFFFFF;
    --color-border: #DDE1E8;

    /* Pure black */
    --color-black: #000000;
}
```

| Role | Usage |
| --- | --- |
| Primary | Main actions, save, confirmation, success, important interactive elements. Use primary-action for filled action buttons and primary for emphasis. |
| Secondary | Secondary actions, selection, selected menu elements, pending processes, limited emphasis. Avoid competing teal and purple emphasis everywhere. |
| Danger | Delete, validation errors, discrepancies, sensitive or irreversible operations. |
| Warning | Readable dark gold text for awaiting financial approval; keep other pending workflows on their existing semantic palette. |
| Gray | Secondary information, neutral actions, disabled controls, separators. Gray-light is not automatically suitable for small text. |
| Text | Default headings and body copy; prefer charcoal over pure black for long text. |
| Surfaces | Background for the page, white for cards/modals, border for subtle separation. |

## Actual source map

Paths below are relative to `03.EndPoints/CRM.EndPoint.FrontEnd/`. Inspected during skill creation; recheck when implementing.

| Area | Existing source and relevant facts |
| --- | --- |
| Layout | `Views/Shared/_Layout.cshtml`: Persian language, RTL body, shared menu/header, Bootstrap RTL followed by shared and feature CSS. Page styles and body use `template[data-page-styles]` and `template[data-page-body]`; preserve the page-navigation lifecycle. |
| Navigation | `Views/Shared/Menu/_Menu.cshtml` obtains menus through `IMenuService`, separating desktop, mobile bottom-menu, and mobile drawer items. `Services/Menu/MenuService.cs`, `Services/Menu/MenuIcons.cs`, `wwwroot/css/menu.css`, and `layoutResponsive.css` support this shell. Do not invent a replacement shell for a page redesign. |
| Shared styling | `wwwroot/css/site.css`, `table.css`, `layoutResponsive.css`, and `pageSkeleton.css`; the layout also loads feature files such as `dashboard.css`, `order.css`, and `cartableStyle.css`. Verify actual load order and selectors. |
| Existing tokens | `site.css` defines numbered `--color1` through `--color28`, dark/Excel colors, and `--shadow`. For example, `--color8` is `#04857c`, not official primary. `warehouse.css` defines separate `--warehouse-*` tokens. The semantic official palette above was not present in the inspected CSS. |
| Fonts | `site.css` declares IRANSans, IRANSansBold, and IRANSansMedium from `wwwroot/Fonts/IRANSans/woff2/` FaNum files; root font size is 14px. Preserve these fonts and Persian presentation. |
| Libraries | The loaded `wwwroot/lib/Bootstrap/bootstrap5.3.rtl.min.css` identifies itself as Bootstrap **5.3.8**. Loaded Font Awesome Pro solid CSS is **5.15.1**. Verify icon availability; inline SVG is also used in the layout. No new icon/font package is needed. |
| Buttons and badges | `site.css` contains `.buttonGreen3`, `.buttonPurple`, `.buttonCancel2`, and `.badge-*`. Legacy `.buttonGreen3` uses `#02514C`; `.badge-green` uses `--color8`, `.badge-red` uses `#851b1d`, and `.badge-purple` uses `rebeccapurple`. Reusing a class does not guarantee official-palette compliance. |
| Forms and modals | Shared `.form-control:not(.bootstrap-only)` styling is in `site.css`. `Views/Shared/Modals/` and `Views/QualityControl/Index.cshtml` demonstrate Bootstrap modal structure, scrollable dialogs, fields, and action footers. Legacy error-modal dark-red styling is not the official danger specification. |
| Tables | `table.css` styles shared tables and DataTables responsive controls. `Views/QualityControl/Index.cshtml` and `wwwroot/js/qualityControl.js` currently use a native table with search, filters, and pagination. Do not assume all modules use the same table plugin. |
| Shared behavior | `wwwroot/js/site.js` supplies `sendApiRequest` and shared feedback/formatting helpers. Use the frontend-reusables skill to discover actual contracts; preserve page cleanup and cancellation. |

## Incremental token adoption

- Search loaded shared and feature CSS for the semantic names and equivalent variables before adding anything. Reuse an existing matching definition; do not redefine it or create duplicate literal values unnecessarily.
- Similar-looking legacy colors are not interchangeable with the official values. Do not remap numbered legacy variables globally without inspecting consumers and obtaining approval for a broader migration.
- When an authorized component change needs missing tokens, define only the necessary tokens in one appropriate scope. A page-scoped definition is suitable for an isolated change; shared adoption belongs in a deliberately reviewed common location. Prefer referencing an existing equivalent token over duplicating its value.
- Do not overwrite an existing variable with a different meaning. Inspect its consumers and choose a scoped, compatible adoption strategy. Documentation updates alone must not inject the CSS block into the application.

## Component guidance

| Component | Design and behavior |
| --- | --- |
| Buttons | Primary teal; secondary purple or neutral gray according to importance; dangerous actions magenta; disabled neutral gray. Use clear labels and visible hover/focus; primary hover can use primary instead of primary-action. Disabled controls must also be functionally disabled. |
| Cards | White surface, subtle border, restrained shadow, radii consistent with adjacent components, and regular spacing. Avoid decorative clutter or imposing a new global radius scale. |
| Forms | Persistent labels, readable help text, clear required/disabled states. Validation uses danger plus an explanatory message, not a colored border alone. Preserve existing validation and prefer TomSelect for enhanced selects. |
| Modals | White surface, clear title, limited accent color, distinct actions, appropriate body scrolling and RTL. Reuse Bootstrap interaction and focus management. Choose mobile sizing/fullscreen only when suited to the form; check close controls, keyboard, and dropdown visibility. |
| Tables | Clear headers, subtle hover, sufficient cell spacing, readable state badges. Avoid saturating whole rows. Choose responsive scrolling, existing responsive controls, or mobile cards according to content and existing structure; preserve access to every necessary field/action. |
| Menus and filters | Limited teal/purple emphasis for selection; explicit active state and keyboard focus. Preserve responsive navigation and role-based visibility. |

| Label–value details | In compact detail rows, cards and modals, keep the descriptive label in its existing style and emphasize **only the value** with bold weight. Do not make the entire pair bold. Preserve RTL ordering, inline layout and wrapping. |

### Action and status controls in cards (project-wide)

When a card places actionable buttons alongside read-only counters or status chips (for example, customer QC cards), treat them as **one visual family** without making read-only chips look clickable:

- Give sibling controls the same subtle **1px border thickness**, corner radius, compact vertical rhythm, and baseline minimum height. Apply the border to neutral counters and colored status chips as well as secondary buttons; avoid a row where some have borders and others have none. Multi-line chips may grow naturally rather than clip.
- Keep the primary action filled with `--color-primary-action` and white text; its 1px border matches the fill and should not look like an extra outline. Other actions use restrained white or lightly tinted backgrounds with **soft borders derived from their semantic color**. Informational chips use the matching light surface plus a subtle 1px border.
- Use official palette roles: teal for primary/success, purple for pending or no-response, `--color-danger` / `--color-danger-light` for invalid numbers and warnings, gray for neutral quantities. Do **not** substitute legacy burgundy/red `#851B1D` for the official danger token `#A41350` in new styling.
- Maintain an obvious interaction distinction: buttons have pointer/hover/focus/disabled states; static counters and statuses remain non-interactive. Text and suitable existing icons communicate state independently of color; hide purely decorative icons from assistive technology.
- Use page/component-scoped selectors and token references, not global `.btn`/`.badge` overrides. Check the actual cascade so a generic border declaration does not override a semantic border color. Wrap flex rows at narrow widths, preserve RTL and long Persian labels, and follow the mobile button-density skill's smaller action sizing without clipping multi-line chips.



When showing descriptive pairs such as `مقدار: ۲۰۰ کیلوگرم`, `تأمین‌کننده: مهرپور`, `کارشناس تأمین: علی نیرومند`, or `ابعاد: ۲۰×۳۰`:

- **Label/title:** retain the component's existing color, size and normal font weight. Do not bold the label or change its visual treatment just to emphasize the value.
- **Value:** wrap only the actual value in `<strong>` or use a scoped `font-weight: 700` class with the existing IRANSans typography. This also applies to meaningful unlabelled values such as specifications displayed next to product names.
- Keep label and value together in RTL flow where possible. On narrow screens allow wrapping without clipping or reversing their order.
- Reuse existing semantic markup and styles. For JavaScript-rendered rows, escape dynamic values before inserting HTML. Avoid global overrides of `span`, `strong`, `small`, badges or form labels.
- Apply this consistently to newly created or edited label–value displays across the CRM, not only Quality Control. Preserve the current spacing, colors and data.

Example (illustrative; no new shared CSS class required):

```html
<span class="item-detail">کارشناس تأمین: <strong>علی نیرومند</strong></span>
<span class="item-detail">مقدار: <strong>۲۰۰ کیلوگرم</strong></span>
```


Status pairs (foreground on background):

| Meaning | Foreground | Background | Additional cue |
| --- | --- | --- | --- |
| Success | `--color-primary` | `--color-primary-light` | Success text and optional check icon |
| Pending process | `--color-secondary` | `--color-secondary-light` | Pending text and optional clock icon |
| Awaiting financial approval | `--color-warning` | Existing surface | Gold text; no badge required |
| Error or discrepancy | `--color-danger` | `--color-danger-light` | Error/discrepancy text and optional warning icon |
| Neutral or unchecked | `--color-gray-dark` | `--color-background` | Neutral/unchecked text and optional status icon |

Choose status semantics from the business state: an unchecked item is not automatically a pending process. Color must never be the only indicator. Use accessible names for icon-only actions and hide purely decorative icons from assistive technology.

Keep spacing consistent with the existing module and Bootstrap utilities, prefer logical properties for RTL, allow Persian labels to wrap, and use comfortable mobile tap targets. Review actual text contrast, focus visibility, zoom, loading/error/empty states, and repeated interaction. Avoid unnecessary animation; respect reduced-motion preferences when adding motion.

## Standard toolbar icons (required for new and edited toolbars)

Reuse `Views/Shared/Icons/_ToolbarFilter.cshtml`, `_ToolbarExcel.cshtml`, and `_ToolbarRefresh.cshtml` for filter, Excel export and refresh respectively. Use native accessible buttons with `crm-toolbar-icon`, adding `crm-toolbar-icon--excel` or `crm-toolbar-icon--refresh` as appropriate. These classes are defined once in shared `site.css`. Do not duplicate SVG paths, use icon fonts for these controls, or add page-specific copies of the shared styles. Filter is a neutral outlined button; Excel is solid primary green, with its dedicated larger SVG (26px desktop, 22px mobile). Standard icons are 19px/16px. Place refresh beside the relevant count using `crm-toolbar-count-group` (or an existing equivalent row), matched purple surface and height. Each refresh must preserve its own filters and list context; permission-gate exports server-side. Adopt this standard in all future new or edited toolbars; unrelated legacy screens are not automatically migrated.


### Shared action-button component (approved 2026-12-09)

Use `crm-btn` with exactly one semantic variant for new and revised text actions in all modules. `crm-btn--success` is the filled teal save/approve/register action; `crm-btn--danger` is the filled magenta return/destructive action; `crm-btn--outline-danger` is an outlined rejection/warning action; `crm-btn--neutral` is the neutral cancel/resend/ordinary secondary action; `crm-btn--secondary` and `crm-btn--outline-secondary` are purple selection/secondary actions. The shared implementation and state variables are in `wwwroot/css/site.css`, based on the approved compact pre-factor operations. Existing `pf-compact-btn` variants and `crm-toolbar-icon` (including Excel and Refresh) consume the same palette. Keep feature-specific layout dimensions, not local color/hover/disabled overrides. Use native `disabled`, the shared gray disabled palette, and keyboard focus; do not make a disabled button appear active. Cancel in a modal is neutral; submission/save remains teal even when recording a rejection. Do not blanket-remap legacy numbered colors or ambiguous cancel classes; migrate touched controls semantically.

Search placeholders in compact toolbars should name at most two important search keys followed by Persian "و ..." when other keys exist. Keep complete searchable-field help in accessible labels or tooltips where helpful. Truncate text within the field without changing search predicates or layout.


**Modal footer actions (approved 2026-12-12):** Only buttons already using `crm-btn` may use `crm-btn--lg`. The large size uses minimum height 34px, minimum width 72px, padding 6px 14px, font 13px and radius 6px, including on mobile. Apply it only to modal footer text actions, not to table, toolbar or icon actions. In RTL place cancel, close and navigation/back first (on the right) and submit, confirm and other operations afterward (on the left). Actual business operations such as reversing an approval are not navigation. Declare the size and logical order in new markup; use `modal-footer` or `crm-modal-actions` for custom footer groups. The shared normalizer is limited to modern `crm-btn` controls. Do not apply the modifier to legacy button classes, do not reorder legacy/mixed footers, and do not migrate legacy modals as part of this size rule. Adopt the modifier when a legacy modal is separately redesigned with the new shared component.

**Accountancy status text:** use `crm-accountancy-status--initial`, `--pending`, `--approved` and `--rejected` (full class prefix `crm-accountancy-status`) for neutral, gold, primary-action and danger text respectively; no status background or action changes.

**No feature overrides for shared buttons:** once a control uses `crm-btn`, do not add page-, toolbar-, card-, or ID-specific CSS rules for its font, height, padding, colors, border, radius, hover or disabled state. Do not retain obsolete legacy button classes alongside it for visual styling. Use the shared `crm-btn--icon` variant for icon-only actions; position controls through their parent layout/utility classes. New shared variants require a reusable semantic or size need, not a single page exception. Keep status/card-specific accent semantics separate from ordinary action button styling.


For inline status actions that are intentionally unframed, use the shared `crm-action-text` (bold purple clickable status) or `crm-action-icon` (bare neutral SVG icon) instead of a filled/outlined `crm-btn`. Use SVG rather than a typed multiplication sign for removal. Keep focus and hover affordances without a permanent background/border. In the accountancy status column, reject approval is a filled danger action; view and edit are separate actions. Viewing a realized credit payment opens its child Accountancy through the existing authorized parent lookup; settled/transferred cheque details open read-only, not the registration form.
