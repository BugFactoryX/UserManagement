# UserManagement

UserManagement is a .NET 10 Blazor Interactive Server demo and training app. It demonstrates cookie sign-in and sign-out, user listing, creation, editing and deletion, and XML export. The UI uses Telerik, the application uses CQRS with MediatR and FluentValidation, and Infrastructure handles CSV persistence, audit records and startup seeding.

## Local development

Use the .NET 10 SDK or another SDK that supports `net10.0`. Restore requires access to the Telerik packages through an authorized package source or local cache. For Telerik activation, use the license mechanism documented by the vendor. [Telerik NuGet setup](https://www.telerik.com/blazor-ui/documentation/installation/nuget) · [Telerik licensing](https://www.telerik.com/blazor-ui/documentation/installation/license-key)

From the repository root, run the Web project with the local HTTP profile and open `http://localhost:5190`.

```shell
dotnet run --project Presentation/UserManagement.Web/UserManagement.Web.csproj --launch-profile http
```

The Development profile uses CSV files under `App_Data/` relative to the Web output. Use disposable data for local runs. The [build and test commands](AGENTS.md#build-test-and-code-review) cover the solution and the xUnit integration project. See the [configuration and test data paths](docs/architecture.md#configuration-and-local-data) before running against local data.

## Project documentation

- [Architecture and project dependencies](docs/architecture.md)
- [Repository instructions for implementation and review](AGENTS.md)
- [Engineering guidelines](docs/engineering-guidelines.md)
- [Coding agent setup and compatibility](docs/agent-compatibility.md)

## Potential future additions

- **Role-based authorization (RBAC)** and policy-based access control
- **Refresh token rotation** and stronger session security practices
- **Audit trail UI** for browsing historical actions
- **Multi-language (i18n)** support for user-facing screens
