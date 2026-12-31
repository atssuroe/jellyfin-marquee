using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Mime;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Jellyfin.Plugin.Marquee.Configuration;
using Jellyfin.Plugin.Marquee.Model;
using Jellyfin.Plugin.Marquee.Selection;
using Jellyfin.Plugin.Marquee.Services;
using MediaBrowser.Model.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Marquee.Api;

/// <summary>
/// Everything under /Marquee/ on Jellyfin's own port: the page, its assets, the state JSON, the live stream and the
/// images. Anonymous by design (a kiosk TV has no Jellyfin account), read-only, and limited to the fields in
/// <see cref="NowPlayingState"/>; the optional display key guards it all.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("Marquee")]
public sealed class MarqueeController : ControllerBase
{
    private const string ResourcePrefix = "Jellyfin.Plugin.Marquee.Web.";

    private static readonly Assembly Assembly = typeof(MarqueeController).Assembly;
    private static readonly HashSet<string> Resources = Assembly.GetManifestResourceNames()
        .Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal))
        .ToHashSet(StringComparer.Ordinal);

    private static readonly TimeSpan Heartbeat = TimeSpan.FromSeconds(15);

    private readonly NowPlayingService _nowPlaying;
    private readonly StateBuilder _builder;
    private readonly ServerLogoStore _serverLogo;
    private readonly FanartClient _fanart;

    public MarqueeController(NowPlayingService nowPlaying, StateBuilder builder, ServerLogoStore serverLogo, FanartClient fanart)
    {
        _fanart = fanart;
        _nowPlaying = nowPlaying;
        _builder = builder;
        _serverLogo = serverLogo;
    }

    private static PluginConfiguration Config => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    /// <summary>The marquee page. Query: mode, rotate, user, device, key, info.</summary>
    [HttpGet("")]
    [Produces(MediaTypeNames.Text.Html)]
    public IActionResult Page([FromQuery] string? key)
    {
        // The page's own URLs are relative ("api/...", "marquee.js"): they need the trailing slash.
        var path = Request.Path.Value ?? string.Empty;
        if (!path.EndsWith('/'))
        {
            return Redirect(Request.PathBase + path + "/" + Request.QueryString);
        }

        var config = Config;
        if (!DisplayKey.IsAllowed(config.RequireDisplayKey, config.DisplayKey, key))
        {
            return new ContentResult
            {
                StatusCode = StatusCodes.Status401Unauthorized,
                ContentType = "text/html; charset=utf-8",
                Content = "<!DOCTYPE html><html lang=\"en\"><meta charset=\"utf-8\"><title>Marquee</title>"
                    + "<body style=\"background:#0E0A0A;color:#F4EAD5;font:24px sans-serif;display:flex;align-items:center;justify-content:center;height:100vh;margin:0\">"
                    + "<p>This display needs its key: add <code>?key=…</code> from Marquee's settings to the address.</p></body></html>",
            };
        }

        var html = ReadText("index.html")
            .Replace("__VERSION__", Plugin.VersionText, StringComparison.Ordinal)
            .Replace("__CONFIG__", JsonSerializer.Serialize(DisplaySettings(config), NowPlayingState.JsonOptions), StringComparison.Ordinal);

        Response.Headers.CacheControl = "no-cache";
        return Content(html, "text/html; charset=utf-8");
    }

    /// <summary>The page's stylesheet.</summary>
    [HttpGet("marquee.css")]
    public IActionResult Stylesheet() => Asset("marquee.css", "text/css; charset=utf-8");

    /// <summary>The page's script.</summary>
    [HttpGet("marquee.js")]
    public IActionResult Script() => Asset("marquee.js", "text/javascript; charset=utf-8");

    /// <summary>The Home Screen icon.</summary>
    [HttpGet("icon.png")]
    public IActionResult Icon() => Asset("icon.png", "image/png");

    /// <summary>The bundled fonts (SIL OFL), so the display works on a LAN with no internet.</summary>
    [HttpGet("fonts/{name}")]
    public IActionResult Font([FromRoute] string name) =>
        name.EndsWith(".woff2", StringComparison.Ordinal) ? Asset("fonts." + name, "font/woff2") : NotFound();

    /// <summary>The current state as JSON.</summary>
    [HttpGet("api/now-playing")]
    [Produces(MediaTypeNames.Application.Json)]
    public IActionResult NowPlaying([FromQuery] string? user, [FromQuery] string? device, [FromQuery] string? key)
    {
        if (!KeyOk(key))
        {
            return Unauthorized();
        }

        Response.Headers.CacheControl = "no-store";
        return Content(_nowPlaying.CurrentJson(new DisplayFilter(user, device)), "application/json; charset=utf-8");
    }

    /// <summary>Server-Sent Events: a <c>state</c> event per change, a <c>heartbeat</c> every 15 s, <c>config</c> when settings are saved.</summary>
    [HttpGet("api/events")]
    public async Task Events([FromQuery] string? user, [FromQuery] string? device, [FromQuery] string? key, CancellationToken cancellationToken)
    {
        if (!KeyOk(key))
        {
            Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        Response.StatusCode = StatusCodes.Status200OK;
        Response.ContentType = "text/event-stream; charset=utf-8";
        Response.Headers.CacheControl = "no-cache, no-transform";
        Response.Headers["X-Accel-Buffering"] = "no";
        HttpContext.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();

        using var subscription = _nowPlaying.Subscribe(new DisplayFilter(user, device));
        try
        {
            await WriteAsync("retry: 3000\n\n", cancellationToken).ConfigureAwait(false);
            while (!cancellationToken.IsCancellationRequested)
            {
                using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                wait.CancelAfter(Heartbeat);
                bool hasMessage;
                try
                {
                    hasMessage = await subscription.Reader.WaitToReadAsync(wait.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    await WriteAsync("event: heartbeat\ndata: {}\n\n", cancellationToken).ConfigureAwait(false);
                    continue;
                }

                if (!hasMessage)
                {
                    break; // Server shutting down.
                }

                var sb = new StringBuilder();
                while (subscription.Reader.TryRead(out var message))
                {
                    sb.Append("event: ").Append(message.Event).Append('\n')
                      .Append("data: ").Append(message.Data).Append("\n\n");
                }

                await WriteAsync(sb.ToString(), cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // The display went away.
        }
        catch (IOException)
        {
            // The display went away mid-write.
        }
        catch (ChannelClosedException)
        {
            // Server shutting down.
        }
    }

    /// <summary>A poster, resized to the display's real height and cached by Jellyfin (by item and image tag).</summary>
    [HttpGet("api/poster/{itemId}")]
    public Task<IActionResult> Poster([FromRoute] Guid itemId, [FromQuery] string? type, [FromQuery] int? h, [FromQuery] string? key)
    {
        var imageType = type switch
        {
            null or "" or "Primary" => ImageType.Primary,
            "Thumb" => ImageType.Thumb,
            "Backdrop" => ImageType.Backdrop,
            "Logo" => ImageType.Logo,
            "Art" => ImageType.Art,
            _ => (ImageType?)null,
        };

        return imageType is null
            ? Task.FromResult<IActionResult>(BadRequest())
            : Image(itemId, imageType.Value, Math.Clamp(h ?? 1080, 120, 2160), null, key);
    }

    /// <summary>A fanart.tv image the server chose for a display (opaque token), downloaded once and kept on disk.</summary>
    [HttpGet("api/fanart/{token}")]
    public async Task<IActionResult> Fanart([FromRoute] string token, [FromQuery] string? key)
    {
        if (!KeyOk(key))
        {
            return Unauthorized();
        }

        if (token.Length != 32 || !token.All(Uri.IsHexDigit) || await _fanart.GetImageAsync(token).ConfigureAwait(false) is not { } image)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "private, max-age=31536000, immutable";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return PhysicalFile(image.Path, image.MimeType);
    }

    /// <summary>The backdrop, small and blurred on the server so low-end tablets need no CSS blur.</summary>
    [HttpGet("api/backdrop/{itemId}")]
    public Task<IActionResult> Backdrop([FromRoute] Guid itemId, [FromQuery] string? key) =>
        Image(itemId, ImageType.Backdrop, 360, 14, key);

    /// <summary>The profile picture of a user a display is showing now (and of no one else).</summary>
    [HttpGet("api/avatar/{userId}")]
    public IActionResult Avatar([FromRoute] Guid userId, [FromQuery] string? key)
    {
        if (!KeyOk(key))
        {
            return Unauthorized();
        }

        if (!_nowPlaying.IsImageAllowed(userId) || _builder.UserImage(userId) is not { } image)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "private, max-age=31536000, immutable";
        return PhysicalFile(image.Path, image.MimeType);
    }

    /// <summary>The uploaded server logo.</summary>
    [HttpGet("api/server-logo")]
    public IActionResult ServerLogo([FromQuery] string? key)
    {
        if (!KeyOk(key))
        {
            return Unauthorized();
        }

        if (_serverLogo.Current is not { } logo || !System.IO.File.Exists(logo.Path))
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "private, max-age=31536000, immutable";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return PhysicalFile(logo.Path, logo.MimeType);
    }

    /// <summary>200 with the plugin version. The page uses it to tell "server down" from "stream dropped".</summary>
    [HttpGet("api/health")]
    [Produces(MediaTypeNames.Application.Json)]
    public IActionResult Health()
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(new { status = "ok", version = Plugin.VersionText });
    }

    private static object DisplaySettings(PluginConfiguration config) => new
    {
        version = Plugin.VersionText,
        keyRequired = config.RequireDisplayKey,
        defaultLayout = config.DefaultLayout is "landscape" or "lobby" ? config.DefaultLayout : "auto",
        lobbyInfoBoard = config.LobbyInfoBoard,
        bulbSpeedMs = Math.Clamp(config.BulbSpeedMs, 60, 300),
        bulbsOff = config.BulbsOff,
        blurredBackdrop = config.BlurredBackdrop,
        safeAreaInset = config.SafeAreaInset,
        showProgress = config.ShowProgress,
        runtimeShowsRemaining = config.RuntimeShowsRemaining,
        dimAfterMinutes = Math.Max(0, config.DimAfterMinutes),
        intermissionContent = config.IntermissionContent == IntermissionContent.ComingSoon ? "comingSoon" : "curtain",
        colors = (config.Colors ?? new ThemeColors()).ToPage(),
    };

    private static string ReadText(string name)
    {
        using var stream = Assembly.GetManifestResourceStream(ResourcePrefix + name)
            ?? throw new InvalidOperationException("Missing embedded resource " + name);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private bool KeyOk(string? key)
    {
        var config = Config;
        return DisplayKey.IsAllowed(config.RequireDisplayKey, config.DisplayKey, key);
    }

    private IActionResult Asset(string name, string contentType)
    {
        var resource = ResourcePrefix + name;
        if (!Resources.Contains(resource))
        {
            return NotFound();
        }

        var stream = Assembly.GetManifestResourceStream(resource);
        if (stream is null)
        {
            return NotFound();
        }

        // Asset URLs carry ?v=<version>, so they can be cached for a day without going stale on upgrade.
        Response.Headers.CacheControl = "public, max-age=86400";
        return File(stream, contentType);
    }

    private async Task<IActionResult> Image(Guid itemId, ImageType type, int maxHeight, int? blur, string? key)
    {
        if (!KeyOk(key))
        {
            return Unauthorized();
        }

        // Only images of titles a display is showing (or just showed): item ids are not a browse API.
        if (!_nowPlaying.IsImageAllowed(itemId))
        {
            return NotFound();
        }

        var acceptsWebp = Request.Headers.Accept.ToString().Contains("image/webp", StringComparison.OrdinalIgnoreCase);
        var image = await _builder.RenderImageAsync(itemId, type, maxHeight, blur, acceptsWebp).ConfigureAwait(false);
        if (image is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "private, max-age=31536000, immutable";
        Response.Headers.Vary = "Accept";
        return PhysicalFile(image.Value.Path, image.Value.MimeType);
    }

    private async Task WriteAsync(string text, CancellationToken cancellationToken)
    {
        await Response.WriteAsync(text, cancellationToken).ConfigureAwait(false);
        await Response.Body.FlushAsync(cancellationToken).ConfigureAwait(false);
    }
}
