using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Marquee.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Marquee.Api;

/// <summary>Settings-page actions that change files: administrators only (unlike the anonymous display routes).</summary>
[ApiController]
[Authorize(Policy = "RequiresElevation")]
[Route("Marquee/admin")]
public sealed class MarqueeAdminController : ControllerBase
{
    private readonly ServerLogoStore _logo;

    public MarqueeAdminController(ServerLogoStore logo) => _logo = logo;

    /// <summary>Whether a server logo is stored, and its URL under /Marquee/.</summary>
    [HttpGet("server-logo")]
    public IActionResult GetServerLogo() => Ok(new { exists = _logo.Current is not null, url = _logo.Url });

    /// <summary>The stored logo itself, for the settings page's preview.</summary>
    [HttpGet("server-logo/image")]
    public IActionResult GetServerLogoImage()
    {
        if (_logo.Current is not { } logo || !System.IO.File.Exists(logo.Path))
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return PhysicalFile(logo.Path, logo.MimeType);
    }

    /// <summary>Uploads the server logo: the raw image bytes as the body (PNG, JPEG, GIF or WebP, at most 4 MB).</summary>
    [HttpPost("server-logo")]
    [RequestSizeLimit(ServerLogoStore.MaxBytes + 1024)]
    public async Task<IActionResult> UploadServerLogo(CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await Request.Body.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > ServerLogoStore.MaxBytes)
            {
                return StatusCode(StatusCodes.Status413PayloadTooLarge, new { error = "The logo must be 4 MB or smaller." });
            }

            buffer.Write(chunk, 0, read);
        }

        if (!_logo.Save(buffer.ToArray()))
        {
            return BadRequest(new { error = "Use a PNG, JPEG, GIF or WebP image." });
        }

        return Ok(new { exists = true, url = _logo.Url });
    }

    /// <summary>Removes the server logo; the server name shows again.</summary>
    [HttpDelete("server-logo")]
    public IActionResult DeleteServerLogo()
    {
        _logo.Delete();
        return Ok(new { exists = false });
    }
}
