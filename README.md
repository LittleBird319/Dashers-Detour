# Dasher's Detour

An audio game for Windows. Dasher is an escape artist who must stay free for one in-game hour (12 real minutes) so he misses his trip to the vet or the groomer. Everything can be played by ear, and everything heard has something to see.

## Keys

- Arrow keys: move. Hold either Shift key, left or right, while moving to run. Dasher's paws click faster when he runs.
- Space: play bow (Catch Me If You Can). Press it as a chaser lunges.
- S: sniff. H: hide. B: bark. Hold G: swallow a grumble.
- At a snack: 1 gulp it, 2 savor it, 3 grab and go.
- When grabbed: tap left and right quickly to wiggle out of the collar (once per game).
- E: energy. T: time free. R: time remaining. W: where am I. P: pause.
- F1: pause and list the keys. Then the up and down arrows read them one at a time (Home and End jump to the first and last), and Escape closes the list. F2 and F3: background sounds quieter and louder. F4 and F5: all sounds quieter and louder. F6: high contrast. F7 and F8: zoom. F9: check for updates. F10: open this help page in your web browser, with headings to move between. Escape: quit.

## Installing and updating

Run `DashersDetour-Setup-X.Y.exe`. It installs just for you (no administrator prompt) into AppData\Local\Programs\Dasher's Detour, with a Start menu shortcut. Your best time and settings, in AppData\Roaming\Dasher's Detour, are never touched by installing, updating or uninstalling.

When the game opens it quietly checks GitHub for a newer version and says so if there is one. Press F9 at any time to check and install: the game asks first, downloads the installer, checks its fingerprint against the published one, then closes, updates and opens again.

## Building

Needs Mono (`winget install Mono.Mono`). The build runs the silent tests first.

    powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1

The game is `build\Dashers Detour.exe`, with its libraries and the `sounds` folder beside it.

The build also makes the installer with NSIS (`winget install NSIS.NSIS`): `dist\DashersDetour-Setup-X.Y.exe`, plus `dist\update.json` for the updater. To release, raise `Version` in `src\Updater.cs`, build, then attach both files to a GitHub release named vX.Y:

    gh release create vX.Y dist/DashersDetour-Setup-X.Y.exe dist/update.json --title "Dasher's Detour X.Y" --notes "..." --latest

## Sounds

`tools\cut.ps1` cuts the game's sounds out of recordings in Downloads, using `tools\Sounds.cs` (build it as the script's header says). A sound with no recording yet gets a simple made-up stand-in, so the game always plays. Spoken lines use a Windows voice until a recording is placed in `sounds\voice\<speaker>_<line>.wav`.

Recordings: dog sounds, bell and screen door from a sound effects library in Downloads; footsteps, cloth, creaks and metal from Kenney's RPG and Casino audio packs (CC0); squeaky toy (breviceps, Freesound) and creek loop (vkproduktion, Freesound); crunch, wading, sighs and birds reused from earlier projects; door sounds and swishes from Downloads.

Additional sounds: Joseph SARDIN - BigSoundBank.com (CC0): cat meow, ducks, frog, swing, children in a park, frying pan, mower, street traffic, suburb, small dogs growling, burps, landline ringtone, car starting, truck engine, toddler laughing.

From Freesound, all CC0: "Angry Cat" by Kinoton, "Red_Squirrel_chatter" by philberts, "Sprinkler" by bsumusictech, "EffortNoise" by Keskaowl, "Stomp" by 000600, "Dog Sniffing (Near Distance)" by ralph.whitehead.

The toddler saying "Doggy!" is Kahlan (pronounced Kaylan), recorded by her family when she was little.

Dasher's paw steps: cut from two ElevenLabs sound effects of a dog walking on concrete (`voice-takes\paws_a.mp3` and `paws_b.mp3`).

Voices: made with ElevenLabs (eleven_v4) from its voice library: Marie and John (the owner), Shannon B and Sheldon (the teenager), Carol (Mrs. Henderson), HorHey (Mr. Ortiz), Mike Deez (the mail carrier) and Nick (animal control). Each character's lines are one recording in `voice-takes`, split into `sounds\voice` by `tools\split-voices.ps1` using the order in `tools\voices.txt`.
