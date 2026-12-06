# Changelog

## 1.7.3

### Changed
- Improved audio muffling around open corners and doorways so sound softens gradually instead of snapping to full cabin muffling
- Improved Al'Ankh radio display readability by changing the color of the letter drums, reducing character count from 20 to 18, and making lettering bolder

### Fixed
- Fixed the top half of the Aestrin radio having no pointer hitbox
- Fixed stacked radios and speakers clipping the front pointer hitbox of wider cabinets underneath them

## 1.7.0

### Added
- Added `SailwindRadio.RadioSync` API (`ApiVersion = 1`) for [multiplayer mods](https://github.com/DiamondMiner99/sailwind-coop) to sync device state, guest controls, stacking, host audio, and track display without needing to reflect into Radio's internals

### Fixed
- Fixed a radio carried by another player in [co-op](https://github.com/DiamondMiner99/sailwind-coop) sometimes sounding as if you were carrying it
- Fixed woofers sounding quieter than before 1.6.1
- Fixed audio muffling triggering too easily
- Fixed regional radio display mechanism sounds remaining audible past the 12 meter radio range
- Reduced rare external app audio hitches while sleeping with `AppBufferSeconds` at 0
- Fixed external apps such as browser videos continuing to play silently while they shouldn't be

### Changed
- Reduced per-frame CPU work and memory allocations during playback, hovering, and shop updates

## 1.6.6

### Fixed
- Fixed external app audio stuttering during frame-rate drops and garbage-collection pauses when `AppBufferSeconds` is low or zero

### Changed
- Reduced main-thread frame time and background process-snapshot allocations during external app playback

## 1.6.4

### Fixed
- Fixed external app audio failing to resume or taking several seconds to return after pausing or unpausing
- Fixed external app audio taking a while to come back after walking out of speaker range and returning
- Fixed rapid repeat game pauses leaving external music apps paused

## 1.6.1

### Added
- Support for `.m3u`, `.m3u8` and `.pls` playlists in `MusicFolders` or in the top level of a music folder, including local track order and direct `http://` and `https://` MP3 and AAC internet radio streams with live track info. Thank you Dumpshock on Discord for the suggestion
- Hide unwanted apps from the radio's app list with `Hide` and restore them under `Show hidden apps`, saved in `ExcludedApps`. Thanks to hydro on Discord for the suggestion
- `AppBufferSeconds` setting to buffer external app audio across game saves. Pausing the game clears the buffer and unpausing rebuilds it. This should remain at 0 unless you have problems with saving causing music stutters
- Items can now be placed on top of flat-topped speakers and woofers

### Fixed
- Fixed local music stuttering when Sailwind saves or sleeps
- Fixed external app audio stuttering during saves
- Prevented already-paused external apps from being unpaused when switching sources or turning a radio off

## 1.5.17

### Fixed
- Fixed long `Music folders` entries causing the music menu to stretch off screen. Thanks to HerpDerp for discovering and reporting the bug

## 1.5.16

### Added
- `App volume` slider in the radio's music menu
- `Music folders` box in the radio's music menu

### Changed
- `App volume` now ranges from 1 to 100%, with 100% matching the old maximum and existing settings converted to the same loudness
- Apps now play at 100% volume by default

### Fixed
- Fixed co-op guests being unable to use radios and speakers bought after their first co-op session
- Fixed a paused radio staying silent after switching to an app that was already playing
- Fixed rapid pause button presses leaving the radio paused while the app kept playing
- Fixed `MusicFolders` edits in the config file being ignored until the game restarted
- Fixed stylized letters in song titles appearing blank instead of as plain letters on radio displays

## 1.5.13

### Changed
- Holding a radio or speaker does a little less work every frame

### Fixed
- Fixed an app sometimes continuing to play when its radio was sold, destroyed or switched right after choosing the app
- Fixed an app staying paused after the game was unpaused if the audio device changed during the pause
- App volume is restored more reliably if Windows audio has a hiccup

## 1.5.11

### Changed

- Radio does much less work every frame, especially while no radio is playing or in earshot
- Removed small stutters from Radio searching the world for cabins and radio stalls
- Radio stalls appear with the rest of the port instead of popping in when you get close, and their stock arrives along with the other shops' stock

## 1.5.8

### Added
- Added a new `AppVolume` setting that multiplies external app audio to allow increasing the volume without fighting volume sliders in other applications (highly recommend [BepInEx Configuration Manager](https://github.com/BepInEx/BepInEx.ConfigurationManager) for adjusting on the fly)

### Changed
- Loud app audio and woofer bass are now smoothly limited at the game's normal max volume instead of clipping if the volume gets too high
- Switching a radio to another app or back to music now pauses the app it was playing if the app supports media controls

## 1.5.7

### Changed
- An app playing through a radio now pauses when that radio is sold, destroyed or the game closes

### Fixed
- Apps such as Spotify no longer pause when islands load while sailing
- Speakers no longer echo their radio when playing an app

## 1.5.5

### Added
- Radios can play another app, such as Spotify or a YouTube playlist in your browser, chooseable from the Radio's collection menu. The radio's buttons control the app and its display shows what's playing. Note: The shuffle button only functions when playing local audio files

### Fixed
- Speaker stacks (should) no longer go flying when they tip over an edge
- Crates holding a radio or speaker no longer occasionally fly away when opened
- The Al'Ankh woofer's power button now works when it is stacked with a speaker

## 1.4.0

### Added
- You can now snap large speaker and woofers together to stack them, up to 6 pieces high. Radio's can be stacked at the top as well but cannot have speakers stacked on them
- Speakers and Woofers can be collected and moved using the cargo system, free of charge
- Added `RadioFalloff`, `SmallSpeakerFalloff`, `SpeakerFalloff` and `WooferFalloff` settings for how far each output can be heard
- Added a `ShowSongOnHover` setting that shows the song a radio is playing in hover text. Defaults to off

### Changed
- Brightened up regional displays for better readability in the dark
- Made the Al'Ankh large speaker a bit bigger

### Fixed
- Radios and speakers on your boat stay audible in the boat camera
- The regional Speakers and Woofers colliders match their models better

## 1.3.0

### Added

- Added 12 new device models, 4 per region: a radio, small speaker, large speaker and woofer, 1 each for Al'Ankh, Aestrin and Emerald
- Added mechanical title and artist displays to the regional radios. Al'Ankh uses character drums, Aestrin uses split flaps and Emerald uses a writing scroll
- Added original mechanism sounds for each regional display. Their volume can be adjusted with `MechanismVolume` in the config
- Added a Radio merchant at Chronos that sells the original walnut devices
- Regional devices use item IDs `43044` through `43055`

### Changed

- Gold Rock City now sells the Al'Ankh set, Dragon Cliffs sells the Emerald set and Fort Aestrin sells the Aestrin set
- Reworked and simplified much of the mod's internal code so it is easier to read and maintain

## 1.2.3

### Fixed

- A Radio or Small Speaker kept in your inventory no longer counts as part of your boat. With [Furniture Fix](https://github.com/NANDbrew/FurnitureFix) installed, a Small Speaker could get stuck in an inventory slot after loading a save and boarding a boat. With [Deft Hands](https://github.com/KeeviDev/SailwindDeftHands) also installed, this logged an error

## 1.2.2

### Changed

- Radio now lets Sailwind assign purchased-item identities and complete registration before attaching Radio settings. Existing item IDs, settings and save data are unchanged

## 1.2.1

### Fixed

- Radios and speakers now use the game's normal purchase flow. This fixes Radio/Speaker controls not working when purchased with the [Economy Overhaul](https://github.com/DogEggz01/EconomyOverhaul) mod enabled

## 1.2.0

### Added

- FLAC playback
- M4A and AAC playback. These formats are turned off automatically on Steam Deck and Linux (Proton)

### Changed

- Every format now streams from disk
- WAV files support more variants, including 24-bit and 32-bit float
- Files the radio cannot play are skipped with a log line naming the file
- Removed routine shop and save-loading warnings from the log
- The pause button no longer turns a radio on from an off state
- The startup log line now reports how many music folders are configured, and only asks you to set MusicFolders when none are already set

### Fixed

- OGG tracks no longer freeze the game for about half a second when they start or are prepared as the next track
- Long OGG files can now play
- Starting any track should no longer cause a small frame hitch, and very long MP3s start almost immediately
- WAV files longer than about 12 minutes now play instead of failing to decode
- 1.1 accidentally removed the ability for the radio to hang on hooks, which has now been restored
- A valid long track is no longer skipped as broken when selected while the radio is still preparing it
- An error in one radio no longer stops the whole mod. The radio skips to its next track, and turns itself off if it keeps failing

## 1.1.0

### Changed

- Radio, Small Speaker, Speaker and Turbo Wolfer now have separate item IDs (`43040`–`43043`) and can be spawned through Sailwind's normal item system
- Devices from older saves migrate from the old donor item to their new item IDs while keeping their saved settings and playback state

## 1.0.2

### Changed

- Slightly increased the Gold Rock City radio merchant's sell range to reach farther across the stall

### Fixed

- Radio and speaker controls now work with [Dizzy Fixes](https://github.com/foxyv/dizzy_sailwind_fixes) when `PreferSittingItemLook` is enabled

## 1.0.1

### Changed

- Replaced the Thunderstore icon with a simpler speaker design

### Fixed

- Trying to drop a held item near a radio or speaker no longer activates its controls

## 1.0.0

Play your own music in Sailwind through a portable radio and three matching speakers.

### Added

- Play MP3, OGG and WAV files from your configured music folders. Each folder and its subfolders form a collection you can select on the radio
- Use the radio's physical controls for power, pause, track skipping, shuffle, collections and volume. Its display shows the current track's title, artist and album when that information is available
- Connect a Small Speaker, Speaker or Turbo Wolfer to the active radio automatically when both are on the same vessel or both are ashore and within 50 metres. Each speaker has its own power and level control
- Buy radios and speakers from dedicated merchants in Gold Rock City, Dragon Cliffs and Fort Aestrin using each capital's local currency
- Carry or store a playing radio, place it on a hook, or secure it with a hammer. Radio settings and playback position are saved with the item

### Configuration

- Set `MusicFolders` in `BepInEx/config/local.sailwind.radio.cfg` to the folders containing your music. Separate multiple paths with `|`
- `ContinueWhileSleeping` is off by default and can be enabled in the same config file
