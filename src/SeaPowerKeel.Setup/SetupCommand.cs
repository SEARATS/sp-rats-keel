using System;
using System.IO;

namespace SeaPowerKeel;

internal static class SetupCommand
{
    private const string Usage = "KeelSetup.exe install|restore [--game-dir <folder>] [--yes|--force|--dry-run]\n" +
        "KeelSetup.exe status [--game-dir <folder>]\n" +
        "Install and restore show planned changes. Use --yes or --force to skip confirmation.\n" +
        "Use --dry-run to preview without downloading or writing files.";

    public static int Run(string[] args)
    {
        if (args.Length == 1 && args[0] == "--help")
        {
            Console.WriteLine(Usage);
            return 0;
        }
        string command = args[0];
        string path = null;
        bool confirmAutomatically = false;
        bool dryRun = false;
        if (command != "status" && command != "install" && command != "restore")
            return InvalidArguments();

        for (int i = 1; i < args.Length; i++)
        {
            if (args[i] == "--game-dir" && path == null && i + 1 < args.Length &&
                !string.IsNullOrWhiteSpace(args[i + 1]) && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                path = args[++i];
            else if (args[i] == "--dry-run" && command != "status" && !confirmAutomatically && !dryRun)
                dryRun = true;
            else if ((args[i] == "--yes" || args[i] == "--force") && command != "status" && !confirmAutomatically && !dryRun)
                confirmAutomatically = true;
            else
                return InvalidArguments();
        }

        try
        {
            path ??= Program.FindGame();
            if (string.IsNullOrEmpty(path) || !File.Exists(Path.Combine(path, SetupCore.ExeName)))
                throw new IOException("Sea Power.exe was not found. Specify its folder with --game-dir.");

            path = Path.GetFullPath(path);
            var core = new SetupCore(path);
            Console.WriteLine("Game folder: " + path);
            if (command == "status")
            {
                bool bepInEx = core.HasBepInEx;
                bool starter = core.ValidStarter;
                bool patcher = core.ValidPatcher;
                Console.WriteLine("BepInEx installed: " + bepInEx);
                Console.WriteLine("Keel starter installed: " + starter);
                Console.WriteLine("Keel takeover patcher installed: " + patcher);
                Console.WriteLine("Restore available: " + core.CanRestore);
                Console.WriteLine("Installation complete: " + (bepInEx && starter && patcher));
                return 0;
            }
            if (!dryRun && Program.GameRunning)
                throw new IOException("Sea Power is running. Close it first.");
            bool restore = command == "restore";
            if (restore && !core.CanRestore)
            {
                Console.WriteLine("Nothing to restore.");
                return 0;
            }
            if (!restore)
            {
                string problem = Program.PayloadProblem(!core.HasBepInEx);
                if (problem != null)
                    throw new IOException(problem);
                if (!SetupCore.IsAssembly(Program.StubFile, KeelNames.StubFile) ||
                    !SetupCore.IsAssembly(Program.PatcherFile, KeelNames.PatcherFile))
                    throw new IOException("Invalid Keel starter or takeover patcher in the setup package.");
            }

            Console.WriteLine("Planned changes:");
            foreach (string change in restore ? core.RestorePreview() : core.InstallPreview())
                Console.WriteLine("  " + change);
            if (dryRun)
            {
                Console.WriteLine("Dry run complete. No changes made.");
                return 0;
            }
            if (!confirmAutomatically)
            {
                Console.WriteLine("Proceed with " + command + "? [y/N]");
                string answer = Console.ReadLine()?.Trim();
                if (!string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine("Cancelled. No changes made.");
                    return 3;
                }
            }

            if (restore)
            {
                if (Program.GameRunning)
                    throw new IOException("Sea Power is running. Close it first.");
                core.Restore();
                Console.WriteLine("Restore complete.");
                return 0;
            }

            byte[] zip = core.HasBepInEx ? Array.Empty<byte>() : Program.GetBepInExZip();
            if (Program.GameRunning)
                throw new IOException("Sea Power is running. Close it first.");
            foreach (string action in core.Install(File.ReadAllBytes(Program.StubFile), zip, File.ReadAllBytes(Program.PatcherFile)))
                Console.WriteLine(action);
            return 0;
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static int InvalidArguments()
    {
        Console.Error.WriteLine(Usage);
        return 2;
    }
}
