# Marquee — a Now Showing display for Jellyfin 12

Marquee is a Jellyfin server plugin that serves one page: the poster of whatever is playing, framed like a theater
marquee with chasing light bulbs and gold trim. Open it on a spare tablet, a TV browser or a wall display and it
becomes a "Now Showing" sign; on a TV mounted in portrait outside a theater room it becomes a lobby poster case.

| Landscape | Lobby (portrait) |
| --- | --- |
| ![Landscape layout](docs/landscape.jpg) | ![Lobby layout](docs/lobby.jpg) |

The design it implements is in [docs/design-bible.md](docs/design-bible.md).

## Requirements

- Jellyfin **12.x** (the plugin is built for .NET 10 with `targetAbi` 12.0.0.0). It will not load on 10.x servers.
- A display with a web browser. iPads stuck on iOS 12 work too, see [Old iPads on the wall](#old-ipads-on-the-wall).

## Install

1. In Jellyfin, open Dashboard → Plugins → Repositories (**Manage Repositories** in some versions) and add:

   ```text
   https://raw.githubusercontent.com/atssuroe/jellyfin-marquee/main/manifest.json
   ```

2. Install **Marquee** from the plugin catalogue and restart Jellyfin.
3. Open `http://<your-server>:8096/Marquee/` on the display.

Settings are under Dashboard → Plugins → Marquee. Updates come through the same repository; restart Jellyfin after each
one. What changed in each version is in the [changelog](CHANGELOG.md).

**By hand:** take the zip from the [latest release](https://github.com/atssuroe/jellyfin-marquee/releases/latest), copy
`Jellyfin.Plugin.Marquee.dll` into a folder named `Marquee` inside Jellyfin's `plugins` directory (for example
`/var/lib/jellyfin/plugins/Marquee/`, or `config/plugins/Marquee/` in Docker) and restart Jellyfin.

There is no extra port and no extra container: the page, its CSS, JS and fonts are served from inside the plugin DLL on
Jellyfin's own port, and follow Jellyfin's Base URL setting (`/jellyfin/Marquee/`).

## Address options

| Option | Effect |
| --- | --- |
| `?mode=landscape` / `?mode=lobby` | Force a layout (default: portrait screens get Lobby mode) |
| `?rotate=90` / `?rotate=270` | Rotate the page in CSS for a TV mounted in portrait that only outputs landscape |
| `?user=alex` | Only show what this user is watching |
| `?device=Theater-Shield` | Only show this device or client (matches device name, client name or device id) |
| `?legacyipad` / `?legacyipad=off` | Force legacy iPad mode on or off (default: on for iPads with Safari older than 14.1) |
| `?info=off` | Lobby mode without the info board (poster only) |
| `?key=…` | The display key, when the server requires one |

The first option starts with `?`, any others with `&`. Examples:

- Hallway TV outside the theater room: `http://jellyfin.local:8096/Marquee/?mode=lobby&device=Theater-Shield&rotate=90`
- Old iPad on a server that requires the key: `http://jellyfin.local:8096/Marquee/?legacyipad&key=YOUR-KEY`

## Old iPads on the wall

| Portrait | Landscape |
| --- | --- |
| ![Legacy iPad mode, portrait](docs/ipad-portrait.jpg) | ![Legacy iPad mode, landscape](docs/ipad-landscape.jpg) |

iPads that stopped at iOS 12 (first iPad Air such as model A1474, iPad mini 2 and 3) cannot show the normal page
correctly. Since 1.3.0 they get **legacy iPad mode**: the same marquee, laid out for their browser and 4:3 screen, with
larger text. It turns on by itself on iPads with Safari older than 14.1; every other browser gets the normal page.

**Set up each iPad**

1. In Safari, open `http://<your-server>:8096/Marquee/` with any [address options](#address-options) you want.
2. Share → **Add to Home Screen**, then open Marquee from its icon. It runs full screen, without Safari's bars.
   The icon keeps the address it was made from: to change an option later, delete the icon and add it again.
3. Settings → Display & Brightness → **Auto-Lock → Never**. iOS 12 gives web pages no way to keep the screen on.
4. Optional: Settings → General → Accessibility → **Guided Access** locks the iPad to the marquee.

The layout follows the way the iPad is mounted: portrait gets the lobby board, landscape the side-by-side page.

**Good to know**

| If | Then |
| --- | --- |
| The old layout still shows, or the page looks broken | Add `?legacyipad` to the address |
| You don't want the mode on an iPad that gets it | Add `?legacyipad=off` |
| A name shows instead of the server logo or profile picture | The image is probably WebP, which iOS 12 cannot show: upload a PNG or JPEG |
| The bulbs stutter | Turn on "Bulbs off" in the settings (it applies to every display) |
| The iPad sits idle for long stretches | Set "Dim to 20%" in the settings (it applies to every display) |

The safe-area inset setting is ignored in this mode, so it can stay on for your TVs. The mode was developed against a
simulation of iOS 12's missing features, so please report anything that looks wrong on a real iPad.

## What it shows

- **Playing** — NOW SHOWING, bulbs chasing clockwise (every third bulb lit, one step every 120 ms).
- **Paused** — NOW PAUSED, all bulbs breathing, poster at 85% brightness.
- **Intermission** — nothing eligible playing for 10 s: a dim shimmer and the curtain, or "Coming Soon" posters of
  recently added titles. Optional dimming to 20% after N minutes; the frame drifts a few pixels every 10 minutes for OLEDs.
- **Out of Order** — Jellyfin unreachable for 60 s: only the corner bulbs flicker.
- A small "reconnecting" pip while the live stream is down; the last state stays on screen.

Episodes show the series poster (or the season poster, if preferred), series name, season and episode as a boxed code
matching the runtime box (S1:E2, as Jellyfin writes it; doubles as S1:E5–E6, specials as S0:E1), the episode title in its own box (a long
title pans slowly through it), runtime and TMDB score. Movies show title, year, runtime and
score; other videos show title and runtime.

**Title, viewer and server can be pictures.** The show or movie name can be drawn as its *clear logo* or *clear art*
(Jellyfin's Logo and Art images; the series' for episodes), falling back to the other image and then to text. Who
is watching can be a name, the user's Jellyfin profile picture, or both. An uploaded server logo replaces the server
name.

In the portrait (lobby) board, the clear logo, clear art or title text (wrapped and sized to fit) is centred with
the S1:E2 code and episode name under it (movies have no episode line, so their logo or title gets the full
height); the server logo sits as a square in the bottom-left corner with the viewer
small above it (picture, else name; left out when user names are hidden); the TMDB score and the runtime stack in
the bottom-right corner.

**Every part has a colour setting:** background, header plate and lettering, frame trim, bulb rail, lit bulbs, bulb
glow, unlit bulbs, curtains, title text, episode lines and the who/where line. Bevels, curtain pleats and bulb
sockets are shaded from the colour you pick.

**High-resolution artwork from fanart.tv (optional).** With a fanart.tv API key, posters (and season posters, if
preferred) and clear logos / clear art come from fanart.tv when it has them: 1000×1426 posters, 800×310 HD logos and
1000×562 HD clear art, in your preferred language, then English, then text-free, most liked first. Series are looked
up by their TVDB id, movies by TMDB id (then IMDb). Lookups run in the background and are cached for 24 hours; images
are downloaded once into the plugin's data folder (the newest 300 are kept) and served from there, so displays never
contact fanart.tv and the key stays on the server. Until fanart.tv answers, or when it has nothing, Jellyfin's own
images are used.

When several people are watching, each display shows the session that started most recently and **keeps it until it
stops**, so it never flickers between viewers.

## Settings (Dashboard → Plugins → Marquee)

Saving the settings makes every open display reload itself. They apply to all displays; use the
[address options](#address-options) for one display only.

| Setting | Default | Notes |
| --- | --- | --- |
| **Access** | | |
| Require the display key | Off | Turn on if Jellyfin is reachable from the internet, then add `?key=…` to each display's address; "Make a new key" generates one |
| **What to show** | | |
| Only these users / devices or clients | Everyone / all | Comma separated |
| Ignore sessions paused for longer than | 0 (never) | Minutes |
| Movies, TV episodes, other videos | On | |
| Show all media types | Off | Adds music, live TV and books |
| **Content** | | |
| Show or movie name | Title text | Or clear logo, or clear art; each falls back to the other, then to text |
| Who is watching | User name | Or profile picture, or both |
| Hide who is watching | Off | |
| Year after movie titles | On | |
| Progress bar | Off | |
| Prefer season posters | Off | |
| Runtime shows time left | Off | |
| Score source | Jellyfin rating, then TMDB | Or TMDB first, or Jellyfin only |
| TMDB API key | Empty | v3 key or v4 read access token; without one there are no TMDB lookups |
| Use the series score below N votes | 0 (off) | Needs a TMDB key |
| Intermission shows | The curtain | Or "Coming Soon": recently added titles |
| **fanart.tv artwork** | | |
| Use fanart.tv | Off | Needs a fanart.tv API key; the personal key is optional and gets new images sooner |
| Posters / clear logos and clear art | On / on | For logos and art, also set "Show or movie name" to clear logo or clear art |
| Preferred artwork language | `en` | Two letters |
| **Server logo** | | |
| Logo upload | None | PNG, JPEG, GIF or WebP up to 4 MB, saved as soon as it is chosen; PNG or JPEG for old iPads |
| Show the logo instead of the server name | On | |
| **Colors** | Design colours | One per part of the marquee, each with a reset, plus a reset for all |
| **Display** | | |
| Default layout | Auto | Portrait screens get Lobby mode |
| Lobby info board | On | Off: poster only |
| Bulb speed | 120 ms | 60 to 300 |
| Bulbs off | Off | |
| Blurred backdrop | On | |
| Safe-area inset (5%) | On | For TVs that overscan; turn it off for modern tablets and monitors |
| Dim to 20% after N minutes of Intermission | 0 (never) | |

## Endpoints (all under `/Marquee/`, anonymous, read-only)

| Route | Returns |
| --- | --- |
| `GET /Marquee/` | The page |
| `GET /Marquee/api/now-playing` | Current state as JSON (`user`, `device`, `key` query options) |
| `GET /Marquee/api/events` | Server-Sent Events: `state` per change, `heartbeat` every 15 s, `config` when settings change |
| `GET /Marquee/api/poster/{itemId}?type=Primary&h=1920` | Poster resized by Jellyfin's image cache |
| `GET /Marquee/api/backdrop/{itemId}` | Small, server-blurred backdrop |
| `GET /Marquee/api/avatar/{userId}` | Profile picture of a user a display is showing |
| `GET /Marquee/api/server-logo` | The uploaded server logo |
| `GET /Marquee/api/fanart/{token}` | A fanart.tv image the server chose for a display (opaque token) |
| `GET /Marquee/api/health` | `200` with the plugin version |
| `GET/POST/DELETE /Marquee/admin/server-logo` | Settings page only: needs a Jellyfin administrator login |

The JSON carries only the documented fields (plus `titleArtUrl`, `userImageUrl` and `serverLogoUrl` since 1.1) — no session IPs, device ids or tokens — and the image routes only serve
images of titles a display is currently showing. Image URLs in the JSON are relative to the page (`api/poster/…`), so
they work under any Base URL. If Jellyfin is reachable from the internet, turn on **Require the display key**.

## Build

```bash
dotnet build Jellyfin.Plugin.Marquee.slnx -c Release
```

```bash
dotnet test Jellyfin.Plugin.Marquee.slnx -c Release
```

The DLL is `src/Jellyfin.Plugin.Marquee/bin/Release/net10.0/Jellyfin.Plugin.Marquee.dll`. `build.yaml` holds the
metadata for [jprm](https://github.com/oddstr13/jellyfin-plugin-repository-manager) if you publish a plugin repository.

## Layout of the code

| Path | What |
| --- | --- |
| `src/…/Services/SessionWatcher.cs` | Subscribes to playback start / progress / stop; captures playing sessions |
| `src/…/Selection/` | Pure, tested rules: server-wide filters, per-display URL filters, the pinned-session rule |
| `src/…/Services/StateBuilder.cs` | Builds the state JSON from an item: titles, episode numbers, runtime, score, poster fallback chain |
| `src/…/Services/NowPlayingService.cs` | 500 ms debounced rebuild, 10 s intermission grace, one channel per display filter |
| `src/…/Services/TmdbClient.cs` | Optional TMDB score lookup, 24 h cache, never blocks an update |
| `src/…/Api/MarqueeController.cs` | The `/Marquee/` routes |
| `src/…/Web/` | The page: `index.html`, `marquee.css`, `marquee.js` (vanilla, ~10 KB gzipped) and fonts |
| `src/…/Services/ServerLogoStore.cs` | The uploaded server logo, in the plugin's data folder; only PNG / JPEG / GIF / WebP by their bytes (never SVG) |
| `src/…/Api/MarqueeAdminController.cs` | Admin-only logo upload and removal |
| `src/…/Configuration/` | Settings (including `ThemeColors`) and the dashboard page |

## Differences from the design bible

- **Jellyfin 12 only.** The bible plans a second `net9.0` build for 10.11; this repository ships the .NET 10 build.
- **Route prefix is fixed at `/Marquee/`** (it is not a setting): ASP.NET routes are fixed when Jellyfin loads the plugin.
- **"TMDB score from Jellyfin"** is taken to mean Jellyfin's community rating on items that carry a TMDB id: Jellyfin
  does not record which provider supplied a rating.
- **Image URLs** in the JSON are relative (`api/poster/…`) rather than `/Marquee/api/poster/…`, so a Base URL works.
- **Backdrop blur** is done once by Jellyfin's image processor on a small image instead of a 40 px CSS blur, which is
  costly on old tablets and TV browsers.
- Open questions from the bible are settings with the bible's defaults: display key off, episode score falls back to
  the series only if you set a vote threshold, series poster by default.

Fonts: Limelight, Playfair Display and Oswald, SIL OFL — see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
