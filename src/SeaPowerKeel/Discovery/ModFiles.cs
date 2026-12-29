using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace SeaPowerKeel.Discovery;

/// <summary>
/// Which DLLs lie in a mod folder. Finding out means listing every file in it, and a voice pack has tens of thousands: on a hard disk
/// that held the start up for minutes. So Keel remembers per directory what was in it, and lists only those again whose write time
/// changed: Windows sets it when a file or folder in it is added, removed or renamed. Only names are remembered, never what is in a DLL.
/// </summary>
internal sealed class ModFiles
{
    public const string FileName = "Keel-folders.txt";
    private const string Header = "keel-folders 1";
    private const int TellEvery = 250;

    /// <summary>Keel's own, set at the start of the game; until then one that remembers nothing on disk.</summary>
    public static ModFiles Shared = new(null, _ => false);

    private sealed class Listing
    {
        public long Written;            // the directory's write time, 0: list it again next time
        public int Files;
        public string[] Dlls, Folders;
    }

    private readonly Dictionary<string, Listing> known = new(StringComparer.OrdinalIgnoreCase);
    private readonly object gate = new();
    private readonly string cachePath;
    private readonly Func<string, bool> keepsTimes;

    /// <summary>While folders are searched: the mod folder, the files seen in it so far, and how much of it is done (0 to 1).</summary>
    public Action<string, int, double> Seen;

    /// <summary>Directories listed anew, and those taken from memory, since the start.</summary>
    public int Listed { get; private set; }
    public int Remembered { get; private set; }

    /// <param name="cachePath">Null: nothing is kept for the next start.</param>
    /// <param name="keepsTimes">Can the write times of the directories on this path's drive be trusted?</param>
    public ModFiles(string cachePath, Func<string, bool> keepsTimes = null)
    {
        this.cachePath = cachePath;
        this.keepsTimes = keepsTimes ?? OnNtfs;
        Read();
    }

    // FAT and exFAT drives do not touch a directory's time when a file is added.
    private static bool OnNtfs(string path)
    {
        try
        {
            return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))).DriveFormat is "NTFS" or "ReFS";
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Every DLL in the folder and below. Throws as Directory.GetFiles does when it cannot be read.</summary>
    public string[] Dlls(string folder)
    {
        lock (gate)
        {
            bool trusted = keepsTimes(folder), changed = false;
            var dlls = new List<string>();
            var open = new Stack<string>();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int files = 0;
            open.Push(folder);
            while (open.Count > 0)
            {
                string dir = open.Pop();
                visited.Add(dir);
                var info = new DirectoryInfo(dir);
                // A link's own time says nothing about the folder it leads to.
                long written = trusted && (info.Attributes & FileAttributes.ReparsePoint) == 0 ? info.LastWriteTimeUtc.Ticks : 0;
                if (written != 0 && known.TryGetValue(dir, out Listing l) && l.Written == written)
                    Remembered++;
                else
                {
                    int before = files, done = visited.Count - 1, all = visited.Count + open.Count;
                    known[dir] = l = List(info, written, n => Seen?.Invoke(folder, before + n, done / (double)all));
                    Listed++;
                    changed = true;
                }
                files += l.Files;
                dlls.AddRange(l.Dlls.Select(name => Path.Combine(dir, name)));
                foreach (string sub in l.Folders)
                    open.Push(Path.Combine(dir, sub));
                Seen?.Invoke(folder, files, visited.Count / (double)(visited.Count + open.Count));
            }
            string below = folder.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            foreach (string gone in known.Keys.Where(d => d.StartsWith(below, StringComparison.OrdinalIgnoreCase) && !visited.Contains(d)).ToArray())
                changed |= known.Remove(gone);
            if (changed)
                Write();
            return dlls.ToArray();
        }
    }

    private static Listing List(DirectoryInfo dir, long written, Action<int> seen)
    {
        var dlls = new List<string>();
        var folders = new List<string>();
        int files = 0;
        // A change in the same moment would not move the time again: such a directory is listed once more next time.
        bool settled = written != 0 && DateTime.UtcNow.Ticks - written > TimeSpan.FromSeconds(5).Ticks;
        foreach (FileSystemInfo entry in dir.EnumerateFileSystemInfos())
        {
            if (entry is DirectoryInfo)
            {
                folders.Add(entry.Name);
                continue;
            }
            if (entry.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                dlls.Add(entry.Name);
            if (++files % TellEvery == 0)
                seen(files);
        }
        return new Listing { Written = settled ? written : 0, Files = files, Dlls = dlls.ToArray(), Folders = folders.ToArray() };
    }

    // One line per directory: path, time, number of files, DLLs, folders, by tabs; the names by '|', which no file name can have.
    private void Read()
    {
        try
        {
            if (cachePath == null || !File.Exists(cachePath))
                return;
            string[] lines = File.ReadAllLines(cachePath);
            if (lines.Length == 0 || lines[0] != Header)
                return;
            foreach (string[] c in lines.Skip(1).Select(l => l.Split('\t')).Where(c => c.Length == 5))
                known[c[0]] = new Listing
                {
                    Written = long.Parse(c[1], CultureInfo.InvariantCulture), Files = int.Parse(c[2], CultureInfo.InvariantCulture),
                    Dlls = Names(c[3]), Folders = Names(c[4]),
                };
        }
        catch (Exception)
        {
            known.Clear();      // a damaged file: everything is listed once more
        }
    }

    private static string[] Names(string text) => text.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);

    private void Write()
    {
        if (cachePath == null)
            return;
        try
        {
            string part = cachePath + ".part";
            File.WriteAllLines(part, known.Where(k => k.Value.Written != 0)
                .Select(k => string.Join("\t", k.Key, k.Value.Written.ToString(CultureInfo.InvariantCulture), k.Value.Files.ToString(CultureInfo.InvariantCulture),
                                         string.Join("|", k.Value.Dlls), string.Join("|", k.Value.Folders)))
                .Prepend(Header));
            File.Delete(cachePath);
            File.Move(part, cachePath);
        }
        catch (Exception)
        {
            // only a shortcut for the next start
        }
    }
}
