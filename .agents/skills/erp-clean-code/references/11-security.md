# 11. Security and authorization

**Classification:** Critical

## Required behavior
Deny by default; enforce current permission and record Scope server-side for every read/write and direct/indirect path, including search, export, report, print, files, AJAX, APIs and real-time events. Parameterize SQL; validate input and output encode; apply antiforgery where cookie-authenticated writes require it; protect secrets and audit sensitive changes.

## Prohibited behavior and exceptions
Never rely on hidden controls or supplied IDs, bypass permission checks, interpolate untrusted SQL, expose secrets or log sensitive payloads. Whitelist dynamic SQL identifiers; stored procedures must also parameterize dynamic SQL.

## Examples
Good: filter the query by authorized Scope before projection and use LINQ parameters; bad: fetch by user-supplied ID without record permission or concatenate SQL.

## Review checklist
- [ ] Trace caller-to-data paths; test unauthorized role, scope, indirect route, ID tampering, XSS/CSRF and export isolation.
- [ ] Record relevant evidence and justified deviations; do not claim an unexecuted check.

## Permission-based UI rendering

For denied effective grants or record Scope, do not render the protected element, tab pane, action, modal or partial in server HTML or AJAX/JS-created markup. Use server-side Razor conditions and authorized response data, not CSS hiding or disabled controls as access enforcement. Keep normal responsive and transient UI visibility unchanged; guard initialization against absent elements. Re-evaluate authorization on live changes and always enforce permissions and Scope at the server and query boundary.

Shared authorization must not depend on originating page, route, controller, PassType or presentation mode. Apply the same effective grants and record Scope to shared components and endpoints for every caller. Presentation-only and intentional read-only modes may further restrict controls, but cannot grant access or bypass a deny.

Do not use hard-coded role names for authorization, even as a legacy fallback when a permission or enforcement flag is missing. Authorization must use the effective catalog grant and record scope; missing grants deny. Do not remove an unmapped security boundary until a catalog replacement exists. Role membership is allowed for administration and business assignment only, not authorization.
