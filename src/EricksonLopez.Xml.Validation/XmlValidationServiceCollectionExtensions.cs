// Copyright © Erickson Lopez. MIT License.
using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EricksonLopez.Xml.Validation;

/// <summary>
/// Provides extension methods for <see cref="IServiceCollection"/>
/// to register XML schema validation services and caching components.
/// </summary>
public static class XmlValidationServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IXmlSchemaCache"/> and <see cref="IXmlSchemaValidator"/> as singletons
    /// using default <see cref="XmlValidationOptions"/>.
    /// </summary>
    /// <remarks>
    /// Uses <c>TryAddSingleton</c>, so repeated calls safely preserve any existing registrations.
    /// </remarks>
    /// <param name="services">The service collection to register services into.</param>
    /// <returns>The <see cref="IServiceCollection"/> instance so that additional calls can be chained.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static IServiceCollection AddXmlValidation(this IServiceCollection services)
        => AddXmlValidation(services, configure: null);

    /// <summary>
    /// Registers <see cref="IXmlSchemaCache"/> and <see cref="IXmlSchemaValidator"/> as singletons
    /// with configurable <see cref="XmlValidationOptions"/>.
    /// </summary>
    /// <remarks>
    /// Uses <c>TryAddSingleton</c> for service registrations, so repeated calls preserve prior service registrations while applying <c>PostConfigure</c> delegates.
    /// </remarks>
    /// <param name="services">The service collection to register services into.</param>
    /// <param name="configure">
    /// An optional delegate to configure <see cref="XmlValidationOptions"/>.
    /// When supplied, the delegate is validated immediately (fail-fast) and registered via <c>PostConfigure</c> in the standard
    /// <see cref="IOptions{TOptions}"/> pipeline so all consumers observe consistent options.
    /// When <see langword="null"/>, options configured via <see cref="IOptions{TOptions}"/> or default options are used.
    /// </param>
    /// <returns>The <see cref="IServiceCollection"/> instance so that additional calls can be chained.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="configure"/> sets an option property outside its valid range.</exception>
    /// <example>
    /// <code>
    /// services.AddXmlValidation(options =>
    /// {
    ///     options.IncludeWarnings = true;
    ///     options.TreatWarningsAsErrors = false;
    /// });
    /// </code>
    /// </example>
    public static IServiceCollection AddXmlValidation(
        this IServiceCollection services,
        Action<XmlValidationOptions>? configure)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (configure is not null)
        {
            var validationProbe = new XmlValidationOptions();
            configure(validationProbe);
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
}
