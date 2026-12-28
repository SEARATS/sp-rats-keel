using System;
using System.IO;
using System.Net;
using System.Text;

namespace SeaPowerKeel.Discovery;

/// <summary>Reads public Steam pages and pictures. Sends nothing but the item asked for. Runs on worker threads.</summary>
internal static class SteamWeb
{
    private const int MaxBytes = 12 * 1024 * 1024, TimeoutMs = 8000;

    public static string PageUrl(ulong id) => $"https://steamcommunity.com/sharedfiles/filedetails/?id={id}&l=english";

    /// <summary>The page or file as bytes; with <paramref name="form"/> the request posts it. Throws on any failure.</summary>
    public static byte[] Read(string url, string form = null, int timeoutMs = TimeoutMs)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.Timeout = request.ReadWriteTimeout = timeoutMs;
        request.UserAgent = "RATS-Keel";
        if (form != null)
        {
            byte[] body = Encoding.ASCII.GetBytes(form);
            request.Method = "POST";
            request.ContentType = "application/x-www-form-urlencoded";
            using Stream send = request.GetRequestStream();
            send.Write(body, 0, body.Length);
        }
        using var response = (HttpWebResponse)request.GetResponse();
        using Stream from = response.GetResponseStream() ?? Stream.Null;
        using var all = new MemoryStream();
        var part = new byte[64 * 1024];
        for (int n; (n = from.Read(part, 0, part.Length)) > 0;)
        {
            if (all.Length + n > MaxBytes)
                throw new IOException($"larger than {MaxBytes / 1024 / 1024} MB");
            all.Write(part, 0, n);
        }
        return all.ToArray();
    }

    public static string ReadText(string url, int timeoutMs = TimeoutMs) => Encoding.UTF8.GetString(Read(url, null, timeoutMs));

    /// <summary>Only pictures from Steam's own servers are loaded: the addresses come out of a page.</summary>
    public static bool IsPicture(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out Uri u) && u.Scheme == Uri.UriSchemeHttps
        && (u.Host.EndsWith(".steamusercontent.com", StringComparison.Ordinal) || u.Host.EndsWith(".akamaihd.net", StringComparison.Ordinal));

    /// <summary>The picture's address with the size Steam should send it in.</summary>
    public static string Sized(string url, int width, int height) =>
        url.IndexOf('?') >= 0 ? url : $"{url}?imw={width}&imh={height}&ima=fit&impolicy=Letterbox&letterbox=false";
}
