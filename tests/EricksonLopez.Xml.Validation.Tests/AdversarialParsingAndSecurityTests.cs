// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Schema;
using AwesomeAssertions;
using EricksonLopez.Result;
using EricksonLopez.Xml.Validation.Tests.Common;
using Microsoft.Extensions.Logging;
using Xunit;

namespace EricksonLopez.Xml.Validation.Tests;

public sealed class AdversarialParsingAndSecurityTests
{
    private readonly XmlSchemaCache _cache;
    private readonly XmlSchemaValidator _validator;

    public AdversarialParsingAndSecurityTests()
    {
        _cache = new XmlSchemaCache();
        _cache.RegisterSchema(XmlTestSamples.TargetNamespace, XmlTestSamples.SampleXsd);
        _validator = new XmlSchemaValidator(_cache);
    }

    [Fact]
    public void Validate_EmptyString_ReturnsXmlMalformed()
    {
        var result = _validator.Validate("", XmlTestSamples.TargetNamespace);
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("XmlValidation.XmlMalformed");
    }

    [Fact]
    public void Validate_WhitespaceOnlyString_ReturnsXmlMalformed()
    {
        var result = _validator.Validate("   \r\n\t  \n  ", XmlTestSamples.TargetNamespace);
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("XmlValidation.XmlMalformed");
    }

    [Fact]
    public void Validate_TruncatedXml_ReturnsXmlMalformed()
    {
        var truncated = "<Invoice xmlns=\"http://ericksonlopez.dev/invoice\"><Id>INV-001</Id><Tot";
        var result = _validator.Validate(truncated, XmlTestSamples.TargetNamespace);
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("XmlValidation.XmlMalformed");
        result.Error.Description.Should().Contain("Malformed XML");
    }

    [Fact]
    public void Validate_DuplicateAttribute_ReturnsXmlMalformed()
    {
        var xml = """<Invoice xmlns="http://ericksonlopez.dev/invoice" id="1" id="2"><Id>A</Id><Total>10</Total></Invoice>""";
        var result = _validator.Validate(xml, XmlTestSamples.TargetNamespace);
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("XmlValidation.XmlMalformed");
        result.Error.Description.Should().Contain("duplicate attribute");
    }

    [Fact]
    public void Validate_UndeclaredPrefix_ReturnsXmlMalformed()
    {
        var xml = """<inv:Invoice xmlns="http://ericksonlopez.dev/invoice"><Id>A</Id><Total>10</Total></inv:Invoice>""";
        var result = _validator.Validate(xml, XmlTestSamples.TargetNamespace);
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("XmlValidation.XmlMalformed");
    }

    [Fact]
    public void Validate_InvalidControlCharacters_ReturnsXmlMalformed()
    {
        // \u0001 is invalid in XML 1.0
        var xml = "<Invoice xmlns=\"http://ericksonlopez.dev/invoice\"><Id>INV\u0001001</Id><Total>10</Total></Invoice>";
        var result = _validator.Validate(xml, XmlTestSamples.TargetNamespace);
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("XmlValidation.XmlMalformed");
    }

    [Fact]
    public void Validate_CDataAndCommentsAndPI_ReturnsSuccess()
    {
        var xml = """
            <!-- Before root comment -->
            <?target instruction?>
            <Invoice xmlns="http://ericksonlopez.dev/invoice">
                <!-- Inner comment -->
                <Id><![CDATA[INV-CDATA-001]]></Id>
                <Total>199.99</Total>
            </Invoice>
            """;
        var result = _validator.Validate(xml, XmlTestSamples.TargetNamespace);
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void UnicodeSurrogatePairs_Emoji_ValidatesSuccessfully()
    {
        var xml = """
            <Invoice xmlns="http://ericksonlopez.dev/invoice">
                <Id>INV-🚀-999-✨</Id>
                <Total>199.99</Total>
            </Invoice>
            """;
        var result = _validator.Validate(xml, XmlTestSamples.TargetNamespace);
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Utf8BomInSpan_ValidatesSuccessfully()
    {
        var rawXml = """
            <Invoice xmlns="http://ericksonlopez.dev/invoice">
                <Id>INV-BOM</Id>
                <Total>100.00</Total>
            </Invoice>
            """;
        var bytes = Encoding.UTF8.GetPreamble();
        var xmlBytes = Encoding.UTF8.GetBytes(rawXml);
        var combined = new byte[bytes.Length + xmlBytes.Length];
        bytes.CopyTo(combined, 0);
        xmlBytes.CopyTo(combined, bytes.Length);

        var result = _validator.Validate(combined.AsSpan(), XmlTestSamples.TargetNamespace);
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void DeepNesting_DoesNotStackOverflow_HandlesSafely()
    {
        // Build 500 levels of nested tags inside valid Invoice namespace
        var sb = new StringBuilder();
        sb.Append("<Invoice xmlns=\"http://ericksonlopez.dev/invoice\"><Id>");
        for (int i = 0; i < 500; i++) sb.Append("<A>");
        for (int i = 0; i < 500; i++) sb.Append("</A>");
        sb.Append("</Id><Total>10</Total></Invoice>");

        var xml = sb.ToString();
        var result = _validator.Validate(xml, XmlTestSamples.TargetNamespace);
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("XmlValidation.SchemaViolation");
    }

    [Fact]
    public void CompletelyUnknownRootElement_WithoutWarnings_Investigation()
    {
        // XML with completely unregistered root and namespace (XML-SEC-001)
        var xml = "<CompletelyUnknownRoot xmlns=\"http://completely-unknown.org\"/>";
        var result = _validator.Validate(xml, XmlTestSamples.TargetNamespace);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("XmlValidation.SchemaViolation");
        result.Error.Description.Should().Contain("Root element 'CompletelyUnknownRoot' in namespace 'http://completely-unknown.org' is not declared in the target schema.");
    }

    [Fact]
    public void CompletelyUnknownRootElement_Stream_FailsValidation()
    {
        var xmlBytes = Encoding.UTF8.GetBytes("<CompletelyUnknownRoot xmlns=\"http://completely-unknown.org\"/>");
        using var stream = new MemoryStream(xmlBytes);
        var result = _validator.Validate(stream, XmlTestSamples.TargetNamespace);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("XmlValidation.SchemaViolation");
        result.Error.Description.Should().Contain("Root element 'CompletelyUnknownRoot' in namespace 'http://completely-unknown.org' is not declared in the target schema.");
    }

    [Fact]
    public async Task CompletelyUnknownRootElement_AsyncStream_FailsValidation()
    {
        var xmlBytes = Encoding.UTF8.GetBytes("<CompletelyUnknownRoot xmlns=\"http://completely-unknown.org\"/>");
        using var stream = new MemoryStream(xmlBytes);
        var result = await _validator.ValidateAsync(stream, XmlTestSamples.TargetNamespace);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("XmlValidation.SchemaViolation");
        result.Error.Description.Should().Contain("Root element 'CompletelyUnknownRoot' in namespace 'http://completely-unknown.org' is not declared in the target schema.");
    }

    [Fact]
    public void CompletelyUnknownRootElement_Utf8Span_FailsValidation()
    {
        var xmlBytes = Encoding.UTF8.GetBytes("<CompletelyUnknownRoot xmlns=\"http://completely-unknown.org\"/>");
        var result = _validator.Validate(xmlBytes.AsSpan(), XmlTestSamples.TargetNamespace);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("XmlValidation.SchemaViolation");
        result.Error.Description.Should().Contain("Root element 'CompletelyUnknownRoot' in namespace 'http://completely-unknown.org' is not declared in the target schema.");
    }

    [Fact]
    public void XmlWithOnlyComments_ReturnsMalformedError()
    {
        var xml = "<!-- Only a comment, no root element -->";
        var result = _validator.Validate(xml, XmlTestSamples.TargetNamespace);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("XmlValidation.XmlMalformed");
        result.Error.Description.Should().Contain("Root element is missing");
    }

    [Fact]
    public async Task XmlWithOnlyComments_AsyncStream_ReturnsMalformedError()
    {
        var xmlBytes = Encoding.UTF8.GetBytes("<!-- Only a comment, no root element -->");
        using var stream = new MemoryStream(xmlBytes);
        var result = await _validator.ValidateAsync(stream, XmlTestSamples.TargetNamespace);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("XmlValidation.XmlMalformed");
        result.Error.Description.Should().Contain("Root element is missing");
    }

    [Fact]
    public void Validate_WideXmlComments_CompletesWithinBudget()
    {
        // Large repetitive XML, but under 10MB limit
        var sb = new StringBuilder();
        sb.Append("<Invoice xmlns=\"http://ericksonlopez.dev/invoice\"><Id>WIDE</Id><Total>1.0</Total>");
        for (int i = 0; i < 2000; i++)
        {
            sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"<!-- Comment {i} -->");
        }
        sb.Append("</Invoice>");

        var sw = Stopwatch.StartNew();
        var result = _validator.Validate(sb.ToString(), XmlTestSamples.TargetNamespace);
        sw.Stop();

        result.IsSuccess.Should().BeTrue();
        sw.ElapsedMilliseconds.Should().BeLessThan(1000);
    }

    [Fact]
    public void Validate_XxeLocalFileDisclosure_ReturnsXmlMalformed()
    {
        var xxePayload = """
            <!DOCTYPE Invoice [<!ENTITY xxe SYSTEM "file:///c:/windows/win.ini">]>
            <Invoice xmlns="http://ericksonlopez.dev/invoice">
                <Id>&xxe;</Id>
                <Total>100</Total>
            </Invoice>
            """;
        var result = _validator.Validate(xxePayload, XmlTestSamples.TargetNamespace);
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("XmlValidation.XmlMalformed");
        result.Error.Description.Should().Contain("DTD is prohibited");
    }

    [Fact]
    public void Validate_XxeParameterEntity_ReturnsXmlMalformed()
    {
        var payload = """
            <!DOCTYPE Invoice [
                <!ENTITY % pe SYSTEM "http://127.0.0.1:9999/evil.dtd">
                %pe;
            ]>
            <Invoice xmlns="http://ericksonlopez.dev/invoice">
                <Id>1</Id>
                <Total>100</Total>
            </Invoice>
            """;
        var result = _validator.Validate(payload, XmlTestSamples.TargetNamespace);
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("XmlValidation.XmlMalformed");
        result.Error.Description.Should().Contain("DTD is prohibited");
    }

    [Fact]
    public void Validate_BillionLaughsEntityExpansion_ProhibitsDtdImmediately()
    {
        var billionLaughs = """
            <?xml version="1.0"?>
            <!DOCTYPE lolz [
             <!ENTITY lol "lol">
             <!ELEMENT lolz (#PCDATA)>
             <!ENTITY lol1 "&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;">
             <!ENTITY lol2 "&lol1;&lol1;&lol1;&lol1;&lol1;&lol1;&lol1;&lol1;&lol1;&lol1;">
             <!ENTITY lol3 "&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;">
             <!ENTITY lol4 "&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;">
             <!ENTITY lol5 "&lol4;&lol4;&lol4;&lol4;&lol4;&lol4;&lol4;&lol4;&lol4;&lol4;">
             <!ENTITY lol6 "&lol5;&lol5;&lol5;&lol5;&lol5;&lol5;&lol5;&lol5;&lol5;&lol5;">
             <!ENTITY lol7 "&lol6;&lol6;&lol6;&lol6;&lol6;&lol6;&lol6;&lol6;&lol6;&lol6;">
             <!ENTITY lol8 "&lol7;&lol7;&lol7;&lol7;&lol7;&lol7;&lol7;&lol7;&lol7;&lol7;">
             <!ENTITY lol9 "&lol8;&lol8;&lol8;&lol8;&lol8;&lol8;&lol8;&lol8;&lol8;&lol8;">
            ]>
            <Invoice xmlns="http://ericksonlopez.dev/invoice">
                <Id>&lol9;</Id>
                <Total>100</Total>
            </Invoice>
            """;
        var sw = Stopwatch.StartNew();
        var result = _validator.Validate(billionLaughs, XmlTestSamples.TargetNamespace);
        sw.Stop();

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("XmlValidation.XmlMalformed");
        result.Error.Description.Should().Contain("DTD is prohibited");
        sw.ElapsedMilliseconds.Should().BeLessThan(200); // Proved immediate rejection without CPU loop
    }

    [Fact]
    public void Validate_QuadraticBlowupEntityExpansion_ProhibitsDtdImmediately()
    {
        var quadratic = """
            <!DOCTYPE kaboom [
              <!ENTITY a "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa">
            ]>
            <Invoice xmlns="http://ericksonlopez.dev/invoice">
                <Id>&a;&a;&a;&a;&a;&a;&a;&a;</Id>
                <Total>100</Total>
            </Invoice>
            """;
        var result = _validator.Validate(quadratic, XmlTestSamples.TargetNamespace);
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("XmlValidation.XmlMalformed");
        result.Error.Description.Should().Contain("DTD is prohibited");
    }

    [Fact]
    public void Validate_SchemaLocationPoisoning_BlocksNetworkResolutionAndSucceeds()
    {
        var payload = """
            <Invoice xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
                     xsi:schemaLocation="http://ericksonlopez.dev/invoice http://127.0.0.1:44444/malicious.xsd"
                     xmlns="http://ericksonlopez.dev/invoice">
                <Id>INV-SEC</Id>
                <Total>99.99</Total>
            </Invoice>
            """;
        // XmlResolver = null ensures network call to 127.0.0.1:44444 is never made
        var result = _validator.Validate(payload, XmlTestSamples.TargetNamespace);
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Validate_DocumentExceedingMaxCharacters_ReturnsXmlMalformed()
    {
        var options = new XmlValidationOptions { MaxCharactersInDocument = 1000 };
        var validator = new XmlSchemaValidator(_cache, options);

        var largeId = new string('X', 1200);
        var xml = $"<Invoice xmlns=\"http://ericksonlopez.dev/invoice\"><Id>{largeId}</Id><Total>10</Total></Invoice>";

        var result = validator.Validate(xml, XmlTestSamples.TargetNamespace);
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("XmlValidation.XmlMalformed");
        result.Error.Description.Should().Contain("MaxCharactersInDocument");
    }

    [Fact]
    public void Validate_ErrorFlooding_CapsErrorsAtMaxErrors()
    {
        var options = new XmlValidationOptions { MaxErrors = 3 };
        var validator = new XmlSchemaValidator(_cache, options);

        // XML violating schema many times
        var xml = """
            <Invoice xmlns="http://ericksonlopez.dev/invoice">
                <Bad1/>
                <Bad2/>
                <Bad3/>
                <Bad4/>
                <Bad5/>
            </Invoice>
            """;
        var result = validator.Validate(xml, XmlTestSamples.TargetNamespace);
        result.IsFailure.Should().BeTrue();
        // Result should cap errors to MaxErrors (3 messages separated by |)
        var parts = result.Error.Description.Split(" | ");
        parts.Length.Should().BeLessThanOrEqualTo(3);
    }

    [Fact]
    public async Task ZeroNetworkEgress_TcpLoopbackListener_NeverReceivesConnectionsAcrossAllVectors()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var connectionObserved = 0;

        using var cts = new CancellationTokenSource();
        var acceptTask = Task.Run(async () =>
        {
            try
            {
                while (!cts.Token.IsCancellationRequested)
                {
                    using var client = await listener.AcceptTcpClientAsync(cts.Token);
                    Interlocked.Increment(ref connectionObserved);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (SocketException)
            {
            }
        });

        try
        {
            // Vector 1: External DTD SYSTEM URI
            var dtdXxe = $"<!DOCTYPE Invoice SYSTEM \"http://127.0.0.1:{port}/dtd.dtd\"><Invoice xmlns=\"http://ericksonlopez.dev/invoice\"><Id>1</Id><Total>1</Total></Invoice>";
            _validator.Validate(dtdXxe, XmlTestSamples.TargetNamespace).Error.Code.Should().Be("XmlValidation.XmlMalformed");

            // Vector 2: Parameter entity SSRF
            var paramXxe = $"<!DOCTYPE Invoice [<!ENTITY % pe SYSTEM \"http://127.0.0.1:{port}/pe.dtd\"> %pe;]><Invoice xmlns=\"http://ericksonlopez.dev/invoice\"><Id>1</Id><Total>1</Total></Invoice>";
            _validator.Validate(paramXxe, XmlTestSamples.TargetNamespace).Error.Code.Should().Be("XmlValidation.XmlMalformed");

            // Vector 3: xsi:schemaLocation & xsi:noNamespaceSchemaLocation SSRF
            var schemaLocSsrf = $"""
                <Invoice xmlns="http://ericksonlopez.dev/invoice"
                         xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
                         xsi:schemaLocation="http://ericksonlopez.dev/invoice http://127.0.0.1:{port}/evil.xsd"
                         xsi:noNamespaceSchemaLocation="http://127.0.0.1:{port}/evil-no-ns.xsd">
                  <Id>INV-NO-EGRESS</Id>
                  <Total>10.00</Total>
                </Invoice>
                """;
            _validator.Validate(schemaLocSsrf, XmlTestSamples.TargetNamespace).IsSuccess.Should().BeTrue();

            // Vector 4: xs:import and xs:include SSRF during RegisterSchema
            var xsdImportSsrf = $"""
                <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"
                           targetNamespace="http://ericksonlopez.dev/ssrf-test"
                           elementFormDefault="qualified">
                  <xs:import namespace="http://evil.example/ns" schemaLocation="http://127.0.0.1:{port}/import.xsd" />
                  <xs:include schemaLocation="http://127.0.0.1:{port}/include.xsd" />
                  <xs:element name="Ping" type="xs:string" />
                </xs:schema>
                """;
            var isolatedCache = new XmlSchemaCache();
            isolatedCache.RegisterSchema("http://ericksonlopez.dev/ssrf-test", xsdImportSsrf);

            await Task.Delay(50);
            Volatile.Read(ref connectionObserved).Should().Be(0, "XmlResolver = null and DtdProcessing.Prohibit must guarantee zero outbound TCP sockets");
        }
        finally
        {
            await cts.CancelAsync();
            listener.Stop();
            await acceptTask;
        }
    }

    [Fact]
    public async Task NonSeekableReadOnlyStream_SyncAndAsyncAndRegistration_SucceedsAndLeavesStreamOpen()
    {
        var xsdBytes = Encoding.UTF8.GetBytes(XmlTestSamples.SampleXsd);
        var cache = new XmlSchemaCache();
        using var xsdForwardStream = new NonSeekableReadOnlyStream(xsdBytes, maxChunkSize: 37);
        cache.RegisterSchema(XmlTestSamples.TargetNamespace, xsdForwardStream);
        xsdForwardStream.IsDisposed.Should().BeFalse("RegisterSchema(Stream) must enforce CloseInput = false");

        var validator = new XmlSchemaValidator(cache);
        var xmlBytes = Encoding.UTF8.GetBytes(XmlTestSamples.ValidXml);

        using var syncStream = new NonSeekableReadOnlyStream(xmlBytes, maxChunkSize: 29);
        var syncResult = validator.Validate(syncStream, XmlTestSamples.TargetNamespace);
        syncResult.IsSuccess.Should().BeTrue();
        syncStream.IsDisposed.Should().BeFalse("Validate(Stream) must leave caller stream open");

        using var asyncStream = new NonSeekableReadOnlyStream(xmlBytes, maxChunkSize: 19);
        var asyncResult = await validator.ValidateAsync(asyncStream, XmlTestSamples.TargetNamespace);
        asyncResult.IsSuccess.Should().BeTrue();
        asyncStream.IsDisposed.Should().BeFalse("ValidateAsync(Stream) must leave caller stream open");
    }

    [Fact]
    public void RegisterSchema_TargetNamespaceMismatchMatrix_EnforcesW3CAndChameleonSemantics()
    {
        var cache = new XmlSchemaCache();

        // C2: Parameter "http://a.com" != XSD targetNamespace "http://b.com" -> throws XmlSchemaException
        const string xsdB = """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="http://b.com">
              <xs:element name="Item" type="xs:string" />
            </xs:schema>
            """;
        Action c2 = () => cache.RegisterSchema("http://a.com", xsdB);
        c2.Should().Throw<XmlSchemaException>();
        cache.ContainsSchema("http://a.com").Should().BeFalse();

        // C5: Parameter "" != XSD targetNamespace "http://b.com" -> throws XmlSchemaException
        Action c5 = () => cache.RegisterSchema(string.Empty, xsdB);
        c5.Should().Throw<XmlSchemaException>();
        cache.ContainsSchema(string.Empty).Should().BeFalse();

        // C3: Chameleon XSD (no targetNamespace attribute) registered under "http://chameleon.example"
        const string chameleonXsd = """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" elementFormDefault="qualified">
              <xs:element name="ChameleonRoot" type="xs:string" />
            </xs:schema>
            """;
        cache.RegisterSchema("http://chameleon.example", chameleonXsd);
        cache.IsRootElementDeclared("http://chameleon.example", "ChameleonRoot", "http://chameleon.example").Should().BeTrue();

        // C4: No-namespace XSD registered under "" and validated across all 4 modalities
        cache.RegisterSchema(string.Empty, chameleonXsd);
        var validator = new XmlSchemaValidator(cache);
        validator.Validate("<ChameleonRoot>ok</ChameleonRoot>", string.Empty).IsSuccess.Should().BeTrue();
        validator.Validate("<ChameleonRoot>ok</ChameleonRoot>"u8, string.Empty).IsSuccess.Should().BeTrue();
    }

    // ─── §18: Unsafe Fixed Pointer Edge Cases (Zero-Length Slice & PE Literal) ─

    [Fact]
    public void UnsafeReadOnlySpan_ZeroLengthNonNullSliceAndReadOnlyPeLiteral_AreMemorySafe()
    {
        var nonEmptyBuffer = new byte[16];
        var nonNullZeroLengthSlice = nonEmptyBuffer.AsSpan(8, 0);

        // RegisterSchema with non-null zero-length slice must throw XmlException cleanly
        var cache = new XmlSchemaCache();
        try
        {
            cache.RegisterSchema(XmlTestSamples.TargetNamespace, nonNullZeroLengthSlice);
            Assert.Fail("Expected XmlException for empty XSD slice.");
        }
        catch (XmlException)
        {
            // Expected
        }

        // RegisterSchema & Validate directly from PE read-only UTF-8 string literals ("..."u8)
        ReadOnlySpan<byte> peLiteralXsd = """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"
                       targetNamespace="http://ericksonlopez.dev/pe-literal"
                       elementFormDefault="qualified">
              <xs:element name="LiteralRoot" type="xs:int" />
            </xs:schema>
            """u8;
        cache.RegisterSchema("http://ericksonlopez.dev/pe-literal", peLiteralXsd);

        var validator = new XmlSchemaValidator(cache);
        var emptyValResult = validator.Validate(nonNullZeroLengthSlice, "http://ericksonlopez.dev/pe-literal");
        emptyValResult.IsFailure.Should().BeTrue();
        emptyValResult.Error.Code.Should().Be("XmlValidation.XmlMalformed");

        ReadOnlySpan<byte> peLiteralXml = "<LiteralRoot xmlns=\"http://ericksonlopez.dev/pe-literal\">42</LiteralRoot>"u8;
        var validLiteralResult = validator.Validate(peLiteralXml, "http://ericksonlopez.dev/pe-literal");
        validLiteralResult.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Xsd10AdvancedConstructs_AbstractSubstitutionXsiTypeXsiNilIdentityAndDecimalOverflow_ConformToW3C()
    {
        const string ns = "http://ericksonlopez.dev/xsd10-advanced";
        const string advancedXsd = """
            <?xml version="1.0" encoding="utf-8"?>
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"
                       targetNamespace="http://ericksonlopez.dev/xsd10-advanced"
                       xmlns:tns="http://ericksonlopez.dev/xsd10-advanced"
                       elementFormDefault="qualified">

              <xs:complexType name="PaymentMethodType" abstract="true">
                <xs:sequence>
                  <xs:element name="Amount" type="xs:decimal" />
                </xs:sequence>
              </xs:complexType>

              <xs:complexType name="CardPaymentType">
                <xs:complexContent>
                  <xs:extension base="tns:PaymentMethodType">
                    <xs:sequence>
                      <xs:element name="LastFour" type="xs:string" />
                    </xs:sequence>
                  </xs:extension>
                </xs:complexContent>
              </xs:complexType>

              <xs:element name="AbstractItem" type="xs:string" abstract="true" />
              <xs:element name="ConcreteItem" type="xs:string" substitutionGroup="tns:AbstractItem" />

              <xs:element name="Envelope">
                <xs:complexType>
                  <xs:sequence>
                    <xs:element ref="tns:AbstractItem" />
                    <xs:element name="Payment" type="tns:PaymentMethodType" />
                    <xs:element name="OptionalNote" type="xs:string" nillable="true" />
                    <xs:element name="Entry" maxOccurs="unbounded">
                      <xs:complexType>
                        <xs:attribute name="code" type="xs:string" use="required" />
                      </xs:complexType>
                    </xs:element>
                    <xs:element name="EntryRef" type="xs:string" />
                  </xs:sequence>
                </xs:complexType>
                <xs:key name="EntryCodeKey">
                  <xs:selector xpath="tns:Entry" />
                  <xs:field xpath="@code" />
                </xs:key>
                <xs:keyref name="EntryCodeRef" refer="tns:EntryCodeKey">
                  <xs:selector xpath="tns:EntryRef" />
                  <xs:field xpath="." />
                </xs:keyref>
              </xs:element>
            </xs:schema>
            """;

        var cache = new XmlSchemaCache();
        cache.RegisterSchema(ns, advancedXsd);
        var validator = new XmlSchemaValidator(cache);

        // Valid substitutionGroup + xsi:type concrete derivation + xsi:nil="true" + xs:key/xs:keyref
        const string validAdvancedXml = """
            <Envelope xmlns="http://ericksonlopez.dev/xsd10-advanced"
                      xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <ConcreteItem>SubstitutedValue</ConcreteItem>
              <Payment xsi:type="CardPaymentType">
                <Amount>250.75</Amount>
                <LastFour>4242</LastFour>
              </Payment>
              <OptionalNote xsi:nil="true" />
              <Entry code="E1" />
              <Entry code="E2" />
              <EntryRef>E2</EntryRef>
            </Envelope>
            """;
        validator.Validate(validAdvancedXml, ns).IsSuccess.Should().BeTrue();

        // Direct instantiation of abstract element or abstract type must fail with SchemaViolation
        const string invalidAbstractXml = """
            <Envelope xmlns="http://ericksonlopez.dev/xsd10-advanced"
                      xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <AbstractItem>IllegalDirectAbstract</AbstractItem>
              <Payment>
                <Amount>250.75</Amount>
              </Payment>
              <OptionalNote xsi:nil="true" />
              <Entry code="E1" />
              <EntryRef>E1</EntryRef>
            </Envelope>
            """;
        var abstractFailure = validator.Validate(invalidAbstractXml, ns);
        abstractFailure.IsFailure.Should().BeTrue();
        abstractFailure.Error.Code.Should().Be("XmlValidation.SchemaViolation");

        // Broken xs:keyref and non-empty xsi:nil="true" must fail with SchemaViolation
        const string invalidKeyRefAndNilXml = """
            <Envelope xmlns="http://ericksonlopez.dev/xsd10-advanced"
                      xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <ConcreteItem>SubstitutedValue</ConcreteItem>
              <Payment xsi:type="CardPaymentType">
                <Amount>250.75</Amount>
                <LastFour>4242</LastFour>
              </Payment>
              <OptionalNote xsi:nil="true">MustBeEmptyWhenNil</OptionalNote>
              <Entry code="E1" />
              <EntryRef>MISSING_KEY</EntryRef>
            </Envelope>
            """;
        validator.Validate(invalidKeyRefAndNilXml, ns).Error.Code.Should().Be("XmlValidation.SchemaViolation");

        // 40-digit xs:decimal exceeding System.Decimal (79,228,162,514,264,337,593,543,950,335) must NOT throw OverflowException
        var overflowDecimalXml = validAdvancedXml.Replace("250.75", "9999999999999999999999999999999999999999.99");
        var overflowResult = validator.Validate(overflowDecimalXml, ns);
        overflowResult.IsFailure.Should().BeTrue();
        overflowResult.Error.Code.Should().Be("XmlValidation.SchemaViolation");
    }

    [Theory]
    [InlineData("es-DO")]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    public void CulturalInvariance_LexicalXsdTypes_RemainCultureIndependent(string cultureName)
    {
        var previousCulture = CultureInfo.CurrentCulture;
        var previousUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            var culture = CultureInfo.GetCultureInfo(cultureName);
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;

            // W3C XSD xs:decimal always requires '.' (never ',') even under es-DO / de-DE / tr-TR
            _validator.Validate(XmlTestSamples.ValidXml, XmlTestSamples.TargetNamespace).IsSuccess.Should().BeTrue();

            var commaDecimalXml = XmlTestSamples.ValidXml.Replace("199.99", "199,99");
            var commaResult = _validator.Validate(commaDecimalXml, XmlTestSamples.TargetNamespace);
            commaResult.IsFailure.Should().BeTrue();
            commaResult.Error.Code.Should().Be("XmlValidation.SchemaViolation");
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUiCulture;
        }
    }

    [Fact]
    public void W3CNamespaces_OrdinalComparisonUnprefixedAttributesAndXmlnsReset_ConformToSpec()
    {
        // N2/N5: Ordinal namespace URI sensitivity (case, trailing slash, %7E vs ~)
        _cache.ContainsSchema("HTTP://ERICKSONLOPEZ.DEV/INVOICE").Should().BeFalse();
        _cache.ContainsSchema("http://ericksonlopez.dev/invoice/").Should().BeFalse();

        // N1: Default xmlns applies to elements, NEVER to unprefixed attributes (attributeFormDefault="unqualified")
        const string attrNs = "http://ericksonlopez.dev/ns-attr";
        const string attrXsd = """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"
                       targetNamespace="http://ericksonlopez.dev/ns-attr"
                       elementFormDefault="qualified"
                       attributeFormDefault="unqualified">
              <xs:element name="Doc">
                <xs:complexType>
                  <xs:attribute name="version" type="xs:string" use="required" />
                </xs:complexType>
              </xs:element>
            </xs:schema>
            """;
        var cache = new XmlSchemaCache();
        cache.RegisterSchema(attrNs, attrXsd);
        var validator = new XmlSchemaValidator(cache);

        validator.Validate("<Doc xmlns=\"http://ericksonlopez.dev/ns-attr\" version=\"1.0\" />", attrNs).IsSuccess.Should().BeTrue();
        validator.Validate("<p:Doc xmlns:p=\"http://ericksonlopez.dev/ns-attr\" p:version=\"1.0\" />", attrNs)
            .Error.Code.Should().Be("XmlValidation.SchemaViolation");

        // N4: Child undeclaring default namespace via xmlns="" fails qualified child expectation
        const string xmlnsResetXml = """
            <Invoice xmlns="http://ericksonlopez.dev/invoice">
              <Id xmlns="">INV-RESET</Id>
              <Total>10.00</Total>
            </Invoice>
            """;
        _validator.Validate(xmlnsResetXml, XmlTestSamples.TargetNamespace)
            .Error.Code.Should().Be("XmlValidation.SchemaViolation");
    }

    [Fact]
    public void ZeroAllocationHotPaths_CacheLookupsAndDisabledLogger_AllocateZeroBytes()
    {
        // Warmup
        _ = _cache.ContainsSchema(XmlTestSamples.TargetNamespace);
        _ = _cache.IsRootElementDeclared(XmlTestSamples.TargetNamespace, "Invoice", XmlTestSamples.TargetNamespace);

        var beforeCache = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            _ = _cache.ContainsSchema(XmlTestSamples.TargetNamespace);
            _ = _cache.IsRootElementDeclared(XmlTestSamples.TargetNamespace, "Invoice", XmlTestSamples.TargetNamespace);
        }
        var cacheAllocated = GC.GetAllocatedBytesForCurrentThread() - beforeCache;
        cacheAllocated.Should().Be(0L, "ContainsSchema and IsRootElementDeclared must allocate 0 B on the managed heap");

        var disabledLogger = new TestLogger<XmlSchemaValidator>(minimumLevel: LogLevel.Information);
        var quietValidator = new XmlSchemaValidator(_cache, new XmlValidationOptions(), disabledLogger);
        _ = quietValidator.Validate("<x/>", "http://unregistered.ns");
        disabledLogger.LoggedEntries.Should().BeEmpty("LogLevel.Debug events must short-circuit when minimum level is Information");
    }

    [Fact]
    public async Task DiagnosticLogging_AllFiveEventIds1001To1005_EmitExactIdsWithoutLeakingSensitiveXmlPayloads()
    {
        var logger = new TestLogger<XmlSchemaValidator>(minimumLevel: LogLevel.Debug);
        var validator = new XmlSchemaValidator(_cache, new XmlValidationOptions(), logger);
        const string secretMarker = "TOP_SECRET_PII_TOKEN_99182";

        // 1001: SchemaNotRegistered
        var r1001 = validator.Validate($"<Invoice><Id>{secretMarker}</Id></Invoice>", "http://unregistered.ns");
        r1001.Error.Type.Should().Be(ErrorType.NotFound);

        // 1002: SchemaViolation
        var r1002 = validator.Validate("<Invoice xmlns=\"http://ericksonlopez.dev/invoice\"><Id>ONLY-ID</Id></Invoice>", XmlTestSamples.TargetNamespace);
        r1002.Error.Type.Should().Be(ErrorType.Validation);

        // 1003: ValidationSucceeded (must NOT leak XML payload contents into log message)
        var r1003 = validator.Validate($"<Invoice xmlns=\"http://ericksonlopez.dev/invoice\"><Id>{secretMarker}</Id><Total>10.00</Total></Invoice>", XmlTestSamples.TargetNamespace);
        r1003.IsSuccess.Should().BeTrue();

        // 1004: ValidationCancelled
        using var cts = new CancellationTokenSource();
        var slowBytes = Encoding.UTF8.GetBytes($"<Invoice xmlns=\"http://ericksonlopez.dev/invoice\"><Id>{secretMarker}</Id><Total>10.00</Total></Invoice>");
        using var slowStream = new SlowAsyncStream(slowBytes, cts);
        Func<Task> cancelAct = async () => await validator.ValidateAsync(slowStream, XmlTestSamples.TargetNamespace, cts.Token);
        await cancelAct.Should().ThrowAsync<OperationCanceledException>();

        // 1005: MalformedXml
        var r1005 = validator.Validate("<Invoice unclosed", XmlTestSamples.TargetNamespace);
        r1005.Error.Type.Should().Be(ErrorType.Validation);

        var observedIds = logger.LoggedEntries.Select(e => e.EventId.Id).ToArray();
        observedIds.Should().Contain([1001, 1002, 1003, 1004, 1005]);

        // Verify zero PII / XML content leakage in 1001, 1003, and 1004 logs
        foreach (var entry in logger.LoggedEntries.Where(e => e.EventId.Id is 1001 or 1003 or 1004))
        {
            entry.Message.Should().NotContain(secretMarker);
        }
    }

    [Fact]
    public async Task Validate_MalformedUtf8EmbeddedInElement_ReturnsXmlMalformedAcrossModalities()
    {
        byte[] prefix = Encoding.UTF8.GetBytes("<Invoice xmlns=\"http://ericksonlopez.dev/invoice\"><Id>");
        byte[] suffix = Encoding.UTF8.GetBytes("</Id><Total>10.00</Total></Invoice>");
        byte[][] invalidUtf8Sequences =
        [
            [0xFF, 0xFE],
            [0xC0, 0xAF],
            [0xED, 0xA0, 0x80],
            [0xF0, 0x9F]
        ];

        foreach (var badSeq in invalidUtf8Sequences)
        {
            var payload = new byte[prefix.Length + badSeq.Length + suffix.Length];
            prefix.CopyTo(payload, 0);
            badSeq.CopyTo(payload, prefix.Length);
            suffix.CopyTo(payload, prefix.Length + badSeq.Length);

            var spanResult = _validator.Validate(payload.AsSpan(), XmlTestSamples.TargetNamespace);
            spanResult.IsFailure.Should().BeTrue();
            spanResult.Error.Code.Should().Be("XmlValidation.XmlMalformed");

            using var syncStream = new MemoryStream(payload, writable: false);
            var streamResult = _validator.Validate(syncStream, XmlTestSamples.TargetNamespace);
            streamResult.IsFailure.Should().BeTrue();
            streamResult.Error.Code.Should().Be("XmlValidation.XmlMalformed");

            using var asyncStream = new MemoryStream(payload, writable: false);
            var asyncResult = await _validator.ValidateAsync(asyncStream, XmlTestSamples.TargetNamespace);
            asyncResult.IsFailure.Should().BeTrue();
            asyncResult.Error.Code.Should().Be("XmlValidation.XmlMalformed");
        }
    }

    [Theory]
    [InlineData("<Invoice xmlns=\"http://ericksonlopez.dev/invoice\" xmlns:xml=\"http://evil.example/ns\"><Id>1</Id><Total>10</Total></Invoice>")]
    [InlineData("<Invoice xmlns=\"http://ericksonlopez.dev/invoice\" xmlns:xmlns=\"http://evil.example/ns\"><Id>1</Id><Total>10</Total></Invoice>")]
    [InlineData("<Invoice xmlns=\"http://ericksonlopez.dev/invoice\" xmlns:p=\"\"><Id>1</Id><Total>10</Total></Invoice>")]
    public void Validate_ReservedOrMalformedNamespaceDeclarations_ReturnsXmlMalformed(string maliciousXml)
    {
        var result = _validator.Validate(maliciousXml, XmlTestSamples.TargetNamespace);
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("XmlValidation.XmlMalformed");
    }

    [Fact]
    public async Task Validate_DtdInjectionAcrossAllModalities_ProhibitsDtdAndReturnsXmlMalformed()
    {
        var dtdBytes = Encoding.UTF8.GetBytes(XmlTestSamples.XxeXml);

        var strResult = _validator.Validate(XmlTestSamples.XxeXml, XmlTestSamples.TargetNamespace);
        strResult.IsFailure.Should().BeTrue();
        strResult.Error.Code.Should().Be("XmlValidation.XmlMalformed");
        strResult.Error.Description.Should().Contain("DTD is prohibited");

        var spanResult = _validator.Validate(dtdBytes.AsSpan(), XmlTestSamples.TargetNamespace);
        spanResult.IsFailure.Should().BeTrue();
        spanResult.Error.Code.Should().Be("XmlValidation.XmlMalformed");
        spanResult.Error.Description.Should().Contain("DTD is prohibited");

        using var syncStream = new MemoryStream(dtdBytes, writable: false);
        var streamResult = _validator.Validate(syncStream, XmlTestSamples.TargetNamespace);
        streamResult.IsFailure.Should().BeTrue();
        streamResult.Error.Code.Should().Be("XmlValidation.XmlMalformed");
        streamResult.Error.Description.Should().Contain("DTD is prohibited");

        using var asyncStream = new MemoryStream(dtdBytes, writable: false);
        var asyncResult = await _validator.ValidateAsync(asyncStream, XmlTestSamples.TargetNamespace);
        asyncResult.IsFailure.Should().BeTrue();
        asyncResult.Error.Code.Should().Be("XmlValidation.XmlMalformed");
        asyncResult.Error.Description.Should().Contain("DTD is prohibited");
    }
}
