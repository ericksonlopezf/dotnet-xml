// Copyright © Erickson Lopez. MIT License.
using System.Text.Json.Serialization;

namespace EricksonLopez.Xml.Showcase.Support;

public sealed record OptionsSnapshotDto(
    bool IncludeWarnings,
    bool TreatWarningsAsErrors,
    long MaxCharactersInDocument,
    int MaxErrors,
    bool ProcessInlineSchema);

public sealed record ValidationReportDto(
    string Level,
    string TargetNamespace,
    bool IsSuccess,
    string? ErrorCode,
    string? ErrorDescription,
    OptionsSnapshotDto Options);

[JsonSourceGenerationOptions(WriteIndented = false, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(OptionsSnapshotDto))]
[JsonSerializable(typeof(ValidationReportDto))]
internal sealed partial class ShowcaseJsonContext : JsonSerializerContext
{
}
