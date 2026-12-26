// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Schema;
using EricksonLopez.Result;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace EricksonLopez.Xml.Validation;

/// <summary>
/// Validates XML documents against precompiled XSD schemas while enforcing Anti-XXE protection and structured validation results.
/// </summary>
/// <remarks>
/// Prohibits inline DTD processing and external entity resolution across all synchronous and asynchronous validation paths.
/// Schema validation errors and warnings are captured without throwing runtime exceptions, returning a strongly-typed
/// <see cref="Result{T}"/> indicating validation success or failure with diagnostic details.
/// </remarks>
public sealed partial class XmlSchemaValidator : IXmlSchemaValidator
{
    private readonly IXmlSchemaCache _schemaCache;
    private readonly ILogger<XmlSchemaValidator> _logger;
    private readonly bool _includeWarnings;
    private readonly bool _treatWarningsAsErrors;
    private readonly long _maxCharactersInDocument;
    private readonly int _maxErrors;
    private readonly bool _processInlineSchema;

    /// <summary>
    /// Initializes a new instance of the <see cref="XmlSchemaValidator"/> class using default validation options.
    /// </summary>
    /// <param name="schemaCache">The schema cache containing precompiled XSD schema sets.</param>
    /// <remarks>
    /// The supplied <paramref name="schemaCache"/> must implement the library's internal schema set provider (such as <see cref="XmlSchemaCache"/>).
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="schemaCache"/> is <see langword="null"/>.</exception>
    public XmlSchemaValidator(IXmlSchemaCache schemaCache)
        : this(schemaCache, new XmlValidationOptions(), NullLogger<XmlSchemaValidator>.Instance)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="XmlSchemaValidator"/> class with custom validation options and diagnostic logging.
    /// </summary>
    /// <param name="schemaCache">The schema cache containing precompiled XSD schema sets.</param>
    /// <param name="options">The configuration options controlling warning inclusion, severity, and resource limits (snapshotted at construction time).</param>
    /// <param name="logger">
    /// The logger instance used for structured diagnostic logging.
    /// When <see langword="null"/>, a <see cref="Microsoft.Extensions.Logging.Abstractions.NullLogger{T}"/> is substituted and no diagnostic output is emitted.
    /// </param>
    /// <remarks>
    /// The supplied <paramref name="schemaCache"/> must implement the library's internal schema set provider (such as <see cref="XmlSchemaCache"/>).
    /// Option values from <paramref name="options"/> are captured into immutable internal fields during construction so concurrent mutations
    /// to the external options instance cannot cause mid-request configuration drift.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="schemaCache"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    public XmlSchemaValidator(
        IXmlSchemaCache schemaCache,
        XmlValidationOptions options,
        ILogger<XmlSchemaValidator>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(schemaCache);
        ArgumentNullException.ThrowIfNull(options);

        _schemaCache = schemaCache;
        _logger = logger ?? NullLogger<XmlSchemaValidator>.Instance;
        _includeWarnings = options.IncludeWarnings;
        _treatWarningsAsErrors = options.TreatWarningsAsErrors;
        _maxCharactersInDocument = options.MaxCharactersInDocument;
        _maxErrors = options.MaxErrors;
        _processInlineSchema = options.ProcessInlineSchema;
    }

    /// <inheritdoc/>
    public Result<bool> Validate(string xml, string targetNamespace)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(targetNamespace);

        if (!TryGetSchemaSnapshot(targetNamespace, out var schemaSet, out var globalElements))
        {
            LogSchemaNotRegistered(_logger, targetNamespace);

            return Error.NotFound(
                "XmlValidation.SchemaNotRegistered",
                $"No precompiled XSD schema registered for namespace '{targetNamespace}'.");
        }

        using var reader = new StringReader(xml);
        if (reader.Peek() == '\uFEFF')
        {
            _ = reader.Read();
        }

        return ValidateTextReaderCore(reader, targetNamespace, schemaSet, globalElements);
    }

    /// <inheritdoc/>
    public Result<bool> Validate(Stream xmlStream, string targetNamespace)
    {
        ArgumentNullException.ThrowIfNull(xmlStream);
        ArgumentNullException.ThrowIfNull(targetNamespace);

        if (!TryGetSchemaSnapshot(targetNamespace, out var schemaSet, out var globalElements))
        {
            LogSchemaNotRegistered(_logger, targetNamespace);

            return Error.NotFound(
                "XmlValidation.SchemaNotRegistered",
                $"No precompiled XSD schema registered for namespace '{targetNamespace}'.");
        }

        return ValidateStreamCore(xmlStream, targetNamespace, schemaSet, globalElements);
    }

    /// <inheritdoc/>
    [SuppressMessage("Major Vulnerability", "S6640:Avoid using unsafe code blocks", Justification = "Pinned UnmanagedMemoryStream over ReadOnlySpan<byte> avoids intermediate managed byte[] payload copy before synchronous XmlReader validation.")]
    public unsafe Result<bool> Validate(ReadOnlySpan<byte> utf8Xml, string targetNamespace)
    {
        ArgumentNullException.ThrowIfNull(targetNamespace);

        if (!TryGetSchemaSnapshot(targetNamespace, out var schemaSet, out var globalElements))
        {
            LogSchemaNotRegistered(_logger, targetNamespace);

            return Error.NotFound(
                "XmlValidation.SchemaNotRegistered",
                $"No precompiled XSD schema registered for namespace '{targetNamespace}'.");
        }

        if (utf8Xml.IsEmpty)
        {
            const string message = "Malformed XML: XML document payload is empty.";
            LogMalformedXml(_logger, targetNamespace, 0, 0, message);
            return Error.Validation("XmlValidation.XmlMalformed", message);
        }

        fixed (byte* ptr = utf8Xml)
        {
            using var memoryStream = new UnmanagedMemoryStream(ptr, utf8Xml.Length, utf8Xml.Length, FileAccess.Read);
            return ValidateStreamCore(memoryStream, targetNamespace, schemaSet, globalElements);
        }
    }

    /// <inheritdoc/>
    public async Task<Result<bool>> ValidateAsync(
        Stream xmlStream,
        string targetNamespace,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(xmlStream);
        ArgumentNullException.ThrowIfNull(targetNamespace);

        cancellationToken.ThrowIfCancellationRequested();

        if (!TryGetSchemaSnapshot(targetNamespace, out var schemaSet, out var globalElements))
        {
            LogSchemaNotRegistered(_logger, targetNamespace);

            return Error.NotFound(
                "XmlValidation.SchemaNotRegistered",
                $"No precompiled XSD schema registered for namespace '{targetNamespace}'.");
        }

        var errors = new List<string>();
        var warnings = new List<string>();
        var settings = CreateValidationSettings(schemaSet, errors, warnings, isAsync: true);

        try
        {
            using var xmlReader = XmlReader.Create(xmlStream, settings);
            var rootValidated = false;
            while (await xmlReader.ReadAsync().ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!rootValidated && xmlReader.NodeType == XmlNodeType.Element)
                {
                    rootValidated = true;
                    ValidateRootElement(xmlReader, globalElements, errors, warnings);
                }
            }

            return BuildResult(errors, warnings, targetNamespace);
        }
        catch (OperationCanceledException)
        {
            LogValidationCancelled(_logger, targetNamespace);
            throw;
        }
        catch (XmlException ex)
        {
            var message = $"Malformed XML at Line {ex.LineNumber}, Position {ex.LinePosition}: {ex.Message}";
            LogMalformedXml(_logger, targetNamespace, ex.LineNumber, ex.LinePosition, ex.Message);

            return Error.Validation("XmlValidation.XmlMalformed", message);
        }
    }

    private Result<bool> ValidateTextReaderCore(
        TextReader textReader,
        string targetNamespace,
        XmlSchemaSet schemaSet,
        HashSet<(string LocalName, string NamespaceUri)> globalElements)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        var settings = CreateValidationSettings(schemaSet, errors, warnings, isAsync: false);

        try
        {
            using var xmlReader = XmlReader.Create(textReader, settings);
            return ReadAndValidate(xmlReader, globalElements, errors, warnings, targetNamespace);
        }
        catch (XmlException ex)
        {
            var message = $"Malformed XML at Line {ex.LineNumber}, Position {ex.LinePosition}: {ex.Message}";
            LogMalformedXml(_logger, targetNamespace, ex.LineNumber, ex.LinePosition, ex.Message);

            return Error.Validation("XmlValidation.XmlMalformed", message);
        }
    }

    private Result<bool> ValidateStreamCore(
        Stream stream,
        string targetNamespace,
        XmlSchemaSet schemaSet,
        HashSet<(string LocalName, string NamespaceUri)> globalElements)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        var settings = CreateValidationSettings(schemaSet, errors, warnings, isAsync: false);

        try
        {
            using var xmlReader = XmlReader.Create(stream, settings);
            return ReadAndValidate(xmlReader, globalElements, errors, warnings, targetNamespace);
        }
        catch (XmlException ex)
        {
            var message = $"Malformed XML at Line {ex.LineNumber}, Position {ex.LinePosition}: {ex.Message}";
            LogMalformedXml(_logger, targetNamespace, ex.LineNumber, ex.LinePosition, ex.Message);

            return Error.Validation("XmlValidation.XmlMalformed", message);
        }
    }

    private Result<bool> ReadAndValidate(
        XmlReader xmlReader,
        HashSet<(string LocalName, string NamespaceUri)> globalElements,
        List<string> errors,
        List<string> warnings,
        string targetNamespace)
    {
        var rootValidated = false;
        while (xmlReader.Read())
        {
            if (!rootValidated && xmlReader.NodeType == XmlNodeType.Element)
            {
                rootValidated = true;
                ValidateRootElement(xmlReader, globalElements, errors, warnings);
            }
        }

        return BuildResult(errors, warnings, targetNamespace);
    }

    private void ValidateRootElement(
        XmlReader xmlReader,
        HashSet<(string LocalName, string NamespaceUri)> globalElements,
        List<string> errors,
        List<string> warnings)
    {
        if (!globalElements.Contains((xmlReader.LocalName, xmlReader.NamespaceURI)))
        {
            var lineInfo = (IXmlLineInfo)xmlReader;
            AddError(
                errors,
                warnings,
                $"Line {lineInfo.LineNumber}, Pos {lineInfo.LinePosition}: Root element '{xmlReader.LocalName}' in namespace '{xmlReader.NamespaceURI}' is not declared in the target schema.");
        }
    }

    private void AddError(List<string> errors, List<string> warnings, string message)
    {
        if (errors.Count >= _maxErrors)
        {
            return;
        }

        if (errors.Count + warnings.Count >= _maxErrors)
        {
            warnings.RemoveAt(warnings.Count - 1);
        }

        errors.Add(message);
    }

    private Result<bool> BuildResult(List<string> errors, List<string> warnings, string targetNamespace)
    {
        var hasErrors = errors.Count > 0;
        var hasWarnings = _treatWarningsAsErrors && warnings.Count > 0;

        if (hasErrors || hasWarnings)
        {
            var allMessages = (hasErrors, _includeWarnings) switch
            {
                (true, true) => errors.Concat(warnings),
                (true, false) => errors,
                _ => warnings
            };

            var errorMessage = string.Join(" | ", allMessages);
            LogValidationFailed(_logger, targetNamespace, errorMessage);
            return Error.Validation("XmlValidation.SchemaViolation", errorMessage);
        }

        LogValidationSucceeded(_logger, targetNamespace);
        return Result<bool>.Success(true);
    }

    private bool TryGetSchemaSnapshot(
        string targetNamespace,
        [NotNullWhen(true)] out XmlSchemaSet? schemaSet,
        [NotNullWhen(true)] out HashSet<(string LocalName, string NamespaceUri)>? globalElements)
    {
        if (_schemaCache is IXmlSchemaSetProvider provider)
        {
            return provider.TryGetSchemaSet(targetNamespace, out schemaSet, out globalElements)
                && schemaSet is not null
                && globalElements is not null;
        }

        throw new InvalidOperationException($"The provided IXmlSchemaCache instance ({_schemaCache.GetType().Name}) must implement the internal IXmlSchemaSetProvider interface to be used by the validator.");
    }

    private XmlReaderSettings CreateValidationSettings(
        XmlSchemaSet schemaSet,
        List<string> errors,
        List<string> warnings,
        bool isAsync)
    {
        // Enforce anti-XXE defense: neutralize any resolver on the schemaSet in case it was mutated externally
        schemaSet.XmlResolver = null;

        var flags = XmlSchemaValidationFlags.AllowXmlAttributes |
                    XmlSchemaValidationFlags.ReportValidationWarnings |
                    XmlSchemaValidationFlags.ProcessIdentityConstraints |
                    (_processInlineSchema ? XmlSchemaValidationFlags.ProcessInlineSchema : XmlSchemaValidationFlags.None);

        var settings = new XmlReaderSettings
        {
            ValidationType = ValidationType.Schema,
            Schemas = schemaSet,
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            CloseInput = false,
            Async = isAsync,
            MaxCharactersInDocument = _maxCharactersInDocument,
            ValidationFlags = flags
        };

        settings.ValidationEventHandler += (_, args) =>
        {
            if (args.Severity == XmlSeverityType.Error)
            {
                AddError(errors, warnings, $"Line {args.Exception.LineNumber}, Pos {args.Exception.LinePosition}: {args.Message}");
            }
            else if (_includeWarnings && errors.Count + warnings.Count < _maxErrors)
            {
                warnings.Add($"[Warning] Line {args.Exception.LineNumber}, Pos {args.Exception.LinePosition}: {args.Message}");
            }
        };

        return settings;
    }

    [LoggerMessage(EventId = 1001, Level = LogLevel.Debug,
        Message = "Schema not registered for namespace '{Namespace}'")]
    private static partial void LogSchemaNotRegistered(ILogger logger, string Namespace);

    [LoggerMessage(EventId = 1002, Level = LogLevel.Debug,
        Message = "Validation failed for namespace '{Namespace}': {Errors}")]
    private static partial void LogValidationFailed(ILogger logger, string Namespace, string errors);

    [LoggerMessage(EventId = 1003, Level = LogLevel.Debug,
        Message = "Validation succeeded for namespace '{Namespace}'")]
    private static partial void LogValidationSucceeded(ILogger logger, string Namespace);

    [LoggerMessage(EventId = 1004, Level = LogLevel.Debug,
        Message = "Validation cancelled for namespace '{Namespace}'")]
    private static partial void LogValidationCancelled(ILogger logger, string Namespace);

    [LoggerMessage(EventId = 1005, Level = LogLevel.Debug,
        Message = "Malformed XML at Line {LineNumber}, Position {LinePosition} for namespace '{Namespace}': {XmlMessage}")]
    private static partial void LogMalformedXml(
        ILogger logger, string Namespace, int lineNumber, int linePosition, string xmlMessage);
}
