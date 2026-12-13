# UserManagement architecture

## Project dependencies

[`UserManagement.slnx`](../UserManagement.slnx) contains five `net10.0` projects. Arrows below show direct `ProjectReference` dependencies.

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
| [Application](../Core/UserManagement.Application/UserManagement.Application.csproj) | MediatR commands and queries for login, user creation, listing, lookup, update, deletion and XML export. FluentValidation runs via [ValidationBehavior](../Core/UserManagement.Application/Common/Behaviors/ValidationBehavior.cs). Application owns the authentication and persistence ports. |
| [Infrastructure](../Infrastructure/UserManagement.Infrastructure/UserManagement.Infrastructure.csproj) | Implements the ports with CSV-backed persistence and PBKDF2 credential checking. Also owns audit writes and the startup seeder. |
| [Web](../Presentation/UserManagement.Web/UserManagement.Web.csproj) | ASP.NET Core Blazor Web App with Interactive Server rendering, Telerik components and cookie authentication. [`Program.cs`](../Presentation/UserManagement.Web/Program.cs) wires each layer and maps authentication endpoints and Razor components. |
| [Integration tests](../Tests/UserManager.Tests.Integration/UserManager.Tests.Integration.csproj) | xUnit and `WebApplicationFactory` exercise the Web host. The fixture also reaches Infrastructure through transitive references to seed and access test data. |

## Runtime paths

- [Login UI](../Presentation/UserManagement.Web/Components/Pages/Authentication/Login.razor) submits a browser form through [`auth.js`](../Presentation/UserManagement.Web/wwwroot/auth.js) to `POST /auth/signin`. [Authentication endpoints](../Presentation/UserManagement.Web/Endpoints/AuthenticationEndpoints.cs) use the Application login request and the [Web cookie service](../Presentation/UserManagement.Web/Services/Authentication/WebCookieAuthService.cs) to issue a cookie. `POST /auth/signout` clears it through the same service. Razor Interactive Server events run over the Blazor SignalR circuit. The HTTP response owns cookie header changes.
- [User pages](../Presentation/UserManagement.Web/Components/Pages/Users/) use the Application use cases through MediatR. The [grid](../Presentation/UserManagement.Web/Components/Pages/Users/Components/UsersGrid.razor) applies its filters and sort to the XML export input. The [Application export handler](../Core/UserManagement.Application/Features/Users/Queries/ExportUsersXml/ExportUsersXmlHandler.cs) generates the result and the Web client starts the download through JS interop.
- [FileDbContext](../Infrastructure/UserManagement.Infrastructure/Persistence/Context/FileDbContext.cs) serializes access with a process-local `SemaphoreSlim`. Credential and profile writes replace individual CSV files using temporary and backup files. The [user repository](../Infrastructure/UserManagement.Infrastructure/Persistence/Repositories/FileUserRepository.cs) appends audit records on update and delete after the data writes. [SeedDataHostedService](../Infrastructure/UserManagement.Infrastructure/SeedGenerators/SeedDataHostedService.cs) invokes the seeder as part of Web startup. The [seeder](../Infrastructure/UserManagement.Infrastructure/SeedGenerators/SeedGenerator.cs) skips seeding when credentials or profiles already exist.

## Configuration and local data

| Input | Checked-in behavior |
| --- | --- |
| [Web `appsettings.json`](../Presentation/UserManagement.Web/appsettings.json) | Base logging and host settings. |
| [Web `appsettings.Development.json`](../Presentation/UserManagement.Web/appsettings.Development.json) | Development logging and `FileDb` settings. The three configured relative paths are `App_Data/credentials.csv`, `App_Data/users.csv` and `App_Data/user_audit.csv`. |
| [Launch profiles](../Presentation/UserManagement.Web/Properties/launchSettings.json) | The `http` and `https` profiles select `Development` and listen on loopback. |
| [Infrastructure registration](../Infrastructure/UserManagement.Infrastructure/DependencyInjection/ServiceCollectionExtensions.cs) | Binds `FileDb` to [`FileDbOptions`](../Infrastructure/UserManagement.Infrastructure/Persistence/Options/FileDbOptions.cs), requires nonempty paths and a delimiter at startup, and resolves relative Web settings against `AppContext.BaseDirectory`. The options type defaults to UTF-8 without a BOM. The CSV readers take a configured delimiter and the writers emit semicolons. |
| [Test factory](../Tests/UserManager.Tests.Integration/Infrastructore/CustomWebApplicationFactory.cs) | Selects the `Test` environment, substitutes test authentication and sets relative `App_Data_Test/` paths through a test-specific options override. The test process resolves those paths from its working directory. [`ApiFixture`](../Tests/UserManager.Tests.Integration/Fixtures/ApiFixture.cs) exercises host startup and prepares data. |

Use the [FileDb instructions](../Infrastructure/UserManagement.Infrastructure/Persistence/AGENTS.md) for storage or seeding changes. The current [login tests](../Tests/UserManager.Tests.Integration/Features/Authentication/Login/LoginTests.cs) assert sign-in redirects and cookie behavior. The [create-user test](../Tests/UserManager.Tests.Integration/Features/Users/Create/CreateUserTests.cs) sends a request and checks its status. Consult the tests' assertions before claiming coverage for a feature.

## Existing controls

| Control | Scope |
| --- | --- |
| .NET SDK and MSBuild | Compile the declared project references and emit nullable diagnostics. Project files enable nullable analysis and implicit usings. The dependency policy in this guide is reviewed against the declared graph. |
| Web runtime | Registers authentication, authorization and antiforgery middleware. Application validation runs on requests with registered validators, and FileDb required paths and delimiter are validated on startup. |
| Tests | The xUnit project supplies executable checks when invoked. A test file counts as coverage only when an applicable test is discoverable and exercises the contract. |
| Git | [`.gitignore`](../.gitignore) covers build outputs and IDE files. [`.gitattributes`](../.gitattributes) sets automatic text normalization. Keep generated output and local data out of changes. [Vendored Bootstrap](../Presentation/UserManagement.Web/wwwroot/lib/bootstrap/dist/) is tracked. |

The checked-in tree has no CI workflow, custom analyzer configuration, architecture tests, active repository hook or CODEOWNERS file. Remote branch protection and required status checks are managed outside this checkout and their state requires separate evidence.
