// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Schema;
using AwesomeAssertions;
using EricksonLopez.Result;
using EricksonLopez.Xml.Validation.Tests.Common;
using Xunit;

namespace EricksonLopez.Xml.Validation.Tests;

public sealed class FuzzingAndPropertyTests
{
    private const string CorpusInvoiceXsd = """
        <?xml version="1.0" encoding="utf-8"?>
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"
                   targetNamespace="http://ericksonlopez.dev/invoice"
                   xmlns="http://ericksonlopez.dev/invoice"
                   elementFormDefault="qualified">
          <xs:element name="Invoice">
            <xs:complexType>
              <xs:sequence>
                <xs:element name="Id" type="xs:string" />
                <xs:element name="Total" type="xs:decimal" />
              </xs:sequence>
              <xs:attribute name="id" type="xs:string" use="optional" />
            </xs:complexType>
          </xs:element>
        </xs:schema>
        """;

    private sealed record CorpusEntry(
        string FileName,
        byte[] RawBytes,
        string DecodedText,
        bool ExpectedSuccess,
        string? ExpectedErrorCode);

    private static readonly IReadOnlyList<CorpusEntry> CachedCorpus = LoadCorpusEntries();

    private readonly XmlSchemaCache _cache;
    private readonly XmlSchemaValidator _validator;

    public FuzzingAndPropertyTests()
    {
        _cache = new XmlSchemaCache();
        _cache.RegisterSchema(XmlTestSamples.TargetNamespace, CorpusInvoiceXsd);
        _cache.RegisterSchema(XmlTestSamples.WarningNamespace, XmlTestSamples.WarningXsd);
        _validator = new XmlSchemaValidator(_cache);
    }

    private static string ResolveCorpusDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "fuzzing", "corpus");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate 'fuzzing/corpus' directory from test base directory.");
    }

    private static IReadOnlyList<CorpusEntry> LoadCorpusEntries()
    {
        var expectedOutcomes = new Dictionary<string, (bool ExpectedSuccess, string? ExpectedErrorCode)>(StringComparer.Ordinal)
        {
            ["adversarial-deep-nesting.xml"] = (false, "XmlValidation.SchemaViolation"),
            ["adversarial-entity-bomb-billion-laughs.xml"] = (false, "XmlValidation.XmlMalformed"),
            ["adversarial-entity-bomb-quadratic.xml"] = (false, "XmlValidation.XmlMalformed"),
            ["adversarial-error-flooding.xml"] = (false, "XmlValidation.SchemaViolation"),
            ["adversarial-inline-schema-poisoning.xml"] = (false, "XmlValidation.SchemaViolation"),
            ["adversarial-max-characters-overflow.xml"] = (false, "XmlValidation.XmlMalformed"),
            ["adversarial-schema-location-poisoning.xml"] = (true, null),
            ["adversarial-unknown-root-spoof.xml"] = (false, "XmlValidation.SchemaViolation"),
            ["adversarial-wide-elements.xml"] = (true, null),
            ["adversarial-xxe-file-disclosure.xml"] = (false, "XmlValidation.XmlMalformed"),
            ["adversarial-xxe-parameter-entity.xml"] = (false, "XmlValidation.XmlMalformed"),
            ["malformed-comments-only.xml"] = (false, "XmlValidation.XmlMalformed"),
            ["malformed-duplicate-attr.xml"] = (false, "XmlValidation.XmlMalformed"),
            ["malformed-empty.xml"] = (false, "XmlValidation.XmlMalformed"),
            ["malformed-invalid-control-char.xml"] = (false, "XmlValidation.XmlMalformed"),
            ["malformed-truncated-tag.xml"] = (false, "XmlValidation.XmlMalformed"),
            ["malformed-undeclared-prefix.xml"] = (false, "XmlValidation.XmlMalformed"),
            ["malformed-whitespace-only.xml"] = (false, "XmlValidation.XmlMalformed"),
            ["valid-cdata-comments-pi.xml"] = (true, null),
            ["valid-complex.xml"] = (true, null),
            ["valid-emoji-surrogate.xml"] = (true, null),
            ["valid-simple.xml"] = (true, null),
            ["valid-utf8-bom.xml"] = (true, null)
        };

        var corpusDir = ResolveCorpusDirectory();
        var files = Directory.GetFiles(corpusDir, "*.xml", SearchOption.TopDirectoryOnly)
            .OrderBy(Path.GetFileName, StringComparer.Ordinal)
            .ToArray();

        var entries = new List<CorpusEntry>(files.Length);
        foreach (var file in files)
        {
            var name = Path.GetFileName(file);
            if (!expectedOutcomes.TryGetValue(name, out var expected))
            {
                throw new InvalidOperationException($"Unmapped fuzzing corpus file '{name}'. Every corpus vector must have an explicit expected outcome.");
            }

            var rawBytes = File.ReadAllBytes(file);
            var decodedText = File.ReadAllText(file, Encoding.UTF8);
            entries.Add(new CorpusEntry(name, rawBytes, decodedText, expected.ExpectedSuccess, expected.ExpectedErrorCode));
        }

        return entries;
    }

    public static TheoryData<string> CorpusFileNames()
    {
        var data = new TheoryData<string>();
        foreach (var entry in CachedCorpus)
        {
            data.Add(entry.FileName);
        }

        return data;
    }

    [Fact]
    public void CorpusCatalog_WhenLoaded_ContainsAll23CuratedVectors()
    {
        CachedCorpus.Should().HaveCount(23);
    }

    [Theory]
    [MemberData(nameof(CorpusFileNames))]
    public async Task CorpusVector_AllFourModalities_ProduceExpectedDeterministicResult(string fileName)
    {
        var entry = CachedCorpus.Single(c => c.FileName == fileName);

        var stringResult = _validator.Validate(entry.DecodedText, XmlTestSamples.TargetNamespace);
        var spanResult = _validator.Validate(entry.RawBytes.AsSpan(), XmlTestSamples.TargetNamespace);

        using var syncStream = new MemoryStream(entry.RawBytes, writable: false);
        var streamResult = _validator.Validate(syncStream, XmlTestSamples.TargetNamespace);

        using var asyncStream = new MemoryStream(entry.RawBytes, writable: false);
        var asyncResult = await _validator.ValidateAsync(asyncStream, XmlTestSamples.TargetNamespace);

        AssertExpectedOutcome(stringResult, entry, "Validate(string)");
        AssertExpectedOutcome(spanResult, entry, "Validate(ReadOnlySpan<byte>)");
        AssertExpectedOutcome(streamResult, entry, "Validate(Stream)");
        AssertExpectedOutcome(asyncResult, entry, "ValidateAsync(Stream)");
    }

    private static void AssertExpectedOutcome(Result<bool> actual, CorpusEntry entry, string modality)
    {
        actual.IsSuccess.Should().Be(entry.ExpectedSuccess, $"{entry.FileName} via {modality}");
        if (entry.ExpectedSuccess)
        {
            actual.Value.Should().BeTrue($"{entry.FileName} via {modality}");
        }
        else
        {
            actual.Error.Code.Should().Be(entry.ExpectedErrorCode, $"{entry.FileName} via {modality}");
        }
    }

    [Theory]
    [InlineData(XmlTestSamples.ValidXml, XmlTestSamples.TargetNamespace)]
    [InlineData(XmlTestSamples.InvalidXml, XmlTestSamples.TargetNamespace)]
    [InlineData(XmlTestSamples.XxeXml, XmlTestSamples.TargetNamespace)]
    [InlineData("", XmlTestSamples.TargetNamespace)]
    [InlineData("", "http://unregistered.namespace.example")]
    [InlineData(XmlTestSamples.ValidXml, "http://unregistered.namespace.example")]
    [InlineData("<Invoice xmlns=\"http://ericksonlopez.dev/invoice\"><Id>INV-🚀</Id><Total>42.50</Total></Invoice>", XmlTestSamples.TargetNamespace)]
    [InlineData("<CompletelyUnknownRoot xmlns=\"http://attacker.example\"/>", XmlTestSamples.TargetNamespace)]
    public async Task Property_P1_ModalityEquivalence_AllFourOverloadsYieldIdenticalClassification(
        string xml,
        string targetNamespace)
    {
        var stringResult = _validator.Validate(xml, targetNamespace);

        var utf8Bytes = Encoding.UTF8.GetBytes(xml);
        var spanResult = _validator.Validate(utf8Bytes.AsSpan(), targetNamespace);

        using var syncStream = new MemoryStream(utf8Bytes, writable: false);
        var streamResult = _validator.Validate(syncStream, targetNamespace);

        using var asyncStream = new MemoryStream(utf8Bytes, writable: false);
        var asyncResult = await _validator.ValidateAsync(asyncStream, targetNamespace);

        spanResult.IsSuccess.Should().Be(stringResult.IsSuccess);
        streamResult.IsSuccess.Should().Be(stringResult.IsSuccess);
        asyncResult.IsSuccess.Should().Be(stringResult.IsSuccess);

        if (stringResult.IsFailure)
        {
            spanResult.Error.Code.Should().Be(stringResult.Error.Code);
            streamResult.Error.Code.Should().Be(stringResult.Error.Code);
            asyncResult.Error.Code.Should().Be(stringResult.Error.Code);

            spanResult.Error.Type.Should().Be(stringResult.Error.Type);
            streamResult.Error.Type.Should().Be(stringResult.Error.Type);
            asyncResult.Error.Type.Should().Be(stringResult.Error.Type);
        }
        else
        {
            stringResult.Value.Should().BeTrue();
            spanResult.Value.Should().BeTrue();
            streamResult.Value.Should().BeTrue();
            asyncResult.Value.Should().BeTrue();
        }
    }

    [Theory]
    [InlineData(XmlTestSamples.ValidXml)]
    [InlineData(XmlTestSamples.InvalidXml)]
    [InlineData(XmlTestSamples.XxeXml)]
    public void Property_P2_Determinism_ProducesIdenticalResultsWithoutMutatingCacheState(string xml)
    {
        var initialCount = _cache.Count;
        var baseline = _validator.Validate(xml, XmlTestSamples.TargetNamespace);

        for (int i = 0; i < 50; i++)
        {
            var current = _validator.Validate(xml, XmlTestSamples.TargetNamespace);
            current.IsSuccess.Should().Be(baseline.IsSuccess);
            if (baseline.IsFailure)
            {
                current.Error.Code.Should().Be(baseline.Error.Code);
                current.Error.Description.Should().Be(baseline.Error.Description);
            }
        }

        _cache.Count.Should().Be(initialCount);
        _cache.ContainsSchema(XmlTestSamples.TargetNamespace).Should().BeTrue();
    }

    [Fact]
    public async Task Property_P3_ExceptionFreeTotality_MutatedAndCorruptUtf8BytesNeverThrowUnhandledExceptions()
    {
        var rng = new Random(42);
        var seedBytes = Encoding.UTF8.GetBytes(XmlTestSamples.ValidXml);

        var pathologicalPayloads = new byte[][]
        {
            [],
            [0x00],
            [0xFF, 0xFE, 0xFD, 0xFC],
            [0xC0, 0xAF], // Overlong UTF-8 slash
            [0xED, 0xA0, 0x80], // UTF-8 encoded lone high surrogate U+D800
            [0xF0, 0x9F], // Truncated 4-byte UTF-8 sequence
            [0xEF, 0xBB, 0xBF], // Bare UTF-8 BOM without document
            [0xFF, 0xFE, 0x3C, 0x00], // Truncated UTF-16 LE BOM + '<'
            [0xFE, 0xFF, 0x00, 0x3C]  // Truncated UTF-16 BE BOM + '<'
        };

        foreach (var payload in pathologicalPayloads)
        {
            var spanRes = _validator.Validate(payload.AsSpan(), XmlTestSamples.TargetNamespace);
            spanRes.IsFailure.Should().BeTrue();

            using var s1 = new MemoryStream(payload, writable: false);
            var streamRes = _validator.Validate(s1, XmlTestSamples.TargetNamespace);
            streamRes.IsFailure.Should().BeTrue();

            using var s2 = new MemoryStream(payload, writable: false);
            var asyncRes = await _validator.ValidateAsync(s2, XmlTestSamples.TargetNamespace);
            asyncRes.IsFailure.Should().BeTrue();
        }

        for (int iteration = 0; iteration < 250; iteration++)
        {
            var mutated = (byte[])seedBytes.Clone();
            int mutationCount = rng.Next(1, 15);

            for (int m = 0; m < mutationCount; m++)
            {
                int op = rng.Next(3);
                int pos = rng.Next(mutated.Length);

                switch (op)
                {
                    case 0:
                        mutated[pos] ^= (byte)(1 << rng.Next(8));
                        break;
                    case 1:
                        mutated[pos] = (byte)rng.Next(256);
                        break;
                    case 2:
                        mutated[pos] = (byte)"<>\"'&/="[rng.Next(7)];
                        break;
                }
            }

            var spanRes = _validator.Validate(mutated.AsSpan(), XmlTestSamples.TargetNamespace);
            (spanRes.IsSuccess ? spanRes.Value : spanRes.IsFailure).Should().BeTrue();

            using var syncStream = new MemoryStream(mutated, writable: false);
            var streamRes = _validator.Validate(syncStream, XmlTestSamples.TargetNamespace);
            (streamRes.IsSuccess ? streamRes.Value : streamRes.IsFailure).Should().BeTrue();
        }
    }

    [Theory]
    [InlineData(XmlTestSamples.WarningOnlyXml, true, false)]
    [InlineData(XmlTestSamples.WarningAndErrorXml, false, false)]
    [InlineData("<WarningRoot xmlns=\"http://ericksonlopez.dev/warning\"><Total>100.50</Total></WarningRoot>", true, true)]
    public void Property_P4_TreatWarningsAsErrors_IsStrictlyMonotonic(
        string xml,
        bool expectedPermissiveSuccess,
        bool expectedStrictSuccess)
    {
        var permissiveValidator = new XmlSchemaValidator(_cache, new XmlValidationOptions
        {
            IncludeWarnings = true,
            TreatWarningsAsErrors = false
        });
        var strictValidator = new XmlSchemaValidator(_cache, new XmlValidationOptions
        {
            TreatWarningsAsErrors = true
        });

        var permissiveResult = permissiveValidator.Validate(xml, XmlTestSamples.WarningNamespace);
        var strictResult = strictValidator.Validate(xml, XmlTestSamples.WarningNamespace);

        permissiveResult.IsSuccess.Should().Be(expectedPermissiveSuccess);
        strictResult.IsSuccess.Should().Be(expectedStrictSuccess);

        // Monotonicity invariant: strict success implies permissive success (contrapositive: permissive failure => strict failure)
        if (permissiveResult.IsFailure)
        {
            strictResult.IsFailure.Should().BeTrue();
        }
    }

    [Fact]
    public void Property_P5_FailedSchemaOverwrite_PreservesExistingCompiledSchemaAndValidation()
    {
        var isolatedCache = new XmlSchemaCache();
        isolatedCache.RegisterSchema(XmlTestSamples.TargetNamespace, XmlTestSamples.SampleXsd);
        var validator = new XmlSchemaValidator(isolatedCache);

        // Attempt 1: Malformed XML overwrite
        Action malformedAct = () => isolatedCache.RegisterSchema(XmlTestSamples.TargetNamespace, "<xs:schema unclosed");
        malformedAct.Should().Throw<XmlException>();

        // Attempt 2: Structurally broken XSD overwrite
        const string brokenXsd = """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"
                       targetNamespace="http://ericksonlopez.dev/invoice"
                       xmlns:tns="http://ericksonlopez.dev/invoice">
              <xs:element name="Invoice" type="tns:NonExistentType" />
            </xs:schema>
            """;
        Action brokenSchemaAct = () => isolatedCache.RegisterSchema(XmlTestSamples.TargetNamespace, brokenXsd);
        brokenSchemaAct.Should().Throw<XmlSchemaException>();

        // Attempt 3: Prohibited DTD inside XSD overwrite
        const string dtdXsd = """
            <!DOCTYPE xs:schema [<!ENTITY boom "boom">]>
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="http://ericksonlopez.dev/invoice"/>
            """;
        Action dtdAct = () => isolatedCache.RegisterSchema(XmlTestSamples.TargetNamespace, dtdXsd);
        dtdAct.Should().Throw<XmlException>();

        // Prior compiled schema must remain 100% intact and functional
        isolatedCache.Count.Should().Be(1);
        isolatedCache.ContainsSchema(XmlTestSamples.TargetNamespace).Should().BeTrue();
        isolatedCache.IsRootElementDeclared(XmlTestSamples.TargetNamespace, "Invoice", XmlTestSamples.TargetNamespace).Should().BeTrue();
        validator.Validate(XmlTestSamples.ValidXml, XmlTestSamples.TargetNamespace).IsSuccess.Should().BeTrue();
    }
}
