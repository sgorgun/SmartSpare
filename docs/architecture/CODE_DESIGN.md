# SmartSpare — Code design: layers and SOLID

How the code is layered inside a module and how it applies the five SOLID principles, each with one real example on
`main` (#62; backend rubric, minimum "Application architecture" and "Design principles (SOLID)"). The architecture is in
[ARCHITECTURE_DECISIONS.md](ARCHITECTURE_DECISIONS.md) section 3; the tests named below fail the build when the rules are
broken.

## Layers

```mermaid
flowchart TB
    Host["Host / service host / gateway<br/>(composition root)"] --> Installer["Module installer<br/>(the module's only public type)"]
    Installer --> Features["Features/&lt;UseCase&gt;<br/>command, handler, validator, endpoint"]
    Features --> Domain["Domain<br/>aggregates, value objects, rules"]
    Features --> Infra["Infrastructure<br/>DbContext, readers, SQL, consumers"]
    Infra --> Domain
    Features --> Contracts["Other modules' *.Contracts<br/>events, narrow queries"]
    Domain --> Kernel["SharedKernel<br/>Entity, Result, Error"]
```

| Arrow, or the absence of one | Enforced by |
|---|---|
| A module references only BuildingBlocks and other modules' Contracts, never an implementation | `ModuleBoundaryTests.Module_ReferencesOnlyBuildingBlocksAndContracts`, `Module_DoesNotDependOnOtherModulesImplementation` |
| Domain knows neither EF Core nor ASP.NET Core | `ModuleBoundaryTests.Domain_DoesNotDependOnEfCoreOrAspNetCore` |
| Contracts reference only the SharedKernel | `ModuleBoundaryTests.Contracts_ReferenceOnlySharedKernel` |
| The installer is the module's only public type | `ModuleBoundaryTests.Module_ExposesOnlyItsInstaller` |
| Readers (query handlers) live in Infrastructure, not in Features | `ReadModelPlacementTests.Query_handlers_live_in_Infrastructure` |
| No module knows the topology (YARP, RabbitMQ, a host) | `TopologyBoundaryTests.Module_ReferencesNoTopologyConcern` |
| The browser gets the public contract only | `ModuleBoundaryTests.WebClient_ReferencesOnlyApiContracts` |

## SOLID, one example each

**Single responsibility.** One use case is one folder with one handler: `Features/GetPart/GetPart.cs` in Inventory reads one
part, and nothing else; transfers keep their commands, queries and requests apart
([`Features/Transfers`](../../src/Modules/Inventory/SmartSpare.Modules.Inventory/Features/Transfers)). Validation, logging
and transactions are not in the handlers but in decorators (next point).

**Open/closed.** Cross-cutting behaviour is added around handlers without changing them:
[`ValidationDecorator`](../../src/BuildingBlocks/SmartSpare.Infrastructure/Messaging/Decorators/ValidationDecorator.cs),
[`LoggingDecorator`](../../src/BuildingBlocks/SmartSpare.Infrastructure/Messaging/Decorators/LoggingDecorator.cs) and
[`TransactionDecorator`](../../src/BuildingBlocks/SmartSpare.Infrastructure/Messaging/Decorators/TransactionDecorator.cs)
wrap every `ICommandHandler`/`IQueryHandler`, registered once in
[`HandlerRegistration`](../../src/BuildingBlocks/SmartSpare.Infrastructure/Messaging/HandlerRegistration.cs). A new use
case gets all three by implementing the interface; a new concern is a new decorator. The read cache (ADR 0036) and the
catalogue mechanism (ADR 0025: one `CatalogDefinition` per catalogue, one `CatalogService` for all) follow the same rule.

**Liskov substitution.** Every `Error` can stand where an `Error` is expected:
[`ValidationError`](../../src/BuildingBlocks/SmartSpare.SharedKernel/ValidationError.cs) is an `Error` with its fields
listed, and [`ResultHttpExtensions`](../../src/BuildingBlocks/SmartSpare.Infrastructure/Http/ResultHttpExtensions.cs) turns
any of them into a ProblemDetails, adding the field list when it has one. On a larger scale, `IRolePermissions` has two
implementations, the in-process `RolePermissionReader` (local `SmartSpare.Host`) and `HttpRolePermissions` (gateway over HTTP), and the
BFF works the same with either: one principal everywhere (ADR 0016).

**Interface segregation.** The interfaces are small and specific:
[`ICommandHandler`, `IQueryHandler`](../../src/BuildingBlocks/SmartSpare.Infrastructure/Messaging/Abstractions.cs) have
one method each; [`IModuleInstaller`](../../src/BuildingBlocks/SmartSpare.Infrastructure/Modules/IModuleInstaller.cs) has
`AddServices` and `MapEndpoints`, with the optional parts as default methods; a module's Contracts expose narrow queries
(for example `IRolePermissions`, `ICredentialVerifier`), never a repository of another module.

**Dependency inversion.** Modules depend on abstractions, and the hosts compose the implementations: a module talks to
another through its `*.Contracts` (integration events, narrow query interfaces), and the host chooses the implementation
(HTTP or RabbitMQ in the services, in process in the local `SmartSpare.Host`, ADR 0015). `ModuleComposition.AddModules` installs every
module the same way in every host; time comes from `TimeProvider`, so tests replace the clock.
