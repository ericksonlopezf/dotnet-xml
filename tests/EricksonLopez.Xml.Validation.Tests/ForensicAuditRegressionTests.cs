// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Schema;
using AwesomeAssertions;
using EricksonLopez.Result;
using EricksonLopez.Xml.Validation.Tests.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;
using static EricksonLopez.Xml.Validation.Tests.Common.XmlTestSamples;

namespace EricksonLopez.Xml.Validation.Tests;

public sealed class ForensicAuditRegressionTests
{
    private sealed class UnsupportedExternalSchemaCache : IXmlSchemaCache
    {
        public int Count => 0;
        public bool ContainsSchema(string targetNamespace) => false;
        public bool IsRootElementDeclared(string targetNamespace, string localName, string namespaceUri) => false;
        public void RegisterSchema(string targetNamespace, string xsdContent) { }
        public void RegisterSchema(string targetNamespace, Stream xsdStream) { }
        public void RegisterSchema(string targetNamespace, ReadOnlySpan<byte> utf8Xsd) { }
        public void Clear() { }
    }

    [Fact]
    public async Task ConcurrentClearAndRegister_DuringActiveValidation_NeverProducesFalseSchemaViolation()
    {
        // ELXML-FIND-001 (CWE-362): Atomic (XmlSchemaSet, GlobalElements) snapshot prevents
        // false "Root element is not declared" SchemaViolation when Clear() runs mid-validation.
        var cache = new XmlSchemaCache();
        var validator = new XmlSchemaValidator(cache);
        cache.RegisterSchema(TargetNamespace, SampleXsd);

        using var stopCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        var illegalViolations = new ConcurrentBag<string>();

        var mutator = Task.Run(() =>
        {
            while (!stopCts.IsCancellationRequested)
            {
                cache.Clear();
                cache.RegisterSchema(TargetNamespace, SampleXsd);
            }
        });

        var readers = Enumerable.Range(0, Math.Max(4, Environment.ProcessorCount))
            .Select(_ => Task.Run(() =>
            {
                while (!stopCts.IsCancellationRequested)
                {
                    var res = validator.Validate(ValidXml, TargetNamespace);
                    if (res.IsFailure && res.Error.Code != "XmlValidation.SchemaNotRegistered")
                    {
                        illegalViolations.Add($"{res.Error.Code}: {res.Error.Description}");
                    }
                }
            }))
            .ToArray();

        await Task.WhenAll(readers.Append(mutator));

        illegalViolations.Should().BeEmpty(
            "valid XML must only return Success(true) or SchemaNotRegistered during concurrent Clear/RegisterSchema cycles");
    }

    [Fact]
    public void Validate_EmptySpan_WithUnregisteredNamespace_ReturnsSchemaNotRegistered()
    {
        // ELXML-FIND-002: Precedence symmetry with Validate(string) and Validate(Stream) + EventId 1001 diagnostic.
        var cache = new XmlSchemaCache();
        var logger = new TestLogger<XmlSchemaValidator>();
        var validator = new XmlSchemaValidator(cache, new XmlValidationOptions(), logger);

        var result = validator.Validate(ReadOnlySpan<byte>.Empty, "http://unregistered.namespace");

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("XmlValidation.SchemaNotRegistered");
        result.Error.Type.Should().Be(ErrorType.NotFound);
        logger.LoggedEntries.Should().ContainSingle(e => e.EventId.Id == 1001);
    }

    [Fact]
    public void Validate_EmptySpan_WithUnsupportedCache_ThrowsInvalidOperationException_AndValidatesNullNamespaceFirst()
    {
        // ELXML-FIND-002: Null guard precedes provider check, and empty span enforces IXmlSchemaSetProvider contract.
        var validator = new XmlSchemaValidator(new UnsupportedExternalSchemaCache());

        Action nullNsAct = () => validator.Validate(ReadOnlySpan<byte>.Empty, null!);
        nullNsAct.Should().Throw<ArgumentNullException>();

        Action act = () => validator.Validate(ReadOnlySpan<byte>.Empty, TargetNamespace);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*must implement the internal IXmlSchemaSetProvider interface*");
    }

    [Fact]
    public void Validate_StandardXmlNamespaceAttributes_XmlLangAndXmlSpace_Succeeds()
    {
        // ELXML-FIND-007: XmlSchemaValidationFlags.AllowXmlAttributes must remain enabled.
        var cache = new XmlSchemaCache();
        cache.RegisterSchema(TargetNamespace, SampleXsd);
        var validator = new XmlSchemaValidator(cache);

        const string xmlWithStandardAttrs = """
            <Invoice xml:lang="en-US" xml:space="preserve" xmlns="http://ericksonlopez.dev/invoice">
                <Id>INV-XML-ATTR-001</Id>
                <Total>150.00</Total>
            </Invoice>
            """;

        var result = validator.Validate(xmlWithStandardAttrs, TargetNamespace);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeTrue();
    }

    [Fact]
    public void Validate_MaxErrorsCap_EnforcesTotalCapAcrossRootErrorSchemaErrorsAndWarnings()
    {
        // ELXML-FIND-008: Total collected messages (errors + warnings + root check) must not exceed MaxErrors.
        var cache = new XmlSchemaCache();
        cache.RegisterSchema(WarningNamespace, WarningXsd);

        var options = new XmlValidationOptions
        {
            MaxErrors = 1,
            IncludeWarnings = true
        };
        var validator = new XmlSchemaValidator(cache, options);

        var mixedErrorAndWarning = validator.Validate(WarningAndErrorXml, WarningNamespace);
        mixedErrorAndWarning.IsFailure.Should().BeTrue();
        mixedErrorAndWarning.Error.Description.Split(" | ").Should().HaveCount(1);

        var undeclaredRoot = validator.Validate("<UndeclaredRoot xmlns=\"http://ericksonlopez.dev/warning\" />", WarningNamespace);
        undeclaredRoot.IsFailure.Should().BeTrue();
        undeclaredRoot.Error.Description.Split(" | ").Should().HaveCount(1);

        // Warning must never starve a fatal root or content error when MaxErrors = 1 and TreatWarningsAsErrors = false
        var crossNsSpoof = validator.Validate("<SpoofedRoot xmlns=\"http://attacker.example/ns\" />", WarningNamespace);
        crossNsSpoof.IsFailure.Should().BeTrue();
        crossNsSpoof.Error.Code.Should().Be("XmlValidation.SchemaViolation");
        crossNsSpoof.Error.Description.Should().Contain("Root element 'SpoofedRoot'");
        crossNsSpoof.Error.Description.Split(" | ").Should().HaveCount(1);
    }

    private sealed class DefectiveProviderCache(bool returnValue, XmlSchemaSet? schemaSet, System.Collections.Generic.HashSet<(string LocalName, string NamespaceUri)>? globalElements)
        : IXmlSchemaCache, IXmlSchemaSetProvider
    {
        public int Count => 0;
        public bool ContainsSchema(string targetNamespace) => false;
        public bool IsRootElementDeclared(string targetNamespace, string localName, string namespaceUri) => false;
        public void RegisterSchema(string targetNamespace, string xsdContent) { }
        public void RegisterSchema(string targetNamespace, Stream xsdStream) { }
        public void RegisterSchema(string targetNamespace, ReadOnlySpan<byte> utf8Xsd) { }
        public void Clear() { }

        public bool TryGetSchemaSet(
            string targetNamespace,
            out XmlSchemaSet? outSchemaSet,
            out System.Collections.Generic.HashSet<(string LocalName, string NamespaceUri)>? outGlobalElements)
        {
            outSchemaSet = schemaSet;
            outGlobalElements = globalElements;
            return returnValue;
        }
    }

    [Fact]
    public void Validate_WhenProviderReturnsInconsistentSnapshotFlags_AlwaysRejectsAsSchemaNotRegistered()
    {
        var nonEmptyGlobals = new System.Collections.Generic.HashSet<(string LocalName, string NamespaceUri)>
        {
            ("Invoice", TargetNamespace)
        };

        // Case 1: returns true, schemaSet != null, globalElements == null
        new XmlSchemaValidator(new DefectiveProviderCache(true, new XmlSchemaSet(), null))
            .Validate(ValidXml, TargetNamespace).Error.Code.Should().Be("XmlValidation.SchemaNotRegistered");

        // Case 2: returns true, schemaSet == null, globalElements != null
        new XmlSchemaValidator(new DefectiveProviderCache(true, null, nonEmptyGlobals))
            .Validate(ValidXml, TargetNamespace).Error.Code.Should().Be("XmlValidation.SchemaNotRegistered");

        // Case 3: returns false even though out parameters were populated with non-null objects
        new XmlSchemaValidator(new DefectiveProviderCache(false, new XmlSchemaSet(), nonEmptyGlobals))
            .Validate(ValidXml, TargetNamespace).Error.Code.Should().Be("XmlValidation.SchemaNotRegistered");
    }

    [Fact]
    public void Validate_SynchronousPaths_DoNotAllocate64KbAsyncReaderBuffers()
    {
        // ELXML-FIND-003: Synchronous Validate(string/Stream/Span) must use Async = false
        // (~13-18 KB Gen0 reader buffers rather than 75-108 KB Async = true buffers).
        var cache = new XmlSchemaCache();
        cache.RegisterSchema(TargetNamespace, SampleXsd);
        var validator = new XmlSchemaValidator(cache);
        var utf8Bytes = Encoding.UTF8.GetBytes(ValidXml);

        // Warmup JIT
        validator.Validate(ValidXml, TargetNamespace).IsSuccess.Should().BeTrue();
        using (var warmStream = new MemoryStream(utf8Bytes, writable: false))
        {
            validator.Validate(warmStream, TargetNamespace).IsSuccess.Should().BeTrue();
        }
        validator.Validate(utf8Bytes.AsSpan(), TargetNamespace).IsSuccess.Should().BeTrue();

        var beforeString = GC.GetAllocatedBytesForCurrentThread();
        validator.Validate(ValidXml, TargetNamespace).IsSuccess.Should().BeTrue();
        var stringAllocated = GC.GetAllocatedBytesForCurrentThread() - beforeString;
        stringAllocated.Should().BeLessThan(40_000L);

        using var testStream = new MemoryStream(utf8Bytes, writable: false);
        var beforeStream = GC.GetAllocatedBytesForCurrentThread();
        validator.Validate(testStream, TargetNamespace).IsSuccess.Should().BeTrue();
        var streamAllocated = GC.GetAllocatedBytesForCurrentThread() - beforeStream;
        streamAllocated.Should().BeLessThan(40_000L);

        var beforeSpan = GC.GetAllocatedBytesForCurrentThread();
        validator.Validate(utf8Bytes.AsSpan(), TargetNamespace).IsSuccess.Should().BeTrue();
        var spanAllocated = GC.GetAllocatedBytesForCurrentThread() - beforeSpan;
        spanAllocated.Should().BeLessThan(40_000L);
    }

    [Fact]
    public void AddXmlValidation_WithInvalidConfigureDelegate_FailsFastAtRegistrationTime()
    {
        var services = new ServiceCollection();

        Action act = () => services.AddXmlValidation(o => o.MaxErrors = 0);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void LogMalformedXml_EmitsStructuredNamespacePropertyWithoutVerbatimAtPrefix()
    {
        // ELXML-FIND-019: EventId 1005 structured state key must be "Namespace", not "@namespace".
        var cache = new XmlSchemaCache();
        cache.RegisterSchema(TargetNamespace, SampleXsd);
        var logger = new TestLogger<XmlSchemaValidator>();
        var validator = new XmlSchemaValidator(cache, new XmlValidationOptions(), logger);

        var result = validator.Validate("<Broken", TargetNamespace);

        result.IsFailure.Should().BeTrue();
        logger.LoggedEntries.Should().ContainSingle(e => e.EventId.Id == 1005);
        var entry = logger.LoggedEntries.Single(e => e.EventId.Id == 1005);
        entry.StructuredState.Should().NotBeNull();
        entry.StructuredState!.Should().Contain(kvp => kvp.Key == "Namespace" && (string?)kvp.Value == TargetNamespace);
        entry.StructuredState!.Should().NotContain(kvp => kvp.Key == "@namespace");
    }

    [Fact]
    public void XmlSchemaValidator_SnapshotsOptionsAtConstruction_PreventingPostConstructionMutationDrift()
    {
        // ELXML-FIND-009: Mutating XmlValidationOptions after validator construction must not alter validator state.
        var cache = new XmlSchemaCache();
        cache.RegisterSchema(WarningNamespace, WarningXsd);

        var options = new XmlValidationOptions { TreatWarningsAsErrors = false };
        var validator = new XmlSchemaValidator(cache, options);

        // Mutate external options reference post-construction
        options.TreatWarningsAsErrors = true;

        var result = validator.Validate(WarningOnlyXml, WarningNamespace);
        result.IsSuccess.Should().BeTrue("validator must use the immutable snapshot captured at construction time");
    }

    [Fact]
    public void AddXmlValidation_WithConfigureDelegate_PropagatesToIOptionsAndHonorsChainedCalls()
    {
        // ELXML-FIND-009: Configure delegate must populate IOptions<XmlValidationOptions> and work after parameterless AddXmlValidation().
        var services = new ServiceCollection();
        services.AddXmlValidation();
        services.AddXmlValidation(o =>
        {
            o.MaxErrors = 25;
            o.TreatWarningsAsErrors = true;
        });

        using var sp = services.BuildServiceProvider();
        var resolvedOptions = sp.GetRequiredService<IOptions<XmlValidationOptions>>().Value;
        resolvedOptions.MaxErrors.Should().Be(25);
        resolvedOptions.TreatWarningsAsErrors.Should().BeTrue();

        var cache = sp.GetRequiredService<IXmlSchemaCache>();
        cache.RegisterSchema(WarningNamespace, WarningXsd);
        var validator = sp.GetRequiredService<IXmlSchemaValidator>();

        var result = validator.Validate(WarningOnlyXml, WarningNamespace);
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("XmlValidation.SchemaViolation");
    }

    [Fact]
    public void RegisterSchemasFromDirectory_WhenSecondNamespaceFailsCompilation_LeavesCacheUnmutated()
    {
        // ELXML-FIND-010: Transactional all-or-nothing directory registration on XmlSchemaCache.
        var tempDir = Path.Combine(Path.GetTempPath(), "EL_AtomicDir_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            File.WriteAllText(Path.Combine(tempDir, "01_valid.xsd"), SampleXsd, Encoding.UTF8);
            File.WriteAllText(Path.Combine(tempDir, "02_broken.xsd"), """
                <?xml version="1.0" encoding="utf-8"?>
                <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"
                           targetNamespace="http://ericksonlopez.dev/broken"
                           xmlns:tns="http://ericksonlopez.dev/broken">
                  <xs:element name="Broken" type="tns:UndefinedType" />
                </xs:schema>
                """, Encoding.UTF8);

            var cache = new XmlSchemaCache();
            Action act = () => cache.RegisterSchemasFromDirectory(tempDir);

            act.Should().Throw<XmlSchemaException>();
            cache.Count.Should().Be(0, "failed directory compilation must not leave partial schemas in XmlSchemaCache");
            cache.ContainsSchema(TargetNamespace).Should().BeFalse();
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void StringOverloads_WithSingleLeadingUtf8BomChar_SucceedWhileDoubleBomFails()
    {
        // Ensures Encoding.UTF8.GetString(utf8BytesWithBom) preserves modality parity with Stream and ReadOnlySpan<byte>.
        var cache = new XmlSchemaCache();
        cache.RegisterSchema(TargetNamespace, "\uFEFF" + SampleXsd);

        Action doubleBomXsd = () => cache.RegisterSchema("http://double-bom.ns", "\uFEFF\uFEFF" + SampleXsd);
        doubleBomXsd.Should().Throw<System.Xml.XmlException>();

        var validator = new XmlSchemaValidator(cache);
        validator.Validate("\uFEFF" + ValidXml, TargetNamespace).IsSuccess.Should().BeTrue();
        validator.Validate("\uFEFF\uFEFF" + ValidXml, TargetNamespace).Error.Code.Should().Be("XmlValidation.XmlMalformed");
        validator.Validate("\uFEFF", TargetNamespace).Error.Code.Should().Be("XmlValidation.XmlMalformed");
    }
}
