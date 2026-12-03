# Design notes

Why the larger features work the way they do. The README says what they do; this is the
reasoning behind them, the classes involved and the limits that were accepted, kept for
whoever changes them later. Ordered by the version they shipped in.

## Track history (1.10.0, named play history until 1.24)

A rolling 12-hour history of everything every favorite played, as a third tab next to Stations
and Favorite tracks, with the title tidied up (`TrackTitle`) and a heart per entry.

It is deliberately a list of titles, not of audio. `PlayHistory` stores what the streams
announced, which costs nothing beyond what the relay already reads, so the time-shift buffer
brings its own audio; the two are not the same feature at different resolutions.

## Lock screen, media keys and global hotkeys (1.11.0)

`Shell/SystemMediaControls` owns one `SystemMediaTransportControls` for the app and feeds it from
what the window shows: the station, the song and the station logo in the volume flyout and on the
lock screen, with play, pause, next and previous, which is also what the media keys of a keyboard
or a headset press. Next and previous walk the favorites (`Core/Playback/FavoriteRing`), so the
media keys zap. The per-player overlay stays off in `StationStream`, because twenty players would
each claim the card.

A WinUI 3 desktop app has no view to ask, so the controls are obtained for the window handle
through `ISystemMediaTransportControlsInterop`; .NET does not marshal an IInspectable interface,
so its one method is called through the vtable.

`Shell/GlobalHotkeys` claims `Ctrl+Alt+P`, `Ctrl+Alt+M`, `Ctrl+Alt+Right` and `Ctrl+Alt+Left`
with `RegisterHotKey` and watches for WM_HOTKEY by chaining the window procedure. They are on
`Ctrl+Alt` rather than on the `Ctrl+Space` and `Ctrl+M` of the window, because claiming those
system wide would take them away from every other app. A combination another app already holds is
named in the settings instead of failing, and the whole set can be switched off there. The two
zap shortcuts also bring the window up, restoring it when minimized, so you see where the zap
landed; they do this without activating it (a moment of topmost via `SetWindowPos`), so the keyboard
stays in the app you pressed them in.

## Loudness normalization across stations (1.12.0)

`Core/Audio/Loudness` measures how loud audio is the EBU R128 / ITU-R BS.1770 way: the samples are
K-weighted (the high shelf of the head and the RLB high pass) and the mean square of overlapping
400 ms blocks is averaged, leaving the blocks below -70 LUFS out. It runs on the PCM
`SoundClassifier` already decodes for YAMNet, so it costs nothing but the arithmetic, and only on
the windows YAMNet calls music: what a station does to its music is what makes it louder than the
next one, while ads and presenters are mixed at a level of their own.

`Core/Audio/StationLoudness` turns those windows into one number per station. A histogram rather
than a list, because a favorite streams for hours, and gated as BS.1770 prescribes, so a quiet
intro does not drag the level down. After about a minute of music (12 windows) it gives a gain
towards -14 LUFS, the level streaming services normalize to, clamped to -12..+6 dB.

`StationStream` owns the estimate, so it survives a reconnect, and applies `volume * gain` to its
own player; `RadioEngine` keeps the loudness measured in an earlier run, which `AppSettings` stores
per station so the correction is there from the first second of the next run. The settings show
the measurement per favorite with a button to measure again (`StationStream.Remeasure` starts a
fresh histogram and keeps the old correction until it has a new estimate), and a switch for the
whole thing.

The one real limit is that `MediaPlayer.Volume` stops at 1, so a station that needs a boost cannot
get one with the volume slider at the top.

## The song clock (1.14.0)

The unmarked ad break detection described in the README used to time a song from the moment its
title came in: `StationStream.WatchSongEndAsync` took `DateTime.UtcNow` there and set
`_songEndTimer` to `title arrival + length + SongOverrun`, 30 seconds. That assumes the title and
the song start together, and plenty of stations do not work that way. Their playout system
announces the next item while the current one is still fading, or over the jingle in between, so
the title runs 10 to 20 seconds ahead of the audio. The clock then started too early and the 30
seconds of slack quietly shrank to 10: the song was marked overdue while it was still playing, and
the first presenter or station ident after it was enough for `UnmarkedAdBreak` to call a break
that was not one.

`Core/Audio/SongClock` anchors the clock to the audio instead. A title starts the clock but not
the timer; the first two windows of music in a row after it (about 10 seconds, because one window
alone is noise) say where the song really began, and the clock is set back to the start of that
run. A title that arrives late, while the song is already playing, cannot move the song forward,
so the clock never starts later than the title. Streams that are not classified at all (HLS, which
skips the relay) and streams where 45 seconds pass without either music or speech - a quiet or
instrumental intro - fall back to timing from the title as they did before, nudged by the 5-second
watchdog rather than by a window.

With the clock on the song itself, `Overrun` means what it says again and came down from 30 to 20
seconds, which makes the real breaks show up sooner too. Two smaller holes went with it: a station
that replaces the song title with its own name or the name of the program between the song and the
ads no longer resets the clock (only a title shaped like "Artist - Title" is a new song), and only
such a title counts as evidence of a song in `Channel.StateOf`, so a station name during a break is
no longer mistaken for music.

## Links out to Spotify and YouTube (1.15.0)

A favorite track could only be copied as text. A find button now sits next to the song that is
playing, in both windows, and next to every favorite track and every entry in the track history,
with Spotify and YouTube behind it. Apple Music was deliberately left out: two services cover where
the songs actually go, and each extra one is another row in a menu that has to stay a glance.

`Core/Models/TrackLinks` builds the links and is the whole of the logic: the words of the title
with the separator dropped, escaped into `spotify:search:`, `open.spotify.com/search/` or
`youtube.com/results`. A stream title is not a track id, so the link searches rather than opens the
song, which has the pleasant side effect of covering the stations that send "Title - Artist"
instead of "Artist - Title", because a search does not care about the order. `MainWindow` asks
`Launcher.QueryUriSupportAsync` whether `spotify:` has a handler before using it, so Spotify opens
in its app when it is installed and in its web player when it is not, without Windows offering to
go looking for one in the Store.

The iTunes Search API that `TrackDurations` already calls could pin the exact track rather than a
search, and would give an Apple Music link for free, but it costs a lookup per click and misses
often enough that a search is the better answer for a radio title.

## Start with Windows (1.17.0)

The app is meant to be on all day, and a radio you have to remember to open is a radio you forget,
so a switch at the top of the settings lets Windows start it when the user signs in.

The app is unpackaged (`WindowsPackageType` is `None`), so there is no `StartupTask` manifest
extension to declare. `Shell/StartupRegistration` writes a `ZapperRadio` value under
`HKCU\Software\Microsoft\Windows\CurrentVersion\Run` naming the running executable. The app writes
and removes it itself rather than leaving it to the installer, because it is a preference and not
part of being installed, and it is per user, so it needs no admin rights and does not turn itself
on for everyone on the machine.

The registry is the source of truth: the switch reads the key back at start rather than trusting a
setting, because the Startup Apps page of Windows can switch the entry off behind the app's back,
and a switch that says "on" while Windows disagrees is worse than no switch.
`DisableForThisInstall` removes the entry on uninstall, but only when it starts the copy that is
being removed, so it never breaks the entry of another install, such as an old MSI next to it.

## More languages (1.18.0)

The station list is worldwide and most of its listeners do not read English, so the player speaks
the language Windows is set to. There are ten: English, Chinese (simplified), Spanish, Portuguese
(Brazil), French, German, Japanese, Ukrainian, Italian and Dutch: mostly the widest-spoken
languages of the Windows desktop, with Dutch and Ukrainian chosen by request. Hindi and Bengali are
spoken by more people but come after these, and Arabic and Urdu would first need the layout checked
right to left. Adding a language is a folder of texts and a line in a list.

`Strings\<language>\Resources.resw` holds every text. The XAML gets its texts through an `x:Uid` on
each element, so `MainWindow.xaml` has no English left in it, and the texts built in code
(`StatusTexts`, `SongTexts`, `LoudnessTexts`, the jump list, the error messages) go through
`Localizer.Get` and `Localizer.Format`, one place that wraps the `ResourceLoader`. `Localizer.Use`
runs first thing in the `MainViewModel` constructor, before the window is built from its XAML,
because that is when the `x:Uid`s are looked up. It takes the language from `AppSettings.Language`
and otherwise from the first language in the Windows list that the app has, with `nl-BE` and
`pt-PT` falling under Dutch and Portuguese and traditional Chinese falling through to the next
language rather than being shown in the wrong script.

The language is chosen once and stays for the run. A window built from XAML and its bindings is not
redrawn in another language, so the language box in the settings only says "restart to switch".
That is also what made the two hard parts of the plan cheap: `MainViewModel.AllCountries` is an
instance property set from the language at the start, and it is stored in the settings as `null`
and never as text, so a country choice survives switching languages without needing a sentinel of
its own. The dates and numbers, which were pinned to `en-US`, follow the language: `Localizer.Use`
sets the current culture, and `FavoriteTrack`, `PlayedTrack` and the catalog line only ask for the
short date and the clock. `Localizer.Use` also sets the culture of the threads that come later,
which keeps the number formats of one window consistent.

Two things were left out. The installer stayed English: at the time it was a WiX MSI, which is
built per culture, and the release workflow publishes one file per architecture under a name the
README links to, so translating it meant either an installer per language or the language
transforms an MSI can carry, and neither was worth it for the handful of dialogs before the app is
running. And the country and genre names come from the station list in English and stay that way;
translating them is on the roadmap.

## Updates with Velopack (1.19.0)

`release.yml` runs `vpk pack` per architecture through `build-installer.ps1`, on the channels
`win-x64` and `win-arm64`, after a `vpk download github` so the delta package can be made against
the previous release. The release gets the two Setup files under fixed names for the README links,
this version's packages, and the releases feeds, and `Updates/AppUpdater` reads those feeds from
the GitHub releases, so an update is nothing more than a new release. The WiX MSI is gone.

The app is installed per user in `%LOCALAPPDATA%\ZapperRadioApp`, apart from the settings in
`%LOCALAPPDATA%\ZapperRadio`, because uninstalling deletes the whole install folder and the
favorites should survive it.

Velopack swaps in a new version by renaming `current` to a temp folder, renaming the new version
to `current`, and deleting the temp folder. Windows follows the rename, so a taskbar pin on
`current\ZapperRadio.exe` ended up pointing into the deleted folder and was dropped after every
update. `Shell/StableShortcuts` therefore points the Start menu shortcut, which a pin is made from,
and any pinned copy of it at Velopack's launcher `ZapperRadioApp\ZapperRadio.exe`. The launcher is
overwritten in place and never moves. It does this on install, on update and at every start.
Velopack itself only retargets a shortcut whose target is missing, so the new target stays, but
every update points the icon back at the app.

The price is the people who still have the MSI (up to 1.18): it installs for all users and has no
update check, so they only learn about the change from the README and the website, and have to
uninstall it by hand once. There is no migration step, and the app cannot see the old install from
the new one.

## Search ranking

`StationFilter.Relevance` scores every match, lower being better: 0 when the query is the station's
whole name (ignoring spaces and dashes, so `qmusic` is "Q-Music"), and otherwise 1 plus, per term,
where it was found: the start of the name, the start of a word in it, the middle of it, the tags,
the country, or only with a typo. Summing rather than taking the worst term keeps "Radio 538
Non-stop" above "Hitradio 538" for `radio 538`. The results sort on that score, then on whether the
station is down, then on the radio-browser popularity, then on the name.

The rb2rs list has no health data and does not filter on it: about one in ten of its stream URLs
failed radio-browser's last check. `StationHealth` fetches radio-browser's `json/stations/broken`,
which lists exactly those stations with the moment each last worked (6,700 stations, 7.6 MB of JSON
that cannot be trimmed to fewer fields), once a day, and keeps only the URLs and dates. A station that
is down is demoted, not hidden: a failed check can be an outage of an hour, and a name typed in full
should still find it, which is why being down counts after the match score and not before it. Its row
says since when it is down, so it is not mistaken for a station that is merely quiet. Taking the whole
station list from radio-browser instead would have given the same answer, at roughly ten times the
download.

With no country picked, the popularity comes from radio-browser's worldwide top 1,000, fetched and
cached like the per-country lists, so "All countries" opens on the stations people actually play
instead of whatever sorts first by name. Ranking by the tags of your favorites was considered for the
same empty list and left out: 36% of the stations in the rb2rs list have no tags at all, so it would
push down many of the stations worth finding.

## Time-shift buffer (1.20.0)

The weak spot of zapping was where it lands: on a favorite that plays a song, but on average about 90
seconds into it. And the classifier heard a break on the live stream, so the first second or two of it
always slipped through before the zap. Keeping the last minutes of every favorite fixes both. A zap
starts the song on the other station from its beginning, and a break on the station being played from
its buffer is known before it is heard, so the zap is cut at its boundary.

`Core/Streaming/TimeShiftBuffer` keeps the compressed bytes `IcyProxy` relays, not decoded PCM, which
would be ten times larger (5 minutes of 44.1 kHz stereo for 20 favorites is about 1 GB; of 128 kbit/s
MP3 it is 96 MB). It is sized in time, from the `icy-br` header, so a 320 kbit/s station keeps as many
minutes as a 128 kbit/s one, and a station that announces no bitrate is sized for 320. The ring is
allocated once, when the stream first connects, and reused across reconnects, because every array over
85 KB lands on the Large Object Heap. Positions count every byte ever appended, and a mark every 200 ms
ties them to the time the audio came in, which is how "the song that began at 12:03:10" is found back.
The length is a setting (off, 2, 5 or 10 minutes, default 5); 30 to 60 seconds would cover only a third
of the landings, and the settings show what the chosen length takes for the favorites.

Playing it back reuses the relay: `IcyProxy.RegisterReplay` serves a buffer from a position on another
local URL, and keeps following the live edge as the station's audio comes in, so the player reads at its
own pace and stays as far behind as where it started. `RadioEngine` has one extra `MediaPlayer` for this,
for whichever station is being listened to. The station's own player stays muted and keeps streaming
meanwhile, because it is what keeps the titles, the classifier and the reconnects going. A station
closer to its song start than 3 seconds, or whose song began before the buffer reaches back, plays live
as before, from its own player, so a zap there is still instant. `RadioEngine.Delay` goes by how far
the replay's player got into the audio, so the seconds it spends opening or buffering show up as delay
rather than being lost (see the reconnects below for why it is not the time it has been playing).

Only the zapper starts a station at the beginning of its song. A station picked by hand, with a click,
a shortcut, a media key or the jump list, plays live, even when its buffer holds the start of the song:
picking a station means wanting what is on right now, and hearing a song you just clicked away from
start over would be the surprise. So `MainViewModel.Play` calls `RadioEngine.Play` without a moment,
and only `ZapOnAdBreak` passes one.

The harder half is judging a station that is played behind its broadcast. Each `StationStream` records
a `Core/Playback/StreamTimeline` of `StreamMoment`s (the title, the ad flags, the sound, the channel
state) on every change, and `RadioEngine.HeardOf` returns the moment being heard rather than the live
one. The zapper judges the station being listened to by that moment, looking 500 ms ahead
(`MainViewModel.ZapLead`), and the other favorites by their live state, because a zap to one of them
starts at the beginning of the song it plays now. A one-shot timer in `MainViewModel` fires when the
replay reaches the next moment of the timeline, which is when the zap happens, and the now-playing bar,
the heart and the media card follow the same moment, so they name the song that is heard, not the one
the station has already moved on to.

Two kinds of moments are dated back when they are recorded. A break that only the sound gives away
begins where the talking did (`SoundHistory.SpeechStretch`: back from the newest speech window,
through speech and unclear windows, up to the first window of music), because the classifier needs a
window or two to be sure of it. Within the first window of talking it starts where the talking does
(`SoundHistory.SpeechFrom`), found from YAMNet's own frames of about half a second: the window is split
where the frames before lean most to music and the frames after most to speech. Dating the break to
the start of that window cut off on average two and a half seconds of the song before it, and up to
five. A new song begins where the song clock says it did, less a 2-second
pre-roll (`StreamTimeline.SongPreRoll`), which is exactly where a zap to it lands. Without that, the
seconds before the music was confirmed would still read as the talk before it, and the zapper would zap
straight away again from the station it just landed on. A song is never dated back into a break the
station marked, which really did come before it. Ad markers in the titles are not dated back: they come
in with the audio they belong to.

The delay does not add up. It is at most the length of the song a zap landed in (never more than the
buffer), every zap sets it anew rather than adding to it, and zapping back to the station after its
break lands on its new song, which began only moments ago. What suffers is truly live content, such as
the news on the hour, which is what the zapper leaves anyway, and **Go live** covers the times someone
wants it. Replaying what you just missed by hand, and recording a song from the buffer, were left out
deliberately: they hang next to the zapper instead of making it better.

What was accepted: the mark of a position is the time it came in, so the burst of audio a server sends
on connect is dated a few seconds too late. That only moves where a zap lands by seconds. A reconnect in
the middle of a replay was accepted too at first, but it did more than that; see below.

## Zap rules and the Zapper tab

The zapper got its own tab, after Stations, with the Z-bolt of the app icon on it. It holds the switch
that is also above the favorites, and the three rules below. They are on a tab rather than in the
settings dialog because they are what the app is about, and the per-favorite choice needs room for a
list.

**Zap to.** Each favorite can be left out as a place to zap to (`AppSettings.NeverZapTo`, fed to
`AdBreakZapper.NeverZapTo`). A news station is no place to wait for the music. It is only left out as a
landing spot: a break on it is still zapped away from, and when the zapping started there, it is still
returned to, because you picked it. The list is rebuilt from the favorites on every save, so a station
that stops being a favorite does not linger in it.

**Home station.** One favorite can be the home station (`AppSettings.HomeStation`, fed to
`AdBreakZapper.HomeStation`): the one you want to hear whenever it is not in a break. It breaks the rule
that a zap back waits for the song elsewhere to end, because for a home station "back as soon as the
ads are over" is the point; it is not limited by `MaxAdBreak` either. A break anywhere lands on it first
when it plays a song, even when it is left out of Zap to (checking Home checks Zap to, and unchecking
Zap to unchecks Home). A station you pick yourself is still respected: picking another one suspends the
pull of home until the zapper has to leave that station for a break. It is a check box per row rather
than a radio button so it can be unchecked to have none; checking one unchecks the others.

**After a break.** By default the zapper returns to the station it came from once that plays a song
again and the station it landed on reaches its own break. `AdBreakZapper.ReturnAfterBreak` switched off
simply never remembers where it came from: the station it landed on stays on, and its own break is zapped
away from like any other, which may well be back to the first one. Turning the rule off in the middle
of a break forgets the way back at once, so there is no return later that nobody asked for.

**Crossfade.** A zap fades over 400 ms (`RadioEngine.CrossfadeLength`) on an equal-power curve instead
of cutting. The fade out has to end at the break, not start there, or the ad leaks back in, so the zapper
looks 500 ms ahead (`MainViewModel.ZapLead`, which is kept longer than the fade for that reason). Only a
station played from its buffer fades out; a station heard live, from its own player, is cut off at the
break, and only the station zapped to fades in. In practice most zaps fade both ways, because a zap
usually lands at the start of a song, from the buffer, and the zap back leaves from there.

Both sides of a fade can be replays: the zap back from a station played from its buffer usually lands on
the other station's buffer too. `RadioEngine` therefore keeps a second replay player. `FadeOutReplay`
hands the running replay (player, source and relay URL) over to play out, and the next replay takes the
spare player. Once the fade is over, the relay URL is unregistered and the player becomes the spare
again. A station that was not a favorite keeps its stream until it has played out. A replay that fades
in starts its fade when it actually plays, not when it is opened, so the time it spends connecting does
not eat the fade. The station's own player fades through `StationStream.Fade`, which multiplies into
the volume the loudness correction sets. Anything else that changes what is heard (a pick by hand,
stopping, the favorites or the buffer length changing) finishes a fade that is still going on at once.
Picks by hand never fade: they are meant to be instant.

**Zap to the start of the song.** The time-shift buffer used to be a length in the settings dialog, with
"off" as one of the lengths. It is now a switch on the Zapper tab (`AppSettings.ZapToSongStart`) with the
length beside it, because it is really a choice about how a zap lands, and because its cost should be
seen where the choice is made. The tab always says what the buffers take for the favorites, from the
bitrate each station announced, and when the switch is off, what they would take if it were on. Off sets
`RadioEngine.TimeShift` to zero, which replaces every ring with an empty one, so the memory is freed at
once rather than at the next start. Settings files from before stored 0 minutes for off;
`AppSettings.Upgrade` turns that into the switch and gives it the default length of 5 minutes for when it
is switched on again.

## What a station's own player is behind

The timeline of a station is dated by when its audio came in at the relay, but the station's own
`MediaPlayer` plays that audio well after that. Most servers send a burst of the last seconds on connect,
and the player keeps it queued ahead of what it plays, for as long as the connection lasts; whatever piles
up while it buffers is added to it. Measured on Dutch stations, that was about 10 seconds for the Qmusic
and Joe AAC streams, 22 for 3FM and 30 for 100% NL, and it stays the same for the whole connection. The
icons, the now-playing bar and the zapper went by the live timeline, so on a station heard live they ran
that far ahead of the audio, and the zapper left songs early: it zapped on a break the listener was still
seconds away from.

`StationStream.HeardAt` is the moment the own player plays now: the time the relay last passed audio on,
less what the player has queued. What is queued is the playing time of the audio passed on in this
connection less `MediaPlaybackSession.Position`, which starts at zero with every connection just like the
count. The playing time comes from `Core/Streaming/AudioDuration`, which reads the frame headers of MP3
and ADTS AAC as the bytes pass. A bitrate would not do: the count runs for hours, a stream rarely comes to
exactly the rate it announces, and ADTS headers alone add 2% to it. Until two frames in a row are found,
as in a connection that starts halfway into a frame, the bytes are kept and searched, so a sync word in
the audio data cannot make it skip real frames. A stream that is not relayed (HLS), or in a format whose
frames are not counted, is taken to play at the moment the audio comes in, as before.

`RadioEngine.HeardOf` and `HeardAt` use it for every station that is not played from its buffer, so a
favorite's row, the now-playing bar and the zapper follow what its player plays. The station stream
raises `HeardChanged` when its player reaches the next moment of the timeline, and the zapper's own timer
looks 500 ms ahead of the station being listened to, live or not, so a break is now known before it is
heard on a live station too, and the zap is cut where it begins. Two other rules follow from it.
`RadioEngine.FindPosition` plays a zap live only when the own player is less than 3 seconds past the
song start, and from the buffer when it has not reached the song start yet: live, the end of the break
before it would be heard first. And the zapper does not land on a favorite whose own player still plays
its break (`MainViewModel.LandingChannelOf`), because without a buffer to start the song from, the zap
would land in that break and zap straight on.

## Demo mode for the Store screenshots (1.31.0)

The Store screenshots showed real station logos, which are the broadcasters' trademarks, used there to
promote the app. `ZapperRadio.exe --demo` shows the real window with made-up stations instead, so the
screenshots still show the app itself, as the Store requires. The alternative, drawing the screenshots,
would drift away from the app with every change of the layout.

The demo does not fake the engine. `DemoMode` writes a settings file and a history into a folder of its
own (`%TEMP%\ZapperRadio-demo`, emptied on every start), so the favorites, favorite tracks and history
reach the window through the same code as always, and the real ones are never touched. What the engine
would report is then set on the favorites directly (`MainViewModel.Demo.cs`): the row states, the station
being listened to, and the loudness measurements. The engine gets no favorites, so nothing streams, and
the few places that asked the engine what is being listened to ask `ListeningTo` instead. The demo is a
separate app instance and leaves the jump list, the startup setting and the update checks alone, so it can
run next to ZapperRadio without changing anything of it.

It starts in the state worth showing: the zapper has just left an ad break for a song on another
favorite, played from its buffer, next to a favorite in an assumed ad break and a talk station that is
never zapped to. `--demo=<language>` shows it in another language, for screenshots per Store listing.

## Our own station list (1.31.0)

The station list came from rb2rs, a hobby server that republished radio-browser.info's stations as a
file a day, over plain `http`, with no terms and no contact. Every new user depended on it staying up,
and anyone on the same network could have changed the list on its way in. The list is now built from
radio-browser.info itself, once a day, by the Website workflow, and served over `https` from
zapperradio.com/stations with the website (GitHub Pages compresses it, to about a quarter of its 6 MB).

It is the same format as before, so `RsdParser` reads both and a list from rb2rs left in the cache still
works offline until the first new one replaces it. The name ends in `.txt` rather than `.rsd` so GitHub
Pages serves it as text, which it compresses; it is found through an `index.html` next to it, the way the
app found the newest file in rb2rs's directory listing. The stream URL stays the identity of a station:
it is radio-browser's `url` field, as in rb2rs, so favorites, the popularity ranking and the health data
keep matching.

Building the list somewhere else than on every PC is the point: `StationListBuilder` is where cleaning up
belongs. It leaves out stations that have not worked for 30 days (a shorter outage stays, and the app
marks it as down, see the search ranking above), keeps one station per stream (rb2rs listed 51,700
lines for 47,400 streams), and tidies names and tags. The API answers only a thousand stations without a
limit and refuses to send all of them at once, so they are read in pages of 10,000 in the order of their
ids. A list of fewer than 20,000 stations is taken as a partial answer and not published; then, as when
radio-browser cannot be reached, the workflow publishes the list that is online again, because a deploy
replaces the whole site.

Every release carries the list of the day it was built, fetched from the site by
`scripts/fetch-station-list.ps1` just before the build, not generated again, so the packages have the same list as
the site. `StationDirectory` treats that folder as a second cache: offline it takes whichever list is newest, the
one it came with or the one it downloaded, and online it copies the bundled list instead of downloading it while
that is still the newest. A fresh install needs no network for its stations, and a lost site is never an empty
station list, at the cost of about 6 MB in the package (less in the installer, which compresses it).

## Playback that holds up over a day of listening (1.31.1)

The app is meant to run all day, and several things only showed after hours of it.

**Handles.** Media Foundation leaks four event handles every time it opens MP3, which the sound classifier
did for every 5-second window of every MP3 favorite: after two hours of fifteen favorites the process held
67,000 of them, growing by 480 a minute. `SoundClassifier` now decodes MP3 frame by frame with the MP3
decoder of Windows (NAudio's `Mp3FileReaderBase` with `DmoMp3FrameDecompressor`), which gives the same samples
and leaks nothing, and leaves AAC to Media Foundation, which does not leak. A window starts wherever the last
one ended, usually halfway into a frame; it is now cut to its first whole frame (`AudioDuration.FindFrames`),
because Media Foundation failed to open about one AAC window in five that did not start on one, and the
classifier lost those windows without a word.

**Reconnects.** A server starts a connection with the last 10 to 30 seconds of the station, and the
time-shift buffer appended that burst behind what it already held. A replay that crossed a reconnect heard
those seconds twice, and from there on played the station that much later than the times in the buffer
said, so the zapper judged a moment up to half a minute ahead of what was heard and zapped that much too
early. `TimeShiftBuffer.Connect` now has the new connection join the audio before it: the start of what it
sends is looked for in the last minute of the buffer, followed for as long as the two are the same, and left
out once it runs past the end. Some servers first repeat the burst of the previous connect and only then
send the last seconds, so a stretch that parts before the end is looked for again. A connection that never
gets past the end is taken as it came, because some stations start every connection with the same pre-roll
ad, and its title would otherwise fall on the station's music; the same goes for one that has not got there
after 3 seconds, so a replay close to the live edge is not held still. Of fifteen Dutch stations, eight
join byte for byte; the StreamTheWorld stations send every connection from another server, with other
bytes, and keep the old behaviour. Qmusic announces 95 or 96 kbit/s depending on the connection, which
used to throw the whole buffer away on every reconnect; only a size a quarter off is reallocated now.

**Where a replay is.** `RadioEngine.Delay` used to add up the time the replay had been playing, which assumes
the audio came in at the pace it plays. Every mark of the buffer now also holds the playing time of the
audio before it, counted from the frames as they come in (`TimeShiftBuffer.AudioAt` and `TimeOfAudio`), and
the delay is where the replay's player is in that count, dated by when that audio came in. That stays right
across a reconnect the buffer could not join, and across whatever else makes a station send its audio
unevenly. A format whose frames are not counted is still timed by how long the replay has played.

What was looked at and left alone: every player's HTTP source keeps what it downloaded in a file in the
`INetCache`, about a gigabyte an hour for fifteen favorites, deleted when the player closes the stream. A
player fed at 400 times real time played on without a hitch past 4 GB; Windows stops growing the file at
about 2.6 GB and carries on from there. It costs disk writes, not playback, and a player the app does not
close (when it is ended from the Task Manager, say) leaves its file behind.

**A replay close to the live edge.** A zap back to a station whose song just began lands a few seconds from
the live edge, because the song started only moments ago. The station sends its audio in chunks up to two
seconds apart, and a player that close runs dry between them: measured on the relay with the station's own
chunks, a replay 1 to 5 seconds from the edge fell silent for about a second 6 to 10 times in 4 minutes,
mostly in the first minute; 10 seconds from the edge, hardly ever. `IcyProxy.ReplayAsync` now sends nothing
until the buffer reaches `RadioEngine.ReplayLead` (8 seconds) past where the replay starts
(`TimeShiftBuffer.AheadOf`). Such a zap waits a few seconds before the song begins, which is a pause between
two items instead of dropouts in the song; a zap into a song that has been playing for a while has its lead
at once and starts as before.

**Where the zapper cuts.** Replaying 75 minutes of all fifteen favorites through the same windows, `SoundHistory`
and `StreamTimeline` dating, and comparing with YAMNet's own half-second frames over the whole recording:
of 137 breaks heard as speech, 90% were cut within half a second of where the talking began, 3 cut 2 seconds
or more into the music before it, and 34 a little after the talking began. The dating back is not what made
zaps early; the replay running ahead after a reconnect was. About 6 of the 137 were singing that YAMNet took
for talking, with the song going on after it; YAMNet's own Singing and Rapping classes stay near zero on those,
so they cannot tell them apart. The ad markers of the AdsWizz stations come in with the ad itself, which the
server splices into the stream at the marker, so they are not early either.

## The break clock (1.32.0)

Most stations run to a fixed clock: the news on the hour, the ads in set slots before it and around half past.
The zapper used to land on the highest favorite playing a song, even one about to reach exactly such a slot, and
was zapped on again before the song it landed in was over.

`Core/Playback/BreakClock` keeps, per favorite, sixty buckets, one per minute of the hour: how long the station
was heard at that minute and how much of it was a break. `MainViewModel.RecordBreakClocks` looks at every
favorite every 10 seconds and records its live state: an ad break or speech is a break, a song is not, and a
stream that is down or plays nothing known is left out, because it says nothing about the clock. The live state
rather than what is heard, because a break is a moment of the broadcast. A minute counts once it has been heard
for 3 minutes, so in 3 different hours, and the clock is used and shown from 6 hours of listening. A minute is
one of the usual break minutes when the station was in a break in at least 40% of what was heard of it: a break
slot moves by a minute or two from hour to hour, so the minutes of a real slot are not a break every hour. What
was heard fades with a half-life of 48 hours of listening, so a station that changes its clock is followed
within days. It fades by listening, not by the date, so a week without the app does not throw away what was
learned.

The minutes are those of the hour in UTC. A station's slots are at fixed minutes of its own hour, and in nearly
every time zone the minutes of the hour are the same as in UTC, so the clock stays right when the PC's time zone
or summer time changes. Only the display turns them into local minutes, which matters in the zones half or a
quarter of an hour off, such as India: the news on the hour of a station there is at :30 in UTC. Hours of the day
were left out on purpose: a clock per hour of the day would need weeks of listening to fill, while the slots of
most stations are at the same minutes all day, and a slot that is not there at night (the news, often) is simply
a minute that is a break in fewer of the hours heard.

`AdBreakZapper` gets `Channel.IsBreakDue` per favorite: whether one of its usual break minutes falls in the next
3 minutes (`BreakClock.LookAhead`), about the length of the song a zap lands in. Among the favorites playing a
song it lands on the highest one whose break is not due, and only when all of them have their break coming on the
highest one regardless. A song with its break due still goes before a station that plays nothing known. The order
of the favorites stays the main rule, because it is the user's own; the clock only breaks ties against a break
that is about to come. There is no switch for it: it only ever passes over a favorite when another one plays a
song too.

The clocks are kept in `break-clocks.json`, apart from the settings, because they change all the time; they are
saved every 5 minutes and on closing, and a station that stops being a favorite loses its clock, as it loses its
loudness. The Zapper tab shows each favorite's hour as sixty bars (`Controls/BreakClockView`), the usual break
minutes in the caution color, with the slots spelled out under the station's name ("Usually a break at :58–:03, :28–:30"), and
how many of the 6 hours have been heard while it is still learning. It shares a table with the choice to zap to a
favorite or not, one row per favorite, because both are about where a zap may land. The demo makes its clocks the same way
(`DemoMode.BreakClocks`), from made-up hours of listening.

## What you heard, in the track history (1.34.0)

The track history listed every song of every favorite, which with ten favorites streaming is mostly songs nobody
heard. It now opens on what came out of the speakers, and the list of everything is one button away (All).
A button per favorite was tried as well and dropped in 1.35.1: the search finds a station by its name, and the
row of buttons was more than the panel could show.

`Core/Playback/ListeningLog` is told what is heard whenever the window updates the song playing
(`MainViewModel.UpdateNowPlaying`, from `RadioEngine.HeardOf`), so a station played from the time-shift buffer
counts the song it plays from the buffer, at the time you heard it, not when the station announced it. A song
counts once it has been heard for 15 seconds (`ListeningLog.MinHeard`): a zap that passes through a song for a few
seconds did not let you listen to it. Hearing the same song on the same station again within ten minutes, after a
short zap away or a title that dropped for a moment, is the same playing of it and is not kept twice. Zaps are
noted where they happen: the zapper's own in `ZapOnAdBreak`, with why (an ad break, talking, or back to the station
it left or to the home station), and a station picked by hand in `Play`. A song heard is a few dozen a day, so the
log keeps a week, in `listening-log.json` next to the play history.

`Core/Playback/ListeningTimeline` lays it out. What was heard becomes days, each with stretches of listening to one
station, which end at a zap, at a change of station, after 30 minutes without a song, and at midnight. Of several
zaps with nothing heard between them only the last one is shown, the one that led to the station then listened to;
the stretch before them ends at the first. Everything every station played is grouped by hour, and
`ListeningLog.WasHeard` marks the songs in it that were heard: the same song on the same station, heard from two
minutes before up to an hour after the station announced it, which covers the buffer.

Each stretch is a panel with the station top right and one rail down the side, with the times hanging on the
left, as in a timeline; the zap is a label on the rail between two panels. The list is an `ItemsRepeater` with a
template per kind of line (`HistoryRowTemplateSelector`). It grows by a song every few seconds while All is shown,
so it is brought up to date line by line (`Core/Playback/ListSync`) rather than replaced, which would scroll it
back to the top each time. The tab opens on Heard every time. The button that emptied the history is gone: the
history empties itself, and the lists are not worth a button that throws away a week by accident.

**A panel of its own (1.35.0).** The history moved out of the tabs into a panel next to the favorites, so it is
always in view, and narrow enough that the panels and the rail read well. It is one element, `HistoryPanel`, that
`MainWindow.DockHistory` moves between that panel and its old tab: below 1240 pixels of window there is no room for
the station search beside it, and it becomes a tab again, with its list, search and choice going along. The full
window opens 1440 wide for that, and a window left narrower by an earlier version is widened once
(`AppSettings.WidenedForHistory`); after that its width is the user's. In the narrow panel only the heart stays on a
song; finding and copying show while the line is hovered or has focus, like the remove button of a favorite.

**Always in view (1.36.0).** Falling back to a tab below 1240 pixels hid the panel in any window that was not
maximized, which defeated its purpose, so the tab is gone and the panel is always the second column; the tabs
narrow instead. The compact window has it too, next to its favorites, which is what it is for: what is playing and
what was heard, small. `MainWindow.PlaceHistory` moves the one panel between the two views. The compact window
opens 730 wide for it, and one left at its old width is widened once (`AppSettings.WidenedCompactForHistory`).
