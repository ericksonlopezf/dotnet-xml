// Copyright © Erickson Lopez. MIT License.

namespace EricksonLopez.Xml.Validation.ArchitectureTests;

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using AwesomeAssertions;
using EricksonLopez.Xml.Validation;
using Xunit;

[Trait("Category", "Architecture")]
public sealed class XmlArchitectureTests
{
    private static readonly Assembly ValidationAssembly = typeof(XmlSchemaValidator).Assembly;

    [Fact]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Reflection used for architectural verification in test harness.")]
    public void ValidationAssembly_ShouldNotDependOn_ForbiddenThirdPartyLibraries()
    {
        var violations = FindForbiddenDependencies(
            ValidationAssembly,
            "Microsoft.EntityFrameworkCore",
            "Dapper",
            "Newtonsoft.Json",
            "RabbitMQ.Client",
            "Confluent.Kafka",
            "Microsoft.AspNetCore",
            "System.Reflection.Emit");

        violations.Should().BeEmpty("EricksonLopez.Xml.Validation must remain lightweight and free of forbidden infrastructure dependencies.");
    }

    [Fact]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Reflection used for architectural verification in test harness.")]
    public void Interfaces_ShouldStartWith_I()
    {
        var nonCompliantInterfaces = ValidationAssembly.GetTypes()
            .Where(t => t.IsInterface && !t.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
            .Where(t => !t.Name.StartsWith('I') || (t.Name.Length > 1 && !char.IsUpper(t.Name[1])))
            .Select(t => t.FullName ?? t.Name)
            .ToArray();

        nonCompliantInterfaces.Should().BeEmpty("All interfaces in EricksonLopez.Xml.Validation must follow the 'I' prefix naming convention.");
    }

    [Fact]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Reflection used for architectural verification in test harness.")]
    public void ConcreteServices_ShouldBeSealed()
    {
        var unsealedClasses = ValidationAssembly.GetTypes()
            .Where(t =>
                t.IsClass &&
                !t.IsAbstract &&
                !t.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
            .Where(t => !t.IsSealed)
            .Select(t => t.FullName ?? t.Name)
            .ToArray();

        unsealedClasses.Should().BeEmpty("All concrete classes in EricksonLopez.Xml.Validation should be sealed to ensure predictable performance and prevent unintended inheritance.");
    }

    [Fact]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Reflection used for architectural verification in test harness.")]
    public void PublicTypes_ShouldResideIn_XmlValidationNamespace()
    {
        var violatingPublicTypes = ValidationAssembly.GetExportedTypes()
            .Where(t =>
                t.Namespace is null ||
                (!t.Namespace.Equals("EricksonLopez.Xml.Validation", StringComparison.Ordinal) &&
                 !t.Namespace.StartsWith("EricksonLopez.Xml.Validation.", StringComparison.Ordinal)))
            .Select(t => t.FullName ?? t.Name)
            .ToArray();

        violatingPublicTypes.Should().BeEmpty("All public types must reside within the EricksonLopez.Xml.Validation namespace hierarchy.");
    }

    [Fact]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Reflection used for architectural verification in test harness.")]
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "Reflection used for architectural verification in test harness.")]
    public void ProductionAssembly_ShouldHaveZero_ObsoleteMembers()
    {
        var obsoleteEntities = ValidationAssembly.GetExportedTypes()
            .SelectMany(t =>
            {
                var members = t.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);
                return members.Cast<MemberInfo>().Append(t);
            })
            .Where(m => m.GetCustomAttribute<ObsoleteAttribute>() is not null)
            .Select(m => $"{m.DeclaringType?.Name ?? "TopLevel"}.{m.Name}")
            .ToList();

        obsoleteEntities.Should().BeEmpty("EricksonLopez.Xml.Validation must enforce zero [Obsolete] across all types, methods, constructors, and properties.");
    }

    [Fact]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Reflection used for architectural verification in test harness.")]
    public void IXmlSchemaCache_Should_DeclareIsRootElementDeclaredAsAbstractMethod()
    {
        var interfaceType = typeof(IXmlSchemaCache);
        var method = interfaceType.GetMethod("IsRootElementDeclared");

        method.Should().NotBeNull("IXmlSchemaCache must define IsRootElementDeclared");
        method!.IsVirtual.Should().BeTrue("IsRootElementDeclared is part of an interface");
        method.IsAbstract.Should().BeTrue("IsRootElementDeclared must NOT have a default implementation because it cannot access the internal schema cache directly after the security refactor (XML-API-001)");

        var concreteType = typeof(XmlSchemaCache);
        var concreteMethod = concreteType.GetMethod("IsRootElementDeclared");

        concreteMethod.Should().NotBeNull();
        concreteMethod!.DeclaringType.Should().Be(concreteType, "XmlSchemaCache must override IsRootElementDeclared with an optimized dictionary lookup");
    }

    [Fact]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Reflection used for architectural verification in test harness.")]
    public void ProductionAssembly_ShouldOnlyReference_ApprovedLightweightDependencies()
    {
        var referencedNames = ValidationAssembly.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .ToArray();

        var forbiddenReferences = referencedNames
            .Where(name =>
                !name.StartsWith("System.", StringComparison.Ordinal) &&
                name is not ("System" or "netstandard" or "mscorlib"
                    or "EricksonLopez.Result"
                    or "Microsoft.Extensions.DependencyInjection.Abstractions"
                    or "Microsoft.Extensions.Logging.Abstractions"
                    or "Microsoft.Extensions.Options"))
            .ToArray();

        forbiddenReferences.Should().BeEmpty(
            "production package must depend solely on EricksonLopez.Result, Microsoft.Extensions.*.Abstractions/Options, and System.* BCL assemblies");

        referencedNames.Should().NotContain([
            "Microsoft.Extensions.DependencyInjection",
            "Microsoft.Extensions.Logging",
            "System.Security.Cryptography.Xml",
            "System.Xml.XDocument",
            "System.Xml.Linq",
            "System.Xml.XPath.XDocument"
        ]);
    }

    [Fact]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Reflection used for architectural verification in test harness.")]
    public void ProductionAssembly_ShouldNotDependOn_ExcludedXmlDomXsltCryptoOrSerializationNamespaces()
    {
        var violations = FindForbiddenDependencies(
            ValidationAssembly,
            "System.Xml.Linq",
            "System.Xml.Xsl",
            "System.Xml.Serialization",
            "System.Runtime.Serialization",
            "System.Security.Cryptography.Xml");

        violations.Should().BeEmpty(
            "EricksonLopez.Xml.Validation is a Tier-0 pull-streaming XSD validator and must not pull in DOM, XSLT, XMLDSig, or serialization engines.");
    }

    [Fact]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Reflection used for architectural verification in test harness.")]
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "Reflection used for architectural verification in test harness.")]
    public void ProductionAssembly_ShouldHaveZero_ExcludeFromCodeCoverageAttributes_AndBeStrongNamed()
    {
        var excludedMembers = ValidationAssembly.GetTypes()
            .Where(t => t.GetCustomAttribute<CompilerGeneratedAttribute>() is null)
            .SelectMany(t =>
            {
                var members = t.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                    .Where(m => m.GetCustomAttribute<CompilerGeneratedAttribute>() is null);
                return members.Cast<MemberInfo>().Append(t);
            })
            .Where(m => m.GetCustomAttribute<ExcludeFromCodeCoverageAttribute>() is not null)
            .Select(m => $"{m.DeclaringType?.Name ?? "TopLevel"}.{m.Name}")
            .ToList();

        excludedMembers.Should().BeEmpty("100% real line/branch/method coverage is mandatory without [ExcludeFromCodeCoverage] masking");

        var publicKeyToken = Convert.ToHexStringLower(ValidationAssembly.GetName().GetPublicKeyToken() ?? []);
        publicKeyToken.Should().Be("f3a287785b2818a1", "production assembly must be strong-named with EricksonLopez.snk");
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Reflection used for architectural verification in test harness.")]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "Reflection used for architectural verification in test harness.")]
    private static IReadOnlyList<string> FindForbiddenDependencies(Assembly assembly, params string[] forbiddenPrefixes)
    {
        var violations = new HashSet<string>(StringComparer.Ordinal);

        foreach (var referencedAssembly in assembly.GetReferencedAssemblies())
        {
            var assemblyName = referencedAssembly.Name ?? string.Empty;
            if (MatchesAnyPrefix(assemblyName, forbiddenPrefixes))
            {
                violations.Add($"AssemblyRef:{assemblyName}");
            }
        }

        foreach (var definedType in assembly.GetTypes())
        {
            InspectTypeGraph(definedType, forbiddenPrefixes, violations);

            const BindingFlags AllDeclared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            foreach (var field in definedType.GetFields(AllDeclared))
            {
                InspectTypeGraph(field.FieldType, forbiddenPrefixes, violations);
            }

            foreach (var property in definedType.GetProperties(AllDeclared))
            {
                InspectTypeGraph(property.PropertyType, forbiddenPrefixes, violations);
            }

            foreach (var method in definedType.GetMethods(AllDeclared))
            {
                InspectTypeGraph(method.ReturnType, forbiddenPrefixes, violations);
                foreach (var parameter in method.GetParameters())
                {
                    InspectTypeGraph(parameter.ParameterType, forbiddenPrefixes, violations);
                }
            }

            foreach (var ctor in definedType.GetConstructors(AllDeclared))
            {
                foreach (var parameter in ctor.GetParameters())
                {
                    InspectTypeGraph(parameter.ParameterType, forbiddenPrefixes, violations);
                }
            }
        }

        var assemblyFileName = $"{assembly.GetName().Name}.dll";
        var assemblyPath = Path.Combine(AppContext.BaseDirectory, assemblyFileName);
        if (File.Exists(assemblyPath))
        {
            using var peStream = File.OpenRead(assemblyPath);
            using var peReader = new PEReader(peStream);
            if (peReader.HasMetadata)
            {
                var metadataReader = peReader.GetMetadataReader();
                foreach (var asmRefHandle in metadataReader.AssemblyReferences)
                {
                    var asmRef = metadataReader.GetAssemblyReference(asmRefHandle);
                    var asmName = metadataReader.GetString(asmRef.Name);
                    if (MatchesAnyPrefix(asmName, forbiddenPrefixes))
                    {
                        violations.Add($"AssemblyRef:{asmName}");
                    }
                }

                foreach (var typeRefHandle in metadataReader.TypeReferences)
                {
                    var current = metadataReader.GetTypeReference(typeRefHandle);
                    while (current.ResolutionScope.Kind == HandleKind.TypeReference)
                    {
                        current = metadataReader.GetTypeReference((TypeReferenceHandle)current.ResolutionScope);
                    }

                    var ns = metadataReader.GetString(current.Namespace);
                    var name = metadataReader.GetString(current.Name);
                    var fullName = string.IsNullOrEmpty(ns) ? name : $"{ns}.{name}";

                    if (MatchesAnyPrefix(ns, forbiddenPrefixes) || MatchesAnyPrefix(fullName, forbiddenPrefixes))
                    {
                        violations.Add($"TypeRef:{fullName}");
                    }
                }
            }
        }

        return violations.OrderBy(v => v, StringComparer.Ordinal).ToArray();
    }

    private static void InspectTypeGraph(Type? type, string[] forbiddenPrefixes, HashSet<string> violations)
    {
        if (type is null)
        {
            return;
        }

        if (type.IsArray || type.IsByRef || type.IsPointer)
        {
            InspectTypeGraph(type.GetElementType(), forbiddenPrefixes, violations);
            return;
        }

        if (!type.IsGenericParameter)
        {
            var ns = type.Namespace ?? string.Empty;
            var fullName = type.FullName ?? type.Name;
            if (MatchesAnyPrefix(ns, forbiddenPrefixes) || MatchesAnyPrefix(fullName, forbiddenPrefixes))
            {
                violations.Add($"Type:{fullName}");
            }
        }

        if (type.IsGenericType)
        {
            foreach (var genericArg in type.GetGenericArguments())
            {
                if (!genericArg.IsGenericParameter)
                {
                    InspectTypeGraph(genericArg, forbiddenPrefixes, violations);
                }
            }
        }
    }

    private static bool MatchesAnyPrefix(string candidate, string[] prefixes)
    {
        if (string.IsNullOrEmpty(candidate))
        {
            return false;
        }

        for (var i = 0; i < prefixes.Length; i++)
        {
            var prefix = prefixes[i];
            if (candidate.Equals(prefix, StringComparison.Ordinal) ||
                candidate.StartsWith(prefix + ".", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
