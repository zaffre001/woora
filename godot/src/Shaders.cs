// What draws a layer. Everything but multiply and screen goes through one shader, so a figure with a one-page atlas is one draw call.
using System.Collections.Generic;

namespace Woora.Godot
{
    /// <summary>Plain: normal and add. Godot has no blend state for screen, so it takes two passes: Dim lets as much of what is below through as screen would, and Plain adds the light.</summary>
    enum Mix { Plain, Multiply, Dim }

    static class Shaders
    {
        // CUSTOM0.xy: this point in the picture that clips, or x = -1 for none. z: what is added to the colour, as one number 0xrrggbb. w: 1 marks a layer that covers nothing (add, and the light of screen), and 2 more one that is seen outside of the picture that clips.
        // CUSTOM1: what the colour is multiplied with. COLOR: the modulate of the node and of those above it.
        const string Body = @"
uniform sampler2D clip_page : filter_linear_mipmap;
varying flat vec4 tint; varying flat vec4 glow; varying flat vec4 shade; varying flat float away; varying vec2 hole;
void vertex() {
	shade = COLOR; tint = CUSTOM1; hole = CUSTOM0.xy; away = step(1.5, CUSTOM0.w);
	glow = vec4(floor(CUSTOM0.z / 65536.0), floor(mod(CUSTOM0.z, 65536.0) / 256.0), mod(CUSTOM0.z, 256.0), 255.0 * (CUSTOM0.w - 2.0 * away)) / 255.0;
}
void fragment() {
	vec4 c = texture(TEXTURE, UV); float mask = textureGrad(clip_page, hole, dFdx(hole), dFdy(hole)).a;
	if (hole.x > -0.5) c.a *= away > 0.5 ? 1.0 - mask : mask;
	c.rgb = clamp(c.rgb * tint.rgb + glow.rgb, 0.0, 1.0) * shade.rgb; c.a *= tint.a * shade.a;
	";
        static readonly string[] ends =
        {
            "COLOR = vec4(c.rgb * c.a, c.a * (1.0 - glow.a));",
            "COLOR = vec4(mix(vec3(1.0), c.rgb, c.a), 1.0);",
            "COLOR = vec4(1.0 - c.rgb * c.a, 1.0);"
        };
        static readonly Dictionary<Mix, Rid> made = new Dictionary<Mix, Rid>();

        public static Rid Of(in Variant server, Mix mix)
        {
            if (made.TryGetValue(mix, out var r)) return r; using var v = Gd.Call(server, "shader_create"); r = made[mix] = v.Rid;
            Gd.Do(server, "shader_set_code", r, "shader_type canvas_item;\nrender_mode unshaded, " + (mix == Mix.Plain ? "blend_premul_alpha" : "blend_mul") + ";" + Body + ends[(int)mix] + "\n}\n"); return r;
        }
        public static void Free() { if (made.Count == 0) return; var s = Gd.Singleton("RenderingServer"); foreach (var r in made.Values) Gd.Do(s, "free_rid", r); made.Clear(); }
    }
}
