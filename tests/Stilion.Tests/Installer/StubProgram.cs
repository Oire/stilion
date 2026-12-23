using System.Diagnostics;

namespace Oire.Stilion.Tests.Installer;

/// <summary>
/// A program that stands in for <c>stilion.exe</c>: as Stilion, it's a GUI program without a console, but it
/// opens no window. It writes its process id, its current folder and each argument to
/// <see cref="RecordName"/> beside itself, one a line, then waits while <see cref="HoldName"/> is there; for
/// <c>--version</c> it prints <see cref="Version"/> after a moment and exits with
/// <see cref="VersionExitCode"/>.
/// </summary>
/// <remarks>
/// Compiled as the tests run, by the compiler that comes with Windows' own .NET Framework: one file with
/// nothing beside it, which a test copies where it likes, and no project of its own.
/// </remarks>
internal static class StubProgram {
    public const string RecordName = "record.txt";
    public const string HoldName = "hold";
    public const string Version = "1.2.3.4";
    public const int VersionExitCode = 7;

    private static readonly string Source = $$"""
        using System;
        using System.Diagnostics;
        using System.IO;
        using System.Threading;

        static class Stub {
            static int Main(string[] args) {
                string folder = AppDomain.CurrentDomain.BaseDirectory;
                string record = Path.Combine(folder, "{{RecordName}}");
                string[] lines = new string[args.Length + 2];
                lines[0] = Process.GetCurrentProcess().Id.ToString();
                lines[1] = Environment.CurrentDirectory;
                args.CopyTo(lines, 2);
                File.WriteAllLines(record + ".part", lines);
                File.Move(record + ".part", record);
                for (int i = 0; i < 300 && File.Exists(Path.Combine(folder, "{{HoldName}}")); i++) {
                    Thread.Sleep(100);
                }

                if (Array.IndexOf(args, "--version") < 0) {
                    return 0;
                }

                Thread.Sleep(300);
                Console.WriteLine("{{Version}}");
                return {{VersionExitCode}};
            }
        }
        """;

    private static readonly Lazy<byte[]> Compiled = new(Compile);

    /// <summary>Writes the program to <paramref name="path"/>.</summary>
    public static void CopyTo(string path) => File.WriteAllBytes(path, Compiled.Value);

    private static byte[] Compile() {
        var folder = Path.Combine(Path.GetTempPath(), "Stilion.Tests", nameof(StubProgram), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try {
            var source = Path.Combine(folder, "stub.cs");
            var program = Path.Combine(folder, "stub.exe");
            File.WriteAllText(source, Source);
            ProcessStartInfo start = new(
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                    @"Microsoft.NET\Framework64\v4.0.30319\csc.exe"
                )
            ) {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
            };
            foreach (var argument in new[] { "-nologo", "-target:winexe", $"-out:{program}", source }) {
                start.ArgumentList.Add(argument);
            }

            using var compiler = Process.Start(start)!;
            var messages = compiler.StandardOutput.ReadToEnd();
            compiler.WaitForExit();
            return compiler.ExitCode == 0
                ? File.ReadAllBytes(program)
                : throw new InvalidOperationException($"The stub program doesn't compile: {messages}");
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }
}
