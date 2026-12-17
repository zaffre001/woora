// Figures of Spine written by hand, whose answers are known.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Woora.Cli;

namespace Woora.Tests
{
    static partial class Tests
    {
        static void SpineTests()
        {
            string dir = Path.Combine(Path.GetTempPath(), "woora-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
            try { SpineFigures(dir); SpineFiles(dir); } finally { Directory.Delete(dir, true); }
        }
        static string Quoted(string s) => s.Replace('\'', '"');
        sealed class Turned { public Converted C; public Rig Rig; public Skel S; public Map Seen; public float X, Y; public float[] At(string layer) { var v = (float[])S.Vertices(S.Rig.Layers.First(l => l.Name == layer)).Clone(); for (int i = 0; i < v.Length; i += 2) { v[i] -= X; v[i + 1] = Y - v[i + 1]; } return v; } public float Alpha(string layer) => S.Alpha(S.Rig.Layers.First(l => l.Name == layer)); public void To(string clip, float t) { S.Play(clip); S.Seek(0, t); S.Update(0); } public bool Told(string what) => C.Lost.Any(l => l.Contains(what)); }
        static Turned FromSpine(string file)
        {
            var c = Spine.Convert(file); var rig = Rig.Load(c.Json("a test"), n => c.Pictures[n].Alpha()); if (!rig.Ok) throw new Exception(string.Join("\n", rig.Issues)); var t = new Turned { C = c, Rig = rig, S = new Skel(rig), Seen = c.Compare(rig) }; var root = rig.Bones.First(b => b.Name == "root"); t.X = root.X; t.Y = root.Y; return t; // root stands at 0, 0 in all of them
        }
        static float Farthest(Turned t) => (float)t.Seen["farthest"];
        static bool Same(float[] a, params double[] b) => a.Length == b.Length && a.Zip(b, (x, y) => Math.Abs(x - y)).Max() < 0.06;
        /// <summary>A figure with the bones root and arm, at 50, 0 and turned by a quarter, unless others are given. The picture r is 20 x 10, red on its left half and blue on its right one.</summary>
        static string SpineJson(string dir, string rest, string bones = null, string version = "4.2.22", string slots = null, string skins = null)
        {
            var pic = new Picture(32, 32); for (int y = 0; y < 10; y++) for (int x = 0; x < 20; x++) { int i = 4 * (32 * y + x); pic.Px[i + (x < 10 ? 0 : 2)] = 255; pic.Px[i + 3] = 255; } Png.Write(Path.Combine(dir, "a.png"), pic); File.WriteAllText(Path.Combine(dir, "a.atlas"), "a.png\nsize:32,32\nfilter:Linear,Linear\nr\nbounds:0,0,20,10\n");
            string file = Path.Combine(dir, "a.json"); File.WriteAllText(file, Quoted($"{{'skeleton':{{'spine':'{version}'}},'bones':[{bones ?? "{'name':'root'},{'name':'arm','parent':'root','x':50,'rotation':90,'length':40}"}],'slots':[{slots ?? "{'name':'s','bone':'arm','attachment':'r'}"}],'skins':[{skins ?? "{'name':'default','attachments':{'s':{'r':{'x':10,'width':20,'height':10}}}}"}]{rest}}}")); return file;
        }

        static void SpineFigures(string dir)
        {
            Turned Of(string rest, string bones = null, string slots = null, string skins = null, string version = "4.2.22") => FromSpine(SpineJson(dir, rest, bones, version, slots, skins)); object Keys(Turned t, string clip, string track) => ((Map)((Map)((Map)t.C.Clips[clip])["tracks"])[track])?["keys"]; const string Root = "{'name':'root'},";
            string Moves(string bones, string rest = "") => $",'animations':{{'a':{{'bones':{{{bones}}}{rest}}}}}";

            // a bone that stands up: the left end of the picture is below, its upper edge on the left
            var t = Of(Moves("'arm':{'rotate':[{'curve':[0.25,0,0.75,90]},{'time':1,'value':90}]}")); Ok("spine: region", Same(t.At("s r"), 45, 0, 45, 20, 55, 20, 55, 0) && t.S.Rig.Layers[0].Uv.SequenceEqual(new float[] { 0, 0, 20, 0, 20, 10, 0, 10 }), string.Join(",", t.At("s r")));
            var keys = (List<object>)Keys(t, "a", "arm.rot"); Ok("spine: keys and curves stay", keys.Count == 2 && Written(keys[0]).Contains("0.25") && Farthest(t) < 0.01f, Written(keys)); t.To("a", 1); Ok("spine: a quarter more", Same(t.At("s r"), 50, -5, 30, -5, 30, 5, 50, 5)); Ok("spine: no loop", !t.Rig.Clips["a"].Loop);
            Ok("spine: loop", Of(Moves("'arm':{'rotate':[{},{'time':0.5,'value':40},{'time':1}]}")).Rig.Clips["a"].Loop); t = Of(Moves("'arm':{'rotate':[{},{'time':0.5,'value':180},{'time':1,'value':360}]}")); t.To("a", 0.25f); Ok("spine: a whole turn", t.Rig.Clips["a"].Loop && Same(t.At("s r"), 50, -5, 30, -5, 30, 5, 50, 5) && Farthest(t) < 0.06f);

            // a parent that is flat pulls the turned child out of shape, which takes two bones
            t = Of(Moves("'arm':{'rotate':[{},{'time':1,'value':90}]},'root':{'scale':[{'x':2},{'time':1,'x':2}]}"), Root + "{'name':'arm','parent':'root','x':50,'rotation':45}"); Ok("spine: stretched along a slant", Farthest(t) < 0.12f, $"{t.Seen["where"]} {Farthest(t)}");
            t = Of(Moves("'arm':{'shear':[{},{'time':1,'y':40}]}")); t.To("a", 1); double lean = Math.Tan(40 * Math.PI / 180), up = Math.Cos(40 * Math.PI / 180); Ok("spine: shear", Same(t.At("s r"), 50 - 5 * up, -5 * lean * up, 50 - 5 * up, 20 - 5 * lean * up, 50 + 5 * up, 20 + 5 * lean * up, 50 + 5 * up, 5 * lean * up), string.Join(",", t.At("s r")));
            foreach (string how in new[] { "onlyTranslation", "noRotationOrReflection", "noScale", "noScaleOrReflection" })
            {
                t = Of(Moves("'root':{'rotate':[{},{'time':1,'value':90}],'scale':[{},{'time':1,'x':2,'y':2}]}"), Root + $"{{'name':'arm','parent':'root','x':50,'inherit':'{how}'}}"); t.To("a", 1); var v = t.At("s r"); bool turned = how.StartsWith("noScale"); int size = how == "noRotationOrReflection" ? 2 : 1; // it goes to 0, 100
                Ok("spine: " + how, Farthest(t) < 0.12f && (turned ? Same(v, -5, 100, -5, 120, 5, 120, 5, 100) : Same(v, 0, 100 + 5 * size, 20 * size, 100 + 5 * size, 20 * size, 100 - 5 * size, 0, 100 - 5 * size)), string.Join(",", v));
            }

            // constraints: two bones of 100 reach for 100, 100 with a right angle between them, on the side that is asked for
            string legs = Root + "{'name':'up','parent':'root','length':100,'rotation':10},{'name':'low','parent':'up','x':100,'length':100,'rotation':10},{'name':'goal','parent':'root','x':100,'y':100}", low = "{'name':'s','bone':'low','attachment':'r'}";
            foreach (bool left in new[] { true, false })
            {
                t = Of($",'ik':[{{'name':'k','bones':['up','low'],'target':'goal','bendPositive':{(left ? "true" : "false")}}}]" + Moves("'goal':{'translate':[{},{'time':1,'x':-200}]}"), legs, low); var v = t.At("s r"); Ok("spine: two bones reach", left ? Same(v, 95, 0, 95, 20, 105, 20, 105, 0) : Same(v, 0, 105, 20, 105, 20, 95, 0, 95), string.Join(",", v));
                t.To("a", 1); v = t.At("s r"); Ok("spine: and follow", (left ? Same(v, 0, 95, -20, 95, -20, 105, 0, 105) : Same(v, -105, 0, -105, 20, -95, 20, -95, 0)) && Farthest(t) < 0.12f && t.Told("reaches for a target"), string.Join(",", v));
            }
            t = Of(",'ik':[{'name':'k','bones':['low'],'target':'goal'}]", legs.Replace("'rotation':10", "'rotation':0"), low); Ok("spine: one bone reaches", Same(t.At("s r"), 95, 0, 95, 20, 105, 20, 105, 0));
            t = Of(",'transform':[{'name':'k','bones':['arm'],'target':'goal','mixRotate':0.5,'mixX':0,'mixScaleX':0,'mixShearY':0}]", Root + "{'name':'arm','parent':'root','x':50},{'name':'goal','parent':'root','rotation':180}"); Ok("spine: half of a turn", Same(t.At("s r"), 45, 0, 45, 20, 55, 20, 55, 0) || Same(t.At("s r"), 55, 0, 55, -20, 45, -20, 45, 0), string.Join(",", t.At("s r")));
            string way = "{'name':'default','attachments':{'s':{'r':{'x':10,'width':20,'height':10}},'w':{'w':{'type':'path','lengths':[200,400],'vertexCount':9,'vertices':[0,0,0,0,0,50,0,150,0,200,50,200,150,200,200,200,200,200]}}}}";
            t = Of(",'path':[{'name':'k','bones':['arm'],'target':'w','position':0.25}]" + Moves("", ",'path':{'k':{'position':[{'value':0.25},{'time':1,'value':0.75}]}}"), null, "{'name':'w','bone':'root','attachment':'w'},{'name':'s','bone':'arm','attachment':'r'}", way);
            Ok("spine: up the path", Same(t.At("s r"), -5, 100, -5, 120, 5, 120, 5, 100), string.Join(",", t.At("s r"))); t.To("a", 1); Ok("spine: and along its second half", Same(t.At("s r"), 100, 205, 120, 205, 120, 195, 100, 195) && Farthest(t) < 0.3f, string.Join(",", t.At("s r")) + " " + Farthest(t));

            // a mesh on two bones, deformed while the arm turns
            string mesh = "{'name':'default','attachments':{'s':{'r':{'type':'mesh','uvs':[0,0,1,0,1,1,0,1],'triangles':[0,1,2,0,2,3],'vertices':[0,0,0,10,20,0,10,20],'width':20,'height':10}}}}", bent = ",'animations':{'a':{'bones':{'arm':{'rotate':[{},{'time':1,'value':90}]}},'attachments':{'default':{'s':{'r':{'deform':[{},{'time':1,'offset':2,'vertices':[0,7]}]}}}}}}";
            t = Of(bent, null, null, mesh); Ok("spine: mesh", Same(t.At("s r"), 50, 0, 40, 0, 50, 20, 30, 10)); t.To("a", 1); var d = t.At("s r"); Ok("spine: deformed", Same(d, 50, 0, 50, -17, 30, 0, 40, -20), string.Join(",", d)); Ok("spine: deformed all the time", Farthest(t) < 0.05f, $"{Farthest(t)}"); Ok("spine: one shape", t.C.Shapes.Count == 1);
            // place by place: 0 0 on the root, 20 0 half on both
            mesh = "{'name':'default','attachments':{'s':{'r':{'type':'mesh','uvs':[0,0,1,0,1,1],'triangles':[0,1,2],'vertices':[1,0,0,0,1,2,0,50,0,0.5,1,0,0,0.5,1,1,20,0,1],'width':20,'height':10}}}}"; t = Of(Moves("'arm':{'translate':[{},{'time':1,'y':40}]}"), null, null, mesh); Ok("spine: shares", Same(t.At("s r"), 0, 0, 50, 0, 50, 20)); t.To("a", 1); Ok("spine: half of the way", Same(t.At("s r"), 0, 0, 50, 20, 50, 60), string.Join(",", t.At("s r")));

            // colours, blending, what is shown, the drawing order and events
            string two = "{'name':'s','bone':'arm','attachment':'r','color':'ff000080'},{'name':'u','bone':'arm','blend':'additive'},{'name':'x','bone':'arm','attachment':'r'}", both = "{'name':'default','attachments':{'s':{'r':{'width':20,'height':10}},'u':{'r':{'width':20,'height':10}},'x':{'r':{'width':20,'height':10}}}}";
            t = Of(",'events':{'step':{'int':3}},'animations':{'a':{'slots':{'s':{'rgba':[{'color':'ffffffff'},{'time':1,'color':'00ff0080'}]},'u':{'attachment':[{'time':0.5,'name':'r'}]}},'drawOrder':[{'time':0.25,'offsets':[{'slot':'s','offset':2}]},{'time':0.75}],'events':[{'time':0.5,'name':'step','int':4}]}}", null, two, both);
            Ok("spine: colours at rest are in the picture", t.C.Pictures[(string)t.C.Layers.First(l => (string)l["name"] == "s r")["image"]].Px.Take(4).SequenceEqual(new byte[] { 255, 0, 0, 128 })); Ok("spine: blend", (string)t.C.Layers.First(l => (string)l["name"] == "u r")["blend"] == "add" && t.Alpha("u r") == 0); t.To("a", 0.6f); Ok("spine: shown", t.Alpha("u r") == 1 && t.Alpha("s r") == 0);
            t.To("a", 0.4f); Ok("spine: hidden", t.Alpha("u r") == 0); var order = t.S.DrawOrder.Select(i => t.Rig.Layers[i].Name).ToList(); Ok("spine: order", order.IndexOf("s r bright") > order.IndexOf("x r") && order.IndexOf("x r") > order.IndexOf("u r"), string.Join(",", order)); Ok("spine: all as it was", (float)t.Seen["alpha"] < 0.01f && (float)t.Seen["colour"] < 0.01f && t.Seen["drawingOrderDiffers"] == null); Ok("spine: events", Written(((Map)t.C.Clips["a"])["events"]).Replace(" ", "").Contains("0.5"));
            t = Of(",'animations':{'a':{'slots':{'s':{'rgba2':[{'light':'ff8040ff','dark':'204060'},{'time':1,'light':'000000ff','dark':'ffffff'}]}}}}", null, "{'name':'s','bone':'arm','attachment':'r','color':'ffffffff','dark':'000000'}"); Ok("spine: a tint that turns round is told", t.Told("round") && (float)t.Seen["colour"] > 0.1f);
            t = Of(",'animations':{'a':{'slots':{'s':{'rgba2':[{'light':'000000ff','dark':'ffffff'},{'time':1,'light':'204060ff','dark':'ff8080'}]}}}}", null, "{'name':'s','bone':'arm','attachment':'r','color':'ffffffff','dark':'000000'}"); Ok("spine: light and dark changed round", !t.Told("round") && (float)t.Seen["colour"] < 0.01f);

            // a mask that a clip switches on
            string cut = "{'name':'c','bone':'root'},{'name':'s','bone':'arm','attachment':'r'},{'name':'x','bone':'arm','attachment':'r'}"; both = "{'name':'default','attachments':{'c':{'c':{'type':'clipping','end':'s','vertexCount':4,'vertices':[40,0,60,0,60,10,40,10]}},'s':{'r':{'x':10,'width':20,'height':10}},'x':{'r':{'x':50,'width':20,'height':10}}}}";
            t = Of(",'animations':{'a':{'slots':{'c':{'attachment':[{'time':0.5,'name':'c'}]}}}}", null, cut, both); Ok("spine: mask", (string)t.C.Layers.First(l => (string)l["name"] == "s r")["clip"] == "c mask" && t.C.Layers.First(l => (string)l["name"] == "x r")["clip"] == null && t.Seen["cutByAMaskThatIsOff"] == null);
            int At(float x, float y) { var p = new Raster(t.Rig, i => t.C.Pictures[i]).Draw(t.S, new View { W = t.Rig.Width, H = t.Rig.Height, Scale = 1 }, null); return p.Px[4 * ((int)(t.Y - y) * p.W + (int)(t.X + x)) + 3]; }
            t.To("a", 0.2f); Ok("spine: the mask is open", At(50, 5) == 255 && At(50, 15) == 255); t.To("a", 0.5f); Ok("spine: the mask cuts", At(50, 5) == 255 && At(50, 15) == 0 && At(50, 55) == 255, $"{At(50, 5)} {At(50, 15)} {At(50, 55)}");

            // skins: folders are groups, and what is worn replaces the same part of the default skin
            string Skin(string name, string more = "") => $"{{'name':'{name}','attachments':{{'s':{{'r':{{'path':'r','x':10,'width':20,'height':10}}}}{more}}}}}"; t = Of("", null, "{'name':'s','bone':'arm','attachment':'r'},{'name':'x','bone':'arm','attachment':'q'}", Skin("default") + "," + Skin("hats/red") + "," + Skin("hats/blue") + "," + Skin("coat", ",'x':{'q':{'path':'r','width':20,'height':10}}"));
            Ok("spine: groups", t.Rig.SkinGroups.Select(g => g.Name).SequenceEqual(new[] { "skin", "hats" })); Ok("spine: nothing worn", t.Alpha("s r") == 1 && t.Alpha("s r (hats/red)") == 0); t.S.Wear("hats", "red"); t.S.Update(0); Ok("spine: worn", t.Alpha("s r") == 0 && t.Alpha("s r (hats/red)") == 1 && t.Alpha("s r (hats/blue)") == 0); t.S.Wear("skin", "coat"); t.S.Update(0); Ok("spine: the smaller one wins", t.Alpha("s r (coat)") == 0 && t.Alpha("s r (hats/red)") == 1 && t.Alpha("x q (coat)") == 1);

            // places
            t = Of("", null, null, "{'name':'default','attachments':{'s':{'r':{'x':10,'width':20,'height':10},'p':{'type':'point','x':10,'y':5,'rotation':0},'b':{'type':'boundingbox','vertexCount':3,'vertices':[0,0,10,0,0,10]}}}}"); t.S.Point("p", out float px, out float py, out float angle); Ok("spine: point", Math.Abs(px - t.X - 45) < 0.01f && Math.Abs(t.Y - py - 10) < 0.01f && Math.Abs(angle + 90) < 0.01f, $"{px - t.X} {t.Y - py} {angle}"); Ok("spine: area", t.S.Inside("b", t.X + 47, t.Y - 2) && !t.S.Inside("b", t.X + 53, t.Y - 2));

            // 3.8: numbers of a curve in a row, the short way round, colours with the old names
            t = Of(",'animations':{'a':{'bones':{'arm':{'rotate':[{'angle':170,'curve':0.25,'c2':0,'c3':0.75,'c4':1},{'time':1,'angle':-170}]}},'slots':{'s':{'color':[{'color':'ffffffff'},{'time':1,'color':'ffffff00'}]}}}}", null, null, null, "3.8.99"); t.To("a", 0.5f); Ok("spine 3.8: the short way round", Same(t.At("s r"), 55, 0, 55, -20, 45, -20, 45, 0), string.Join(",", t.At("s r"))); Ok("spine 3.8: colours", Math.Abs(t.Alpha("s r") - 0.5f) < 0.01f);
        }
        static string Written(object o) => o is Map m ? "{" + string.Join(",", m.Select(p => p.key + ":" + Written(p.value))) + "}" : o is System.Collections.IEnumerable e && !(o is string) ? "[" + string.Join(",", e.Cast<object>().Select(Written)) + "]" : Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>Writes the figure of SpineJson as 4.2 does in bytes, with a clip that turns the arm by 90 degrees in a second.</summary>
        static byte[] SpineBytes(string version = "4.2.22")
        {
            var b = new List<byte>(); void N(params double[] v) { foreach (double x in v) b.AddRange(BitConverter.GetBytes((float)x).Reverse()); } void V(params int[] v) { foreach (int x in v) { uint u = (uint)x; while (u > 127) { b.Add((byte)(u & 127 | 128)); u >>= 7; } b.Add((byte)u); } } void S(string s) { V(s.Length + 1); b.AddRange(Encoding.ASCII.GetBytes(s)); }
            b.AddRange(new byte[8]); S(version); N(0, 0, 0, 0, 100); V(0); V(1); S("r");                             // no extras, one shared text
            V(2); S("root"); N(0, 0, 0, 1, 1, 0, 0, 0); V(0, 0); S("arm"); V(0); N(90, 50, 0, 1, 1, 0, 0, 40); V(0, 0);
            V(1); S("s"); V(1); b.AddRange(new byte[] { 255, 255, 255, 255, 255, 255, 255, 255 }); V(1, 0);          // slot, with the attachment r
            V(0, 0, 0, 0); V(1, 0, 1, 1, 0); N(10, 0, 1, 1, 20, 10);                                                 // no constraints, the default skin with a region
            V(0, 0); V(1); S("a"); V(1); V(0); V(1, 1, 1, 0, 2, 0); N(0, 0, 1, 90); V(0);                            // no skins, no events, a clip: no slots, one bone, one timeline
            V(0, 0, 0, 0, 0, 0, 0); return b.ToArray();
        }
        static string Fails(Action a) { try { a(); return ""; } catch (Exception e) when (e is Fail || e is InvalidDataException || e is FormatException) { return e.Message; } }

        static void SpineFiles(string dir)
        {
            string json = SpineJson(dir, ",'animations':{'a':{'bones':{'arm':{'rotate':[{},{'time':1,'value':90}]}}}}"), bytes = Path.Combine(dir, "a.skel"); string one = FromSpine(json).C.Json("x"); File.WriteAllBytes(bytes, SpineBytes()); string why = Fails(() => Ok("spine: bytes and text give the same", FromSpine(bytes).C.Json("x") == one)); Ok("spine: bytes", why == "", why);
            var whole = SpineBytes(); int clear = 0; for (int n = 0; n < whole.Length; n++) { File.WriteAllBytes(bytes, whole.Take(n).ToArray()); if (Fails(() => Spine.Convert(bytes)) != "") clear++; } Ok("spine: cut short anywhere", clear == whole.Length, $"{clear} of {whole.Length}");
            for (int i = 0; i < whole.Length; i++) { var x = (byte[])whole.Clone(); x[i] = 255; File.WriteAllBytes(bytes, x); try { Spine.Convert(bytes); } catch (Exception e) when (e is Fail || e is InvalidDataException || e is FormatException) { } } // ends, and with a message
            File.WriteAllBytes(bytes, SpineBytes("4.3.1")); Ok("spine: 4.3 in bytes", Fails(() => Spine.Convert(bytes)).Contains("JSON")); Ok("spine: too old", Fails(() => Spine.Convert(SpineJson(dir, "", null, "3.5.2"))) != "");
            Ok("spine: no parent", Fails(() => Spine.Convert(SpineJson(dir, "", "{'name':'root'},{'name':'arm','parent':'leg'}"))).Contains("leg")); why = Fails(() => Spine.Convert(SpineJson(dir, ",'animations':{'a':{'bones':{'arm':{'rotate':[{},{'time':10000,'value':90}]}}}}"))); Ok("spine: an endless clip", why.Contains("hour"), why); SpineJson(dir, ""); File.Delete(Path.Combine(dir, "a.atlas")); Ok("spine: no pictures", Fails(() => Spine.Convert(json)).Contains("atlas"));

            // packed: turned by a quarter, with margins, multiplied by its alpha. Upright it is 3 x 2 with the colours 10, 20, 30 above 40, 50, 60
            var page = new Picture(8, 8); void Dot(int x, int y, int v) { int i = 4 * (8 * y + x); page.Px[i] = (byte)(v / 2); page.Px[i + 3] = 128; } Dot(4, 5, 10); Dot(4, 4, 20); Dot(4, 3, 30); Dot(5, 5, 40); Dot(5, 4, 50); Dot(5, 3, 60); Png.Write(Path.Combine(dir, "p.png"), page);
            foreach (string text in new[] { "p.png\nsize:8,8\npma:true\nhead\nbounds:4,3,3,2\noffsets:1,2,6,5\nrotate:90\n", "\np.png\nsize: 8,8\nformat: RGBA8888\nfilter: Linear,Linear\nrepeat: none\npma: true\nhead\n  rotate: true\n  xy: 4, 3\n  size: 3, 2\n  orig: 6, 5\n  offset: 1, 2\n  index: -1\n" })
            {
                var r = Spine.Pack.Read(text, dir).Get("head"); var o = Spine.Cut(r, false); Ok("atlas: upright", o.W == 3 && o.H == 2 && Enumerable.Range(0, 6).All(i => Math.Abs(o.Px[4 * i] - 10 * (i + 1)) <= 1 && o.Px[4 * i + 3] == 128), string.Join(",", o.Px)); o = Spine.Cut(r, true); Ok("atlas: with its margins", o.W == 6 && o.H == 5 && Math.Abs(o.Px[4 * (6 * 1 + 1)] - 10) <= 1 && o.Px[3] == 0, $"{r.Left} {r.Top}");
            }
            Ok("atlas: stays in its folder", Fails(() => Spine.Pack.Read("../p.png\nsize:8,8\nhead\nbounds:0,0,1,1\n", dir)).Contains("outside"));
        }
    }
}
