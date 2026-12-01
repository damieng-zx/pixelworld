using PixelWorld.Fonts;
using PixelWorld.Formatters;
using System;
using System.Collections.Generic;
using System.IO;

namespace PixelWorld.Tools.Converters;

public static class ConvertToTrueType
{
    private static readonly String[] StyleSuffixes = ["Bold Italic", "Bold", "Italic"];

    /// <param name="info">
    /// Names and credits for every font. A blank family name is taken from each file's name, and a
    /// blank style from a Bold, Italic or Bold Italic ending on it, so "Computer Bold.ch8" is the Bold
    /// style of the Computer family.
    /// </param>
    public static void Convert(List<String> fileNames, IReadOnlyDictionary<Int32, Char> charset, TrueTypeFontInfo info, String outputFolder)
    {
        foreach (var fileName in fileNames)
        {
            var targetFileName = Utils.MakeFileName(fileName, "ttf", outputFolder);
            Out.Write($"Converting file {fileName} to {targetFileName}");
            var font = ByteFontFormatter.Load(fileName, charset);
            var (family, style) = SplitStyle(font.Name);
            var baselineRow = info.BaselineRow ?? BaselineFinder.Find(font);
            Out.Write($"Baseline: {baselineRow} rows above, {font.Height - baselineRow} below{(info.BaselineRow is null ? " (detected)" : "")}");

            var fontInfo = new TrueTypeFontInfo
            {
                FamilyName = String.IsNullOrWhiteSpace(info.FamilyName) ? family : info.FamilyName,
                StyleName = String.IsNullOrWhiteSpace(info.StyleName) ? style : info.StyleName,
                Author = info.Author,
                AuthorUrl = info.AuthorUrl,
                Company = info.Company,
                CompanyUrl = info.CompanyUrl,
                Copyright = info.Copyright,
                Trademark = info.Trademark,
                Description = info.Description,
                License = info.License,
                LicenseUrl = info.LicenseUrl,
                VendorId = info.VendorId,
                Version = info.Version,
                Year = info.Year,
                BaselineRow = baselineRow,
                Created = info.Created,
            };

            using var target = File.Create(targetFileName);
            TrueTypeFontFormatter.Write(font, target, fontInfo);
        }
    }

    public static (String Family, String Style) SplitStyle(String name)
    {
        foreach (var suffix in StyleSuffixes)
            if (name.Length > suffix.Length + 1 && name.EndsWith(" " + suffix, StringComparison.OrdinalIgnoreCase))
                return (name[..^(suffix.Length + 1)].TrimEnd(), suffix);

        return (name, "Regular");
    }
}
