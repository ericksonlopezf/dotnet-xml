# ADR-010: Singleton Service Lifetime for Schema Cache and Validator

- **Status:** Accepted (Amended)
- **Date:** 2026-09-02 (Amended: 2026-12-13)
- **Deciders:** EricksonLopez.Xml.Validation Architecture Team

---

## Context

Compiling XML Schema Definition (XSD) files is computationally expensive, involving lexical analysis, AST construction, and symbol table compilation. Instantiating `XmlSchemaCache` or `XmlSchemaValidator` on a per-request (transient/scoped) basis severely degrades throughput.

## Decision

The standard Dependency Injection registration method `services.AddXmlValidation()` registers `IXmlSchemaCache` and `IXmlSchemaValidator` as **Singletons** using `TryAddSingleton`, making the registration **idempotent**:

```csharp
public static IServiceCollection AddXmlValidation(
    this IServiceCollection services,
    Action<XmlValidationOptions>? configure)
{
    ArgumentNullException.ThrowIfNull(services);

    if (configure is not null)
    {
        var validationProbe = new XmlValidationOptions();
        configure(validationProbe); // Fail-fast validation at registration time
        services.PostConfigure(configure);
    }

    services.TryAddSingleton<IXmlSchemaCache, XmlSchemaCache>();
    services.TryAddSingleton<IXmlSchemaValidator>(sp =>
    {
        var cache = sp.GetRequiredService<IXmlSchemaCache>();
        var logger = sp.GetService<ILogger<XmlSchemaValidator>>();
        var optionsAccessor = sp.GetService<IOptions<XmlValidationOptions>>();
        var effectiveOptions = optionsAccessor is not null
            ? optionsAccessor.Value
            : new XmlValidationOptions();
        return new XmlSchemaValidator(cache, effectiveOptions, logger);
    });

    return services;
}
```

### Key Design Decisions

1. **`TryAddSingleton` instead of `AddSingleton`:** The registration is idempotent. If `IXmlSchemaCache` or `IXmlSchemaValidator` is already registered in the container (e.g., a custom decorator or stub for testing), the existing registration takes precedence.
2. **Unified `IOptions<XmlValidationOptions>` pipeline & immutable snapshot:** When `configure` is provided, it is validated immediately (fail-fast) and registered via `services.PostConfigure(configure)` in the standard `Microsoft.Extensions.Options` pipeline. This guarantees that both `IOptions<XmlValidationOptions>` consumers and chained calls (`services.AddXmlValidation()` followed by `services.AddXmlValidation(o => ...)`) observe consistent options, while `XmlSchemaValidator` snapshots the resolved option values into immutable `readonly` fields during singleton construction.

## Consequences

### Positive
- Schemas are compiled once and reused across all incoming HTTP requests and background workers.
- Guarantees $O(1)$ schema lookup with zero redundant compilation overhead.
- Simplifies DI setup with a single extension method call.
- Idempotent registration via `TryAddSingleton` enables safe composition with custom implementations (decorators, mocks).
- Full interoperability with the standard ASP.NET Core `IOptions<XmlValidationOptions>` pipeline.

### Negative
- `XmlSchemaCache` implementations must guarantee thread-safety for concurrent lookups.
- Because `TryAddSingleton` is used, registering a custom `IXmlSchemaValidator` decorator after `AddXmlValidation()` requires explicitly replacing or decorating the descriptor (as shown in Showcase Level 08).
