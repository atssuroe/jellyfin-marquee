# Third-party notices

The display page bundles these fonts inside the plugin DLL (so it works on a LAN with no internet). All are under the
SIL Open Font License 1.1; the full licence texts are in `licenses/`. Files were taken from the Fontsource 5.3.1
packages (latin subset, WOFF2).

| Font | Used for | Licence |
| --- | --- | --- |
| Limelight (Sorkin Type Co) | "NOW SHOWING" header | [OFL-Limelight.txt](licenses/OFL-Limelight.txt) |
| Playfair Display 700, 400 italic (The Playfair Display Project Authors) | Titles, episode lines | [OFL-PlayfairDisplay.txt](licenses/OFL-PlayfairDisplay.txt) |
| Oswald 400, 500 (The Oswald Project Authors) | Chips, footer | [OFL-Oswald.txt](licenses/OFL-Oswald.txt) |

The plugin compiles against `Jellyfin.Controller` and `Jellyfin.Model` (GPL-3.0), which the Jellyfin server supplies
at runtime; they are not redistributed.
