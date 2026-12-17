// Lanes and events.
using System;
using System.Linq;
using Skel2D.Cli;

namespace Skel2D.Tests
{
    static partial class Tests
    {
        static void PlayTests()
        {
            // a fade that is cut short by another one goes on from where it was
            string three = Bones + ",\"clips\":{\"u\":{\"length\":1,\"tracks\":{\"a.x\":0}},\"v\":{\"length\":1,\"tracks\":{\"a.x\":50}},\"w\":{\"length\":1,\"tracks\":{\"a.x\":-30}}}";
            var s = Make(three); s.Play("u"); s.Play("v", 0.4f); s.Update(0.2f); float half = At(s, "a", 100, 100)[0]; Near("half way through a fade", half, 125, 0.5f);
            s.Play("w", 0.4f); s.Update(0.0001f); Near("a fade cut short does not jump", At(s, "a", 100, 100)[0], half, 0.5f);
            for (int i = 0; i < 30; i++) s.Update(0.02f); Near("and ends at the newest clip", At(s, "a", 100, 100)[0], 70, 0.01f);
            s.Play("u"); s.Play("v", 5); s.Settle(); Near("settling finishes a fade", At(s, "a", 100, 100)[0], 150, 0.01f);
        }
    }
}
