# Design rules

Rules in `Nullref.Analyzers.DesignRules`. Change a severity with `dotnet_diagnostic.<ID>.severity` in `.editorconfig`.


## Endpoints, models and lifetimes

| ID | Severity | Rule |
|---|---|---|
| NR0001 | Error | Endpoint parameter missing [Required] |
| NR0002 | Error | Endpoint parameter missing a binding attribute |
| NR0003 | Error | Endpoint missing [SwaggerOperation] |
| NR0004 | Error | [FromBody] is not allowed on a GET endpoint parameter |
| NR0005 | Error | Multiple [FromBody] parameters on endpoint |
| NR0006 | Error | [FromBody] parameter must be a reference type |
| NR0007 | Error | Enum name must end with 'Constants' |
| NR0008 | Error | IEntity string property missing max-length annotation |
| NR0009 | Error | IEntity non-nullable value type property missing [Required] |
| NR0010 | Error | IModel property must not use DateTime |
| NR0011 | Error | IModel LocalDate property missing [LocalDateRange] |
| NR0012 | Error | IModel LocalDateTime property missing [LocalDateTimeRange] |
| NR0013 | Error | [Searchable] property must be of type string |
| NR0014 | Error | Class ending with 'ReferenceModel' must implement IReferenceModel |
| NR0015 | Error | IModel non-nullable string property missing [Required] |
| NR0016 | Error | IModel nullable string property must not have [Required] |
| NR0017 | Error | Nullable value type property must not have [Required] |
| NR0018 | Error | INotification type must have an explicit constructor |
| NR0019 | Error | [ScopedLifetime] constructor parameter must be an interface or approved class |
| NR0020 | Error | ITaskItem type must be decorated with [ScopedLifetime] and the name must end with 'Task' |
| NR0021 | Error | IRecurringJob type must be decorated with [ScopedLifetime] and the name must end with 'Job' |
| NR0022 | Error | IModel type must implement IValidatableObject |
| NR0023 | Error | ISearchCriteria type must implement IValidatableObject |
| NR0024 | Error | Controller missing [Route] attribute |
| NR0025 | Error | IModel non-nullable value type property missing [Required] |
| NR0026 | Error | ServiceBase-derived type must be decorated with [ScopedLifetime] or [NoLifetime] |
| NR0027 | Error | IModel ToString() override missing [ExcludeFromCodeCoverage] |
| NR0028 | Error | Do not use ExecuteUpdate directly |
| NR0029 | Error | Do not use ExecuteDelete directly |
| NR0030 | Error | HttpClient must not be injected via constructor, use IHttpClientFactory instead |
| NR0031 | Error | `ILogger<T>` must not be injected via constructor; use ILogger instead |

## Entities

| ID | Severity | Rule |
|---|---|---|
| NR0032 | Error | Entity primary key must be a Guid with [PrimaryKeyExtended] and an internal setter |
| NR0033 | Error | [Key] is not allowed on entities |
| NR0034 | Error | Entity must declare a nested 'public readonly struct MaxLengthValues' |
| NR0035 | Error | [MaxLength] must use the matching MaxLengthValues constant |
| NR0036 | Error | [ModelIgnore] string property missing max-length annotation |
| NR0037 | Error | Relationships must not be configured with annotations on entities |
| NR0038 | Error | Navigation property must be virtual |
| NR0039 | Error | Collection navigation must be named '{Entity}List' and typed `ICollection<T>` or `List<T>` |
| NR0040 | Warning | Foreign key property missing [Indexed] |
| NR0042 | Error | Non-nullable jsonb or array property missing [Required] |

## Enums

| ID | Severity | Rule |
|---|---|---|
| NR0044 | Error | Enum member must declare an explicit value |
| NR0045 | Error | Enum must be int-backed |
| NR0046 | Error | Enum values must not be reused |

## Data context

| ID | Severity | Rule |
|---|---|---|
| NR0049 | Error | Entity configuration class must be internal |
| NR0050 | Error | Banned fluent EF Core configuration call |
| NR0052 | Error | Map jsonb columns with PropertyJson or PropertyJsonNeverNull |
| NR0053 | Error | Lazy-loading proxies must be disabled |
| NR0054 | Error | DbSet must be 'public virtual `DbSet<X>` X { get; protected set; }' |
| NR0055 | Error | Override both SaveChanges and SaveChangesAsync |
| NR0056 | Error | base.OnModelCreating must be the last statement |

## Services

| ID | Severity | Rule |
|---|---|---|
| NR0059 | Error | Service method must not use the 'Async' suffix |
| NR0060 | Error | Service method must not repeat the feature name |
| NR0061 | Error | IServiceConfiguration must be the first constructor parameter |
| NR0062 | Error | Do not inject a dependency the configuration bundle already provides |
| NR0065 | Error | Service method must validate its model first |
| NR0067 | Error | Use IDateService.CurrentDate instead of DateTime.UtcNow |
| NR0068 | Warning | Service method must not return null |

## Models

| ID | Severity | Rule |
|---|---|---|
| NR0076 | Error | Do not trim an [AutoTrim] property |
| NR0078 | Error | Model must not reference an entity type |
| NR0079 | Error | IModel string property missing [MaxLength] |
| NR0080 | Error | IModel enum property missing [EnumDataType] |
| NR0082 | Error | [ReadOnly(true)] model setters must be internal |
| NR0083 | Error | [ReadOnly(true)] model must not be used as input |
| NR0084 | Error | [AutoTrim] requires an IValidatableObject type |
| NR0085 | Error | Query model must implement IModel |

## Controllers

| ID | Severity | Rule |
|---|---|---|
| NR0088 | Error | Controller must derive from AppControllerBase |
| NR0090 | Error | Action name must start with the prefix for its HTTP verb |
| NR0091 | Error | Action must return `Task<ActionResult<T>>` or `Task<ActionResult>` |
| NR0092 | Error | Controllers inject only ILoggerFactory and IMediator |
| NR0094 | Error | Action parameter must be an IModel or ISearchCriteria |
| NR0095 | Error | Routes must be lowercase kebab-case |
| NR0096 | Error | Query model must not redeclare a route parameter |
| NR0098 | Error | Multipart upload action must declare [Consumes("multipart/form-data")] |

## Hosting

| ID | Severity | Rule |
|---|---|---|
| NR0099 | Error | Service installers must have only a parameterless constructor |
| NR0102 | Warning | Recurring jobs must not use a tenant context |
