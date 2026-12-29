using HashlinkNET.Dehlc;
using Spectre.Console;
using Spectre.Console.Cli;
using System.ComponentModel;

namespace DCCMTool.Commands.Dehlc
{
    internal sealed class ExtractHlcMetadataCommand : CommandBase<ExtractHlcMetadataCommand.Settings>
    {
        public override int Execute()
        {
            var options = new HlcExtractionOptions
            {
                NormalizeAnonymousEnums = Arguments.NormalizeEnums
            };
            Action<string>? progress = Arguments.Quiet
                ? null
                : message => AnsiConsole.MarkupLine("[grey]{0}[/]", Markup.Escape(message));

            var code = HlcMetadataExtractor.Extract(Arguments.Input, options, progress);

            var outputPath = Path.GetFullPath(Arguments.Output);
            var directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }
            var bytes = code.ToBytes();
            File.WriteAllBytes(outputPath, bytes);

            AnsiConsole.MarkupLine(
                $"[green]wrote[/] {Markup.Escape(Arguments.Output)} ({bytes.Length} bytes): " +
                $"{code.Types.Count} types, {code.Functions.Count} functions, {code.Natives.Count} natives, {code.Globals.Count} globals");
            return 0;
        }

        public sealed class Settings : CommandSettings
        {
            [CommandOption("-i|--input", true)]
            [Description("Path to the HL/C compiled AArch64 ELF library (e.g. libnative-lib.so).")]
            public required string Input { get; set; }

            [CommandOption("-o|--output", true)]
            [Description("Path of the metadata-only hlboot.dat to write.")]
            public required string Output { get; set; }

            [CommandOption("--normalize-enums")]
            [Description("Rename anonymous arrow-function context enums. Needed when the output will be handed to the GameProxy compiler without function bodies.")]
            public bool NormalizeEnums { get; set; }

            [CommandOption("--quiet")]
            [Description("Do not print extraction progress.")]
            public bool Quiet { get; set; }
        }
    }
}
