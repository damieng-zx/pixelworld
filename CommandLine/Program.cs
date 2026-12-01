using CommandLine.Commands;
using PixelWorld;
using Spectre.Console.Cli;
using System;
using CommandLine.Commands.Convert;
using CommandLine.Commands.Generate;

namespace CommandLine;

internal static class Program
{
    private static Int32 Main(String[] args)
    {
        Out.Attach(Console.WriteLine);

        var app = new CommandApp();
        app.Configure(config =>
        {
            config.SetApplicationName("pw.exe");
            config.SetApplicationVersion(typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "Unknown");
            AddCommands(config);
        });

        return app.Run(args);
    }

    private static void AddCommands(IConfigurator config)
    {
        config.AddCommand<DumpCommand>("dump");
        config.AddCommand<HuntCommand>("hunt");
        config.AddCommand<ExtractScreenTilesCommand>("extracttiles");
        config.AddCommand<FindMatchingGlyphsCommand>("findmatches");

        config.AddCommand<ScreenshotCommand>("screenshot");
        config.AddCommand<PreviewCommand>("preview");
        config.AddCommand<ConvertFromPngCommand>("pngtozx");
        config.AddCommand<ConvertFromC64Command>("c64tozx");

        config.AddCommand<ConvertToAtari8BitCommand>("zxtoa8");
        config.AddCommand<ConvertToC64Command>("zxtoc64");
        config.AddCommand<ConvertToCoVgaCommand>("zxtoccv");
        config.AddCommand<ConvertToCpcCommand>("zxtocpc");
        config.AddCommand<ConvertToFzxCommand>("zxtofzx");
        config.AddCommand<ConvertToGbStudioCommand>("zxtogbs");
        config.AddCommand<ConvertToMsxCommand>("zxtomsx");
        config.AddCommand<ConvertToTrueTypeCommand>("zxtottf");
        config.AddCommand<ConvertToUfoCommand>("zxtoufo");

        config.AddCommand<Generate6502AssemblyCommand>("6502asm");
        config.AddCommand<Generate68000AssemblyCommand>("68000asm");
        config.AddCommand<GenerateCHeaderCommand>("chead");
        config.AddCommand<GenerateRustHeaderCommand>("rusthead");
        config.AddCommand<Generate8086AssemblyCommand>("x86asm");
        config.AddCommand<GenerateZ80AssemblyCommand>("z80asm");
    }
}