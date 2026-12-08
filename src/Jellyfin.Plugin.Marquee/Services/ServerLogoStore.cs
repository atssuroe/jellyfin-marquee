using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Jellyfin.Plugin.Marquee.Services;

/// <summary>
/// The server logo an admin uploads on the settings page, kept as one file in the plugin's data folder. Only PNG,
/// JPEG, GIF and WebP are accepted, recognised by their bytes (never SVG: an SVG served from Jellyfin's origin could
/// run script).
/// </summary>
public sealed class ServerLogoStore
{
    /// <summary>The largest logo accepted, in bytes.</summary>
    public const int MaxBytes = 4 * 1024 * 1024;

    private const string BaseName = "server-logo";
    private static readonly string[] Extensions = [".png", ".jpg", ".gif", ".webp"];

    private readonly object _gate = new();
    private (string Path, string MimeType, long Version)? _cached;
    private bool _loaded;

    /// <summary>Raised after a logo is saved or removed.</summary>
    public event EventHandler? Changed;

    /// <summary>Gets the stored logo, if there is one.</summary>
    public (string Path, string MimeType, long Version)? Current
    {
        get
        {
            lock (_gate)
            {
                if (!_loaded)
                {
                    _cached = Find();
                    _loaded = true;
                }

                return _cached;
            }
        }
    }

    /// <summary>The page-relative URL of the logo (changes when the logo does), or null.</summary>
    public string? Url => Current is { } logo ? "api/server-logo?v=" + logo.Version.ToString(CultureInfo.InvariantCulture) : null;

    /// <summary>Recognises an image by its first bytes: (extension, MIME type), or null if it is not an accepted kind.</summary>
    public static (string Extension, string MimeType)? Sniff(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 8 && data[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            return (".png", "image/png");
        }

        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
        {
            return (".jpg", "image/jpeg");
        }

        if (data.Length >= 6 && data[0] == (byte)'G' && data[1] == (byte)'I' && data[2] == (byte)'F' && data[3] == (byte)'8')
        {
            return (".gif", "image/gif");
        }

        if (data.Length >= 12
            && data[0] == (byte)'R' && data[1] == (byte)'I' && data[2] == (byte)'F' && data[3] == (byte)'F'
            && data[8] == (byte)'W' && data[9] == (byte)'E' && data[10] == (byte)'B' && data[11] == (byte)'P')
        {
            return (".webp", "image/webp");
        }

        return null;
    }

    /// <summary>Stores a new logo, replacing any old one. Returns false if the bytes are not an accepted image.</summary>
    public bool Save(byte[] data)
    {
        if (data.Length == 0 || data.Length > MaxBytes || Sniff(data) is not { } kind)
        {
            return false;
        }

        var folder = Folder();
        lock (_gate)
        {
            Directory.CreateDirectory(folder);
            DeleteFiles(folder);
            var path = Path.Combine(folder, BaseName + kind.Extension);
            var temp = path + ".tmp";
            File.WriteAllBytes(temp, data);
            File.Move(temp, path, overwrite: true);
            _cached = Describe(path);
            _loaded = true;
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Removes the logo.</summary>
    public void Delete()
    {
        lock (_gate)
        {
            DeleteFiles(Folder());
            _cached = null;
            _loaded = true;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static string Folder() =>
        Plugin.Instance?.DataFolderPath is { Length: > 0 } data ? data : Path.Combine(Path.GetTempPath(), "jellyfin-marquee");

    private static void DeleteFiles(string folder)
    {
        foreach (var ext in Extensions)
        {
            var path = Path.Combine(folder, BaseName + ext);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    private static (string Path, string MimeType, long Version)? Find()
    {
        var folder = Folder();
        return Extensions
            .Select(ext => Path.Combine(folder, BaseName + ext))
            .Where(File.Exists)
            .Select(Describe)
            .FirstOrDefault();
    }

    private static (string Path, string MimeType, long Version) Describe(string path)
    {
        var mime = Path.GetExtension(path) switch
        {
            ".png" => "image/png",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            _ => "image/jpeg",
        };
        return (path, mime, File.GetLastWriteTimeUtc(path).Ticks / TimeSpan.TicksPerSecond);
    }
}
