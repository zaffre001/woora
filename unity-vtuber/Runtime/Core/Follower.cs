// Moves a figure after a face and a voice. The same numbers give the same movement in Unity, in Godot, in the browser and on the command line.
using System;
using System.Collections.Generic;

namespace Woora.Vtuber
{
    /// <summary>Calm when the value rests, quick when it moves: the 1 euro filter of Casiez, Roussel and Vogel.</summary>
    sealed class Smooth
    {
        readonly double calm, quick; double v, speed; bool any;
        public Smooth(double calm, double quick) { this.calm = calm; this.quick = quick; }
        static double Share(double hz, double dt) => 1 / (1 + 1 / (2 * Math.PI * hz * dt));
        public double Next(double to, double dt)
        {
            if (!any) { any = true; return v = to; } if (!(dt > 0)) return v;
            speed += Share(1, dt) * ((to - v) / dt - speed); return v += Share(calm + quick * Math.Abs(speed), dt) * (to - v);
        }
    }

    /// <summary>
    /// The lids. People blink every two or three seconds, and a lid that copies the score of every picture flutters. So an eye is either open or shut here: it shuts
    /// at one score and opens at a lower one, and what lies between changes nothing. Each change is drawn as the same clean movement, at the rate of the screen.
    /// </summary>
    sealed class Lids
    {
        const double Shut = 0.28, Open = 0.5;      // an open eye shuts this far above its own score, and opens once it has lost this share of the way it went
        const double Settle = 1.5, Most = 0.25;    // seconds in which the score of the open eye follows, as when somebody looks down or laughs, and how far at most. Also of one that is only just shut, so that looking down cannot keep it shut
        const double Wink = 0.1;                   // seconds that one eye has to be shut alone, so that a blink that starts unevenly is no wink
        const double Aside = 15;                   // degrees: turned further than this, the far eye is hard to see and does as the near one
        const double Down = 0.07, Up = 0.14;       // seconds that a lid takes
        bool any; double alone; readonly double[] now = new double[2], peak = new double[2], at = new double[2], far = new double[2]; readonly bool[] shut = new bool[2], falling = new bool[2], own = new bool[2];

        /// <summary>One picture of the camera. v: the scores of the person's own left and right eye, 0 to 1. rest: those of the open eyes. yaw: degrees.</summary>
        public void See(double[] v, double[] rest, double yaw, double dt)
        {
            for (int i = 0; i < 2; i++)
            {
                double x = v[i], r = Math.Min(0.5, rest[i]), n = any ? now[i] : r; now[i] = shut[i] && x > r + 1.2 * Shut ? n : Math.Min(r + Most, Math.Max(r, n + (x - n) * Math.Min(1, dt / Settle)));
                far[i] = (x - now[i]) / Shut; own[i] = shut[i] ? far[i] > Open * peak[i] : far[i] > 1;
            }
            any = true; int near = yaw > Aside ? 1 : yaw < -Aside ? 0 : -1;
            for (int i = 0; i < 2; i++) peak[i] = Math.Min(1.5, Math.Max(shut[i] ? peak[i] : 1, far[i])); // no higher, so that a screwed up eye need not open wide again
            if (near >= 0) { shut[0] = shut[1] = own[near]; alone = 0; return; }
            if (own[0] == own[1]) { shut[0] = shut[1] = own[0]; alone = 0; return; }
            if (far[own[0] ? 1 : 0] > Open) { shut[0] = shut[1] = true; alone = 0; return; } // the other one is on its way
            alone += dt; if (alone >= Wink) { shut[0] = own[0]; shut[1] = own[1]; }
        }
        /// <summary>Moves a lid on by dt seconds and gives how far it is shut. A lid that has begun to fall reaches the bottom, however short the blink.</summary>
        public double Step(int i, double dt)
        {
            if (shut[i] && at[i] < 1) falling[i] = true;
            double a = at[i] = Math.Min(1, Math.Max(0, at[i] + (falling[i] || shut[i] ? dt / Down : -dt / Up))); if (a == 1) falling[i] = false; return a * a * (3 - 2 * a);
        }
    }

    /// <summary>
    /// Give it every picture of a face with See, what is heard with Hear, and call Step before each Skel.Update. Until it has seen a face for half a second, and after Recenter, it takes how the person sits as looking straight ahead.
    /// While it follows, it takes the place of what clips do with the same controls and channels, and the rest of the clips plays on. When the face is gone, it hands them back softly.
    /// </summary>
    public sealed class Follower
    {
        // what is kept of a face, smoothed. The first seven and the brows are measured from how the person sits
        const int Yaw = 0, Pitch = 1, Roll = 2, X = 3, Y = 4, LookX = 5, LookY = 6, Brow = 7, BrowL = 8, BrowR = 9, Jaw = 10, Smile = 11, Wide = 12, Round = 13, Puff = 14, Kept = 15;
        static readonly (double calm, double quick)[] feel = { (1.2, 0.04), (1.2, 0.04), (1.2, 0.04), (1, 0.1), (1, 0.1), (2, 2), (2, 2), (2, 2), (2, 2), (2, 2), (6, 2), (2, 2), (4, 2), (4, 2), (2, 2) };
        // and of a body. The first four are measured from how the person stands; a hand is where it is, and is not
        const int BYaw = 0, BRoll = 1, BX = 2, BY = 3, Centred = 4, HandLX = 4, HandLY = 5, HandRX = 6, HandRY = 7, HandLRot = 8, HandRRot = 9, HandLGrip = 10, HandRGrip = 11, FingersL = 12, FingersR = 17, BKept = 22;
        static readonly (double calm, double quick)[] frame = { (1.2, 0.04), (1.2, 0.04), (1, 0.1), (1, 0.1), (1, 0.5), (1, 0.5), (1, 0.5), (1, 0.5), (2, 2), (2, 2), (3, 2), (3, 2),
            (3, 2), (3, 2), (3, 2), (3, 2), (3, 2), (3, 2), (3, 2), (3, 2), (3, 2), (3, 2) };   // each finger as the grip
        const double Square = 0.95;                // a tracker without depth: shoulders this much of the width they stood at still count as square, so leaning back a little turns nothing
        const double Sided = 5;                    // and degrees the head must be turned to say which way the body is
        static readonly int BrowDownL = Face.Find("browDownLeft"), BrowDownR = Face.Find("browDownRight"), BrowUp = Face.Find("browInnerUp"), BrowOutL = Face.Find("browOuterUpLeft"), BrowOutR = Face.Find("browOuterUpRight"), BlinkL = Face.Find("eyeBlinkLeft"), BlinkR = Face.Find("eyeBlinkRight"),
            InL = Face.Find("eyeLookInLeft"), InR = Face.Find("eyeLookInRight"), OutL = Face.Find("eyeLookOutLeft"), OutR = Face.Find("eyeLookOutRight"), DownL = Face.Find("eyeLookDownLeft"), DownR = Face.Find("eyeLookDownRight"), UpL = Face.Find("eyeLookUpLeft"), UpR = Face.Find("eyeLookUpRight"),
            JawOpen = Face.Find("jawOpen"), SmileL = Face.Find("mouthSmileLeft"), SmileR = Face.Find("mouthSmileRight"), StretchL = Face.Find("mouthStretchLeft"), StretchR = Face.Find("mouthStretchRight"), Pucker = Face.Find("mouthPucker"), Funnel = Face.Find("mouthFunnel"), CheekPuff = Face.Find("cheekPuff");

        public const float Forget = 0.6f;          // seconds without a face until the figure is let go
        public const float Hold = 3;               // and for how long instead, when it was turned away: a tracker sees no face in a profile, and the figure is to stay turned, not snap to the front
        const double Turned = 35;                  // degrees of yaw from which a face that goes missing counts as having turned away rather than left
        const double Soft = 0.15, Settled = 0.4;   // how softly it takes over and hands back, and when it has fully taken over
        const double Lips = 0.04, Vowel = 0.08;    // seconds: how softly the mouth follows a voice, which comes in pieces, and how softly its form does
        const double Speaks = 0.1, Pause = 0.5, Pass = 0.1; // a voice this far open speaks, until it has been quiet for this many seconds. And how softly the mouth passes from the camera to the voice and back

        public readonly FollowMap Map;
        public bool Mirror; public float Strength;
        /// <summary>Whether a face is being followed, and whether it is known how the person sits.</summary>
        public bool Following { get; private set; }
        public bool Ready => centred;
        /// <summary>Whether a body is being followed. A body and a face are lost and found on their own, so an arm may go on following while the face is away, and the other way round.</summary>
        public bool Watching { get; private set; }
        /// <summary>Whether each of the figure's hands is being followed. The mirror is in them: the figure's left follows the person's right.</summary>
        public bool HandL => Mirror ? sawR : sawL;
        public bool HandR => Mirror ? sawL : sawR;
        /// <summary>What was made of the last picture, by the numbers in Signals. The lids are moved on by Step.</summary>
        public readonly float[] Signal = new float[Signals.Count];
        /// <summary>
        /// Called at the end of Step for each link that picks and has landed on another value in it: its name and the whole number it gives now. A switch gives 1 and 0 again,
        /// a toggle where it was put, steps their band, so that a host can act on a gesture, as with a sound or another scene. Also a switch that only opens others, which moves
        /// nothing of its own. A link that stops listening, as when its hand leaves, goes back to 0 and says so. Release says nothing: after it, everything is 0.
        /// </summary>
        public event Action<string, int> Picked;

        // One link as it stands. On: what it waits on is there, or a toggle holds it on. To: what it gives this frame, before it is eased in. Pressed: whether a switch is past its
        // threshold; Latched: where a toggle was put. At: the band of a link of steps; Want and Pending: the band or the side it is on its way to, and how long it has stood there.
        // Worn: the option a link that wears last put on, -1 for none yet. Stamp: the tick it was settled in, as a gate is settled before the links that wait on it. Said: what Picked last told of it.
        sealed class Held { public Link Link; public bool On, Pressed, Latched; public double Value, Share, For, To, Pending; public int[] Over; public int Worn = -1, At, Want, Stamp = -1, Said; }
        readonly Held[] links; readonly Dictionary<Link, Held> held = new Dictionary<Link, Held>(); int tick; readonly List<Held> picked = new List<Held>(); readonly Smooth[] filters = new Smooth[Kept]; readonly Lids lids = new Lids();
        readonly double[] raw = new double[Kept], sum = new double[Kept], zero = new double[Kept], f = new double[Kept], rest = new double[2], eyes = new double[2];
        readonly Smooth[] bfilters = new Smooth[BKept];
        readonly double[] braw = new double[BKept], bsum = new double[BKept], bzero = new double[BKept], b = new double[BKept];
        bool bcentred, sawL, sawR; int bcount, bside; double bseen, blost, bunit, lostL = 1e9, lostR = 1e9;
        bool centred; int count; double seen, lost, since = 1e9, heard = 1e9, quiet = 1e9, open, form, lips, vowel, lead; Rig rig; string[] over = new string[0]; double[] hide;
        readonly HashSet<string> groups = new HashSet<string>();   // the skin groups of the rig, so that a link may wear one without the rig having to have it

        public Follower(FollowMap map)
        {
            if (!map.Ok) throw new ArgumentException("the follow file has errors:\n" + string.Join("\n", map.Issues));
            Map = map; Mirror = map.Mirror; Strength = map.Strength; links = new Held[map.Links.Count]; for (int i = 0; i < links.Length; i++) { var l = map.Links[i]; held[l] = links[i] = new Held { Link = l, At = l.Rest, Want = l.Rest }; }
            for (int i = 0; i < Kept; i++) filters[i] = new Smooth(feel[i].calm, feel[i].quick);
            for (int i = 0; i < BKept; i++) bfilters[i] = new Smooth(frame[i].calm, frame[i].quick);
        }
        /// <summary>Takes how the person sits and stands from now on as looking straight ahead.</summary>
        public void Recenter() { centred = false; seen = 0; count = 0; bcentred = false; bseen = 0; bcount = 0; }

        static double Ramp(double v, double lo, double hi) => Math.Min(1, Math.Max(0, (v - lo) / (hi - lo)));
        static double Clamp(double v, double lo, double hi) => double.IsNaN(v) ? lo : Math.Min(hi, Math.Max(lo, v));

        /// <summary>Whether the last face was turned so far that losing it means it turned away. Then the figure is held where it stands, for Hold seconds instead of Forget.</summary>
        public bool Away => centred && Math.Abs(f[Yaw]) > Turned;

        /// <summary>One picture of the tracker, with no body in it.</summary>
        public void See(Face face, float dt) => See(face, null, dt);

        /// <summary>One picture of the tracker. dt: seconds since the one before. Null, or a face that is not Seen: nobody is there. The body is read whether or not the face is, and the other way round.</summary>
        public void See(Face face, Body body, float dt)
        {
            since = 0; Watch(body, dt > 0 ? dt : 1 / 30.0);
            if (face == null || !face.Seen) { lost += dt > 0 ? dt : 1 / 30.0; if (lost > (Away ? Hold : Forget)) Following = false; return; }
            lost = 0; Following = true; var s = face.Shapes;
            raw[Yaw] = face.Yaw; raw[Pitch] = face.Pitch; raw[Roll] = face.Roll; raw[X] = face.X; raw[Y] = face.Y;
            raw[LookX] = ((double)s[OutL] - s[InL] + s[InR] - s[OutR]) / 2; raw[LookY] = ((double)s[DownL] + s[DownR] - s[UpL] - s[UpR]) / 2;
            raw[Brow] = s[BrowUp] - ((double)s[BrowDownL] + s[BrowDownR]) / 2; raw[BrowL] = (double)s[BrowUp] - s[BrowDownL] + 0.5 * s[BrowOutL]; raw[BrowR] = (double)s[BrowUp] - s[BrowDownR] + 0.5 * s[BrowOutR];
            raw[Jaw] = s[JawOpen]; raw[Smile] = ((double)s[SmileL] + s[SmileR]) / 2; raw[Wide] = ((double)s[StretchL] + s[StretchR]) / 2; raw[Round] = Math.Max(s[Pucker], s[Funnel]); raw[Puff] = s[CheekPuff];
            eyes[0] = s[BlinkL]; eyes[1] = s[BlinkR];
            if (!centred)
            {
                if (seen == 0) { count = 0; Array.Clear(sum, 0, Kept); } count++; seen += dt > 0 ? dt : 1e-3;
                for (int i = 0; i < 2; i++) rest[i] = count == 1 ? eyes[i] : Math.Min(rest[i], eyes[i]); // open, even if a blink falls into this half second
                for (int i = 0; i < Kept; i++) { sum[i] += raw[i]; zero[i] = sum[i] / count; } centred = seen >= 0.5;
            }
            for (int i = 0; i < Kept; i++) { f[i] = filters[i].Next(raw[i], dt); if (i <= BrowR) f[i] -= zero[i]; }
            lids.See(eyes, rest, f[Yaw], dt); // not smoothed: that would come late and cut the top off a short blink
            float side = Mirror ? -1 : 1; Signal[Signals.Yaw] = side * (float)f[Yaw]; Signal[Signals.Pitch] = (float)f[Pitch]; Signal[Signals.Roll] = side * (float)f[Roll]; Signal[Signals.X] = side * (float)f[X]; Signal[Signals.Y] = (float)f[Y];
            Signal[Signals.LookX] = side * (float)f[LookX]; Signal[Signals.LookY] = (float)f[LookY]; Signal[Signals.Brow] = (float)f[Brow]; Signal[Signals.BrowL] = (float)f[Mirror ? BrowR : BrowL]; Signal[Signals.BrowR] = (float)f[Mirror ? BrowL : BrowR];
            Signal[Signals.Smile] = (float)Ramp(f[Smile], zero[Smile] + 0.12, zero[Smile] + 0.65); Signal[Signals.Puff] = (float)Ramp(f[Puff], zero[Puff] + 0.15, zero[Puff] + 0.7);
        }
        /// <summary>
        /// The body half of one picture. A body is measured in shoulder widths and arm lengths, so that sitting nearer or further from the camera changes nothing, and
        /// how the person stands in the first half second counts as square to the camera. Which way the body is turned is read from the depth of the two shoulders. A
        /// tracker without depth gives none, and then Turn reads it from how narrow the shoulders have become.
        /// </summary>
        void Watch(Body body, double dt)
        {
            if (body == null || !body.Seen) { blost += dt; if (blost > Forget) { Watching = false; sawL = sawR = false; } return; }
            blost = 0; Watching = true;
            lostL = body.HandL ? 0 : lostL + dt; lostR = body.HandR ? 0 : lostR + dt;
            if (body.HandL) sawL = true; else if (lostL > Forget) sawL = false;
            if (body.HandR) sawR = true; else if (lostR > Forget) sawR = false;

            float lx = body.X(Body.ShoulderL), ly = body.Y(Body.ShoulderL), rx = body.X(Body.ShoulderR), ry = body.Y(Body.ShoulderR);
            // the person's own left shoulder stands on the right of the camera's picture, so the line is read from the right one to the left one.
            // Turning to the right of the picture takes the body's front that way, which brings the right shoulder toward the camera and the left one behind, as yaw does for the head
            double dx = lx - rx, dy = ly - ry, dz = body.Z(Body.ShoulderR) - body.Z(Body.ShoulderL);
            double wide = Math.Sqrt(dx * dx + dy * dy); if (wide < 1e-4) wide = 1e-4;
            if (!bcentred)
            {
                if (bseen == 0) { bcount = 0; bunit = 0; Array.Clear(bsum, 0, BKept); } bcount++; bseen += dt > 0 ? dt : 1e-3;
                bunit += (wide - bunit) / bcount;   // the width the shoulders stood at, square to the camera
            }
            // A body is measured against the width it stood at, not the width it is turned to. Turning foreshortens the line between the shoulders --
            // at 60 degrees it is half as wide -- and dividing by that instead would slide the figure further the further it turned, without it having moved.
            bool flat = body.Z(Body.ShoulderL) == 0 && body.Z(Body.ShoulderR) == 0;
            braw[BYaw] = flat ? Turn(wide) : Clamp(Math.Atan2(dz, dx) * 180 / Math.PI, -90, 90);   // past 90 the shoulders cross in the picture and the angle turns back on itself
            braw[BRoll] = Math.Atan2(dy, dx) * 180 / Math.PI;
            braw[BX] = 100 * (lx + rx) / 2 / bunit; braw[BY] = 100 * (ly + ry) / 2 / bunit;
            Hand(body, true, HandLX, HandLRot, HandLGrip); Hand(body, false, HandRX, HandRRot, HandRGrip);

            if (!bcentred)
            {
                for (int i = 0; i < Centred; i++) { bsum[i] += braw[i]; bzero[i] = bsum[i] / bcount; } bcentred = bseen >= 0.5;
            }
            for (int i = 0; i < BKept; i++) { b[i] = bfilters[i].Next(braw[i], dt); if (i < Centred) b[i] -= bzero[i]; }

            float side = Mirror ? -1 : 1; int oL = Mirror ? HandRX : HandLX, oR = Mirror ? HandLX : HandRX;
            Signal[Signals.BodyYaw] = side * (float)b[BYaw]; Signal[Signals.BodyRoll] = side * (float)b[BRoll];
            Signal[Signals.BodyX] = side * (float)b[BX]; Signal[Signals.BodyY] = (float)b[BY];
            Signal[Signals.HandLX] = side * (float)b[oL]; Signal[Signals.HandLY] = (float)b[oL + 1];
            Signal[Signals.HandRX] = side * (float)b[oR]; Signal[Signals.HandRY] = (float)b[oR + 1];
            Signal[Signals.HandLRot] = side * (float)b[Mirror ? HandRRot : HandLRot]; Signal[Signals.HandRRot] = side * (float)b[Mirror ? HandLRot : HandRRot];
            Signal[Signals.GripL] = (float)b[Mirror ? HandRGrip : HandLGrip]; Signal[Signals.GripR] = (float)b[Mirror ? HandLGrip : HandRGrip];
            for (int k = 0; k < Body.Fingers; k++) { Signal[Signals.ThumbL + k] = (float)b[(Mirror ? FingersR : FingersL) + k]; Signal[Signals.ThumbR + k] = (float)b[(Mirror ? FingersL : FingersR) + k]; }
        }
        /// <summary>
        /// How far a body is turned, from a tracker that gives no depth. A line seen from the side is shorter, so the shoulders at a share of the width they stood at are turned
        /// by the angle whose cosine that share is. That says how far, never which way: the side is the one the head is turned to, as somebody who turns rarely leaves the head
        /// behind, and it is kept while the body stays turned, also while the face is away. Until the head has said a side, the body counts as square. Sitting further from the
        /// camera narrows the shoulders as well, so a little narrower still counts as square.
        /// </summary>
        double Turn(double wide)
        {
            if (!(bunit > 0)) return 0;
            double far = Math.Acos(Math.Min(1, wide / (bunit * Square))) * 180 / Math.PI;
            if (far == 0) { bside = 0; return 0; }
            if (Following && centred && Math.Abs(f[Yaw]) > Sided) bside = Math.Sign(f[Yaw]);
            return bside * far;
        }
        /// <summary>One hand: where the wrist stands from its own shoulder, in arm lengths, so a long arm and a short one reach the same 1.</summary>
        void Hand(Body body, bool left, int at, int rot, int grip)
        {
            int s = left ? Body.ShoulderL : Body.ShoulderR, w = left ? Body.WristL : Body.WristR;
            // An arm pointing at the camera is barely any arm in the picture, and a wrist a hair beside its shoulder would read as an arm held all the way out.
            // So it counts as no shorter than the shoulders were wide, which an arm is longer than: held at the camera, the hand stays by the shoulder
            double arm = Math.Max(body.Arm(left), bunit); if (arm < 1e-4) arm = 1e-4;
            // and kept inside what a hand is said to reach
            braw[at] = Clamp((body.X(w) - body.X(s)) / arm, -2, 2); braw[at + 1] = Clamp((body.Y(w) - body.Y(s)) / arm, -2, 2);
            braw[rot] = left ? body.WristLRot : body.WristRRot; braw[grip] = Math.Min(1, Math.Max(0, left ? body.GripL : body.GripR));
            var fingers = left ? body.FingersL : body.FingersR; int at0 = left ? FingersL : FingersR;
            for (int k = 0; k < Body.Fingers; k++) braw[at0 + k] = Math.Min(1, Math.Max(0, fingers[k]));
        }

        double FaceTalk => Ramp(f[Jaw], Math.Max(0.04, zero[Jaw] + 0.03), 0.5);
        double FaceForm => Ramp(f[Wide], zero[Wide] + 0.1, zero[Wide] + 0.5) - Ramp(f[Round], zero[Round] + 0.15, zero[Round] + 0.7);

        /// <summary>What a voice says about the mouth, as from LipSync. open: 0 shut to 1 wide open. form: -1 round as in "oo" to 1 wide as in "ee". It lasts a quarter of a second, so call it all the time.</summary>
        public void Hear(float open, float form) { heard = 0; this.open = Math.Min(1, Math.Max(0, open)); this.form = Math.Min(1, Math.Max(-1, form)); }

        /// <summary>Puts everything on the figure, dt seconds later. To be called for every frame that is drawn, before Skel.Update, also between two pictures of the tracker.</summary>
        public void Step(Skel skel, float dt)
        {
            if (!(dt > 0)) dt = 0; since += dt; heard += dt; if (since > 1) { Following = false; Watching = false; sawL = sawR = false; } // a tracker that has fallen silent
            if (rig != skel.Rig) Bind(skel.Rig);
            double left = lids.Step(0, dt), right = lids.Step(1, dt); Signal[Signals.LidL] = (float)(Mirror ? right : left); Signal[Signals.LidR] = (float)(Mirror ? left : right); // the figure's right is on the left of the screen, where a mirror shows your left
            bool voice = heard < 0.25 && Map.Mouth != FollowMap.Mouths.Face, mouth = Following && Map.Mouth != FollowMap.Mouths.Voice; Mouth(voice, mouth, dt);
            double k = 1 - Math.Exp(-dt / Soft); Array.Clear(hide, 0, hide.Length); tick++;
            foreach (var h in links) Settle(h, voice, mouth, dt);
            foreach (var h in links)
            {
                h.For = h.On ? h.For + dt : 0; bool full = h.For > Settled;
                double to = h.To; h.Value = full || h.Link.Picks ? to : h.Value + k * (to - h.Value); h.Share = full ? 1 : h.Share + k * ((h.On ? 1 : 0) - h.Share); if (!h.On && h.Share < 1e-3) { h.Share = 0; h.Value = 0; }
                if (h.Link.Wear != null) { if (h.On || h.Worn >= 0) Dress(skel, h); } else if (rig.Targets.ContainsKey(h.Link.Name)) skel.Set(h.Link.Name, (float)h.Value);   // a link that was never on leaves its group as it found it
                foreach (int i in h.Over) hide[i] = Math.Max(hide[i], h.Share);
                if (h.Link.Picks && (int)Math.Round(h.Value) != h.Said) { h.Said = (int)Math.Round(h.Value); picked.Add(h); }
            }
            for (int i = 0; i < over.Length; i++) skel.Cover(over[i], (float)hide[i]);
            if (picked.Count == 0) return;
            var all = picked.ToArray(); picked.Clear();   // told once the figure is all set, and a host that acts on one may step again
            foreach (var h in all) Picked?.Invoke(h.Link.Name, h.Said);
        }
        /// <summary>The mouth, from the camera and the voice. Who speaks is moved by the voice, and else by the camera: never by whichever says more at the moment, as the camera comes later than the sound, so that each syllable would open the mouth twice.</summary>
        void Mouth(bool voice, bool mouth, double dt)
        {
            double Near(double seconds) => 1 - Math.Exp(-dt / seconds);
            quiet = voice && open > Speaks ? 0 : quiet + dt; bool leads = voice && (!mouth || quiet < Pause);
            lips += ((voice ? open : 0) - lips) * Near(Lips); vowel += ((voice ? form : 0) - vowel) * Near(Vowel);
            lead += ((leads ? 1 : 0) - lead) * Near(Pass); if (!leads && lead < 1e-3) lead = 0;
            double talk = mouth ? FaceTalk : 0, shape = mouth ? FaceForm : 0;
            Signal[Signals.Talk] = (float)(talk + lead * (lips - talk)); Signal[Signals.MouthForm] = (float)(shape + lead * (1 - Math.Abs(shape)) * vowel); // the camera sees the form better than the voice tells it, so the voice only fills in
        }
        /// <summary>Whether what a link waits on is there now. Each of the five is let go of on its own, so a hand that leaves the picture takes only its own arm back to the clips.</summary>
        bool Has(Signals.From from, bool voice, bool mouth)
        {
            switch (from)
            {
                case Signals.From.Voice: return voice || mouth;
                case Signals.From.Body: return Watching;
                case Signals.From.HandL: return Watching && HandL;
                case Signals.From.HandR: return Watching && HandR;
                default: return Following;
            }
        }

        /// <summary>Puts on the skin option that a link has landed on, but only when that is another than it put on last. So the game may put on an option of the group itself,
        /// as from a key that changes the outfit, and it stays until the link picks again. A group the rig does not have is left alone, as a control it does not have is.</summary>
        void Dress(Skel skel, Held h)
        {
            if (!groups.Contains(h.Link.Name)) return;
            var (min, _) = h.Link.Reach(); var w = h.Link.Wear; int i = (int)Math.Round(h.Value - min); i = i < 0 ? 0 : i >= w.Length ? w.Length - 1 : i;
            if (i == h.Worn) return; h.Worn = i; skel.Wear(h.Link.Name, w[i]);
        }
        /// <summary>The signal a link goes by: turned round when it says so, and its size alone when it says either, so a head turned the other way reads the same.</summary>
        float Of(Link l) { float v = l.Negate ? -Signal[l.Signal] : Signal[l.Signal]; return l.Either ? Math.Abs(v) : v; }

        /// <summary>
        /// What a link gives this frame. It listens while what it reads is there and every switch it waits on is on: a gate is shut while what the gate reads is away,
        /// since its signal then still holds what it last was. A link that does not listen gives 0, but a toggle keeps where it was put. The gates are settled first.
        /// </summary>
        void Settle(Held h, bool voice, bool mouth, double dt)
        {
            if (h.Stamp == tick) return; h.Stamp = tick; var l = h.Link; bool open = true;
            if (l.With != null) foreach (var g in l.With) { var o = held[g]; Settle(o, voice, mouth, dt); open &= o.To > 0.5; }
            bool there = Has(Signals.Source(l.Signal), voice, mouth);
            if (l.How == Link.Way.Switch) Press(h, there, open, dt); else if (l.How == Link.Way.Steps) Walk(h, there, dt);
            h.On = there || l.Toggle && h.Latched;
            h.To = l.Toggle ? (h.Latched ? 1 : 0) : there && open ? Value(h) : 0;
        }
        /// <summary>
        /// A switch: on from Above, off again from Below, once the signal has stood past it for Hold seconds. It follows its signal while its gates are shut, so that a fist
        /// made with the arm down is on the moment the arm goes out. A toggle changes over each time it goes on with its gates open, and keeps where it was while its hand is
        /// away, so that a hand coming back as a fist is no second press.
        /// </summary>
        void Press(Held h, bool there, bool open, double dt)
        {
            var l = h.Link; if (!there) { if (!l.Toggle) h.Pressed = false; h.Pending = 0; return; }
            bool want = Of(l) > (h.Pressed ? l.Below : l.Above);
            if (want == h.Pressed) { h.Pending = 0; return; }
            h.Pending += dt; if (h.Pending < l.Hold) return;
            h.Pressed = want; h.Pending = 0; if (want && l.Toggle && open) h.Latched = !h.Latched;
        }
        /// <summary>Which band of a link of steps the signal stands in, counted from the one that holds 0. It takes slack past a step to leave a band, so a signal resting on one
        /// does not flutter between two, and Hold seconds in the new band. Back to the band of 0 while what it reads is away.</summary>
        void Walk(Held h, bool there, double dt)
        {
            var l = h.Link; if (!there) { h.At = h.Want = l.Rest; h.Pending = 0; return; }
            float v = Of(l); var s = l.Steps; int at = h.At;
            while (at < s.Length && v > s[at] + l.Slack) at++;
            while (at > 0 && v < s[at - 1] - l.Slack) at--;
            if (at == h.At) { h.Want = at; h.Pending = 0; return; }
            if (at != h.Want) { h.Want = at; h.Pending = 0; }
            h.Pending += dt; if (h.Pending >= l.Hold) { h.At = at; h.Pending = 0; }
        }
        double Value(Held h)
        {
            var l = h.Link; double v = Of(l);
            switch (l.How)
            {
                case Link.Way.Bend: return l.Most * Math.Tanh(Strength * v / l.Full); // never past what is drawn, and no hard stop
                case Link.Way.Ramp: return l.From + (l.To - l.From) * Ramp(v, l.Low, l.High);
                case Link.Way.Switch: return h.Pressed ? 1 : 0;
                case Link.Way.Steps: return h.At - l.Rest;
                default: return v;
            }
        }

        /// <summary>What a link, by its number in Map.Links, puts on the figure now.</summary>
        public float Given(int link) => (float)links[link].Value;

        /// <summary>What each link hides of the clips: its control or channel, the channels that this control drives, and other controls that drive one of them, such as the blink of a clip when the lids follow a face.</summary>
        void Bind(Rig r)
        {
            rig = r; groups.Clear(); foreach (var g in r.SkinGroups) groups.Add(g.Name); foreach (var h in links) h.Worn = -1;
            var names = new Dictionary<int, string>(); foreach (var t in r.Targets) names[t.Value] = t.Key; var all = new List<string>(); var place = new Dictionary<string, int>();
            foreach (var h in links)
            {
                var mine = new HashSet<string>(); if (r.Targets.TryGetValue(h.Link.Name, out int at))
                {
                    var moved = new HashSet<int> { at }; mine.Add(h.Link.Name); var c = r.Controls.Find(x => x.Name == h.Link.Name); if (c != null) foreach (var d in c.Drive) moved.Add(d.channel);
                    foreach (int ch in moved) if (names.TryGetValue(ch, out var n)) mine.Add(n);
                    foreach (var o in r.Controls) if (o.Drive.Exists(d => moved.Contains(d.channel))) mine.Add(o.Name);
                }
                var list = new List<int>(); foreach (var n in mine) { if (!place.TryGetValue(n, out int i)) { i = place[n] = all.Count; all.Add(n); } list.Add(i); } h.Over = list.ToArray();
            }
            over = all.ToArray(); hide = new double[over.Length];
        }

        /// <summary>Lets go of the figure at once, as when the follower is switched off.</summary>
        public void Release(Skel skel)
        {
            Following = false; Watching = false; sawL = sawR = false;
            foreach (var h in links) { h.Value = h.Share = h.For = h.To = h.Pending = 0; h.Said = 0; h.Pressed = h.Latched = false; h.At = h.Want = h.Link.Rest; if (h.Link.Wear != null) { if (h.Worn >= 0) Dress(skel, h); h.Worn = -1; } else if (skel.Rig.Targets.ContainsKey(h.Link.Name)) skel.Set(h.Link.Name, 0); }
            foreach (var n in over) if (skel.Rig.Targets.ContainsKey(n)) skel.Cover(n, 0);
        }
    }
}
