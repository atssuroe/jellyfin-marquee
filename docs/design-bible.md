# Marquee — Jellyfin Now Playing Plugin: Design Bible

Dec 7, 2026 · @Joe

## Overview

Marquee is a Jellyfin server plugin that runs a small web server and serves one page: the poster of whatever is playing, framed like a theater marquee with chasing light bulbs and gold trim. Open it on a spare tablet, a TV browser or a wall display and it becomes a "Now Showing" sign for the house, or, on a TV mounted in portrait outside a theater room, a lobby poster showing what is playing inside.

**Goals**

- Show the current poster large and sharp, framed so it reads as a cinema marquee from across a room.
- Show who is watching (Jellyfin user), which server, and what: title, plus season, episode number, episode title, runtime and TMDB score for episodes.
- Update live within about 2 seconds of playback starting, changing or stopping, with no page reload.
- Install like any Jellyfin plugin, with a config page in the dashboard and no extra containers or ports.

**Non-goals (v1)**

- No playback controls. The page is a display, not a remote.
- No login on the display page itself. It is meant for a trusted LAN (see Architecture for the token option).
- No music or live TV styling. Audio and channels fall back to the generic video layout.

**Audience**

- Primary: the server owner who wants a lobby-poster display in a living room or home theater.
- Secondary: household members glancing at it to see what is on and who is watching.

## Visual language

The look is a 1930s–50s movie palace: deep velvet red, warm black, brushed gold and warm-white incandescent bulbs. Everything glows a little; nothing is flat white or cool blue.

### Palette

| Token | Hex | Use |
| --- | --- | --- |
| `--velvet-black` | #0E0A0A | Page background, behind the frame |
| `--velvet-red` | #5A0F14 | Background gradient centre, curtain accent |
| `--marquee-red` | #8E1B1F | Header plate behind "NOW SHOWING" |
| `--gold-hi` | #F6E27A | Trim highlight, top bevel edge |
| `--gold-mid` | #D4A437 | Trim body, title text |
| `--gold-lo` | #8A6416 | Trim shadow, bottom bevel edge |
| `--bulb-on` | #FFF3C4 | Lit bulb core |
| `--bulb-glow` | #FFB547 | Bulb halo (box-shadow / radial gradient) |
| `--bulb-off` | #4A3A26 | Unlit bulb in chase cycle |
| `--ivory` | #F4EAD5 | Body text on dark |
| `--muted` | #B9A98A | Labels, secondary text |
| `--score-green` / `--score-amber` / `--score-red` | #6FCF7F / #F2B84B / #E0605A | TMDB score badge: ≥7.0 / 5.0–6.9 / <5.0 |

All text on dark backgrounds must meet WCAG AA (4.5:1). Ivory and gold-mid both pass on velvet-black.

### Typography

| Role | Face | Size (at 1080p) | Notes |
| --- | --- | --- | --- |
| Marquee header ("NOW SHOWING") | Limelight or Monoton | 72 px | Letter-spacing 0.08em, gold-mid with a 1 px gold-hi top highlight |
| Title (show or movie) | Playfair Display, 700 | 56 px | Gold-mid, max 2 lines, then ellipsis |
| Episode line (S2 · E5 — "Ozymandias") | Playfair Display, 400 italic | 34 px | Ivory |
| Meta chips (runtime, score) | Oswald, 500, uppercase | 24 px | Tracking 0.06em |
| Footer (user, server) | Oswald, 400 | 20 px | Muted |

Fonts are bundled in the plugin (all are SIL OFL), never loaded from Google at runtime, so the display works on an offline LAN.

### The frame

- **Gold trim:** two nested borders around the poster. Outer: 18 px, linear gradient gold-hi → gold-mid → gold-lo at 135°. Inner: 4 px gold-lo inset line, 10 px inside the outer, giving a picture-frame bevel. Corners get a small Art Deco fan ornament (SVG, gold-mid).
- **Bulb rail:** a 44 px band between the two gold borders, holding bulbs on all four sides.
- **Bulbs:** 22 px circles, 44 px centre-to-centre, count computed from the frame perimeter so corners always hold a bulb. Each bulb = radial gradient (bulb-on core → bulb-glow edge) + a 12 px bulb-glow box-shadow. Unlit = bulb-off, no shadow, a faint 1 px highlight so the socket still reads.
- **Header plate:** a marquee-red panel above the poster with "NOW SHOWING" (or "NOW PAUSED" / "INTERMISSION", see States), its own bulb row along the top edge.
- **Poster:** 2:3 aspect, object-fit cover, 2 px gold-lo keyline, subtle inner vignette so the bulbs' glow sits on top.

### Materials and texture

- Background: radial gradient velvet-red centre → velvet-black edges, plus an optional faint velvet noise texture (a 256 px tiling PNG at 6% opacity).
- Optional blurred backdrop: the item's Backdrop image at 40 px blur and 25% opacity behind everything, so each title tints the room slightly.
- No glassmorphism, no drop shadows on text except the gold title's 0 2px 0 gold-lo emboss.

## Layout

The screen has three zones: a red marquee plate across the top, the framed poster on the left, and the info panel on the right. The poster frame takes about 40% of the width in landscape; the bulbs in the drawing show the chase pattern (every third bulb lit).

&#91;embedded content: landscape layout · header plate, framed poster, info panel\]

The info panel reads top-down in order of importance: what is on, which episode, then the chips, then who and where.

### Orientations and sizes

| Display | Mode | Arrangement | Poster size |
| --- | --- | --- | --- |
| Landscape, 16:9 or wider (TV, monitor) | Landscape | Header across top; poster left; info right, vertically centred | 78% of viewport height |
| Portrait TV, rotated 90° (hallway, outside a theater room) | Lobby, full screen | Bulb frame on the screen edge; header, poster and info board stacked inside it | Full inner width, about 70% of screen height |
| Portrait tablet | Lobby, full screen | Same as the portrait TV | Same |
| Small (under 768 px wide) | Lobby, compact | Info board drops to two lines; header text 40 px | Full inner width |

Mode is picked automatically from the screen's aspect ratio; `?mode=landscape` or `?mode=lobby` forces one.

### Lobby mode (portrait, full screen)

Lobby mode turns a TV rotated 90° into a lit one-sheet poster case. The bulb frame runs along the edge of the screen and the poster fills everything inside it, so the whole panel reads as a marquee from down the hall.

&#91;embedded content: lobby mode · portrait TV, full screen\]

Top to bottom inside the frame: header plate, poster, info board. Nothing sits on top of the poster.

**Sizes on a 1080 × 1920 panel**

| Part | Size |
| --- | --- |
| Outer gold trim | 24 px, on the screen edge (inside the overscan inset if that is on) |
| Bulb rail | 56 px wide; 28 px bulbs at 56 px spacing, about 17 across and 32 down |
| Inner trim | 8 px gold-lo line |
| Header plate | 140 px tall, "NOW SHOWING" at 72 px |
| Poster | About 904 × 1356 px: full inner width at 2:3 |
| Info board | The remaining \~240 px: title 64 px on one line, episode line 36 px, then runtime, TMDB score and "Alex · Basement-Jellyfin" at 26 px |

**Rules**

- The poster is never cropped and never has text over it. A title too long for one line shrinks to 48 px, then ends in an ellipsis.
- Episodes put season, episode and title on one line: S2 · E5 · “Episode title”.
- A "Poster only" switch hides the info board; the poster stays 2:3 and the spare height becomes velvet above and below it.
- Readable from about 4 m: nothing on the info board is smaller than 26 px at 1080 px width.
- Pin the hallway TV to the theater room's player with `?device=` so it never shows another room's stream. With nothing playing on that device it shows Intermission.
- If the TV can't output portrait, `?rotate=90` (or `270`, to match how it is mounted) rotates the whole page in CSS and swaps width and height, so the TV can stay in landscape output.
- Example: `http://jellyfin.local:8096/Marquee/?mode=lobby&device=Theater-Shield&rotate=90`

### Spacing

- 8 px base grid; outer page margin 4% of the short side.
- Gap between the frame and the info panel: 64 px at 1080p.
- Info panel max width 820 px so long titles wrap instead of stretching across a 4K screen.
- Safe area: 5% inset on all sides by default (toggle) for TVs that overscan.

## Content fields

Every field comes from Jellyfin's own session and item data; the only external lookup is an optional TMDB fallback for the score. The page shows only the fields that apply to the item type, and never a blank label.

| Field | Shown for | Source in Jellyfin | Display format | If missing |
| --- | --- | --- | --- | --- |
| Poster | All | Series Primary image for episodes; item Primary for movies and videos (`/Items/{id}/Images/Primary`) | 2:3, fills frame | Item Thumb, then Backdrop cropped to 2:3, then the gold "Feature Presentation" placeholder card |
| User account | All | `SessionInfo.UserName` | "Watching: Alex" | Hide line |
| Server name | All | Server friendly name (Dashboard → General → Server name) | "on Basement-Jellyfin" | Hostname |
| Title | All | Movie: item `Name`. Episode: `SeriesName`. Video: item `Name` | Title case as stored, max 2 lines | File name without extension |
| Season | Episodes | `ParentIndexNumber` | "Season 2" | Hide; show "Specials" when 0 |
| Episode number | Episodes | `IndexNumber` (+ `IndexNumberEnd` for doubles) | "Episode 5" or "Episodes 5–6" | Hide |
| Episode title | Episodes | Episode `Name` | Italic, in curly quotes | Hide |
| Runtime | All | `RunTimeTicks` (÷ 600,000,000 = minutes) | "47 min" or "2 h 18 min" | Hide |
| TMDB score | Movies, episodes | `CommunityRating` when the item's metadata came from TMDB; else plugin TMDB lookup by `ProviderIds["Tmdb"]` | Badge "TMDB 8.4", one decimal, coloured by band | Hide badge |
| Year (optional) | Movies | `ProductionYear` | "(1994)" after title | Hide |
| Progress (optional) | All | `PlayState.PositionTicks` / `RunTimeTicks` | 3 px gold bar under poster | Hide |

**Item type rules**

- **Episode:** title = series name; second line = "Season 2 · Episode 5"; third line = episode title; chips = runtime of the episode + episode TMDB score. Poster = the series poster (season poster if the user enables "Prefer season posters").
- **Movie:** title (+ year); chips = runtime + movie TMDB score. No season lines.
- **Video / home video / other:** title; chip = runtime only. No score. Header still says "NOW SHOWING".
- **Audio, live TV, books:** out of scope for v1; the page shows Intermission (see States) unless "Show all media types" is on, in which case they use the video layout.

**Runtime vs. remaining:** runtime is the item's full length. A config toggle can switch the chip to "32 min left", computed from position.

## States and motion

The bulbs tell the room what is happening before anyone reads a word: chasing means playing, a slow breathe means paused, and a dim idle glow means nothing is on.

### Display states

| State | Trigger | Header text | Bulbs | Poster |
| --- | --- | --- | --- | --- |
| Playing | A session has a `NowPlayingItem` and `IsPaused` = false | NOW SHOWING | Chase: every 3rd bulb lit, pattern steps one bulb every 120 ms, clockwise | Full colour |
| Paused | `IsPaused` = true | NOW PAUSED | All lit, breathing 60% → 100% brightness over 2.4 s | 85% brightness, no blur |
| Intermission (idle) | No eligible session for 10 s | INTERMISSION | All lit at 35%, a slow 8 s shimmer wave | Optional: a rotating "Coming Soon" poster from recently added items, else the curtain illustration |
| Connecting | Page open, live stream not yet connected or dropped | (unchanged) | Last state frozen; small "reconnecting" pip in the footer | Last poster kept |
| Error | Jellyfin unreachable for 60 s | OUT OF ORDER | All off except 4 corner bulbs, flickering irregularly | Placeholder card |

### Multiple sessions

When more than one user is watching, the page needs one rule so it never flickers between them.

- **Default — pinned session:** show the session that started most recently; keep it until it stops, then fall to the next most recent.
- **Filter options (config):** only these users; only these devices or clients; ignore paused sessions older than N minutes.
- **Per-display pinning:** `?user=alex` or `?device=LivingRoomShield` in the URL locks one display to one viewer, so a theater-room tablet only shows that room's TV.
- **Optional "double feature" layout:** two marquees side by side when exactly two sessions are active (landscape only, v2).

### Transitions

| Event | Motion | Duration |
| --- | --- | --- |
| New title starts | All bulbs flash on twice, poster cross-fades, text lines rise 12 px and fade in, staggered 80 ms | 900 ms total |
| Next episode, same series | Poster stays; only the episode lines and chips cross-fade | 400 ms |
| Pause / resume | Header text cross-fade; bulbs ease between chase and breathe | 300 ms |
| Playback stops | Bulbs chase in reverse once, then fade to Intermission | 1.5 s |

### Motion rules

- Animate only `opacity` and `transform` (plus `filter: brightness` on bulbs) so the chase stays smooth on low-end tablets and TV browsers.
- Bulb chase is one CSS animation with per-bulb `animation-delay`, not a JavaScript timer.
- `prefers-reduced-motion: reduce` turns the chase into a steady all-on glow and replaces slides with plain fades.
- A config "Bulb speed" slider (60–300 ms per step, default 120) and "Bulbs off" toggle for people who find motion distracting.

## Plugin architecture

Marquee is a standard Jellyfin server plugin (C#, .NET) that listens to playback events, builds one small now-playing state, and serves the page from Jellyfin's own web server under /Marquee/ (for example http://jellyfin.local:8096/Marquee/), so there is no extra port to open or remember.

&#91;embedded content: plugin architecture · Jellyfin internals, plugin, display\]

The display page only calls the plugin's /Marquee/ routes, which need no Jellyfin login, and it never holds a Jellyfin API key.

### Build targets

Jellyfin 10.11 moved to .NET 9 and Jellyfin 12 moved to .NET 10, and a plugin built for one will not load on the other ([NeXroll notes](https://newreleases.io/project/github/JFLXCLOUD/NeXroll/release/v1.12.0-beta.7), [JellyfinSecurity notes](https://newreleases.io/project/github/ZL154/JellyfinSecurity/release/v2.6.0)). Marquee ships two builds from one source: `net9.0` with `targetAbi` 10.11.0.0, and `net10.0` for 12.x. The plugin catalog installs the right one automatically.

### Components

| Component | Responsibility | Jellyfin hooks |
| --- | --- | --- |
| Session watcher | Subscribes to playback start, progress and stop; applies the user/device filters and the multiple-session rule | `ISessionManager` events and `Sessions` |
| Now-playing state | Resolves the item (series for episodes), builds the field set in Content fields, computes score and runtime, debounces changes to one update per 500 ms | `ILibraryManager.GetItemById`, item `ProviderIds`, server friendly name |
| Marquee routes | An API controller serves the page, JSON, SSE stream and posters under /Marquee/ on Jellyfin's port; HTML, CSS, JS and fonts are embedded resources in the plugin DLL | ASP.NET controller in the plugin assembly, loaded by Jellyfin at startup |
| Poster proxy | Fetches the item image at the requested height and caches it by item ID + image tag | Jellyfin image processing |
| TMDB client (optional) | Looks up the score by TMDB ID when Jellyfin's rating is missing or the user prefers live scores; 24 h cache | None (outbound HTTPS to TMDB) |
| Config page | Dashboard page for all settings below | Plugin configuration page |

### Endpoints (on Jellyfin's port, under /Marquee/)

| Method + path | Returns |
| --- | --- |
| `GET /Marquee/` | The marquee page. Query options: `mode` (`auto`, `landscape`, `lobby`), `rotate` (`0`, `90`, `270`), `user`, `device`, `key` |
| `GET /Marquee/api/now-playing` | Current state as JSON (shape below) |
| `GET /Marquee/api/events` | Server-Sent Events stream; one `state` event per change, a heartbeat every 15 s |
| `GET /Marquee/api/poster/{itemId}?h=1920` | Poster image, resized and cached |
| `GET /Marquee/api/health` | `200` with plugin version, used by the page's Error state |

These routes allow anonymous access so a kiosk TV needs no Jellyfin account, and they return only the fields in this doc. They follow Jellyfin's Base URL setting, so a server at `/jellyfin` serves the page at `/jellyfin/Marquee/`.

```json
{
  "state": "playing",
  "server": "Basement-Jellyfin",
  "user": "Alex",
  "type": "Episode",
  "title": "Series name",
  "season": 2,
  "episode": 5,
  "episodeEnd": null,
  "episodeTitle": "Episode name",
  "runtimeMinutes": 47,
  "positionMinutes": 12,
  "tmdbScore": 8.4,
  "posterUrl": "/Marquee/api/poster/abc123?tag=f00d",
  "backdropUrl": "/Marquee/api/backdrop/abc123?tag=beef",
  "updatedAt": "2026-12-07T23:14:05Z"
}
```

### Configuration page

| Setting | Default |
| --- | --- |
| Route prefix | /Marquee/ |
| Require display key (`?key=`) | Off |
| Users and devices to show | All |
| Show media types | Movies, episodes, videos |
| Default layout | Auto: portrait screens get Lobby mode |
| Lobby info board | On (off = poster only) |
| Score source | Jellyfin community rating, TMDB lookup if missing |
| TMDB API key | Empty (lookup disabled) |
| Prefer season posters | Off |
| Runtime chip shows | Full runtime |
| Bulb speed / bulbs off / blurred backdrop / safe-area inset | 120 ms / off / on / on |
| Intermission content | Curtain; "Coming Soon" from recently added as an option |

### Security

- The page and API are read-only and expose only the fields in this doc: no session IPs, no device IDs, no API tokens.
- The /Marquee/ routes are reachable wherever Jellyfin is. If Jellyfin is open to the internet, turn on the display key so strangers can't see what is playing.
- Server name and user names are shown by design; a "hide user" toggle covers households that want anonymity.

## Accessibility, performance and kiosk use

The page will mostly run unattended on old tablets and TV browsers, so it is built to be light, readable at 3 m and stable for weeks.

**Accessibility**

- Text contrast ≥ 4.5:1 on every background; the score badge always carries its number, so colour is never the only signal.
- Poster `alt` = "Poster for {title}"; the info panel is an `aria-live="polite"` region so screen readers announce title changes.
- Reduced-motion support as described in Motion rules.
- Minimum text size 20 px at 1080p; all sizes scale with `clamp()` and viewport units.

**Performance**

- One HTML page, one CSS file, one small vanilla JS file (target under 30 KB gzipped, excluding fonts). No framework.
- Posters requested at the display's real pixel size (`?maxHeight=` on the image endpoint) and cached by item ID + image tag, so a 4K poster never ships to a 1024 px tablet.
- Live updates over Server-Sent Events, one connection per display; poll fallback every 5 s if SSE fails.
- Bulbs drawn as CSS elements (no images); total under 120 bulbs even on a 4K frame.

**Kiosk and display notes**

- Works in Fully Kiosk Browser, Silk on Fire tablets, Android TV WebView and desktop Chrome/Firefox/Safari.
- Wake Lock API request to stop the screen sleeping (where supported), plus an optional "dim after N minutes of Intermission" setting that drops brightness to 20%.
- Fullscreen on first tap; cursor hidden after 3 s of no movement.
- Page reloads itself once every 24 h at 4 am local time to shed any memory creep.
- Burn-in care for OLED: in Intermission the frame drifts by up to 8 px every 10 minutes.

## Open questions and roadmap

**Open questions**

- [ ] Should the display key be on by default, or off for LAN-only servers?
- [ ] Episode TMDB score: use the episode's own rating, or the series rating when the episode has too few votes (e.g. under 20)?
- [ ] Series poster or season poster as the default for episodes?
- [ ] Lobby mode on a TV that can't output portrait: is CSS rotation smooth enough in that TV's browser? Test on the actual hallway TV.
- [ ] Name: "Marquee" is a working title.

**Roadmap**

| Version | Scope |
| --- | --- |
| v1.0 | Single marquee, playing / paused / intermission, all fields in this doc, config page, SSE updates, .NET 9 build for Jellyfin 10.11 and .NET 10 build for Jellyfin 12 |
| v1.1 | Per-display URL pinning, "Coming Soon" intermission rotation, remaining-time option |
| v2.0 | Double-feature layout, alternate themes (Art Deco silver, drive-in neon), custom header text per display |
| Later | Music "Now Playing" jukebox theme, Home Assistant webhook when playback starts |
