# UserManagement architecture

## Project dependencies

[`UserManagement.slnx`](../UserManagement.slnx) has five `net10.0` projects. The diagram shows direct project references.

```mermaid
flowchart TD
    Integration[Integration tests] --> Web[Presentation / Web]
    Web --> Application[Core / Application]
    Web --> Infrastructure[Infrastructure]
    Infrastructure --> Application
    Infrastructure --> Domain[Core / Domain]
    Application --> Domain
```

| Project | Responsibility and evidence |
| --- | --- |
| [Domain](../Core/UserManagement.Domain/UserManagement.Domain.csproj) | User, profile, credential and audit entities and change types. |
| [Application](../Core/UserManagement.Application/UserManagement.Application.csproj) | MediatR use cases, request and response contracts, validation and the authentication and persistence ports. |
| [Infrastructure](../Infrastructure/UserManagement.Infrastructure/UserManagement.Infrastructure.csproj) | CSV storage and recovery, PBKDF2 credential verification, audit writes and Development seeding. |
| [Web](../Presentation/UserManagement.Web/UserManagement.Web.csproj) | Blazor Interactive Server with Telerik components, HTTP authentication endpoints, authorization and transport mapping. [Program](../Presentation/UserManagement.Web/Program.cs) is the composition root. |
| [Integration tests](../Tests/UserManagement.Tests.Integration/UserManagement.Tests.Integration.csproj) | xUnit and `WebApplicationFactory` exercise the application, actual cookie authentication, FileDb and selected Razor component behavior. Tests access inner-layer contracts through the Web project reference. |

## Feature organization

Application and Web keep related use cases and presentation code together within their respective layers. Infrastructure groups the credential and storage implementations by responsibility.

```text
Core/UserManagement.Application/
  Abstractions/                  Authentication and persistence ports
  Common/                        Result and request validation pipeline
  Features/
    Authentication/Login/        Command, handler, response, validator, mapping
    Users/
      Commands/{Create,Update,Delete}/
      Queries/{GetAll,GetById,ExportUsersXml}/
      UserMappings.cs
      UserInputRules.cs
Infrastructure/UserManagement.Infrastructure/
  Authentication/                Credential verification and account attempt limit
  Persistence/
    Context/                     File access, gate and paired recovery
    Csv/                         CSV serializers and representation checks
    Mappers/                     Storage model conversions and audit snapshots
    Records/
    Repositories/                Users, credentials and audit
    Seeding/
Presentation/UserManagement.Web/
  Components/                    Shell, layouts and shared error pages
  Features/
    Authentication/              Login, logout, endpoints, cookies and sessions
    Users/                       List, editor, grid, confirmation and view mappings
Tests/UserManagement.Tests.Integration/
  Architecture/
  Features/{Authentication,Users,Persistence}/
  Hosting/
  Fixtures/
  TestData/
```

Follow the [structure and boundary rules](engineering-guidelines.md#boundaries-and-structure) when changing a feature or a project reference.

## Runtime paths

### Sign-in and protected requests

```mermaid
sequenceDiagram
    participant Browser
    participant Web as HTTP and Blazor
    participant App as MediatR
    participant Auth as Authentication
    participant Store as FileDb
    Browser->>Web: POST /auth/signin with antiforgery token
    Web->>Web: Check client IP limit
    Web->>App: LoginCommand
    App->>Auth: Verify credentials and account attempt allowance
    Auth->>Store: Find unique profile and credential pair
    Auth-->>App: User or generic failure
    App-->>Web: Login result and credential version
    Web-->>Browser: Cookie and local redirect on success
    Browser->>Web: Protected page or circuit action
    Web->>Auth: Validate active session and credential version
    Auth->>Store: Read the current user
    Web->>App: Authorized user operation
    App->>Store: Execute the use case
```

The [login page](../Presentation/UserManagement.Web/Features/Authentication/Login.razor) submits a browser form using [auth.js](../Presentation/UserManagement.Web/wwwroot/auth.js). [AuthenticationEndpoints](../Presentation/UserManagement.Web/Features/Authentication/AuthenticationEndpoints.cs) validates both auth POSTs with antiforgery. The sign-in endpoint and the login page share `LocalDestination`. It preserves valid local destinations and sends users to `/users` when the requested target is missing, invalid, external or resolves to either login route (`/` or `/login`). Cookie changes happen in the HTTP response through [WebCookieAuthService](../Presentation/UserManagement.Web/Features/Authentication/WebCookieAuthService.cs).

The default policy allows authenticated users to manage profiles. The application has no separate role-management or public registration feature. [Protected MediatR requests](../Presentation/UserManagement.Web/Features/Authentication/UserManagementAuthorizationBehavior.cs) check the same trusted session and authorization policy before executing the six user use cases. This guard covers interactive events as well as requests to protected pages.

[UserSessions](../Presentation/UserManagement.Web/Features/Authentication/UserSessions.cs) keeps a bounded in-memory session store (4,096 entries) with an eight-hour maximum lifetime and 30-minute idle deadline. The [server authentication-state provider](../Presentation/UserManagement.Web/Features/Authentication/UserSessionAuthenticationStateProvider.cs) revalidates the circuit every minute. Protected operations verify the credential again before dispatch. Password changes, username changes, deletion and explicit sign-out invalidate old access. An operation that already passed authorization may finish in flight. A process restart discards its sessions.

The [IP limiter](../Presentation/UserManagement.Web/Features/Authentication/SignInIpLimit.cs) allows ten sign-in requests per minute per source address. [LoginFailureLimiter](../Infrastructure/UserManagement.Infrastructure/Authentication/LoginFailureLimiter.cs) restricts an account for five minutes after five failed attempts. Both limit their tracked state to 4,096 entries. The [password hasher](../Infrastructure/UserManagement.Infrastructure/Authentication/Passwords/PasswordHasher.cs) writes salted PBKDF2-HMAC-SHA256 hashes with 600,000 iterations and verifies supported existing hashes up to the 1,000,000-iteration bound. Login failure messages are generic.

### User management and export

The [Users feature](../Presentation/UserManagement.Web/Features/Users/) uses `/users`, `/users/new` and `/users/{id:guid}`. Profile editing uses a blank password field and the profile version returned by the query. A blank value preserves the existing hash. New passwords are hashed when requested. Concurrent edits use the existing optimistic profile-version check. The login and profile form inputs update their model immediately so a rapid submit cannot use a delayed field value.

[UserInputRules](../Core/UserManagement.Application/Features/Users/UserInputRules.cs) defines the requirements for new or changed values. Usernames have 3–50 characters consisting of letters, digits, or the characters `.`, `_`, `-`, and `@`. New passwords have 8–128 characters including upper- and lowercase letters and a digit. The length checks use .NET UTF-16 code units. A letter outside the Basic Multilingual Plane takes two units. Birth dates must be within 120 years through today. Updates can retain unchanged legacy usernames, birth dates and existing unsupported XML characters. Login retains the separate legacy-compatible input bounds defined by its [validator](../Core/UserManagement.Application/Features/Authentication/Login/LoginValidator.cs).

The [grid](../Presentation/UserManagement.Web/Features/Users/Components/UsersGrid.razor) applies its filters and sort to the complete set of rows. The [export use case](../Core/UserManagement.Application/Features/Users/Queries/ExportUsersXml/) produces UTF-8 XML containing user profile fields. Unrepresentable legacy characters cause a controlled export error. The browser starts a download through [download.js](../Presentation/UserManagement.Web/wwwroot/js/download.js). Profile responses, editor models and XML exports carry no stored password hashes.

## FileDb and audit consistency

[FileDbContext](../Infrastructure/UserManagement.Infrastructure/Persistence/Context/FileDbContext.cs) holds a process-local gate across recovery, reads and writes. The [user repository](../Infrastructure/UserManagement.Infrastructure/Persistence/Repositories/FileUserRepository.cs) checks identity joins and username uniqueness under that boundary. New IDs are nonempty and unique. Username comparisons are ordinal case-insensitive. Ambiguous legacy usernames or user IDs cannot authenticate. Invalid or duplicate IDs also prevent ambiguous list or mutation results. Incomplete legacy pairs are preserved for explicit owner resolution.

```mermaid
flowchart TD
    A[Acquire FileDb gate] --> B[Recover any published marker]
    B --> C[Read and validate both CSV files]
    C --> D[Apply mutation and version checks]
    D --> E[Stage new files and previous contents]
    E --> F[Publish recovery marker]
    F --> G[Replace credentials and profiles]
    G --> H[Remove marker to commit]
    F -. Interrupted write .-> R[Restore previous pair on recovery]
    G -. Replacement failure .-> R
    H --> I[Append committed audit events separately]
```

[FileDbPairWrite](../Infrastructure/UserManagement.Infrastructure/Persistence/Context/FileDbPairWrite.cs) stages temporary files, preserves previous bytes in a recovery marker, and retains per-file backups. Marker removal commits the pair. If replacing either file fails after marker publication, restoration is attempted under the same gate. A remaining marker prevents later user reads or writes until recovery succeeds. Cancellation is safe before publication. After publication the pair is completed or restored independently of caller cancellation.

These guarantees require one application process with exclusive access to the data and recovery paths. The implementation uses local filesystem replacement and flush operations. Cross-process access, manual file changes during use and storage-level power-loss behavior are outside the verified guarantee.

The [audit writer](../Infrastructure/UserManagement.Infrastructure/Persistence/Repositories/Audit/FileAuditWriter.cs) records `Create`, `UpdateProfile`, `ChangePassword` and `DeleteUser` events for committed repository mutations. A combined profile and password change records two events. A write that leaves the canonical stored data unchanged records no event. New record values are normalized through the same serializers used for reading, after their raw CSV representation is validated. The Web authorization behavior supplies the verified initiator for the duration of a request. Direct internal repository maintenance uses `system`. Initial Development or test seeding establishes fixture data without user audit events.

The [audit serializer](../Infrastructure/UserManagement.Infrastructure/Persistence/Csv/AuditCsvSerializer.cs) preserves the existing column order and Base64-encoded UTF-8 JSON snapshots. Snapshots exclude passwords and hashes. The audit append occurs after the data pair commits and can fail independently. The caller receives a committed-write audit error and must reload before retrying. Audit rows can follow the timing of concurrent append operations. An observed partial append is rolled back when the file permits it, and an incomplete audit tail requires explicit recovery. A process interruption can still leave audit events missing or incomplete.

## Configuration and local data

| Input | Effective behavior |
| --- | --- |
| [Web appsettings.json](../Presentation/UserManagement.Web/appsettings.json) | Base logging and host settings. Configure host restrictions for deployment. |
| [Development settings](../Presentation/UserManagement.Web/appsettings.Development.json) | FileDb paths under `App_Data/` and the semicolon delimiter. The [startup seeder](../Infrastructure/UserManagement.Infrastructure/Persistence/Seeding/) creates demo users only in Development, when both user and credential stores are empty. |
| [Launch profiles](../Presentation/UserManagement.Web/Properties/launchSettings.json) | Use the Development environment and loopback HTTP or HTTPS addresses. |
| [FileDb registration](../Infrastructure/UserManagement.Infrastructure/DependencyInjection/ServiceCollectionExtensions.cs) | Binds required paths, delimiter and encoding with startup checks. Relative paths resolve against `AppContext.BaseDirectory`. The three data paths and reserved recovery paths must be distinct. The [Web registration](../Presentation/UserManagement.Web/DependencyInjection/ServiceCollectionExtensions.cs) rejects local storage paths within the public web root. |
| [Forwarded-header configuration](../Presentation/UserManagement.Web/Program.cs) | Accepts `Web:TrustedProxies` as explicit proxy IP addresses and processes one trusted hop. Unrestricted forwarded-header mode is rejected. |
| [Test factory](../Tests/UserManagement.Tests.Integration/Hosting/CustomWebApplicationFactory.cs) | Uses isolated absolute paths, an isolated data protection key ring and real cookie authentication. Tests can supply a controlled clock. |

FileDb writes UTF-8 without a BOM by default. Existing Unicode BOMs are recognized for paired CSV reads. Invalid encoded bytes are rejected before writes can replace the original data. Readers and writers use the same configured delimiter and invariant dates. A CSV field containing the delimiter or a line break is rejected because the format has no quoting or escaping. Multi-character delimiters are accepted when row boundaries remain unambiguous. Choose a delimiter such as `;` or `|` that cannot conflict with the fixed identifier, hash and audit formats.

Use the [FileDb instructions](../Infrastructure/UserManagement.Infrastructure/Persistence/AGENTS.md) when working on these contracts. Existing malformed IDs, orphan rows, colliding names and historical audit content require owner-approved data handling. The application performs no automatic repair of those records.

### Deployment prerequisites

Provide `FileDb__CredentialsPath`, `FileDb__UsersPath`, `FileDb__UserAuditPath` and `FileDb__Delimiter` through the deployment configuration. Production starts without demo accounts. Provide an authorized, valid initial profile and credential pair for the first sign-in. Keep the data and reserved recovery files outside the public web root and repository, limit filesystem access and arrange protected backups.

Serve the app over HTTPS with the intended host names. If a proxy terminates TLS, configure only its trusted addresses using `Web__TrustedProxies__0`, `Web__TrustedProxies__1` and so forth. Production cookies require HTTPS. The in-memory session and rate-limit stores are local to the application process. Deployment across multiple processes would require an explicitly designed shared storage and session solution.

Access to the licensed Telerik package versions and applicable Telerik and MediatR entitlements are release prerequisites. Provide Telerik activation to the build environment and the MediatR key through `MediatR__LicenseKey`. Keep actual keys outside the repository. See the [Telerik licensing instructions](https://www.telerik.com/blazor-ui/documentation/deployment/ci-cd-license-key) and [MediatR v14 licensing configuration](https://www.nuget.org/packages/MediatR/14.0.0).

## Existing controls

| Control | Scope |
| --- | --- |
| SDK and MSBuild | Compile the declared project graph and run built-in analysis, including nullable diagnostics. |
| [.editorconfig](../.editorconfig) and .NET formatter | Establish local indentation and whitespace conventions and provide an executable style check. |
| Web and Application runtime | Cookie, authorization, antiforgery, session and validation checks, including validation of the FileDb deployment configuration. |
| [Architecture tests](../Tests/UserManagement.Tests.Integration/Architecture/ArchitectureTests.cs) | Check compiled dependency direction and registration of the server-side guard for every concrete user request. |
| Integration tests | Exercise authentication, sessions, CRUD, export, validation, audit, concurrency, error paths, storage recovery and a Razor detail-route change using synthetic data. |
| Git | [.gitignore](../.gitignore) excludes known local outputs, FileDb local-data directories and reserved artifact patterns. [.gitattributes](../.gitattributes) governs text normalization. [Vendored Bootstrap](../Presentation/UserManagement.Web/wwwroot/lib/bootstrap/dist/) remains under the protected dependency-update rule. |

The checkout has no CI workflow, custom analyzer package, active repository hook, or CODEOWNERS declaration. The executable checks in this repository must be invoked unless an external pipeline supplies them. The repository owner controls remote branch protection and required status checks.
