using AnchorChain;
using HarmonyLib;
using SeaPowerKeel;
using SeaPowerKeel.Audio;
using SeaPower;
using UnityEngine;

namespace SampleMod;

// Uses one thing from each package a mod needs: Anchor Chain's entry point, Harmony, Keel's API, Keel Audio, Unity and the game itself.
[ACPlugin("dev.sewerlabs.samplemod", "Sample Mod", "1.0.0")]
public class Plugin : MonoBehaviour, IAnchorChainMod
{
    public void TriggerEntryPoint()
    {
        new Harmony("dev.sewerlabs.samplemod").PatchAll(typeof(Plugin).Assembly);
        Debug.Log($"Sample Mod started under Keel {Keel.Version}, Keel Audio {(KeelAudio.Running ? "runs" : "is off")}");
    }
}

[HarmonyPatch(typeof(LoadScreen), "ExecuteLoadScreen")]
internal static class LoadScreenPatch
{
    private static void Prefix() => Debug.Log("Sample Mod: a load screen starts");
}
