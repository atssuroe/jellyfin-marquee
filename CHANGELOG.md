# Changelog

Release notes for each published version, newest first. (1.1.2.0 was never released; its changes shipped in 1.1.3.0.)

## 1.3.0.0

#### New
- **Legacy iPad mode,** for iPads whose Safari is too old for the normal page, such as the first iPad Air (A1474, iOS 12). It repairs the broken layout there, enlarges the text for the 4:3 screen, uses the whole screen and stops the page being dragged about.
  - **Automatic:** turns on by itself on those iPads. Every other browser gets the normal page.
  - **By address:** `?legacyipad` turns it on anywhere, `?legacyipad=off` turns it off.
- **Add to Home Screen** on an iPad or iPhone opens the marquee full screen, without Safari's bars, with its own icon.

#### Changed
- The daily 4 am reload now waits until Jellyfin answers, so a wall display is not left on an error page.

#### Known limits
- Checked in a simulation of iOS 12's missing features, not on a real iPad.
- iOS 12 cannot show WebP. A WebP server logo or profile picture is replaced by the name: upload PNG or JPEG.

## 1.2.2.0

#### Changed
- **Bigger logos for movies in the Lobby (portrait) board.** Movies have no season, episode or episode name to show, so their clear logo, clear art or title text now uses the full height of the centre column instead of leaving an empty row below it. Episodes are unchanged.

## 1.2.1.0

#### Changed
- **One Lobby (portrait) board for every title.** Titles without a clear logo or clear art no longer fall back to the older stacked layout. The title text takes the logo's place, centred, wrapping onto more lines and sized to the largest that fits. The same happens when a clear logo fails to load.
- **The viewer is back in the Lobby board,** small and just above the server logo, placed so it never moves the logo. It shows the profile picture when there is one, otherwise the name. It is left out when "Hide user" is on.

## 1.2.0.0

#### New
- **Optional high-resolution artwork from fanart.tv.** Fetches posters (1000×1426), season posters, HD clear logos (800×310) and HD clear art (1000×562) on the fly, with Jellyfin's own images as the fallback.
  - **Matching:** series by their TVDB id, movies by their TMDB id, then IMDb id.
  - **Image choice:** your preferred language first, then English, then text-free; the most liked image wins.
  - **Lookups:** run in the background and are cached for 24 hours.
  - **Images:** each is downloaded once into the plugin's data folder (the newest 300 are kept) and served from there. Displays never contact fanart.tv, and your API key stays on the server.
  - **Fallback:** until fanart.tv answers, or when it has nothing, Jellyfin's own images are used.
  - **Settings:** a new "fanart.tv artwork" section, off by default, with the API key, an optional personal key, separate switches for posters and for clear logos/art, and the preferred language.

## 1.1.3.0

This release also contains the changes from 1.1.2.0, which was not released separately.

#### Changed
- **Reworked Lobby (portrait) board for clear logos:**
  - the clear logo or clear art centred, with the episode code and episode name centred under it
  - the server logo shown as a square in the bottom-left corner
  - the TMDB score stacked above the runtime in the bottom-right corner
  - the left and right columns kept the same width, so the logo stays truly centred
  - the viewer's picture and "on" removed from this board
- **Episode codes now read the way Jellyfin writes them:** S1:E2 (S1:E5–E6 for double episodes, S0:E1 for specials) instead of S01E02.

#### New
- **Long episode names pan through their box.** A name too long for its box slowly scrolls to the end and back, pausing at each end, instead of wrapping or pushing into other elements. This works in every layout.

## 1.1.1.0

#### Changed
- **New Lobby (portrait) board for clear logos.** Who is watching and the server sit on the left, the clear logo or clear art in the middle, and the episode boxes, runtime and score on the right. The episode name gets its own box centred along the bottom. Everything fits inside the board without shrinking the poster.
- **Season and episode shown as a boxed code** (S01E02) styled like the runtime box, in every layout. Double episodes read S01E05–E06 and specials S00E01.
- **Episode name in its own box.** In landscape it follows the episode code. In the Lobby it sits alone on the bottom row, so it never squeezes the other boxes.
- **"Watching:" removed.** The who/where line now reads *[user] on [server]* everywhere, as pictures or names.

#### Fixed
- A tall clear logo (1.1.0) could push out of the Lobby board and over the bottom of the poster.

## 1.1.0.0

#### New
- **Clear logo or clear art in place of the title.** A new "Title" setting chooses the title as text, the clear logo, or the clear art. Episodes use the series' image. If the chosen image is missing, Marquee tries the other one, then falls back to text.
- **Server logo upload.** Upload a PNG, JPEG, GIF or WebP (up to 4 MB) on the settings page; it replaces the server name on the display. It saves as soon as you choose it, with a preview and a remove button. SVG is not accepted.
- **Who is watching as a name, a profile picture, or both**, using the user's Jellyfin profile picture.
- **A colour picker for every part of the marquee:** background (centre and edges), header plate and its lettering, frame trim, bulb rail, lit bulbs, bulb glow, unlit bulbs, curtains, title text, episode lines and the who/where line. Bevels, curtain pleats and bulb sockets are shaded automatically from the colour you pick. Each colour has its own reset, plus a "Reset all colours" button.

## 1.0.0.0

The first release of Marquee: a "Now Showing" theater-marquee display for whatever is playing on your Jellyfin 12 server, served at `/Marquee/` on Jellyfin's own port.

#### Features
- **Now Showing page** at `http://<server>:8096/Marquee/`: the poster framed in gold trim with chasing light bulbs, the header plate ("NOW SHOWING" / "NOW PAUSED"), and an info board with the title, season and episode, episode title, runtime and TMDB score, plus who is watching and on which server.
- **Landscape and Lobby (portrait) layouts**, chosen automatically from the screen's shape or forced with `?mode=landscape|lobby`; `?rotate=90|270` for a TV mounted on its side.
- **Live updates** over server-sent events: playback start, pause, resume and stop show up within half a second. A 10-second grace period between episodes keeps Intermission from flashing up during autoplay.
- **Intermission** when nothing is playing: the curtain, or "Coming Soon" with recently added titles.
- **One display per viewer or device** with `?user=` and `?device=`. With several people watching, a display stays on the session that started most recently until it stops.
- **TMDB score** from Jellyfin's community rating, with an optional live TMDB lookup (v3 key or v4 read token) and the series score for episodes with few votes.
- **Settings page** in the Jellyfin dashboard covering:
  - an optional display key
  - which users, devices and media types to show
  - ignoring long-paused sessions and hiding user names
  - the year, a progress bar, season posters, and runtime vs. time left
  - bulb speed or bulbs off, the blurred backdrop, the safe-area inset and dimming during Intermission
- Fonts are bundled, so a display needs no internet access. Images are served only for titles currently on a display.

#### Install
Add the plugin repository manifest (`manifest.json` in this repository) under Dashboard → Plugins → Repositories, then install **Marquee** from the catalogue.
