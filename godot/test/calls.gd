# What a game does with the node: calls, signals, moving, switching rigs, and mistakes, which must not end the game.
extends RefCounted

var heard := []
func near(a: Vector2, b: Vector2) -> bool: return a.distance_to(b) < 0.01

func run(t):
	var made: Array = t.show_figure("claude", Vector2i(1680, 2100)); var f = made[0]; var view: SubViewport = made[1]; var origin: Vector2 = f.position
	f.clip_event.connect(func(name, value, clip, lane): heard.append([name, value, clip, lane])); f.clip_ended.connect(func(clip, lane): heard.append([clip, lane]))
	t.ok("lists", "walk" in f.clips() and "blink" in f.controls())
	f.play("walk"); f.play("wave", 0.1, 1); f.advance(0.1); t.ok("lanes", f.playing() == "walk" and f.playing(1) == "wave"); f.stop(1, 0); f.advance(0.1); t.ok("stop", f.playing(1) == "")
	if t.seen: await looks(t, f, view)
	f.set_control("star.glow", Color.WHITE); f.set_control("blink", 1); f.advance(0.01); f.set_control("star.glow", null); f.set_control("blink", null)
	f.move_to("footR", Vector2(700, 1900)); f.advance(0.0)
	# moved and turned: hair lags, the picture does not care
	f.advance(0.5); var before: Image = await t.picture(view); f.position += Vector2(0, 40); f.advance(0.02); f.position = origin; f.advance(0.02); var after: Image = await t.picture(view)
	if t.seen: t.ok("moving the node swings the hair", before.compute_image_metrics(after, false).max > 0)
	f.scale = Vector2(-1, 1); f.rotation = 0.3; f.reset_physics(); f.advance(0.1); f.scale = Vector2.ONE; f.rotation = 0; f.reset_physics()
	f.physics = 1; t.ok("physics", f.physics == 1); f.physics = 0
	view.free()

	made = t.show_figure("robot", Vector2i(640, 640)); f = made[0]; view = made[1]; f.position = Vector2(100, 700); f.scale = Vector2(2, 2); heard.clear()
	f.clip_event.connect(func(name, value, clip, lane): heard.append([name, value, clip, lane])); f.clip_ended.connect(func(clip, lane): heard.append([clip, lane]))
	f.play("pick", 0); for i in 400: f.advance(0.02)
	print("       heard ", heard); t.ok("signals", heard.size() > 0)
	for name in ["grip"]: print("       point ", name, " ", f.point(name))
	var box: PackedVector2Array = f.area("body"); var middle := Vector2.ZERO; for p in box: middle += p / box.size()
	t.ok("areas and hits", f.hit(f.to_global(middle)) == "body" and f.hit(Vector2(-9999, 0)) == "")

	var dressed: Array = t.show_figure("closet", Vector2i(480, 720)); var who = dressed[0]; who.wear("top", "shirt"); who.wear("bottom", "skirt"); t.ok("what is put on later goes over", who.tucked("top")); who.tuck("top", false); t.ok("or as the game says", not who.tucked("top")); who.tuck_as_worn("top"); t.ok("until it leaves it to them", who.tucked("top")); dressed[1].free()
	dressed = t.show_figure("danmu", Vector2i(1280, 1280)); who = dressed[0]; var lock := PackedVector2Array([who.to_global(Vector2(-360, -630)), who.to_global(Vector2(-100, -610))])
	t.ok("a cut", who.cut("hair front, hair side R", lock) > 0 and who.pieces() > 0); who.advance(0.5); t.ok("taken back", who.uncut() and not who.uncut() and who.pieces() == 0); who.cut("hair front", lock); who.sweep(); who.mend(); who.advance(0.1); t.ok("swept and mended", who.pieces() == 0 and not who.uncut())
	var lock_at: Vector2 = who.to_global(Vector2(-190, -490)); var hand: int = who.grab("hair side R, hair front", lock_at); t.ok("a hand", hand > 0 and who.drag(hand, lock_at + Vector2(-60, 0))); who.advance(0.3); t.ok("keeps a bend", who.drop(hand, true) and not who.drag(hand, lock_at) and who.unbend() and not who.unbend(true)); t.ok("or takes nothing", who.grab("nose", lock_at) == 0)
	who.cut("hair side R", lock); who.advance(0.1); var low: Vector2 = who.to_global(Vector2(-190, -440)); hand = who.pick(low); t.ok("a piece in the hand", hand > 0 and who.drag(hand, low) and who.turn(hand, 10.0)); who.advance(0.1); t.ok("welded on again", who.weld_piece(hand, "hair side R, hair back, body") and who.pieces() == 0 and who.unweld() and who.pieces() == 1)
	t.ok("a layer onto another", who.weld("nose", "face") and who.weld("mouth", "face", 10.0, PackedVector2Array([who.to_global(Vector2(0, -760)), who.to_global(Vector2(20, -760))])) and who.unweld("nose") and not who.unweld("nose"))
	dressed[1].free()
	await outfits(t)

	print("       the errors from here on are meant to be there")
	f.play("nope"); f.wear("nope", "x"); f.set_control("nope", 1); f.set_control("body.color", [1]); f.point("nope"); t.ok("a mistake is told, and the figure lives on", f.playing() != "nope")
	t.ok("a missing outfit is told", f.add_outfit("res://nowhere.json") == "" and not f.remove_outfit("nope") and f.added_outfits().is_empty() and f.playing() != "")
	f.rig = "res://nowhere.json"; t.ok("no rig", f.build() == false); f.play("idle")
	f.rig = "res://test/rigs/bear/rig.json"; t.ok("another rig", f.build() and "flex" in f.clips())
	view.remove_child(f); f.advance(0.1); view.add_child(f); f.advance(0.1); view.free()

	# one whose script has its own _process and _ready goes on by itself, also when it frees itself in a signal
	var script := GDScript.new(); script.source_code = "extends WooraPlayer\nvar n := 0\nfunc _ready(): pass\nfunc _process(_d): n += 1\nfunc count() -> String: return playing(0)\n"; script.reload()
	f = ClassDB.instantiate("WooraPlayer"); f.set_script(script); f.rig = "res://test/rigs/claude/rig.json"; f.clip = "walk"; f.outfits = {"outfit": "night"}; t.root.add_child(f)
	for i in 5: await t.process_frame
	t.ok("typed calls from a script", f.count() == "walk" and f.n > 0); t.ok("outfits", f.worn("outfit") == "night")
	f.clip_event.connect(func(_a, _b, _c, _d): f.queue_free())
	for i in 200: f.advance(0.016)
	var start := Time.get_ticks_usec(); for i in 200: f.advance(0.016)
	print("       a frame of the claude figure takes %.2f ms" % ((Time.get_ticks_usec() - start) / 200000.0)); f.queue_free()
	load("res://test/follow.gd").new().run(t) # the vtuber part, if this build has it
	for i in 30: # nothing is left behind
		made = t.show_figure("bear", Vector2i(64, 64)); made[1].free()

func looks(t, f, view: SubViewport):
	var rest: Image = await t.picture(view)
	f.modulate = Color(1, 1, 1, 0.5); var now: Image = await t.picture(view); var a := rest.get_pixel(760, 1450); var b := now.get_pixel(760, 1450) # a leg: one layer, not several that shine through each other
	t.ok("modulate fades towards what is behind", absf(b.r - (a.r + 1) / 2) < 0.02 and absf(b.b - (a.b + 1) / 2) < 0.02)
	f.modulate = Color(0.5, 1, 1); now = await t.picture(view); b = now.get_pixel(760, 1450); t.ok("modulate colours", absf(b.r - a.r / 2) < 0.02 and absf(b.g - a.g) < 0.02); f.modulate = Color.WHITE
	var child := ColorRect.new(); child.size = Vector2(40, 40); child.position = Vector2(-20, -1200); child.color = Color.RED; f.add_child(child)
	now = await t.picture(view); t.ok("children are in front", now.get_pixel(840, 900).is_equal_approx(Color.RED)); child.free()
	f.hide(); now = await t.picture(view); t.ok("hide", now.get_pixel(840, 900) == Color.WHITE); f.show()

# An outfit file comes and goes while a clip plays. The figure is drawn as one that never had it, before and after.
func outfits(t):
	var one: Array = t.show_figure("bear", Vector2i(640, 600)); var two: Array = t.show_figure("bear", Vector2i(640, 600)); var f = one[0]; var plain = two[0]; var party := "res://test/rigs/party/outfit.json"; var said := []
	for p in [f, plain]: p.play("flex", 0)
	f.clip_event.connect(func(name, _v, _c, _l): said.append(name))
	for i in 20: f.advance(0.03); plain.advance(0.03)
	t.ok("an outfit has its name", f.add_outfit(party) == "party" and f.added_outfits() == PackedStringArray(["party"]) and f.worn("party") == "all" and "cheer" in f.clips())
	var now: Image = await t.picture(one[1]); var was: Image = await t.picture(two[1]); if t.seen: t.ok("and is seen at once", now.get_pixel(320, 60) != was.get_pixel(320, 60))
	f.play("cheer", 0, 1); for i in 20: f.advance(0.03); plain.advance(0.03)
	t.ok("its clips and events", said == ["hooray"] and f.playing(1) == "cheer" and f.playing() == "flex"); f.wear("party", "hat only"); f.advance(0.0); f.wear("party", "all")
	t.ok("it stays when the figure is built again", f.build() and f.worn("party") == "all"); f.play("flex", 0); for i in 40: f.advance(0.03)
	t.ok("and goes again", f.remove_outfit("party") and f.added_outfits().is_empty() and not "cheer" in f.clips())
	now = await t.picture(one[1]); was = await t.picture(two[1]); if t.seen: t.ok("without a trace", now.compute_image_metrics(was, false).max == 0)
	for i in 10: f.add_outfit(party); f.advance(0.01); f.remove_outfit("party")
	f.add_outfit(party); one[1].free(); two[1].free() # it goes while it wears one
