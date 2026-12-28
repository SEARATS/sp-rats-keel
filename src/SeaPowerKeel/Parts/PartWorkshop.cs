using System;
using System.Collections.Generic;
using System.Linq;
using SeaPowerKeel.Contract;
using SeaPowerKeel.Discovery;
using SeaPowerKeel.UI;

namespace SeaPowerKeel.Parts;

/// <summary>The Workshop, for the parts.</summary>
internal sealed class PartWorkshop : IWorkshop
{
    private const int PageTimeoutMs = 8000;

    public IWorkshopDownload Get(ulong id, string name, IKeelPlugin tooOld) => SteamItems.Get(id, name, (tooOld as PluginView)?.Entry);
    public IWorkshopDownload Download(ulong id) => ItemGet.Of(id);
    public int News => ItemGet.News;
    public IReadOnlyList<IWorkshopDownload> Arrived() => ItemGet.Arrived();
    public string FolderOf(ulong id) => SteamItems.FolderOf(id);

    public string PageUrl(ulong id) => SteamWeb.PageUrl(id);
    public IReadOnlyList<IWorkshopUpdate> Updates(ulong id) => WhatsNew.WorkshopEntries(WhatsNew.FetchWorkshopPage(id, PageTimeoutMs))
        .Select(e => new Update { Time = DateTimeOffset.FromUnixTimeSeconds(e.time).UtcDateTime, Text = e.text }).ToList();
    public byte[] Read(string url, string form) => SteamWeb.Read(url, form);
    public bool IsPicture(string url) => SteamWeb.IsPicture(url);
    public string Sized(string url, int width, int height) => SteamWeb.Sized(url, width, height);

    private sealed class Update : IWorkshopUpdate
    {
        public DateTime Time { get; set; }
        public string Text { get; set; }
    }
}
