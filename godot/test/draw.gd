# Draws the poses in test/rigs/poses.txt and compares them with the pictures of the command line. Started by test.sh.
extends SceneTree

var bad := 0
var seen := DisplayServer.get_name() != "headless" # without a screen there are no pictures, and only the calls are tried
func ok(what: String, good: bool): print("  ok  " if good else "FAIL  ", what); bad += 0 if good else 1
func option(words: PackedStringArray, name: String) -> String: return words[words.find(name) + 1] if name in words else ""
func _initialize(): run.call_deferred()

func show_figure(rig: String, size: Vector2i) -> Array:
	var figure = ClassDB.instantiate("WooraPlayer"); figure.rig = "res://test/rigs/%s/rig.json" % rig
	var view := SubViewport.new(); view.size = size; view.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	var back := ColorRect.new(); back.size = size; view.add_child(back); figure.position = Vector2(size.x * 0.5, size.y)
	view.add_child(figure); root.add_child(view); figure.set_process_internal(false); return [figure, view]
func picture(view: SubViewport) -> Image:
	if not seen: return null
	await process_frame; RenderingServer.force_draw(); var i := view.get_texture().get_image(); i.convert(Image.FORMAT_RGBA8); return i

func run():
	await process_frame
	if not seen: print("no screen: the pictures are not compared")
	for line in FileAccess.get_file_as_string("res://test/rigs/poses.txt").strip_edges().split("\n") if seen else PackedStringArray():
		var words := line.split("\t"); var want := Image.new(); want.load_png_from_buffer(FileAccess.get_file_as_bytes("res://test/rigs/%s.want.png" % words[0])); want.convert(Image.FORMAT_RGBA8)
		var made := show_figure(words[1], want.get_size()); var figure = made[0]
		figure.clip = option(words, "--clip")
		if figure.clip != "": figure.play(figure.clip, 0)
		if "--with" in words: figure.add_outfit("res://test/rigs/%s/outfit.json" % option(words, "--with").get_base_dir().get_file())
		for pair in option(words, "--wear").split(",", false): figure.wear(pair.get_slice("=", 0), pair.get_slice("=", 1))
		for pair in option(words, "--tuck").split(",", false): figure.tuck(pair.get_slice("=", 0), pair.get_slice("=", 1) == "in")
		for pair in option(words, "--set").split(",", false): figure.set_control(pair.get_slice("=", 0), pair.get_slice("=", 1).to_float())
		figure.settle(option(words, "--t").to_float())
		for one in option(words, "--cut").split(";", false):
			var at: PackedFloat64Array = one.get_slice(":", 1).split_floats(","); var stroke := PackedVector2Array(); for i in range(0, at.size(), 2): stroke.append(figure.to_global(Vector2(at[i] - want.get_width() * 0.5, at[i + 1] - want.get_height())))
			figure.cut(one.get_slice(":", 0), stroke)
		var names: String = option(words, "--weld"); if names != "": figure.weld(names.get_slice(":", 0), names.get_slice(":", 1))
		if option(words, "--grab") != "":
			var way: PackedFloat64Array = option(words, "--grab").get_slice(":", 1).split_floats(","); var to_place := func(x: float, y: float) -> Vector2: return figure.to_global(Vector2(x - want.get_width() * 0.5, y - want.get_height()))
			var hand: int = figure.grab(option(words, "--grab").get_slice(":", 0), to_place.call(way[0], way[1]))
			for i in range(1, 41): var u := minf(1, i / 20.0); figure.drag(hand, to_place.call(lerpf(way[0], way[2], u), lerpf(way[1], way[3], u))); figure.advance(1.0 / 60)
			if option(words, "--drop") != "": figure.drop(hand, option(words, "--drop") == "keep")
		for i in roundi(option(words, "--after").to_float() * 60): figure.advance(1.0 / 60)
		figure.advance(0.0)
		var got: Image = await picture(made[1]); got.save_png("res://test/rigs/%s.got.png" % words[0])
		var a := want.get_data(); var b := got.get_data(); var far := 0; var most := 0
		for i in range(0, a.size(), 4):
			var d := maxi(absi(a[i] - b[i]), maxi(absi(a[i + 1] - b[i + 1]), absi(a[i + 2] - b[i + 2]))); most = maxi(most, d); far += 1 if d > 8 else 0
		ok("%s: %.4f%% of the pixels differ by more than 8 of 255, at most %d" % [words[0], 400.0 * far / a.size(), most], far * 4 < a.size() * 0.0005)
		made[1].free()
	if FileAccess.file_exists("res://test/calls.gd"): await load("res://test/calls.gd").new().run(self)
	print("all good" if bad == 0 else "%d failed" % bad); quit(mini(bad, 1))
