// Copyright © Erickson Lopez. MIT License.
using System;
using System.Threading.Tasks;
using EricksonLopez.Result;
using EricksonLopez.Xml.Validation;

namespace EricksonLopez.Xml.Showcase.Levels;

public static class Level10EnterpriseArchitecture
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

    private const string TrustedXml = """
        <Order xmlns="https://ericksonlopez.dev/schemas/orders">
          <OrderId>ENTERPRISE-2026-X1</OrderId>
          <CustomerId>CORP-GLOBAL</CustomerId>
        </Order>
        """;

    private const string UntrustedTamperedXml = """
        <Order xmlns="https://ericksonlopez.dev/schemas/orders">
          <OrderId>ENTERPRISE-2026-X1</OrderId>
          <!-- Missing mandatory CustomerId -->
        </Order>
        """;

    private const string MalformedUntrustedXml = """
        <!DOCTYPE Order [<!ENTITY xxe "blocked">]>
        <Order xmlns="https://ericksonlopez.dev/schemas/orders"><OrderId>&xxe;</OrderId></Order>
        """;

    public static Task RunAsync()
    {
        Console.WriteLine("\n================================================================================");
        Console.WriteLine("  LEVEL 10: ENTERPRISE ARCHITECTURE AND DEFENSIVE PERIMETER PIPELINE");
        Console.WriteLine("================================================================================\n");

        var cache = new XmlSchemaCache();
        cache.RegisterSchema(TargetNamespace, OrderXsd);
        var validator = new XmlSchemaValidator(cache);

        var pipeline = new EnterpriseXmlIngestionPipeline(validator);

        Console.WriteLine("[1] Processing trusted XML document through enterprise pipeline:");
        var successResponse = pipeline.Execute(TrustedXml, TargetNamespace);
        Console.WriteLine($"    • Pipeline Result: {successResponse.Status} (HTTP {successResponse.HttpStatusCode})");
        Console.WriteLine($"    • Message: {successResponse.Message}\n");

        Console.WriteLine("[2] Processing structurally invalid XML document (RFC 9457 -> 422 Unprocessable Content):");
        var failedResponse = pipeline.Execute(UntrustedTamperedXml, TargetNamespace);
        Console.WriteLine($"    • Pipeline Result: {failedResponse.Status} (HTTP {failedResponse.HttpStatusCode})");
        Console.WriteLine($"    • Message: {failedResponse.Message}\n");

        Console.WriteLine("[3] Processing malformed / DTD-laden XML document (RFC 9457 -> 400 Bad Request):");
        var malformedResponse = pipeline.Execute(MalformedUntrustedXml, TargetNamespace);
        Console.WriteLine($"    • Pipeline Result: {malformedResponse.Status} (HTTP {malformedResponse.HttpStatusCode})");
        Console.WriteLine($"    • Message: {malformedResponse.Message}");

        Console.WriteLine("\n✔ Level 10 completed successfully.\n");
        return Task.CompletedTask;
    }

    private sealed record PipelineResponse(int HttpStatusCode, string Status, string Message);

    private sealed class EnterpriseXmlIngestionPipeline
    {
        private readonly IXmlSchemaValidator _validator;

        public EnterpriseXmlIngestionPipeline(IXmlSchemaValidator validator)
        {
            _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        }

        public PipelineResponse Execute(string rawXml, string targetNamespace)
        {
            // Step 1 (Perimeter Firewall): Structural validation and Anti-XXE
            var validationResult = _validator.Validate(rawXml, targetNamespace);

            if (validationResult.IsFailure)
            {
                // RFC 9457 Problem Details status mapping by taxonomy code
                var (httpStatus, title) = validationResult.Error.Code switch
                {
                    "XmlValidation.XmlMalformed" => (400, "Bad Request"),
                    "XmlValidation.SchemaViolation" => (422, "Unprocessable Content"),
                    "XmlValidation.SchemaNotRegistered" => (422, "Unprocessable Content (Unsupported Namespace)"),
                    _ => (500, "Internal Server Error")
                };

                // Defensive short-circuit: No deserializer or application handler is executed
                return new PipelineResponse(
                    HttpStatusCode: httpStatus,
                    Status: "REJECTED_AT_PERIMETER",
                    Message: $"[{httpStatus} {title}] {validationResult.Error.Description}");
            }

            // Step 2: Safe deserialization and downstream processing guaranteed
            return new PipelineResponse(
                HttpStatusCode: 200,
                Status: "ACCEPTED_AND_PROCESSED",
                Message: "[200 OK] XML document verified and processed successfully into the domain core.");
        }
    }
}
