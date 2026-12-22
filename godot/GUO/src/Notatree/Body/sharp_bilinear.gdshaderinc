// SPDX-License-Identifier: AGPL-3.0-or-later
// Sharp bilinear sampling for a body drawn at a fractional scale (notatree-guo #20,
// notatree-uo RFC-0041 §1). Included by uo_hue_core.gdshaderinc, after get_rgb.
//
// A pixel wholly inside a texel takes that texel; a pixel on a texel edge takes the mix its
// area covers. When the body shrinks, one pixel covers more than a texel and this is plain
// bilinear.
//
// UO art is not colour until it is hued: red is an index into a palette row, and a partial
// hue applies only where the three channels are equal. So the four texels are hued first and
// mixed after, and uo_shade skips its own hueing for these sprites.
//
// Coverage is tested at one half instead of blended. The world passes write depth for every
// pixel they draw, so a soft edge would cut a halo into whatever is drawn behind it.
//
// The same steps are in ordered_world_fragment.glsl.txt and surface_fragment.glsl.txt, which
// are plain GLSL. Change them together.

// Mode byte: bit 5 without the water bit (BodyScale.SharpModeBit).
bool nt_sharp_body(vec4 packed_mode) {
	return (int(floor(packed_mode.b * 255.0 + 0.5)) & 0x60) == 0x20;
}

// Where to sample, in texels from the first texel's centre: inside a texel its own centre, near
// an edge between the two.
vec2 nt_body_at(vec2 texel, vec2 texels_per_pixel) {
	vec2 edge = floor(texel + 0.5);
	vec2 width = clamp(texels_per_pixel, vec2(0.0001), vec2(1.0));
	return edge + clamp((texel - edge) / width, vec2(-0.5), vec2(0.5)) - 0.5;
}

// One texel, hued as uo_shade would and premultiplied.
vec4 nt_body_tap(vec4 c) {
	int mode = int(floor(packed_hue.b * 255.0 + 0.5)) & 0x1F;
	if (mode == HUED || (mode == PARTIAL_HUED && c.r == c.g && c.r == c.b)) {
		float hue = floor(packed_hue.r * 255.0 + 0.5) * 256.0 + floor(packed_hue.g * 255.0 + 0.5);
		c.rgb = get_rgb(c.r, hue);
	}
	return vec4(c.rgb * c.a, c.a);
}

vec4 nt_body_mix(vec2 w, vec4 c00, vec4 c10, vec4 c01, vec4 c11) {
	vec4 c = mix(mix(nt_body_tap(c00), nt_body_tap(c10), w.x), mix(nt_body_tap(c01), nt_body_tap(c11), w.x), w.y);
	return c.a < 0.5 ? vec4(0.0) : vec4(c.rgb / c.a, 1.0);
}

// Resamples `texel`, which holds texture(page, uv), when the sprite is a sharp body. A macro and
// not a function: the headless renderer cannot pass the built-in TEXTURE to one.
#define NT_SHARP_BODY(texel, page, uv) { \
	ivec2 nt_last = textureSize(page, 0) - ivec2(1); \
	vec2 nt_texel = uv * vec2(nt_last + ivec2(1)); \
	vec2 nt_step = fwidth(nt_texel); \
	if (nt_sharp_body(packed_hue)) { \
		vec2 nt_at = nt_body_at(nt_texel, nt_step); \
		ivec2 nt_i = ivec2(floor(nt_at)); \
		texel = nt_body_mix(nt_at - floor(nt_at), \
				texelFetch(page, clamp(nt_i, ivec2(0), nt_last), 0), \
				texelFetch(page, clamp(nt_i + ivec2(1, 0), ivec2(0), nt_last), 0), \
				texelFetch(page, clamp(nt_i + ivec2(0, 1), ivec2(0), nt_last), 0), \
				texelFetch(page, clamp(nt_i + ivec2(1, 1), ivec2(0), nt_last), 0)); \
	} \
}
