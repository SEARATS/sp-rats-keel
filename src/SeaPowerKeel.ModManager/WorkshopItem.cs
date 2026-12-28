using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace SeaPowerKeel.ModManager;

/// <summary>What Steam says about a Workshop item, from its public web interface (no account, no key).</summary>
internal sealed class WorkshopItem
{
    public ulong Id;
    public string Title = "", Description = "", PreviewUrl = "";
    public long Bytes;
    public DateTime Updated;
    public int Subscribers, Favourites;

    // Loaded when the player opens the mod; null until then.
    public List<ChangeNote> Notes;
    public List<string> Screenshots;

    private const string DetailsUrl = "https://api.steampowered.com/ISteamRemoteStorage/GetPublishedFileDetails/v1/";
    private const int PerRequest = 100;

    /// <summary>Asks Steam about the items; one that is hidden or deleted is not in the answer. Throws when Steam cannot be reached.</summary>
    public static List<WorkshopItem> Fetch(IEnumerable<ulong> ids)
    {
        var items = new List<WorkshopItem>();
        List<ulong> left = ids.Distinct().ToList();
        for (; left.Count > 0; left = left.Skip(PerRequest).ToList())
        {
            List<ulong> now = left.Take(PerRequest).ToList();
            string body = $"format=xml&itemcount={now.Count}" + string.Concat(now.Select((id, i) => $"&publishedfileids[{i}]={id}"));
            items.AddRange(Parse(Encoding.UTF8.GetString(ModManagerPart.Host.Workshop.Read(DetailsUrl, body))));
        }
        return items;
    }

    internal static List<WorkshopItem> Parse(string xml)
    {
        // Authors paste characters XML does not allow, and Steam passes them on. The document type is a bare name, never read.
        var settings = new XmlReaderSettings { CheckCharacters = false, DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
        using var reader = XmlReader.Create(new StringReader(xml), settings);
        return XDocument.Load(reader).Descendants("publishedfile").Where(f => (string)f.Element("result") == "1").Select(f => new WorkshopItem
        {
            Id = (ulong)Number(f, "publishedfileid"),
            Title = Text(f, "title"),
            Description = Text(f, "description"),
            PreviewUrl = Text(f, "preview_url"),
            Bytes = Number(f, "file_size"),
            Updated = DateTimeOffset.FromUnixTimeSeconds(Number(f, "time_updated")).LocalDateTime,
            Subscribers = (int)Number(f, "subscriptions"),
            Favourites = (int)Number(f, "favorited"),
        }).ToList();
    }

    /// <summary>The pictures on the item's Workshop page, in the page's order and size.</summary>
    internal static List<string> ScreenshotsOn(string page)
    {
        Match list = Regex.Match(page ?? "", @"rgScreenshotURLs\s*=\s*\{(.*?)\}", RegexOptions.Singleline);
        return Regex.Matches(list.Value, @"'\d+'\s*:\s*'(https://[^']+)'").Cast<Match>().Select(m => m.Groups[1].Value).Where(ModManagerPart.Host.Workshop.IsPicture).ToList();
    }

    private static string Text(XElement file, string name) => (string)file.Element(name) ?? "";

    private static long Number(XElement file, string name) => long.TryParse(Text(file, name), out long n) ? n : 0;
}
