using System;
using System.Collections.Generic;
using System.IO;
using Mono.Cecil;
using Mono.Cecil.Cil;
using SeaPowerKeel;
using SeaPowerKeel.Checks;
using SeaPowerKeel.Crash;
using SeaPowerKeel.Discovery;
using SeaPowerKeel.Startup;

// Preparation DLLs and the compatibility checks made on a worker during the splash (PR #16, reworked).
internal static partial class SelfTest
{
    private static void PreparationChecks(string tmp, string managed, string core)
    {
        Console.WriteLine("Preparation DLLs: opt-in by [Keel] Prepare=, run on a worker, held after a crash inside one");
        Check(EarlyStart.ValueInInfoIni(["[Language_en]", "Prepare=No.dll", "[Keel]", "Prepare = My.Prepare.dll ; note"], Preparation.InfoKey) == "My.Prepare.dll"
              && EarlyStart.ValueInInfoIni(["[Keel]", "StartEarly=true"], Preparation.InfoKey) == null,
              "prepare: only [Keel] Prepare= counts, value trimmed, comments cut");
        Check(Preparation.Forbidden("UnityEngine.CoreModule") && Preparation.Forbidden("Assembly-CSharp") && Preparation.Forbidden("0Harmony")
              && Preparation.Forbidden("SeaPowerKeel") && !Preparation.Forbidden("System.Runtime") && !Preparation.Forbidden("Newtonsoft.Json"),
              "prepare: game, Unity, loaders and Harmony are refused as references; the runtime and plain libraries are not");

        string mod = Path.Combine(tmp, "prep-mod");
        Directory.CreateDirectory(Path.Combine(mod, "sub"));
        string dll = Path.Combine(mod, "Prep.Prepare.dll");
        WritePrepareDll(dll, "PrepFixture");
        File.WriteAllText(Path.Combine(mod, "_info.ini"), "[Keel]\nPrepare=Prep.Prepare.dll\n");
        var notes = new List<string>();
        Check(Preparation.Requested(new ModFolder { Path = mod, Name = "prep-mod" }, notes) == Path.GetFullPath(dll) && notes.Count == 0, "prepare: a DLL at the top of the folder is taken");
        File.WriteAllText(Path.Combine(mod, "_info.ini"), "[Keel]\nPrepare=sub\\Prep.Prepare.dll\n");
        Check(Preparation.Requested(new ModFolder { Path = mod, Name = "prep-mod" }, notes) == null && notes.Count == 1, "prepare: a path into a subfolder is refused, with a note");
        File.WriteAllText(Path.Combine(mod, "_info.ini"), "[Keel]\nPrepare=Prep.Prepare.dll\n");

        string root = Path.Combine(tmp, "prep-bepinex");
        Directory.CreateDirectory(root);
        var folders = new List<ModFolder> { new() { Path = mod, Name = "prep-mod", Enabled = true } };
        string seen = null;
        var warned = new List<string>();
        List<string> said = Preparation.Start(folders, root, tmp, "0.9.3", true, t => seen ??= t, _ => { }, warned.Add);
        bool finished = Preparation.For(mod).Wait(10000);
        Check(finished && said.Count == 0 && warned.Count == 0 && seen == "prepared prep-mod",
              "prepare: the DLL's Prepare ran on a worker, got the mod folders and reported its line");
        Check(!File.Exists(Path.Combine(root, KeelNames.PrepareFile)), "prepare: nothing left in Keel-prepare.txt after a clean run");

        // The game died during the run: the line is still "running" at the next start.
        File.WriteAllText(Path.Combine(root, KeelNames.PrepareFile), $"running\t{Path.GetFullPath(dll)}\t{CrashGuard.Stamp(dll)}\n");
        Check(CrashText.PreparingHelper(root) == Path.GetFullPath(dll) && CrashText.ModName(mod) == "prep-mod"
              && CrashText.PreparingHelper(Path.Combine(tmp, "no-such-dir")) == null,
              "prepare: the crash window finds the helper that was running, and names its mod (no _info.ini Name: the folder)");
        seen = null;
        said = Preparation.Start(folders, root, tmp, "0.9.3", true, t => seen ??= t, _ => { }, warned.Add);
        Check(said.Count == 1 && Preparation.CrashedHelper == Path.GetFullPath(dll) && Preparation.For(mod).IsCompleted && seen == null
              && File.ReadAllText(Path.Combine(root, KeelNames.PrepareFile)).StartsWith("held\t"),
              "prepare: a DLL that was running when the game died is held and kept for the crash note, the mod is told it is done");
        said = Preparation.Start(folders, root, tmp, "0.9.3", false, t => seen ??= t, _ => { }, warned.Add);
        Preparation.For(mod).Wait(10000);
        Check(seen == "prepared prep-mod", "prepare: with HoldOutCrashers off it runs anyway");
        // Held from an older file (the mod was updated since): the stamp no longer matches. (The DLL itself is loaded by now and
        // cannot be rewritten in this process.)
        File.WriteAllText(Path.Combine(root, KeelNames.PrepareFile), $"held\t{Path.GetFullPath(dll)}\t0:0\n");
        seen = null;
        said = Preparation.Start(folders, root, tmp, "0.9.3", true, t => seen ??= t, _ => { }, warned.Add);
        Preparation.For(mod).Wait(10000);
        Check(said.Count == 0 && seen == "prepared prep-mod", "prepare: an updated DLL gets another chance");
        Check(Preparation.For(Path.Combine(tmp, "no-such-mod")).IsCompleted, "prepare: a folder without one is done at once");

        string next = Path.Combine(tmp, "prep-next");
        string disabled = Path.Combine(tmp, "prep-disabled");
        foreach (string folder in new[] { next, disabled })
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "_info.ini"), "[Keel]\nPrepare=Prep.dll\n");
            WritePrepareDll(Path.Combine(folder, "Prep.dll"), Path.GetFileName(folder));
        }
        folders.Add(new ModFolder { Path = next, Name = "prep-next", Enabled = true });
        folders.Add(new ModFolder { Path = disabled, Name = "prep-disabled", Enabled = false });
        File.WriteAllText(Path.Combine(mod, "_info.ini"), "[Keel]\nPrepare=Broken.dll\n");
        File.WriteAllText(Path.Combine(mod, "Broken.dll"), "not a managed assembly");
        folders[0] = new ModFolder { Path = mod, Name = "prep-mod", Enabled = true };
        warned.Clear();
        var steps = new List<string>();
        int caller = Environment.CurrentManagedThreadId, worker = caller;
        Preparation.Start(folders, root, tmp, "0.9.3", true, _ => worker = Environment.CurrentManagedThreadId, steps.Add, warned.Add);
        Check(Preparation.For(next).Wait(10000) && worker != caller && Preparation.For(disabled).IsCompleted
              && warned.Count == 1 && warned[0].Contains("Broken.dll") && steps.Count == 2
              && Preparation.Failures.TryDequeue(out string failure) && failure == warned[0],
              "prepare: a broken helper completes and is queued for the report, the next enabled helper runs off-thread and the disabled helper stays out");

        Console.WriteLine("Compatibility checks made on a worker during the splash");
        string checkDir = Path.Combine(tmp, "prep-check");
        Directory.CreateDirectory(checkDir);
        string current = Path.Combine(checkDir, "Mod.dll"), changed = Path.Combine(checkDir, "Changed.dll");
        string outdated = Path.Combine(checkDir, "Outdated.dll");
        foreach (string file in new[] { current, changed, outdated })
            File.Copy(typeof(SelfTest).Assembly.Location, file);
        var prepared = new PreparedPreflight(managed, core, "0.9.3",
            [(current, []), (changed, []), (outdated, ["[Compatibility]", "ExactVersion=0.9.2"])]);
        Check(prepared.Completion.Wait(10000) && prepared.Take(current, true, out string was) != null && was == "used",
              "prepared check: a completed result is used for identical DLL bytes");
        File.AppendAllText(changed, " ");
        Check(prepared.Take(changed, true, out was) == null && was == "changed since", "prepared check: an updated DLL falls back to the regular check, and says so");
        Check(prepared.Take(outdated, true, out was) == null && was == "declared another game version",
              "prepared check: declared mismatches go through the method-history path, and say so");
        Check(prepared.Take(Path.Combine(checkDir, "Other.dll"), true, out was) == null && was == "not asked", "prepared check: a DLL absent from the disk scan falls back");
        string slashed = Path.Combine(checkDir, "Slashed.dll");
        File.Copy(typeof(SelfTest).Assembly.Location, slashed);
        var spelled = new PreparedPreflight(managed, core, "0.9.3", [(slashed.Replace('\\', '/'), [])]);
        Check(spelled.Completion.Wait(10000) && spelled.Take(slashed.Replace('/', Path.DirectorySeparatorChar), true, out was) != null && was == "used",
              "prepared check: the same DLL with / from usersettings.ini and \\ from the game's list is one DLL");
    }

    // A preparation DLL written with Cecil: Prepare(streamingAssets, folders, report) reports "prepared <first folder's name>".
    private static void WritePrepareDll(string path, string name)
    {
        using var asm = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition(name, new Version(1, 0)), name, ModuleKind.Dll);
        ModuleDefinition m = asm.MainModule;
        var type = new TypeDefinition("Fixture", "Prep", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed, m.TypeSystem.Object);
        m.Types.Add(type);
        var prepare = new MethodDefinition("Prepare", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, m.TypeSystem.Void);
        prepare.Parameters.Add(new ParameterDefinition(m.TypeSystem.String));
        prepare.Parameters.Add(new ParameterDefinition(m.ImportReference(typeof(string[]))));
        prepare.Parameters.Add(new ParameterDefinition(m.ImportReference(typeof(Action<string>))));
        type.Methods.Add(prepare);
        ILProcessor il = prepare.Body.GetILProcessor();
        il.Emit(OpCodes.Ldarg_2);
        il.Emit(OpCodes.Ldstr, "prepared ");
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Ldc_I4_0);
        il.Emit(OpCodes.Ldelem_Ref);
        il.Emit(OpCodes.Call, m.ImportReference(typeof(Path).GetMethod(nameof(Path.GetFileName), new[] { typeof(string) })));
        il.Emit(OpCodes.Call, m.ImportReference(typeof(string).GetMethod(nameof(string.Concat), new[] { typeof(string), typeof(string) })));
        il.Emit(OpCodes.Callvirt, m.ImportReference(typeof(Action<string>).GetMethod("Invoke")));
        il.Emit(OpCodes.Ret);
        asm.Write(path);
    }
}
