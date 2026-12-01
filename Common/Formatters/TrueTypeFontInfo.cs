using System;

namespace PixelWorld.Formatters;

/// <summary>Names, credits and settings written into a TrueType font.</summary>
public class TrueTypeFontInfo
{
    /// <summary>The family name, such as "Computer".</summary>
    public String FamilyName { get; set; } = "";

    /// <summary>The style within the family, such as "Regular", "Bold", "Italic" or "SemiBold".</summary>
    public String StyleName { get; set; } = "Regular";

    /// <summary>The designer (name ID 9).</summary>
    public String? Author { get; set; }

    /// <summary>The designer's web address (name ID 12).</summary>
    public String? AuthorUrl { get; set; }

    /// <summary>The manufacturer (name ID 8).</summary>
    public String? Company { get; set; }

    /// <summary>The manufacturer's web address (name ID 11).</summary>
    public String? CompanyUrl { get; set; }

    /// <summary>The copyright notice (name ID 0). Made from the year and the author or company when not given.</summary>
    public String? Copyright { get; set; }

    /// <summary>The trademark notice (name ID 7).</summary>
    public String? Trademark { get; set; }

    /// <summary>A description of the font (name ID 10).</summary>
    public String? Description { get; set; }

    /// <summary>The licence (name ID 13).</summary>
    public String? License { get; set; }

    /// <summary>The licence's web address (name ID 14).</summary>
    public String? LicenseUrl { get; set; }

    /// <summary>The four-character vendor ID in the OS/2 table.</summary>
    public String VendorId { get; set; } = "NONE";

    /// <summary>The font version, written as "Version 1.000" and as the head table's revision.</summary>
    public Decimal Version { get; set; } = 1.0m;

    /// <summary>The year for the copyright notice and the unique font identifier.</summary>
    public Int32 Year { get; set; } = DateTime.UtcNow.Year;

    /// <summary>
    /// How many pixel rows sit above the baseline; the rest hang below it. Left empty, it is worked out
    /// from where the letters stop.
    /// </summary>
    public Int32? BaselineRow { get; set; }

    /// <summary>When the font was made, written to the head table.</summary>
    public DateTime Created { get; set; } = DateTime.UtcNow;
}
