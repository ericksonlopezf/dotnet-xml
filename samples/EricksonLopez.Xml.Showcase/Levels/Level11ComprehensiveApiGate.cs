// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using EricksonLopez.Xml.Showcase.Support;
using EricksonLopez.Xml.Validation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace EricksonLopez.Xml.Showcase.Levels;

public static class Level11ComprehensiveApiGate
{
    private const string EnvelopeNamespace = "https://ericksonlopez.dev/schemas/envelope";
    private const string InlineItemNamespace = "https://ericksonlopez.dev/schemas/inline-item";
    private const string MergedNamespace = "https://ericksonlopez.dev/schemas/merged";

    private const string EnvelopeXsd = """
        <?xml version="1.0" encoding="utf-8"?>
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"
                   targetNamespace="https://ericksonlopez.dev/schemas/envelope"
                   xmlns="https://ericksonlopez.dev/schemas/envelope"
                   elementFormDefault="qualified">
          <xs:element name="Envelope">
            <xs:complexType>
              <xs:sequence>
                <xs:any processContents="lax" minOccurs="0" maxOccurs="unbounded" />
              </xs:sequence>
            </xs:complexType>
          </xs:element>
        </xs:schema>
        """;

    private const string InlineSchemaEnvelopeXml = """
        <?xml version="1.0" encoding="utf-8"?>
        <Envelope xmlns="https://ericksonlopez.dev/schemas/envelope">
          <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"
                     targetNamespace="https://ericksonlopez.dev/schemas/inline-item"
                     elementFormDefault="qualified">
            <xs:element name="Quantity" type="xs:int" />
          </xs:schema>
          <Quantity xmlns="https://ericksonlopez.dev/schemas/inline-item">NOT_AN_INT</Quantity>
        </Envelope>
        """;

    public static async Task RunAsync()
    {
        Console.WriteLine("\n================================================================================");
        Console.WriteLine("  LEVEL 11: COMPREHENSIVE PUBLIC API COVERAGE GATE (FEAT027)");
        Console.WriteLine("================================================================================\n");

        VerifyOptionsBoundsAndInlineSchema();
        VerifyDiOverloadsAndFailFast();
        await VerifyValidatorEdgeCasesAndBomAsync();
        VerifyDirectoryMergeAndLspFallback();

        Console.WriteLine("\n✔ Level 11 completed successfully (100% public API contracts verified).\n");
    }

    private static void VerifyOptionsBoundsAndInlineSchema()
    {
        Console.WriteLine("[1] Verifying XmlValidationOptions defaults, bounds, snapshot immutability, and ProcessInlineSchema:");

        var defaults = new XmlValidationOptions();
        Ensure(!defaults.IncludeWarnings && !defaults.TreatWarningsAsErrors && defaults.MaxCharactersInDocument == 10_000_000 && defaults.MaxErrors == 100 && !defaults.ProcessInlineSchema,
            "Unexpected XmlValidationOptions default values.");

        // Boundary validation: negative MaxCharactersInDocument and non-positive MaxErrors
        bool threwMaxChars = false;
        try { defaults.MaxCharactersInDocument = -1; }
        catch (ArgumentOutOfRangeException) { threwMaxChars = true; }
        Ensure(threwMaxChars, "MaxCharactersInDocument = -1 must throw ArgumentOutOfRangeException.");

        bool threwMaxErrors = false;
        try { defaults.MaxErrors = 0; }
        catch (ArgumentOutOfRangeException) { threwMaxErrors = true; }
        Ensure(threwMaxErrors, "MaxErrors = 0 must throw ArgumentOutOfRangeException.");

        // Unlimited document size (0) and ProcessInlineSchema = false vs true
        var cache = new XmlSchemaCache();
        cache.RegisterSchema(EnvelopeNamespace, EnvelopeXsd);

        var safeDefaultOptions = new XmlValidationOptions
        {
            MaxCharactersInDocument = 0,
            ProcessInlineSchema = false
        };
        // Explicit 3-arg ctor with null logger
        var safeValidator = new XmlSchemaValidator(cache, safeDefaultOptions, logger: null);

        // Mutate options after validator construction to prove snapshot immutability
        safeDefaultOptions.MaxCharactersInDocument = 5;
        safeDefaultOptions.TreatWarningsAsErrors = true;

        var ignoredInlineResult = safeValidator.Validate(InlineSchemaEnvelopeXml, EnvelopeNamespace);
        Ensure(ignoredInlineResult.IsSuccess, "ProcessInlineSchema=false must ignore inline schema and keep snapshotted MaxCharactersInDocument=0.");

        var inlineEnabledOptions = new XmlValidationOptions
        {
            ProcessInlineSchema = true,
            IncludeWarnings = true,
            MaxErrors = 10
        };
        var inlineValidator = new XmlSchemaValidator(cache, inlineEnabledOptions);
        var inlineCheckedResult = inlineValidator.Validate(InlineSchemaEnvelopeXml, EnvelopeNamespace);
        Ensure(inlineCheckedResult.IsFailure && inlineCheckedResult.Error.Code == "XmlValidation.SchemaViolation",
            "ProcessInlineSchema=true must evaluate inline XSD and reject invalid inline element.");

        var dto = new ValidationReportDto(
            Level: "Level11",
            TargetNamespace: InlineItemNamespace,
            IsSuccess: inlineCheckedResult.IsSuccess,
            ErrorCode: inlineCheckedResult.Error.Code,
            ErrorDescription: inlineCheckedResult.Error.Description,
            Options: new OptionsSnapshotDto(
                inlineEnabledOptions.IncludeWarnings,
                inlineEnabledOptions.TreatWarningsAsErrors,
                inlineEnabledOptions.MaxCharactersInDocument,
                inlineEnabledOptions.MaxErrors,
                inlineEnabledOptions.ProcessInlineSchema));
        string json = JsonSerializer.Serialize(dto, ShowcaseJsonContext.Default.ValidationReportDto);
        Console.WriteLine($"    ✔ ProcessInlineSchema=false vs true verified; snapshot immutability verified.");
        Console.WriteLine($"    ✔ Native AOT report: {json}");
    }

    private static void VerifyDiOverloadsAndFailFast()
    {
        Console.WriteLine("\n[2] Verifying AddXmlValidation(services, null) and fail-fast configure validation:");

        var services = new ServiceCollection();
        services.AddXmlValidation(configure: null);
        using (var sp = services.BuildServiceProvider())
        {
            var cache = sp.GetRequiredService<IXmlSchemaCache>();
            var validator = sp.GetRequiredService<IXmlSchemaValidator>();
            Ensure(cache.Count == 0 && validator is not null, "AddXmlValidation(services, null) must register default singletons.");
        }

        var invalidServices = new ServiceCollection();
        bool threwFailFast = false;
        try
        {
            invalidServices.AddXmlValidation(options => options.MaxErrors = -5);
        }
        catch (ArgumentOutOfRangeException)
        {
            threwFailFast = true;
        }
        Ensure(threwFailFast, "AddXmlValidation(services, configure) must validate options fail-fast at registration time.");
        Console.WriteLine("    ✔ AddXmlValidation(null) and fail-fast ArgumentOutOfRangeException verified.");
    }

    private static async Task VerifyValidatorEdgeCasesAndBomAsync()
    {
        Console.WriteLine("\n[3] Verifying BOM parity, empty schema span rejection, precedence, root guard, and CloseInput=false:");

        using var loggerFactory = LoggerFactory.Create(b => b.AddSimpleConsole(o => o.SingleLine = true).SetMinimumLevel(LogLevel.Warning));
        var logger = loggerFactory.CreateLogger<XmlSchemaValidator>();

        var cache = new XmlSchemaCache();
        // RegisterSchema with leading UTF-8 BOM (U+FEFF)
        cache.RegisterSchema(EnvelopeNamespace, "\uFEFF" + EnvelopeXsd);
        Ensure(cache.IsRootElementDeclared(EnvelopeNamespace, "Envelope", EnvelopeNamespace), "BOM-prefixed schema must register cleanly.");
        Ensure(!cache.IsRootElementDeclared(EnvelopeNamespace, "NonExistent", EnvelopeNamespace), "Undeclared root element must return false.");
        Ensure(!cache.IsRootElementDeclared("https://missing.example/ns", "Envelope", "https://missing.example/ns"), "Missing namespace must return false.");

        // RegisterSchema(ReadOnlySpan<byte>.Empty) must throw XmlException
        bool threwEmptySchema = false;
        try
        {
            cache.RegisterSchema(EnvelopeNamespace, ReadOnlySpan<byte>.Empty);
        }
        catch (System.Xml.XmlException)
        {
            threwEmptySchema = true;
        }
        Ensure(threwEmptySchema, "RegisterSchema(ReadOnlySpan<byte>.Empty) must throw XmlException.");

        IXmlSchemaValidator validator = new XmlSchemaValidator(cache, new XmlValidationOptions(), logger);

        // Precedence parity: unregistered namespace wins over empty span
        var precedenceResult = validator.Validate(ReadOnlySpan<byte>.Empty, "https://unregistered.example/ns");
        Ensure(precedenceResult.IsFailure && precedenceResult.Error.Code == "XmlValidation.SchemaNotRegistered",
            "Validate(ReadOnlySpan<byte>.Empty, unregisteredNs) must return SchemaNotRegistered before XmlMalformed.");

        // BOM-prefixed XML string validation
        const string bomXml = "\uFEFF<Envelope xmlns=\"https://ericksonlopez.dev/schemas/envelope\" />";
        var bomResult = validator.Validate(bomXml, EnvelopeNamespace);
        Ensure(bomResult.IsSuccess, "Validate(string) must strip leading U+FEFF BOM.");

        // Undeclared root element rejection
        const string wrongRootXml = "<WrongRoot xmlns=\"https://ericksonlopez.dev/schemas/envelope\" />";
        var wrongRootResult = validator.Validate(wrongRootXml, EnvelopeNamespace);
        Ensure(wrongRootResult.IsFailure && wrongRootResult.Error.Code == "XmlValidation.SchemaViolation",
            "Undeclared root element must fail with SchemaViolation.");

        // Sync + Async stream validation with CloseInput = false and omitted default CancellationToken
        byte[] payload = Encoding.UTF8.GetBytes("<Envelope xmlns=\"https://ericksonlopez.dev/schemas/envelope\" />");
        using var syncStream = new MemoryStream(payload);
        var syncStreamResult = validator.Validate(syncStream, EnvelopeNamespace);
        Ensure(syncStreamResult.IsSuccess && syncStream.CanRead, "Validate(Stream) must succeed and leave stream open.");

        syncStream.Position = 0;
        var asyncDefaultTokenResult = await validator.ValidateAsync(syncStream, EnvelopeNamespace);
        Ensure(asyncDefaultTokenResult.IsSuccess && syncStream.CanRead, "ValidateAsync(Stream, ns) with default CancellationToken must succeed and leave stream open.");

        Console.WriteLine("    ✔ BOM stripping, empty schema guard, precedence parity, root guard, and CloseInput=false verified.");
    }

    private static void VerifyDirectoryMergeAndLspFallback()
    {
        Console.WriteLine("\n[4] Verifying RegisterSchemasFromDirectory default searchPattern, namespace merge, and LSP fallback:");

        string tempDir = Path.Combine(Path.GetTempPath(), $"el-xml-gate-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            string partAXsd = """
                <?xml version="1.0" encoding="utf-8"?>
                <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"
                           targetNamespace="https://ericksonlopez.dev/schemas/merged"
                           elementFormDefault="qualified">
                  <xs:element name="PartA" type="xs:string" />
                </xs:schema>
                """;
            string partBXsd = """
                <?xml version="1.0" encoding="utf-8"?>
                <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"
                           targetNamespace="https://ericksonlopez.dev/schemas/merged"
                           elementFormDefault="qualified">
                  <xs:element name="PartB" type="xs:int" />
                </xs:schema>
                """;

            File.WriteAllText(Path.Combine(tempDir, "part-a.xsd"), partAXsd, Encoding.UTF8);
            File.WriteAllText(Path.Combine(tempDir, "part-b.xsd"), partBXsd, Encoding.UTF8);

            // Default searchPattern ("*.xsd") omitted + multi-file namespace merge
            var concreteCache = new XmlSchemaCache();
            int mergedCount = concreteCache.RegisterSchemasFromDirectory(tempDir);
            Ensure(mergedCount == 2 && concreteCache.Count == 1, "Two same-namespace XSD files must merge into 1 cache entry while returning file count 2.");
            Ensure(concreteCache.IsRootElementDeclared(MergedNamespace, "PartA", MergedNamespace)
                && concreteCache.IsRootElementDeclared(MergedNamespace, "PartB", MergedNamespace),
                "Merged schema entry must declare both PartA and PartB.");

            // Custom IXmlSchemaCache LSP fallback path
            var customCache = new RecordingSchemaCache();
            int fallbackCount = customCache.RegisterSchemasFromDirectory(tempDir, "*.xsd");
            Ensure(fallbackCount == 2 && customCache.RegisteredStreamCalls == 2 && customCache.Count == 1,
                "Custom IXmlSchemaCache must invoke RegisterSchema(Stream) per file via LSP fallback.");

            Console.WriteLine($"    ✔ Merged {mergedCount} files into {concreteCache.Count} namespace entry; LSP fallback recorded {customCache.RegisteredStreamCalls} stream calls.");
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private static void Ensure(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"Level 11 invariant check failed: {message}");
        }
    }

    private sealed class RecordingSchemaCache : IXmlSchemaCache
    {
        private readonly Dictionary<string, int> _entries = new(StringComparer.Ordinal);

        public int RegisteredStreamCalls { get; private set; }
        public int Count => _entries.Count;

        public void RegisterSchema(string targetNamespace, string xsdContent) => _entries[targetNamespace] = 1;

        public void RegisterSchema(string targetNamespace, Stream xsdStream)
        {
            RegisteredStreamCalls++;
            _entries[targetNamespace] = 1;
        }

        public void RegisterSchema(string targetNamespace, ReadOnlySpan<byte> utf8Xsd) => _entries[targetNamespace] = 1;
        public bool ContainsSchema(string targetNamespace) => _entries.ContainsKey(targetNamespace);
        public bool IsRootElementDeclared(string targetNamespace, string localName, string namespaceUri) => false;
        public void Clear() => _entries.Clear();
    }
}
