// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Schema;

namespace EricksonLopez.Xml.Validation.Tests.Common;

public sealed class NullSchemaCacheMock : IXmlSchemaCache, IXmlSchemaSetProvider
{
    private readonly XmlSchemaSet? _schemaSet;

    public NullSchemaCacheMock(XmlSchemaSet? schemaSet = null)
    {
        _schemaSet = schemaSet;
    }

    public int Count => 1;
    public bool ContainsSchema(string targetNamespace) => true;
    public bool IsRootElementDeclared(string targetNamespace, string localName, string namespaceUri) => false;
    public void RegisterSchema(string targetNamespace, string xsdContent) { }
    public void RegisterSchema(string targetNamespace, Stream xsdStream) { }
    public void RegisterSchema(string targetNamespace, ReadOnlySpan<byte> utf8Xsd) { }
    public void Clear() { }

    public bool TryGetSchemaSet(
        string targetNamespace,
        out XmlSchemaSet? schemaSet,
        out HashSet<(string LocalName, string NamespaceUri)>? globalElements)
    {
        schemaSet = _schemaSet;
        globalElements = null;
        return true;
    }
}
