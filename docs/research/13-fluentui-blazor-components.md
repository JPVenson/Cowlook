# 13 - Fluent UI Blazor v5 as the component foundation: inventory, theming, gaps and how to fill them

> cowlook research report | 2026-12-26 | status: draft, not yet cross-verified

Abbreviations used in evidence pointers: **FB** = `/home/vscode/cowlook/research/fluentui-blazor` (commit feb48a6, branch `dev`, 2026-12-26); **DOC** = `FB/examples/Demo/FluentUI.Demo.Client/Documentation` (the Markdown source of www.fluentui-blazor.net); **PKG** = the 5.1.0 NuGet package as restored into the NuGet cache during the build spike; **SPIKE** = `/home/vscode/cowlook/tmp/fluentui/spike`. "UNVERIFIED" marks anything not confirmed from source, package or experiment.

Effort scale (one experienced developer, including tests): **S** up to 3 days, **M** 1 to 2 weeks, **L** 3 to 5 weeks, **XL** more than 6 weeks.

## 1. Executive summary

- **Fluent UI Blazor v5 is released and supports .NET 11.** 5.0.0 went GA on 2026-09-25, 5.1.0 followed on 2026-11-16 and ships `lib/net8.0`, `net9.0`, `net10.0` and `net11.0` (PKG nuspec). The spike restored, built (0 warnings) and published it on SDK 11.0.100.
- **It is the right foundation for an Outlook look, but only for the primitives.** v5 wraps the official Fluent UI Web Components v3 (42 custom elements registered) and implements the rest (data grid, calendar, layout, navigation, splitter, autocomplete and others) directly in Blazor. Licence MIT. Support is "best effort" by a small maintainer team, not an official ASP.NET Core deliverable (FB/README.md:184-186).
- **Three things an Outlook clone needs do not exist in v5 and are explicitly out of scope upstream:** ribbon or toolbar, scheduler, rich-text editor. There is also no tag or chip component, no virtualised list or tree, and no breadcrumb.
- **Shell pieces exist and fit well:** `FluentLayout` (header, navigation, content, aside, footer), `FluentAppBar` (Teams-style module rail with count badges), `FluentMultiSplitter` (resizable and collapsible panes), dialog and drawer service, menus with context-menu mode, tabs with overflow, toast service with custom Razor content, tree view with templates and async children, date, calendar and time pickers.
- **Theming is solved out of the box:** `IThemeService` gives light, dark and system mode, a generated brand ramp from one hex colour, per-element themes and RTL switching; everything is exposed as Fluent 2 CSS custom properties on `<html>` and persisted in `localStorage`. Custom components simply use the same `var(--color…)` tokens.
- **Icons trim extremely well:** the icon assemblies are 22.6 MB untrimmed but 17 KB after a Release publish that used about ten icons. Debug builds still load the full 22.6 MB.
- **Measured payload (Release publish, no wasm-tools workload):** 13.7 MB raw, 3.92 MB Brotli, 5.02 MB gzip for a four-page spike using 34 Fluent component types. Fluent accounts for roughly +2.7 MB raw or +0.72 MB Brotli over the plain template.
- **.NET 11 changes the message-list decision:** the framework `Virtualize` component now measures variable-height items and adds `AnchorMode`, `ItemComparer`, `InitialItemIndex` and `ScrollToItemAsync`. The message list should be a cowlook component built directly on `Virtualize`, not on `FluentDataGrid` (which still requires constant row height).
- **Recommended editor engine: RoosterJS (MIT, Microsoft, the editor Outlook itself uses)** driven by a cowlook toolbar made of Fluent buttons; Squire (MIT, Fastmail) is the fallback if round-trip fidelity of quoted third-party HTML proves insufficient. GPL editors (TinyMCE 8, CKEditor 5) should be avoided unless cowlook itself is GPL.
- **Recommended calendar surface: wrap an MIT JavaScript engine behind a cowlook component** (FullCalendar 7 standard with its Fluent-inspired "Forma" theme, or EventCalendar as the smaller alternative with free resource views). A fully custom Blazor scheduler is L to XL and should be deferred.
- **Do not add a second Blazor component suite.** Radzen's MIT scheduler would add an 870 KB theme stylesheet, a 225 KB script and a second design language; its HTML editor relies on the deprecated `document.execCommand`.
- **Main risks:** v5 is three months old with visible API churn, three components carry documented accessibility gaps, Shadow DOM limits pixel-level restyling, and the two JavaScript engines add interop and maintenance surface.

## 2. Findings

### 2.1 v5 status and architecture

**Release state and cadence.** NuGet registration data (accessed 2026-12-26): `5.0.0-rc.1` 2026-02-17, rc.2 04-08, rc.3 05-19, rc.4 06-29, rc.5 08-09, **5.0.0** 2026-09-25, **5.0.1** 2026-10-14, **5.1.0** 2026-11-16. That is one release every three to five weeks since GA. The `dev` branch is already versioned 5.2.0 (FB/Directory.Build.props:34-35) and received a commit on the day of this research. v4 continues only as a maintenance line (4.14.6 on 2026-12-17, dependency and CVE updates); the maintainer announced that v4 maintenance "will be limited to essential security fixes" (https://dvoituron.com/2026/09/25/fluentui-blazor-5-0-0/).

**Supported .NET versions.** Release builds multi-target `net8.0;net9.0;net10.0;net11.0` (FB/Directory.Build.props:24). The 5.1.0 nuspec has a `net11.0` dependency group on `Microsoft.AspNetCore.Components.Web >= 11.0.0`. The repository banner says "Fluent UI Blazor v5.1 is now available (including for .NET 11)!" (FB/NEWS-BANNER.md:2). The library is marked `IsTrimmable` and `IsAotCompatible` (FB/src/Core/Microsoft.FluentUI.AspNetCore.Components.csproj:36-37). On `net11.0` the grid exposes the new virtualisation APIs through `#if NET11_0_OR_GREATER` (FB/src/Core/Components/DataGrid/FluentDataGrid.razor.cs:282-299).

**Relationship to Fluent UI Web Components v3.** `@fluentui/web-components` 3.0.0 went GA on 2026-06-29 after betas since 2023-08; the current version is 3.3.0 from 2026-12-21 (npm registry). The `dev` branch depends on `^3.3.0` (FB/src/Core.Scripts/package.json:30; the exact 3.x version compiled into the 5.1.0 package is UNVERIFIED) and registers 42 elements (FB/src/Core.Scripts/src/FluentUIWebComponents.ts). Tokens come from `@fluentui/tokens`; themes are applied with the web components' `setTheme` (FB/src/Core.Scripts/src/Utilities/Theme.ts:1-3). Mapping the Razor files to the tags they render shows three implementation kinds (see the Type column in 2.2): wrappers of official web components, the library's own custom elements (`fluent-overflow`, `fluent-popover-b`, `fluent-toast-b`, `fluent-overlay`), and plain Blazor/HTML components (DataGrid is a real `<table>`, Calendar, Nav, Layout, MultiSplitter, Autocomplete).

**Breaking changes versus v4.** The migration index lists 44 changed components, of which Dialog, List and Select are rated "Critical" (DOC/GetStarted/Migration/MigrationIndex.md:26-71). Cross-cutting changes: `FluentProviders` at the layout root, `FluentField` as the label and validation wrapper, a new base-class constructor, colour enum renames, and scoped CSS disabled in the library (DOC/GetStarted/Migration/MigrationGeneral.md:7-56). Removed in v5 (compared against the `archive-v4` tree): `FluentToolbar`, `FluentBreadcrumb`, `FluentSplitter`, `FluentPersona`, `FluentSearch`, `FluentTextField`, `FluentNumberField`, `FluentAnchor`, `FluentNavMenu`, `FluentNavMenuTree`, `FluentHeader/Footer/BodyContent/MainLayout`, `FluentDesignTheme`, `FluentDesignSystemProvider`, `FluentAccessibility`, `FluentFlipper`, `FluentHorizontalScroll`, `FluentCollapsibleRegion`, `FluentEditForm`, `FluentAnchoredRegion`, `FluentRating` (MigrationIndex.md:73-88, MigrationRemovedComponents.md:14-86). New in v5: `FluentLayout`, `FluentNav`, `FluentField`, `FluentText`, `FluentTextInput`, `FluentNumberInput`, `FluentLink`, `FluentAvatar`, `FluentImage`, `FluentColorPicker`, `FluentLabelInfo`, compound, toggle and split buttons, `IThemeService`, global default values, and a separate Charts package.

**Stability signals.** Positive: five release candidates over seven months, 527 verified HTML snapshots in the unit tests (FB/tests/Core), 4.9k stars and 21 open issues (GitHub API), many accessibility fixes in 5.1.0. Negative: (a) API churn one minor after GA, `FluentOverflow` is documented as "OBSOLETE AND WILL BE REMOVED IN THE NEXT VERSION" in the 5.2 docs (DOC/Components/Overflow/FluentOverflow.md:10); (b) documentation lags the code, the migration index still says Toast and Wizard were removed although both exist (MigrationIndex.md:85-87 versus FB/src/Core/Components/Toast and Wizard); (c) a small core team, 45 of the 69 pull requests in the 5.1.0 release notes come from two authors (GitHub release v5.1.0); (d) "not officially supported … best effort basis" (FB/README.md:184-186); (e) an upstream "flash of unstyled content" report was closed as not planned (issue #5440, seen in search results only, UNVERIFIED detail).

**Licence.** MIT for the components, icons and emoji packages (FB/LICENSE.TXT; PKG nuspec `license type="expression">MIT`).

### 2.2 Component inventory (5.1.0 unless noted)

Type: **WC** wraps an official Fluent web component, **CE** library-own custom element, **BZ** Blazor/HTML implementation.

| Area | Components | Type | Notes and maturity for cowlook |
|---|---|---|---|
| App shell | `FluentLayout`, `FluentLayoutItem`, `FluentLayoutHamburger` | BZ | Grid with Header, Navigation, Content, Aside, Footer; container-query mobile breakpoint at 768 px; sticky areas; CSS variables for heights (DOC/Components/Layout/FluentLayout.md:9-10, 38-42, 133-138). Good shell base. |
| Layout helpers | `FluentStack`, `FluentGrid`/`FluentGridItem`, `FluentSpacer`, `FluentCard`, `FluentDivider`, `FluentAccordion` | BZ/WC | Solid. Default stylesheet sets `body { height: 100dvh; overflow: hidden }` (DOC/General/Styles.md:85-86), which suits an app shell. |
| Resizable panes | `FluentMultiSplitter`, `FluentMultiSplitterPane` | BZ | n panes, both orientations, `Size`, `Min`, `Max`, `Collapsible`, `@bind-Size` (5.1), `OnResize`. Docs: "This component is not accessible yet" (DOC/Components/Splitter/MultiSplitter.md:9-17, 45). v4 `FluentSplitter` removed. |
| Module rail | `FluentAppBar`, `FluentAppBarItem` | BZ + CE | "implementation of the AppBar as you know from the Teams application" (DOC/Components/AppBar/FluentAppBar.md:9); icon, active icon, `Count` badge, overflow popover with search. Matches Outlook's left rail. |
| Navigation | `FluentNav`, `FluentNavCategory`, `FluentNavItem`, `FluentNavSectionHeader` | BZ | "only supports one level of nesting", "doesn't support an icon-only layout" (DOC/Components/Nav/FluentNav.md:12, 44). Use for settings navigation, not for the folder tree. |
| Tabs | `FluentTabs`, `FluentTab` | WC | `Overflow` into a menu, deferred content, header templates, vertical orientation (DOC/Components/Tabs/FluentTabs.md:55-59). Suitable for ribbon tabs and Focused/Other. |
| Tree | `FluentTreeView`, `FluentTreeItem` | WC | `Items` plus `ItemTemplate` (counts, badges), lazy rendering (`LazyLoadItems`), async children via `ITreeViewItem.OnExpandedAsync` with a loading placeholder (FB/src/Core/Components/TreeView/ITreeViewItem.cs:70, TreeViewItem.cs:20), single, multiple and recursive selection. **No drag and drop, no virtualisation.** A click both selects and toggles expansion (DOC/Components/TreeView/FluentTreeView.md:26-28). |
| Data grid | `FluentDataGrid`, `PropertyColumn`, `TemplateColumn`, `SelectColumn`, `FluentPaginator` | BZ | HTML table; multi-sort, resize, reorder and pinned columns, hierarchical and master/detail rows, paging, EF Core and OData adapters. `Virtualize` needs "the same constant height" for every row (FluentDataGrid.razor.cs:248). No group headers. Use for rule lists, contacts, settings tables. |
| Lists | `FluentSelect`, `FluentCombobox`, `FluentListbox`, `FluentOption` | WC | Combobox supports a free-form option (5.1). Listbox renders all items; docs point to Autocomplete for large sets (DOC/Components/List/Listbox/FluentListbox.md:40-42). |
| Autocomplete | `FluentAutocomplete` | BZ composite | Async search (`OnOptionsSearch`), multi-select shown as dismissible chips, option and selected-option templates, header and footer content, default 9 results (FluentAutocomplete.razor:53-85; .razor.cs:163). "Accessibility requirements are not yet implemented" (DOC/Components/List/Autocomplete/FluentAutocomplete.md:28). No free-text commit, separator keys or multi-address paste (.razor.cs:497-553). |
| Buttons | `FluentButton`, `FluentCompoundButton`, `FluentToggleButton`, `FluentMenuButton`, `FluentSplitButton`, `FluentAnchorButton`, `FluentLink` | WC/BZ | Solid. |
| Menus | `FluentMenu`, `FluentMenuList`, `FluentMenuItem` | WC | Trigger by element id, `OpenOnContext` (right click), `OpenOnHover`, `OpenMenuAsync(targetId, offsetLeft, offsetTop)`, checkbox and radio items, sub-menus (two levels recommended), `RenderWhen` for deferred rendering (FB/src/Core/Components/Menu/FluentMenu.razor.cs:50, 185; DOC/Components/Menu/FluentMenu.md:27, 63-69). |
| Toolbar and overflow | none; `FluentOverflow` (5.1), `FluentOverflowPopup` (5.2 only) | CE | v4 `FluentToolbar` was removed, replacement is "FluentStack with … manual button/icon arrangement"; arrow-key navigation "has no direct V5 replacement" (DOC/GetStarted/Migration/MigrationFluentToolbar.md:9, 21, 41-42). Overflow components measure children and show a "+N" trigger. |
| Dialogs and panels | `FluentDialog`, `FluentDialogBody`, `IDialogService` (`ShowDialogAsync<T>`, `ShowDrawerAsync<T>`, message boxes, splash screen) | WC | Any Razor component as dialog content, modal or non-modal, drawers at start or end, header actions, fixed header and footer (DOC/Components/Dialog/FluentDialog.md, FluentDrawer.md:18-29). Guidance: no dialog from a dialog (FluentDialog.md:26). |
| Popover, tooltip, overlay | `FluentPopover`, `FluentTooltip`, `FluentOverlay` | CE/WC | Anchored by element id. |
| Message bar and toast | `FluentMessageBar`, `FluentToast`, `INotificationService` | WC/CE | Toasts: positions, lifetime, pause on hover, quick actions, progress, and `ShowToastAsync<TToast>` rendering any Razor component (DOC/Components/Toast/FluentToast.md:14-16, 100-121, 196-197). Docs name "event reminders" as a communication-toast use (line 47-48). |
| Text inputs and search | `FluentTextInput`, `FluentTextArea`, `FluentNumberInput`, `FluentField`, `FluentLabel` | WC | Search box is `FluentTextInput` with an icon in `StartTemplate` (DOC/GetStarted/Migration/MigrationFluentTextField.md:32-47). Input masks included. |
| Toggles | `FluentCheckbox`, `FluentSwitch`, `FluentRadio`/`FluentRadioGroup`, `FluentSlider` | WC | Solid. |
| Date and time | `FluentCalendar`, `FluentDatePicker`, `FluentTimePicker` | BZ | Calendar: day, month and year views, `SelectMode` Single, Range or Multiple, `SelectDatesHover` to select a whole week in one click, `DaysTemplate`, culture-driven first day of week (DOC/Components/DateTime/Calendar/FluentCalendar.md:21-28, 46; FB/src/Core/Components/DateTime/CalendarExtended.cs:187). **Usable as a mini-month navigator; no week-number column.** Time picker only offers predefined slots unless `RenderStyle="Native"` (DOC/Components/DateTime/TimePicker/FluentTimePicker.md:18-25). |
| People and status | `FluentAvatar`, `FluentBadge`, `FluentCounterBadge`, `FluentPresenceBadge`, `FluentProfileMenu` (5.1) | WC/BZ | Avatar: initials, image, 32 colours, activity ring. No Persona (removed), **no Tag or TagPicker**. |
| Progress | `FluentProgressBar`, `FluentSpinner`, `FluentSkeleton` | WC/BZ | Solid. |
| Drag and drop | `FluentDragContainer<T>`, `FluentDropZone<T>`, `FluentSortableList<T>` | BZ | HTML5 drag and drop with typed items, touch support (5.0.1), cross-container groups (5.1) (DOC/Components/Drag/FluentDragDrop.md:9-13, 36-58). Sortable list uses SortableJS. |
| Keyboard | `FluentKeyCode`, `FluentKeyCodeProvider`, `IKeyCodeService` | BZ | Global key listener with `Only`, `Ignore`, `PreventDefaultOnly` (5.1) (DOC/Components/KeyCode/FluentKeyCode.md:25-33, 82-84). No chords, scopes or shortcut registry; v4 `FluentAccessibility` removed. |
| Files, colour, misc | `FluentInputFile`, `FluentColorPicker`, `FluentHighlighter`, `FluentWizard`, `FluentPullToRefresh`, `FluentErrorBoundary`, `FluentEmoji`, `FluentImage`, `FluentText`, `FluentIcon` | BZ/WC | InputFile adds a drop zone to Blazor's `InputFile`. Wizard is "not yet fully compatible with accessibility" (DOC/Components/Wizard/FluentWizard.md:39). |
| Only on `dev` (5.2) | `FluentSettingsExpander`, `FluentOverflowPopup` | BZ/CE | Not in PKG 5.1.0 (verified against the package XML documentation). SettingsExpander mimics Windows 11 settings tiles. |
| **Not available** | ribbon, toolbar, scheduler, rich-text editor, tag picker, breadcrumb, virtualised list or tree, date-range picker, time-zone picker | | Rich-text editor: upstream closed the request as not planned and advises third-party editors (https://github.com/microsoft/fluentui-blazor/issues/2962, discussions/738). The community extension package targets v4 (`Microsoft.FluentUI.AspNetCore.Components >= 4.13.1`, NuGet registration) and is not usable. |

### 2.3 Theming

- **API.** `IThemeService` (registered by `AddFluentUIComponents()`): `SetThemeAsync(ThemeMode.Light | Dark | System)`, `SwitchThemeAsync()`, `SetThemeAsync("#RRGGBB", isExact)`, `SetThemeAsync(ThemeSettings)` with hue torsion and vibrancy, `CreateCustomThemeAsync` returning a mutable `Theme` object with every token, `SetThemeToElementAsync(element, …)` for a subtree, `IsDarkModeAsync`, `IsSystemDarkAsync`, `SwitchDirectionAsync` (FB/src/Core/Components/Theme/Services/IThemeService.cs:12-120).
- **Mechanics.** Themes are sets of Fluent 2 tokens applied as CSS custom properties "directly behind the page's `html` tag" (DOC/General/Styles.md:113-116). Bases are `web` (default), `teams` and `brand`; the brand ramp is generated from one colour with the Fluent Theme Designer algorithm, default `#0F6CBD` (DOC/General/Theme/Themes.md:24-39). Dark mode sets `body[data-theme="dark"]` and raises a `themeChanged` DOM event (FB/src/Core.Scripts/src/Utilities/Theme.ts:558-573). The declarative alternatives are `<body data-theme="dark|light|system">` and `<body data-theme-color="#…">` (FB/docs/Theme-API.md:20-29).
- **Persistence.** `localStorage` key `fluentui-blazor:theme-settings` holding mode, base, colour, hue, vibrancy, exact flag and direction (Theme.ts:7; Theme-API.md:31-54). The theme is applied in the `beforeStart` JS initialiser, before Blazor starts, and a `prefers-color-scheme` listener follows the OS while the mode is "system" (FB/src/Core.Scripts/src/Startup.ts:42-44). There is no server-side persistence; cowlook must sync its own user setting into the service at start-up if themes should roam between devices.
- **Flash prevention.** The docs recommend a small inline `prefers-color-scheme` style block in `index.html` (DOC/General/Theme/Dark/ThemeLightDark.md:67-84). That does not cover a user who forces dark on a light OS; a tiny pre-boot script reading the same `localStorage` key would be needed (UNVERIFIED, needs a spike together with the CSP decision).
- **Density and size.** There is no global density token. Size is a per-component enum (`ButtonSize`, `TextInputSize`, `TreeSize`, `NavDensity`, `TabsSize`, `DataGridRowSize`, about 20 such enums in FB/src/Core/Enums). Global defaults can be configured once at start-up through `config.DefaultValues.For<FluentButton>().Set(p => p.Size, …)` (DOC/General/DefaultValues.md). Outlook's list density (roomy, cozy, compact) has to be implemented in cowlook's own list CSS.
- **Custom tokens and custom components.** Use the tokens directly in component CSS (`var(--colorNeutralBackground1)`, `var(--spacingHorizontalM)`, `var(--borderRadiusMedium)` and so on) or through the generated C# constants `StylesVariables.*`, `SystemColors.*`, `CommonStyles.*`, `Margin`/`Padding` (FB/src/Core/Components/Theme/Styles). App-specific tokens can be added as additional custom properties scoped by `body[data-theme="dark"]`. Utility classes `hidden-if-light` and `hidden-if-dark` exist (FB/src/Core/Components/Theme/Styles/ThemeStyles.css:1-9).
- **CSS isolation.** The library ships one global stylesheet (`…bundle.scp.css`, 176 KB) and disables scoped CSS for itself (csproj:31-32). cowlook components can use normal `.razor.css` isolation. Two limits matter for an Outlook-faithful look: (1) elements rendered by a Fluent child component do not carry the parent's scope attribute, so parent-scoped rules need `::deep` or global CSS (the migration note calling `::deep` "useless" refers to the library's own classes; UNVERIFIED in a browser); (2) web components render in Shadow DOM, so their internals can only be changed through tokens and `::part(...)` selectors, as the docs do for `fluent-dialog-body::part(title)` (DOC/Components/Dialog/FluentDialog.md:131-138).
- **High contrast and RTL.** There is no high-contrast theme in the Blazor API (no reference in FB/src/Core or Core.Scripts). The web components contain `@media (forced-colors: active)` rules (checked in the 3.3.0 button, dialog, menu-item and checkbox styles on jsDelivr), so Windows contrast themes are honoured at element level; cowlook's own components must add their own forced-colors rules. RTL: `SwitchDirectionAsync()` toggles and persists `html[dir]`; library CSS uses logical properties in many places. Not exercised in the spike.

### 2.4 Icons

- **Package structure.** `Microsoft.FluentUI.AspNetCore.Components.Icons` 5.1.0 targets only `net8.0`, depends on the core package `>= 4.14.5`, and contains five assemblies: Regular 10.2 MB, Filled 8.6 MB, Color 3.5 MB, Light 0.2 MB and a 5 KB facade (PKG). Each icon is a class with an inline SVG string, addressed as `Icons.Regular.Size20.Mail` (DOC/Components/Icon/FluentIcon.md:9-24).
- **Trimming in WASM.** Measured in the spike: after `dotnet publish -c Release` the Regular assembly is 9.5 KB and Filled 7.4 KB (2.7 KB and 2.2 KB Brotli); Color and Light disappear entirely. The docs require the `Value="@(new Icons…())"` form so the trimmer sees the reference (FluentIcon.md:21-24).
- **Debug cost.** Untrimmed Debug output contains all 22.6 MB of icon assemblies (SPIKE/FluentSpike/bin/Debug/net11.0). That slows the first load of every development session.
- **Recommended usage.** Keep the package, always use the `Value` form, never resolve icons by string name. Wrap the icons cowlook uses in one static `CowlookIcons` class so the set is auditable; custom SVGs can be added as `Icon` subclasses (FluentIcon.md:71-98). If Debug load time hurts, replace the package by a generated subset later; the call sites stay the same.

### 2.5 Gap analysis for an Outlook-like application

**Virtualisation facts that drive the message-list decision.** Microsoft's .NET 11 release notes state: "The `Virtualize<TItem>` component no longer assumes every item has the same height" and that it "now adapts to measured item sizes at runtime"; the `OverscanCount` default changed from 3 to 15, which "increases the precision of average item height calculations" (https://learn.microsoft.com/en-us/aspnet/core/release-notes/aspnetcore-11, quotes as returned by the fetch tool). The reference assembly installed with SDK 11.0.100 confirms the new `Virtualize<TItem>` members `AnchorMode`, `ItemComparer`, `InitialItemIndex` and `ScrollToItemAsync` (`Microsoft.AspNetCore.Components.Web.xml`). The spike compiled a grouped, variable-height list on `Virtualize` with these members and no warnings; scrolling behaviour in a browser is UNVERIFIED. `FluentDataGrid` forwards the same members on `net11.0` but still documents a constant row height (DOC/Components/DataGrid/Pages/DataGridVirtualizePage.md:16-25).

| Gap | Decision | Building blocks and candidates (licence) | Effort | Main risks |
|---|---|---|---|---|
| Ribbon or command bar with tabs and overflow | **Build custom, composed from Fluent parts** | `FluentTabs` + `FluentStack` + buttons, split and menu buttons + `FluentOverflow` (later `FluentOverflowPopup`) + `FluentMenu` for the overflow list, driven by a cowlook command model (id, label, icon, state, handler). No MIT Blazor ribbon was found; commercial suites were not evaluated. | M (simplified single-row ribbon); L if the classic multi-row ribbon is also required | No roving-tabindex toolbar behaviour in v5; overflow API changes in 5.2 |
| Three-pane resizable layout | **Compose** | `FluentLayout` + `FluentMultiSplitter` (pane sizes bound and stored per user; orientation switch for reading pane right, bottom or off) | S | Splitter not keyboard accessible yet; fallback is a small own CSS-grid resizer (S to M) |
| Virtualised grouped message list with variable rows | **Build custom on the framework `Virtualize`** | .NET 11 `Virtualize<T>` with flattened rows (group header rows plus message rows), `ItemsProvider` paging against the cowlook API, `ItemComparer`, `ScrollToItemAsync`; rows as plain HTML and CSS using Fluent tokens; Fluent menus for context actions | L | Selection model, keyboard navigation, drag source, live updates while scrolling; WASM rendering performance with thousands of items |
| Folder tree with drag and drop | **Compose first, replace if needed** | `FluentTreeView` with `ItemTemplate` (name, unread count), `OnExpandedAsync` for lazy accounts, HTML5 drag events through attribute splatting or `FluentDropZone`, shared `FluentMenu` opened with `OpenMenuAsync(targetId)` | M | Click selects and toggles (differs from Outlook); drop targets inside nested custom elements; no virtualisation for very large folder sets. A custom tree is M to L |
| People picker | **Build custom** (reuse Fluent popover, listbox, avatar) | Start from the `FluentAutocomplete` pattern; add free-text commit on Enter, Tab, comma, semicolon and blur, multi-address paste, invalid-address state, chip editing, drag between To, Cc and Bcc | M | Accessibility must be done by cowlook (upstream component has none yet) |
| Scheduler day, week and month views | **Wrap a third-party JS engine behind a cowlook component** | See the scheduler table below | M (wrap) versus L to XL (custom) | Look fidelity, engine API churn, JS interop |
| Rich-text HTML e-mail editor | **Wrap a third-party JS engine, own toolbar** | See the editor table below | L | Round-trip fidelity of quoted HTML, paste edge cases, inline images |
| Settings dialog | **Compose** | `IDialogService` full-size dialog, `FluentNav` or vertical `FluentTabs`, `FluentField` inputs, `FluentSettingsExpander` once on 5.2, `FluentSortableList` and `FluentDataGrid` for rules | S for the frame; each settings page S to M | Dialog-from-dialog is discouraged, so sub-editors should be drawers or in-place panels |
| Reminder toasts | **Compose** | `INotificationService.ShowToastAsync<ReminderToast>` with snooze and dismiss actions; optional browser Notification API | S | Toasts are not a notification centre; missed reminders need an own list |
| Mini-month navigator | **Compose** | `FluentCalendar` with `SelectDatesHover` and `DaysTemplate` | S | No week numbers; a custom mini calendar is M |
| Keyboard shortcuts | **Build a thin service** | `IKeyCodeService` with `FluentKeyCodeProvider`; alternative `Toolbelt.Blazor.HotKeys2` 6.3.0 (MPL-2.0) | S to M | Outlook-style chords and scopes are not provided |

**Scheduler candidates** (versions and licences from npm, NuGet and GitHub on 2026-12-26):

| Candidate | Licence | What it gives | Cost and caveats |
|---|---|---|---|
| **FullCalendar 7.2.0** (standard plugins) | MIT | Day, week, month, list and multi-month views; drag, resize and select through the interaction plugin; five stock themes including **Forma, "inspired by Fluent UI"**, each with dark mode (https://fullcalendar.io/docs/stock-themes, /docs/plugin-index) | Global bundle 964 KB raw, 202 KB gzip (measured); a smaller modular build needs a bundler or an import map. Resource views (side-by-side calendars) and timeline are premium. v7 is a new major. |
| **EventCalendar 5.24.3** (`@event-calendar/core`) | MIT | Day grid, time grid, list, timeline and **resource views all free**; drag, resize, select; `ec-dark` class and `--ec-*` CSS variables that can be mapped onto Fluent tokens; zero dependencies (https://github.com/vkurko/calendar) | Standalone bundle 146 KB raw, 49 KB gzip plus 16 KB CSS (measured). Small project (2.3k stars); a v6 rewrite is in beta according to its README, so the API may move. |
| Radzen.Blazor 13.8.2 `RadzenScheduler` | MIT | Blazor-native; day, week, month, year, planner, timeline, multi-day and agenda views; move and resize events; resource grouping (https://blazor.radzen.com/scheduler) | Pulls a monolithic theme stylesheet of about 870 KB, a 225 KB script and a 5.7 MB assembly before trimming (Radzen.Blazor 13.8.2 package contents inspected). Free themes are Material, Standard, Default, Humanistic and Software; no Fluent-styled CSS is in the package. Second design system. |
| Schedule-X 4.9.2 | MIT core | Calendar views | Drag and drop and resize moved to paid packages in v4 (https://schedule-x.dev/blog/schedule-x-v4, via search summary). Rejected. |
| Toast UI Calendar 2.1.3 | MIT | Day, week and month views | Repository archived, last release 2022-08. Rejected. |
| Custom Blazor scheduler | n/a | Exact Outlook look, Razor templates, no JS engine | Radzen's implementation is about 260 KB of source in 47 files (GitHub tree API), a realistic size indicator. L to XL. |

**E-mail editor candidates:**

| Criterion | **RoosterJS 9.64.0** | **Squire 2.4.11** | Tiptap 3.35 / ProseMirror | Lexical 0.54 | Quill 2.0.3 | Jodit 4.22 | TinyMCE 8.12 | CKEditor 5 49.3 |
|---|---|---|---|---|---|---|---|---|
| Licence | MIT | MIT | MIT (core) | MIT | BSD-3-Clause | MIT (core) | **GPL-2.0-or-later or commercial** | **GPL-2.0-or-later or commercial** |
| Maintenance | Microsoft; published 2026-12-23 | Fastmail; 2026-11-10 | very active | very active | last release 2024-11-30 | active | active | active |
| E-mail-safe HTML | Built for mail; a Microsoft engineer calls it the "Outlook editor [RoosterJS]" (OfficeDev/office-js#5704); `exportContent` to HTML or plain text | Built for Fastmail mail composition; inline styles; no `execCommand` | Schema output; inline styles need configuration | Schema output; mail use uncommon | Class-based by default | Inline styles | Inline styles, long mail track record (Roundcube pins 5.10.9 LGPL, roundcubemail/jsdeps.json:27-33) | Used by SOGo (5 44.1.0) and Nextcloud Mail (~49.2.1) |
| Arbitrary third-party HTML (quotes, forwards) | Normalised through its Content Model; fidelity must be tested | **"the HTML remains the source-of-truth"**, multi-level blockquote APIs | Content outside the schema is dropped | Same class of limitation | Same class of limitation | Preserved (contenteditable) | Good | Needs General HTML Support plugin |
| Paste from Word and Excel | `PastePlugin` handles Word, Excel, Word Online, OneNote Online, PowerPoint (type declarations; source markers for Word, Excel, PowerPoint and Google Sheets in the bundle) | `willPaste` hook, sanitised through DOMPurify; no Office-specific markers in the bundle | Basic | Basic | Basic | Built-in dialog | Best in class (premium tier) | Free basic, premium enhanced |
| Inline images | `insertImage`, `ImageEditPlugin` (resize, crop, rotate) | `insertImage`, `pasteImage` event | Extension | Plugin | Basic | Built in | Built in | Built in |
| Tables | `insertTable`, `editTable`, `formatTable`, `TableEditPlugin` | Preserved but no editing tools (no table API in the 2.4.11 bundle) | Extension | Plugin | Weak | Built in | Built in | Built in |
| Signatures and quoted content | Entities (`insertEntity`) for read-only blocks | Blockquote level APIs | Custom node | Custom node | Weak | Manual | Manual | Manual |
| Accessibility | `AnnouncePlugin`, shortcut plugin; toolbar a11y is cowlook's job | Toolbar a11y is cowlook's job | Depends on own UI | Depends on own UI | Built-in UI | Built-in UI | Mature | Mature |
| Dark mode | First-class: `inDarkMode`, `setDarkModeState`, `getDarkColor`, light colours kept as source | None built in | CSS only | CSS only | CSS only | Dark theme | Dark skin | CSS variables |
| Bundle (measured raw / gzip) | 702 KB / 198 KB (full UMD) | 60 KB / 19 KB plus DOMPurify 33 KB / 13 KB | ESM and CJS packages only, needs a bundler | per-feature packages, needs a bundler (UNVERIFIED) | 209 KB / 59 KB | 742 KB / 210 KB plus 172 KB CSS | 13.6 MB unpacked npm package | 45 MB unpacked npm package |
| Own UI | None (ideal: Fluent toolbar) | None (ideal: Fluent toolbar) | None | None | Own toolbar | Own toolbar (can be hidden) | Own UI | Own UI |
| Blazor interop | Prebuilt UMD script, thin ES module wrapper, format APIs called from .NET, `getFormatState` pushed back for toolbar state | Prebuilt ESM file, same pattern | No prebuilt bundle; needs Node tooling | Needs Node tooling | Prebuilt | Prebuilt | Official `TinyMCE.Blazor` 2.2.2 wrapper | No official wrapper |

Blazor-native editors were checked and rejected: Radzen's packaged script formats through the deprecated `document.execCommand` (10 call sites in `Radzen.Blazor.js` 13.8.2), and `Blazored.TextEditor` (Quill wrapper) has an unlisted latest NuGet version and no repository push since 2025-09.

Rows marked for Tiptap, Lexical, Quill, Jodit, TinyMCE and CKEditor 5 beyond licence, dates and sizes come from their documentation and general design, not from a spike; treat them as medium confidence.

### 2.6 Build spike

Location: SPIKE (`Baseline/` = unmodified `dotnet new blazorwasm`; `FluentSpike/` = template with Bootstrap removed, Fluent 5.1.0 and Icons 5.1.0 added, pages using 34 Fluent component types plus `IThemeService`, `IDialogService`, `INotificationService` and a `Virtualize` test page). SDK 11.0.100, no workloads, bin and obj on the CIFS share.

| Step | Result |
|---|---|
| `dotnet add package` 5.1.0 (both packages) | Restored in about 2 s each; "compatible with all the specified frameworks" |
| Debug build | Succeeded, **0 warnings, 0 errors**, 16.8 s first build, 25.8 s after `dotnet clean`, 2.8 to 6.4 s incremental |
| Release publish | Succeeded in 41.8 s (baseline template 39.3 s), 17.5 s repeated, 3.9 s without changes. Only notice: "Publishing without optimizations … we strongly recommend using `wasm-tools` workload" |
| `-warnaserror` Release build | Succeeded |
| New .NET 11 analyzers | Deliberately provoked: `BL0011` ("Virtualize uses 'ItemsProvider' without 'ItemComparer'") and `BL0016` ("JS interop call 'InvokeVoidAsync' is not guarded with a try/catch block"). Both disappear after adding `ItemComparer` and a try/catch. Fluent suppresses BL0016 for its own build (FB/Directory.Build.props:30-31). |
| Reliability on the share | About 15 `dotnet` invocations, no I/O or locking failure. The single failed build was a self-inflicted namespace error. Sample size is small and the project tiny. |
| Browser run | **Not done**, no browser or Node.js in the container. Rendering, theme switching and interaction are UNVERIFIED at runtime. |

| Published size | Raw | Brotli | Gzip |
|---|---|---|---|
| Baseline template, `_framework` only | 10.98 MB | 3.20 MB | 4.11 MB |
| Fluent spike, `_framework` | 12.96 MB | 3.80 MB | 4.86 MB |
| Fluent spike, `_content/Microsoft.FluentUI…` (JS and CSS) | 0.75 MB | 0.12 MB | 0.15 MB |
| **Fluent spike, whole `wwwroot`** | **13.72 MB** | **3.92 MB** | **5.02 MB** |
| of which `Microsoft.FluentUI.AspNetCore.Components.wasm` (1.87 MB before trimming) | 0.96 MB | 0.26 MB | 0.34 MB |
| of which library script `…lib.module.js` | 0.46 MB | 0.09 MB | 0.11 MB |
| of which icon assemblies (22.6 MB before trimming) | 17 KB | 5 KB | 6 KB |

Using Fluent also pulled in framework assemblies the template does not need, notably `System.Linq.Expressions` (358 KB) and a larger `System.Text.RegularExpressions` (+243 KB).

## 3. Implications and recommendations for cowlook

**Component strategy (recommended).** Three layers:

1. **Fluent UI Blazor 5.x for all primitives and the shell**: layout, rail, buttons, menus, tabs, inputs, dialogs, drawers, popovers, toasts, pickers, tree, splitter, theme service. Pin the exact version (start on 5.1.0, move to 5.2 once released for `FluentOverflowPopup` and `FluentSettingsExpander`) and upgrade deliberately.
2. **A cowlook-owned Razor class library (`Cowlook.UI`) for the Outlook-specific composites**, styled only with Fluent tokens and plain HTML in hot paths. Do not put a Fluent web component into every row of a large list; use tokens and CSS there and keep web components for the chrome.
3. **Two lazy-loaded JavaScript engines behind cowlook interfaces**: one editor, one calendar surface. Each is wrapped in a cowlook component with a collocated ES module, guarded interop (BL0016) and an API expressed in cowlook terms, so the engine can be replaced without touching feature code.

Options that were considered and not recommended: a second Blazor suite (Radzen or MudBlazor) for scheduler and editor (payload, second design language, weak editor); commercial suites (cost and licence, not evaluated further); staying on Fluent v4 (security fixes only).

**Editor.** Recommended: RoosterJS with a Fluent toolbar. It is MIT, maintained by Microsoft, is the engine behind Outlook's own editor, has Office paste handling, table and image editing, a dark-mode colour model and no UI of its own. Design consequence: treat the quoted original message as an opaque block by default (collapsed quote, appended server side on send) and only load it into the editor when the user chooses to edit it, because a content-model editor normalises foreign HTML. Fallback: Squire, which keeps arbitrary HTML as the source of truth but lacks table tooling. Decide after the round-trip spike in section 4.

**Calendar.** Recommended: define `ICalendarSurface` in cowlook terms (views, visible range, events already expanded and converted to the display time zone by the server, callbacks for create, move, resize, open) and implement it first with FullCalendar 7 standard and the Forma theme, mapping its palette to Fluent tokens. Choose EventCalendar instead if side-by-side calendars are required in version 1 or if the 200 KB gzip bundle is unacceptable. Keep the custom Blazor scheduler as a later option.

**Prioritised list of custom components cowlook must build:**

| # | Component | Approach | Effort |
|---|---|---|---|
| 1 | App shell: header with search, module rail, account menu, pane host with persisted sizes | Compose (`FluentLayout`, `FluentAppBar`, `FluentMultiSplitter`, `FluentProfileMenu`) | S to M |
| 2 | Command model and command bar (simplified ribbon) with overflow and keyboard shortcuts | Custom on Fluent parts | M |
| 3 | Message list: virtualised, grouped, variable height, multi-select, keyboard, drag source, hover actions, density | Custom on `Virtualize` | L |
| 4 | Folder tree: accounts, favourites, counts, drag targets, context menu, inline rename | Compose on `FluentTreeView` | M |
| 5 | Reading pane frame: header, recipients, attachments, sandboxed HTML body host (see topic 15) | Custom | M |
| 6 | Recipient picker with chips | Custom | M |
| 7 | Composer: editor wrapper, format toolbar, From and identity selector, attachments, signature and quote handling | Wrap RoosterJS | L |
| 8 | Calendar surface, mini-month, event editor, reminder toasts | Wrap JS engine plus compose | M to L |
| 9 | Settings frame, theme and view settings, identities, rules editor | Compose | M to L |
| 10 | Theme integration: server-synced theme setting, pre-boot flash guard, app tokens, forced-colors rules for custom components | Custom, small | S |

**Supporting practices.** Implement `IFluentLocalizer` on top of cowlook's RESX files, since the library only ships English strings (DOC/General/Localization.md:13-15; 124 keys in FB/src/Core/Localization/LanguageResource.resx). Vendor the prebuilt JS bundles with pinned versions and checksums instead of introducing a Node toolchain. Cover every wrapper with bUnit tests so library upgrades surface breakage early.

## 4. Risks, unknowns, and what needs an empirical spike

| Risk or unknown | Severity | Mitigation or spike |
|---|---|---|
| v5 is young: API churn (Overflow obsolete in 5.2), docs lag, small core team, best-effort support | Medium | Pin versions, wrap Fluent parts that are likely to change behind cowlook components, snapshot tests, budget time for one minor upgrade per quarter |
| Runtime behaviour of the spike was never seen in a browser | Medium | First implementation task: run the spike under Playwright; check theme switching, the splitter, the tree, menus, toasts |
| Shadow DOM restricts restyling; exact Outlook metrics (row heights, paddings, hover states) may not be reachable on wrapped components | Medium | Use plain HTML with tokens for Outlook-specific surfaces; accept Fluent defaults for chrome; visual comparison spike against topic 11 screenshots |
| Accessibility gaps: Autocomplete, MultiSplitter and Wizard are documented as not accessible; all custom components need their own work | Medium to high, depending on the target | Decide the target (open question 4); if WCAG AA is required, plan own splitter and recipient picker a11y from the start |
| Editor: fidelity of quoted and forwarded HTML through RoosterJS, export of light-mode colours from a dark editor, CID inline images | High | Two-day spike: round-trip a corpus (Outlook, Gmail, Apple Mail, newsletters) through RoosterJS and Squire, compare DOM and rendering; test paste from Word; test dark mode export |
| Calendar engine: Forma theme closeness to Outlook, time-zone handling, bundle without a Node build, interop latency while dragging | Medium | Two-day spike with both engines and 500 events per week; measure load and drag smoothness |
| WASM rendering cost of the message list (selection changes, live updates, 50k items) | Medium | Spike: `Virtualize` with variable rows, `ItemsProvider`, keyboard navigation; measure frame times on a mid-range laptop |
| Folder tree UX mismatch (click toggles expansion) and drop handling on nested custom elements | Low to medium | One-day spike; fallback is an own tree component |
| Payload: about 3.9 MB Brotli before cowlook code, plus engines; Debug loads 22.6 MB of icons | Low to medium | Lazy-load editor and calendar modules, keep trimming on, consider `wasm-tools` in CI (topic 14), icon subset if needed |
| Content Security Policy: Fluent components emit inline `style` attributes and the library script creates `<style>` elements in a few paths (4 `createElement("style")` occurrences in the 5.1.0 script; no `eval` or `new Function`) | Medium | Decide the CSP in topic 15 with this in mind; test `style-src` variants against the spike |

## 5. Open questions for the product owner

1. **Licence of cowlook.** Will cowlook be MIT or Apache style, proprietary, or GPL (mailcow is GPL)? The recommended stack is MIT throughout; GPL editors (TinyMCE, CKEditor 5) only become options if cowlook is GPL-compatible.
2. **Ribbon scope.** Is Outlook's simplified single-row ribbon enough for version 1, or is the classic multi-row ribbon with groups also required?
3. **Calendar fidelity and split view.** Is an Outlook-like calendar built on a themed third-party engine acceptable for version 1, or must it be a pixel-faithful custom scheduler (adds L to XL)? Are side-by-side calendars (split view) required, or is the overlay of several calendars enough?
4. **Accessibility target.** Is WCAG 2.1 AA (keyboard and screen reader) a requirement for version 1? It changes the effort for the splitter, recipient picker, message list and calendar.
5. **Devices.** Desktop browsers only, or also phones and tablets (touch drag and drop, single-pane navigation)?
6. **Theme scope.** Light, dark and system with one brand colour, or user-selectable accent colours as in Outlook's theme gallery, RTL languages, and theme settings that roam between devices?

## 6. Source index

Cloned and local sources:

- fluentui-blazor@feb48a6 (`dev`, 2026-12-26): `README.md`, `Directory.Build.props`, `NEWS-BANNER.md`, `LICENSE.TXT`, `docs/Theme-API.md`, `src/Core/Microsoft.FluentUI.AspNetCore.Components.csproj`, `src/Core/Components/**` (TreeView, DataGrid, List, Menu, Drag, DateTime, Theme, Splitter, AppBar, Nav), `src/Core/Localization`, `src/Core.Scripts/package.json`, `src/Core.Scripts/package-lock.json`, `src/Core.Scripts/src/{Startup,FluentUIWebComponents,FluentUIStyles}.ts`, `src/Core.Scripts/src/Utilities/Theme.ts`, `examples/Demo/FluentUI.Demo.Client/Documentation/**` (component pages, General, GetStarted/Migration), `examples/Samples/FluentUI.Samples.WasmStandalone`, `tests/Core`.
- NuGet cache: `microsoft.fluentui.aspnetcore.components/5.1.0` (nuspec, lib folders, XML documentation, static web assets), `microsoft.fluentui.aspnetcore.components.icons/5.1.0`.
- .NET SDK 11.0.100 reference pack: `Microsoft.AspNetCore.App.Ref/11.0.0/ref/net11.0/Microsoft.AspNetCore.Components.Web.xml` (Virtualize API).
- roundcubemail@59c64c8 `jsdeps.json:27-33`; nextcloud-mail@5d0a91f `package.json:30,50`; sogo@9e2adee `UI/WebServerResources/js/vendor/ckeditor/package.json:11-38`; Wino-Mail@da19d39 `docs/editor-rendering-review.md`.
- Spike artefacts and logs: `/home/vscode/cowlook/tmp/fluentui/spike` (`fluent-build-debug.log`, `fluent-publish.log`, `fluent-publish2.log`, `fluent-rebuilds.log`, `fluent-build-analyzers*.log`, `baseline-publish.log`, `publish-baseline/`, `publish-fluent/`); downloaded packages and bundles used only for size and content inspection under `/home/vscode/cowlook/tmp/fluentui/pkg` and `/web`.

Web sources (all accessed 2026-12-26):

- NuGet registration and flat-container APIs for `Microsoft.FluentUI.AspNetCore.Components`, `FluentUI.Blazor.Community.Components`, `Radzen.Blazor` 13.8.2, `Heron.MudCalendar`, `Blazored.TextEditor`, `TinyMCE.Blazor`, `Toolbelt.Blazor.HotKeys2` (https://api.nuget.org/v3/…)
- GitHub API: repository metadata, releases (v5.0.0, v5.0.1, v5.1.0, v4.14.6) and `archive-v4` tree of microsoft/fluentui-blazor; metadata of radzenhq/radzen-blazor, microsoft/roosterjs, fastmail/Squire, ueberdosis/tiptap, meta/lexical, slab/quill, xdan/jodit, fullcalendar/fullcalendar, vkurko/calendar, schedule-x/schedule-x, nhn/tui.calendar, Blazored/TextEditor
- npm registry and jsDelivr for `@fluentui/web-components` (3.0.0 to 3.3.0), `roosterjs` 9.64.0 (including `dist/rooster.d.ts`), `squire-rte`, `@tiptap/core`, `prosemirror-view`, `lexical`, `quill`, `jodit`, `tinymce` 8.12.0 (`license.md`), `ckeditor5` 49.3.2 (`LICENSE.md`), `fullcalendar` 7.2.0, `@event-calendar/core` 5.24.3, `@schedule-x/calendar`, `@toast-ui/calendar`
- https://dvoituron.com/2026/09/25/fluentui-blazor-5-0-0/ and https://dvoituron.com/ (5.1.0 announcement teaser)
- https://learn.microsoft.com/en-us/aspnet/core/release-notes/aspnetcore-11?view=aspnetcore-11.0 (Virtualize enhancements)
- https://github.com/microsoft/roosterjs (README), https://github.com/OfficeDev/office-js/issues/5704 (statement "Outlook editor [RoosterJS]")
- https://github.com/fastmail/Squire (README)
- https://fullcalendar.io/docs/stock-themes, https://fullcalendar.io/docs/plugin-index
- https://github.com/vkurko/calendar (README), https://blazor.radzen.com/scheduler, https://blazor.radzen.com/themes
- https://github.com/microsoft/fluentui-blazor/issues/2962 and /discussions/738 (rich-text editor out of scope), read through search summaries only
- https://www.fluentui-blazor.net could not be read directly (client-rendered); its Markdown source in the repository was used instead.
