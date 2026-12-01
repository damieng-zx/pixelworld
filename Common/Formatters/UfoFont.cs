using System;
using PixelWorld.Fonts;
using System.Collections.Generic;
using System.IO;
using System.Xml;

namespace PixelWorld.Formatters;

public static class UfoFontFormatter
{
    private static readonly XmlWriterSettings XmlWriterSettings = new() { Indent = true, NewLineChars = "\n" };

    public static void Write(Font font, String path)
    {
        var basePath = Path.Join(path, "glyphs");
        Directory.CreateDirectory(basePath);

        var doc = new XmlDocument();

        var glyphElement = doc.CreateElement("glyph");
        doc.AppendChild(glyphElement);
        var nameAttribute = doc.CreateAttribute("name", "");
        glyphElement.Attributes.Append(nameAttribute);
        glyphElement.Attributes.Append(CreateAttribute("format", "2"));
        var advanceElement = doc.CreateElement("advance");
        var widthAttribute = CreateAttribute("width", "800");
        advanceElement.Attributes.Append(widthAttribute);
        glyphElement.AppendChild(advanceElement);
        var unicodeElement = doc.CreateElement("unicode");
        var hexAttribute = doc.CreateAttribute("hex", "");
        unicodeElement.Attributes.Append(hexAttribute);
        glyphElement.AppendChild(unicodeElement);
        var outlineElement = doc.CreateElement("outline");
        glyphElement.AppendChild(outlineElement);

        foreach (var (key, glyphData) in font.Glyphs)
        {
            var name = GlyphNames.For(key);
            nameAttribute.Value = name;
            hexAttribute.Value = ((Int32)key).ToString("X4");
            outlineElement.RemoveAll();

            for (var y = 0; y < glyphData.Height; y++)
            for (var x = 0; x < glyphData.Width; x++)
                if (glyphData.Data[x, glyphData.Height - y - 1])
                {
                    var pixel = CreatePixelComponent();
                    if (x > 0)
                        pixel.Attributes.Append(CreateAttribute("xOffset", (x * 100).ToString()));
                    pixel.Attributes.Append(CreateAttribute("yOffset", (y * 100).ToString()));
                    outlineElement.AppendChild(pixel);
                }

            WriteDoc(name);
        }

        return;

        void WriteDoc(String glyphName)
        {
            if (glyphName.Length == 1 && char.IsUpper(glyphName[0]))
                glyphName += "_";

            using var writer = XmlWriter.Create(Path.Join(basePath, glyphName + ".glif"), XmlWriterSettings);
            doc.WriteTo(writer);
        }

        XmlElement CreatePixelComponent()
        {
            var pixelComponent = doc.CreateElement("component");
            pixelComponent.Attributes.Append(CreateAttribute("base", "pixel"));
            return pixelComponent;
        }

        XmlAttribute CreateAttribute(String name, String value)
        {
            var attr = doc.CreateAttribute(name);
            attr.Value = value;
            return attr;
        }
    }
}