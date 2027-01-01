using System;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PlayClock;

[BepInPlugin(Id, "Play Clock", "1.0.0")]
public class Plugin : BaseUnityPlugin
{
    public const string Id = "com.you.playclock";

    private static Plugin instance;
    private ConfigEntry<bool> show;
    private ConfigEntry<int> size;
    private bool inMission;
    private float played;
    private GUIStyle style;

    private void Awake()
    {
        instance = this;
        show = Config.Bind("Clock", "Show", true, "Shows how long you have been playing this mission, in real time and without pauses.");
        size = Config.Bind("Clock", "Size", 20, "Size of the text.");
        new Harmony(Id).PatchAll(typeof(Plugin).Assembly);
        Logger.LogInfo("Play Clock is ready");
    }

    internal static void MissionStarted()
    {
        instance.inMission = true;
        instance.played = 0f;
        instance.Logger.LogInfo("Mission started");
    }

    internal static void MissionEnded()
    {
        if (!instance.inMission)
            return;
        instance.inMission = false;
        instance.Logger.LogInfo($"Mission ended after {instance.Clock}");
    }

    private string Clock => TimeSpan.FromSeconds(played).ToString(@"h\:mm\:ss");

    // The game counts as paused while a mission loads and while its briefing is open. unscaledDeltaTime: time compression does not speed it up.
    private void Update()
    {
        if (inMission && !GameTime.IsPaused())
            played += Time.unscaledDeltaTime;
    }

    private void OnGUI()
    {
        if (!inMission || played == 0f || !show.Value)
            return;
        style ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter };
        style.fontSize = size.Value;
        GUI.Label(new Rect(0, 60, Screen.width, size.Value * 2), $"Playing for {Clock}", style);
    }
}
