using System;
using System.ComponentModel;
using System.Globalization;
using System.Threading;
using CommandLine.Commands.Settings;
using PixelWorld;
using PixelWorld.Formatters;
using PixelWorld.Machines;
using PixelWorld.Tools;
using Spectre.Console.Cli;

namespace CommandLine.Commands.Convert;

[Description("Create TrueType font from ZX font")]
public class ConvertToTrueTypeCommand : Command<TrueTypeSettings>
{
    public override Int32 Execute(CommandContext context, TrueTypeSettings settings, CancellationToken cancellationToken)
    {
        var files = Utils.MatchGlobWithFiles(settings.Glob);
        var info = new TrueTypeFontInfo
        {
            FamilyName = settings.Family ?? "",
            StyleName = settings.Style ?? "",
            Author = settings.Author,
            AuthorUrl = settings.AuthorUrl,
            Company = settings.Company,
            CompanyUrl = settings.CompanyUrl,
            Copyright = settings.Copyright,
            Trademark = settings.Trademark,
            Description = settings.Description,
            License = settings.License,
            LicenseUrl = settings.LicenseUrl,
            VendorId = settings.Vendor,
            Version = Decimal.Parse(settings.Version, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture),
            Year = settings.Year ?? DateTime.UtcNow.Year,
            BaselineRow = settings.IsAutoBaseline ? null : Int32.Parse(settings.Baseline, CultureInfo.InvariantCulture),
        };

        ConvertTo.TrueType(files, Spectrum.UK, info, settings.OutputFolder);
        return 0;
    }
}
