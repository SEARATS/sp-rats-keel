using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace SeaPowerKeel;

/// <summary>
/// What KeelSetup.exe does to a Sea Power folder, kept apart from its window so it can be tested on a made-up folder. Everything it
/// changes is written to keel-setup.txt in the game folder, and Restore undoes exactly that and nothing else: a file Keel's setup did
/// not create is never deleted, and another loader's preloader is renamed, not removed.
/// </summary>
internal sealed class SetupCore
{
    public const string ExeName = "Sea Power.exe";
    private const string StubName = KeelNames.StubFile;
    private const string PreloaderName = KeelNames.AnchorChainPreloaderFile;
    private const string PatcherName = KeelNames.PatcherFile;
    private const string Starter = @"BepInEx\plugins\" + StubName;
    private const string Patcher = @"BepInEx\patchers\" + PatcherName;
    private const string Backup = ".keel-backup";
    private const string SetAside = ".keel-off";
    private const string ManifestName = "keel-setup.txt";
    private const string CacheFile = @"BepInEx\cache\" + KeelNames.PluginCacheFile;

    private readonly string game;

    public SetupCore(string gameFolder) => game = gameFolder;

    // Paths are written the Windows way, in the code and in keel-setup.txt; on disk they follow the system the setup runs on.
    private string At(string relative) => Path.Combine(game, relative.Replace('\\', Path.DirectorySeparatorChar));
    private string Plugins => At(@"BepInEx\plugins");
    private string Manifest => At(ManifestName);

    public bool IsGameFolder => File.Exists(At(ExeName));
    public bool HasBepInEx => File.Exists(At("winhttp.dll")) && File.Exists(At(@"BepInEx\core\BepInEx.dll"));
    public bool HasStub => File.Exists(Path.Combine(Plugins, StubName));
    public bool ValidStarter => IsAssembly(At(Starter), StubName);
    public bool ValidPatcher => IsAssembly(At(Patcher), PatcherName);

    // Read assembly metadata without loading the installed plugin into setup.
    public static bool IsAssembly(string path, string expectedFile)
    {
        try
        {
            return File.Exists(path) && System.Reflection.AssemblyName.GetAssemblyName(path).Name ==
                Path.GetFileNameWithoutExtension(expectedFile);
        }
        catch (Exception ex) when (ex is BadImageFormatException || ex is IOException || ex is UnauthorizedAccessException)
        {
            return false;
        }
    }

    public bool HasOtherPreloader => File.Exists(Path.Combine(Plugins, PreloaderName));
    public bool CanRestore => File.Exists(Manifest);

    /// <summary>Alpine's Mod Loader on this PC: only one loader should be active.</summary>
    public bool HasAlpine =>
        Directory.Exists(At(@"Sea Power_Data\StreamingAssets\Alpine_Mod_Loader")) ||
        Directory.Exists(Path.GetFullPath(At($@"..\..\workshop\content\{KeelNames.SteamAppId}\{KeelNames.AlpineWorkshopId}")));

    /// <summary>What the game needs from BepInEx's release zip: the Doorstop files and BepInEx\core. Nothing else leaves the zip.</summary>
    public static bool IsBepInExFile(string relative) =>
        relative.Equals("winhttp.dll", StringComparison.OrdinalIgnoreCase) ||
        relative.Equals("doorstop_config.ini", StringComparison.OrdinalIgnoreCase) ||
        relative.Equals(".doorstop_version", StringComparison.OrdinalIgnoreCase) ||
        (relative.StartsWith(@"BepInEx\core\", StringComparison.OrdinalIgnoreCase) && relative.IndexOf("..", StringComparison.Ordinal) < 0);

    private List<string> ReadManifest() => File.Exists(Manifest) ? File.ReadAllLines(Manifest).Where(l => l.Length > 0).ToList() : new List<string>();

    private bool NeedsBackup(string file, List<string> manifest)
    {
        string backup = At(file + Backup);
        if (manifest.Contains("replaced\t" + file))
        {
            if (!File.Exists(backup))
                throw new IOException("Missing original file backup: " + backup);
            return false;
        }
        if (!File.Exists(At(file)) || manifest.Contains("created\t" + file))
            return false;
        if (File.Exists(backup) || Directory.Exists(backup))
            throw new IOException("Cannot overwrite existing backup: " + backup);
        return true;
    }

    /// <summary>
    /// Installs the stub, adds BepInEx if the game has none, and sets another loader's preloader aside. Returns what it did, for the window.
    /// </summary>
    /// <param name="patcher">Keel's takeover patcher for BepInEx\patchers (null: none; Keel installs it itself at its first start).</param>
    public List<string> Install(byte[] stub, byte[] bepInExZip, byte[] patcher)
    {
        var did = new List<string>();
        List<string> manifest = ReadManifest();
        void Note(string entry)
        {
            if (!manifest.Contains(entry))
                manifest.Add(entry);
            File.WriteAllLines(Manifest, manifest);     // after every step: an interrupted install can still be undone
        }

        if (!HasBepInEx)
        {
            string gameRoot = Path.GetFullPath(game).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            using var zip = new ZipArchive(new MemoryStream(bepInExZip));
            foreach (ZipArchiveEntry entry in zip.Entries.Where(e => e.Name.Length > 0))
            {
                string relative = entry.FullName.Replace('/', '\\');
                if (!IsBepInExFile(relative))
                    continue;
                string target = Path.GetFullPath(At(relative));
                if (!target.StartsWith(gameRoot, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (File.Exists(target))
                    continue;
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                Note("created\t" + relative);
                entry.ExtractToFile(target);
            }
            if (!HasBepInEx)
                throw new IOException(@"BepInEx installation failed. Check winhttp.dll and BepInEx\core\BepInEx.dll in the game folder.");
            did.Add("Added BepInEx.");
        }

        void WritePlugin(string file, byte[] bytes)
        {
            string path = At(file);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (NeedsBackup(file, manifest))
            {
                File.Copy(path, path + Backup);
                Note("replaced\t" + file);
                did.Add("Backed up " + file);
            }
            else if (!File.Exists(path) && !manifest.Contains("replaced\t" + file))
                Note("created\t" + file);
            File.WriteAllBytes(path, bytes);
        }

        WritePlugin(Starter, stub);
        did.Add("Installed Keel's starter file.");
        if (patcher != null)
        {
            WritePlugin(Patcher, patcher);
            did.Add("Installed Keel's takeover, so no other loader starts while Keel is on.");
        }

        string preloader = Path.Combine(Plugins, PreloaderName);
        if (File.Exists(preloader))
        {
            string aside = preloader + SetAside;
            if (File.Exists(aside))
                throw new IOException("Cannot overwrite existing preloader backup: " + aside);
            Note("renamed\t" + @"BepInEx\plugins\" + PreloaderName);
            File.Move(preloader, aside);
            did.Add("Set the other loader's preloader aside.");
        }
        return did;
    }

    public IEnumerable<string> InstallPreview()
    {
        if (!HasBepInEx)
            yield return @"Install missing BepInEx core and Doorstop files from the verified release zip (download if needed).";
        List<string> manifest = ReadManifest();
        foreach (string file in new[] { Starter, Patcher })
        {
            if (NeedsBackup(file, manifest))
                yield return "Back up " + file + " to " + file + Backup;
            yield return (File.Exists(At(file)) ? "Replace " : "Add ") + file;
        }
        if (HasOtherPreloader)
        {
            string file = @"BepInEx\plugins\" + PreloaderName;
            if (File.Exists(At(file + SetAside)))
                throw new IOException("Cannot overwrite existing preloader backup: " + file + SetAside);
            yield return "Rename " + file + " to " + PreloaderName + SetAside;
        }
        yield return (CanRestore ? "Update " : "Create ") + ManifestName + " as needed.";
    }

    private enum RestoreAction { Delete, DeleteInstalled, MoveBack, CopyOriginal }

    private IEnumerable<(RestoreAction Action, string File)> RestoreSteps()
    {
        string oldPatcher = Patcher + ".old";
        if (File.Exists(At(oldPatcher)))
            yield return (RestoreAction.Delete, oldPatcher);
        List<string> manifest = ReadManifest();
        manifest.Reverse();
        foreach (string[] parts in manifest.Select(l => l.Split('\t')).Where(p => p.Length == 2))
        {
            string file = parts[1];
            if (parts[0] == "replaced")
            {
                if ((file != Starter && file != Patcher) || !File.Exists(At(file + Backup)))
                    throw new IOException("Cannot restore original file from " + file + Backup);
                yield return (RestoreAction.CopyOriginal, file);
            }
            else if (parts[0] == "created" && File.Exists(At(file)))
                yield return (RestoreAction.DeleteInstalled, file);
            else if (parts[0] == "renamed" && File.Exists(At(file + SetAside)))
            {
                if (File.Exists(At(file)))
                    throw new IOException("Cannot restore over existing preloader: " + file);
                yield return (RestoreAction.MoveBack, file);
            }
        }
        // Clear the plugin cache so BepInEx scans the restored loader again.
        if (File.Exists(At(CacheFile)))
            yield return (RestoreAction.Delete, CacheFile);
        yield return (RestoreAction.Delete, ManifestName);
        // Keep originals available for a retry until the manifest has been removed.
        foreach (string file in new[] { Starter, Patcher })
            if (manifest.Contains("replaced\t" + file))
                yield return (RestoreAction.Delete, file + Backup);
    }

    public IEnumerable<string> RestorePreview()
    {
        foreach (var step in RestoreSteps())
            yield return step.Action switch
            {
                RestoreAction.CopyOriginal => "Restore " + step.File + " from " + step.File + Backup,
                RestoreAction.MoveBack => "Move " + step.File + SetAside + " back to " + step.File,
                _ => "Delete " + step.File
            };
        yield return "Remove directories left empty by deleting installed files.";
    }

    /// <summary>Undoes what <see cref="Install"/> recorded.</summary>
    public void Restore()
    {
        // Validate all required backups before changing any files.
        foreach (var step in RestoreSteps().ToList())
        {
            string path = At(step.File);
            if (step.Action == RestoreAction.CopyOriginal)
                File.Copy(path + Backup, path, true);
            else if (step.Action == RestoreAction.MoveBack)
                File.Move(path + SetAside, path);
            else
                File.Delete(path);
            if (step.Action == RestoreAction.DeleteInstalled)
                RemoveEmptyParents(Path.GetDirectoryName(path));
        }
    }

    private void RemoveEmptyParents(string folder)
    {
        string root = Path.GetFullPath(game).TrimEnd('\\', '/');
        for (string d = Path.GetFullPath(folder).TrimEnd('\\', '/'); d.Length > root.Length && Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any(); d = Path.GetDirectoryName(d))
            Directory.Delete(d);
    }
}
