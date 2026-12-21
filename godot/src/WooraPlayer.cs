// The node that shows a figure.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Woora.Godot
{
    /// <summary>
    /// Shows a woora rig. The origin is the bottom centre of the canvas, and one pixel of the canvas is one of the node's units.
    /// Everything hangs on notifications, not on _process, so a script on the node cannot switch it off by mistake.
    /// </summary>
    sealed unsafe partial class WooraPlayer
    {
        readonly IntPtr node; public readonly Variant Self;
        public WooraPlayer(IntPtr o) { node = o; Self = Variant.Object(o); }

        // ---- what Godot sees ----

        string rig = "", atlas = "", clip = ""; readonly Dictionary<string, Variant> kept = new Dictionary<string, Variant>(); // outfits and faces, as Dictionaries
        double speed = 1, inertia = 1; bool feelTurning = true;

        public static readonly (string name, VT type, uint kind, string hint, bool saved)[] Properties = // kind: 13 a file, 2 a list to choose from
        {
            ("rig", VT.String, 13, "*.json", true), ("atlas", VT.String, 13, "*.json", true), ("clip", VT.String, 0, "", true), ("outfits", VT.Dictionary, 0, "", true), ("faces", VT.Dictionary, 0, "", true),
            ("speed", VT.Float, 0, "", true), ("inertia", VT.Float, 0, "", true), ("feel_turning", VT.Bool, 0, "", true), ("physics", VT.Int, 2, "Run,Hold,Off", false)
        };
        public static readonly (string name, (string name, VT type)[] args)[] Signals = AllSignals();
        static (string name, (string name, VT type)[] args)[] AllSignals()
        {
            var all = new List<(string name, (string name, VT type)[] args)>
            {
                ("clip_event", new[] { ("name", VT.String), ("value", VT.Nil), ("clip", VT.String), ("lane", VT.Int) }), ("clip_ended", new[] { ("clip", VT.String), ("lane", VT.Int) })
            };
            MoreSignals(all); return all.ToArray();
        }

        static partial void More(List<Method> all); // extra methods, from a file that a build may leave out
        static partial void MoreSignals(List<(string name, (string name, VT type)[] args)> all); // and extra signals
        partial void Before(float seconds); // the figure is about to be updated by that many seconds, which are not times speed
        partial void Leave(); // the node goes away

        public static Method[] Methods()
        {
            var all = new List<Method>();
            void Add(string name, VT returns, Body body, (string, VT)[] args, params Variant[] defaults) =>
                all.Add(new Method { Name = name, Returns = returns, Body = body, Args = args.Select(a => (a.Item1, a.Item2, a.Item2 == VT.Nil)).ToArray(), Defaults = defaults });
            void Property(string name, VT type, Func<WooraPlayer, Variant> get, Action<WooraPlayer, Variant> set)
            {
                Add("get_" + name, type, (p, a) => get(p), Array.Empty<(string, VT)>()); Add("set_" + name, VT.Nil, (p, a) => { set(p, a[0]); return default; }, new[] { (name, type) });
            }
            (string, VT)[] none = Array.Empty<(string, VT)>();

            Property("rig", VT.String, p => p.rig, (p, v) => { p.rig = v.Text; p.Again(); });
            Property("atlas", VT.String, p => p.atlas, (p, v) => { p.atlas = v.Text; p.Again(); });
            Property("clip", VT.String, p => p.clip, (p, v) => { p.clip = v.Text; if (p.Live) { if (p.clip == "") p.skel.Stop(0, 0.2f); else p.skel.Play(p.clip, 0.2f); } else p.Again(); });
            Property("outfits", VT.Dictionary, p => p.Kept("outfits"), (p, v) => { p.Keep("outfits", v); if (p.Live) p.Dress(p.skel); else p.Again(); });
            Property("faces", VT.Dictionary, p => p.Kept("faces"), (p, v) => { p.Keep("faces", v); if (p.Live) p.Express(p.skel, -1); else p.Again(); });
            Property("speed", VT.Float, p => p.speed, (p, v) => p.speed = v.Float);
            Property("inertia", VT.Float, p => p.inertia, (p, v) => p.inertia = v.Float);
            Property("feel_turning", VT.Bool, p => p.feelTurning, (p, v) => p.feelTurning = v.Bool);
            Property("physics", VT.Int, p => p.skel == null ? 0 : (int)p.skel.Physics, (p, v) => p.Skel.Physics = (SkelPhysics)Math.Clamp(v.Int, 0, 2));

            Add("play", VT.Nil, (p, a) => { p.Skel.Play(a[0].Text, a[1].Float, (int)a[2].Int, a[3].Bool, Or(a[4])); return default; }, new[] { ("clip", VT.String), ("fade", VT.Float), ("lane", VT.Int), ("add", VT.Bool), ("ease", VT.String) }, 0.2, 0, false, "");
            Add("stop", VT.Nil, (p, a) => { p.Skel.Stop((int)a[0].Int, a[1].Float, Or(a[2])); return default; }, new[] { ("lane", VT.Int), ("fade", VT.Float), ("ease", VT.String) }, 0, 0.2, "");
            Add("strength", VT.Nil, (p, a) => { p.Skel.Strength((int)a[0].Int, a[1].Float); return default; }, new[] { ("lane", VT.Int), ("value", VT.Float) });
            Add("playing", VT.String, (p, a) => p.Skel.PlayingOn((int)a[0].Int), new[] { ("lane", VT.Int) }, 0);
            Add("set_control", VT.Nil, (p, a) => { p.Control(a[0].Text, a[1]); return default; }, new[] { ("name", VT.String), ("value", VT.Nil) });
            Add("wear", VT.Nil, (p, a) => { p.Skel.Wear(a[0].Text, Or(a[1])); return default; }, new[] { ("group", VT.String), ("option", VT.String) }, "");
            Add("tuck", VT.Nil, (p, a) => { p.Skel.Tuck(a[0].Text, a[1].Bool); return default; }, new[] { ("group", VT.String), ("into", VT.Bool) }, true);
            Add("tuck_as_worn", VT.Nil, (p, a) => { p.Skel.Tuck(a[0].Text, null); return default; }, new[] { ("group", VT.String) });
            Add("tucked", VT.Bool, (p, a) => p.Skel.Tucked(a[0].Text), new[] { ("group", VT.String) });
            Add("grab", VT.Int, (p, a) => { var at = p.ToCanvas(a[1].Vector2); return p.Skel.Grab(Or(a[0])?.Split(',').Select(n => n.Trim()).ToArray(), at.X, at.Y, a[2].Float); }, new[] { ("layers", VT.String), ("global_place", VT.Vector2), ("radius", VT.Float) }, 0.0);
            Add("drag", VT.Bool, (p, a) => { var at = p.ToCanvas(a[1].Vector2); return p.Skel.Drag((int)a[0].Int, at.X, at.Y); }, new[] { ("hand", VT.Int), ("global_place", VT.Vector2) });
            Add("drop", VT.Bool, (p, a) => p.Skel.Drop((int)a[0].Int, a[1].Bool), new[] { ("hand", VT.Int), ("keep", VT.Bool) }, false);
            Add("unbend", VT.Bool, (p, a) => p.Skel.Unbend(a[0].Bool), new[] { ("all", VT.Bool) }, false);
            Add("pick", VT.Int, (p, a) => { var at = p.ToCanvas(a[0].Vector2); return p.Skel.Pick(at.X, at.Y); }, new[] { ("global_place", VT.Vector2) });
            Add("turn", VT.Bool, (p, a) => p.Skel.Turn((int)a[0].Int, a[1].Float), new[] { ("hand", VT.Int), ("degrees", VT.Float) });
            Add("weld", VT.Bool, (p, a) => { var seam = p.Canvas(a[3]); return p.Skel.Weld(a[0].Text, a[1].Text, a[2].Float, seam.Length == 0 ? null : seam); }, new[] { ("layer", VT.String), ("onto", VT.String), ("fade", VT.Float), ("seam", VT.Vector2s) }, 0.0, new Packed(VT.Vector2s, 0).Value);
            Add("weld_piece", VT.Bool, (p, a) => p.Skel.Weld((int)a[0].Int, a[1].Text == "" ? null : Array.ConvertAll(a[1].Text.Split(','), n => n.Trim())), new[] { ("hand", VT.Int), ("onto", VT.String) }, "");
            Add("unweld", VT.Bool, (p, a) => a[0].Text == "" ? p.Skel.Unweld() : p.Skel.Unweld(a[0].Text), new[] { ("layer", VT.String) }, "");
            Add("cut", VT.Int, (p, a) => p.CutAlong(a[0].Text, a[1]), new[] { ("layers", VT.String), ("global_places", VT.Vector2s) });
            Add("uncut", VT.Bool, (p, a) => p.Skel.Uncut(), none);
            Add("mend", VT.Nil, (p, a) => { p.Skel.Mend(Or(a[0])); return default; }, new[] { ("layer", VT.String) }, "");
            Add("sweep", VT.Nil, (p, a) => { p.Skel.Sweep(); return default; }, none);
            Add("pieces", VT.Int, (p, a) => p.Skel.Pieces, none);
            Add("worn", VT.String, (p, a) => p.Skel.Worn(a[0].Text), new[] { ("group", VT.String) });
            Add("add_outfit", VT.String, (p, a) => p.AddOutfit(a[0].Text, a[1].Text), new[] { ("path", VT.String), ("atlas", VT.String) }, "");
            Add("remove_outfit", VT.Bool, (p, a) => p.RemoveOutfit(a[0].Text), new[] { ("name", VT.String) });
            Add("added_outfits", VT.Strings, (p, a) => Variant.Strings(p.extras.Select(e => e.Name)), none);
            Add("face", VT.Nil, (p, a) => { p.Skel.Face(Or(a[0]), Or(a[1]), a[2].Float); return default; }, new[] { ("name", VT.String), ("group", VT.String), ("fade", VT.Float) }, "", -1.0);
            Add("face_now", VT.String, (p, a) => p.Skel.FaceNow(Or(a[0])), new[] { ("group", VT.String) }, "");
            Add("move_to", VT.Nil, (p, a) => { var at = p.ToCanvas(a[1].Vector2); p.Skel.MoveTo(a[0].Text, at.X, at.Y); return default; }, new[] { ("bone", VT.String), ("global_place", VT.Vector2) });
            Add("hit", VT.String, (p, a) => { var at = p.ToCanvas(a[0].Vector2); return p.Skel.Hit(at.X, at.Y); }, new[] { ("global_place", VT.Vector2) });
            Add("point", VT.Transform2D, (p, a) => p.Point(a[0].Text), new[] { ("name", VT.String) });
            Add("area", VT.Vector2s, (p, a) => p.Area(a[0].Text), new[] { ("name", VT.String) });
            Add("reset_physics", VT.Nil, (p, a) => { p.ResetPhysics(); return default; }, none);
            Add("advance", VT.Nil, (p, a) => { p.Advance(a[0].Float); return default; }, new[] { ("seconds", VT.Float) });
            Add("settle", VT.Nil, (p, a) => { p.Skel.Settle(a[0].Float); p.Draw(); return default; }, new[] { ("time", VT.Float) }, 0.0);
            Add("build", VT.Bool, (p, a) => { p.Build(); return p.skel != null; }, none);
            Add("clips", VT.Strings, (p, a) => Variant.Strings(p.Skel.Rig.Clips.Keys), none);
            Add("controls", VT.Strings, (p, a) => Variant.Strings(p.Skel.Rig.Controls.Select(c => c.Name).Where(n => !n.Contains('.'))), none);
            More(all);
            return all.ToArray();
        }
        static string Or(in Variant v) { var t = v.Text; return t == "" ? null : t; }
        Variant Kept(string name) { if (!kept.TryGetValue(name, out var v)) { var bits = 0L; Gd.New(VT.Dictionary, &bits); v = kept[name] = Variant.From(VT.Dictionary, &bits); Gd.Free(VT.Dictionary, &bits); } return v.Copy(); }
        void Keep(string name, in Variant v) { if (kept.Remove(name, out var old)) old.Dispose(); kept[name] = v.Copy(); }
        void Control(string name, in Variant v)
        {
            if (v.Type == VT.Color) { var c = v.Color; static int B(float f) => (int)Math.Clamp(MathF.Round(f * 255), 0, 255); Skel.Set(name, $"#{B(c.R):x2}{B(c.G):x2}{B(c.B):x2}"); }
            else if (v.Type == VT.String || v.Type == VT.StringName) Skel.Set(name, v.Text);
            else if (v.Type == VT.Nil) { if (Skel.Rig.Targets.ContainsKey(name)) Skel.Set(name, 0f); else Skel.Set(name, (string)null); }
            else if (v.Type == VT.Int || v.Type == VT.Float || v.Type == VT.Bool) Skel.Set(name, v.Float);
            else throw new ArgumentException("expected a number, a colour, or null to release it");
        }

        // ---- the life of the node ----

        Skel skel; Atlas sheet; bool ready, editor; Xform last; float angle; int side; // where the node was, and how it was turned, when skel was last told
        readonly List<(SkelEvent e, string ended, int lane)> told = new List<(SkelEvent, string, int)>(); // passed on after drawing, since a listener may do anything, such as build the figure anew
        Skel Skel { get { if (skel == null) Build(); return skel ?? throw new InvalidOperationException("there is no figure" + (rig == "" ? ": rig is empty" : ", see the errors before this one")); } }
        bool Live => ready && !editor && skel != null;
        void Again() { if (ready) Build(); } // set while the scene is loading, it waits for the rest

        public void Notified(int what)
        {
            if (what == 13) // NOTIFICATION_READY
            {
                ready = true; var engine = Gd.Singleton("Engine"); using (var e = Gd.Call(engine, "is_editor_hint")) editor = e.Bool;
                if (skel == null && rig != "") Build(); Gd.Do(Self, "set_process_internal", !editor);
            }
            else if (what == 10) { if (ready && skel != null) { ResetPhysics(); Draw(); } } // NOTIFICATION_ENTER_TREE, again
            else if (what == 25 && skel != null) // NOTIFICATION_INTERNAL_PROCESS
            {
                using var d = Gd.Call(Self, "get_process_delta_time"); Advance(d.Float);
            }
        }
        public void Gone() { Leave(); Clear(); foreach (var v in kept.Values) v.Dispose(); kept.Clear(); }

        string Read(string path)
        {
            using var f = Gd.CallStatic("FileAccess", "file_exists", path); if (!f.Bool) throw new ArgumentException("no file at " + path);
            using var t = Gd.CallStatic("FileAccess", "get_file_as_string", path); return t.Text;
        }

        void Build()
        {
            Clear(); if (rig == "") return;
            try
            {
                string dir = rig.Substring(0, rig.LastIndexOf('/') + 1), at = atlas != "" ? atlas : dir + "atlas.json", text = Read(rig);
                using (var there = Gd.CallStatic("FileAccess", "file_exists", at)) if (!there.Bool) throw new ArgumentException($"no atlas at {at}. Make it with: woora atlas rig.json -o <the folder of the rig>");
                sheet = Atlas.Load(Read(at)); var r = sheet.LoadRig(text);
                foreach (var i in r.Issues) if (i.Level == "error") Gd.Error($"{rig}: {i}"); else Gd.Warn($"{rig}: {i}");
                if (!r.Ok) return;
                LoadPages(sheet, at.Substring(0, at.LastIndexOf('/') + 1)); own = sheet; r = AddAgain(r);
                var s = new Skel(r); if (clip != "") Try(() => s.Play(clip)); Dress(s); Express(s, 0);
                last = Place(); angle = 0; side = 0; Turn(s, last); s.Settle();
                s.Event += e => told.Add((e, null, 0)); s.Ended += (c, lane) => told.Add((default, c, lane)); skel = s; StartDrawing(); Draw();
            }
            catch (Exception e) { Clear(); Gd.Error(e.Message); }
        }
        static void Try(Action a) { try { a(); } catch (ArgumentException e) { Gd.Error(e.Message); } }
        void Dress(Skel s) { if (kept.TryGetValue("outfits", out var v)) foreach (var (group, option) in v.Pairs()) Try(() => s.Wear(group, option == "" ? null : option)); }
        void Express(Skel s, float fade) { if (kept.TryGetValue("faces", out var v)) foreach (var (face, group) in v.Pairs()) if (face != "") Try(() => s.Face(face, group == "" ? null : group, fade)); }

        void Advance(float seconds)
        {
            var s = Skel; var now = Place(); Turn(s, now); // first: Moved is along the axes the figure has after it
            var d = now.Back(now.Ox - last.Ox, now.Oy - last.Oy); last = now; s.Moved(d.X * (float)inertia, d.Y * (float)inertia); Before(seconds); s.Update(seconds * (float)speed); Draw();
            if (told.Count == 0) return;
            var all = told.ToArray(); told.Clear();
            foreach (var (e, ended, lane) in all)
                if (ended != null) Gd.Do(Self, "emit_signal", "clip_ended", ended, lane);
                else Gd.Do(Self, "emit_signal", "clip_event", e.Name, e.Text != null ? e.Text : (Variant)(double)e.Number, e.Clip, e.Lane);
        }

        /// <summary>Put hair and cloth to rest where the node is now, so that a teleport is not felt.</summary>
        void ResetPhysics() { var s = Skel; last = Place(); Turn(s, last); s.ResetPhysics(); }

        /// <summary>Where the node is in the world. Outside the tree, where it is in its parent.</summary>
        Xform Place() { using var inside = Gd.Call(Self, "is_inside_tree"); using var t = Gd.Call(Self, inside.Bool ? "get_global_transform" : "get_transform"); return t.Transform; }

        /// <summary>Tell the springs how far the node has turned about the figure's origin since the last time: the clockwise angle on screen of its up axis, as the figure has it before it is mirrored.
        /// A left-right flip of an upright figure is no turn.</summary>
        void Turn(Skel s, in Xform m)
        {
            float was = angle, det = m.Det; int old = side;
            if (!feelTurning) { angle = 0; side = 0; }
            else if (det * det > 1e-4f * (m.Xx * m.Xx + m.Xy * m.Xy) * (m.Yx * m.Yx + m.Yy * m.Yy)) { side = det < 0 ? -1 : 1; angle = side * MathF.Atan2(-m.Yx, m.Yy) * (180 / MathF.PI); } // squashed flat it says nothing
            float d = angle - was; d -= 360 * MathF.Round(d / 360); if (d == 0) return;
            if (side != old) d += d > 0 ? 360 : -360; // mirrored in one go: more than a quarter turn is a jump, which the springs do not feel
            s.Turned(d, s.Rig.Width * 0.5f, s.Rig.Height);
        }

        Vec2 ToCanvas(Vec2 global) { var m = Place(); var p = m.Back(global.X - m.Ox, global.Y - m.Oy); var r = Skel.Rig; return new Vec2(p.X + r.Width * 0.5f, p.Y + r.Height); }
        /// <summary>Cuts layers, with commas between their names, along a PackedVector2Array of global places.</summary>
        int CutAlong(string layers, in Variant places) => Skel.Cut(Array.ConvertAll(layers.Split(','), n => n.Trim()), Canvas(places));
        float[] Canvas(in Variant places)
        {
            using var bytes = Gd.Call(places, "to_byte_array"); using var size = Gd.Call(places, "size"); var p = new float[2 * size.Int];
            for (int i = 0; i < size.Int; i++) { using var x = Gd.Call(bytes, "decode_float", 8 * i); using var y = Gd.Call(bytes, "decode_float", 8 * i + 4); var at = ToCanvas(new Vec2(x.Float, y.Float)); p[2 * i] = at.X; p[2 * i + 1] = at.Y; }
            return p;
        }
        Xform Point(string name)
        {
            Skel.Point(name, out float x, out float y, out float degrees); float a = degrees * (MathF.PI / 180), c = MathF.Cos(a), s = MathF.Sin(a);
            return Place() * new Xform { Xx = c, Xy = s, Yx = -s, Yy = c, Ox = x - skel.Rig.Width * 0.5f, Oy = y - skel.Rig.Height };
        }
        Variant Area(string name)
        {
            var a = Skel.Area(name); using var p = new Packed(VT.Vector2s, a.Length / 2); var to = (Vec2*)p.Write();
            for (int i = 0; i < a.Length / 2; i++) to[i] = new Vec2(a[2 * i] - skel.Rig.Width * 0.5f, a[2 * i + 1] - skel.Rig.Height); return p.Value;
        }

        // ---- drawing: one canvas item and one mesh for each run of layers that share a page and a way to mix ----

        struct Run { public Mix Mix; public int Page, Hole; public bool Light; public List<Layer> Layers; } // Hole: the page of what clips, or -1. Light: the second pass of screen
        sealed class Sheet : IDisposable // what is in the RenderingServer for one run
        {
            public Rid Item, Mesh; public int Verts, Indices; public int[] Room; /* vertices kept for each layer of the run, null before it is made */ public Packed Places, Attributes;
            public void Dispose() { Places?.Dispose(); Attributes?.Dispose(); Places = Attributes = null; }
        }
        const int Stride = 40; // uv 8, CUSTOM0 16, CUSTOM1 16
        const long CustomFormat = 7L << 13 | 7L << 16 | 1L << 26; // both four floats, since the Compatibility renderer reads only the first of four bytes; and made to be updated

        Variant server; readonly List<Variant> pages = new List<Variant>(); readonly List<Rid> pageRids = new List<Rid>(); readonly Dictionary<(Mix, int), Rid> materials = new Dictionary<(Mix, int), Rid>();
        readonly List<Sheet> sheets = new List<Sheet>(); readonly List<Run> runs = new List<Run>(); bool[] shown; bool arranged; int orderSeen, meshSeen; long filter; Rid parent;
        float[] cut = new float[1024]; int cutCount; // corners of clipped layers: x, y, uv, uv of the clipping picture

        void LoadPages(Atlas of, string dir)
        {
            var loader = Gd.Singleton("ResourceLoader");
            foreach (var p in of.Pages)
            {
                string path = dir + p.Image; Variant t = default; using (var there = Gd.Call(loader, "exists", path)) if (there.Bool) t = Gd.Call(loader, "load", path);
                if (t.IsNull) // not imported, such as a file in user://
                {
                    t.Dispose(); using var image = Gd.CallStatic("Image", "load_from_file", path); if (image.IsNull) throw new ArgumentException("no picture at " + path);
                    Gd.Do(image, "generate_mipmaps"); t = Gd.CallStatic("ImageTexture", "create_from_image", image.Copy());
                }
                pages.Add(t); using var w = Gd.Call(t, "get_width"); using var h = Gd.Call(t, "get_height"); using var id = Gd.Call(t, "get_rid"); pageRids.Add(id.Rid);
                if (Math.Abs(w.Int * p.H / (double)(h.Int * p.W) - 1) > 0.01) throw new ArgumentException($"{path} should be {p.W}x{p.H}, but is {w.Int}x{h.Int}. Pack the atlas again");
            }
        }

        void StartDrawing()
        {
            server = Gd.Singleton("RenderingServer"); shown = new bool[skel.Rig.Layers.Count]; arranged = false; using var p = Gd.Call(Self, "get_canvas_item"); parent = p.Rid;
            using var f = Gd.Call(Self, "get_texture_filter"); filter = f.Int == 0 ? 4 : f.Int; // linear with mipmaps, unless the node asks for something else
        }

        void StopDrawing()
        {
            foreach (var s in sheets) { Gd.Do(server, "free_rid", s.Item); Gd.Do(server, "free_rid", s.Mesh); s.Dispose(); }
            foreach (var m in materials.Values) Gd.Do(server, "free_rid", m);
            sheets.Clear(); runs.Clear(); materials.Clear();
        }
        void Clear()
        {
            StopDrawing(); foreach (var p in pages) p.Dispose(); pages.Clear(); pageRids.Clear(); told.Clear(); skel = null; sheet = null;
        }

        Rid Material(Mix mix, int hole)
        {
            if (materials.TryGetValue((mix, hole), out var r)) return r; using var v = Gd.Call(server, "material_create"); r = materials[(mix, hole)] = v.Rid;
            Gd.Do(server, "material_set_shader", r, Shaders.Of(server, mix)); if (hole >= 0) Gd.Do(server, "material_set_param", r, "clip_page", pageRids[hole]); return r;
        }

        int PageOf(Layer l) => sheet.Images[l.Image].Page;

        /// <summary>Gathers the layers that are drawn into runs, back to front. Needed only when that set or their order changes.</summary>
        void Arrange()
        {
            runs.Clear(); arranged = true; orderSeen = skel.OrderVersion;
            foreach (int at in skel.DrawOrder)
            {
                var l = skel.Rig.Layers[at]; if (!shown[at]) continue; int page = PageOf(l), hole = l.Clip < 0 ? -1 : PageOf(skel.Rig.Layers[l.Clip]);
                if (l.Blend == Blend.Screen) { var one = new List<Layer> { l }; runs.Add(new Run { Mix = Mix.Dim, Page = page, Hole = hole, Layers = one }); runs.Add(new Run { Mix = Mix.Plain, Page = page, Hole = hole, Light = true, Layers = one }); continue; }
                var mix = l.Blend == Blend.Multiply ? Mix.Multiply : Mix.Plain; int n = runs.Count - 1;
                if (n >= 0 && runs[n].Mix == mix && runs[n].Page == page && !runs[n].Light && (hole < 0 || runs[n].Hole < 0 || runs[n].Hole == hole)) { var run = runs[n]; run.Layers.Add(l); run.Hole = Math.Max(run.Hole, hole); runs[n] = run; }
                else runs.Add(new Run { Mix = mix, Page = page, Hole = hole, Layers = new List<Layer> { l } });
            }
            while (sheets.Count < runs.Count)
            {
                using var i = Gd.Call(server, "canvas_item_create"); using var m = Gd.Call(server, "mesh_create"); var s = new Sheet { Item = i.Rid, Mesh = m.Rid }; sheets.Add(s);
                Gd.Do(server, "canvas_item_set_parent", s.Item, parent); Gd.Do(server, "canvas_item_set_draw_index", s.Item, sheets.Count - 1 - 100000); // behind the node's children
                Gd.Do(server, "canvas_item_set_default_texture_filter", s.Item, filter);
            }
            for (int i = 0; i < sheets.Count; i++)
            {
                Gd.Do(server, "canvas_item_set_visible", sheets[i].Item, i < runs.Count); sheets[i].Room = null; if (i >= runs.Count) continue;
                Gd.Do(server, "canvas_item_set_material", sheets[i].Item, Material(runs[i].Mix, runs[i].Hole));
            }
        }

        void Draw()
        {
            if (meshSeen != skel.MeshVersion) { meshSeen = skel.MeshVersion; arranged = false; } // a layer was cut
            foreach (var l in skel.Rig.Layers) { bool on = l.Count > 0 && skel.Alpha(l) > 0 && (l.Clip < 0 || skel.Rig.Layers[l.Clip].Count > 0); if (on != shown[l.Index]) { shown[l.Index] = on; arranged = false; } }
            if (!arranged || orderSeen != skel.OrderVersion) Arrange();
            for (int i = 0; i < runs.Count; i++) Fill(runs[i], sheets[i]);
        }

        void Fill(in Run run, Sheet s)
        {
            // A clipped layer has another number of triangles every frame. It keeps some room, and what it does not need is folded to nothing.
            cutCount = 0; bool anew = s.Room == null; int n = run.Layers.Count; if (anew) s.Room = new int[n];
            for (int k = 0; k < n; k++)
            {
                var l = run.Layers[k]; int need = l.Count; if (l.Clip >= 0) { int was = cutCount; var m = skel.Rig.Layers[l.Clip]; if (l.Outside) CutOut(l, m); else Cut(l, m); need = (cutCount - was) / 6; }
                if (need > s.Room[k] || s.Room[k] == 0) { anew = true; s.Room[k] = l.Clip < 0 ? need : (need / 3 + need / 6 + 32) * 3; }
            }
            if (anew)
            {
                s.Dispose(); s.Verts = s.Indices = 0; for (int k = 0; k < n; k++) { s.Verts += s.Room[k]; s.Indices += run.Layers[k].Clip < 0 ? run.Layers[k].Tris.Length : s.Room[k]; }
                s.Places = new Packed(VT.Bytes, 8 * s.Verts); s.Attributes = new Packed(VT.Bytes, Stride * s.Verts);
            }
            var at = (Vec2*)s.Places.Write(); var more = (byte*)s.Attributes.Write(); int v = 0, from = 0; float cx = skel.Rig.Width * 0.5f, h = skel.Rig.Height, x0 = float.MaxValue, y0 = x0, x1 = float.MinValue, y1 = x1;
            void Put(float x, float y, float u, float w, float mu, float mw, in Rgba colour, float glow, float light)
            {
                x -= cx; y -= h; at[v] = new Vec2(x, y); var f = (float*)(more + Stride * v++); f[0] = u; f[1] = w; f[2] = mu; f[3] = mw; f[4] = glow; f[5] = light; *(Rgba*)(f + 6) = colour;
                if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
            }
            static uint B(float f) => (uint)Math.Clamp(MathF.Round(f * 255), 0, 255);
            for (int k = 0; k < n; k++)
            {
                var l = run.Layers[k]; int stop = v + s.Room[k]; skel.Colors(l, out float r, out float g, out float b, out float gr, out float gg, out float gb);
                var colour = new Rgba { R = r, G = g, B = b, A = skel.Alpha(l) }; float glow = B(gr) << 16 | B(gg) << 8 | B(gb), light = (run.Light || l.Blend == Blend.Add ? 1 : 0) + (l.Outside ? 2 : 0);
                if (l.Clip < 0)
                {
                    var p = skel.Vertices(l); var e = sheet.Images[l.Image]; var page = sheet.Pages[e.Page];
                    for (int i = 0; i < l.Count; i++) Put(p[2 * i], p[2 * i + 1], (e.X + l.Uv[2 * i]) / page.W, (e.Y + l.Uv[2 * i + 1]) / page.H, -1, 0, colour, glow, light);
                }
                else
                {
                    for (; from < ends[l.Index]; from += 6) Put(cut[from], cut[from + 1], cut[from + 2], cut[from + 3], cut[from + 4], cut[from + 5], colour, glow, light);
                    while (v < stop) { at[v] = default; new Span<byte>(more + Stride * v++, Stride).Clear(); }
                }
            }
            if (anew) Make(run, s); else { Gd.Do(server, "mesh_surface_update_vertex_region", s.Mesh, 0, 0, s.Places.Value); Gd.Do(server, "mesh_surface_update_attribute_region", s.Mesh, 0, 0, s.Attributes.Value); }
            Gd.Do(server, "canvas_item_set_custom_rect", s.Item, true, x0 > x1 ? default : new Rect { X = x0, Y = y0, W = x1 - x0, H = y1 - y0 });
        }

        void Make(in Run run, Sheet s)
        {
            Gd.Do(server, "mesh_clear", s.Mesh); Gd.Do(server, "canvas_item_clear", s.Item); if (s.Indices == 0) return;
            using var index = new Packed(VT.Ints, s.Indices); using var places = new Packed(VT.Vector2s, s.Verts); using var uv = new Packed(VT.Vector2s, s.Verts); using var c0 = new Packed(VT.Floats, 4 * s.Verts); using var c1 = new Packed(VT.Floats, 4 * s.Verts);
            int n = 0, first = 0; var ix = (int*)index.Write();
            for (int k = 0; k < run.Layers.Count; k++) { var l = run.Layers[k]; if (l.Clip < 0) foreach (int t in l.Tris) ix[n++] = first + t; else for (int i = 0; i < s.Room[k]; i++) ix[n++] = first + i; first += s.Room[k]; }
            Buffer.MemoryCopy(s.Places.Write(), places.Write(), 8L * s.Verts, 8L * s.Verts);
            var from = (byte*)s.Attributes.Write(); var u = (Vec2*)uv.Write(); var a = (float*)c0.Write(); var b = (Rgba*)c1.Write();
            for (int i = 0; i < s.Verts; i++) { var f = (float*)(from + Stride * i); u[i] = new Vec2(f[0], f[1]); for (int k = 0; k < 4; k++) a[4 * i + k] = f[2 + k]; b[i] = *(Rgba*)(f + 6); }
            long bits = 0; Gd.New(VT.Array, &bits); using var arrays = Variant.From(VT.Array, &bits); Gd.Free(VT.Array, &bits); Gd.Do(arrays, "resize", 13);
            Gd.Do(arrays, "set", 0, places.Value); Gd.Do(arrays, "set", 4, uv.Value); Gd.Do(arrays, "set", 6, c0.Value); Gd.Do(arrays, "set", 7, c1.Value); Gd.Do(arrays, "set", 12, index.Value);
            bits = 0; Gd.New(VT.Array, &bits); var shapes = Variant.From(VT.Array, &bits); Gd.Free(VT.Array, &bits); bits = 0; Gd.New(VT.Dictionary, &bits); var lods = Variant.From(VT.Dictionary, &bits); Gd.Free(VT.Dictionary, &bits);
            Gd.Do(server, "mesh_add_surface_from_arrays", s.Mesh, 3, arrays.Copy(), shapes, lods, CustomFormat); // 3: triangles
            Gd.Do(server, "canvas_item_add_mesh", s.Item, s.Mesh, new Xform { Xx = 1, Yy = 1 }, new Rgba { R = 1, G = 1, B = 1, A = 1 }, pageRids[run.Page]);
        }

        // ---- clipping: the triangles of a layer, cut along those of the layer that clips it, carry the coordinates of both pictures ----

        int[] ends = Array.Empty<int>(); readonly float[] poly = new float[6 * 12], next = new float[6 * 12];

        void Cut(Layer l, Layer m)
        {
            if (ends.Length < skel.Rig.Layers.Count) ends = new int[skel.Rig.Layers.Count];
            float[] p = skel.Vertices(l), q = skel.Vertices(m); var e = sheet.Images[l.Image]; var f = sheet.Images[m.Image]; var ep = sheet.Pages[e.Page]; var fp = sheet.Pages[f.Page];
            for (int j = 0; j < m.Tris.Length; j += 3)
            {
                int a = m.Tris[j], b = m.Tris[j + 1], c = m.Tris[j + 2]; float ax = q[2 * a], ay = q[2 * a + 1], bx = q[2 * b], by = q[2 * b + 1], dx = q[2 * c], dy = q[2 * c + 1], area = (bx - ax) * (dy - ay) - (by - ay) * (dx - ax);
                if (area == 0) continue; if (area < 0) { (b, c) = (c, b); (bx, dx) = (dx, bx); (by, dy) = (dy, by); area = -area; }
                float x0 = Math.Min(ax, Math.Min(bx, dx)), x1 = Math.Max(ax, Math.Max(bx, dx)), y0 = Math.Min(ay, Math.Min(by, dy)), y1 = Math.Max(ay, Math.Max(by, dy));
                for (int i = 0; i < l.Tris.Length; i += 3)
                {
                    int t0 = l.Tris[i], t1 = l.Tris[i + 1], t2 = l.Tris[i + 2]; float px = p[2 * t0], qx = p[2 * t1], rx = p[2 * t2]; if (px < x0 && qx < x0 && rx < x0 || px > x1 && qx > x1 && rx > x1) continue;
                    float py = p[2 * t0 + 1], qy = p[2 * t1 + 1], ry = p[2 * t2 + 1]; if (py < y0 && qy < y0 && ry < y0 || py > y1 && qy > y1 && ry > y1) continue;
                    Corner(0, t0); Corner(1, t1); Corner(2, t2); int n = Side(3, ax, ay, bx, by); n = Side(n, bx, by, dx, dy); n = Side(n, dx, dy, ax, ay); if (n < 3) continue;
                    for (int k = 0; k < n; k++)
                    {
                        float x = poly[6 * k], y = poly[6 * k + 1], wb = ((x - ax) * (dy - ay) - (y - ay) * (dx - ax)) / area, wc = ((bx - ax) * (y - ay) - (by - ay) * (x - ax)) / area, wa = 1 - wb - wc;
                        poly[6 * k + 4] = (f.X + wa * m.Uv[2 * a] + wb * m.Uv[2 * b] + wc * m.Uv[2 * c]) / fp.W; poly[6 * k + 5] = (f.Y + wa * m.Uv[2 * a + 1] + wb * m.Uv[2 * b + 1] + wc * m.Uv[2 * c + 1]) / fp.H;
                    }
                    if (cutCount + 18 * n > cut.Length) Array.Resize(ref cut, 2 * cut.Length + 18 * n);
                    for (int k = 2; k < n; k++) { Array.Copy(poly, 0, cut, cutCount, 6); Array.Copy(poly, 6 * (k - 1), cut, cutCount + 6, 12); cutCount += 18; }
                }
            }
            ends[l.Index] = cutCount;
            void Corner(int k, int v) { poly[6 * k] = p[2 * v]; poly[6 * k + 1] = p[2 * v + 1]; poly[6 * k + 2] = (e.X + l.Uv[2 * v]) / ep.W; poly[6 * k + 3] = (e.Y + l.Uv[2 * v + 1]) / ep.H; }
        }
        /// <summary>Keeps the part of poly on the inner side of a line. Returns how many corners are left.</summary>
        int Side(int n, float ax, float ay, float bx, float by)
        {
            int o = 0; float ex = bx - ax, ey = by - ay;
            for (int i = 0; i < n; i++)
            {
                int a = 6 * i, b = 6 * ((i + 1) % n); float da = ex * (poly[a + 1] - ay) - ey * (poly[a] - ax), db = ex * (poly[b + 1] - ay) - ey * (poly[b] - ax);
                if (da >= 0) { Array.Copy(poly, a, next, 6 * o++, 4); }
                if (da >= 0 != db >= 0) { float t = da / (da - db); for (int k = 0; k < 4; k++) next[6 * o + k] = poly[a + k] + t * (poly[b + k] - poly[a + k]); o++; }
            }
            Array.Copy(next, poly, 6 * o); return o;
        }
    }
}
