# UI-01 Design system: tokens, themes, typography, icons, density and shell regions

> cowlook | specification | 2026-12-28 | status: draft v2, cut to the R1 deliveries; a first version of the shell is built, its values are not approved

### State of the implementation, 2026-12-28

The shell runs in both themes, three densities and on phones. Its colours, sizes and icons are cowlook's own and provisional: neither the Fluent ramps nor the token
names of §3.4 are used. They wait for the capture session (WP-010) and the choice of a component library (`../plan/08-autonomous-decisions.md`, row 23). A paragraph that begins with
**Today** says how the build differs from the section around it.

This document defines the visual and interaction foundation that every cowlook screen uses: design tokens for the light and dark themes, typography, spacing, icons, density, the application shell with its dimensions and collapse rules, the standard patterns (buttons, menus, dialogs, toasts, info bars, empty, loading and error states), the shared keyboard and accessibility conventions, and the branding rules. The module specifications `ui-02-mail.md`, `ui-03-compose-and-identities.md`, `ui-04-settings-rules-and-view.md`, `ui-05-calendar.md` and `ui-06-tasks-and-people.md` build on it and do not redefine anything stated here. How the client is built, including the names of components and services, is owned by `../architecture/11-client-architecture.md` ("11" below).

The visual reference is Outlook on the web as of December 2026 (D-43). Its anatomy is described in `../research/11-outlook-web-mail-ui-spec.md` (R11) §2.1, §2.8, §2.9 and §2.11 and in `../research/12-outlook-web-calendar-ui-spec.md` (R12) §2.6 and §2.9. It is not repeated here. This document says what cowlook builds and where it deviates (§14).

## 1. Requirements covered

| Requirement | Where in this document |
|---|---|
| REQ-UI-01 look and feel | §2 fidelity, §3 to §8 tokens, type, icons and shell, §14 deviations |
| REQ-UI-02 mail view and folder view | §8 regions for navigation pane, message list and reading pane, §6 list metrics |
| REQ-UI-04 viewing settings | §6 density and list text size, §8.5 pane layout and stored sizes, §3.2 theme as a setting |
| REQ-UI-05 dark mode | §3 themes, §9 dark mode by region |
| REQ-CAL-01 calendar next to mail | §8 shared shell and module rail |
| REQ-CAL-02 one or many calendars | §4 swatch palette |
| REQ-IMP-04 safe rendering | §9.1 mail body canvas, §10.4 inline styles and the content security policy |
| REQ-IMP-06 settings on the server | §3.2, §8.5, §17 |
| REQ-IMP-14 localisation-ready | §5.1, §12.4 |
| REQ-IMP-15 keyboard and accessibility | §12, §9.2, §9.3 |
| REQ-IMP-16 narrow screens | §8.6, §8.7 |
| REQ-ARCH-01 Blazor WebAssembly client | §10 styling inside the runtime budget of D-31 |

## 2. Fidelity, principles and scope

### 2.1 Fidelity statement

cowlook is recognisably Outlook, built from Fluent 2 (D-43; Q9). A reviewer who places cowlook next to the reference finds the same regions in the same places, similar proportions, the same interaction patterns and the same view options, in light and in dark mode (product acceptance criterion 6 in `../00-requirements.md` §8). cowlook does not aim at pixel identity. It uses system fonts and original cowlook resources including icons, logo, wording and illustrations. Known differences are listed in §14. **Values that nobody has measured are listed in one place, §15.1.** They are settled in the capture session (WP-010), before visual sign-off on the shell (WP-112), and the owner approves mock-ups made with the measured values.

### 2.2 Design principles

1. **Tokens only.** No literal colour, font, radius, shadow or duration appears outside the token partials (§10).
2. **Library chrome, own content surfaces.** Fluent UI Blazor components supply buttons, menus, dialogs, inputs and the theme service. Message rows, tree rows, event chips and grids are plain HTML styled with tokens (D-32).
3. **One definition, many surfaces.** A command has one icon and one label, taken from the command registry (D-37). A shell dimension has one token.
4. **Theme-agnostic components.** Component styles never branch on the theme. Only token values change.
5. **Keyboard first.** Every function is reachable by keyboard, and every drag gesture has a path without dragging (D-44).
6. **State is never colour alone.** Unread, selected, flagged, busy and error states carry a second cue: weight, icon, pattern or text.
7. **Quiet motion.** Nothing animates on hot paths. Reduced-motion preferences are honoured.
8. **Honest states.** Every region has a defined empty, loading, error and stale state. An optimistic change that the server rejects is rolled back visibly (D-18).
9. **Own brand layer.** Nothing that belongs to the Microsoft brand is used (D-43, D-52; §13).

### 2.3 Scope and tiers

R1 arrives in the deliveries R1.0, R1.1 and R1.2 (D-100); what they contain is decided in `../plan/00-r1-core.md`. This document belongs to R1.0 where nothing else is said. *Should* starts when all musts of the delivery work; *after R1* is designed for but not built; *omit* is not planned.

| Feature | Release and tier |
|---|---|
| Light, dark and follow-the-system themes that roam with the user | R1.0 must |
| Semantic token layer, SCSS structure, token audit | R1.0 must |
| Shell: header, module rail, tab row, command bar, pane host with splitters | R1.0 must |
| Desktop and tablet layouts (640 px and wider) | R1.0 must |
| Phone layout (below 640 px) for reading and answering mail | R1.0 required under §8.7 (D-120); the calendar on a phone after R1 |
| Density with three modes | R1.0 must (REQ-UI-04) |
| List text size with three steps | after R1 |
| Swatch palette with 15 colours and derived custom colours for calendars | R1.2 must |
| The same palette for mail categories | after R1 |
| Mapping of Microsoft category presets to the palette | R3 |
| Forced-colours rules and reduced motion for cowlook-owned components | R1.0 must |
| Adjustments for `prefers-contrast: more` | after R1 |
| Toasts with undo, info bars, dialogs, drawers, menus, empty, loading and error states | R1.0 must |
| Shared keyboard conventions with the web shortcut scheme as default | R1.0 must |
| Product name replaceable per installation | R1.0 must |
| Brand colour and logo replaceable per installation | after R1 |
| Logical CSS properties for right-to-left readiness | R1.0 must, because it costs nothing at the start; right-to-left languages later |
| Per-command icon tints in the command bar, count badges on the module rail | later |
| Classic multi-row ribbon | later (D-43) |
| Agenda pane beside mail: header button and aside region | R1.2 should (D-77) |
| Notification pane | later |
| People and Tasks in the rail | built (`ui-06-tasks-and-people.md`), although planned for later (Q6) |
| Bundled open fallback font | later |
| User-selectable accent colours | built: seven colours for the frame (3.1), against D-36, which fixes one |
| Theme images | omit |

### 2.4 How to read the values

- **Token**: read from the Fluent token source (`@fluentui/tokens`, MIT, web light and web dark themes with the `brandWeb` ramp) and matched against the CSS variable list in the Fluent UI Blazor documentation.
- **Computed**: a contrast ratio calculated from token values with the WCAG relative-luminance formula. It was not measured on a screen.
- **Provisional**, **unmeasured**: a cowlook proposal that waits for the capture session (§15.1).
- **Unverified**: library or browser behaviour that nobody has executed. The gating spike is named.

## 3. Tokens and themes

### 3.1 Token layers

| Layer | Names | Owner | Use |
|---|---|---|---|
| 0 Global | Fluent ramps: brand 10 to 160, greys, shared colours | Fluent 2 | Never referenced by components |
| 1 Alias | `--colorNeutralBackground1`, `--shadow16`, `--borderRadiusMedium`, `--fontSizeBase300` and the other camelCase Fluent tokens | Set on `html` at run time by the library's theme service | Typography, radius, shadow, duration and curve are used directly (§5). cowlook redefines only the font families (§5.1) |
| 2 Semantic | `--cl-*`, kebab-case | This document; `Cowlook.UI/Styles/tokens` | Every colour, spacing, density and shell value in cowlook-owned components |
| 3 Component | `--cl-{component}-*` | The owning component | Private knobs such as `--cl-msgrow-preview-lines` |

**Today** there is one layer: about 30 custom properties `--cl-*` on `.cl-workspace` in `app.css`, each with `light-dark(light, dark)`. `data-cl-theme` on the same element chooses the theme;
without it the browser's preference counts. No library writes tokens and no script runs before the first paint. `data-cl-accent` beside it changes `--cl-brand` and what is mixed from it: blue (default), teal, green, purple, red, orange,
graphite. The seven are chosen by eye; their contrast was not computed. With `Ui:BrandColor` there is an eighth, the colour of the organisation, and its contrast is computed (§3.4).

A cowlook-owned component never uses a layer 1 colour token directly. The semantic layer is the single place where a mapping can be corrected. Where a module specification names a Fluent colour, the implementation uses the semantic token of §3.4 that maps to it.

### 3.2 Theme choice and selectors

The user chooses light, dark or follow the system (D-36; `appearance.theme` in `ui-04-settings-rules-and-view.md`; default: follow the system, cowlook's own choice). The choice is part of the per-user settings document, so it follows the user between browsers. How the stored choice reaches the first paint without a flash, how the library's own browser copy is corrected, and the interface `IThemeController` are specified in 11, section 10.2.

**Selectors.** Semantic tokens are declared on `body` and again on `body[data-theme="dark"]`, the attribute that the library sets in dark mode and removes in light mode. The dark selector is written once, in the token partials. If a library update changes the attribute, only that file changes.

**Boot partial.** `cowlook.css` is linked in the head and blocks rendering. Its boot partial paints canvas and splash from `html[data-cl-theme-pref]` with literal colours: light `#f0f0f0`, dark `#0a0a0a`, `system` through a `prefers-color-scheme` query. It also sets `color-scheme`. No inline style or script element is needed.

**One theme per page.** There is no light region inside dark chrome. The light card, its switch and the setting for a light reading pane concern the mail body only (§9.1). Regions with a theme of their own are possible later by emitting the token mixins for a class.

### 3.3 Brand ramp

The default brand is the Fluent web ramp. It is the library's default and the basis of every computed value in this document (Proposed; D-36 fixes one brand colour but not its value, see Q9 in `../plan/06-open-questions.md`).

| Step | 10 | 20 | 30 | 40 | 50 | 60 | 70 | 80 |
|---|---|---|---|---|---|---|---|---|
| Value | `#061724` | `#082338` | `#0a2e4a` | `#0c3b5e` | `#0e4775` | `#0f548c` | `#115ea3` | `#0f6cbd` |

| Step | 90 | 100 | 110 | 120 | 130 | 140 | 150 | 160 |
|---|---|---|---|---|---|---|---|---|
| Value | `#2886de` | `#479ef5` | `#62abf5` | `#77b7f7` | `#96c6fa` | `#b4d6fa` | `#cfe4fa` | `#ebf3fc` |

An installation may set one other key colour (`Ui:BrandColor`). **Today** no ramp is generated: six shades for each theme are made of the colour (§3.4), and a test measures them with fifteen hard colours.

### 3.4 Semantic colour layer

**Today, the colour of an organisation** (`Ui:BrandColor`, `BrandPalette`). The header shows the colour unchanged, with white text if that reaches 4.5:1 and black text otherwise; one of the two always does. Everything else
is mixed with black in the light theme and with white in the dark theme, in steps of 2 % and only as far as needed:

| Shade | Token | Rule |
|---|---|---|
| Fill of buttons, switches and the mark of today | `--cl-brand` | 3:1 against the surfaces of the theme. Text on it, `--cl-on-brand`, is white or black with 4.5:1, also while hovered (`--cl-brand-hover`) |
| The colour as text | `--cl-accent`, `--cl-accent-strong` | 4.5:1 on every ground of the theme, also on a hovered and a selected row |
| Selected row | `--cl-selected` | 13 % of the fill in light and 46 % in dark, and less if text, muted text or the colour for danger would not reach 4.5:1 on it |

The server writes them into a stylesheet of its own that follows `app.css` or `login.css`. So yellow stays yellow in the header, and a button on white is a darker yellow with black text.

The alias column names the Fluent token without the leading `--`. Values are tokens for the default brand.

| cowlook token | Fluent alias | Light | Dark | Use |
|---|---|---|---|---|
| `--cl-color-bg-canvas` | `colorNeutralBackground4` | `#f0f0f0` | `#0a0a0a` | Header, module rail, tab row, command-bar row |
| `--cl-color-bg-canvas-hover` | `colorNeutralBackground4Hover` | `#fafafa` | `#1f1f1f` | Hovered header and rail buttons |
| `--cl-color-bg-pane` | `colorNeutralBackground3` | `#f5f5f5` | `#141414` | Navigation pane, settings side columns, reading-pane backdrop |
| `--cl-color-bg-pane-hover` | `colorNeutralBackground3Hover` | `#ebebeb` | `#292929` | Hovered row in a pane |
| `--cl-color-bg-pane-pressed` | `colorNeutralBackground3Pressed` | `#d6d6d6` | `#0a0a0a` | Pressed row in a pane |
| `--cl-color-bg-surface` | `colorNeutralBackground1` | `#ffffff` | `#292929` | Message list, cards, command bar, search box, calendar surface |
| `--cl-color-bg-surface-alt` | `colorNeutralBackground2` | `#fafafa` | `#1f1f1f` | Group headers, column header, non-working hours |
| `--cl-color-bg-hover` | `colorNeutralBackground1Hover` | `#f5f5f5` | `#3d3d3d` | Hovered row or item on a surface |
| `--cl-color-bg-pressed` | `colorNeutralBackground1Pressed` | `#e0e0e0` | `#1f1f1f` | Pressed row or item on a surface |
| `--cl-color-bg-selected` | `colorBrandBackground2Hover` | `#cfe4fa` | `#0c3b5e` | Selected row, selected folder |
| `--cl-color-bg-selected-soft` | `colorBrandBackground2` | `#ebf3fc` | `#082338` | Drop target, visible range in the mini-month, active item tab |
| `--cl-color-bg-inverted` | `colorNeutralBackgroundInverted` | `#292929` | `#ffffff` | Toasts |
| `--cl-color-bg-disabled` | `colorNeutralBackgroundDisabled` | `#f0f0f0` | `#141414` | Disabled fields |
| `--cl-color-scrim` | `colorBackgroundOverlay` | `rgba(0,0,0,0.4)` | `rgba(0,0,0,0.5)` | Behind dialogs and drawers |
| `--cl-color-skeleton` | `colorNeutralStencil1` | `#e6e6e6` | `#575757` | Skeleton blocks |
| `--cl-color-skeleton-shine` | `colorNeutralStencil2` | `#fafafa` | `#333333` | Skeleton shimmer |
| `--cl-color-fg` | `colorNeutralForeground1` | `#242424` | `#ffffff` | Primary text |
| `--cl-color-fg-secondary` | `colorNeutralForeground2` | `#424242` | `#d6d6d6` | Command icons, secondary text |
| `--cl-color-fg-muted` | `colorNeutralForeground3` | `#616161` | `#adadad` | Preview text, timestamps, total counts |
| `--cl-color-fg-placeholder` | `colorNeutralForeground4` | `#707070` | `#999999` | Placeholders, stand-in illustrations (rule C1) |
| `--cl-color-fg-disabled` | `colorNeutralForegroundDisabled` | `#bdbdbd` | `#5c5c5c` | Disabled commands |
| `--cl-color-fg-inverted` | `colorNeutralForegroundInverted` | `#ffffff` | `#242424` | Text on toasts |
| `--cl-color-fg-on-accent` | `colorNeutralForegroundOnBrand` | `#ffffff` | `#ffffff` | Text on accent and danger fills |
| `--cl-color-accent-bg` | `colorBrandBackground` | `#0f6cbd` | `#115ea3` | Primary buttons, today marker |
| `--cl-color-accent-bg-hover` | `colorBrandBackgroundHover` | `#115ea3` | `#0f6cbd` | Hovered primary button |
| `--cl-color-accent-bg-pressed` | `colorBrandBackgroundPressed` | `#0c3b5e` | `#0c3b5e` | Pressed primary button |
| `--cl-color-accent-indicator` | `colorCompoundBrandBackground` | `#0f6cbd` | `#479ef5` | Unread bar, active module bar, selected tab line, now line |
| `--cl-color-accent-fg` | `colorBrandForeground1` | `#0f6cbd` | `#479ef5` | Unread subject and time, unread counts, at rest |
| `--cl-color-accent-fg-on-fill` | light `colorBrandForegroundLink`, dark `colorBrandForeground2Hover` | `#115ea3` | `#96c6fa` | The same text on hovered or selected rows (rule C2) |
| `--cl-color-accent-stroke` | `colorBrandStroke1` | `#0f6cbd` | `#479ef5` | Drop-target outline, active field underline |
| `--cl-color-link` | `colorBrandForegroundLink` | `#115ea3` | `#479ef5` | Links in application text |
| `--cl-color-link-hover` | `colorBrandForegroundLinkHover` | `#0f548c` | `#62abf5` | Hovered link |
| `--cl-color-stroke-control` | `colorNeutralStroke1` | `#d1d1d1` | `#666666` | Field and card borders (decorative) |
| `--cl-color-stroke-divider` | `colorNeutralStroke2` | `#e0e0e0` | `#525252` | Pane borders, dividers, hour lines |
| `--cl-color-stroke-subtle` | `colorNeutralStroke3` | `#f0f0f0` | `#3d3d3d` | Row separators, sub-slot lines |
| `--cl-color-stroke-strong` | `colorNeutralStrokeAccessible` | `#616161` | `#adadad` | Check box and radio outlines, any boundary that must reach 3:1 |
| `--cl-color-stroke-selected` | none | `transparent` | `transparent` | Optional outline of selected rows (rule C5) |
| `--cl-color-focus-outer` | `colorStrokeFocus2` | `#000000` | `#ffffff` | Focus ring |
| `--cl-color-focus-inner` | `colorStrokeFocus1` | `#ffffff` | `#000000` | Inner focus ring on coloured fills |
| `--cl-color-danger-fg` | `colorStatusDangerForeground3` | `#c50f1f` | `#eeacb2` | Error text, draft marker, high-importance mark |
| `--cl-color-danger-bg` | `colorStatusDangerBackground1` | `#fdf3f4` | `#3b0509` | Error surfaces |
| `--cl-color-danger-stroke` | `colorStatusDangerBorder1` | `#eeacb2` | `#c50f1f` | Border of error surfaces |
| `--cl-color-danger-bg-strong` | `colorStatusDangerBackground3` | `#c50f1f` | `#c50f1f` | Destructive confirm button; hover `#b10e1c`, pressed `#960b18` from the matching Fluent tokens |
| `--cl-color-warning-fg` | `colorStatusWarningForeground1` | `#bc4b09` | `#faa06b` | Warning text (rule C3) |
| `--cl-color-warning-bg` | `colorStatusWarningBackground1` | `#fff9f5` | `#4a1e04` | Warning surfaces |
| `--cl-color-warning-stroke` | `colorStatusWarningBorder1` | `#fdcfb4` | `#f7630c` | Border of warning surfaces |
| `--cl-color-success-fg` | `colorStatusSuccessForeground1` | `#0e700e` | `#54b054` | Success text (rule C3) |
| `--cl-color-success-bg` | `colorStatusSuccessBackground1` | `#f1faf1` | `#052505` | Success surfaces |
| `--cl-color-success-stroke` | `colorStatusSuccessBorder1` | `#9fd89f` | `#107c10` | Border of success surfaces |
| `--cl-color-info-bg` | `colorNeutralBackground3` | `#f5f5f5` | `#141414` | Neutral info surfaces |
| `--cl-color-info-stroke` | `colorNeutralStroke1` | `#d1d1d1` | `#666666` | Border of info surfaces |
| `--cl-color-flag` | `colorPaletteRedForeground3` | `#d13438` | `#e37d80` | Set flag icon |

Status colours follow Fluent's mapping: danger is cranberry, warning is orange, success is green; neutral information has no hue (R11 §2.8).

### 3.5 Contrast rules

Computed ratios for the default brand. Text needs 4.5:1, graphical marks and control boundaries need 3:1.

| Pair | Light | Dark |
|---|---|---|
| fg on surface | 15.5 | 14.6 |
| fg-muted on surface, hover, selected | 6.2, 5.7, 4.8 | 6.5, 4.8, 5.2 |
| fg-placeholder on surface, pane, canvas, selected | 5.0, 4.5, 4.35 (fails), 3.8 (fails) | 5.1, 6.5, 7.0, 4.1 (fails); hover 3.8 (fails) |
| accent-fg on surface, hover, selected | 5.4, 4.9, 4.1 (fails) | 5.2, 3.9 (fails), 4.2 (fails) |
| accent-fg-on-fill on hover, selected | 6.1, 5.1 | 6.1, 6.5 |
| fg-on-accent on accent-bg | 5.4 | 6.7 |
| danger-fg on surface, hover, selected | 6.1, 5.6, 4.7 | 7.7, 5.8, 6.2 |
| warning-fg on surface, selected | 5.1, 3.9 (fails) | 7.1, 5.7 |
| success-fg on surface, hover, selected | 6.3, 5.8, 4.8 | 5.3, 4.0 (fails), 4.3 (fails) |
| accent-indicator on surface, selected | 5.4, 4.1 | 5.2, 4.2 |
| flag on surface, selected | 4.9, 3.8 | 5.2, 4.2 |
| stroke-strong on surface | 6.2 | 6.5 |
| stroke-control on surface | 1.5 | 2.5 |
| bg-selected against bg-surface | 1.3 | 1.25 |
| focus-outer on surface, selected, accent-bg | 21, 16.1, 3.9 | 14.6, 11.7, 6.7 |

Rules that follow:

- **C1.** `--cl-color-fg-placeholder` is used only on surface, surface-alt and pane backgrounds, never on canvas, hovered or selected fills.
- **C2.** A row sets a private variable to `--cl-color-accent-fg` at rest and to `--cl-color-accent-fg-on-fill` when hovered or selected. Accent-coloured text in rows uses that variable (§10.5).
- **C3.** Danger text may appear on every fill. Warning and success text appear only on neutral backgrounds at rest and on their own status surfaces, never in hoverable or selectable rows.
- **C4.** A boundary that identifies a control uses `--cl-color-stroke-strong`. The control, divider and subtle strokes are decorative.
- **C5.** The selection fill alone has about 1.3:1 against the surface. Selection is therefore also exposed through `aria-selected`, and in a multi-selection through a checked check box in the leading position. `--cl-color-stroke-selected` draws a 1 px inner outline on selected rows; it is transparent by default, the accent stroke under `prefers-contrast: more` and `Highlight` in forced colours. Whether the default has to change is an open accessibility decision (§20 item 1).
- **C6.** Disabled text is exempt from contrast rules, but a disabled command keeps its accessible name and stays focusable (§8.4).

## 4. Swatch palette for calendars, categories and avatars

### 4.1 Roles

Calendars and categories share one palette of 15 keys derived from Fluent global colours (D-36; R12 §2.6). Each key has five roles. A consumer sets `data-cl-swatch="{key}"`; the token partial maps the key to five role variables, and components read only those.

| Role variable | Meaning |
|---|---|
| `--cl-swatch-bg` | Fill of an event chip or category chip |
| `--cl-swatch-bg-subtle` | Lighter fill for tentative and free events |
| `--cl-swatch-fg` | All text and icons on either fill |
| `--cl-swatch-accent` | Status bar of an event chip, colour dot (decorative) |
| `--cl-swatch-stroke` | Outlines that must reach 3:1 on neutral backgrounds: calendar check circles, swatch buttons |

### 4.2 Values

Tokens from the Fluent global ramps. Light: bg tint 40, bg-subtle tint 50, fg shade 30, accent primary. Dark: bg shade 30, bg-subtle shade 40, fg tint 40, accent and stroke tint 30. Exceptions are explained below. Menu order is the row order (R12 §2.6).

| Key | Accent (light) | Light bg | Light bg-subtle | Light fg | Light stroke | Dark bg | Dark bg-subtle | Dark fg | Dark accent and stroke |
|---|---|---|---|---|---|---|---|---|---|
| `burgundy` | `#a4262c` | `#e4afb2` | `#f0d3d4` | `#5c1519` | `#a4262c` | `#5c1519` | `#310b0d` | `#e4afb2` | `#c86c70` |
| `red` | `#d13438` | `#f1bbbc` | `#f8dadb` | `#751d1f` | `#d13438` | `#751d1f` | `#3f1011` | `#f1bbbc` | `#e37d80` |
| `orange` | `#f7630c` | `#fdcfb4` | `#fee5d7` | `#8a3707` | `#de590b` | `#8a3707` | `#4a1e04` | `#fdcfb4` | `#faa06b` |
| `yellow` | `#fde300` | `#fef7b2` | `#fffad6` | `#4c4400` | `#817400` | `#817400` | `#4c4400` | `#fffef5` | `#feee66` |
| `brown` | `#8e562e` | `#ddc3b0` | `#edded3` | `#50301a` | `#8e562e` | `#50301a` | `#2b1a0e` | `#ddc3b0` | `#bb8f6f` |
| `seafoam` | `#00cc6a` | `#a8f0cd` | `#cff7e4` | `#00723b` | `#009b51` | `#00723b` | `#003d20` | `#a8f0cd` | `#5ae0a0` |
| `green` | `#107c10` | `#9fd89f` | `#c9eac9` | `#094509` | `#107c10` | `#094509` | `#052505` | `#9fd89f` | `#54b054` |
| `teal` | `#038387` | `#9bd9db` | `#c7ebec` | `#02494c` | `#038387` | `#02494c` | `#012728` | `#9bd9db` | `#4cb4b7` |
| `cyan` | `#0099bc` | `#a4deeb` | `#cdedf4` | `#005669` | `#0099bc` | `#005669` | `#002e38` | `#a4deeb` | `#56bfd7` |
| `blue` | `#0078d4` | `#a9d3f2` | `#d0e7f8` | `#004377` | `#0078d4` | `#004377` | `#002440` | `#a9d3f2` | `#5caae5` |
| `navy` | `#0027b4` | `#a3b2e8` | `#ccd5f3` | `#001665` | `#0027b4` | `#001665` | `#000c36` | `#a3b2e8` | `#546fd2` |
| `purple` | `#5c2e91` | `#c6b1de` | `#e0d3ed` | `#341a51` | `#5c2e91` | `#341a51` | `#1c0e2b` | `#c6b1de` | `#9470bd` |
| `lilac` | `#b146c2` | `#e6bfed` | `#f2dcf5` | `#63276d` | `#b146c2` | `#63276d` | `#35153a` | `#e6bfed` | `#cf87da` |
| `magenta` | `#bf0077` | `#eca5d1` | `#f5cee6` | `#6b0043` | `#bf0077` | `#6b0043` | `#390024` | `#eca5d1` | `#d957a8` |
| `platinum` | `#69797e` | `#cdd6d8` | `#e4e9ea` | `#3b4447` | `#69797e` | `#3b4447` | `#1f2426` | `#cdd6d8` | `#a0adb2` |

Computed results for this table: text on either fill reaches at least 4.6:1 in both themes (lowest: seafoam). The stroke role reaches at least 3.1:1 on `#ffffff` and `#f5f5f5` (lowest: cyan) and at least 3.2:1 on `#292929` (lowest: navy).

Exceptions to the standard steps:

- Yellow text uses shade 40 in light and tint 60 in dark, because the standard pair reaches only 4.3:1.
- The light stroke of orange is shade 10, of yellow shade 30 and of seafoam shade 20, because their primaries fall below 3:1 on white.

Rules:

- All text on a chip uses `--cl-swatch-fg`. Secondary lines differ by weight, not by a neutral grey, which fails on most fills.
- The accent role is decorative. Show-as, calendar identity and category are always carried by a pattern, an icon or text as well (`ui-05-calendar.md`).
- A calendar without a colour from its back end or its user receives one by position in this order: blue, green, magenta, teal, orange, purple, burgundy, cyan, lilac, brown, navy, seafoam, red, platinum, yellow (Proposed).
- Burgundy and cyan have no Fluent palette alias tokens, and orange has only a status mapping (R12 §2.6). All 15 keys are therefore cowlook literals in one SCSS map.

### 4.3 Custom colours

SOGo reads and writes calendar colours as `#RRGGBBAA` and keeps mail label colours as `#rrggbb` (R12 §2.10 row 14; `../research/05-sogo-parity-and-data.md` §3), and the colour menu has one custom entry. A hex value is handled as follows (Proposed, not in the decision log).

1. Drop the alpha part.
2. If every channel is within 3 units of a palette primary, use that key.
3. Otherwise derive the five roles for both themes and set the role variables as inline custom properties (§10.4).

Light theme: bg is the base mixed with 65 % white; bg-subtle with 81 % white; accent is the base; fg is the first of base plus 44 % black, base plus 70 % black, `#242424` that reaches 4.5:1 on both fills; stroke is the first of base, base plus 10 %, 24 %, 44 %, 70 % black that reaches 3:1 on `#ffffff` and `#f5f5f5`.

Dark theme: the pair (bg, bg-subtle) is tried as base plus (44 %, 70 %), (70 %, 84 %), (84 %, 92 %) black; fg is the first of base plus 65 % white, base plus 81 % white, `#ffffff` that reaches 4.5:1 on both fills; the first pair with a passing fg wins. Accent is base plus 34 % white. Stroke is the first of accent, base plus 65 % white, base plus 81 % white that reaches 3:1 on `#292929` and `#141414`.

Mixing is linear in sRGB, as in `color-mix(in srgb, …)`. The percentages are least-squares fits of the Fluent ramp steps. A check of this rule over 20,000 random bases, run during planning, found no violation of the two contrast conditions. For the Outlook sample base `#0063cc` the rule yields the text colour `#003772`, which equals the value R12 sampled; the fill is slightly darker than Outlook's (§14).

```csharp
public readonly record struct SwatchColors(string Bg, string BgSubtle, string Fg, string Accent, string Stroke);

public static class Swatch                                      // Cowlook.Client.Core, pure and unit-tested
{
    public static IReadOnlyList<string> Keys { get; }           // the 15 keys in menu order
    public static bool TryMatch(string hex, out string key);    // step 2
    public static SwatchColors Derive(string hex, bool dark);   // step 3
}
```

### 4.4 Categories

**Today** categories are built (`ui-02-mail.md`, 8.15). Their colour is any `#RRGGBB` the person picks, with five usual ones.

Categories (after R1) use the same 15 keys plus `none`, which renders with surface-alt fill, control stroke and secondary text. A category chip is a pill 20 px high with Caption 1 text and a maximum width of 120 px. Imported label colours go through §4.3. The Microsoft category presets have no published colour values (R12 §2.6); `../architecture/13-microsoft-graph-provider.md` maps each preset name to a key (R3; dark variants to the key of their base colour, greys to platinum).

### 4.5 Avatars

**Today** `Avatar` picks one of five colours by address.

The component `Avatar` shows initials. It uses 24 Fluent persona pairs through alias tokens, so no literals are needed: background `--colorPalette{Name}Background2`, text `--colorPalette{Name}Foreground2`. The names in index order are DarkRed, Cranberry, Pumpkin, Peach, Gold, Brass, Brown, Forest, Seafoam, DarkGreen, LightTeal, Teal, Steel, Blue, RoyalBlue, Cornflower, Navy, Lavender, Purple, Grape, Lilac, Pink, Magenta, Plum. The lowest computed pair contrast is 4.6:1 in both themes. The index is the 32-bit FNV-1a hash of the lower-cased address modulo 24, so a correspondent keeps one colour everywhere. Initials are the first letters of the first and last word of the display name, or the first letter of the address. Sizes are 24, 32 and 40 px with Caption 2, Caption 1 Strong and Body 1 Strong text. Photographs are later (R11 §2.10).

## 5. Typography, spacing, shape, elevation, focus and motion

### 5.1 Font stacks

cowlook ships no font file and names no proprietary font (D-43, D-31). The library's default font tokens name a proprietary Windows font, so the base stylesheet overrides three alias tokens on `body`; custom properties inherit into the library's shadow roots (override technique documented by the library; unverified in a browser, G12).

| Token | cowlook value |
|---|---|
| `--fontFamilyBase` | `system-ui, -apple-system, BlinkMacSystemFont, "Helvetica Neue", "Noto Sans", "Liberation Sans", Roboto, sans-serif` |
| `--fontFamilyNumeric` | the same stack; times, dates and counts use `font-variant-numeric: tabular-nums` |
| `--fontFamilyMonospace` | `ui-monospace, SFMono-Regular, Menlo, "DejaVu Sans Mono", "Liberation Mono", monospace` |

`system-ui` resolves to the platform's interface font without naming it. Message bodies keep the fonts of the mail. The default font for composed mail is a generic family, never a proprietary font name (`ui-03-compose-and-identities.md`).

### 5.2 Type ramp

Sizes and weights are Fluent tokens (R11 §2.8). Components apply a style through the mixin `cl.text($style)`, which emits font size, line height and weight from the alias tokens.

| Style | Size / line height (px) | Weight | Use |
|---|---|---|---|
| `caption-2` | 10 / 14 | 400 | Initials in 24 px avatars, badge numbers |
| `caption-1` | 12 / 16 | 400 | Timestamps, counts, shortcut hints, chips |
| `caption-1-strong` | 12 / 16 | 600 | Event chip titles, menu group headers |
| `body-1` | 14 / 20 | 400 | Default interface text: folders, sender, subject, preview, menu items, fields |
| `body-1-strong` | 14 / 20 | 600 | Unread sender and subject, selected folder, group headers, primary button labels |
| `body-2` | 16 / 22 | 400 | List text in the large text size |
| `subtitle-2` | 16 / 22 | 600 | List header, subject card, product name, dialog section headings |
| `subtitle-1` | 20 / 28 | 600 | Dialog titles, calendar range title, state titles |
| `title-3` | 24 / 32 | 600 | Settings page title, sign-in title |

Larger Fluent styles are not used in R1. Text never scales with the viewport. Labels have no fixed width, because German strings are longer than English ones (§12.4).

### 5.3 Spacing

A 4 px grid with the Fluent steps. cowlook names its tokens by pixel value, because the size names of the library mean different values in its documentation (28 and 32 px for the largest steps) and in the Fluent token source (no 28 px step). Library components keep their own spacing.

| Token | `--cl-space-2` | `-4` | `-6` | `-8` | `-10` | `-12` | `-16` | `-20` | `-24` | `-32` |
|---|---|---|---|---|---|---|---|---|---|---|
| Value (px) | 2 | 4 | 6 | 8 | 10 | 12 | 16 | 20 | 24 | 32 |

Typical use: 4 between an icon and its label, 8 inside controls and between related controls, 12 for the inline padding of rows, 16 for pane and card padding, 24 between sections of a page, 32 around empty states.

### 5.4 Shape

| Fluent token | Value | Use |
|---|---|---|
| `--borderRadiusSmall` | 2 px | Unread bar ends, indicator bars |
| `--borderRadiusMedium` | 4 px | Buttons, fields, rows, event chips, toasts, focus ring |
| `--borderRadiusLarge` | 6 px | Attachment cards |
| `--borderRadiusXLarge` | 8 px | Command bar, message cards, cowlook-owned popovers and panels |
| `--borderRadiusCircular` | pill | Avatars, category chips, calendar check circles |

Library menus and dialogs keep the radius the library gives them.

### 5.5 Elevation and layers

Shadows are the Fluent tokens. In dark mode the tokens carry stronger shadows; surfaces are separated by background steps first.

| Token | Use |
|---|---|
| `--shadow2` | Hovered cards |
| `--shadow4` | Command bar, message cards in the reading pane |
| `--shadow8` | Drag ghost |
| `--shadow16` | Toasts, navigation drawer, peek cards, cowlook-owned popovers |
| `--shadow64` | Dialogs (applied by the library) |

cowlook-owned stacking uses a short scale: sticky headers inside panes 1, splitter handles 2, command bar 3, drag ghost and drop overlays 50, drawer scrim 100, drawer 101. Menus, popovers, tooltips, dialogs and toasts of the library manage their own stacking; that they appear above the drawer is unverified (G12).

### 5.6 Focus ring

- Keyboard focus only (`:focus-visible`). An outline is never removed without a replacement.
- 2 px solid `--cl-color-focus-outer`, radius 4 px. Controls draw it 1 px outside their box. Rows and cells draw it inside the box, so that scrolling containers do not clip it.
- On coloured fills (primary button, selected row, event chip) a 1 px inner ring in `--cl-color-focus-inner` is added.
- In forced colours the ring is `Highlight`, or `HighlightText` on a `Highlight` fill.
- Mixin: `cl.focus-ring($inset: false, $double: false)`.

### 5.7 Motion

Durations and curves are the Fluent tokens (R11 §2.8).

| Transition | Enter | Exit | Curve |
|---|---|---|---|
| Hover and pressed colours | 100 ms | 100 ms | `--curveEasyEase` |
| cowlook-owned popovers, peek cards | 150 ms | 100 ms | `--curveDecelerateMid` in, `--curveAccelerateMid` out |
| Toasts | 200 ms | 150 ms | the same |
| Drawer, pane collapse and expand | 250 ms | 200 ms | the same |
| Skeleton shimmer | 1.5 s loop | | linear |

List rows, tree rows and event chips do not animate when data changes. Under `prefers-reduced-motion: reduce` every transition above becomes instant and the shimmer is static. Whether library components honour the preference is unverified (G12).

## 6. Density and list metrics

Density has three modes: roomy, cozy and compact (D-36). It applies to the message list, tree rows in the navigation pane and list rows in the calendar module. It does not change menus, dialogs or the command bar. The list text size has three steps (after R1; R1 uses Medium). Both are fields of the settings document (`mail.list.density`, `mail.list.textSize`) and are set as `data-cl-density` and `data-cl-textsize` on the root element of the shell. Microsoft publishes no value for its own density default; cozy is cowlook's choice.

| Variable | Roomy | Cozy (default) | Compact |
|---|---|---|---|
| `--cl-density-row-pad` (block padding per side) | 10 | 6 | 2 |
| `--cl-density-row-inline` (inline padding) | 16 | 12 | 8 |
| `--cl-density-header-pad` (group header) | 8 | 6 | 4 |
| `--cl-density-tree-pad` (tree row) | 6 | 4 | 2 |
| `--cl-density-avatar` | 32 | 32 | 24 |
| Attachment chip row under the preview (28 px) | shown | hidden | hidden |

| Text size | `--cl-list-font` / `--cl-list-line` | Meta text |
|---|---|---|
| Small | 12 / 16 | 12 / 16 |
| Medium (default) | 14 / 20 | 12 / 16 |
| Large | 16 / 22 | 14 / 20 |

Heights follow from formulas, where *line* is `--cl-list-line`:

- message row, multi-row layout: 2 × row-pad + line × (2 + preview lines) + chip row, plus 1 px separator;
- message row, single-row layout: 2 × row-pad + line, plus 1 px separator;
- group header: 2 × header-pad + line;
- tree row: 2 × tree-pad + line.

**Today** compact shows one line for each message at any width (`ui-02`, 8.4), so its row is 33 px with the separator, whatever the lines of preview are set to. The column below is the older plan.

Resulting heights in px at medium text size, message rows without the separator:

| Row | Roomy | Cozy | Compact |
|---|---|---|---|
| Message row, multi-row, 0 / 1 / 2 preview lines | 60 / 80 / 100 | 52 / 72 / 92 | 44 / 64 / 84 |
| Message row, single-row layout | 40 | 32 | 24 |
| Group header | 36 | 32 | 28 |
| Tree row | 32 | 28 | 24 |

The cozy column equals the values measured on screenshots of the reference: single row 32 px and three-line row 72 px, each plus a 1 px line, folder row 28 px (R11, measured again by the verification pass). Which Outlook density those screenshots show is unknown (§15.1, M3); if they show the roomy mode, the table shifts by one column.

Rules:

- Rows use `min-block-size`, not a fixed height, so that enlarged text spacing does not clip (§12.4). The list component of D-33 measures real heights.
- On coarse pointers every row is at least 44 px high.
- A C# mirror, `DensityMetrics`, supplies size estimates for virtualisation and skeleton rows (11, section 10.3). Its heights include the separator. A test compares it with rendered rows (AC-08).

```csharp
public enum Density { Roomy, Cozy, Compact }
public enum ListTextSize { Small, Medium, Large }

public static class DensityMetrics                              // Cowlook.Client.Core
{
    public static int MessageRowHeight(Density d, ListTextSize s, bool singleRow, int previewLines, bool chipRow);
    public static int GroupHeaderHeight(Density d, ListTextSize s);
    public static int TreeRowHeight(Density d, ListTextSize s);
}
```

## 7. Iconography

### 7.1 Rules

- Create original cowlook SVGs. Icon names below describe a function or visual reference only (D-43).
- Sizes: 16 px for state marks inside rows and chips, 20 px for commands, menus, fields and tree rows, 24 px for the module rail and header actions, 48 px for stand-in illustrations. A 12 px chevron is allowed in dense trees.
- Regular is the default style. Filled marks a state: active module, selected folder, set flag, set pin, favourite, checked toggle button, status icons in info bars. Icons do not switch to filled on hover.
- Icons take `currentColor`. Command icons are `--cl-color-fg-secondary`. Only state marks carry a hue: flag `--cl-color-flag`, high importance `--cl-color-danger-fg`, favourite and pin `--cl-color-accent-fg`. Outlook tints individual command icons; cowlook does not in R1 (§14).
- An icon-only control has an accessible name and a tooltip. Decorative icons are hidden from assistive technology.
- Every icon is named by a member of the enum `IconKey` and resolved by the static catalogue class `CowlookIcons`, nowhere else (11, section 6.1). This keeps trimming effective (R13 §2.4) and the set auditable.

```csharp
public enum IconKey { ModuleMail, ModuleCalendar, /* … */ Reply, Flag, /* … */ }      // Cowlook.Client.Core

public static class CowlookIcons                                                       // Cowlook.UI
{
    // Icon and IconSize are the library's types. Every arm constructs its icon statically.
    public static Icon Get(IconKey key, IconSize size, bool filled = false) => (key, size, filled) switch
    {
        (IconKey.Reply, IconSize.Size20, _)    => new Icons.Regular.Size20.ArrowReply(),
        (IconKey.Flag, IconSize.Size20, false) => new Icons.Regular.Size20.Flag(),
        (IconKey.Flag, IconSize.Size20, true)  => new Icons.Filled.Size20.Flag(),
        // …
        _ => throw new ArgumentOutOfRangeException(nameof(key))
    };
}
```

### 7.2 Initial catalogue

The key is the member name of `IconKey`. The command registry (D-37) and the module specifications bind command ids to keys. Every icon name and size below was checked against the type metadata of icon package 5.1.0. Entries belong to R1 unless a tier is given.

| Key | Fluent icon | Sizes | Filled for | Used by |
|---|---|---|---|---|
| ModuleMail | Mail | 24 | active module | Module rail |
| ModuleCalendar | CalendarLtr | 24 | active module | Module rail |
| ModulePeople | People | 24 | active module | Module rail (later) |
| NavToggle | Navigation | 20 | | Show or hide the navigation pane |
| Search | Search | 20 | | Search box |
| Settings | Settings | 24, 20 | | Header, settings category General |
| Help | QuestionCircle | 24, 20 | | Header, Help tab |
| Shortcuts | Keyboard | 20 | | Shortcut overlay |
| SignOut | SignOut | 20 | | Account menu |
| More | MoreHorizontal | 20 | | Overflow, more actions |
| ChevronDown, ChevronUp, ChevronLeft, ChevronRight | same names | 20, 16, 12 | | Split buttons, tree expanders, period navigation |
| Dismiss | Dismiss | 20, 16 | | Close, remove chip, dismiss toast |
| Checkmark | Checkmark | 20, 16 | | Checked menu items |
| Add | Add | 20 | | Add item, add calendar |
| Edit | Edit | 20 | | Edit, draft tab |
| Rename | Rename | 20 | | Rename folder or calendar |
| Copy | Copy | 20 | | Copy, copy to folder |
| OpenInWindow | Open | 20 | | Open in a new window, pop out |
| Sync | ArrowSync | 20 | | Synchronise now |
| Undo, Redo | ArrowUndo, ArrowRedo | 20 | | Undo, redo |
| Info, Warning, Error, Success | Info, Warning, ErrorCircle, CheckmarkCircle | 20 | info bars, toasts | Status |
| ThemeLight | WeatherSunny | 20 | | Light theme, show a message on white |
| ThemeDark | WeatherMoon | 20 | | Dark theme, show a message on dark |
| ThemeSystem | DarkTheme | 20 | | Follow the system |
| Density | TextDensity | 20 | | Density menu |
| Filter | Filter | 20 | filter active | Filter |
| Sort | ArrowSort | 20 | | Sort |
| Select | MultiselectLtr | 20 | selection mode on | Selection mode |
| Print | Print | 20 | | Print |
| Download | ArrowDownload | 20 | | Download, download all |
| ZoomIn, ZoomOut | same names | 20 | | Zoom (after R1) |
| DragHandle | ReOrderDotsVertical | 20 | | Reorder handle |
| MoveUp, MoveDown | ArrowUp, ArrowDown | 20 | | Order of rules and calendars |
| Play | Play | 20 | | Run rule now |
| Lock | LockClosed | 16 | | Private event |
| Offline | CloudOff | 20 | | Connection lost |
| NewMail | Mail | 20 | | New mail |
| Reply, ReplyAll, Forward | ArrowReply, ArrowReplyAll, ArrowForward | 20, 16 | | Commands; state marks in the list |
| Delete | Delete | 20 | selected folder | Delete, Deleted folder, discard draft |
| Archive | Archive | 20 | selected folder | Archive, Archive folder |
| Junk | MailProhibited | 20 | | Mark as junk |
| NotJunk | MailInboxCheckmark | 20 | | Not junk |
| MoveTo | FolderArrowRight | 20 | | Move to |
| MarkRead, MarkUnread | MailRead, MailUnread | 20 | | Read state |
| MarkAllRead | MailAllRead | 20 | | Mark all as read |
| Flag | Flag | 20, 16 | flag set | Flag |
| Unflag | FlagOff | 20 | | Clear flag |
| Pin | Pin | 20, 16 | pinned | Pin |
| Unpin | PinOff | 20 | | Unpin |
| Category | Tag | 20, 16 | chips | Categorise (after R1) |
| Snooze | Clock | 20 | | Snooze (later) |
| Sweep | Broom | 20 | | Sweep (later) |
| Rules | ArrowRouting | 20 | | Rules |
| Attach | Attach | 20, 16 | | Attach file; attachment mark |
| ImportanceHigh | Important | 16 | | Importance mark |
| ImportanceLow | ArrowDown | 16 | | Importance mark |
| Mention | Mention | 16 | | Mention mark (after R1) |
| InviteMark | CalendarLtr | 16 | | Invitation mark |
| Favourite | Star | 20, 16 | favourite | Favourite toggle |
| FolderInbox | MailInbox | 20 | selected | Inbox |
| FolderDrafts | Drafts | 20 | selected | Drafts |
| FolderSent | Send | 20 | selected | Sent |
| FolderJunk | FolderProhibited | 20 | selected | Junk |
| FolderNotes | Note | 20 | selected | Notes |
| FolderTemplates | MailTemplate | 20 | selected | Templates |
| FolderOutbox | MailArrowUp | 20 | selected | Outbox |
| FolderGeneric | Folder | 20 | selected | User folders |
| FolderShared | FolderPerson | 20 | selected | Shared folders |
| FolderSearch | FolderSearch | 20 | selected | Search folders (later) |
| NewFolder | FolderAdd | 20 | | New folder |
| EmptyFolder | DeleteDismiss | 20 | | Empty folder |
| RemoteBlocked | ImageOff | 20 | | Remote content bar |
| TrackersBlocked | ShieldCheckmark | 20 | | Tracker notice |
| ViewSource | Code | 20 | | View source |
| MessageDetails | DocumentText | 20 | | Message details |
| Send | Send | 20 | primary button | Send |
| ScheduleSend | SendClock | 20 | | Schedule send (after R1) |
| SaveDraft | Save | 20 | | Save draft |
| Signature | Signature | 20 | | Signature |
| Formatting set | TextBold, TextItalic, TextUnderline, TextStrikethrough, TextBulletListLtr, TextNumberListLtr, TextIndentIncreaseLtr, TextIndentDecreaseLtr, TextAlignLeft, TextAlignCenter, TextAlignRight, TextColor, Highlight, TextFont, TextFontSize, TextClearFormatting, TextQuote, Link, Image | 20 | active format | Compose toolbar |
| Identity | Person | 20 | | Identities, settings category Accounts |
| WildcardIdentity | PersonEdit | 20 | | Typed sender address |
| NewEvent | CalendarAdd | 20 | | New event |
| Today | CalendarToday | 20 | | Today |
| ViewDay, ViewWorkWeek, ViewWeek, ViewMonth, ViewAgenda | CalendarDay, CalendarWorkWeek, CalendarWeekStart, CalendarMonth, CalendarAgenda | 20 | active view | View switch |
| ViewMultiDay | Calendar3Day | 20 | active view | Multi-day view (after R1) |
| SplitView | CalendarMultiple | 20 | on | Split view (later) |
| TimeScale | Timeline | 20 | | Time scale |
| Recurring | ArrowRepeatAll | 16 | | Recurring event |
| RecurrenceException | ArrowRepeatAllOff | 16 | | Changed occurrence |
| Reminder | Alert | 20 | | Reminder |
| ReminderSnooze | AlertSnooze | 20 | | Snooze reminder |
| Location | Location | 20, 16 | | Location |
| OnlineMeeting | Video | 20 | | Join link (after R1) |
| Attendees | People | 20 | | Attendees |
| TimeZone | GlobeClock | 20 | | Time zones |
| Accept, Tentative, Decline | CheckmarkCircle, QuestionCircle, DismissCircle | 20 | chosen response | Responses |

Stand-in illustrations use size 48 of MailInbox, Mail, CalendarLtr, Search, Folder, ArrowDownload, ErrorCircle and CloudOff (§13.1).

Add each original SVG to the catalogue with its key, sizes and intended use.

## 8. Shell

### 8.1 Regions and dimensions

Layout at 1024 px and wider, reading pane on the right:

```
+------------------------------------------------------------------------------+
| header 48      [mark] cowlook       [ search ]            (?) (gear) (avatar) |
+----+-------------------------------------------------------------------------+
|rail| tab row 32      [=] Home  View  Help                                    |
| 48 +-------------------------------------------------------------------------+
|    | command-bar row 48     ( bar 40: surface, radius 8, shadow 4 )          |
|    +---------------+-+------------------------+-+----------------------------+
|    | navigation    |s| list header 40         |s| reading pane               |
|    | pane 220      |p| message list 360       |p| rest, at least 360         |
|    | (160 to 480)  |l| (at least 280)         |l|                            |
+----+---------------+-+------------------------+-+----------------------------+
```

Values marked § are unmeasured (§15.1).

**Today** the module bar is 62 px wide with a label under each icon, and it goes to the bottom edge on phones. There is no tab row: one command bar shows the commands of the
ticked or open messages with their labels and wraps when it is full. In mail the lines between the panes can be dragged, moved with the arrow keys and reset by a double click; the sizes follow the person (`mail.layout.*`). In the
other modules the widths follow the window.

| Token or stored value | Value (px) | Note |
|---|---|---|
| `--cl-size-header` | 48 | |
| `--cl-size-rail` | 48 | Icons only |
| `--cl-size-tabrow` | 32 § | |
| `--cl-size-commandbar-row`, `--cl-size-commandbar` | 48, 40 | Row on canvas, bar on surface |
| `--cl-size-list-header`, `--cl-size-column-header` | 40, 32 | Column header only in the single-row layout |
| `--cl-size-item-tabs` | 32 | Item and draft tab strip (`ui-02-mail.md` decides its tier) |
| `--cl-size-bottom-bar` | 56 | Phone layout, after R1 |
| Mail navigation pane | default 220, 160 to 480 § | `layout.folderPane.width` |
| Message list | default 360, at least 280 § | `layout.messageList.width` |
| Reading pane | at least 360 wide; at least 200 high at the bottom | Share at the bottom: `layout.readingPane.bottomPercent` |
| Agenda pane (aside) | 320, fixed | R1.2 should; docked at the inline end from 1366 px on, otherwise a drawer (Proposed) |
| Calendar left pane | 240 in R1, collapsible; resizing from 224 to 400 after R1 | `viewState.calendar.leftPaneWidth`; content: `ui-05-calendar.md` §3.1 |
| Navigation drawer on tablet | 280 | Not resizable |

The bar heights follow the reference (header 48 px, simplified bar 40 px on screenshots). The pane defaults are cowlook's own: Microsoft documents that pane widths roam but gives no values (D-36), and the screenshots show about 200 px for the folder pane and 348 px for the list. All reference values are screenshot readings with about 10 % error (§15.1).

The shell component `AppShell` lives in `Cowlook.Client`. It composes the library's layout and app-bar components, the library's provider component for dialogs, toasts and menus, and the generic components of §10.6. The library layout switches to a single column below 768 px of its own width. cowlook sets that breakpoint to its phone threshold; if the two rules still conflict, a plain CSS grid replaces the library layout (unverified, G12).

### 8.2 Header

- Background canvas. Left block: logo mark 24 px and product name in Subtitle 2.
- Centre: search box 32 px high, surface fill, radius 4, width `clamp(240px, 36vw, 560px)`. Below 768 px it is an icon button that opens a full-width field. Search behaviour is specified in `ui-02-mail.md` and `ui-05-calendar.md`.
- Right: the agenda button (R1.2 should; `ui-05-calendar.md`), help, settings and the account button. Each is a 40 × 40 px target with a 24 px icon or a 32 px avatar.
- The account menu shows display name and primary address and offers Settings, Keyboard shortcuts, About and Sign out (**today** also light or dark, and no About). What sign-out does is defined in `../architecture/03-authentication-and-sessions.md`.
- A notification bell is later. An application launcher is omitted.
- Landmark: `banner`, containing a `search` landmark.

### 8.3 Module rail

- 48 px wide on canvas. Each item is a 48 × 48 px link with a 24 px icon and `aria-current="page"` when active.
- Active module: filled icon in `--cl-color-accent-fg` and a 3 × 24 px bar in `--cl-color-accent-indicator` at the inline start.
- Hover: canvas-hover fill inset by 4 px with radius 4.
- Labels are not shown. Tooltip and accessible name carry the module name and its shortcut.
- Arrow keys move between items (R11 §2.1). Landmark: `navigation` with a label.
- Modules: Mail, Calendar, People and Tasks. There is no settings shortcut in the rail; the header button is the single entry point.

### 8.4 Tab row and command bar

The mail and calendar command inventories are specified in `ui-02-mail.md` and `ui-05-calendar.md`; compose has its own toolbar (`ui-03-compose-and-identities.md`). This section defines the look and behaviour of the shared component `CommandBar`, which renders commands from the command registry (D-37).

Tab row:

- 32 px high on canvas. The navigation toggle comes first, then the tabs. R1 has Home, View and Help; a File tab is not built (§14). The Help tab holds Help, Keyboard shortcuts and About.
- The row is a `tablist`. The selected tab has a 2 px line in `--cl-color-accent-indicator` and Body 1 Strong text. Selecting a tab replaces the content of the bar.

Command bar:

- The bar is 40 px high inside a 48 px row, with 8 px inline margin and 4 px inner padding.
- Commands are 32 px high and at least 32 px wide, with a 20 px icon and a Body 1 label. Groups are separated by a 1 × 24 px divider.
- The first command of Home is the primary command of the module as an accent split button.
- Each command has a label mode: always, automatic or never (R11 §2.2). Customisation by the user is later.
- Fitting, re-evaluated when the bar's width changes. Measurement runs in a small script module that calls .NET only when the result changes:
  1. All labels are shown.
  2. Automatic labels are removed, lowest priority first.
  3. Commands move into the overflow menu, lowest priority first. The primary command and the overflow button never move.
  4. The overflow menu lists moved commands under their group names.
- A command that is unavailable for the current selection stays visible with `aria-disabled="true"` and remains focusable, so that it can be discovered (R11 §2.2).
- The bar is a `toolbar` with labelled groups and one tab stop. Left and Right move, Home and End jump, Alt+Down opens split and menu buttons. Up and Down move between tab row and bar.
- Below 1024 px all automatic labels are hidden from the start. On phones the bar is replaced (§8.7).

### 8.5 Pane host and splitters

**Today** the lines are in mail only, between folders and list and between list and message: 160 to 480 px, 260 to 900 px, and 140 to 1,400 px in height with the pane below, never more than three quarters of the window. They are dragged, moved by 20 px with the arrow keys
and reset by a double click. There are no presets yet, so point 4 is open.

`PaneHost` is a cowlook-owned CSS grid with `PaneSplitter` handles. The library's splitter is not used, because it is documented as not accessible (D-73).

Reading-pane positions are right (default), bottom and hidden (`ui-02-mail.md`). With the pane at the bottom the list keeps its stored height share, default 50 %, with at least 160 px for the list and 200 px for the pane.

Splitter behaviour:

1. At rest a splitter is a 1 px line in `--cl-color-stroke-divider` with an 8 px wide hit area. On hover and focus it shows a 3 px line in `--cl-color-accent-indicator` and a resize cursor.
2. **Pointer.** Dragging runs in a script module with pointer capture. The module updates one CSS variable on the pane host per frame and calls .NET once at the end. Double-click restores the default size.
3. **Keyboard.** The handle is a focusable `separator` with `aria-orientation`, `aria-valuenow`, `aria-valuemin`, `aria-valuemax` in pixels, `aria-controls` and a label such as "Resize folder pane". Arrow keys change the size by 16 px, Home and End set minimum and maximum, Enter collapses or restores.
4. **Without dragging.** A context menu on the handle (right click, Shift+F10, long press) and the View tab offer Narrow, Default and Wide, plus Collapse. The presets are 180, 220 and 300 px for the mail navigation pane, 300, 360 and 480 px for the message list, and 224, 240 and 320 px for the calendar's left pane. This is the single-pointer alternative required by D-44; the arrow keys alone would not satisfy WCAG 2.5.7. The choice of presets is Proposed.
5. **Persistence.** The size is written to the settings document, debounced (11, section 5.5). If the write fails, the size stays for the session and a later change tries again; no error is shown.
6. **Collapse.** The navigation toggle collapses the navigation pane to zero width and marks it `inert`. The state is stored per module (`layout.folderPane.visible` in mail, `viewState.calendar.leftPaneVisible` in the calendar).

When the window shrinks inside a layout class, panes give way in a fixed order: the reading pane to its minimum, the list to its minimum, the navigation pane to its minimum, the navigation pane collapsed automatically, the reading pane switched to fill mode. Automatic changes are not stored. Stored sizes return when the space does.

### 8.6 Breakpoints and collapse rules

Outlook's own breakpoints are not documented (R11 §2.1). cowlook uses Fluent's size classes as proposed there. The library offers two other threshold sets, a body attribute at 600, 960, 1280 and 1920 px and the layout breakpoint at 768 px; cowlook does not use them for shell decisions.

**Today** three classes exist: from 1024 px both panes beside the folders; from 768 to 1023 px the folders in a drawer; below 768 px one pane at a time. They are media queries.

| Layout mode | Viewport width | Module rail | Navigation pane | List and reading pane | Command bar |
|---|---|---|---|---|---|
| `Wide` | 1366 px and more | left | docked, resizable | as set by the user | labels as space permits |
| `Desktop` | 1024 to 1365 | left | docked; starts collapsed below 1200 px until the user toggles it | as set; fill mode when the minimum widths do not fit | labels as space permits |
| `TabletWide` | 768 to 1023 | left | overlay drawer with scrim; closes on selection, Esc or outside click | two panes: list 320, reading pane rest; bottom position only above 600 px height | icons and overflow |
| `TabletNarrow` | 640 to 767 | left | overlay drawer | one pane at a time: the list, then the message with a Back button | icons and overflow |
| `Phone` (required for mail) | below 640 | none | full-height drawer, at most 320 wide | one pane at a time | replaced, see §8.7 |

Rules:

- The thresholds exist once as SCSS variables and once in `LayoutStore` (11, section 7.5). A script module listens to media-query changes and calls .NET only when the mode changes; no .NET handler runs on resize events.
- Decisions that change the element structure (drawer instead of pane, one pane instead of two) are taken in C# from the mode. Purely visual adaptations use media or container queries.
- Thresholds are CSS pixels, so browser zoom moves the application through the same classes. At 200 % zoom a 1366 px window shows the tablet layout.
- In the drawer state focus moves into the drawer when it opens and returns to the toggle when it closes. Content behind the scrim is `inert`.

### 8.7 Phone layout (R1.0 required)

The frame for reading and answering mail from 360 px on (D-120). The screens are in `ui-02-mail.md` 3.4.

- **Today** the header, the command bar and the module bar of the wide layout stay, narrower; there is no round button and no long press.
- One pane at a time: folder drawer, list, message, compose. No splitters, no reading-pane positions, no density.
- The header is 48 px high and changes with the screen: toggle or Back, title, up to three actions, More. It replaces tab row and command bar; there is no bottom bar in R1.0, because Mail is the only module on a phone. The calendar follows after R1 and brings the bottom bar (56 px).
- "New mail" is a round button of 56 px at the bottom end of the list.
- Every target is at least 44 × 44 px. Dialogs are full screen. A long press starts the selection.
- Safe areas of the device and the keyboard on the screen are respected through CSS environment values (unverified, G12).

### 8.8 Start-up, connection and fatal states

| State | Presentation |
|---|---|
| Start-up | Splash from the boot partial: logo mark 48 px and a 2 px progress bar on canvas. The bar is determinate if the framework exposes load progress to CSS in this hosting model, otherwise indeterminate (unverified, G12). The text "Loading" is present for assistive technology. |
| Start-up failure | The splash is replaced by a centred message with a Reload button, styled by the boot partial without any token. |
| Sign-in page | Server-rendered (D-30). It uses only the boot partial and plain HTML controls, so it works before WebAssembly loads: a centred card 360 px wide with logo mark, Title 3 heading, fields, primary button and an error info bar. Its flow is specified in `../architecture/03-authentication-and-sessions.md`. |
| Unhandled error in one pane | The pane's error boundary shows the error state of §11.6. Other panes keep working. |
| Unhandled error in the application | A fixed bar at the bottom with the danger surface, the text of the error and Reload. |
| **Today** | A lost connection is a word in the header. A session that ended leads to `/signed-out` with the reason, without a layer over the shell |
| Connection lost | After 5 seconds a warning info bar under the command bar: "Connection lost. Reconnecting…" with Retry now. It disappears on reconnect. States and allowed actions: 11, section 12.4. |
| Session ended | An opaque layer in the canvas colour over the whole shell with a centred card as on the sign-in page: the reason, "Sign in again" and, while unsaved work is kept, the note that the text is still there. Behaviour: 11, section 12.4. |
| New version on the server | An info bar under the command bar with Reload. It is never forced while unsaved work exists (11, section 12.5). |

## 9. Dark mode by region, forced colours, contrast preference and print

### 9.1 Dark mode by region

All values follow from §3.4. Which token a region uses in the dark theme is unmeasured (§15.1).

| Region | Token | Light | Dark |
|---|---|---|---|
| Header, module rail, tab row, command-bar row | bg-canvas | `#f0f0f0` | `#0a0a0a` |
| Command bar, search box, message list, list header, message cards, calendar surface in working hours | bg-surface | `#ffffff` | `#292929` |
| Navigation pane, settings side columns, reading-pane backdrop | bg-pane | `#f5f5f5` | `#141414` |
| Group headers, column header, non-working hours | bg-surface-alt | `#fafafa` | `#1f1f1f` |
| Selected row or folder | bg-selected | `#cfe4fa` | `#0c3b5e` |
| Unread bar, unread subject | accent-indicator, accent-fg | `#0f6cbd` | `#479ef5` |
| Dividers, row separators | stroke-divider, stroke-subtle | `#e0e0e0`, `#f0f0f0` | `#525252`, `#3d3d3d` |
| Toasts | bg-inverted | `#292929` | `#ffffff` |
| Menus, dialogs, fields, buttons | library components | follow the library theme | follow the library theme |
| Mail body without colours of its own | literal in the frame | `#ffffff` | `#292929`, text `#ffffff` |
| Mail body with colours: light card | literal in the frame | `#ffffff` | `#ffffff` |

Mail body (D-113). The body is rendered in a sandboxed frame (D-45), a separate document that tokens do not reach. Its reset stylesheet contains the two canvas values as literals. In the dark theme a message without colours of its own is shown on `#292929`; every other message is a light card with radius 8 and 16 px inner margin, so that the white area ends inside the dark message card and does not touch its edges. A switch per message changes the canvas. The setting `appearance.lightReadingPane` shows all bodies on white. After R1.0 the server may map colours against `#292929` (D-78; `../architecture/10-security.md`, section 5).

Compose. The editor canvas follows the same rule. Colours produced for dark display are never sent (D-34). What the editing engine emits in dark mode is open (G11).

Native controls and scrollbars. `color-scheme` is set on `html` in the boot partial and on `body` according to the effective theme. Panes use thin scrollbars coloured with `--cl-color-fg-placeholder` on a transparent track.

### 9.2 Forced colours

The library has no high-contrast theme. Its web components carry their own forced-colours rules (R13 §2.3). cowlook-owned components add the following, through the mixin `cl.forced-colors`. The techniques rest on the CSS Color Adjustment specification as recalled; unverified in browsers (G12).

| Element | Rule |
|---|---|
| Panes and cards separated only by fill or shadow | They carry a 1 px transparent border, which forced colours makes visible |
| Text, icons | `CanvasText`; icons use `currentColor` |
| Selected row, folder or event | `Highlight` fill with `HighlightText`, `forced-color-adjust: none` on the row |
| Hovered row | 1 px `Highlight` outline, no fill |
| Focus | 2 px outline in `Highlight`, or `HighlightText` on a `Highlight` fill |
| Unread | Bar drawn as a border in `Highlight`; the weight stays |
| Disabled | `GrayText` |
| Links | `LinkText` |
| Colour dots of calendars and categories | Keep their colour with `forced-color-adjust: none`; the name is always present as text |
| Event chips | `Canvas` fill, 1 px `CanvasText` border; busy, tentative and free differ by a solid, hatched or hollow bar |
| Lines, hatching and bars drawn with gradients or shadows | Forced colours removes them; such elements use `forced-color-adjust: none` with system colours or a border-based fallback |
| Toasts and cowlook-owned popovers | 1 px `CanvasText` border, because shadows are removed |
| Skeletons | `GrayText` outline blocks |

### 9.3 Contrast preference (after R1)

Under `prefers-contrast: more`: the divider stroke takes the value of the strong stroke, the subtle stroke takes the value of the control stroke, muted text takes the value of secondary text, placeholder text takes the value of muted text, and `--cl-color-stroke-selected` takes the accent stroke.

### 9.4 Print

Printable views (message, calendar) render into a dedicated print container with its own stylesheet, which uses literal light colours and no theme token. Printing from dark mode therefore produces light output. The print flows are specified in `ui-02-mail.md` and `ui-05-calendar.md`.

## 10. Styling rules for implementers

### 10.1 Files and build

Styles are SCSS; the build is described in 11, section 10.4.

```
Cowlook.UI/Styles/
  _index.scss            forwards abstracts only; emits no CSS
  abstracts/             _breakpoints, _mixins (text, focus-ring, truncate, forced-colors,
                         reduced-motion, coarse-pointer), _functions, _swatch-map
  tokens/                _color, _swatch, _avatar, _space, _density, _shell, _layers
  base/                  _boot (splash, sign-in, fatal error; literals only), _reset,
                         _library-overrides (font tokens, ::part rules), _forced-colors,
                         _contrast, _print, _utilities
  cowlook.scss           entry point: tokens and base, compiled to one global stylesheet
```

- `cowlook.css` is linked in the host document after the library's stylesheet.
- A component's styles live next to it as `Name.razor.scss`. They reach the abstracts through `@use "cowlook" as cl;`. The abstracts emit no CSS, so nothing is duplicated.
- Only `tokens/` and `base/_boot.scss` may contain literal colours. Only `tokens/` may contain the dark selector.

### 10.2 Naming

The prefix rules are in 11, section 3.4: everything that ends up in the document carries `cl`, C# types do not. The schemes below fill them in.

| Thing | Rule | Example |
|---|---|---|
| Semantic custom property | `--cl-{category}-{role}[-{variant}][-{state}]`, kebab-case. Categories: `color`, `swatch`, `space`, `density`, `list`, `size` | `--cl-color-bg-pane-hover` |
| Component custom property | `--cl-{component}-{name}` | `--cl-msgrow-preview-lines` |
| Fluent alias token | Kept as delivered, never renamed or wrapped | `--borderRadiusMedium` |
| SCSS variable | `$cl-…`, only for compile-time values such as breakpoints and maps | `$cl-bp-desktop` |
| Class | `cl-{block}`, `cl-{block}__{element}`, `cl-{block}--{modifier}` | `cl-msgrow__subject` |
| State | ARIA or data attributes instead of modifier classes where one exists | `[aria-selected="true"]`, `[data-unread]` |
| Data attribute of cowlook | `data-cl-{name}`; the list is in 11, section 3.4 | `data-cl-density` |
| Component and service | No prefix | `PaneHost`, `IToastService` |
| Test hook | `data-testid`, never a class | `data-testid="msgrow"` |

### 10.3 CSS isolation

- Every cowlook-owned component uses an isolated style file. This is the default.
- Global CSS is limited to the entry stylesheet: tokens, boot, reset, library overrides, forced-colours and contrast rules, print and a few utilities.
- `::deep` is allowed in two cases: a wrapper in `Cowlook.UI` styles the host element of the library component it wraps, and a generic component in `Cowlook.UI` styles markup that a `RenderFragment` renders into it. Whether `::deep` reaches library child components as expected is unverified (G12).
- Internals of library web components sit in shadow roots. They are changed only through alias tokens and `::part()` selectors in `_library-overrides.scss`, never from a feature component.
- If the look required on a hot path cannot be reached through tokens and parts, the element is rendered as plain HTML instead (D-32).

### 10.4 Inline styles and the content security policy

The application's content security policy has to allow inline styles, because the component library renders `style` attributes in about a hundred components and creates style elements at run time (`../research/15-security-privacy-email-rendering.md` §2.6; D-49). Script cannot be injected through styles, but markup injection could then restyle the interface. cowlook-owned code therefore follows these rules:

1. A `style` attribute written by a cowlook component contains only custom-property declarations, for example `style="--cl-pane-nav:220px"`. Static styling belongs in the style file.
2. Values are numbers with units, validated `#rrggbb` colours, or members of a fixed set. Text that comes from users, senders or servers is never concatenated into a style value. Colours from back ends pass `Swatch` first.
3. cowlook code never creates style elements and never assigns CSS text from data.
4. Palette keys are applied as data attributes, not as inline colours.

These rules keep a later tightening possible, in which style elements are limited to the application's own files while style attributes stay allowed. Whether the library works under that split is unverified (G12). The policy itself is owned by `../architecture/10-security.md`.

### 10.5 How a component consumes tokens

```scss
// Cowlook.UI.Mail/MessageList/MessageRow.razor.scss
@use "cowlook" as cl;

.cl-msgrow {
  --cl-msgrow-accent: var(--cl-color-accent-fg);                    // rule C2
  min-block-size: calc(2 * var(--cl-density-row-pad) + 1px
                  + var(--cl-list-line) * (2 + var(--cl-msgrow-preview-lines)));
  padding: var(--cl-density-row-pad) var(--cl-density-row-inline);
  border-inline-start: 3px solid transparent;                       // unread bar; survives forced colours
  border-block-end: 1px solid var(--cl-color-stroke-subtle);
  background: var(--cl-color-bg-surface);
  color: var(--cl-color-fg);
  box-shadow: inset 0 0 0 1px var(--cl-color-stroke-selected);      // rule C5
  @include cl.text(body-1);
  @include cl.focus-ring($inset: true, $double: true);

  &:hover { background: var(--cl-color-bg-hover); --cl-msgrow-accent: var(--cl-color-accent-fg-on-fill); }
  &[aria-selected="true"] { background: var(--cl-color-bg-selected); --cl-msgrow-accent: var(--cl-color-accent-fg-on-fill); }
  &[data-unread] { border-inline-start-color: var(--cl-color-accent-indicator); }
  &[data-unread] &__subject { color: var(--cl-msgrow-accent); @include cl.text(body-1-strong); }
  &__preview { color: var(--cl-color-fg-muted); }

  @include cl.forced-colors {
    &[aria-selected="true"] { background: Highlight; color: HighlightText; forced-color-adjust: none; }
  }
}
```

The example shows the rules: semantic tokens for colour and density, alias tokens only through mixins, logical properties, no theme condition, state through attributes, forced colours through the mixin.

### 10.6 Components and services that implement this document

Names, projects and contracts are in 11, sections 7.2 to 7.5.

| Name | Look and rules here |
|---|---|
| `AppShell`, `ModuleRail`, `PaneHost`, `PaneSplitter`, `LayoutStore` | §8 |
| `CommandBar`, `CommandMenu` | §8.4, §11.2 |
| `IThemeController` | §3.2 |
| `Avatar`, `Swatch`, `IconKey`, `CowlookIcons` | §4, §7 |
| `DensityMetrics` | §6 |
| `IDialogHost` | §11.3 |
| `ToastHost`, `IToastService` | §11.4 |
| `InfoBar`, `EmptyState`, `ErrorState`, `SkeletonBlock` | §11.5, §11.6 |
| `IFocusService`, `IAnnouncer` | §12 |

### 10.7 Automated checks

The rules of this section are enforced by the build and by tests: AC-02, AC-06, AC-08 and AC-10 in §16.

## 11. Standard patterns

### 11.1 Buttons and split buttons

| Kind | Look | Use |
|---|---|---|
| Primary | Accent fill, on-accent text | One per surface: the main action |
| Secondary | Surface fill, control stroke | Other actions in dialogs and forms |
| Subtle | Transparent, hover fill | Toolbars, icon-only actions, rows |
| Destructive | `--cl-color-danger-bg-strong` fill, on-accent text | Only as the confirming action of an irreversible operation |

- Heights: 32 px by default, 24 px in dense inline places, 40 px on coarse pointers and on the sign-in page.
- A button that starts a request shows a spinner in place of its icon and is disabled until the response arrives. The label does not change width.
- A split button is two buttons in one group: the action and a menu part at least 24 px wide (32 px on coarse pointers), separated by a 1 px divider. The menu part has `aria-haspopup="menu"` and `aria-expanded`. Alt+Down opens the menu from either part (R11 §2.9).
- Toggle buttons expose `aria-pressed` and use the filled icon when on.

### 11.2 Menus and context menus

**Today** there is one component, `Menu`, and `ContextMenu` for the pointer. The list lies in the top layer of the browser, above every pane and dialog, beside its button and always inside the window; if there is no room below it opens upwards and
scrolls when it is too long. Up, Down, Home, End and the first letter of an entry move, Esc closes, and the focus goes back to where it was. In a list of choices the present one gets the focus, in a list of commands the first.
There are no submenus, group headers or shortcut hints.

- Menus are library components: items 32 px high, 20 px icon column, optional group headers, dividers, a check column for checkbox and radio items, and a shortcut hint at the end in Caption 1 and muted text.
- Width is 160 to 320 px; longer labels truncate with a tooltip. Submenus go two levels deep at most.
- Menu content comes from the command registry. A command has the same icon and label on every surface.
- Unavailable commands are shown disabled in the command bar overflow. In context menus a command that can never apply to the target is left out.
- A context menu opens on right click, Shift+F10, the Menu key and a long press of 500 ms. It opens at the pointer, or at the focused element when opened by keyboard. Focus returns to the element that had it.

### 11.3 Dialogs and drawers

| Size | Width × height | Use |
|---|---|---|
| Small | 400 px | Confirmations, message boxes |
| Medium | 600 px | Forms |
| Large | min(1120 px, viewport − 48) × min(760 px, viewport − 48), provisional | Settings |
| Full screen | viewport | Every dialog below 640 px |

- Modal dialogs have a scrim, trap focus, are labelled by their title (Subtitle 1) and return focus to the opener.
- Esc closes. With unsaved changes it asks first: Save (where the form can be saved as it is), Discard, Keep editing. The compose surface is not a dialog: Esc saves the draft and closes it (`ui-03-compose-and-identities.md`).
- Actions sit at the bottom end, the primary action first and Cancel last.
- A dialog does not open another dialog (R13 §2.2). A sub-editor is a drawer at the inline end (320, 480 or 640 px wide) or an in-place panel. The only allowed stack is a confirmation box over a dialog.
- A confirmation names the object and the consequence and labels its button with the verb, for example "Delete folder", not "OK".

### 11.4 Toasts with undo

Toasts confirm an action the user just took. They use the library's toast service behind `IToastService`.

**Today** sending and new mail have toasts, in one place at the bottom start (`.cl-notice-area`). Undo of an action on messages is a button in the command bar and Ctrl+Z, and covers the last action. A write that failed is said in the status line for screen
readers and shown by the list returning to what the server has.

- **Place.** Bottom start of the main content region, 16 px from its edges, over the message list in Mail. If the library cannot follow the pane edge, the fallback is the bottom start of the viewport after the module rail. At most three are visible, the newest at the bottom.
- **Look.** Inverted fill and text, radius 4, shadow 16, width 288 to 400 px. Content: a 20 px icon, one line of text, at most one action as an outlined button, and a dismiss button.
- **Lifetime.** 7 seconds, the library default; 10 seconds with an action. With `accessibility.extendTimeouts` a toast with an action stays until dismissed. The timer pauses while the pointer is over the toast, while focus is inside it and while the window is in the background. A toast that reports a failure which needs a decision stays until dismissed.
- **Undo.** Delete, move, archive, flag changes in bulk and similar reversible actions show "Archived" with Undo (R11 §2.4). Ctrl+Z outside editable fields undoes the newest action that can still be undone, also after its toast has gone (11, section 12.3). The toast region is part of the region cycle while a toast is shown (§12.1).
- **Undo send.** The toast lives for the user's undo-send interval and shows the remaining time as a progress bar (`ui-03-compose-and-identities.md`).
- **Announcement.** Toasts are announced politely; failures are announced assertively. The announced text names the action and mentions that Undo is available.
- **Rollback.** When the server rejects an optimistic change (D-18), the interface restores the previous state and shows a failure toast that names the action, with Retry where a retry makes sense.

### 11.5 Info bars

Info bars report a state of a pane or of the application that lasts until the cause is gone or the user acts. They wrap the library's message bar in `InfoBar`.

- Intents: information (neutral), success, warning, error. Each has an icon, so the intent does not depend on colour.
- Place: at the top of the region they concern. Application-level bars sit under the command bar across the full width. Message-level bars sit under the message header (`ui-02-mail.md`).
- Content: icon, one sentence, at most two actions as small buttons or links, an optional dismiss button. Text wraps; nothing truncates.
- They do not close by timer. At most three bars are visible per region, ordered error, warning, information; further bars collapse into "+N more".
- Information and success use `role="status"`. Errors and warnings that need attention use `role="alert"`.

### 11.6 Empty, loading, error and stale states

| State | Presentation | Rules |
|---|---|---|
| Empty | `EmptyState`: centred illustration slot of 120 × 120 px, a title in Subtitle 1, optional text in Body 1 and muted colour, an optional action | Own wording (§13). The text says why the region is empty: empty folder, no search results, nothing selected |
| Loading, first load | `SkeletonBlock`s that mirror the final layout; row heights from `DensityMetrics` | Nothing is shown for the first 150 ms. The region has `aria-busy="true"` and a hidden "Loading" text. No spinner fills a pane |
| Loading, inline | A spinner inside the button or field that waits | |
| Stale: cached data shown during a refresh | Content stays. An indeterminate 2 px line at the top of the pane, or the status line at the bottom of the message list (R11 §2.4) | No skeleton replaces loaded content |
| Error in a region | `ErrorState`: error icon, a title, the text for the problem code (11, section 11), a Details expander with the trace id, a Try again button | Never a blank pane. One failing pane does not hide the others |
| Error in a field | Text under the field in `--cl-color-danger-fg` with an icon, linked by `aria-describedby`; the field has `aria-invalid` | Shown after the first submit or when the field loses focus, not while typing |
| Not available for this account | The entry is hidden when a capability flag says the account cannot do it (D-14). A page that would be empty for that reason explains it in an empty state | |

Skeleton blocks use `--cl-color-skeleton` with the shimmer of §5.7. On hot paths they are plain elements, elsewhere the library's skeleton.

### 11.7 Other shared elements

- **Tooltips.** Label plus shortcut, for example "Delete (Del)". They appear on hover and on keyboard focus, can be dismissed with Esc and stay while the pointer is over them.
- **Hover actions.** Actions that appear on hover also appear when the row has keyboard focus and are in the context menu.
- **Counts.** An unread count is Body 1 Strong in accent colour; a total count is Body 1 in muted colour (R11 §2.3).
- **Drag feedback.** The drag ghost is a compact card with a count badge and shadow 8. A valid target shows the soft selection fill with a 1 px accent outline. An invalid target shows the not-allowed cursor. A collapsed tree node expands after hovering 800 ms. Every drag has a command alternative such as "Move to" (D-44).

## 12. Keyboard, focus and accessibility

### 12.1 Focus model

- **Regions.** A region shortcut moves in this order: header with search, module rail, navigation pane, tab row and command bar, list or calendar surface, reading pane, agenda pane while it is open, and the toast region while a toast is visible. This is the order Microsoft documents for Outlook on the web (banner, navigation pane, toolbar, message list); new Outlook for Windows differs. Tab follows the document order, in which the command bar comes before the navigation pane. A module may divide the navigation pane or the main region into several stops (`ui-05-calendar.md` §16.1). Each region remembers its last focused element.
- **One tab stop per composite.** Toolbars, tab lists, trees, lists, grids and menus are entered with Tab and navigated with arrow keys. Small composites use a roving `tabindex`. Composites over virtualised content keep focus on the container and point to the active item with `aria-activedescendant`, because the active element may leave the DOM.
- **Moves of focus.** Opening and closing dialogs, deleting the focused item and switching modules follow 11, section 14.1. After a module switch the document title changes and the module name is announced.
- **Skip link.** The first tab stop of the page is "Skip to content".
- **Not obscured.** Scrolling containers reserve the height of their sticky headers as scroll padding, so a focused row is never hidden completely.

### 12.2 Shared keys

Two shortcut schemes exist (R11 §2.9): the web scheme with single letters, which is the default because a browser tab cannot own several Ctrl combinations, and the Outlook scheme. Shortcuts can also be switched off. The scheme is a field of the settings document (`ui-04-settings-rules-and-view.md`). Module shortcuts are defined in the module specifications. The keys below are the same everywhere.

| Key | Action |
|---|---|
| Tab, Shift+Tab | Next or previous tab stop |
| Arrow keys, Home, End, typed characters | Move inside a composite; type-ahead with a 500 ms buffer |
| Ctrl+F6, Ctrl+Shift+F6 | Next or previous region, in both schemes |
| F6, Shift+F6 | The same in the Outlook scheme, where the browser delivers the key (unverified, G12) |
| Enter | Open or activate |
| Space | Toggle or select |
| Esc | Close one layer: tooltip, then menu or popover, then inline editor, then dialog or drawer, then the compose surface (the draft is kept), then search; otherwise clear a multi-selection |
| Shift+F10, Menu key | Context menu |
| Alt+Down | Open a split button, menu button or combo box |
| F2 | Rename in place where renaming is allowed |
| Delete | Delete the selection |
| Ctrl+Z | Undo of the newest action that can be undone, outside editable fields (§11.4) |
| ? | Shortcut overlay, generated from the command registry |
| Ctrl+Alt+1, Ctrl+Alt+2 | Mail, Calendar in the web scheme. The Outlook scheme's Ctrl+1 and Ctrl+2 are normally taken by the browser |
| Alt+Q (web), Ctrl+E (Outlook) | Focus the search box |

Rules:

- Single-letter shortcuts do not fire while focus is in an editable element, or while a menu or dialog is open.
- cowlook never blocks a key that the browser reserves.
- The off setting together with the choice of scheme satisfies WCAG 2.1.4.
- A shortcut is shown in the tooltip and the menu item of its command.

### 12.3 Roles

Roles and keyboard models of the shell parts and main widgets are in 11, section 14.3. The module specifications state the accessible name of every item type.

### 12.4 Requirements

The target is WCAG 2.2 AA for cowlook-owned components (D-44). Library components are used as delivered, except those that 11, section 7.2, replaces.

| Topic | Requirement |
|---|---|
| Text contrast | 4.5:1; 3:1 for text of at least 24 px, or 18.66 px in bold. The rules of §3.5 apply |
| Non-text contrast | 3:1 for control boundaries, state marks, meaningful icons and the focus ring |
| Colour | Never the only carrier of a state or an identity |
| Target size | At least 24 × 24 CSS px everywhere; 32 × 32 px by default for icon buttons; 44 × 44 px under `pointer: coarse` |
| Dragging | Every drag has a single-pointer alternative without dragging (WCAG 2.5.7; a keyboard path alone is not enough) and a keyboard path |
| Zoom and reflow | Usable at 200 % zoom on a 1366 px window. Test responsive mail from 360 CSS px and separately verify reflow at 320 CSS px (WCAG 1.4.10) |
| Text spacing | Rows grow with their content (§6); no container clips text when line height and spacing are enlarged |
| Motion | `prefers-reduced-motion` is honoured (§5.7) |
| Hover and focus content | Tooltips and hover actions are dismissible, hoverable and persistent |
| Timing | Toast timers pause on hover and focus (§11.4) |
| Announcements | One polite and one assertive live region exist at application level, owned by `IAnnouncer`. Components do not create their own |
| Language | `lang` on `html` comes from the interface culture. Library strings are localised through the library's localiser hook with cowlook resources |
| Localisation readiness | No text in images, no fixed label widths, room for strings 40 % longer than English, dates and numbers from the culture, logical properties instead of left and right |

Verification uses keyboard-only test paths, an automated accessibility scan in the end-to-end suite, and manual checks with a screen reader on the message list and the calendar surface. The tools are chosen in `../plan/04-test-strategy.md`.

## 13. Branding

### 13.1 Placeholders

| Asset | Placeholder until a design exists | Form | Where |
|---|---|---|---|
| Product name | "cowlook", a working name (Q24) | One string, replaceable per installation (`Ui:ProductName`) | Header, document title, sign-in page, About |
| Logo mark | A lower-case "c" in a rounded square with accent fill | SVG at 24 and 48 px; favicon as SVG and ICO at 16 and 32 px; touch icon 180 px; replaceable through `Ui:BrandingDirectory` (**today** in the header and on the pages without a session; the icons stay) | Header, splash, sign-in page |
| Illustrations: empty folder, nothing selected, no results, drop zone, empty calendar, error, offline | An original line icon at 48 px in `--cl-color-fg-placeholder` | Later: own single-colour line drawings as inline SVG using `currentColor`, in a 120 × 120 px box | `EmptyState`, `ErrorState`, drop overlay |
| Sounds | None in R1 | | |
| Wording | Own texts in resource files; generic mail vocabulary such as Inbox, Drafts, Reply and Forward is free to use (R11 §2.11) | | Everywhere |

The About dialog states that cowlook is not affiliated with or endorsed by Microsoft and lists the open-source components with their licences.

### 13.2 Things that must not be used

- The names Outlook, Microsoft 365, Office, Copilot and other Microsoft product or feature names, in the product name, the interface, asset names or the domain. A truthful statement of compatibility in documentation is allowed.
- Microsoft logos, product icons and the application launcher.
- Proprietary Microsoft fonts: no font files, no web-font links, no such name in a font stack or as a default for composed mail.
- Microsoft illustrations, theme images, empty-state art, onboarding art, sounds and emoji artwork.
- Microsoft help texts, tips and marketing texts in their original wording. Screenshots of Outlook in documentation or marketing.
- Third-party icon artwork. Icon fonts tied to Microsoft services.
- Code or assets from the copyleft reference projects (D-52).

Open design conventions may inform layout and behaviour. Use original visual assets throughout (Q9).

## 14. Deliberate deviations from the reference

1. Own name, logo, wording and illustrations (D-43).
2. Generic system font stack; the reference names its own font.
3. Command icons are single-colour; the reference tints individual icons.
4. No File tab, no application launcher, no Microsoft service modules; the Help tab is reduced to three commands.
5. Only the simplified single-row command bar (D-43).
6. One brand colour per installation; no accent colour chosen by the user, no theme gallery and no theme images (D-36).
7. Accent text switches to a darker or lighter step on hovered and selected rows, and the unread bar uses the compound brand token, to keep contrast (§3.5).
8. Event and category fills use Fluent ramp steps. Outlook's sampled fill is lighter, about 76 % white instead of 65 % (R12 §2.6).
9. Yellow text and three stroke values leave the standard steps (§4.2).
10. Categories have 15 colours plus custom values instead of 25 presets.
11. Splitters offer size presets in a context menu.
12. Toasts live 7 or 10 seconds; Ctrl+Z also works after the toast has gone.
13. Breakpoints are cowlook's own, because the reference's are unknown.
14. A density applies one formula to all list types.
15. Empty-state texts and drawings are cowlook's own.
16. The module rail has no settings shortcut and no count badges.
17. The settings dialog is a modal window. The reference varies: new Outlook for Windows opens a separate window, and Microsoft's page for the web describes a settings pane (D-43).
18. The defaults for density, theme, undo-send interval and pane widths are cowlook's own, because Microsoft documents these settings without values (D-36).

## 15. Values to measure or verify

### 15.1 Unmeasured values: the list for the capture session

This is the only list of guessed values in this document. The session is work package WP-010 and is described in `../plan/03-spikes.md`, section 4: a real account, light and dark, three widths. Each result replaces the value at the place named here, and the row is deleted.

| # | Value to measure | Used until then | Where |
|---|---|---|---|
| M1 | Height of header, tab row, command-bar row and bar; width of the rail | 48, 32, 48, 40; 48 px (screenshots, about 10 % error) | §8.1 |
| M2 | Default, smallest and largest width of folder pane and message list | 220 (160 to 480), 360 (from 280) | §8.1 |
| M3 | Row heights and paddings of message row, group header and folder row in all three densities, and which density is the default | the cozy column | §6 |
| M4 | Font size, weight and colour of sender, subject, preview, time, unread row | Body 1, Caption 1, brand colour | §5.2, §6 |
| M5 | Width of the unread bar; radius and shadow of command bar and cards | 3 px; 8 px; shadow 4 | §5.4, §5.5 |
| M6 | **Dark theme:** background of header, rail, command bar, folder pane, list, reading pane, cards; selected, hovered and unread row; dividers; text levels | the token assignment of the table | §9.1 |
| M7 | Dark theme: how the reference shows coloured mail, and the edge between a light body and its surroundings | light card, 16 px margin | §9.1 |
| M8 | Behaviour and widths at which panes collapse | Fluent size classes | §8.6 |
| M9 | Settings dialog: size and column widths | 1120 × 760; 220 and 200 px | §11.3 |
| M10 | Toast: place, width, life time | bottom start, 288 to 400 px, 7 s | §11.4 |
| M11 | The second accent colour seen in recent settings screenshots | not adopted | §3.3 |
| M12 | Calendar (for R1.2): hour height, chip recipe, colours in both themes | R12 §2.2; §4.2 | `ui-05-calendar.md` |
| M13 | Phone width: header, row height, place of the New button | §8.7 | §8.7 |

### 15.2 Behaviour nobody has executed

| Item | Where | Settled by |
|---|---|---|
| Theme start-up without flash; font-token override reaching shadow roots | 11, section 10.2; §5.1 | G12 |
| Library layout breakpoint, `::deep`, `::part`, overlay stacking | §8.1, §10.3, §5.5 | G12 |
| Policy split for style elements and style attributes; forced-colours techniques; delivery of F6 | §10.4, §9.2, §12.2 | G12 |
| How `system-ui` renders on Windows, macOS, Linux and Android | §5.1 | G12 visual run |
| Load progress during start-up; whether the library's toast host can follow the edge of the message list | §8.8, §11.4 | G12 |
| Editor colours in dark mode | §9.1 | G11 |
| Rendering cost of the calendar | `ui-05-calendar.md` | G10 |

## 16. Acceptance criteria

- **AC-01** With the default brand, the computed value of every token of §3.4 and §4.2 on `body` equals the table in light and in dark mode.
- **AC-02** For every text pair that §3.5 allows, a test computes at least 4.5:1 from the live token values, and at least 3:1 for the indicator, flag, focus and strong-stroke pairs. The test also runs with a configured brand colour and reports failures.
- **AC-03** With the user setting dark and the operating system light, no frame of the start-up recording shows a light canvas, and after start `body[data-theme="dark"]` is set. The mirrored case holds for light.
- **AC-04** A theme change in one browser is applied in a second signed-in browser without reload, after the event stream delivers the new state.
- **AC-05** If saving a theme change fails, the theme stays for the session, a failure toast with Retry appears, and a reload shows the server value.
- **AC-06** No SCSS file outside the token and boot partials contains a colour literal or the dark selector. No cowlook component renders a `style` attribute with anything but custom properties. No code outside `CowlookIcons` references a library icon class.
- **AC-07** After a trimmed release publish the icon assemblies are smaller than 500 kB in total.
- **AC-08** For every combination of density, text size, row layout and preview lines, the rendered row height at 100 % zoom equals `DensityMetrics`. Under coarse-pointer emulation no row is lower than 44 px.
- **AC-09** At 1366 × 768 px the header is 48 px high, the module rail 48 px wide, the tab row 32 px, the command-bar row 48 px, the navigation pane 220 px and the message list 360 px for a new user.
- **AC-10** At widths of 1366, 1365, 1023, 767 and 640 px the layout matches the mode table of §8.6. Shrinking the window follows the order of §8.5 and does not change stored sizes.
- **AC-11** A splitter can be focused, resized with arrow keys, set to minimum and maximum with Home and End, and collapsed with Enter. It exposes the separator attributes. Its size survives a reload. The preset menu works without dragging.
- **AC-12** The command bar hides automatic labels before it moves commands into the overflow. The primary command never moves. The overflow lists commands under group names. Disabled commands are focusable.
- **AC-13** Ctrl+F6 visits the regions in the order of §12.1 and returns to the last focused element of each. Every composite is one tab stop. Esc closes exactly one layer.
- **AC-14** With forced colours emulated, a selected row uses the system highlight colours, the focus ring is visible on every focusable element, the unread bar is visible, and pane boundaries are visible.
- **AC-15** With reduced motion emulated, no cowlook-owned element has a transition or animation longer than 1 ms.
- **AC-16** No interactive element of a cowlook-owned component is smaller than 24 × 24 CSS px; under coarse-pointer emulation none is smaller than 44 × 44 px.
- **AC-17** A toast with Undo stays 10 seconds, pauses on hover and focus, can be reached and activated by keyboard, is announced politely, and its Undo restores the previous state.
- **AC-18** Every pane shows a skeleton when its first load takes longer than 150 ms, an empty state with text when it has no content, and an error state with Try again when its request fails, while the other panes keep working.
- **AC-19** For all 15 palette keys, text on both fills reaches 4.5:1 and the stroke reaches 3:1 on the neutral backgrounds, in both themes. A property test over random colours proves the same for `Swatch.Derive`.
- **AC-20** At 200 % zoom on a 1366 px wide window the application shows the tablet layout without horizontal scrolling of the page.
- **AC-21** The automated accessibility scan reports no contrast, name or role violation in cowlook-owned components on the mail and calendar main screens, in both themes.
- **AC-22** A scan of resource files, asset names and style sheets finds none of the names of §13.2 outside compatibility statements, no proprietary font name, and no reference to a font or style host other than the application itself.

## 17. Needs from the API

Answered in `../architecture/05-unified-api.md`; the numbers are cited there.

1. The settings document carries theme, density, list text size, shortcut scheme, pane sizes and pane visibility; the keys are in `ui-04-settings-rules-and-view.md` §5.
2. It can be changed key by key, and a change reaches other sessions (state type `settings`).
3. Host document, not an endpoint: theme choice and interface culture in `html` and `body` (11, section 4.1).
4. Product name, logo, brand colour and help link: object `ui` of the session, and the host document before the client starts.
5. Calendar colours arrive as a palette key or as `#rrggbb` and can be written back in either form.
6. Problem details with a stable code and a trace id for the error state of §11.6. The text shown comes from cowlook's resources (11, section 11).
7. The build id on every response, for the "new version" bar of §8.8.
8. Capability flags per account and per calendar, and the features of the installation.

## 18. Needs from storage

Answered in `../architecture/06-data-model-and-storage.md`.

1. The settings document (`core.user_settings`).
2. Colour, visibility and order per user and calendar, independent of what the back end can store (`core.calendar_preference`).
3. Nothing in this document needs a cache table.

## 19. Configuration needs

Answered in `../architecture/12-configuration-and-operations.md`, section 4.15.

1. Theme for users without a choice and for the sign-in page: `Ui:UserDefaults`.
2. Brand colour: `Ui:BrandColor`; default is the Fluent web brand. **Today** it is built (§3.4), and so are the logo (4) and `Ui:SupportUrl`, a link to the help desk of the organisation.
3. Product name: `Ui:ProductName`.
4. Logo and icons in the sizes of §13.1: `Ui:BrandingDirectory`.
5. Help of the operator: `Ui:HelpUrl`. It is a link inside the guide of cowlook (`ui-02-mail.md`, 4.1) and missing without the setting.
6. Density, breakpoints, tokens and fonts are not configurable.

## 20. Open issues and conflicts

1. **Selection contrast.** The selection fill reaches about 1.3:1 against the surface, which a strict reading of WCAG 1.4.11 does not accept as the only visual cue. `--cl-color-stroke-selected` can switch on an outline; the default is transparent, to stay close to the reference. The accessibility review (WP-218) confirms or changes the default.
2. **Brand colour.** The stock Fluent web ramp as default is Proposed. The research advises an accent of cowlook's own to soften the look-alike question (R11 §2.11, R15 §2.8); part of Q9.
3. **Unmeasured values** are listed in §15.1, unverified behaviour in §15.2.
