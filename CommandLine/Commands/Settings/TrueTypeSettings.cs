using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using Spectre.Console;
using Spectre.Console.Cli;

namespace CommandLine.Commands.Settings;

public class TrueTypeSettings : RequiredSettings
{
    [CommandOption("--family <NAME>")]
    [Description("Family name. Defaults to the file name without any Bold or Italic ending.")]
    public String? Family { get; set; }

    [CommandOption("--style <NAME>")]
    [Description("Style such as Regular, Bold, Italic, Bold Italic or SemiBold. Defaults to a Bold or Italic ending on the file name, otherwise Regular.")]
    public String? Style { get; set; }

    [CommandOption("--author <NAME>")]
    [Description("Designer of the font.")]
    public String? Author { get; set; }

    [CommandOption("--author-url <URL>")]
    [Description("Web address of the designer.")]
    public String? AuthorUrl { get; set; }

    [CommandOption("--company <NAME>")]
    [Description("Company that makes the font.")]
    public String? Company { get; set; }

    [CommandOption("--company-url <URL>")]
    [Description("Web address of the company.")]
    public String? CompanyUrl { get; set; }

    [CommandOption("--copyright <TEXT>")]
    [Description("Copyright notice. Defaults to \"Copyright <year> <author or company>.\"")]
    public String? Copyright { get; set; }

    [CommandOption("--trademark <TEXT>")]
    [Description("Trademark notice.")]
    public String? Trademark { get; set; }

    [CommandOption("--description <TEXT>")]
    [Description("Description of the font.")]
    public String? Description { get; set; }

    [CommandOption("--license <TEXT>")]
    [Description("Licence the font is under.")]
    public String? License { get; set; }

    [CommandOption("--license-url <URL>")]
    [Description("Web address of the licence.")]
    public String? LicenseUrl { get; set; }

    [CommandOption("--vendor <ID>")]
    [Description("Four-character vendor ID, ideally one registered with Microsoft.")]
    [DefaultValue("NONE")]
    public String Vendor { get; set; } = "NONE";

    [CommandOption("--font-version <VERSION>")]
    [Description("Font version, such as 1.0 or 1.2.")]
    [DefaultValue("1.0")]
    public String Version { get; set; } = "1.0";

    [CommandOption("--year <YEAR>")]
    [Description("Year for the copyright notice and font ID. Defaults to this year.")]
    public Int32? Year { get; set; }

    [CommandOption("--baseline <ROWS>")]
    [Description("How many pixel rows sit above the baseline; the rest hang below it. auto works it out from where the letters stop.")]
    [DefaultValue("auto")]
    public String Baseline { get; set; } = "auto";

    public Boolean IsAutoBaseline => Baseline.Equals("auto", StringComparison.OrdinalIgnoreCase);

    public override ValidationResult Validate()
    {
        if (Vendor.Length is < 1 or > 4 || Vendor.Any(c => c is < ' ' or > '~'))
            return ValidationResult.Error("--vendor must be 1 to 4 printable ASCII characters.");
        if (!Decimal.TryParse(Version, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var version) || version >= 32768)
            return ValidationResult.Error("--font-version must be a number such as 1.0 or 1.2.");
        if (!IsAutoBaseline && (!Int32.TryParse(Baseline, NumberStyles.None, CultureInfo.InvariantCulture, out var rows) || rows > 8))
            return ValidationResult.Error("--baseline must be auto or a number of rows from 0 to 8.");
        return ValidationResult.Success();
    }
}
