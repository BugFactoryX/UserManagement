<p align="center">
  <img src="docs/assets/user-management-banner.svg" width="900" alt="UserManagement banner illustrating profile management, CSV storage and XML export">
</p>

<h1 align="center">UserManagement</h1>

<p align="center">
  Manage user profiles in a Telerik grid and export filtered results as XML.
  This .NET 10 Blazor Interactive Server demo uses cookie authentication, CQRS, and local CSV storage.
</p>

<p align="center">
  <a href="https://dotnet.microsoft.com/en-us/download/dotnet/10.0"><img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4"></a>
  <a href="Presentation/UserManagement.Web"><img alt="UI: Blazor Interactive Server" src="https://img.shields.io/badge/UI-Blazor%20Interactive%20Server-275DAD"></a>
  <a href="Infrastructure/UserManagement.Infrastructure/Persistence"><img alt="Storage: CSV" src="https://img.shields.io/badge/Storage-CSV-087A70"></a>
  <a href="Tests/UserManagement.Tests.Integration"><img alt="Testing: xUnit" src="https://img.shields.io/badge/Testing-xUnit-36566E"></a>
</p>

<p align="center">
  <a href="#local-development">Quick start</a> ·
  <a href="#features">Features</a> ·
  <a href="#architecture">Architecture</a> ·
  <a href="#testing">Testing</a> ·
  <a href="#project-documentation">Documentation</a>
</p>

## Features

| Area | What you can do |
| --- | --- |
| User management | Create, edit, and delete profiles. Filter, sort, and page through users in a Telerik grid. |
| Authentication and authorization | Sign in and out with cookies. The server checks access to user pages and operations, enforces session expiration, and limits sign-in attempts. |
| XML export | Download the filtered, sorted result set, including matches beyond the current grid page. |
| CSV storage | Store profiles and hashed credentials locally. FileDb coordinates profile and credential writes, supports recovery from interrupted saves, and records committed user creation, profile updates, password changes and deletions in the audit file. |

## Local development

Install Git and the .NET 10 SDK. [Git](https://git-scm.com/downloads) · [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)

- **Package restore** requires the versions in the [Web project](Presentation/UserManagement.Web/UserManagement.Web.csproj), including Telerik UI for Blazor 12.3.0. Configure NuGet.org and the [Telerik feed](https://www.telerik.com/blazor-ui/documentation/installation/nuget) in your user-level NuGet settings, or use a cache containing the required packages. For the feed, use `api-key` as the username and an authorized Telerik NuGet API key as the password.
- **License activation** uses a separate Telerik license key for build and test. On Windows, place `telerik-license.txt` under `%AppData%\Telerik` or set `TELERIK_LICENSE_PATH` to the key file. Supply the applicable MediatR key via `MediatR__LicenseKey`. Keep credentials and keys outside the repository. [Telerik licensing](https://www.telerik.com/blazor-ui/documentation/installation/license-key) · [MediatR 14](https://www.nuget.org/packages/MediatR/14.0.0)

```shell
git clone https://github.com/BugFactoryX/UserManagement.git
cd UserManagement
dotnet restore UserManagement.slnx
dotnet run --project Presentation/UserManagement.Web/UserManagement.Web.csproj --launch-profile http
```

Open [localhost:5190](http://localhost:5190). On a fresh Development run, use `admin@example.test` and the demo password defined in the [Development seeder](Infrastructure/UserManagement.Infrastructure/Persistence/Seeding/SeedGenerator.cs). Filter the Users grid and select **Export XML**.

### Data and configuration

Development seeds demo users when both the profile and credential stores are empty. It uses `App_Data/` under the Web build output. Existing accounts keep their original usernames. Use disposable data for local runs. [Development settings](Presentation/UserManagement.Web/appsettings.Development.json)

For deployment, set `FileDb__UsersPath`, `FileDb__CredentialsPath`, `FileDb__UserAuditPath`, and `FileDb__Delimiter`. Keep the files outside the repository and public web root, give one application process exclusive use of the store, and serve the app over HTTPS. Production requires a pre-provisioned account and applicable Telerik and MediatR licenses. [Deployment prerequisites and configuration](docs/architecture.md#deployment-prerequisites)

## Architecture

The demo follows Clean Architecture with feature-oriented Application and Web projects. The Web project connects the Blazor UI and cookie endpoints to MediatR commands and queries. FluentValidation checks requests in Application, and Infrastructure implements the storage and authentication contracts. [Feature organization](docs/architecture.md#feature-organization)

```mermaid
flowchart LR
    Web["Web · Blazor and Telerik"] --> Application["Application · MediatR and validation"]
    Web --> Infrastructure["Infrastructure · FileDb and credentials"]
    Infrastructure --> Application
    Application --> Domain["Domain"]
    Infrastructure --> Domain
```

| Project | Responsibility |
| --- | --- |
| [Web](Presentation/UserManagement.Web) | Interactive pages, HTTP endpoints, cookies, and authorization. |
| [Application](Core/UserManagement.Application) | Commands, queries, request validation, and persistence contracts. |
| [Domain](Core/UserManagement.Domain) | Profile, credential, and audit models. |
| [Infrastructure](Infrastructure/UserManagement.Infrastructure) | CSV persistence and recovery, PBKDF2 password hashing, and Development seeding. |
| [Integration tests](Tests/UserManagement.Tests.Integration) | Application and host behavior on isolated test data. |

## Testing

Run the Release build and the xUnit integration tests from the repository root. The tests cover authentication and sessions, protected user operations, XML export, audit behavior, validation, project boundaries and FileDb recovery using isolated fixtures.

```shell
dotnet build UserManagement.slnx -c Release
dotnet test Tests/UserManagement.Tests.Integration/UserManagement.Tests.Integration.csproj -c Release
```

## Project documentation

- [Architecture and project dependencies](docs/architecture.md#project-dependencies)
- [Repository instructions for implementation and review](AGENTS.md)
- [Engineering guidelines](docs/engineering-guidelines.md)
- [Coding agent setup and compatibility](docs/agent-compatibility.md)

## Related Projects

- [ArchitecturePatterns](https://github.com/BugFactoryX/ArchitecturePatterns) — Compare Clean Architecture with other .NET approaches to dependency and persistence boundaries.
- [DesignPatterns](https://github.com/BugFactoryX/DesignPatterns) — Explore a runnable C# CQRS lesson and related application and data patterns.
