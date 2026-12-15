![Sailwind Radio icon](https://raw.githubusercontent.com/Skeptic043/Sailwind-Radio/main/icon.png)

# Sailwind Radio

Play your own music in Sailwind through a physical radio and speakers with 3D audio.

![](https://raw.githubusercontent.com/Skeptic043/Sailwind-Radio/main/screenshot.jpg)

## Install

### Mod managers

Install Sailwind Radio through [Sailwind Mod Synchronizer](https://github.com/foxyv/SailwindModSynchronizer/releases/latest), r2modman or Thunderstore Mod Manager, then launch Sailwind through your manager. Dependencies are installed automatically.

### Manual installation

1. Install [BepInEx 5](https://github.com/BepInEx/BepInEx/releases) in your Sailwind game folder, following its installation instructions.
2. Download and extract the [Sailwind Radio ZIP](https://github.com/Skeptic043/Sailwind-Radio/releases/latest). Copy its `BepInEx/plugins/SailwindRadio` folder into `BepInEx/plugins` in your Sailwind folder.
3. Launch Sailwind normally.

## Controls

- Use the radio's physical Power, Previous, Pause, Next, Shuffle and Collections buttons to control playback.
- For volume knobs, click on the knob and scroll to adjust it, then click again to release it.
- On the radio, master volume controls all connected outputs, while local volume controls only the radio's built-in speaker.
- Pick up, carry, store and place the radio using Sailwind's normal item controls. Music keeps playing while the radio is carried or in inventory.
- Place a hook somewhere clever and set the radio in a tight corner, or hammer it down if you keep grabbing it off your shelf trying to skip tracks. The Aestrin radio has no handle, so it won't hang from hooks.
- Turning on a second radio turns the one currently playing off. Each keeps its own folder selection, volume, and song position saved.
- Turn a radio off and back on to reload its selected music folders after adding songs.
- With `ShowSongOnHover` turned on, look at a radio to see the song it is playing.

## Configuration

After the first launch, close the game and edit `BepInEx/config/local.sailwind.radio.cfg` in your active game or mod manager profile. With [BepInEx Configuration Manager](https://github.com/BepInEx/BepInEx.ConfigurationManager) installed, the audio and display settings can also be changed in game.

| Section | Setting | Default | What it does |
| --- | --- | --- | --- |
| Music | `MusicFolders` | Blank | Music folders or playlist files (`.m3u`, `.m3u8`, `.pls`) separated by `\|`. |
| Audio | `ContinueWhileSleeping` | `false` | Keep music playing while the player sleeps. |
| Audio | `AppVolumePercent` | `100` | Volume of apps playing through a radio, from 1 to 100%. |
| Audio | `AppBufferSeconds` | `0` | Extra delay in seconds for captured app audio, from 0 to 2.5. Around 1.0 covers typical save pauses cleanly. Pausing the game clears the buffer and unpausing rebuilds it. |
| Audio | `ExcludedApps` | Blank | Applications hidden from the radio app list, separated by `\|`, by executable name or full path. |
| Audio | `RadioFalloff` | `12` | How far the radio's built-in speaker can be heard, from 5 to 50 m. |
| Audio | `SmallSpeakerFalloff` | `15` | How far Small Speakers can be heard, from 5 to 50 m. |
| Audio | `SpeakerFalloff` | `20` | How far Speakers can be heard, from 5 to 50 m. |
| Audio | `WooferFalloff` | `20` | How far Woofers and Turbo Wolfers can be heard, from 5 to 50 m. |
| Display | `MechanismVolume` | `0.2` | Volume of the regional radio display mechanisms, from silent at 0 to full at 1. |
| Display | `ShowSongOnHover` | `false` | Show the current song's title and artist when looking at a radio. |
| Development | `LogDisplayTiming` | `false` | Log regional display frame cost every 10 seconds. |

Example folder setup: `MusicFolders = D:\Music | E:\Sailing Music | E:\Sailing.m3u`. Each folder is one collection, including music within its subfolders. Playlist files (`.m3u`, `.m3u8` and `.pls`) listed directly or placed in the top level of a music folder also appear as collections in playlist order, and can point to local files or direct `http://` and `https://` MP3 or AAC internet radio streams. The radio reads file metadata or live stream info to display title, artist and album tags, and uses the filename when a title tag is missing.

Supported formats:

- MP3, OGG (Vorbis), WAV and FLAC files.
- M4A and AAC files, plus AAC internet radio streams, on Windows. These are currently turned off automatically on Steam Deck and Linux (Proton).

Sample rates up to 192 kHz are supported, and surround files are mixed down to stereo.

## External application audio

A radio can play another app's sound instead of your music files, such as Spotify, a YouTube playlist in your browser or VLC.

1. Open the application you want to hear audio from. In the case of browsers, navigate to the page you wish to hear audio from.
2. In Sailwind, press the radio's Collections button and pick the app under "Or play an application through the radio".
3. Upon selecting the application, the desktop volume will drop to an imperceptible level while the audio begins to play through the speakers.

- Previous, Pause and Next control the app and the radio shows its song when the selected application supports Windows media controls. Spotify, web browsers and most music players are all supported.
- Choose "Back to music" in the Collections menu to return to local music. Turning the radio off or quitting Sailwind restores the application's normal volume.
- If captured app audio pauses or stutters during game saves, raising `AppBufferSeconds` in [BepInEx Configuration Manager](https://github.com/BepInEx/BepInEx.ConfigurationManager) to around `1.0` covers typical save pauses. Pausing the game clears the buffer and unpausing rebuilds it.
- The radio plays everything the application plays. In the case of internet browsers, all tabs will be captured if playing audio.
- If Sailwind crashes while an application is playing through the radio, the application's audio remains low. Starting Sailwind will restore the volume to normal levels. Alternatively, you can adjust the volume back to your preferred level in the Windows Volume Mixer.
- Currently, only Windows 11 is fully supported in application capture, while recent versions of Windows 10 may also work.

## Shop Locations

There are added shop stalls in Gold Rock City, Dragon Cliffs, Fort Aestrin and Chronos. Gold Rock City sells the Al'Ankh set, Dragon Cliffs sells the Emerald set, Fort Aestrin sells the Aestrin set and Chronos sells the original walnut set. GRC's stall is between the shipyard and port office, DC's is near the boxed food seller, FA's is near the Inn and Chronos's is under the empty tent in the main market square.

## Speakers

| Device | Sound | Audible range |
| --- | --- | --- |
| Radio | Small, built-in speaker | 12 m |
| Small Speaker | Compact speaker with its own power and volume | 15 m |
| Speaker | Clearer cabinet with its own power and volume | 20 m |
| Turbo Wolfer | Bass-only cabinet with power and bass level | 20 m |

Speakers connect automatically to an active radio within 50 metres when both are on the same vessel or both are ashore. The Small Speaker can mount on surfaces like a hook does. Each output gets quieter with distance, and cabins/some interiors muffle sound across their boundaries.

Each regional set has the same four device roles and audio behavior. The regional radios use their own mechanical title and artist displays: character drums in Al'Ankh, split flaps in Aestrin and a writing scroll in Emerald.

| Set | Radio | Small Speaker | Speaker | Woofer |
| --- | ---: | ---: | ---: | ---: |
| Walnut | `43040` | `43041` | `43042` | `43043` |
| Al'Ankh | `43044` | `43045` | `43046` | `43047` |
| Aestrin | `43048` | `43049` | `43050` | `43051` |
| Emerald | `43052` | `43053` | `43054` | `43055` |

## Compatibility

Sailwind Radio has no known incompatibilities.

> [!WARNING]
> In order to remove Sailwind Radio from an existing save, install [Save Cleaner](https://github.com/NANDbrew/SaveCleaner) or [Keevi Fixes](https://github.com/KeeviDev/SailwindKeeviFixes) and load your game once Sailwind Radio has been uninstalled.

## Multiplayer Sync API

Multiplayer and co-op mods can integrate with Sailwind Radio through the public, reflection-friendly `SailwindRadio.RadioSync` class (`ApiVersion = 1`) instead of reflecting into Radio's internal classes. It covers device state, guest control and stacking hooks, a host stereo PCM tap across all audio sources, and a guest audio sink and track display setter. See [RadioSync.cs](https://github.com/Skeptic043/Sailwind-Radio/blob/main/src/Sync/RadioSync.cs) for the full contract.

## Licenses and credits

Sailwind Radio includes [NLayer 1.16.0](https://www.nuget.org/packages/NLayer/1.16.0) by Mark Heath, Andrew Ward and contributors under the MIT License. Complete notices are included in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) and the release download.

The source code, documentation, original audio, shaders and walnut device models are available under the MIT License. The twelve Al'Ankh, Aestrin and Emerald device models are licensed under [CC BY-NC 4.0](ASSET_LICENSES.md), which permits sharing and adaptation with attribution for noncommercial use. Commercial use requires separate permission from skeptic043.

## AI Use

AI was used to write all of the code in this project. The original concept, design direction, testing, debugging, and release decisions are my own. If you prefer not to use mods developed with AI assistance, I understand and respect that choice.

## Links

[Report an issue](https://github.com/Skeptic043/Sailwind-Radio/issues) · [Source code](https://github.com/Skeptic043/Sailwind-Radio) · [Release notes](https://github.com/Skeptic043/Sailwind-Radio/blob/main/CHANGELOG.md) · [Build instructions](https://github.com/Skeptic043/Sailwind-Radio/blob/main/BUILDING.md) · [Licenses](https://github.com/Skeptic043/Sailwind-Radio/blob/main/ASSET_LICENSES.md) · [Source attribution and dependencies](https://github.com/Skeptic043/Sailwind-Radio/blob/main/THIRD_PARTY_NOTICES.md) · [Support on Ko-fi](https://ko-fi.com/skeptic043) · skeptic043
