# Cuts the game's sounds out of the recordings in Downloads. Run from the project folder after building tools\bin\tools.exe.
# Each line: output name, source file, start and end in seconds, then optional gain (0 = normalise) and fade.
$D = 'C:\Users\JRike\Downloads'
$K = 'C:\Users\JRike\AppData\Local\Temp\claude\s\470271416066\scratchpad'
$rpg = "$K\kenney_rpg-audio\Audio"
$cas = "$K\kenney_casino-audio\Audio"
$t = "$PSScriptRoot\bin\tools.exe"
$out = "$PSScriptRoot\..\sounds"
New-Item -ItemType Directory -Force $out | Out-Null
$cuts = @(
  @('bark1', "$D\R29-50-Medium Dog Barks.wav", 0.45, 0.85),
  @('bark2', "$D\R29-50-Medium Dog Barks.wav", 4.10, 4.52),
  @('bark3', "$D\R29-50-Medium Dog Barks.wav", 6.10, 6.52),
  @('showdown', "$D\R29-50-Medium Dog Barks.wav", 1.05, 4.00),
  @('yappy', "$D\R29-52-Small Dog Barks.wav", 6.05, 9.25),
  @('yappy2', "$D\R29-52-Small Dog Barks.wav", 2.62, 4.72),
  @('beagle_howl', "$D\R01-12-Hound Dog Baying and Howling.wav", 0.35, 3.00),
  @('beagle_howl2', "$D\R01-12-Hound Dog Baying and Howling.wav", 6.00, 10.70),
  @('happy_bark', "$D\R01-74-Puppy Barking and Howling.wav", 0.82, 1.45),
  @('whine_long', "$D\R01-13-Dog Whimpering.wav", 0.88, 4.20),
  @('whine_short', "$D\R01-13-Dog Whimpering.wav", 1.82, 2.22),
  @('pant', "$D\R01-19-Dog Panting.wav", 4.94, 9.09, 0, 0.05),
  @('pant_heavy', "$D\R01-19-Dog Panting.wav", 13.20, 15.44, 0, 0.05),
  @('lap', "$D\R01-21-Dog Lapping.wav", 17.15, 21.71),
  @('bell', "$D\R04-36-Small Bell.wav", 3.55, 5.55),
  @('screen_door', "$D\R09-29-Screen Door.wav", 4.28, 5.60),
  @('crunch', "$D\GSEat.mp3", 0.70, 1.56),
  @('wade', "$D\GSWadeIn.mp3", 0.95, 4.00),
  @('sigh_f', "$D\GSFemaleSigh.mp3", 0.10, 1.65),
  @('sigh_m', "$D\GSManSigh.mp3", 0.06, 1.26),
  @('amb_park', "$D\GSBirds.mp3", 0.00, 25.05, 0, 0.3),
  @('amb_pond', "$D\231536__vkproduktion__creek-06-loop.wav", 0.00, 36.0, 0, 0.3),
  @('whoosh', "$D\SWSH_Processed swishes_CS_USC.wav", 4.35, 4.75),
  @('car_door_open', "$D\door-open.wav", 0.0, 0.72),
  @('car_door_close', "$D\door-close.wav", 0.0, 0.40),
  @('squeak', "$D\468443__breviceps__squeaky-toy-1.wav", 0.0, 0.44),
  @('keys', "$rpg\handleCoins.ogg", 0, 9),
  @('tags', "$cas\chips-collide-2.ogg", 0, 9),
  @('thud', "$rpg\dropLeather.ogg", 0, 9),
  @('scuffle', "$rpg\cloth3.ogg", 0, 9),
  @('rustle', "$rpg\cloth1.ogg", 0, 9),
  @('creak', "$rpg\creak1.ogg", 0, 9),
  @('latch', "$rpg\metalLatch.ogg", 0, 9),
  @('clang', "$rpg\metalPot2.ogg", 0, 9),
  @('leash', "$rpg\beltHandle1.ogg", 0, 9)
)
foreach ($c in $cuts) {
  $gain = if ($c.Count -gt 4) { $c[4] } else { 0 }
  $fade = if ($c.Count -gt 5) { $c[5] } else { 0.01 }
  & $t cut $c[1] "$out\$($c[0]).wav" $c[2] $c[3] $gain $fade
}
for ($i = 0; $i -le 9; $i++) { & $t cut "$rpg\footstep0$i.ogg" "$out\step$i.wav" 0 9 }

# Added 2026-12-10: free recordings from BigSoundBank (CC0) and Freesound (CC0), saved in Downloads.
$more = @(
  @('meow1', "$D\bsb_cat_meow.mp3", 6.75, 7.45),
  @('meow2', "$D\bsb_cat_meow.mp3", 8.53, 9.20),
  @('meow_slow', "$D\bsb_cat_meow.mp3", 10.40, 12.80),
  @('hiss1', "$D\656619__kinoton__angry-cat.wav", 0.38, 2.60),
  @('hiss2', "$D\656619__kinoton__angry-cat.wav", 3.03, 6.17),
  @('ducks', "$D\bsb_ducks.mp3", 0.0, 21.8, 0, 0.3),
  @('frog', "$D\bsb_frog.mp3", 0.0, 14.6, 0, 0.3),
  @('swings', "$D\bsb_swing.mp3", 0.0, 40.0, 0, 0.3),
  @('children', "$D\bsb_children.mp3", 0.0, 60.0, 0, 0.5),
  @('sizzle', "$D\bsb_sizzle.mp3", 0.0, 12.0, 0, 0.3),
  @('mower', "$D\bsb_mower.mp3", 5.0, 60.0, 0, 0.4),
  @('traffic', "$D\bsb_traffic.mp3", 25.0, 85.0, 0, 0.5),
  @('amb_main', "$D\bsb_traffic.mp3", 85.0, 125.0, 0, 0.5),
  @('amb_home', "$D\bsb_suburb.mp3", 0.0, 39.5, 0, 0.5),
  @('amb_bbq', "$D\bsb_suburb.mp3", 19.0, 39.5, 0, 0.5),
  @('growl', "$D\bsb_growl.mp3", 2.0, 9.0, 0, 0.2),
  @('burp', "$D\bsb_burps.mp3", 0.0, 1.30),
  @('phone', "$D\bsb_phone.mp3", 0.15, 6.50),
  @('engine', "$D\bsb_car_start.mp3", 0.0, 8.0, 0, 0.5),
  @('van', "$D\bsb_truck.mp3", 2.0, 30.0, 0, 0.5),
  @('giggle1', "$D\bsb_toddler_laugh.mp3", 0.0, 1.05),
  @('giggle2', "$D\bsb_toddler_laugh.mp3", 2.80, 3.45),
  @('giggle3', "$D\bsb_toddler_laugh.mp3", 5.35, 6.05),
  @('sprinkler', "$D\62403__bsumusictech__sprinkler.wav", 0.0, 10.6, 0, 0.1),
  @('grunt', "$D\507730__keskaowl__effortnoise.wav", 0.0, 0.33),
  @('stamp1', "$D\180015__000600__stomp.wav", 7.48, 7.75),
  @('stamp2', "$D\180015__000600__stomp.wav", 10.69, 10.95),
  @('stamp3', "$D\180015__000600__stomp.wav", 1.01, 1.35),
  @('squirrel1', "$D\111393__philberts__red_squirrel_chatter.wav", 1.0, 3.0, 0, 0.05),
  @('squirrel2', "$D\111393__philberts__red_squirrel_chatter.wav", 4.0, 6.0, 0, 0.05),
  @('squirrel3', "$D\111393__philberts__red_squirrel_chatter.wav", 12.0, 14.0, 0, 0.05),
  @('sniff', "$D\331449__ralphwhitehead__dog-sniffing-near-distance.wav", 2.00, 2.60)
)
foreach ($c in $more) {
  $gain = if ($c.Count -gt 4) { $c[4] } else { 0 }
  $fade = if ($c.Count -gt 5) { $c[5] } else { 0.01 }
  & $t cut $c[1] "$out\$($c[0]).wav" $c[2] $c[3] $gain $fade
}

# Dasher's own paw steps: single footfalls cut from two ElevenLabs sound effect clips of a dog walking on concrete.
& $t grains "$PSScriptRoot\..\voice-takes\paws_a.mp3" $out paw 0 5 0.14
& $t grains "$PSScriptRoot\..\voice-takes\paws_b.mp3" $out paw 5 5 0.14
