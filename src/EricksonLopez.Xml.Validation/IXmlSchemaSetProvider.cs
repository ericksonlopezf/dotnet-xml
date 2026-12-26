// Copyright © Erickson Lopez. MIT License.
using System.Collections.Generic;
using System.Xml.Schema;

namespace EricksonLopez.Xml.Validation;

/// <summary>
/// Provides internal atomic access to the compiled <see cref="XmlSchemaSet"/> and its declared global elements from the cache.
/// </summary>
/// <remarks>
/// Kept intentionally internal to prevent consumers from mutating the global cache,
/// thus securing the library against thread-safety bypasses (XML-API-001) and ensuring snapshot isolation
/// during concurrent cache invalidations.
/// </remarks>
internal interface IXmlSchemaSetProvider
{
    /// <summary>
    /// Attempts to atomically retrieve the precompiled <see cref="XmlSchemaSet"/> and its declared global root elements
    /// for the specified namespace.
    /// </summary>
    /// <param name="targetNamespace">The target XML namespace of the schema to look up.</param>
    /// <param name="schemaSet">
    /// When this method returns, contains the precompiled <see cref="XmlSchemaSet"/> associated with the target namespace if found;
    /// otherwise, <see langword="null"/>.
    /// </param>
    /// <param name="globalElements">
    /// When this method returns, contains the pre-indexed set of global root element qualified names
    /// <c>(LocalName, NamespaceUri)</c> declared in the schema set if found; otherwise, <see langword="null"/>.
    /// </param>
    /// <returns>
    /// <see langword="true"/> if the schema set was found in the cache; otherwise, <see langword="false"/>.
    /// </returns>
    bool TryGetSchemaSet(
        string targetNamespace,
        out XmlSchemaSet? schemaSet,
        out HashSet<(string LocalName, string NamespaceUri)>? globalElements);
}
