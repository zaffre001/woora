# Following a face and a voice, with the vtuber part of the library (build.sh --vtuber). A default build has none of these methods, and that is right.
extends RefCounted

func run(t):
	var made: Array = t.show_figure("claude", Vector2i(640, 640)); var f = made[0]; var view: SubViewport = made[1]
	if not f.has_method("follow"):
		print("       absent: this library is the default one, with no follow, see or hear. Build with: godot/build.sh --vtuber")
		view.free(); return
	var file := "res://test/rigs/claude/follow.json"
	t.ok("a missing file is told, and refused", f.follow("res://test/rigs/claude/nowhere.json", 0) == false and not f.following())
	t.ok("a follow file fits the figure", f.follow(file, 0) and not f.following())
	t.ok("a rig is no follow file, and is refused", f.follow("res://test/rigs/claude/rig.json", 0) == false and not f.following()); t.ok("a port that is no port is refused", f.follow(file, 70000) == false)
	var opened: bool = f.follow(file, 39541); f.unfollow(); t.ok("a port opens, and shuts again", opened and not f.following()); f.follow(file, 0)
	# how the person sits: a second of looking ahead, so that the first half of it is taken as straight ahead
	for i in 30: f.see({"yaw": 0.0, "pitch": 0.0}, 1.0 / 30); f.advance(1.0 / 30)
	var rest: Transform2D = f.point("crown"); var rest_box: PackedVector2Array = f.area("hair")
	t.ok("a picture is followed", f.following() and f.point("crown").origin.distance_to(rest.origin) < 0.5)
	# turned to the side for two seconds: the head moves, and so does the picture of the hair
	for i in 60: f.see({"yaw": 20.0}, 1.0 / 30); f.advance(1.0 / 30)
	var turned: Transform2D = f.point("crown")
	t.ok("a face turned to the side turns the figure", turned.origin.distance_to(rest.origin) > 0.5 and f.area("hair") != rest_box)
	print("       the crown moved by %.2f px, and the hair area changed: %s" % [turned.origin.distance_to(rest.origin), f.area("hair") != rest_box])
	# with the strength at zero, the same face does nothing; then the figure goes back as it was
	f.follow_strength(0.0); for i in 60: f.see({"yaw": 20.0}, 1.0 / 30); f.advance(1.0 / 30)
	t.ok("strength 0 leaves the crown where it sits", f.point("crown").origin.distance_to(rest.origin) < 0.5)
	f.follow_strength(1.0); f.follow_mirror(false); for i in 60: f.see({"yaw": 20.0}, 1.0 / 30); f.advance(1.0 / 30)
	var other: Transform2D = f.point("crown"); t.ok("mirror off turns it the other way", (other.origin.x - rest.origin.x) * (turned.origin.x - rest.origin.x) < 0)
	f.follow_mirror(true); f.recenter()
	# a voice: silence, and then a frame of sound at a sample rate
	var frames := PackedVector2Array(); for i in 512: frames.append(Vector2(0.5, -0.5))
	f.hear(PackedVector2Array(), 48000); f.hear(frames, 48000); f.see({"yaw": 0.0}, 1.0 / 30); f.advance(1.0 / 30)
	t.ok("a voice is heard, and the figure follows on", f.following())
	# learning a voice: five sounds that differ in colour stand for the vowels
	for v in 5:
		f.learn_vowel(["a", "i", "u", "e", "o"][v])
		f.hear(quiet(), 48000); f.hear(tone([700.0, 280.0, 320.0, 500.0, 450.0][v], [1100.0, 2300.0, 800.0, 1850.0, 900.0][v]), 48000)
		if f.learned() < 1.0: t.ok("a vowel is learned in 1.5 s, not only %.2f" % f.learned(), false)
	var kept: String = f.finish_voice(); t.ok("a voice is learned, and given as text", kept.contains("wooraVoice")); t.ok("and can be used again", f.use_voice(kept) and f.use_voice(""))
	print("       the errors below are meant to be there: no voice, no vowel"); t.ok("a text that is no voice is refused", not f.use_voice("{}")); f.learn_vowel("x")
	f.build(); for i in 45: f.see({"yaw": 0.0}, 1.0 / 30); f.advance(1.0 / 30) # built again: the file is read for the new figure, and following goes on
	t.ok("a figure built again goes on following", f.following())
	# a body rides in the same dictionary, by names of its own, and the two are not taken for each other
	for i in 45: f.see({"yaw": 0.0, "shoulderLX": 0.6, "shoulderRX": 0.4, "handLSeen": 1, "gripL": 0.5}, 1.0 / 30); f.advance(1.0 / 30)
	t.ok("a face and a body in one picture both go through", f.following())
	for i in 45: f.see({"shoulderLX": 0.6, "shoulderRX": 0.4}, 1.0 / 30); f.advance(1.0 / 30)
	t.ok("a body with no face is still a picture, and the face is let go of", not f.following())
	for i in 45: f.see({"yaw": 0.0}, 1.0 / 30); f.advance(1.0 / 30)
	t.ok("and the face comes back on its own", f.following())
	# a link that picks tells the game when it lands on another value: the switch of the smiling mouth goes on, and off again
	var picks := []; f.picked.connect(func(name, value): picks.append("%s=%d" % [name, value]))
	for i in 30: f.see({"yaw": 0.0, "mouthSmileLeft": 0.9, "mouthSmileRight": 0.9}, 1.0 / 30); f.advance(1.0 / 30)
	for i in 30: f.see({"yaw": 0.0}, 1.0 / 30); f.advance(1.0 / 30)
	t.ok("a switch going on and off is told by the signal picked: %s" % [picks], picks == ["smileMouth=1", "smileMouth=0"])
	# and each finger rides in the dictionary by its own name
	for i in 30: f.see({"yaw": 0.0, "shoulderLX": 0.6, "shoulderRX": 0.4, "handLSeen": 1, "indexL": 1.0, "thumbR": 0.5}, 1.0 / 30); f.advance(1.0 / 30)
	t.ok("fingers go through by name", f.following())
	f.unfollow(); f.advance(0.1); t.ok("unfollow gives the figure back", not f.following() and f.point("crown").origin.distance_to(rest.origin) < 0.5)
	print("       the error below is meant to be there: nothing is followed")
	f.see({}, 0.0); t.ok("a picture without following is a mistake, and the figure lives on", not f.following())
	view.free()

func quiet() -> PackedVector2Array:
	var all := PackedVector2Array(); all.resize(24000); return all
# a buzz with two formants, 1.5 s at 48000 Hz: harmonics of 120 Hz, louder near them
func tone(one: float, two: float) -> PackedVector2Array:
	var all := PackedVector2Array(); all.resize(72000); var parts := []
	for h in range(1, 30): parts.append([h * 120.0 * TAU / 48000.0, 0.15 / (1.0 + pow((h * 120.0 - one) / 100.0, 2)) + 0.08 / (1.0 + pow((h * 120.0 - two) / 120.0, 2))])
	for i in 400: # one period, over and over
		var x := 0.0
		for p in parts: x += p[1] * sin(p[0] * i)
		for k in range(i, 72000, 400): all[k] = Vector2(x, x)
	return all
