# Making a streaming model with woora

For an agent that gets a layered PSD and has to deliver a `.woora` file that follows the person's face on a stream. [SKILL.md](SKILL.md) explains how to rig; this file covers what else a streaming model needs, in which order, and when it is done. Numbers like 2.12 are sections of `SPEC.md`.

The person is often not a programmer. Run the commands yourself, show pictures, and speak of "the left eye" and not of `lidR`.

## 1. Before you rig

**Ask only what you cannot see**, in one message: what moves by itself besides hair (ears, tail, wings), which outfits and expressions are wanted as buttons, and whether something must not move. Without an answer, go on with what the picture suggests.

**Import and take stock.** Run `woora import art.psd -o hero`, read `lost`, `blendModesLost` and `emptyLayersSkipped`, and look at the whole picture with `woora view` and at each layer of the face by itself with `--layers`. Names may be missing, wrong or in any language, so go by the picture. Then fill in this table:

| Part | Needed as layers of their own | If it is missing |
|---|---|---|
| eyes, each | white, iris, upper lashes; better also lower lashes | ask. Without the split an eye can neither blink nor look |
| mouth | a line for the shut mouth, the dark inside; better also a tongue and teeth | ask, or offer to draw a simple inside yourself |
| brows | one each | they stay still |
| face | skin without eyes, mouth and hair, painted on under the bangs | gaps show when the head turns |
| hair | front, sides, back | hair in one piece with the face cannot swing |
| neck and body | neck painted on up under the chin, body | a gap opens under the chin when the head nods |

Tell the person in one list what is missing, what will not work because of it, and what you suggest. **Do not paint over their art or make up parts without their yes.** What you draw goes into files of its own, never into theirs. If the layers are merged into one picture, stop and say that the artist has to split it.

`R` in names is the left side of the screen, the figure's own right. Keep to it everywhere: the signals `lidR` and `browR` mean the same side.

## 2. Rig in this order

Copy the structure of `examples/claude/rig.json` (a face with `forms` and `openings`) and of `danmu/rig.json` (a figure down to the waist). Never copy their coordinates. How far things move can be copied if you scale it: the face of `claude` is 120 px from cheek to cheek, so on a face of 280 px a chin that goes 12 there goes 28, and a brow that goes 5 goes 12. Run `woora review` after each step and look at the picture.

1. **Bones**: `root`, `chest`, `neck`, `head`, `irisR` and `irisL`, shoulders if arms are seen. Bind every layer; what sits on the head hangs from `head`. Clothes to change go under `skins` (2.8); take away the `hidden` that `import` gave them.
2. **Eyes**: iris with `clip` to the white, a warp for each lid (2.4), and `blink`, `lookX`, `lookY`. Read the lines off a close-up with `--show grid`. `from` and `to` run over the **whole** lash, from the inner corner to the tip of the wing, also where it is longer than the white. The inner corner comes down as well, or the line curls up there. `to` lies on the lower edge of the white, not above it, also toward the outer corner. At `lidR=1` no white and no iris may show. An iris must not come off its white at the ends of `lookX` and `lookY`.
3. **Mouth**: `openings` (2.13) with `"by": ["talk", "mouthForm"]`, so that it can say *ah*, *oo* and *ee*. Give `mouthForm` an empty `drive`. Keys for `talk` 0, 0.5 and 1, each with `mouthForm` -1, 0 and 1. The lower lip is the picture of the shut line used a second time, as `lip lower` in the example. At *oo* make the mouth narrow **and** high, about as high as wide; at *ee* leave enough height to see the inside. If the shut mouth slants, let the lines of every key slant with it. For a smile raise the corners with a shape, or change over to another drawing.
4. **Head**: `turn`, `nod` and `tilt` as controls. `turn` and `nod` go into `forms` (2.12) for the whole face, with `mirror` at the middle between the eyes if the face looks straight at us; a face drawn from the side or tilted needs keys for both ways. Move the head bone a little too. Ears are often forgotten. If hair covers most of them, put their layers below the face, or the far one ends up on the cheek; if they are seen, give them a form of their own, as `ear look` in the example. The front hair needs a form too. On a turn it goes by a third to a half of what the eyes do. On a nod, bangs that end just above the eyes go by two thirds or more, or they cover the eyes when the figure looks up.
5. **Hair and cloth**: chains under `hair` (2.17), with `avoid` for the face. **Where a lock goes on from one layer into another, both layers get the same `bind`**: the same list of chains and the same `fade`, as `hair side R`, `hair side L` and `hair front` in `danmu`. With different chains the lock breaks in a straight step at the edge. Draw the layers one by one to find where they meet. Check with `woora shake`.
6. **Body**: `breath`, and the whole body leaning a little with the head.
7. **Clips**: `idle`, a loop of 6 to 10 s with breath and small sways. It must hold up on its own: it is what shows when the camera loses the face. Then short clips for buttons, such as `wave`, if the art has an arm for it.
8. **Buttons**: each clip, each option under `skins` and each expression under `faces` becomes a button on the streaming page, with its name as the label. Name them for the person, in their language. If the face at rest smiles already, make the smile more than that with a wider mouth and raised lower lids (`cheeks` in the example). Upper lids that come down half way look sleepy, not happy.

## 3. Let it follow a face

Put `follow.json` beside the rig. This fits a rig with the controls above:

```jsonc
{
  "wooraFollow": 1,
  "controls": {
    "turn":  { "from": "yaw",   "full": 26, "most": 14 },      // most: the end of the control's range
    "nod":   { "from": "pitch", "full": 18, "most": 10 },
    "tilt":  { "from": "roll",  "full": 18, "most": 10 },
    "lookX": { "from": "lookX", "full": 0.45, "most": 1 },
    "lookY": { "from": "lookY", "full": 0.45, "most": 1 },
    "browR.y": { "from": "browR", "range": [-0.375, 0.625], "to": [3, -5] },   // pixels: more on a large picture
    "browL.y": { "from": "browL", "range": [-0.375, 0.625], "to": [3, -5] },
    "lidR": "lidR", "lidL": "lidL",
    "happy": "smile", "talk": "talk", "mouthForm": "mouthForm"
  }
}
```

Leave out what the rig does not have. If a smile already pushes the lids, look at a smile with shut eyes too.

The trackers that come with woora see the body as well, but it is a second tracker and the person has to turn it on: in the browser, "Follow my body too" and "Follow my hands too" each download a model of their own and cost frames, and a VMC app sends the body with the head. So a model must still look right with nothing but a face, and gain the arms when they come. Where the body is seen, the shoulders and the hands have signals of their own. Put the hands on IK targets rather than on arm rotations, so the arm bends as it must:

```jsonc
"chest.rot": { "from": "bodyRoll", "full": 20, "most": 8 },      // the shoulders tilting
"lean":      { "from": "bodyX",    "full": 25, "most": 10 },     // and moving in the picture
"handR.x":   { "from": "handRX",   "range": [-1, 1], "to": [-120, 120] },   // an IK target, in canvas pixels
"handR.y":   { "from": "handRY",   "range": [-1, 1], "to": [-120, 120] },
"fistR":     { "from": "gripR",    "above": 0.6, "below": 0.4 }  // a switch to a drawn fist
```

A hand is measured in arm lengths from its own shoulder, so a stretched arm is 1 whatever the person's reach and however near they sit; `range: [-1, 1]` on both covers the whole sweep of the arm. `gripL` and `gripR` need the hands, not only the body: without a hand tracker they stay at 0, an open hand. `bodyYaw` is read from the depth of the shoulders, which MediaPipe and VMC give. A tracker of your own that gives none has it read from how narrow the shoulders get, with the side taken from the head: it reads 0 below about 18°, and turns only while the head turns that way too.

Each of the five — face, voice, body, left hand, right hand — is let go of on its own. So an arm whose hand leaves the picture goes back to the `idle` clip by itself while the face goes on being followed, and the `idle` clip has to look right with one arm following and one not. Check that before you hand the model over.

A hand is also something to act on, not only something to draw. `gripL` and `gripR` are one number each, the curl of four fingers with the thumb left out, so a fist and an open hand are far apart and nothing else is: two fingers curled and four half curled both read a half. Where a pose is told by which fingers are down, read the fingers themselves: `thumbL` to `pinkyR`, each 0 straight to 1 curled. A V is the ring finger curled with the index and the middle straight, a point the middle curled with the index straight, a thumb up the four curled with the thumb straight. Put the fingers that must be down in `with`, as switches of `"above": 0.7, "below": 0.4`, and read the ones that must be straight turned round, as `"-indexL"` with `"above": -0.3, "below": -0.5`. A thumb held up is never quite straight, so give it more room: `"above": -0.5, "below": -0.7`. Hands differ, so read the fingers in a take of the person, where each has a column of its own, before you settle the numbers. What a gesture can do, then, is pick. A switch on a grip either moves a control — a whole expression at once, where that control drives the brows and the mouth together — or changes the drawing with `wear`. Hang it on `with`, naming a switch of its own on `handLX` or `handRX`, so that it counts only while that arm is held out and a hand resting in the lap never fires it. Give it `"hold": 0.3`, so that a hand passing through a fist on its way somewhere does not fire it either, and `"toggle": true` where it should change something over and leave it, as an outfit is: one fist on, the next off. `danmu/gesture.json` is this worked through. While that hand is out of the picture the gate is shut, and an outfit the streamer puts on from a key of their own stays on until the gesture picks again: a link puts on an option only when its pick changes. A link reads one signal, but `with` takes a list that must all be on, so a gesture of both hands is a switch on each arm and a link that waits on both; such a switch need not move anything of the rig. And a switch goes on only as its signal rises: to go on as one falls, as `handLY` does when a hand is raised, write it turned round, `"-handLY"`.

A gesture can also reach outside the figure. Each time a link that picks lands on another value, the host is told its name and that value: `onPick` and `Picked` on `SkelFollower` in Unity, the signal `picked` in Godot, `onpick` on the browser's `Follower`. The face page passes it on to OBS, where a macro of the Advanced Scene Switcher plugin whose *Websocket* condition waits for the message `woora wave 1` can change the scene or play a sound. Such a link need move nothing: name it what it is for, and `check` warns that the rig has nothing by that name, which is right here and a typo anywhere else. `woora follow` with a take lists under `picks` when each was told, which is how to see that a gesture fires once and not in a stutter; give it a `hold` if it stutters.

Where the figure has more than one view drawn — a three-quarter or a profile of its own — put each view under `skins` (2.8) as an option of one group, and let a link wear it:

```jsonc
"views": { "from": "yaw", "steps": [25, 48], "slack": 5, "either": true, "wear": ["front", "quarter", "side"] }
```

The bands are whole numbers and are never eased in, so each one lands on one option and nothing is ever drawn half way between two views; `slack` keeps it from flickering while the head rests on a step. Put each step halfway between the angles the two drawings are at, so that the view worn is always the nearest of them. Work those angles out from the pictures rather than from what you asked for: how far the nose sits off the middle of the face, and how much closer together the two irides are than in the front view. A drawing of a head said to be halfway round is often nearer a third. List each view's own bones in the `with` of its option, and a view that is not worn costs nothing: its bones, chains and hair stop. Hang each view's bones under one bone of its own so that one name in `with` turns the whole view off. A figure drawn from the front alone needs none of this: `turn` already does what one picture can.

Line the views up in the art, not at runtime. Separately drawn views almost never stand in the same place or come out the same height, and a skin option carries no offset of its own, so move each view's layers by their `at` until the feet, the waist and the top of the head agree across all three, and scale the pictures themselves if one view is drawn smaller. `woora looks` puts every option side by side, which is the quickest way to see it; a mismatch of a few pixels is plain as a jump when the view changes over.

Most figures are drawn turning one way only, and the other way is that drawing mirrored. That is what `"either": true` above is for: it reads how far the head is turned and not which way, so one list of steps covers both sides. Any link may say it, and then nothing you give that link may go below 0 — a step, either end of a `range`, an `above` — since the signal never gets there; `check` says so rather than leaving you half a link that does nothing. Which way is a question of its own, for a link of its own on a control that turns the view's bone inside out with a negative `sx`: `"flip": { "from": "yaw", "range": [1, 5], "to": [0, 1] }`, a ramp rather than a switch, since a switch only fires upward and the drawings face one way. Which side of 0 it fires on is set by which way the art faces: the signals arrive mirrored already, so below 0 the figure is to face the left of the screen, and views drawn facing that way are turned inside out above 0, as here. Get it the wrong way about and the figure turns away from the person; the cure is this range, never `"mirror": false` for the whole file, which would put the head right and leave the step, the gaze and the figure's own left and right reversed. Mirror a view by its bone, not by each layer, or every layer turns about its own middle and the figure comes apart. Watch for what is not the same on both sides, such as a clip worn over one ear: mirroring carries it to the wrong side, and it needs a layer of its own. Keep hair chains off a view that is mirrored: under a bone with a negative `sx` a chain pulls the hair in towards the body, and `check` reports the layer as folding at `flip` 1. Neither gravity nor a wider fade helps, so give the mirrored views the hair they were drawn with and put the chains on the view that is never mirrored.

A drawn view is a key, not a turn, so pose the figure between two of them. Left alone it stands dead still through every movement that does not cross a step, and then moves the whole angle between two drawings at once. All a drawn face can do is slide its features across the head and squeeze them together, so give each view two bones under its head: one carrying the features alone — eyes, brows, lashes, nose, mouth — and one carrying the front hair and whatever is pinned to it. The front hair must move, by about a third of what the features do, which is what the drawings themselves do and what section 3 asks of it on a turn. Leave it still and the face slides out from under its own side lock, which swallows the far eye before the figure looks turned at all. The face's own skin and the back hair stay on the head bone. Let the head lead a little as well, and the neck and the chest less again, so that nothing is offset far at one joint; a scarf or a collar hides what is left.

Set each view's ramp so that two views meet where they change over, and measure rather than guess. Read the mouth and each iris of every drawing out of `woora info`: one unit of lead moves a feature by the sum of the drives under it, so where a feature lands at a step is the drawn place less that sum times the ramp, and the gap between the two views at the step can be worked out before anything is drawn. Aim it at the iris, which is what an eye follows, and keep the gap under about five pixels anywhere within `slack` of the step. A view's ramp therefore does not sit centred on its own drawing: each one starts where the one before left off, and a view drawn further round than its band needs may have to start behind where it is drawn. Squeeze the front view the same way, until its two irides stand as far apart as the next view draws them. Then run a slow sweep through the whole range with `woora follow --take` and look at the heads on either side of each step.

## 4. Check it as the stream will see it

```bash
woora check hero/rig.json --map hero/follow.json
woora follow hero/rig.json --take <folder of this file>/poses.take.json --frames 20 --crop <head> --size 400 -o poses.png
```

`poses.take.json` makes one face a second, so each cell of the picture shows one:

| Cell | The figure | Cell | The figure |
|---|---|---|---|
| 0 | straight ahead, as drawn | 11, 12 | brows up, down |
| 1, 2 | turns to the left of the screen, to the right | 13 | both eyes shut |
| 3, 4 | looks down, up | 14 | only the eye on the left of the screen shut |
| 5 | left and down | 15 | smiles |
| 6 | right and up | 16, 17, 18 | says *ah*, *oo*, *ee* |
| 7, 8 | tilts to the left, to the right | 19 | laughs: smile and *ah* |
| 9, 10 | eyes to the right, eyes down | | |

**This picture is too small to judge by.** Faults that spoil a stream are only a few pixels wide and look fine at this size. Draw these close-ups too and look at each one by itself, asking what is wrong with it and not whether it is all right:

```bash
woora view hero/rig.json --set lidR=1,lidL=1 --crop <one eye> --size 1200 -o eyeR.png       # each eye by itself, also at 0.5
woora view hero/rig.json --set talk=1,mouthForm=-1 --crop <mouth> --size 900 -o oo.png      # also 0 and 1, and talk=0.5
woora view hero/rig.json --set turn=14,nod=-10 --crop <face and side hair> --size 1200 -o turn1.png    # all four corners
woora shake hero/rig.json --crop <all the hair> -o shake.png
```

Easy to miss: a strip of white under a shut lid, above all at the outer corner; a lash that curls up at one end; the end of a lash painted on the hair, which stays when the eye shuts; an ear lying on the cheek; an eye under the bangs when looking up; a lock of hair that breaks in a straight step where two layers meet; a gap between bangs and face; an *oo* that is only a smaller *ah*; a smile that looks like the face at rest.

**Done means all of these hold:**

- [ ] `check` has no errors, and you have an answer for every warning.
- [ ] Every cell shows what the table says, each clearly different from cell 0, and nothing moves that should not.
- [ ] Turned and nodding: both eyes stay inside the face, the features keep their distances, no gap at the neck, behind the hair or under the bangs, the ears where they belong, and no lock of hair broken.
- [ ] Shut eyes are a clean line from corner to corner, in the close-up of each eye. One eye can shut alone.
- [ ] The mouth is open in 16 and 19, round in 17, wide in 18 and shut in 0, with lips of even thickness.
- [ ] `atEnd` in the report is near 0 for `turn`, `nod` and `tilt`. Otherwise lower `most` or widen the range.
- [ ] `shake`: hair comes to rest and does not cover the eyes.
- [ ] `woora sheet --clip idle` and each button clip look right, also with every outfit.

Fix and look again until they do. Say plainly what you could not solve: a fault that the person finds after you said it was done costs more trust than one you named. (Names that are not in Latin letters show as `??` on these pictures. That is only the label.)

## 5. Hand it over

```bash
woora pack hero/rig.json -o hero.woora --crop <x,y,w,h>
```

`--crop` is what the stream shows at first: head and upper body, with room above the hair and for arms that are raised. `pack` must report `"follows": true`.

Give the person the `.woora` file, `poses.png`, a short video of `idle`, the names of the buttons, and what does not work yet. Then these steps:

1. Open https://zaffre001.github.io/woora/demo/face.html in Chrome, open the file and start the camera.
2. In OBS, *Tools > WebSocket Server Settings*: switch the server on and copy the password.
3. On the page, connect with it and add the character to the scene.

You have not seen it with their face. Ask them to turn, blink, smile and say *ah, ee, oo* in front of the camera, and to tell you what looks wrong.

| What they say | Where to look |
|---|---|
| turns too little or too much | `most` of `turn`, `nod`, `tilt`; `full` for how soon. Or the strength on the page |
| the face looks bent when it turns | keys of the `forms`: chin less than nose, the far eye inside the outline |
| eyes do not shut, or a white line stays | `to` and `hold` of the lid |
| the eyes are half shut all the time | usually the camera: light from the front, glasses. Then `strength` and the drives of `happy` |
| the mouth hardly opens, or too much | the keys at `talk` 1 |
| vowels look alike | the keys at `mouthForm` -1 and 1; have them calibrate the page to their voice |
| hair swings too much, too stiff | the words in `feel`, then `shake` |
| left and right are swapped | the mirror on the page, not the rig |

For what can be seen without a camera, such as a clip, an outfit or hair, let them show you the place: `woora ask hero/rig.json` opens a page where they draw on the figure and describe the change. [SKILL.md](SKILL.md), "Notes from the person", tells how to work through that.

Copy the rig before a change and run `woora diff` after it, so that a fix for the mouth does not move the hair. Pack again, and they open the new file.
