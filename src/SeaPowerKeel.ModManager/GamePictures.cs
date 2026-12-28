using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using SeaPowerKeel.Contract;
using UnityEngine;
using ImageSource = Noesis.ImageSource;

namespace SeaPowerKeel.ModManager;

/// <summary>Pictures for the Mods menu: read in the background, made small on the graphics card, and given back when the menu closes.</summary>
internal sealed class GamePictures : IDisposable
{
    private static readonly Lane files = new(), web = new();

    // Not in the public Noesis package Keel is built against: only the game's copy knows Unity's textures.
    private static readonly ConstructorInfo wrap = AccessTools.TypeByName("Noesis.TextureSource")?.GetConstructor(new[] { typeof(Texture) });

    private readonly Dictionary<string, ImageSource> ready = new();
    private readonly Dictionary<string, List<Action<ImageSource>>> waiting = new();
    private readonly List<Texture2D> textures = new();
    private bool closed;

    public void Get(string source, int width, int height, Action<ImageSource> show)
    {
        string key = $"{source}|{width}";
        if (ready.TryGetValue(key, out ImageSource picture))
        {
            if (picture != null)
                show(picture);
            return;
        }
        if (waiting.TryGetValue(key, out List<Action<ImageSource>> others))
        {
            others.Add(show);
            return;
        }
        waiting[key] = new List<Action<ImageSource>> { show };
        IWorkshop steam = ModManagerPart.Host.Workshop;
        bool online = steam.IsPicture(source);
        (online ? web : files).Run(() => closed ? null : online ? steam.Read(steam.Sized(source, width, height), null) : File.ReadAllBytes(source),
            data => Finish(key, data, width, height), _ => Finish(key, null, 0, 0));
    }

    private void Finish(string key, byte[] data, int width, int height)
    {
        if (closed)
            return;
        ImageSource picture = data == null ? null : Make(data, width, height);
        ready[key] = picture;
        List<Action<ImageSource>> askers = waiting[key];
        waiting.Remove(key);
        if (picture != null)
            askers.ForEach(show => show(picture));
    }

    private ImageSource Make(byte[] data, int width, int height)
    {
        var full = new Texture2D(2, 2, TextureFormat.RGBA32, true);
        try
        {
            if (wrap == null || !full.LoadImage(data))
                return null;
            float scale = Math.Min(1f, Math.Max(width / (float)full.width, height / (float)full.height));
            Texture2D small = Shrunk(full, Math.Max(1, (int)(full.width * scale)), Math.Max(1, (int)(full.height * scale)));
            textures.Add(small);
            return (ImageSource)wrap.Invoke(new object[] { small });
        }
        finally
        {
            UnityEngine.Object.Destroy(full);
        }
    }

    private static Texture2D Shrunk(Texture2D full, int width, int height)
    {
        RenderTexture before = RenderTexture.active;
        RenderTexture target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        try
        {
            Graphics.Blit(full, target);
            RenderTexture.active = target;
            var small = new Texture2D(width, height, TextureFormat.RGBA32, false);
            small.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            small.Apply(false, true);
            return small;
        }
        finally
        {
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(target);
        }
    }

    public void Dispose()
    {
        closed = true;
        // Noesis may still draw the closing page in this frame, from its own thread.
        textures.ForEach(t => UnityEngine.Object.Destroy(t, 2f));
    }
}
