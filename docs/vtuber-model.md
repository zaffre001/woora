# Make a streaming model from your art

[한국어](vtuber-model.ko.md) | [日本語](vtuber-model.ja.md)

Give a PSD with separate layers to an AI agent, and it makes a model file (`.woora`) that follows your face. You prepare the picture, ask for what you want, look at the result and say what to change. You write no code.

The agent has a guide of its own: [skills/woora/vtuber.md](../skills/woora/vtuber.md).

## What you need

- **A PSD with separate layers.** See the table below. Clip Studio and Procreate can save as PSD too. A Live2D model file cannot be opened, but the PSD it was made from can.
- **An AI agent that can run commands on your computer**, such as Claude Code or Codex. A chat on a web page alone is not enough. What it costs depends on your plan with that service.
- **The .NET SDK, 8 or newer.** Get it [here](https://dotnet.microsoft.com/download), or ask the agent to install it.
- **For the stream: Chrome, OBS 28 or newer, and a webcam.** A microphone is optional.

**Check this before you hand over the art.** The agent looks at your picture by sending it to the servers of an AI company. Make sure that your agreement with the artist allows AI tools and a moving model.

## 1. Prepare the picture

Everything that moves must be on its own layer, and **the parts behind it must be painted too**, because they show when the head turns.

| Part | Layers | Without them |
|---|---|---|
| eyes, left and right separately | white, iris, upper lashes, lower lashes | no blinking, no looking around |
| mouth | the line of the shut mouth, the inside, the tongue (teeth are optional) | the mouth does not open when you speak |
| brows | left, right | the brows stay still |
| face | skin without eyes, mouth and hair, with the forehead under the bangs | gaps when the head turns |
| hair | front, sides, back | it all moves as one piece |
| neck and body | the neck up under the chin, the body under the hair | a gap shows at the neck when the head nods |
| things that swing | ribbons, earrings, a tail, animal ears | they do not swing |
| clothes to change | one layer for each; they may be hidden | no button for them |

- You need no drawings of an open mouth or shut eyes for each expression. With the layers above, the lines themselves are moved. A gesture that changes the shape of an arm a lot, such as waving, needs a second drawing of the arm.
- Save in **8-bit RGB**. Turn layer effects such as shadows and outlines into pixels (rasterize). Of the blend modes, only normal, multiply, add and screen are kept.
- Layer names may be in any language, and they can be messy: the agent looks at the pictures. Names such as `bangs` or `left iris` save it time.
- A picture merged into one layer cannot be used. Ask the artist to split it.

What to send to the artist:

> I need a PSD for a streaming model that follows my face. Please split each eye into white, iris, upper and lower lashes, and the mouth into the shut line, the inside and the tongue. Brows, front hair, side hair, back hair, face, neck and body should be separate too. Please paint what is hidden as well, such as the forehead under the bangs and the neck under the chin. 8-bit RGB, with effects rasterized.

## 2. Ask for it

Put the PSD into an empty folder and open your agent there. Paste this, and change the parts in brackets:

```text
Download https://github.com/zaffre001/woora, read skills/woora/vtuber.md and follow it.
Make [mycharacter.psd] into a streaming model that moves with my face.

- What swings: [hair, ribbon, tail]
- What I want as buttons: [two outfits, a smile]
- The feeling: [calm, with long heavy hair]

Do not change the original picture. If layers are missing, tell me first, and ask me before you draw anything new.
If something has to be installed, tell me what it is and ask me first.
When you are done, give me the .woora file and the pictures to check, and tell me honestly what did not work.
```

In Claude Code you can install the plugin instead of downloading: `/plugin install woora --marketplace zaffre001/woora`. Then begin with "Make a streaming model with woora".

**Time and cost.** In two trials with a PSD of 1280×1280 and 25 layers, Claude Sonnet 5.5 took about 4 and 6 minutes for a first model. At the API prices of November 2026 that is around one dollar each time. Changes cost extra. With a subscription, it counts against your usage limits instead. Think of the first result as something to improve, not as the finished model.

## 3. Look at the result

`poses.png` from the agent shows your character looking ahead, to the sides, up and down, blinking, smiling and saying *ah*, *oo* and *ee*. Zoom in and look for the points below. **Check it yourself, even if the agent says everything is done.** In our trials it sometimes called the work done while small flaws remained.

- [ ] When the head turns, both eyes stay inside the face and the face keeps its shape
- [ ] No gaps at the neck, under the bangs or behind the head
- [ ] The ear does not slide onto the cheek, and no lock of hair breaks in the middle
- [ ] Closed eyes are a clean line with no white showing, and each eye can close on its own
- [ ] The mouth opens at *ah*, is round at *oo* and wide at *ee*
- [ ] It still looks like your character

Then open the [face page](https://zaffre001.github.io/woora/demo/face.html) in Chrome, choose **Open a model file**, select the `.woora` file and start the camera. The video and the model stay on your computer. Be sure to try it: your own face is the one thing the agent cannot test.

## 4. Ask for changes

Say **when, where and how** it looks wrong. You need no numbers and no technical words. A screenshot helps. Or say "open woora ask": on the page that opens you pause the character, draw on the place and describe the change. Tell the agent when you have saved your notes.

| Too vague | Easy to act on |
|---|---|
| The face is weird | When I look left, the far eye leaves the face. Keep it inside |
| I don't like the hair | The side hair swings for too long. Make it heavier, so it settles sooner |
| The eyes aren't pretty | When the eyes are shut, I see a white line under the lashes |
| The mouth is off | At "oo" the mouth is not round enough. Make it narrower |
| Make it cuter | Tilt the head a little further, and let the ribbon follow later |

- Ask for two or three things at a time, so you can tell what changed.
- Add "check with `woora diff` that nothing else changed" to see whether the fix touched other parts.
- When you like it, copy the whole folder. The model is the `.woora` file, but to change it you need `rig.json`, `follow.json` and the `layers` folder.

**What needs no change to the model:** if all movement is too large or too small, use **Movement strength** on the page; if left and right are swapped, **Mirror**; if the vowels are off, **Calibrate to my voice**. If the eyes look half shut all the time, put a light in front of your face.

## 5. Stream

1. In OBS, open **Tools > WebSocket Server Settings**, switch the server on and copy the password.
2. On the face page, paste it under **Show in OBS** and connect. If Chrome asks whether the page may reach this computer, allow it.
3. Press **Add to the current scene**. The background is transparent.
4. Leave the page open while you stream. It is fine if other windows cover it.

You need no server of your own and no OBS plugin.

## Good to know

- The result depends a lot on how well the picture is split. It is not as fine as a Live2D model made by hand by a professional.
- Small turns away from the front look natural, but one drawing cannot give you a side view. Draw the figure a second time from the side and the model can change over to it as you turn far enough, and mirror it for the other way; that is a second picture to split, not something the first one can be made to do.
- Turn right away and no tracker can see your face any more. The figure then stays turned where it stood for three seconds, instead of falling back to the front at once, and picks your face up again when you come back.
- Hands and body follow the camera as well, but they are a second tracker: in the browser tick "Follow my body too" and "Follow my hands too" (each downloads a model of its own and costs frames), and a VMC app sends them with the head. Each finger is followed on its own, so a fist, a pointing finger, a V and a thumb up can each change the expression or the outfit. A gesture that no camera can read, such as a prop appearing, is still a button.
- While the face page is connected to OBS, it tells OBS of each such gesture. With the [Advanced Scene Switcher](https://github.com/WarmUpTill/SceneSwitcher) plugin, a macro whose condition is *Websocket* and whose message is `woora outfit 1` can change the scene, show a source or play a sound when that gesture is made. The figure needs no plugin; only this does.
