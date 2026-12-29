# 14 - Layered architecture

> cowlook | architecture | 2026-12-28 | status: implemented, enforced by `ArchitectureTests`

Server and client each have three layers (D-126). A layer knows only the interfaces of the one below it.

## 1. Server

```mermaid
flowchart TB
    C["Presentation: Server/Controllers, Server/Http, Server/Components"] --> S["Application: Server/Services"]
    S --> I["Repository interfaces and DTOs: Core/Repositories"]
    S --> V["Provider and rendering interfaces: Core/Mail, Rules, Calendar, Contacts, Rendering, Broker"]
    P["Infrastructure: Persistence"] -- implements --> I
    P --> D[("PostgreSQL")]
    X["Infrastructure: Providers.*, Rendering"] -- implements --> V
    X --> M[("mail server, broker")]
```

| Layer | Does | Does not |
|---|---|---|
| Presentation | routing, request filter, model binding and validation, status codes, cookies, headers | query, decide a rule, catch an expected failure |
| Application | use cases, rules, what is one transaction, mapping of DTOs to contracts | know HTTP, EF Core or SQL |
| Infrastructure | queries, commands, table definitions, migrations | return an entity, decide a rule |

`Cowlook.Core` holds what the layers share: ids, scopes, repository interfaces, DTOs and pure policies such as
`SessionPolicy` and `SettingsPatch`. It references neither ASP.NET Core nor EF Core; NodaTime is its only library. The options of `Core/Configuration` are
immutable and complete; `Server/Configuration` reads and checks them before anything else starts. A new key is one call of
`ConfigurationReader` in `CowlookOptionsBinder`: reading it makes it known, typed, documented by `--print` and checked.

### 1.1 Requests

`ApiControllerBase` gives every controller of the API the same path:

1. `ApiProtectionMiddleware` checks origin, headers, session and principal of every endpoint marked `[ApiEndpoint]`.
   `[SessionUse(...)]` marks the few that need less.
2. The rate limiter counts the request. Reads are the default, a write says `[EnableRateLimiting(RateLimits.Write)]`.
3. MVC binds the model and checks its validation attributes. A failure is answered by `ApiProblems.FromModelState`.
   The attributes sit on the parameters of the contract records, because MVC refuses them on the properties.
4. The action calls one service. A problem it can answer with is declared in `[Problems(...)]`; `ProblemCatalog` knows the
   status of each code.
5. `ApiExceptionFilter` turns the expected failures into problems: something unknown, a mail server that cannot be reached or
   refuses, a request that is refused with a code (`RequestRefusedException`), a stale version, an oversized body. Any other
   exception is a bug and becomes 500 `internal-error`.

Pictures and downloads come from `ContentController`, which is marked `[ContentEndpoint]`: the browser asks for them by itself and cannot
send the header. They leave through `SafeFileResult` only (10, section 6).

Each kind of mail server has its own way to sign in, and the controller of the other one is removed before routes are built, so its path is unknown.
`[DevelopmentOnly]` marks the form for a plain mail server.
The sign-in form is no API call and has its own filter, `SignInFormFilter`.

### 1.2 Store

- `CowlookDbContext` contains `DbSet` properties and the owner filters. Each table has one entity and one
  `IEntityTypeConfiguration`. Context, entities and repositories are `internal`, so another layer cannot use them.
- One request is one scope with one context. All repositories of the request share its connection, therefore a service
  awaits them one after the other.
- **Scope.** Repository methods on owned data take a `PrincipalScope` or `AccountScope` first. Independently of that,
  `DataScope` names the principal the context may show. Sign-in or session validation binds it, once per request. Until
  then every owned table looks empty. Three lookups work without a scope and say so in their documentation: the session of
  a cookie, the principal of a sign-in, and the accounts of a back end at start-up. They are written with `Unscoped(reason)`.
- **Jobs.** Work without a signed-in user binds a `SystemScope`, which names one account: through `SystemScopeRunner.RunAsync`, or as the account
  actor and the outbox do for each piece of work.
- **One server per database.** `IDatabaseStartup` takes `ISingleInstanceLock` before it migrates. `SingleInstanceGuard` keeps it.
- **Transactions.** A service calls `IUnitOfWork.BeginAsync`. `Add…`, `Replace…` and `Update…` stage rows, the commit writes
  them. Leaving the block without a commit discards everything. A transaction inside another one belongs to the outer one.
- **Change counter (D-20).** A transaction that changes tracked rows calls `IChangeScopeRepository.AdvanceAsync` first. The
  row lock serialises the writers of that scope, so a version that is read afterwards cannot become stale. Sessions are not
  tracked and are written by single statements.

### 1.3 The mail server and work in the background

- `MailboxEngine` holds one `AccountActor` for each account in use. A service hands it a piece of work with a priority and waits; the
  piece gets the connection and a scope of its own, and stores its result before the next one begins (`04-providers-and-mail-sync.md`, 6.1
  and 8.1). Nothing else opens an IMAP connection. `GroupwareEngine` does the same for calendars, tasks and address books with one
  `GroupwareActor` for each account (`09-calendar-and-contacts.md`, 9.1).
- Hosted services: `MailboxEngine`, `GroupwareEngine`, `OutboxWorker`, `SnoozeWorker`, `FilterWatcher`, `MessageCache`, `GrantSynchronizer`, `SessionSweeper`,
  `RetentionJob`, `StorageGuard`, `StatusMonitor`, `ManagementListener` and `SingleInstanceGuard`. Each catches its failures, reports them and goes on.
- After a commit `ChangePublisher` tells `ChangeHub`, which feeds the event streams. A change nobody published is found at the next
  connection, because every stream begins with the state vector.
- The broker is the same program as a process of its own (`BrokerHost`), without the layers above.

## 2. Client

| Layer | Location | Holds |
|---|---|---|
| Presentation | `Cowlook.Client`: `Pages`, `Components` | markup and, in the matching `.razor.cs` file, view state and event handling |
| Application | `Cowlook.Client.Core/Services` | state of the tab, cancellation, stale answers, undo. One service each for session, settings, mail, reading, selection, live updates, compose, outbox, senders, filters, categories, calendar, invitations, reminders, tasks, flagged mail and contacts |
| Infrastructure | `Cowlook.Client.Core/Repositories` | one HTTP repository per service on top of `ApiClient`, which adds the headers |

Components inject services and never a repository. `ClientSession` is the state the services share: the principal and the
lifetime of the session. `ApiClient` turns every refusal into an `ApiException` with the problem. If it means that the session is gone, all services drop their data, whichever request learned it; any other refusal is reported by the service that asked. Browser functions
that the logic needs are interfaces of `Cowlook.Client.Core`, such as `INavigator`, implemented in `Cowlook.Client/Services`.

`Components/Shell/Shell` is the layout of every page: module bar, header, settings, notices. It stays while somebody changes the module, so the event
stream and everything the services hold stay as well. A page fills its sections `search` and `overlay` and asks for the rest through
`ShellContext`. A new module is one entry in `ModuleBar` and a page with the route. JavaScript exists only beside its component and is
called through `ScriptModule`.

## 3. Adding a feature

1. Contract records with validation attributes, a constant in `Routes`, the types in `CowlookJsonContext`.
2. Entity, configuration class, `DbSet`, owner filter, migration.
3. Repository interface and DTO in `Core`, implementation in `Persistence`, registration in `AddCowlookPersistence`.
4. Service with its interface, controller action. Update the API document (`coding/03`, section 3) and review its diff.
5. Client repository, service, component.
6. Tests: rules in `Cowlook.Tests`, everything that touches the store or an endpoint in `Cowlook.Integration.Tests`,
   including a call with the id of somebody else.

## 4. What enforces the rules

| Rule | Enforced by |
|---|---|
| Project references (D-63) | `Directory.Build.targets`, at build time |
| No entity or context outside the store | the compiler; `Only_the_repository_interfaces_lead_into_the_store` |
| The context has no operations | `The_context_declares_tables_and_no_operations` |
| Controllers use services only, services alone use repositories | `Controllers_depend_on_services_and_never_on_repositories`, `Only_services_depend_on_repositories` |
| Every endpoint below `/api` has the request filter and the right rate limit | `ApiContractTests`, from the endpoints of the running server |
| Every controller is part of the API or brings its own protection | `Every_controller_is_part_of_the_api_or_brings_its_own_protection` |
| Foreign ids, repeated writes, undeclared problems, unused routes | `ApiContractTests`, from the OpenAPI document; a new endpoint fails until it is covered |
| The API changes only on purpose | comparison with `openapi.v1.json` |
| Code-behind files, no repository in a component | `Components_keep_their_code_behind_and_use_services_only` |
| Whole style sheets | `Style_sheets_close_every_block` |
| Every table has an owner filter, and a query without a scope sees nothing | `StoreTests`, `IsolationTests` |
| Every statement says whose rows it means | `OwnerConditionInterceptor`, in every integration test |
| Every scoped repository method is attacked by another principal | `IsolationTests`; a method without an attack fails |
| Model and migrations agree | `The_migrations_create_exactly_the_model` |
