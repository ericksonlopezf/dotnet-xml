// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Xml;
using EricksonLopez.Xml.Validation;

namespace EricksonLopez.Xml.Showcase.Levels;

public static class Level07ScalabilityAndThroughput
{
    private const string TargetNamespace = "https://ericksonlopez.dev/schemas/orders";

    private const string OrderXsd = """
        <?xml version="1.0" encoding="utf-8"?>
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"
                   targetNamespace="https://ericksonlopez.dev/schemas/orders"
                   xmlns="https://ericksonlopez.dev/schemas/orders"
                   elementFormDefault="qualified">
          <xs:element name="Order">
            <xs:complexType>
              <xs:sequence>
                <xs:element name="OrderId" type="xs:string" />
                <xs:element name="CustomerId" type="xs:string" />
              </xs:sequence>
            </xs:complexType>
          </xs:element>
        </xs:schema>
        """;

    private const string SampleXml = """
        <?xml version="1.0" encoding="utf-8"?>
        <Order xmlns="https://ericksonlopez.dev/schemas/orders">
          <OrderId>ORD-PERF-01</OrderId>
          <CustomerId>CUST-PERF-01</CustomerId>
        </Order>
        """;

    public static Task RunAsync()
    {
        Console.WriteLine("\n================================================================================");
        Console.WriteLine("  LEVEL 07: SCALABILITY, THROUGHPUT, AND MEMORY EFFICIENCY");
        Console.WriteLine("================================================================================\n");

        const int iterations = 1000;
        Console.WriteLine($"[1] Comparative End-to-End Validation Benchmark ({iterations} iterations):");

        // Precompiled approach setup + JIT warmup for both paths
        var cache = new XmlSchemaCache();
        cache.RegisterSchema(TargetNamespace, OrderXsd);
        var validator = new XmlSchemaValidator(cache);
        _ = validator.Validate(SampleXml, TargetNamespace);

        // Uncached approach: Ad-hoc schema compilation + validation on every request (Anti-XXE enforced)
        {
            var warmAdHocCache = new XmlSchemaCache();
            warmAdHocCache.RegisterSchema(TargetNamespace, OrderXsd);
            _ = new XmlSchemaValidator(warmAdHocCache).Validate(SampleXml, TargetNamespace);
        }

        var swUncached = Stopwatch.StartNew();
        for (int i = 0; i < iterations; i++)
        {
            var adHocCache = new XmlSchemaCache();
            adHocCache.RegisterSchema(TargetNamespace, OrderXsd);
            var adHocValidator = new XmlSchemaValidator(adHocCache);
            _ = adHocValidator.Validate(SampleXml, TargetNamespace);
        }
        swUncached.Stop();
        Console.WriteLine($"    • Ad-hoc compile + validate (No Cache): {swUncached.Elapsed.TotalMilliseconds,7:F2} ms (Total)");

        // EricksonLopez approach: Precompiled IXmlSchemaCache + validate
        var swCached = Stopwatch.StartNew();
        for (int i = 0; i < iterations; i++)
        {
            _ = validator.Validate(SampleXml, TargetNamespace);
        }
        swCached.Stop();
        Console.WriteLine($"    • Precompiled with IXmlSchemaCache:     {swCached.Elapsed.TotalMilliseconds,7:F2} ms (Total)");

        double speedup = swUncached.Elapsed.TotalMilliseconds / Math.Max(0.001, swCached.Elapsed.TotalMilliseconds);
        Console.WriteLine($"    ✔ Speedup Factor: ~{speedup:F1}x faster via precompiled schema cache.\n");

        // 2. Memory efficiency: UTF-8 ReadOnlySpan<byte>
        Console.WriteLine("[2] Throughput Demonstration with ReadOnlySpan<byte> (Native UTF-8 buffer):");
        byte[] utf8Bytes = Encoding.UTF8.GetBytes(SampleXml);

        var swSpan = Stopwatch.StartNew();
        for (int i = 0; i < iterations; i++)
        {
            ReadOnlySpan<byte> span = utf8Bytes;
            _ = validator.Validate(span, TargetNamespace);
        }
        swSpan.Stop();
        Console.WriteLine($"    • {iterations} validations on Span<byte>: {swSpan.ElapsedMilliseconds} ms");
        Console.WriteLine("      (Enables processing network and socket buffers without allocating strings on the heap/LOH)");

        Console.WriteLine("\n✔ Level 07 completed successfully.\n");
        return Task.CompletedTask;
    }
}
