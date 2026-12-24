# UserManagement repository instructions

UserManagement is a .NET 10 Blazor Interactive Server demo for cookie authentication, user management, XML export and CSV storage. `Core/` owns domain models and use cases, `Infrastructure/` owns storage and credentials, `Presentation/` hosts the Web app, and `Tests/` holds integration tests. See the [project map](docs/architecture.md#project-dependencies).

## Rule precedence

Apply execution permissions and implemented checks first, then HARD and STOP_REQUIRED, approved architecture and public contracts, mandatory [engineering guidelines](docs/engineering-guidelines.md), applicable directory instructions, authorized task requirements, and preferences. Apply compatible rules together. Local instructions can add constraints within these boundaries. Rule exceptions require the owner's authorization.

## HARD rules

- **HARD-01** Check the working tree and index before editing. Preserve existing work. Stage, commit, push, merge, or run Git commands that can overwrite or discard work only with explicit permission.
- **HARD-02** Use source, project references, configuration and tests as evidence. Make the smallest coherent change in the owning layer. Reuse existing components and preserve behavior and contracts except as explicitly authorized.
- **HARD-03** Use authorized repositories, data and environments. Edit generated output through its source and vendored Bootstrap only through an authorized dependency update. Keep real credentials and private data out of tracked content, fixtures, logs and agent inputs.
- **HARD-04** Before creating a runtime configuration file, obtain authorization for its exact path. Check existing owners and loaders first.
- **HARD-05** Maintain the affected canonical documentation and report the checks actually run and any remaining gaps.

## STOP_REQUIRED

Pause the affected action when rules conflict, a material business or architecture decision or prerequisite is missing, approval or scope is insufficient, user work or a protected resource is at risk, or an irreversible operation or production credential change lacks authorization. Use the [STOP report](docs/engineering-guidelines.md#stop-report). Continue independent authorized work.

## Task routing

Before implementation or review, identify all affected paths and read applicable directory instructions from the root to each path. Open the sections that apply.

| Task | Read |
| --- | --- |
| C# behavior or refactoring | [C# standards](docs/engineering-guidelines.md#c-standards) |
| Layers, public contracts, files or DI | [Architecture](docs/architecture.md), [boundaries and structure](docs/engineering-guidelines.md#boundaries-and-structure) |
| FileDb storage, audit or seeding | [FileDb instructions](Infrastructure/UserManagement.Infrastructure/Persistence/AGENTS.md), [configuration](docs/architecture.md#configuration-and-local-data) |
| Auth or configuration | [Security and data](docs/engineering-guidelines.md#security-and-data), [configuration rules](docs/engineering-guidelines.md#configuration) |
| Governance or adapter changes | [Governance maintenance](docs/engineering-guidelines.md#governance-maintenance), [agent compatibility](docs/agent-compatibility.md) |

Choose [LIGHT, STANDARD or STRICT](docs/engineering-guidelines.md#workflow) by the highest impact. Use LIGHT for routine local work, STANDARD for ordinary features or refactors, and STRICT for critical business, security, architecture or durable contract changes. HARD applies in each mode.

## Build, test and code review

Run the applicable commands from the repository root with an SDK that supports `net10.0` and the [local prerequisites](README.md#local-development).

```shell
dotnet build UserManagement.slnx
dotnet test Tests/UserManagement.Tests.Integration/UserManagement.Tests.Integration.csproj
```

Apply the [verification and review requirements](docs/engineering-guidelines.md#verification-and-review) to the entire diff and report findings with evidence, impact and file locations.
