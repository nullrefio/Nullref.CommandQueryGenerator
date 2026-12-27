# Nullref.CommandQueryGenerator

**Write a service interface. Get the MediatR queries, commands and handlers for free.**

[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

This repository holds two Roslyn libraries:

| Package | What it does |
|---|---|
| `Nullref.Analyzers.CommandQueryGenerator` | Source generator. Turns attributed service methods into CQRS requests and handlers. |
| `Nullref.Analyzers.DesignRules` | Analyzers. 76 design rules for controllers, services, models, entities and EF Core. |

```mermaid
flowchart LR
    A["IWidgetService<br/>[QueryMethod] / [CommandMethod]"] -->|compile time| B[Source generator]
    B --> C["GetIdsWidgetQuery + handler"]
    B --> D["CreateWidgetCommand + handler"]
    C --> E[IMediator.Send]
    D --> E
    E --> F[Your WidgetService]
```

## Install

Both packages are on the Nullref feed, not nuget.org.

```powershell
dotnet nuget add source https://nuget.nullref.io/index.json --name nullref
```

```powershell
dotnet add package Nullref.Analyzers.CommandQueryGenerator
```

```powershell
dotnet add package MediatR.Extensions.Microsoft.DependencyInjection --version 11.1.0
```

If you use package source mapping, map `Nullref.*` to the `nullref` source.

> **Use MediatR 11.** With MediatR 12 or later, a command that returns nothing (`Task`) does not compile.

## Quick start

Turn on `ImplicitUsings` in your project, because generated code relies on it for `List<>`, `Task<>` and `Guid`.

**1. Describe your service.** Name the interface `I{Object}Service`, here `IWidgetService`.

```csharp
using Nullref.Analyzers.CommandQueryGenerator;

namespace MyCompany.App.Widget
{
    public interface IWidgetService
    {
        [QueryMethod("GetIds")]
        Task<List<Guid>> GetIdsAsync();

        [CommandMethod("Create")]
        Task<Guid> CreateAsync(WidgetModel model);

        [CommandMethod("Delete")]
        Task DeleteAsync(Guid id);
    }
}
```

**2. Implement it** as you normally would, and register it with your container.

**3. Send the generated requests.**

```csharp
using MyCompany.App.Commands;
using MyCompany.App.Queries;

services.AddSingleton<IWidgetService, WidgetService>();
services.AddMediatR(typeof(Program));   // the assembly that holds the interface

var id = await mediator.Send(new CreateWidgetCommand(new WidgetModel { Name = "Sprocket" }));
var ids = await mediator.Send(new GetIdsWidgetQuery());
await mediator.Send(new DeleteWidgetCommand(id));
```

## What gets generated

| You write | You get | Namespace |
|---|---|---|
| `[QueryMethod("GetIds")]` on `IWidgetService` | `GetIdsWidgetQuery` and its handler | `MyCompany.App.Queries` |
| `[CommandMethod("Create")]` on `IWidgetService` | `CreateWidgetCommand` and its handler | `MyCompany.App.Commands` |

- The class name is the alias, then the object name, then `Query` or `Command`. Without an alias the method name is used,
  so `GetIdsAsync` becomes `GetIdsAsyncWidgetQuery`.
- The namespace is the interface's namespace with its last part replaced by `Queries` or `Commands`.
- Request classes are public and sealed, with one property per method parameter. Handlers are internal.
- Reference-type parameters are null-checked in the request constructor.

### Validated models

If a parameter implements `IValidatableObject`, the request constructor calls `Validate()` on it.
Add this extension once, in the global namespace:

```csharp
using System.ComponentModel.DataAnnotations;

public static class ValidationExtensions
{
    public static void Validate(this IValidatableObject model) =>
        Validator.ValidateObject(model, new ValidationContext(model), validateAllProperties: true);
}
```

## Design rules

```powershell
dotnet add package Nullref.Analyzers.DesignRules
```

The rules are opinionated and most are **errors**, so an existing project will likely stop building until it complies.
Many look for types in `Nullref.*` namespaces, such as `IEntity` and `IModel`.

| Area | Examples |
|---|---|
| Controllers | Lowercase kebab-case routes, one `[FromBody]` per endpoint, `[SwaggerOperation]` on every endpoint |
| Services | Validate the model first, use `IDateService` instead of `DateTime.UtcNow` |
| Models | `[MaxLength]` on strings, `[Required]` matching nullability |
| Entities and EF Core | `Guid` primary keys, no lazy loading, no banned fluent configuration |
| Hosting | Parameterless service installers, no tenant context in recurring jobs |

See [all rules](docs/design-rules.md). Change a rule's severity in `.editorconfig`:

```ini
dotnet_diagnostic.NR0003.severity = warning
```

## Build from source

You need the .NET 10 SDK or later.

```powershell
dotnet test src/Nullref.CommandQueryGenerator.sln
```

Maintainers publish with [publish.ps1](publish.ps1), which needs the `Nullref.Common` repository next to this one.

## License

[MIT](LICENSE)
