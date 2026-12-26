// Copyright © Erickson Lopez. MIT License.
// Native AOT smoke-test for EricksonLopez.Xml.Validation.
// This program is compiled and published with PublishAot=true to verify
// that the library works correctly under NativeAOT without reflection or
// trimming issues.
//
// Run: dotnet publish -r win-x64 -c Release
//      dotnet publish -r linux-x64 -c Release

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Xml.Validation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

Console.WriteLine("EricksonLopez.Xml.Validation — Native AOT Smoke Test");
Console.WriteLine("=".PadRight(55, '='));

const string targetNamespace = "http://ericksonlopez.dev/invoice";
const string sampleXsd = """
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
        </xs:complexType>
      </xs:element>
    </xs:schema>
    """;

const string validXml = """
    <Invoice xmlns="http://ericksonlopez.dev/invoice">
        <Id>INV-AOT-001</Id>
        <Total>999.99</Total>
    </Invoice>
    """;

const string invalidXml = """
    <Invoice xmlns="http://ericksonlopez.dev/invoice">
        <Id>INV-AOT-002</Id>
    </Invoice>
    """;

const string xxeXml = """
    <!DOCTYPE Invoice [<!ENTITY xxe SYSTEM "file:///etc/passwd">]>
    <Invoice xmlns="http://ericksonlopez.dev/invoice">
        <Id>&xxe;</Id>
        <Total>100</Total>
    </Invoice>
    """;

int passed = 0;
int failed = 0;

void Assert(string testName, bool condition, string? details = null)
{
    if (condition)
    {
        Console.WriteLine($"  [PASS] {testName}");
        passed++;
    }
    else
    {
        Console.WriteLine($"  [FAIL] {testName}{(details is not null ? $": {details}" : "")}");
        failed++;
    }
}

Console.WriteLine("\n[1] Cache Registration");
var cache = new XmlSchemaCache();
cache.RegisterSchema(targetNamespace, sampleXsd);
Assert("RegisterSchema (string)", cache.ContainsSchema(targetNamespace));
Assert("Count == 1", cache.Count == 1);
Assert("IsRootElementDeclared (Invoice)", cache.IsRootElementDeclared(targetNamespace, "Invoice", targetNamespace));
Assert("!IsRootElementDeclared (NonExistent)", !cache.IsRootElementDeclared(targetNamespace, "NonExistent", targetNamespace));

Console.WriteLine("\n[2] Registration from ReadOnlySpan<byte>");
cache.Clear();
var xsdBytes = Encoding.UTF8.GetBytes(sampleXsd);
cache.RegisterSchema(targetNamespace, xsdBytes.AsSpan());
Assert("RegisterSchema (Span<byte>)", cache.ContainsSchema(targetNamespace));

Console.WriteLine("\n[3] Registration from Stream");
cache.Clear();
using var xsdStream = new MemoryStream(Encoding.UTF8.GetBytes(sampleXsd));
cache.RegisterSchema(targetNamespace, xsdStream);
Assert("RegisterSchema (Stream)", cache.ContainsSchema(targetNamespace));

Console.WriteLine("\n[4] Validate (string) — Happy Path");
var validator = new XmlSchemaValidator(cache);
var result1 = validator.Validate(validXml, targetNamespace);
Assert("Valid XML → IsSuccess", result1.IsSuccess);
Assert("Valid XML → Value is true", result1.IsSuccess && result1.Value);

Console.WriteLine("\n[5] Validate (string) — Schema Violation");
var result2 = validator.Validate(invalidXml, targetNamespace);
Assert("Invalid XML → IsFailure", result2.IsFailure);
Assert("Invalid XML → Code == SchemaViolation", result2.IsFailure && result2.Error.Code == "XmlValidation.SchemaViolation");

Console.WriteLine("\n[6] Validate (string) — Anti-XXE Protection");
var result3 = validator.Validate(xxeXml, targetNamespace);
Assert("XXE XML → IsFailure", result3.IsFailure);
Assert("XXE XML → Code == XmlMalformed", result3.IsFailure && result3.Error.Code == "XmlValidation.XmlMalformed");

Console.WriteLine("\n[7] Validate (Stream)");
using var xmlStream = new MemoryStream(Encoding.UTF8.GetBytes(validXml));
var result4 = validator.Validate(xmlStream, targetNamespace);
Assert("Valid XML Stream → IsSuccess", result4.IsSuccess);

Console.WriteLine("\n[8] Validate (ReadOnlySpan<byte>)");
var xmlBytes = Encoding.UTF8.GetBytes(validXml);
var result5 = validator.Validate(xmlBytes.AsSpan(), targetNamespace);
Assert("Valid XML Bytes → IsSuccess", result5.IsSuccess);

Console.WriteLine("\n[9] ValidateAsync (Stream)");
using var asyncStream = new MemoryStream(Encoding.UTF8.GetBytes(validXml));
var result6 = await validator.ValidateAsync(asyncStream, targetNamespace, CancellationToken.None);
Assert("ValidateAsync Valid XML → IsSuccess", result6.IsSuccess);

Console.WriteLine("\n[10] ValidateAsync — Unregistered Schema");
using var unregStream = new MemoryStream(Encoding.UTF8.GetBytes("<x/>"));
var result7 = await validator.ValidateAsync(unregStream, "urn:not.registered");
Assert("Unregistered → IsFailure", result7.IsFailure);
Assert("Unregistered → Code == SchemaNotRegistered", result7.IsFailure && result7.Error.Code == "XmlValidation.SchemaNotRegistered");

Console.WriteLine("\n[11] XmlValidationOptions — IncludeWarnings");
var options = new XmlValidationOptions { IncludeWarnings = true };
var validatorWithOptions = new XmlSchemaValidator(cache, options);
var result8 = validatorWithOptions.Validate(validXml, targetNamespace);
Assert("IncludeWarnings=true, valid XML → IsSuccess", result8.IsSuccess);

Console.WriteLine("\n[12] ValidateAsync — Pre-cancelled Token");
using var cts = new CancellationTokenSource();
cts.Cancel();
using var cancelStream = new MemoryStream(Encoding.UTF8.GetBytes(validXml));
try
{
    await validator.ValidateAsync(cancelStream, targetNamespace, cts.Token);
    Assert("Pre-cancelled token → should have thrown", false, "Expected OperationCanceledException");
}
catch (OperationCanceledException)
{
    Assert("Pre-cancelled token → OperationCanceledException", true);
}

Console.WriteLine("\n[13] Cache — Clear and Count");
var cache2 = new XmlSchemaCache();
cache2.RegisterSchema(targetNamespace, sampleXsd);
Assert("Count == 1 before clear", cache2.Count == 1);
cache2.Clear();
Assert("Count == 0 after clear", cache2.Count == 0);
Assert("ContainsSchema false after clear", !cache2.ContainsSchema(targetNamespace));
Assert("!IsRootElementDeclared after clear", !cache2.IsRootElementDeclared(targetNamespace, "Invoice", targetNamespace));

Console.WriteLine("\n[14] File & Directory Schema Registration (XmlSchemaCacheExtensions)");
var aotTempDir = Path.Combine(Path.GetTempPath(), "EL_AotSmoke_" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(aotTempDir);
try
{
    var singleFile = Path.Combine(aotTempDir, "single-invoice.xsd");
    File.WriteAllText(singleFile, sampleXsd, Encoding.UTF8);

    var fileCache = new XmlSchemaCache();
    fileCache.RegisterSchemaFile(targetNamespace, singleFile);
    Assert("RegisterSchemaFile registers schema", fileCache.ContainsSchema(targetNamespace));

    var multiDir = Path.Combine(aotTempDir, "multi");
    Directory.CreateDirectory(multiDir);
    const string splitNs = "http://ericksonlopez.dev/aot-split";
    File.WriteAllText(Path.Combine(multiDir, "01-types.xsd"), """
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"
                   targetNamespace="http://ericksonlopez.dev/aot-split"
                   elementFormDefault="qualified">
          <xs:simpleType name="SkuCode">
            <xs:restriction base="xs:string">
              <xs:minLength value="3" />
            </xs:restriction>
          </xs:simpleType>
        </xs:schema>
        """, Encoding.UTF8);
    File.WriteAllText(Path.Combine(multiDir, "02-root.xsd"), """
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"
                   targetNamespace="http://ericksonlopez.dev/aot-split"
                   xmlns:tns="http://ericksonlopez.dev/aot-split"
                   elementFormDefault="qualified">
          <xs:element name="CatalogItem" type="tns:SkuCode" />
        </xs:schema>
        """, Encoding.UTF8);

    var dirCache = new XmlSchemaCache();
    var registeredFiles = dirCache.RegisterSchemasFromDirectory(multiDir);
    Assert("RegisterSchemasFromDirectory returns 2 files", registeredFiles == 2);
    Assert("RegisterSchemasFromDirectory merges same namespace into 1 entry", dirCache.Count == 1);
    var dirValidator = new XmlSchemaValidator(dirCache);
    Assert("Merged directory schema validates XML", dirValidator.Validate("<CatalogItem xmlns=\"http://ericksonlopez.dev/aot-split\">SKU-01</CatalogItem>", splitNs).IsSuccess);
}
finally
{
    if (Directory.Exists(aotTempDir))
    {
        Directory.Delete(aotTempDir, recursive: true);
    }
}

Console.WriteLine("\n[15] Microsoft DI (AddXmlValidation) & Active [LoggerMessage] EventIds 1001-1005");
var spyLogger = new AotSpyLogger();
var services = new ServiceCollection();
services.AddSingleton<ILogger<XmlSchemaValidator>>(spyLogger);
services.AddXmlValidation(o =>
{
    o.MaxErrors = 10;
    o.TreatWarningsAsErrors = true;
    o.MaxCharactersInDocument = 50_000;
    o.ProcessInlineSchema = false;
});
using (var sp = services.BuildServiceProvider())
{
    var diOptions = sp.GetRequiredService<IOptions<XmlValidationOptions>>().Value;
    Assert("DI IOptions propagated MaxErrors == 10", diOptions.MaxErrors == 10);
    Assert("DI IOptions TreatWarningsAsErrors implies IncludeWarnings", diOptions.IncludeWarnings);

    var diCache = sp.GetRequiredService<IXmlSchemaCache>();
    diCache.RegisterSchema(targetNamespace, sampleXsd);
    var diValidator = sp.GetRequiredService<IXmlSchemaValidator>();

    _ = diValidator.Validate("<x/>", "urn:unregistered"); // 1001
    _ = diValidator.Validate(invalidXml, targetNamespace); // 1002
    _ = diValidator.Validate(validXml, targetNamespace);   // 1003
    _ = diValidator.Validate("<unclosed", targetNamespace); // 1005

    using var cancelCts = new CancellationTokenSource();
    using var slowStream = new AotChunkedCancelStream(Encoding.UTF8.GetBytes(validXml), cancelCts);
    try
    {
        await diValidator.ValidateAsync(slowStream, targetNamespace, cancelCts.Token);
        Assert("Intra-loop cancellation throws OperationCanceledException", false);
    }
    catch (OperationCanceledException)
    {
        Assert("Intra-loop cancellation throws OperationCanceledException", true); // 1004
    }

    Assert("EventId 1001 emitted under AOT", spyLogger.EventIds.Contains(1001));
    Assert("EventId 1002 emitted under AOT", spyLogger.EventIds.Contains(1002));
    Assert("EventId 1003 emitted under AOT", spyLogger.EventIds.Contains(1003));
    Assert("EventId 1004 emitted under AOT", spyLogger.EventIds.Contains(1004));
    Assert("EventId 1005 emitted under AOT", spyLogger.EventIds.Contains(1005));
}

Console.WriteLine("\n[16] PE Read-Only UTF-8 Literal & Standard xml:lang Attribute");
ReadOnlySpan<byte> peLiteralXml = """
    <Invoice xml:lang="en" xmlns="http://ericksonlopez.dev/invoice">
        <Id>INV-PE-LITERAL</Id>
        <Total>42.00</Total>
    </Invoice>
    """u8;
var peResult = validator.Validate(peLiteralXml, targetNamespace);
Assert("PE read-only UTF-8 literal + xml:lang → IsSuccess", peResult.IsSuccess);

var sliceBuf = new byte[8];
var emptySliceRes = validator.Validate(sliceBuf.AsSpan(4, 0), targetNamespace);
Assert("Zero-length non-null slice → XmlMalformed", emptySliceRes.IsFailure && emptySliceRes.Error.Code == "XmlValidation.XmlMalformed");

Console.WriteLine("\n[17] Forward-Only Non-Seekable Stream");
using (var forwardSync = new AotNonSeekableStream(Encoding.UTF8.GetBytes(validXml)))
{
    var fwdRes = validator.Validate(forwardSync, targetNamespace);
    Assert("Forward-only sync stream → IsSuccess", fwdRes.IsSuccess);
    Assert("Forward-only sync stream left open", !forwardSync.IsDisposed);
}

Console.WriteLine("\n" + "=".PadRight(55, '='));
Console.WriteLine($"Results: {passed} passed, {failed} failed");

if (failed > 0)
{
    Console.Error.WriteLine($"NATIVE AOT SMOKE TEST FAILED: {failed} assertion(s) failed.");
    return 1;
}

Console.WriteLine("NATIVE AOT SMOKE TEST PASSED. All assertions verified.");
return 0;

internal sealed class AotSpyLogger : ILogger<XmlSchemaValidator>
{
    public HashSet<int> EventIds { get; } = [];
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        _ = formatter(state, exception);
        EventIds.Add(eventId.Id);
    }
}

internal sealed class AotNonSeekableStream(byte[] data) : Stream
{
    private int _pos;
    public bool IsDisposed { get; private set; }
    public override bool CanRead => !IsDisposed;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var rem = data.Length - _pos;
        if (rem <= 0) return 0;
        var n = Math.Min(count, Math.Min(16, rem));
        Buffer.BlockCopy(data, _pos, buffer, offset, n);
        _pos += n;
        return n;
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        IsDisposed = true;
        base.Dispose(disposing);
    }
}

internal sealed class AotChunkedCancelStream(byte[] data, CancellationTokenSource cts) : Stream
{
    private int _pos;
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var rem = data.Length - _pos;
        if (rem <= 0) return 0;
        var n = Math.Min(count, Math.Min(8, rem));
        Buffer.BlockCopy(data, _pos, buffer, offset, n);
        _pos += n;
        if (_pos >= 8) cts.Cancel();
        return n;
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var rem = data.Length - _pos;
        if (rem <= 0) return ValueTask.FromResult(0);
        var n = Math.Min(buffer.Length, Math.Min(8, rem));
        data.AsMemory(_pos, n).CopyTo(buffer);
        _pos += n;
        if (_pos >= 8) cts.Cancel();
        return ValueTask.FromResult(n);
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
