using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Cowlook.Providers.Dav.Protocol;

/// <summary>Reads and writes XML. An answer with a DTD, with entities of its own or with deep nesting is refused.</summary>
internal static class DavXml
{
    private const int MaxDepth = 32;

    /// <exception cref="FormatException">The bytes are no acceptable XML.</exception>
    public static XElement Read(byte[] body)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = Math.Max(1, body.Length),
            IgnoreComments = true,
            IgnoreProcessingInstructions = true
        };
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(body), settings);
            return ReadElement(reader);
        }
        catch (Exception exception) when (exception is XmlException or DecoderFallbackException or ArgumentException)
        {
            throw new FormatException("The answer is no valid XML.", exception);
        }
    }

    public static byte[] Write(XElement root)
    {
        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, new() { Encoding = new UTF8Encoding(false) }))
        {
            root.Save(writer);
        }

        return stream.ToArray();
    }

    private static XElement ReadElement(XmlReader reader)
    {
        reader.MoveToContent();
        var root = CreateElement(reader);
        var open = new Stack<XElement>();
        if (reader.IsEmptyElement)
        {
            return root;
        }

        open.Push(root);
        while (open.Count != 0 && reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element when open.Count >= MaxDepth:
                    throw new XmlException("The elements are nested too deeply.");
                case XmlNodeType.Element:
                    var isEmpty = reader.IsEmptyElement;
                    var element = CreateElement(reader);
                    open.Peek().Add(element);
                    if (!isEmpty)
                    {
                        open.Push(element);
                    }

                    break;
                case XmlNodeType.EndElement:
                    open.Pop();
                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace:
                    open.Peek().Add(reader.Value);
                    break;
                default:
                    break;
            }
        }

        return open.Count == 0 ? root : throw new XmlException("The document ends too early.");
    }

    private static XElement CreateElement(XmlReader reader)
    {
        var element = new XElement(XName.Get(reader.LocalName, reader.NamespaceURI));
        for (var isAttribute = reader.MoveToFirstAttribute(); isAttribute; isAttribute = reader.MoveToNextAttribute())
        {
            if (reader.NamespaceURI != "http://www.w3.org/2000/xmlns/")
            {
                element.SetAttributeValue(XName.Get(reader.LocalName, reader.NamespaceURI), reader.Value);
            }
        }

        reader.MoveToElement();
        return element;
    }
}
