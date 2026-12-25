namespace HowdySim.Game;

/// <summary>
/// All GLSL in one place, compiled with shaderc when the game starts. Nothing is loaded from image files: brick, boards,
/// cobbles, shingles, grass and water are worked out in the shaders from where the surface is.
/// </summary>
public static class Shaders
{
    public const int MaxLights = 64;

    const string Common = """
#version 450
layout(set=0,binding=0) uniform F {
  mat4 VP; mat4 SVP;
  vec4 Right; vec4 Up; vec4 Fwd; vec4 Eye;       // Right.w whether wet ground mirrors, Up.w test number, Fwd.w half depth range, Eye.w half height
  vec4 SunDir; vec4 SunCol; vec4 SkyCol; vec4 GndCol; // SunCol.w how high the rivers stand
  vec4 Tim;                                      // seconds, hour, greenness of the year, bare-branch amount
  vec4 Wind;                                     // x, y, strength, cloud cover
  vec4 Wet;                                      // rain, fog, dust, lightning
  vec4 Scr;                                      // w, h, 1/w, 1/h
  vec4 Ply;                                      // player x, y, z, inside?
  vec4 Box;                                      // footprint of the building the player is in
  vec4 FogCol;
  vec4 Misc;                                     // light count, shadow texel in metres, cloud drift x, y
  vec4 LP[64]; vec4 LC[64];
  uvec4 LT[720];                                 // which of them reach each square of the picture: 48 across, 30 down, two squares to a vector
  vec4 Rt; mat4 Old; vec4 Rn; uvec4 Rs[2];      // which light goes by rays: lamps, sun, mirrors, bounced; the last picture's view; number of the picture, whether there was one before, metres a dot, width of the sun
};
layout(set=0,binding=1) uniform sampler2DShadow ShadowT;
layout(set=0,binding=2) uniform sampler2D HeightT;
layout(set=0,binding=3) uniform sampler2D CtlT;
layout(set=0,binding=4) uniform sampler2D CoarseT;
layout(set=0,binding=5) uniform sampler2D GlyphT;
layout(set=0,binding=6) uniform sampler2D ColorT;
layout(set=0,binding=7) uniform sampler2D NormalT;
layout(set=0,binding=8) uniform sampler2D DepthT;
layout(set=0,binding=9) uniform sampler2D BloomT;
layout(set=0,binding=10) uniform sampler2D LdrT;
layout(set=0,binding=12) uniform sampler2D MirrorT;
layout(set=0,binding=11) uniform sampler2D NoiseT; // a square of chance that wraps, 512 numbers a side
layout(push_constant) uniform PC { vec4 A; vec4 B; } pc;
const float S = 1024.0; // the square of country on the card, which wraps
float sat(float x) { return clamp(x, 0.0, 1.0); }
vec3 lin(vec3 c) { return c * c * (c * 0.305306011 + 0.682171111) + c * 0.012522878; }
float h1(vec2 p) { vec3 q = fract(vec3(p.xyx) * 0.1031); q += dot(q, q.yzx + 33.33); return fract((q.x + q.y) * q.z); }
vec2 h2(vec2 p) { vec3 q = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973)); q += dot(q, q.yzx + 33.33); return fract((q.xx + q.yz) * q.zy); }
float vn(vec2 p) { vec2 i = floor(p), f = p - i; f = f * f * (3.0 - 2.0 * f); return textureLod(NoiseT, (i + f + 0.5) * (1.0 / 512.0), 0.0).r; }
float fb(vec2 p) { return vn(p) * 0.5 + vn(p * 2.03 + 7.1) * 0.27 + vn(p * 4.1 + 3.7) * 0.15 + vn(p * 8.3 + 1.3) * 0.08; }
// gusts run over the country with the wind, and everything that bends shows them
float gust(vec2 p) { vec2 q = p - Misc.zw * 1.0; return smoothstep(0.34, 0.74, vn(q * 0.045) * 0.62 + vn(q * 0.13 + 4.7) * 0.38); }
// how black a fire has left this spot, 0 to 1
float soot(vec2 p) { vec2 q = p - 0.5; ivec2 b = ivec2(floor(q)); vec2 f = fract(q); vec4 c; for (int k = 0; k < 4; k++) c[k] = min(30.0, floor((texelFetch(CtlT, (b + ivec2(k & 1, k >> 1)) & 1023, 0).r * 255.0 + 0.5) / 8.0)); return mix(mix(c.x, c.y, f.x), mix(c.z, c.w, f.x), f.y) / 30.0; }
""";

    const string Light = """
// a different number for every brick in row r, and for bricks laid in rows that are shifted by half. Where two meet inside a pixel it gets some of both
float run(float x, float r, float fw) { x -= 0.5; float i = floor(x); return mix(h1(vec2(i, r)), h1(vec2(i + 1.0, r)), sat((x - i - 0.5) / max(fw, 1e-4) + 0.5)); }
float laid(vec2 q, vec2 fw) { float y = q.y - 0.5, r = floor(y); return mix(run(q.x + 0.5 * mod(r, 2.0), r, fw.x), run(q.x + 0.5 * mod(r + 1.0, 2.0), r + 1.0, fw.x), sat((y - r - 0.5) / max(fw.y, 1e-4) + 0.5)); }
// dark lines w wide (as a part of the distance between them) wherever x is whole. Where a pixel is wider than a line the line fades instead of breaking up into dots that crawl
float seam(float x, float w, float fw) { float dw = clamp(w, fw, 0.5), aa = fw * 1.5 + 1e-5; float d = 1.0 - abs(fract(x) * 2.0 - 1.0); float l = (1.0 - smoothstep(dw - aa, dw + aa, d)) * sat(w / dw); return mix(l, w, sat(fw * 2.0 - 1.0)); }
// the shadows of the clouds, sailing over the country with the wind. More cloud means more and larger ones; under a closed sky they run together and only thin out here and there
float cloudShade(vec2 p) { vec2 q = p - Misc.zw; float c = vn(q / 90.0) * 0.56 + vn(q / 38.0 + 5.3) * 0.28 + vn(q / 15.0 + 9.1) * 0.12 + vn(q / 6.0 + 2.7) * 0.04; float th = mix(0.70, 0.22, sat(Wind.w)); return 1.0 - 0.70 * smoothstep(th - 0.02, th + 0.045, c) * smoothstep(0.03, 0.14, Wind.w); }
float shadowAt(vec3 wp, vec3 n) {
  vec3 q = wp + n * (Misc.y * 1.6 + 0.02) ; vec4 s = SVP * vec4(q, 1); vec3 c = vec3(s.xy * 0.5 + 0.5, s.z);
  if (c.x < 0.0 || c.y < 0.0 || c.x > 1.0 || c.y > 1.0 || c.z > 1.0) return 1.0;
  vec2 t = 1.0 / vec2(textureSize(ShadowT, 0)); float r = 0.0;
  for (int i = 0; i < 4; i++) { vec2 o = vec2(i & 1, i >> 1) * 1.5 - 0.75; r += texture(ShadowT, vec3(c.xy + o * t, c.z - 0.0004)); }
  return r * 0.25;
}
#ifdef RAYS
layout(set=1,binding=0) uniform accelerationStructureEXT Things;
layout(set=1,binding=1) uniform sampler2D LitT;
layout(set=1,binding=2) uniform sampler2D GlowT; // light that came by way of something else, and how much of the sky is open
layout(buffer_reference, std430, buffer_reference_align=4) readonly buffer Words { uint w[]; };
bool blocked(vec3 o, vec3 d, float far, uint mask) { rayQueryEXT q; rayQueryInitializeEXT(q, Things, gl_RayFlagsTerminateOnFirstHitEXT | gl_RayFlagsOpaqueEXT, mask, o, 0.0, d, far); while (rayQueryProceedEXT(q)) { } return rayQueryGetIntersectionTypeEXT(q, true) != gl_RayQueryCommittedIntersectionNoneEXT; }
#endif
float sunAt(vec3 wp, vec3 n) {
#ifdef THROUGH
  if (Rt.y > 0.5) { vec3 f = dot(n, Fwd.xyz) > 0.0 ? -n : n; return blocked(wp + f * 0.02 - Fwd.xyz * 0.01, SunDir.xyz, 160.0, 1u) ? 0.0 : 1.0; }
#elif defined(RAYS)
  if (Rt.y > 0.5) return texelFetch(LitT, ivec2(gl_FragCoord.xy), 0).g;
#endif
  return shadowAt(wp, n);
}
// how much of the light of all the lamps near here gets here
float lampsAt() {
#if defined(RAYS) && !defined(THROUGH)
  if (Rt.x > 0.5) return texelFetch(LitT, ivec2(gl_FragCoord.xy), 0).r;
#endif
  return 1.0;
}
#ifdef RAYS
vec4 glow() { return Rt.w > 0.5 ? texelFetch(GlowT, ivec2(gl_FragCoord.xy), 0) : vec4(0, 0, 0, 1); }
// what a surface somewhere sends back of the light that falls on it. Works anywhere, on the picture or off it
vec3 sent(vec3 at, vec3 n, vec3 c, bool all_) {
  vec3 L = mix(GndCol.rgb, SkyCol.rgb, n.z * 0.5 + 0.5) * 0.8; float d = dot(n, SunDir.xyz); if (d > 0.0 && SunCol.r + SunCol.g > 0.01) { float sh = cloudShade(at.xy); if (sh > 0.05 && !blocked(at + n * 0.03, SunDir.xyz, 160.0, 1u)) L += SunCol.rgb * d * sh; }
  uvec2 near; if (all_) near = uvec2(Misc.x > 31.5 ? 0xFFFFFFFFu : (1u << uint(Misc.x)) - 1u, Misc.x > 63.5 ? 0xFFFFFFFFu : Misc.x > 32.5 ? (1u << uint(Misc.x - 32.0)) - 1u : 0u); else { vec4 q = VP * vec4(at, 1); ivec2 t = clamp(ivec2((q.xy * 0.5 + 0.5) * vec2(48, 30)), ivec2(0), ivec2(47, 29)); int k = t.y * 48 + t.x; uvec4 w = LT[k >> 1]; near = (k & 1) == 0 ? w.xy : w.zw; }
  while ((near.x | near.y) != 0u) { int i; if (near.x != 0u) { i = findLSB(near.x); near.x &= near.x - 1u; } else { i = 32 + findLSB(near.y); near.y &= near.y - 1u; } vec3 v = LP[i].xyz - at; float q = dot(v, v), rr = LP[i].w * LP[i].w; if (q > rr) continue; float l = sqrt(q), a = 1.0 - q / rr; L += LC[i].rgb * a * a * sat(dot(n, v / max(l, 0.05)) * 0.8 + 0.2) / (0.5 + l * 0.22); }
  return c * L;
}
// the nearest thing along a ray: its colour as lit, and how far off; less than nothing if there is none
vec4 met(vec3 o, vec3 d, float far, bool all_) {
  rayQueryEXT q; rayQueryInitializeEXT(q, Things, gl_RayFlagsOpaqueEXT, 4u, o, 0.0, d, far); while (rayQueryProceedEXT(q)) { } if (rayQueryGetIntersectionTypeEXT(q, true) == gl_RayQueryCommittedIntersectionNoneEXT) return vec4(0, 0, 0, -1);
  float t = rayQueryGetIntersectionTEXT(q, true); Words list = Words(Rs[0].xy); int k = rayQueryGetIntersectionInstanceCustomIndexEXT(q, true) * 8; Words vb = Words(uvec2(list.w[k], list.w[k + 1])), ib = Words(uvec2(list.w[k + 2], list.w[k + 3])); uint v = ib.w[list.w[k + 6] + uint(rayQueryGetIntersectionPrimitiveIndexEXT(q, true)) * 3u] * 5u;
  vec3 n = unpackSnorm4x8(vb.w[v + 3u]).xyz; n = normalize(mat3(rayQueryGetIntersectionObjectToWorldEXT(q, true)) * n); if (dot(n, d) > 0.0) n = -n; vec4 c = unpackUnorm4x8(vb.w[v + 4u]); int m = int(c.a * 255.0 + 0.5); vec3 a = lin(c.rgb) * lin(unpackUnorm4x8(list.w[k + 4]).rgb); float lit = uintBitsToFloat(list.w[k + 5]);
  if (m == 8) return vec4(lin(vec3(0.16, 0.19, 0.22)) * 0.4 + SkyCol.rgb * 0.35 + vec3(1.0, 0.60, 0.24) * max(lit, 0.0) * 2.2, t); if (m == 9 || m == 18) return vec4(a * max(lit, 0.0) * 3.0, t); if (m == 10) a *= 0.9;
  return vec4(sent(o + d * t, n, a * 0.92, all_), t);
}
#endif
uvec2 lamps() { ivec2 t = clamp(ivec2(gl_FragCoord.xy * Scr.zw * vec2(48, 30)), ivec2(0), ivec2(47, 29)); int k = t.y * 48 + t.x; uvec4 w = LT[k >> 1]; return (k & 1) == 0 ? w.xy : w.zw; }
vec3 shade(vec3 alb, vec3 n, vec3 wp, float gloss, float ao) {
  float sh = sunAt(wp, n) * cloudShade(wp.xy), dim = 1.0; if (Ply.w > 1.5 && wp.x > Box.x && wp.x < Box.z && wp.y > Box.y && wp.y < Box.w) { sh = 0.0; dim = 0.0; } // under the rock no sky reaches
  float d = dot(n, SunDir.xyz); float k = mix(sat(d), smoothstep(0.0, 0.38, d), 0.4);
  vec3 L = SunCol.rgb * k * sh + mix(mix(vec3(0.030, 0.027, 0.026), GndCol.rgb, dim), mix(vec3(0.045, 0.044, 0.048), SkyCol.rgb, dim), n.z * 0.5 + 0.5) * ao;
#if defined(RAYS) && !defined(THROUGH)
  { vec4 g = glow(); L = L * mix(1.0, mix(0.50, 1.0, g.a), dim) + g.rgb * 1.5 * ao; }
#endif
  vec3 spec = vec3(0); vec3 h = normalize(SunDir.xyz - Fwd.xyz); if (gloss > 0.0) spec += SunCol.rgb * pow(sat(dot(n, h)), 48.0) * gloss * sh;
  float open = lampsAt(); uvec2 near = lamps(); while ((near.x | near.y) != 0u) { int i; if (near.x != 0u) { i = findLSB(near.x); near.x &= near.x - 1u; } else { i = 32 + findLSB(near.y); near.y &= near.y - 1u; } vec3 v = LP[i].xyz - wp; float r = LP[i].w; float q = dot(v, v); if (q > r * r) continue; float dist = sqrt(q); float a = 1.0 - q / (r * r); a *= a; vec3 l = v / max(dist, 0.05); float nl = sat(dot(n, l) * 0.6 + 0.4); L += LC[i].rgb * a * nl / (0.5 + dist * 0.22) * (LC[i].w < 0.0 ? 1.0 : open); }
  L += vec3(0.75, 0.8, 1.0) * Wet.w * (0.6 + 0.4 * n.z) * dim;
  return alb * L + spec;
}
vec3 haze(vec3 c, vec3 wp) {
  float far = sat((dot(wp - Ply.xyz, Fwd.xyz) * 0.5 + length(wp.xy - Ply.xy) * 0.8) / (60.0 + Eye.w * 4.0));
  float f = sat(Wet.y * (0.25 + 0.75 * far) + Wet.z * (0.30 + 0.45 * far) + far * far * 0.10);
  return mix(c, FogCol.rgb, f * 0.85);
}
""";

    public const string MeshVs = Common + """
layout(location=0) in vec3 P; layout(location=1) in vec4 N; layout(location=2) in vec4 C;
layout(location=3) in vec4 M0; layout(location=4) in vec4 M1; layout(location=5) in vec4 M2; layout(location=6) in vec4 Tint; layout(location=7) in vec4 X; // lit, fade, id
layout(location=0) out vec3 wp; layout(location=1) out vec3 wn; layout(location=2) out vec4 col; layout(location=3) out vec3 lp; layout(location=4) flat out vec3 ln; layout(location=5) flat out vec4 x; invariant gl_Position;
void main() {
  vec4 q = vec4(P, 1); wp = vec3(dot(M0, q), dot(M1, q), dot(M2, q));
  vec3 n = N.xyz; wn = normalize(vec3(dot(M0.xyz, n), dot(M1.xyz, n), dot(M2.xyz, n)));
  int m = int(C.a * 255.0 + 0.5);
  if (m == 22) { // a flag: every corner of it sits at the truck of the pole and says in its colour how far along and how far down the cloth it is
    float k = C.r, big = C.b * 4.0, L = 1.56 * big, H = 0.82 * big; vec2 d = normalize(Wind.xy + vec2(1e-3, 0)), e = vec2(-d.y, d.x); float up = smoothstep(0.2, 2.8, Wind.z), ph = Tim.x * 5.2 - k * 7.0 + wp.x * 0.7 - C.g * 0.9, amp = k * L * mix(0.04, 0.085, up);
    wp.xy += d * (0.05 + L * k * mix(0.42, 0.96, up)) + e * (sin(ph) * amp + sin(ph * 1.7 + 1.3) * amp * 0.3); wp.z -= C.g * H + L * k * mix(0.70, 0.05, up) - sin(ph * 0.6 + 0.8) * 0.03 * L * k; wn = normalize(vec3(e + d * cos(ph) * mix(0.32, 0.62, up) * sat(k * 3.0), 0.12)); }
  if (m == 10 || m == 16) { float b = m == 16 ? P.z : 0.45 + P.z * 0.055; float t = Tim.x, up = Wind.z; float g = 0.30 + 1.05 * gust(wp.xy) + (sin(t * 1.9 + wp.x * 0.45 + wp.y * 0.31) * 0.16 + sin(t * 4.3 + wp.x * 1.3 + wp.y * 0.9) * 0.10) * (0.6 + 0.12 * up); float lean = min(1.05, g * (0.05 + up * (m == 16 ? 0.105 : 0.075))); wp.xy += normalize(Wind.xy + 1e-4) * lean * b; wp.z -= (m == 16 ? 0.42 : 0.10) * lean * lean * b; } // bends over, and comes lower as it does
  if (m == 12 && SunDir.w > 0.0 && !(Ply.w > 0.5 && wp.x > Box.x && wp.x < Box.z && wp.y > Box.y && wp.y < Box.w)) wp.xy += vec2(sin(Tim.x * 2.3 + wp.z * 5.0), cos(Tim.x * 1.9 + wp.x * 3.0)) * min(0.018, 0.005 * Wind.z) * SunDir.w; // no wind gets indoors, and nobody's coat stirs before the looking glass
  col = vec4(m == 22 ? C.rgb : lin(C.rgb) * lin(Tint.rgb), float(m)); lp = Tint.a < 0.5 ? P * vec3(length(vec3(M0.x, M1.x, M2.x)), length(vec3(M0.y, M1.y, M2.y)), length(vec3(M0.z, M1.z, M2.z))) : P; ln = n; x = X; x.w = Tint.a > 0.9 || Tint.a < 0.5 ? 0.0 : Tint.a > 0.7 ? 1.0 : 2.0;
  float jolt = Up.w > 0.5 ? (h1(vec2(dot(N.xyz, vec3(17.1, 31.7, 57.3)) + Up.w * 13.7, dot(C, vec4(91.3, 47.9, 23.1, 61.7)) + fract(M0.w) * 7.0 + fract(M1.w) * 3.0)) - 0.5) * 0.0001 : 0.0;
  if (pc.A.x > 0.5) { gl_Position = SVP * vec4(wp, 1); return; }
  precise vec4 at = VP * vec4(Eye.xyz, 1) + VP * vec4(wp - Eye.xyz, 0); at.z -= (N.w * 127.0 * 0.0005 + jolt - (dot(wn, Fwd.xyz) > 0.0 ? 0.001 : 0.0)) / (2.0 * Fwd.w); // the far side of a thing lies a hair deeper, so it never shows along its outline
  if (pc.A.w > 0.5 && (X.y < 0.999 || m == 10)) at = vec4(0, 0, -1, 1); // whatever may let something through cannot be laid down beforehand
  gl_Position = at; // measured from the middle of the picture, where the numbers are small and exact
}
""";

    /// <summary>With rays: only where things are and which way they face. Red says that it is a leaf, which stands a little off from where the rays think it is.</summary>
    public const string FirstFs = Common + """
layout(location=0) in vec3 wp; layout(location=1) in vec3 wn; layout(location=2) in vec4 col; layout(location=3) in vec3 lp; layout(location=4) flat in vec3 ln; layout(location=5) flat in vec4 xi;
layout(location=0) out vec4 o0; layout(location=1) out vec4 o1;
void main() {
  int m = int(col.a + 0.5);
  if (xi.y < 0.999) { vec2 g = mod(floor(gl_FragCoord.xy), 4.0); float bay = fract((g.x * 5.0 + g.y * 7.0 + floor(g.x / 2.0) * 3.0) / 16.0); if (bay >= xi.y) discard; }
  if (m == 10) { vec3 dp = wp - (Ply.xyz + vec3(0, 0, 0.9)); float near = -dot(dp, Fwd.xyz); if (near > 1.2) { float dx = dot(dp, Right.xyz), dy = dot(dp, Up.xyz); float r = length(vec2(dx, dy)); float k = smoothstep(1.6, 4.2, r); vec2 g = mod(floor(gl_FragCoord.xy), 4.0); float bay = fract((g.x * 5.0 + g.y * 7.0 + floor(g.x / 2.0) * 3.0 + 0.5) / 16.0); if (bay > k * 0.9 + 0.08) discard; } }
  o0 = vec4(m == 10 ? 1.0 : m == 16 ? 0.5 : 0.0, 0, 0, 1); o1 = vec4((m == 16 ? vec3(0, 0, 1) : normalize(wn)) * 0.5 + 0.5, 1);
}
""";
    public const string FirstLandFs = Common + """
layout(location=0) in vec3 wp; layout(location=0) out vec4 o0; layout(location=1) out vec4 o1;
void main() { vec2 uv = (wp.xy + 0.5) / S; float e = 1.0 / S; o0 = vec4(0, 0, 0, 1); o1 = vec4(normalize(vec3(textureLod(HeightT, uv - vec2(e, 0), 0.0).r - textureLod(HeightT, uv + vec2(e, 0), 0.0).r, textureLod(HeightT, uv - vec2(0, e), 0.0).r - textureLod(HeightT, uv + vec2(0, e), 0.0).r, 2.0)) * 0.5 + 0.5, 1); }
""";

    const string Dots = """
layout(location=0) in vec2 uv;
float far(vec2 u) { return (textureLod(DepthT, u, 0.0).r - 0.5) * 2.0 * Fwd.w; }
vec3 spot(vec2 u, float d) { vec2 q = vec2(u.x * 2.0 - 1.0, 1.0 - u.y * 2.0); return Eye.xyz + Right.xyz * q.x * Eye.w * Scr.x * Scr.w + Up.xyz * q.y * Eye.w + Fwd.xyz * d; }
// chance without clumps: neighbours get numbers far apart, and so does the same dot in the next picture
float luck(float k) { vec2 p = gl_FragCoord.xy + 5.588238 * mod(Rn.x, 64.0) + k * vec2(47.0, 17.0); return fract(52.9829189 * fract(dot(p, vec2(0.06711056, 0.00583715)))); }
""";
    /// <summary>One ray to the sun and one to a lamp for every dot. Which lamp is left to chance, the brighter here the likelier, so that on average it comes out right.</summary>
    public const string TraceFs = Common + Light + Dots + """
layout(location=0) out vec4 o0;
void main() {
  float d = far(uv); o0 = vec4(1); if (d > Fwd.w * 0.999) return; vec3 wp = spot(uv, d), n = normalize(textureLod(NormalT, uv, 0.0).xyz * 2.0 - 1.0); float soft = texelFetch(ColorT, ivec2(gl_FragCoord.xy), 0).r;
  vec3 f = dot(n, Fwd.xyz) > 0.0 ? -n : n; vec3 o = wp + f * (0.012 + Rn.z * 0.6 + (soft > 0.9 ? 0.22 : 0.0)) - Fwd.xyz * 0.01; float a = luck(1.0) * 6.2832, r = sqrt(luck(2.0));
  if (Rt.y > 0.5 && !(Ply.w > 1.5 && wp.x > Box.x && wp.x < Box.z && wp.y > Box.y && wp.y < Box.w)) { vec3 t = normalize(cross(SunDir.xyz, abs(SunDir.z) > 0.9 ? vec3(1, 0, 0) : vec3(0, 0, 1))), b = cross(SunDir.xyz, t); vec3 s = normalize(SunDir.xyz + (t * cos(a) + b * sin(a)) * r * Rn.w); o0.g = dot(n, SunDir.xyz) > 0.0 && blocked(o, s, 160.0, 1u) ? 0.0 : 1.0; }
  if (Rt.x > 0.5) {
    float sum = 0.0, xi = luck(3.0); int pick = -1; uvec2 near = lamps();
    while ((near.x | near.y) != 0u) { int i; if (near.x != 0u) { i = findLSB(near.x); near.x &= near.x - 1u; } else { i = 32 + findLSB(near.y); near.y &= near.y - 1u; } if (LC[i].w < 0.0) continue; vec3 v = LP[i].xyz - wp; float q = dot(v, v), rr = LP[i].w * LP[i].w; if (q > rr) continue; float dist = sqrt(q), k = 1.0 - q / rr; float w = dot(LC[i].rgb, vec3(0.3, 0.6, 0.1)) * k * k * sat(dot(n, v / max(dist, 0.05)) * 0.6 + 0.4) / (0.5 + dist * 0.22); if (w <= 0.0) continue; sum += w; float p = w / sum; if (xi < p) { pick = i; xi /= p; } else xi = (xi - p) / (1.0 - p); }
    if (pick >= 0) { float z = luck(4.0) * 2.0 - 1.0, c = luck(5.0) * 6.2832; vec3 v = LP[pick].xyz + vec3(sqrt(1.0 - z * z) * vec2(cos(c), sin(c)), z) * 0.09 - o; float l = length(v); float gap = LC[pick].w; if (l > gap + 0.03 && blocked(o, v / l, l - gap, 2u)) o0.r = 0.0; } }
}
""";
    /// <summary>Light by way of something else: from every fourth dot one ray goes off anywhere, and brings back what the thing it meets is lit with. Those that meet nothing say how open the sky is.</summary>
    public const string BounceFs = Common + Light + Dots + """
layout(location=0) out vec4 o0;
void main() {
  float d = far(uv); o0 = vec4(0, 0, 0, 1); if (d > Fwd.w * 0.999) return; vec3 wp = spot(uv, d), n = normalize(textureLod(NormalT, uv, 0.0).xyz * 2.0 - 1.0); float soft = textureLod(ColorT, uv, 0.0).r; if (dot(n, Fwd.xyz) > 0.0) n = -n;
  float a = luck(11.0) * 6.2832, z = luck(12.0), r = sqrt(z); vec3 t = normalize(cross(n, abs(n.z) > 0.9 ? vec3(1, 0, 0) : vec3(0, 0, 1))), b = cross(n, t); vec3 go = normalize((t * cos(a) + b * sin(a)) * r + n * sqrt(1.0 - z)), o = wp + n * (0.015 + Rn.z * 0.7 + (soft > 0.9 ? 0.25 : 0.0)); const float L = 24.0;
  vec4 g = met(o, go, L, false); float dg = 1e9;
  if (go.z < -0.02) { float h = textureLod(HeightT, (wp.xy + 0.5) / S, 0.0).r; dg = (h - o.z) / go.z; if (dg > 0.0 && dg < L) { vec2 p = o.xy + go.xy * dg; h = textureLod(HeightT, (p + 0.5) / S, 0.0).r; dg = (h - o.z) / go.z; } if (dg <= 0.05) dg = 1e9; }
  if (dg < L && (g.w < 0.0 || dg < g.w)) { vec3 p = o + go * dg; vec4 co = textureLod(CoarseT, p.xy / S, 0.0); int pv = int(texelFetch(CtlT, ivec2(floor(p.xy)) & 1023, 0).b * 255.0 + 0.5); vec3 c = pv == 2 || pv == 6 ? vec3(0.27, 0.23, 0.19) : mix(vec3(0.32, 0.22, 0.12), vec3(0.20, 0.23, 0.08), sat(co.r)); c = mix(c, vec3(0.8, 0.85, 0.9), smoothstep(0.1, 0.5, co.b)); g = vec4(sent(p, vec3(0, 0, 1), c, false), dg); }
  if (g.w > 0.0) o0 = vec4(min(g.rgb, vec3(3.0)), smoothstep(3.0, L, g.w) * 0.8);
}
""";
    public const string BounceGatherFs = Common + Light + Dots + """
layout(set=1,binding=3) uniform sampler2D OldT; layout(set=1,binding=4) uniform sampler2D CountT; layout(location=0) out vec4 o0; layout(location=1) out vec4 o1;
void main() {
  ivec2 at = ivec2(gl_FragCoord.xy), most = textureSize(LitT, 0) - 1; float d = far(uv); vec4 m = vec4(0), mm = vec4(0), here = texelFetch(LitT, at, 0); for (int y = -2; y <= 2; y++) for (int x = -2; x <= 2; x++) { vec4 c = texelFetch(LitT, clamp(at + ivec2(x, y) * 2, ivec2(0), most), 0); m += c; mm += c * c; } m /= 25.0; vec4 dev = sqrt(max(mm / 25.0 - m * m, vec4(0)));
  float n = 1.0; vec4 c = mix(here, m, 0.5), q = Old * vec4(spot(uv, d), 1); vec2 u = q.xy * 0.5 + 0.5;
  if (Rn.y > 0.5 && u.x > 0.0 && u.y > 0.0 && u.x < 1.0 && u.y < 1.0) { vec2 k = textureLod(CountT, u, 0.0).rg; if (abs(k.y - (q.z - 0.5) * 2.0 * Fwd.w) < 0.35 + Rn.z * 4.0) { n = min(k.x + 1.0, 40.0); c = mix(clamp(textureLod(OldT, u, 0.0), m - dev * 1.2 - 0.01, m + dev * 1.2 + 0.01), here, 1.0 / n); } }
  o0 = c; o1 = vec4(n, d, 0, 0);
}
""";
    /// <summary>Spreads what was gathered along the surfaces. The last time it runs it also goes from the small picture to the full one.</summary>
    public const string BounceSmoothFs = Common + Light + Dots + """
layout(location=0) out vec4 o0;
void main() {
  vec2 size = vec2(textureSize(LitT, 0)); float d = far(uv); vec3 n = textureLod(NormalT, uv, 0.0).xyz * 2.0 - 1.0; vec4 sum = vec4(0); float wt = 0.0, rot = luck(21.0 + pc.A.x) * 6.2832, mp = Rn.z * Scr.y / size.y; ivec2 mid = ivec2(floor(uv * size)), most = ivec2(size) - 1;
  for (int i = 0; i < 14; i++) { float a = rot + float(i) * 2.39996, r = sqrt(float(i) / 14.0) * pc.A.x; ivec2 k = clamp(mid + ivec2(round(vec2(cos(a), sin(a)) * r)), ivec2(0), most); vec2 u = (vec2(k) + 0.5) / size; vec3 nq = textureLod(NormalT, u, 0.0).xyz * 2.0 - 1.0; vec2 o = (u - uv) * Scr.xy * Rn.z; vec3 v = Right.xyz * o.x - Up.xyz * o.y + Fwd.xyz * (far(u) - d); float w = exp(-abs(dot(v, n)) / (0.03 + mp)) * pow(sat(dot(n, nq)), 8.0) + 1e-5; sum += texelFetch(LitT, k, 0) * w; wt += w; }
  o0 = sum / wt;
}
""";
    /// <summary>Lays this picture's speckles over those of the pictures before, as long as they are about the same spot and do not contradict what is around.</summary>
    public const string GatherFs = Common + Light + Dots + """
layout(set=1,binding=3) uniform sampler2D PastT; layout(location=0) out vec4 o0;
void main() {
  ivec2 at = ivec2(gl_FragCoord.xy), most = ivec2(Scr.xy) - 1; float d = far(uv); vec2 m = vec2(0), mm = vec2(0), here = texelFetch(LitT, at, 0).rg; for (int y = -2; y <= 2; y++) for (int x = -2; x <= 2; x++) { vec2 c = texelFetch(LitT, clamp(at + ivec2(x, y), ivec2(0), most), 0).rg; m += c; mm += c * c; } m /= 25.0; vec2 dev = sqrt(max(mm / 25.0 - m * m, 0.0));
  float n = 1.0; vec2 c = here; vec3 wp = spot(uv, d); vec4 q = Old * vec4(wp, 1); vec2 u = vec2(q.x * 0.5 + 0.5, q.y * 0.5 + 0.5);
  if (Rn.y > 0.5 && u.x > 0.0 && u.y > 0.0 && u.x < 1.0 && u.y < 1.0) { vec4 h = textureLod(PastT, u, 0.0); float was = (q.z - 0.5) * 2.0 * Fwd.w; if (abs(h.w - was) < 0.25 + Rn.z * 2.0) { n = min(h.z + 1.0, 24.0); vec2 keep = clamp(h.rg, m - dev * 1.3 - 0.02, m + dev * 1.3 + 0.02); c = mix(keep, here, 1.0 / n); } }
  o0 = vec4(c, n, d);
}
""";
    /// <summary>Smooths along surfaces, never across an edge, and the less the longer a spot has been watched.</summary>
    public const string SmoothFs = Common + Light + Dots + """
layout(set=1,binding=3) uniform sampler2D PastT; layout(location=0) out vec4 o0;
void main() {
  ivec2 at = ivec2(gl_FragCoord.xy), most = ivec2(Scr.xy) - 1; vec4 c = texelFetch(LitT, at, 0); float d = far(uv); vec3 n = textureLod(NormalT, uv, 0.0).xyz * 2.0 - 1.0; float seen = pc.A.y > 0.5 ? texelFetch(PastT, at, 0).z : c.z; vec2 sum = c.rg; vec2 wt = vec2(1); float rot = luck(7.0 + pc.A.x) * 6.2832, wide = pc.A.x * mix(3.4, 1.6, sat(seen / 16.0)), sharp = mix(1.2, 5.0, sat(seen / 16.0));
  for (int i = 0; i < 12; i++) { float a = rot + float(i) * 2.39996, r = sqrt((float(i) + 0.6) / 12.0) * wide * 1.6; ivec2 o = ivec2(round(vec2(cos(a), sin(a)) * r)); ivec2 k = clamp(at + o, ivec2(0), most); vec4 q = texelFetch(LitT, k, 0); float dq = (texelFetch(DepthT, k, 0).r - 0.5) * 2.0 * Fwd.w; vec3 nq = texelFetch(NormalT, k, 0).xyz * 2.0 - 1.0; vec3 v = (Right.xyz * float(o.x) - Up.xyz * float(o.y)) * Rn.z + Fwd.xyz * (dq - d); float w = exp(-abs(dot(v, n)) / (0.02 + Rn.z)) * pow(sat(dot(n, nq)), 12.0); vec2 e = (q.rg - c.rg) * sharp; vec2 ww = w * exp(-e * e); sum += q.rg * ww; wt += ww; }
  o0 = vec4(sum / wt, seen / 32.0, 1);
}
""";

    public const string ShadowFs = """
#version 450
void main() { }
""";

    // 0 plain, 1 clapboard, 2 upright boards, 3 brick, 4 logs, 5 stone, 6 shingles, 7 corrugated iron, 8 window, 9 flame, 10 leaves, 11 floorboards,
    // 12 cloth, 13 metal, 14 plaster, 15 earth, 16 grass blades, 17 fur, 18 electric lamp, 19 bare canvas, 20 wallpaper, 21 snow-proof plain, 22 the flag
    public const string MeshFs = Common + Light + """
layout(location=0) in vec3 wp; layout(location=1) in vec3 wn; layout(location=2) in vec4 col; layout(location=3) in vec3 lp; layout(location=4) flat in vec3 ln; layout(location=5) flat in vec4 xi;
layout(location=0) out vec4 o0; layout(location=1) out vec4 o1;
float lod(float v, float per) { return 1.0 - smoothstep(0.25, 0.7, fwidth(v) / per); }
// the flag of 1877 to 1890: thirteen stripes, and thirty-eight stars in rows of eight and seven
vec3 flag(vec2 q) {
  float fy = max(fwidth(q.y * 6.5), 1e-4), red = 1.0 - smoothstep(0.25 - fy * 0.7, 0.25 + fy * 0.7, abs(fract(q.y * 6.5 + 0.25) - 0.5)); vec3 c = mix(lin(vec3(0.93, 0.90, 0.84)), lin(vec3(0.68, 0.18, 0.17)), mix(red, 0.54, smoothstep(0.35, 0.8, fy)));
  vec2 p = q / vec2(0.4, 7.0 / 13.0), fp = max(fwidth(p), vec2(1e-4)), inside = clamp((1.0 - p) / fp + 0.5, 0.0, 1.0); float r = clamp(floor(p.y * 5.0), 0.0, 4.0), odd = mod(r, 2.0), i = floor(p.x * 8.0 - odd * 0.5);
  vec2 l = (vec2(p.x * 8.0 - odd * 0.5 - i, p.y * 5.0 - r) - 0.5) * vec2(0.0780, 0.0883); float an = abs(mod(atan(l.x, -l.y) + 0.62832, 1.25664) - 0.62832), len = length(l); const float R = 0.033, ri = 0.0128;
  float sd = dot(len * vec2(cos(an), sin(an)) - vec2(R, 0), normalize(vec2(ri * 0.5878, R - ri * 0.8090))), fs = max(fwidth(q.x) * 1.56, 1e-5); float star = clamp(0.5 - sd / fs, 0.0, 1.0) * step(0.0, i) * step(i, 7.5 - odd);
  return mix(c, mix(lin(vec3(0.15, 0.20, 0.38)), lin(vec3(0.95, 0.93, 0.88)), mix(star, 0.2, smoothstep(0.02, 0.06, fs))), inside.x * inside.y);
}
void main() {
  vec4 x = vec4(xi.xy, abs(xi.z), xi.w); bool roofed = xi.z < 0.0 || xi.y > 1.5; // neither snow nor rain falls in a room
  int m = int(col.a + 0.5); if (m == 23) m = 12; bool pot = m == 24; if (pot) m = 10; vec3 c = col.rgb; vec3 n = normalize(wn); float gloss = 0.0, ao = 1.0; vec3 em = vec3(0);
  vec3 t = abs(ln.z) > 0.93 ? vec3(1, 0, 0) : normalize(cross(vec3(0, 0, 1), ln)); float u = dot(lp, t); float v = abs(ln.z) > 0.93 ? lp.y : lp.z / max(0.2, sqrt(1.0 - ln.z * ln.z));
  if (x.y < 0.999 && pc.A.z < 0.5) { vec2 g = mod(floor(gl_FragCoord.xy), 4.0); float bay = fract((g.x * 5.0 + g.y * 7.0 + floor(g.x / 2.0) * 3.0) / 16.0); if (bay >= x.y) discard; }
  if (m == 10 && !pot || m == 4 && pc.B.x > 0.5) { // branches between the camera and the player thin out
    vec3 dp = wp - (Ply.xyz + vec3(0, 0, 0.9)); float near = -dot(dp, Fwd.xyz); if (near > 1.2) { float dx = dot(dp, Right.xyz), dy = dot(dp, Up.xyz); float r = length(vec2(dx, dy)); float k = smoothstep(1.6, 4.2, r); vec2 g = mod(floor(gl_FragCoord.xy), 4.0); float bay = fract((g.x * 5.0 + g.y * 7.0 + floor(g.x / 2.0) * 3.0 + 0.5) / 16.0); if (bay > k * 0.9 + 0.08) discard; } }
  float grain = m == 0 || m == 3 || m == 5 || m == 13 || m == 19 || m == 21 || m > 22 ? fb(vec2(u, v) * vec2(2.2, 2.2) + x.z * 17.0) : 0.5;
  if (m == 1) { float p = 0.19; float f = fract(v / p); float k = lod(v, p); float row = floor(v / p); c *= mix(1.0, 0.90 + 0.14 * run(v / p, x.z, fwidth(v) / p), k); c *= 1.0 - seam(v / p - 0.05, 0.12, fwidth(v) / p) * 0.40; c *= 1.0 + k * 0.08 * smoothstep(0.45, 0.8, f) * smoothstep(1.0, 0.8, f); c *= 0.88 + 0.24 * vn(vec2(u * 0.9, row * 3.1)); float wear = smoothstep(0.62, 0.8, fb(vec2(u * 1.1, v * 2.6) + x.z * 31.0)); c = mix(c, lin(vec3(0.52, 0.44, 0.36)), wear * 0.55); }
  else if (m == 2) { float p = 0.24; float f = fract(u / p); float k = lod(u, p); float row = floor(u / p); c *= mix(1.0, 0.82 + 0.30 * run(u / p, 3.0, fwidth(u) / p), k); c *= 1.0 - seam(u / p, 0.12, fwidth(u) / p) * 0.50; c *= 0.86 + 0.28 * vn(vec2(row * 3.7, v * 1.6)); }
  else if (m == 3) { float ph = 0.085, pw = 0.26; float r = floor(v / ph); float uu = u / pw + 0.5 * mod(r, 2.0); float fu = fract(uu), fv = fract(v / ph); float k = lod(v, ph); float br = laid(vec2(u / pw, v / ph), vec2(fwidth(u) / pw, fwidth(v) / ph)); c *= mix(0.95, 0.72 + 0.46 * br, 1.0 - smoothstep(0.15, 0.5, fwidth(v) / ph)); float mort = max(mix(seam(uu, 0.09, fwidth(u) / pw), 0.09, smoothstep(0.15, 0.4, fwidth(v) / ph)), seam(v / ph, 0.21, fwidth(v) / ph)); c = mix(c, lin(vec3(0.70, 0.64, 0.56)), mort * 0.6); c *= 0.86 + 0.28 * grain; }
  else if (m == 4) { float p = 0.30; float f = fract(v / p); float k = lod(v, p); c *= mix(1.0, 0.55 + 0.62 * sin(f * 3.14159), k); c *= 0.84 + 0.3 * vn(vec2(u * 1.4, floor(v / p) * 5.0)); n = normalize(n + vec3(0, 0, (f - 0.5) * -0.8 * k)); }
  else if (m == 5) { vec2 q = vec2(u, v) * 2.1; vec2 i = floor(q + vec2(0.5 * mod(floor(q.y), 2.0), 0)); vec2 f = fract(q + vec2(0.5 * mod(floor(q.y), 2.0), 0)); float k = lod(v, 0.48); c *= mix(1.0, 0.78 + 0.4 * laid(vec2(u, v) * 2.1, vec2(fwidth(u), fwidth(v)) * 2.1), k); c *= 1.0 - 0.45 * max(seam(f.x, 0.11, fwidth(u) * 2.1), seam(f.y, 0.11, fwidth(v) * 2.1)); c *= 0.86 + 0.28 * grain; }
  else if (m == 6) { float p = 0.28; float r = floor(v / p); float f = fract(v / p); float uu = u / 0.21 + 0.5 * mod(r, 2.0); float k = lod(v, p); float sh = laid(vec2(u / 0.21, v / p), vec2(fwidth(u) / 0.21, fwidth(v) / p)); c *= mix(1.0, 0.74 + 0.48 * sh, k); c *= 1.0 - seam(v / p - 0.05, 0.14, fwidth(v) / p) * 0.45; c *= 1.0 - 0.3 * seam(uu, 0.12, fwidth(u) / 0.21); c *= 0.86 + 0.26 * fb(vec2(u, v) * 0.6); }
  else if (m == 7) { float k = lod(u, 0.14); float s = sin(u / 0.14 * 6.283); c *= 1.0 + 0.22 * s * k; float rust = smoothstep(0.5, 0.75, fb(vec2(u * 0.7, v * 0.5) + x.z * 9.0)); c = mix(c, lin(vec3(0.55, 0.31, 0.18)), rust * 0.7); gloss = 0.18 * (1.0 - rust); }
  else if (m == 8) { float g = sat(0.35 + 0.5 * dot(reflect(Fwd.xyz, n), vec3(0, 0, 1))); vec3 refl = mix(lin(vec3(0.16, 0.19, 0.22)), SkyCol.rgb * 1.2 + SunCol.rgb * 0.06, g * 0.65); c = refl; float curtain = smoothstep(0.45, 0.5, abs(fract(u * 0.9) - 0.5)); em = vec3(1.0, 0.60, 0.24) * max(x.x, 0.0) * (2.2 + 0.3 * curtain); gloss = 0.5; ao = 0.4; }
  else if (m == 9) { float fl = 0.8 + 0.2 * sin(Tim.x * 13.0 + wp.x * 7.0) * sin(Tim.x * 7.7 + wp.y * 5.0); em = c * 5.0 * max(x.x, 0.65) * step(0.0, x.x) * fl; c *= 0.4; }
  else if (m == 10) { float k = fb(lp.xy * 2.1 + lp.z * 1.7); c *= 0.66 + 0.60 * k; float dab = vn(lp.xy * 7.0 + vec2(lp.z * 6.1, -lp.z * 4.3)); c *= mix(1.0, 0.72 + 0.62 * smoothstep(0.25, 0.8, dab), lod(lp.x + lp.y + lp.z, 0.5)); c *= 0.80 + 0.30 * smoothstep(-0.2, 1.0, n.z); ao = 0.75 + 0.25 * n.z; n = normalize(n + vec3(0, 0, 0.35)); }
  else if (m == 11) { float p = 0.22; float row = floor(u / p); float f = fract(u / p); float k = lod(u, p); float seg = floor((v + h1(vec2(row, 1.0)) * 3.0) / 2.6); c *= mix(1.0, 0.78 + 0.36 * h1(vec2(row, seg)), k); c *= 1.0 - 0.5 * seam(u / p, 0.09, fwidth(u) / p); c *= 0.88 + 0.22 * vn(vec2(u * 9.0, v * 1.2)); }
  else if (m == 12) { c *= 0.88 + 0.22 * vn(vec2(u * 7.0, v * 5.0)); }
  else if (m == 22) { c = flag(col.rg) * (0.93 + 0.10 * vn(col.rg * vec2(150.0, 80.0))); if (dot(n, Fwd.xyz) > 0.0) n = -n; }
  else if (m == 13) { gloss = 0.7; c *= 0.85 + 0.25 * grain; }
  else if (m == 14) { c *= 0.86 + 0.26 * fb(vec2(u, v) * 1.4 + x.z * 5.0); }
  else if (m == 15) { c *= 0.72 + 0.5 * fb(wp.xy * 2.3 + wp.z * 2.0); }
  else if (m == 16) { c *= 0.55 + 0.75 * sat(lp.z * 1.6); c *= 1.0 + 0.30 * (gust(wp.xy) - 0.4) * sat(Wind.z * 0.22) * sat(lp.z * 2.5); n = vec3(0, 0, 1); ao = 0.9; }
  else if (m == 17) { c *= 0.80 + 0.36 * fb(lp.xy * 5.0 + lp.z * 4.0); }
  else if (m == 18) { em = vec3(1.0, 0.86, 0.62) * max(x.x, 0.0) * 6.0; c = vec3(0.8); }
  else if (m == 20) { float fw = max(fwidth(u), fwidth(v)) * 2.0 + 1e-4; float s = sat((0.25 - abs(fract(u * 2.0 - 0.25) - 0.5)) / fw + 0.5); float d = sat((0.13 - length(fract(vec2(u * 2.0, v * 2.0)) - 0.5)) / fw + 0.5) * (1.0 - smoothstep(0.2, 0.6, fw)); c *= 0.90 + 0.10 * s; c = mix(c, c * 0.72, d); if (v < 0.95) c = lin(vec3(0.36, 0.24, 0.16)) * (1.15 - 0.3 * seam(u / 0.3, 0.07, fwidth(u) / 0.3)); }
  else c *= 0.94 + 0.12 * grain;
  if (xi.w > 0.5 && m != 9 && m != 18) { float s = soot(wp.xy - (xi.w < 1.5 ? wn.xy * 0.45 : vec2(0))); if (xi.w > 1.5) s *= 1.0 - smoothstep(0.5, 2.4, wp.z - textureLod(HeightT, (wp.xy + 0.5) / S, 0.0).r); if (s > 0.01) { float k = smoothstep(0.02, 0.85, s * (0.70 + 0.62 * fb(vec2(u, v) * 1.7 + x.z * 9.0) + 0.25 * vn(vec2(u * 7.0, v * 0.8)))); c = mix(c, vec3(0.017, 0.015, 0.014) * (0.7 + 0.9 * vn(vec2(u, v) * 9.0)), k * (m == 8 ? 0.65 : 0.95)); em *= 1.0 - k; gloss *= 1.0 - k * 0.8; } }
  // weather on every upward face
  float snow = textureLod(CoarseT, wp.xy / S, 0.0).b; if (m != 8 && m != 9 && m != 16 && m != 18 && m != 11 && m != 20 && m != 17 && m != 12 && m != 21 && m != 22 && !roofed) { float k = smoothstep(0.35, 0.75, n.z) * smoothstep(0.02, 0.35, snow * (0.7 + 0.6 * vn(wp.xy * 1.7))); c = mix(c, vec3(0.80, 0.85, 0.92), k); }
  if (!roofed) { c *= 1.0 - 0.28 * Wet.x * smoothstep(0.0, 0.6, n.z); gloss += Wet.x * 0.25 * sat(n.z); }
  ao *= 0.72 + 0.28 * sat((wp.z - textureLod(HeightT, (wp.xy + 0.5) / S, 0.0).r) * 0.9 + 0.1);
  if (pc.A.y > 0.5) em *= x.y > 0.9 ? 1.0 : 0.16; // lit glass that can be seen through does not glare
  if (x.y > 1.5) { float up = 0.72 + 0.28 * n.z; float day = smoothstep(0.10, 0.42, dot(SkyCol.rgb, vec3(0.3, 0.5, 0.2))); em += c * up * (SkyCol.rgb * mix(0.25, 1.5, day) + SunCol.rgb * 0.42 * day + vec3(1.0, 0.60, 0.28) * 0.75 * max(x.x, 0.0)); } // a room behind glass: at night without a lamp it is darker than the street
  o0 = vec4(haze(shade(c, n, wp, gloss, ao) + em, wp), min(x.y, 1.0)); o1 = vec4(n * 0.5 + 0.5, m == 16 ? 1.0 : x.z);
}
""";

    public const string TerrainVs = Common + """
layout(location=0) in vec2 tile; layout(location=0) out vec3 wp;
void main() { int n = int(pc.A.y); vec2 g = vec2(gl_VertexIndex % (n + 1), gl_VertexIndex / (n + 1)) * pc.A.z; vec2 p = min(tile + g, pc.B.xy); wp = vec3(p, textureLod(HeightT, (p + 0.5) / S, 0.0).r); gl_Position = (pc.A.x > 0.5 ? SVP : VP) * vec4(wp, 1); }
""";

    public const string TerrainFs = Common + Light + """
layout(location=0) in vec3 wp; layout(location=0) out vec4 o0; layout(location=1) out vec4 o1;
vec4 ctl(ivec2 i) { return texelFetch(CtlT, i & 1023, 0) * 255.0; }
void main() {
  vec2 p = wp.xy; vec2 uv = (p + 0.5) / S; float e = 1.0 / S;
  float hx = textureLod(HeightT, uv + vec2(e, 0), 0.0).r - textureLod(HeightT, uv - vec2(e, 0), 0.0).r, hy = textureLod(HeightT, uv + vec2(0, e), 0.0).r - textureLod(HeightT, uv - vec2(0, e), 0.0).r;
  vec3 n = normalize(vec3(-hx, -hy, 2.0)); vec3 lie = n; float slope = 1.0 - n.z;
  vec4 co = textureLod(CoarseT, p / S, 0.0); float grass = co.r, moist = co.g, snow = co.b;
  float big = fb(p / 23.0), mid = fb(p / 3.7), fine = vn(p * 5.3) * 0.6 + vn(p * 11.7) * 0.4; float det = 1.0 - smoothstep(0.05, 0.35, fwidth(p.x) + fwidth(p.y));
  // soils, softened by wandering the lookup a little
  vec2 w = p + (vec2(vn(p * 0.9), vn(p * 0.9 + 37.0)) - 0.5) * 2.6 + (vec2(vn(p * 3.1), vn(p * 3.1 + 11.0)) - 0.5) * 0.9; vec2 q = w - 0.5; ivec2 b = ivec2(floor(q)); vec2 f = fract(q);
  vec3 c = vec3(0); float gr = 0.0, till = 0.0, rock = 0.0, sand = 0.0;
  float green = sat(grass * 0.75 + moist * 0.45) * (0.35 + 0.65 * Tim.z);
  vec3 lush = mix(lin(vec3(0.46, 0.52, 0.29)), lin(vec3(0.34, 0.45, 0.24)), big), straw = mix(lin(vec3(0.76, 0.67, 0.44)), lin(vec3(0.66, 0.56, 0.35)), big);
  for (int k = 0; k < 4; k++) { ivec2 o = ivec2(k & 1, k >> 1); float wt = (o.x == 1 ? f.x : 1.0 - f.x) * (o.y == 1 ? f.y : 1.0 - f.y); int s = int(ctl(b + o).r + 0.5) & 7; vec3 a;
    if (s == 0) { a = mix(straw, lush, smoothstep(0.18, 0.72, green)); gr += wt; }
    else if (s == 1) { a = mix(lin(vec3(0.74, 0.62, 0.39)), mix(straw, lush, 0.5), smoothstep(0.35, 0.9, green)); gr += wt * 0.5; }
    else if (s == 2) { a = mix(lin(vec3(0.83, 0.62, 0.40)), lin(vec3(0.75, 0.47, 0.30)), big); sand += wt; }
    else if (s == 3) { a = mix(lin(vec3(0.56, 0.52, 0.47)), lin(vec3(0.43, 0.40, 0.37)), mid); rock += wt; }
    else if (s == 4) { a = mix(lin(vec3(0.38, 0.33, 0.19)), lin(vec3(0.28, 0.32, 0.15)), big * 0.6 + green * 0.5); gr += wt * 0.35; }
    else if (s == 5) { a = mix(lin(vec3(0.63, 0.54, 0.39)), lin(vec3(0.50, 0.43, 0.31)), mid); }
    else if (s == 6) { a = lin(vec3(0.42, 0.29, 0.19)); till += wt; }
    else a = lin(vec3(0.58, 0.54, 0.49)) * (0.8 + 0.4 * fine);
    c += a * wt; }
  c *= 0.80 + 0.40 * mid; c *= 1.0 + (fine - 0.5) * 0.34 * det; if (gr > 0.2) { float tuft = smoothstep(0.55, 0.8, vn(p * 2.3) * 0.6 + vn(p * 6.1) * 0.4); c = mix(c, c * vec3(0.72, 0.80, 0.62), tuft * gr * 0.6 * det); }
  float steep = smoothstep(0.10, 0.24, slope); vec3 cliff = mix(lin(vec3(0.55, 0.50, 0.45)), lin(vec3(0.38, 0.35, 0.33)), fb(vec2(wp.z * 1.4 + mid * 2.0, big * 4.0)));
  vec3 strata = mix(lin(vec3(0.78, 0.46, 0.29)), lin(vec3(0.60, 0.32, 0.22)), smoothstep(0.35, 0.65, vn(vec2(wp.z * 1.9 + big * 1.5, 4.0)))); strata = mix(strata, lin(vec3(0.86, 0.68, 0.48)), smoothstep(0.66, 0.74, vn(vec2(wp.z * 0.9 + 9.0, 1.0)))); c = mix(c, mix(cliff, strata, smoothstep(0.2, 0.7, sand)), steep);
  if (till > 0.4) { float fur = sin(p.y * 6.283 / 0.66); c *= 1.0 + 0.22 * fur * det * till; n = normalize(n + vec3(0, cos(p.y * 6.283 / 0.66) * 0.35 * det * till, 0)); }
  // trodden ground
  vec2 qq = p + (vec2(vn(p * 1.7), vn(p * 1.7 + 19.0)) - 0.5) * 1.1 - 0.5; ivec2 bi = ivec2(floor(qq)); vec2 ff = fract(qq); vec4 c0 = ctl(bi), c1 = ctl(bi + ivec2(1, 0)), c2 = ctl(bi + ivec2(0, 1)), c3 = ctl(bi + ivec2(1, 1));
  float wear = mix(mix(c0.g, c1.g, ff.x), mix(c2.g, c3.g, ff.x), ff.y); float path = smoothstep(38.0, 150.0, wear + (mid - 0.5) * 70.0);
  vec4 dm = vec4(lessThan(abs(vec4(c0.b, c1.b, c2.b, c3.b) - 1.0), vec4(0.5))); path = max(path, mix(mix(dm.x, dm.y, ff.x), mix(dm.z, dm.w, ff.x), ff.y));
  // the wind goes through long grass in waves
  if (gr > 0.05) c *= 1.0 + (gust(p) - 0.42) * 0.20 * gr * (1.0 - path) * sat(Wind.z * 0.18);
  float pool = co.a, wetg = sat(smoothstep(0.62, 0.95, moist) * 0.7 + Wet.x * 0.6 + pool * 0.8);
  vec3 dirt = mix(lin(vec3(0.70, 0.55, 0.38)), lin(vec3(0.58, 0.43, 0.29)), mid); dirt = mix(dirt, lin(vec3(0.78, 0.52, 0.34)), sand * 0.6); dirt *= 0.88 + 0.26 * fine; float peb = smoothstep(0.80, 0.9, vn(p * 7.7)); dirt = mix(dirt, dirt * 1.35, peb * 0.5 * det); dirt = mix(dirt, dirt * 0.48, wetg);
  c = mix(c, dirt, path); c = mix(c, c * 0.72, wetg * (1.0 - path) * 0.6);
  // water stands where the ground dips and where wheels and feet have worn it, and spreads from there the more of it there is
  float gloss = 0.0, puddle = 0.0, brim = 0.0; if (pool > 0.02) { vec2 r = vec2(3.0 * e, 0); float dip = (textureLod(HeightT, uv + r.xy, 0.0).r + textureLod(HeightT, uv - r.xy, 0.0).r + textureLod(HeightT, uv + r.yx, 0.0).r + textureLod(HeightT, uv - r.yx, 0.0).r) * 0.25 - wp.z; float lie_ = fb(p / 2.3 + 5.0) + clamp(dip * 3.0, -0.10, 0.16); float edge = mix(0.84, 0.535, pool * (0.42 + 0.58 * path)); float lie2 = smoothstep(0.02, 0.10, pool) * (1.0 - smoothstep(0.02, 0.07, slope)); puddle = smoothstep(edge, edge + 0.035, lie_) * lie2; brim = smoothstep(edge - 0.07, edge, lie_) * lie2; }
  // what a fire has left: black stubble, streaks of white ash, and for a while a glow in it
  vec3 glow = vec3(0); { vec4 sc = floor((vec4(c0.r, c1.r, c2.r, c3.r) + 0.5) / 8.0); float s = mix(mix(sc.x, sc.y, ff.x), mix(sc.z, sc.w, ff.x), ff.y) / 30.0; if (s > 0.01) { float k = smoothstep(0.03, 0.62, s * (0.72 + 0.56 * mid) - path * 0.25); vec3 ash = mix(vec3(0.020, 0.018, 0.016), vec3(0.055, 0.050, 0.046), fine); ash = mix(ash, vec3(0.26, 0.25, 0.24), smoothstep(0.66, 0.86, vn(p * 1.9) * 0.55 + vn(p * 7.3) * 0.45) * 0.55 * smoothstep(0.45, 0.9, s)); c = mix(c, ash, k * 0.94); gloss *= 1.0 - k;
    vec4 e = vec4(greaterThan(sc, vec4(30.5))); float em = mix(mix(e.x, e.y, ff.x), mix(e.z, e.w, ff.x), ff.y); if (em > 0.0) { float spot = smoothstep(0.60, 0.92, vn(p * 6.7) * 0.5 + vn(p * 15.1) * 0.5) ; float puls = 0.55 + 0.45 * vn(p * 1.3 + vec2(Tim.x * 0.8, Tim.x * 0.5)); glow = vec3(1.0, 0.22, 0.035) * em * spot * puls * 3.4; } } }
  // the gravel under a railroad, spilling over a little at its edges
  { vec4 rl = vec4(lessThan(abs(vec4(c0.b, c1.b, c2.b, c3.b) - 4.0), vec4(0.5))); float bal = mix(mix(rl.x, rl.y, ff.x), mix(rl.z, rl.w, ff.x), ff.y); if (bal > 0.01) { bal = smoothstep(0.36, 0.62, bal + (fine - 0.5) * 0.30 * det);
    float g = mix(0.5, h1(floor(p * 9.0)), 1.0 - smoothstep(0.25, 0.8, (fwidth(p.x) + fwidth(p.y)) * 4.5)); c = mix(c, mix(lin(vec3(0.50, 0.46, 0.42)), lin(vec3(0.34, 0.31, 0.29)), g) * (0.85 + 0.3 * mid), bal); puddle *= 1.0 - bal; } }
  // what has been laid on top
  vec4 here = ctl(ivec2(floor(p))); int pv = int(here.b + 0.5); float flatk = 1.0;
  if (pv == 2) { vec2 s = p * 3.6; s.x += 0.5 * mod(floor(s.y), 2.0); vec2 id = floor(s); vec2 r = fract(s) - 0.5; r += (h2(id) - 0.5) * 0.14; float d = length(max(abs(r) - 0.24, 0.0)); float fw = (fwidth(p.x) + fwidth(p.y)) * 1.8; float st = (1.0 - smoothstep(0.12 - fw * 0.35, 0.24 + fw * 0.35, d)); vec3 a = mix(lin(vec3(0.47, 0.45, 0.43)), lin(vec3(0.66, 0.61, 0.55)), h1(id)); a = mix(a, lin(vec3(0.55, 0.43, 0.36)), step(0.86, h1(id + 9.0))); a *= 0.9 + 0.2 * fine; vec3 gap = lin(vec3(0.30, 0.26, 0.22)); c = mix(mix(gap, a, 0.72), mix(gap, a, st), det); n = normalize(n + vec3(r * 1.1 * det * st, 0)); c = mix(c, dirt, smoothstep(0.62, 0.8, big) * 0.35); gloss = 0.05 + wetg * 0.5; c *= 1.0 - wetg * 0.35; puddle *= 0.8; }
  else if (pv == 6) { vec2 s = p * 0.95; s.y += 0.37 * mod(floor(s.x), 2.0); vec2 r = fract(s); float fw = (fwidth(p.x) + fwidth(p.y)) * 0.6; float ed = max(seam(s.x, 0.055, fw), seam(s.y, 0.055, fw)); vec3 a = mix(lin(vec3(0.66, 0.62, 0.56)), lin(vec3(0.76, 0.71, 0.63)), h1(floor(s))); a *= 0.88 + 0.22 * mid; c = a * mix(1.0, 0.55, ed); gloss = wetg * 0.4; c *= 1.0 - wetg * 0.3; puddle *= 0.55; }
  else if (pv == 3) { c = lin(vec3(0.45, 0.35, 0.25)); puddle = 0.0; }
  float wd = mix(mix(c0.a, c1.a, ff.x), mix(c2.a, c3.a, ff.x), ff.y) / 255.0; c = mix(c, c * 0.55, smoothstep(0.004, 0.12, wd));
  puddle *= 1.0 - smoothstep(0.10, 0.5, snow); bool glass = Right.w > 0.5; if (glass) c *= 1.0 - 0.26 * brim * (1.0 - snow); if (puddle > 0.01 && glass) { c = mix(c, c * 0.46, puddle); n = normalize(mix(n, vec3(0, 0, 1), puddle)); gloss = max(gloss, puddle * 0.5); }
  else if (puddle > 0.01) { float rip = Wet.x > 0.05 ? sin(length(fract(p * 1.3) - h2(floor(p * 1.3))) * 34.0 - Tim.x * 11.0) * 0.12 * Wet.x : 0.0; c = mix(c, mix(lin(vec3(0.24, 0.20, 0.16)), SkyCol.rgb * 0.9, 0.55 + rip), puddle * 0.85); n = normalize(mix(n, vec3(0, 0, 1), puddle)); gloss = max(gloss, puddle * 0.9); }
  float sk = smoothstep(0.02, 0.30, snow * (0.65 + 0.7 * mid) - path * (0.22 + 0.5 * fine * mid)) * (1.0 - steep * 0.8) * step(wd, 0.02); c = mix(c, mix(vec3(0.78, 0.84, 0.92), vec3(0.90, 0.93, 0.97), mid), sk); gloss *= 1.0 - sk;
  float con = texelFetch(CtlT, ivec2(floor(p)) & 1023, 0).b;
  if (pv > 1) glow = vec3(0); float sheet = (pv == 2 || pv == 6 ? 1.0 : 0.30 * path) * smoothstep(0.25, 0.9, wetg) * (1.0 - sk) * step(wd, 0.02); // what the mirror pass is told: 2 and more is a puddle, 4 and more is ground that is merely wet
  o0 = vec4(haze(shade(c, n, wp, gloss, 1.0) + glow, wp), !glass ? 1.0 : puddle > 0.25 || sheet < 0.02 ? 2.0 + puddle * (1.0 - sk) : 4.0 + sheet); o1 = vec4(lie * 0.5 + 0.5, 0.0); // the lie of the land, without the rounding of cobbles: those are not edges to draw a line along

}
""";

    public const string WaterVs = Common + """
layout(location=0) in vec2 tile; layout(location=0) out vec3 wp;
void main() { vec2 g = vec2[6](vec2(0, 0), vec2(1, 0), vec2(1, 1), vec2(0, 0), vec2(1, 1), vec2(0, 1))[gl_VertexIndex] * 64.0; wp = vec3(tile + g, SunCol.w); gl_Position = VP * vec4(wp, 1); }
""";
    public const string WaterFs = Common + Light + """
layout(location=0) in vec3 wp; layout(location=0) out vec4 o0;
void main() {
  vec2 p = wp.xy; float bed = textureLod(HeightT, (p + 0.5) / S, 0.0).r; float d = wp.z - bed; if (d <= 0.0) discard; float t = Tim.x;
  vec2 fl = vec2(0.10, 1.0) * t * 0.55; float a = fb(p * 0.55 - fl * 0.5), b = fb(p * 1.6 + vec2(t * 0.11, -t * 0.62)); vec2 g = vec2(fb(p * 1.2 - fl + 0.35) - fb(p * 1.2 - fl - 0.35), a - b) * 0.55 * (1.0 + Wind.z * 0.1);
  if (Wet.x > 0.03) { vec2 id = floor(p * 1.6); vec2 r = fract(p * 1.6) - h2(id); float ph = fract(t * 1.2 + h1(id)); float l = length(r); g += normalize(r + 1e-3) * sin((l - ph) * 30.0) * smoothstep(0.25, 0.0, abs(l - ph * 0.8)) * 0.35 * Wet.x; }
  vec3 n = normalize(vec3(g, 1)); float fres = (0.10 + 0.55 * pow(1.0 - sat(dot(-Fwd.xyz, n)), 2.0)) * (Right.w > 0.5 ? 0.75 : 1.0);
  vec3 deep = mix(lin(vec3(0.42, 0.42, 0.30)), lin(vec3(0.14, 0.25, 0.27)), smoothstep(0.0, 1.3, d)); float sh = sunAt(wp, vec3(0, 0, 1)) * cloudShade(p);
  vec3 L = SunCol.rgb * sat(SunDir.z) * sh * 0.8 + SkyCol.rgb; vec3 c = deep * L; c = mix(c, SkyCol.rgb * 1.15 + SunCol.rgb * 0.05, fres); vec3 h = normalize(SunDir.xyz - Fwd.xyz); c += SunCol.rgb * pow(sat(dot(n, h)), 130.0) * 1.4 * sh;
  uvec2 near = lamps(); while ((near.x | near.y) != 0u) { int i; if (near.x != 0u) { i = findLSB(near.x); near.x &= near.x - 1u; } else { i = 32 + findLSB(near.y); near.y &= near.y - 1u; } vec3 v = LP[i].xyz - wp; float q = dot(v, v) / (LP[i].w * LP[i].w); if (q < 1.0) { vec3 r = normalize(v); c += LC[i].rgb * (1.0 - q) * (1.0 - q) * (0.05 + 0.6 * pow(sat(dot(n, normalize(r - Fwd.xyz))), 60.0)); } }
  float foam = smoothstep(0.13, 0.02, d + (a - 0.5) * 0.16) * 0.55 + smoothstep(0.74, 0.8, a) * 0.12; c = mix(c, L * 0.8, foam);
  float ice = smoothstep(0.35, 0.7, textureLod(CoarseT, p / S, 0.0).b); c = mix(c, vec3(0.62, 0.74, 0.82) * L * (0.8 + 0.3 * a), ice * 0.85);
  o0 = vec4(haze(c, wp), sat(0.50 + d * 0.9 + foam + ice));
}
""";

    public const string TextVs = Common + """
layout(location=0) in vec3 P; layout(location=1) in vec2 U; layout(location=2) in vec4 C; layout(location=0) out vec2 uv; layout(location=1) out vec4 col; layout(location=2) out vec3 wp;
void main() { wp = P + pc.A.xyz; uv = U; col = vec4(lin(C.rgb), C.a * pc.A.w); gl_Position = VP * vec4(wp, 1); gl_Position.z -= 0.00004; }
""";
    public const string TextFs = Common + Light + """
layout(location=0) in vec2 uv; layout(location=1) in vec4 col; layout(location=2) in vec3 wp; layout(location=0) out vec4 o0;
void main() { float a = texture(GlyphT, uv).r; a *= 0.86 + 0.2 * vn(wp.xz * 9.0 + wp.y * 9.0); if (a < 0.03) discard; o0 = vec4(haze(shade(col.rgb, -Fwd.xyz, wp, 0.0, 1.0), wp), a * col.a); }
""";

    public const string PuffVs = Common + """
layout(location=0) in vec4 P; layout(location=1) in vec4 C; layout(location=2) in vec4 Q; // position and size, colour, spin, kind, glow, stretch
layout(location=0) out vec2 uv; layout(location=1) out vec4 col; layout(location=2) flat out vec4 q; layout(location=3) out vec3 wp;
void main() { vec2 g = vec2[6](vec2(-1, -1), vec2(1, -1), vec2(1, 1), vec2(-1, -1), vec2(1, 1), vec2(-1, 1))[gl_VertexIndex]; uv = g; float s = sin(Q.x), c = cos(Q.x); vec2 r = vec2(g.x * c - g.y * s * Q.w, g.x * s + g.y * c * Q.w) * P.w; wp = P.xyz + Right.xyz * r.x + Up.xyz * r.y; if (Q.y > 2.5) wp = P.xyz + vec3(g * P.w, 0.02); if (Q.y > 3.5) wp = P.xyz + vec3(g.x * c - g.y * s * Q.w, g.x * s + g.y * c * Q.w, 0.0) * P.w + vec3(0, 0, 0.022); col = C; q = Q; gl_Position = VP * vec4(wp, 1); }
""";
    public const string PuffFs = Common + Light + """
layout(location=0) in vec2 uv; layout(location=1) in vec4 col; layout(location=2) flat in vec4 q; layout(location=3) in vec3 wp; layout(location=0) out vec4 o0;
void main() { float r = length(uv);
  if (q.y < -0.5) { // a tongue of flame: stands on its foot, narrows to a point, and the point never holds still
    float s = -q.y * 37.0, h = uv.y * 0.5 + 0.5, t = Tim.x; float top = 0.62 + 0.38 * vn(vec2(t * 3.1 + s, s * 1.7)); float k = h / top; if (k > 1.0) discard;
    float bend = (vn(vec2(s + h * 1.7 - t * 2.3, s * 3.1)) - 0.5) * 1.3 * k * k + (vn(vec2(uv.x * 1.4 + s, h * 4.2 - t * 5.4)) - 0.5) * 0.75 * k; float w = 0.76 * smoothstep(-0.16, 0.30, k) * pow(1.0 - k, 0.95) * (0.80 + 0.45 * vn(vec2(s * 5.0 + uv.x, h * 6.0 - t * 4.7))) + 0.012; float x = abs(uv.x + bend) / w; if (x > 1.0) discard;
    float body = 1.0 - smoothstep(0.45, 1.0, x), core = body * (1.0 - k * 0.85); vec3 f = mix(vec3(0.62, 0.045, 0.004), vec3(0.95, 0.20, 0.014), smoothstep(0.04, 0.40, core)); f = mix(f, vec3(1.0, 0.46, 0.07), smoothstep(0.38, 0.72, core)); f = mix(f, vec3(1.0, 0.72, 0.26), smoothstep(0.76, 1.0, core));
    o0 = vec4(f * col.rgb * q.z * (0.55 + 0.75 * core), col.a * smoothstep(0.0, 0.35, body) * (1.0 - 0.55 * k) * smoothstep(0.0, 0.22, h)); return; }
  if (q.y > 3.1 && q.y < 3.5) { // something spilt: a hard edge, a dark wet face and the sky in it
    float e = r + (vn(uv * 2.6 + wp.xy * 3.0) - 0.5) * 0.34; float k = 1.0 - smoothstep(0.74, 0.80, e); if (k <= 0.01) discard; float sheen = smoothstep(0.45, 0.75, vn(wp.xy * 2.3 + 7.0)); float film = vn(wp.xy * 5.0 + 3.0) * 6.28; vec3 oil = 0.5 + 0.5 * cos(film + vec3(0.0, 2.1, 4.2));
    vec3 c = lin(col.rgb) * (SkyCol.rgb + SunCol.rgb * 0.3) + SkyCol.rgb * (0.05 + 0.20 * sheen) * mix(vec3(1), oil, 0.13); o0 = vec4(haze(c, wp), col.a * k * (0.80 + 0.20 * smoothstep(0.5, 0.75, e))); return; }
  if (q.y > 3.5) { float e; // boots, shod hooves, cloven hooves, paws and wheel ruts
    if (q.y < 4.5) e = min(length((uv - vec2(0.34, 0.0)) / vec2(0.64, 0.92)), length((uv - vec2(-0.70, 0.0)) / vec2(0.29, 0.70)));
    else if (q.y < 5.5) e = r > 0.98 ? 2.0 : (r > 0.52 && !(uv.x < -0.35 && abs(uv.y) < 0.42) ? 0.6 : 1.12);
    else if (q.y < 6.5) e = length((vec2(uv.x, abs(uv.y)) - vec2(0.0, 0.48)) / vec2(0.95 - 0.2 * abs(uv.y), 0.40));
    else if (q.y < 7.5) e = min(length((uv - vec2(-0.35, 0.0)) / vec2(0.45, 0.55)), min(length((vec2(uv.x, abs(uv.y)) - vec2(0.55, 0.28)) / vec2(0.30, 0.22)), length((vec2(uv.x, abs(uv.y)) - vec2(0.20, 0.74)) / vec2(0.28, 0.20))));
    else e = abs(uv.y) * 1.02; float k = 1.0 - smoothstep(0.80, 1.15, e); if (k <= 0.01) discard; o0 = vec4(haze(lin(col.rgb) * SkyCol.rgb, wp), col.a * k); return; }
  if (r > 1.0) discard; float a = col.a; if (q.y < 0.5) { a *= smoothstep(1.0, 0.25, r + (vn(uv * 2.2 + q.x * 7.0) - 0.5) * 0.7); } else if (q.y < 1.5) a *= smoothstep(1.0, 0.0, r); else if (q.y < 2.5) a *= step(r, 0.9); else a *= smoothstep(1.0, 0.45, r);
  vec3 c = lin(col.rgb); vec3 L = SunCol.rgb * 0.55 * (0.4 + 0.6 * sat(0.5 + 0.5 * (uv.y * 0.6 + SunDir.z))) + SkyCol.rgb; vec3 o = q.z > 0.0 ? c * q.z : c * L; if (q.y > 2.5) o = c; o0 = vec4(q.z > 0.0 ? o : haze(o, wp), a); }
""";

    // rain, snow and blown dust live only on the graphics card: every drop's place follows from its number and the clock
    public const string SkyfallVs = Common + """
layout(location=0) out vec2 uv; layout(location=1) flat out float al;
// four numbers from one, without any likeness between neighbours: with the simple hash the flakes fell in rows
vec4 lots(uint n) { uvec4 v = uvec4(n, n ^ 0x9E3779B9u, n + 0x7F4A7C15u, n * 747796405u) * 1664525u + 1013904223u; for (int k = 0; k < 2; k++) { v.x += v.y * v.w; v.y += v.z * v.x; v.z += v.x * v.y; v.w += v.y * v.z; v ^= v >> 16u; } return vec4(v >> 8u) / 16777216.0; }
void main() {
  vec2 g = vec2[6](vec2(-1, -1), vec2(1, -1), vec2(1, 1), vec2(-1, -1), vec2(1, 1), vec2(-1, 1))[gl_VertexIndex]; uv = g;
  // The flakes hang in boxes of fixed sizes, each twice the last. Zooming fades from one box to the next, so that none of them has to move.
  float kind = pc.A.x, z = log2(max(Eye.w * 2.6 + 10.0, 8.0) / 8.0), top = ceil(z), box = top + mod(top + float(gl_InstanceIndex & 1), 2.0), R = 8.0 * exp2(box), H = 18.0 + R * 0.25, much = box > top + 0.5 ? 1.0 - (top - z) : top - z; uint no = uint(gl_InstanceIndex) + uint(box) * 1000003u; vec4 r = lots(no), t = lots(no + 500000009u); float i = t.y * 6.2832; float sp = kind < 0.5 ? 26.0 : kind < 1.5 ? 2.2 : kind < 2.5 ? 0.35 : 19.0; float far = kind < 0.5 ? 1.2 : kind < 1.5 ? 0.9 : kind < 2.5 ? 2.6 : 0.48; vec3 vel = vec3(Wind.xy * far, -sp * (0.8 + 0.4 * r.z));
  vec3 b = vec3(r.xy * R * 2.0 + pc.A.yz, t.x * H + vel.z * Tim.x); if (kind > 0.5 && kind < 1.5) b.xy += vec2(cos(Tim.x * 0.9 + i), sin(Tim.x * 0.7 + i * 1.3)) * 0.6;
  vec2 c = Eye.xy; vec3 p = vec3(mod(b.xy - c + R, 2.0 * R) - R + c, mod(b.z, H)); float gz = textureLod(HeightT, (p.xy + 0.5) / S, 0.0).r; p.z += gz;
  al = sat(much * 2.0 - r.w); if (Ply.w > 0.5 && p.x > Box.x && p.x < Box.z && p.y > Box.y && p.y < Box.w) al = 0.0; vec3 d = normalize(vel);
  float px = Eye.w * 2.0 * Scr.w; if (kind < 0.5) { vec3 sd = normalize(cross(d, Fwd.xyz)); p += d * g.y * 0.42 + sd * g.x * max(0.011, px * 0.6); al *= 0.40; } else if (kind < 1.5) { float s = max(0.045 + 0.04 * t.z, px * 1.1); p += Right.xyz * g.x * s + Up.xyz * g.y * s; al *= 0.85; } else if (kind > 2.5) { float s = max(0.030 + 0.034 * t.z * t.z, px * 0.95); p += normalize(cross(d, Fwd.xyz)) * g.x * s + d * g.y * s * 2.6; al *= 0.95; } else { vec3 sd = normalize(cross(d, Fwd.xyz)); p += d * g.y * 0.9 + sd * g.x * 0.03; al *= 0.30; }
  gl_Position = VP * vec4(p, 1);
}
""";
    public const string SkyfallFs = Common + """
layout(location=0) in vec2 uv; layout(location=1) flat in float al; layout(location=0) out vec4 o0;
void main() { if (al <= 0.0) discard; vec3 L = SkyCol.rgb * 1.5 + SunCol.rgb * 0.25 + vec3(0.02); if (pc.A.x < 0.5) o0 = vec4(L * vec3(0.75, 0.82, 0.9), al * (1.0 - abs(uv.x)) * (1.0 - abs(uv.y) * 0.8)); else if (pc.A.x < 1.5) o0 = vec4(L * 1.1, al * smoothstep(1.0, 0.4, length(uv))); else if (pc.A.x > 2.5) o0 = vec4(L * vec3(1.30, 1.36, 1.42) + vec3(0.03), al * smoothstep(1.0, 0.55, length(uv))); else o0 = vec4(FogCol.rgb * 1.1, al * (1.0 - abs(uv.x)) * (1.0 - abs(uv.y))); }
""";

    public const string FullVs = """
#version 450
layout(location=0) out vec2 uv; void main() { uv = vec2((gl_VertexIndex << 1) & 2, gl_VertexIndex & 2); gl_Position = vec4(uv * 2.0 - 1.0, 0, 1); }
""";

    /// <summary>Pen lines where depth or direction jumps, and soft shade in corners. Multiplied over the picture before anything see-through is drawn.</summary>
    public const string InkFs = Common + """
layout(location=0) in vec2 uv; layout(location=0) out vec4 o0;
float D(vec2 u) { return textureLod(DepthT, u, 0.0).r * 2.0 * Fwd.w; }
void main() {
  vec2 px = Scr.zw; float d = D(uv); vec4 n4 = textureLod(NormalT, uv, 0.0); vec3 n = n4.xyz * 2.0 - 1.0; float mp = Eye.w * 2.0 * Scr.w; // metres a pixel
  float th = clamp(0.035 / mp, 0.55, 1.35); vec2 o = px * th; float e = 0.0, en = 0.0, ei = 0.0; vec2 k[4] = vec2[4](vec2(1, 0), vec2(-1, 0), vec2(0, 1), vec2(0, -1)); float sl = mp * th / max(0.18, abs(dot(n, Fwd.xyz)));
  if (n4.a < 0.998) for (int i = 0; i < 4; i++) { float q = D(uv + k[i] * o); float far = q - d; e = max(e, smoothstep(0.10 + sl * 3.0, 0.30 + sl * 6.0, far)); vec4 m = textureLod(NormalT, uv + k[i] * o, 0.0); if (m.a > 0.998) continue; en = max(en, smoothstep(0.35, 0.9, 1.0 - dot(m.xyz * 2.0 - 1.0, n))); if (abs(m.a - n4.a) > 0.002) ei = max(ei, 0.55 * smoothstep(-0.06, 0.0, far)); }
  float line = max(max(e * 0.85, en * 0.38), ei * smoothstep(0.0, 0.02, n4.a)); line *= smoothstep(0.16, 0.03, mp) * 0.65 + 0.35;
  float ao = 0.0; float rad = clamp(0.9 / mp, 3.0, 60.0); float rot = h1(gl_FragCoord.xy) * 6.283; for (int i = 0; i < 10; i++) { float a = rot + float(i) * 2.4; float r = sqrt((float(i) + 0.5) / 10.0) * rad; vec2 off = vec2(cos(a), sin(a)) * r; vec3 dv = (Right.xyz * off.x - Up.xyz * off.y) * mp; float q = D(uv + off * px); vec3 v = dv + Fwd.xyz * (q - d); float l = length(v); ao += sat(dot(v / max(l, 0.01), n) - 0.12) * smoothstep(1.6, 0.4, l); }
  ao = 1.0 - ao / 10.0 * 1.15; vec3 ink = mix(vec3(1), vec3(0.16, 0.11, 0.09), line); o0 = vec4(ink * mix(vec3(0.62, 0.54, 0.52), vec3(1), sat(ao)), 1);
}
""";

    /// <summary>
    /// What wet ground and rivers mirror. The camera has no perspective, so a ray that bounces off level water runs almost straight up
    /// the picture, and what it meets there is what one would see in the water. What is not in the picture cannot be mirrored and gives way to sky.
    /// </summary>
    public const string MirrorFs = Common + Light + """
layout(location=0) in vec2 uv; layout(location=0) out vec4 o0;
float D(vec2 u) { return (textureLod(DepthT, u, 0.0).r - 0.5) * 2.0 * Fwd.w; }
// rings where drops fall: each square of the net gets one after another, somewhere else every time
vec2 rings(vec2 p, float much) { vec2 g = vec2(0); for (int k = 0; k < 2; k++) { vec2 q = p * (k == 0 ? 1.7 : 2.9) + float(k) * 17.3, id = floor(q); float t = Tim.x * 1.15 + h1(id + 3.1) * 9.0, no = floor(t), ph = t - no; if (h1(id + no * 1.7) > much) continue; vec2 r = q - id - 0.25 - 0.5 * h2(id + no * 7.7); float l = length(r), w = l - ph * 0.42; g += r / max(l, 1e-3) * sin(w * 46.0) * exp(-w * w * 420.0) * (1.0 - ph); } return g; }
void main() {
  vec4 here = texelFetch(ColorT, ivec2(gl_FragCoord.xy), 0); float k = here.a, d = D(uv); vec2 q = vec2(uv.x * 2.0 - 1.0, 1.0 - uv.y * 2.0), half_ = vec2(Eye.w * Scr.x * Scr.w, Eye.w); vec3 wp = Eye.xyz + Right.xyz * q.x * half_.x + Up.xyz * q.y * half_.y + Fwd.xyz * d;
  o0 = vec4(0); vec2 p = wp.xy; bool river = k > 1.5 && abs(wp.z - SunCol.w) < 0.02 && textureLod(HeightT, (p + 0.5) / S, 0.0).r < SunCol.w - 0.004; if (k < 2.004 && !river) return;
  vec3 n = vec3(0, 0, 1); float much = 0.0; float wind = Wind.z;
  if (river) { vec2 fl = vec2(0.10, 1.0) * Tim.x * 0.55; n.xy = vec2(vn(p * 1.2 - fl + 0.35) - vn(p * 1.2 - fl - 0.35), vn(p * 2.7 + fl.yx) - 0.5) * (0.05 + 0.012 * wind); if (Wet.x > 0.03) n.xy += rings(p, Wet.x) * 0.10; much = 0.52 * smoothstep(0.0, 0.25, SunCol.w - textureLod(HeightT, (p + 0.5) / S, 0.0).r) * (1.0 - smoothstep(0.35, 0.7, textureLod(CoarseT, p / S, 0.0).b)); }
  else if (k < 3.5) { n.xy = (vec2(vn(p * 3.1 + Tim.x * 0.9), vn(p * 3.1 + 41.0 - Tim.x * 0.8)) - 0.5) * 0.010 * wind; if (Wet.x > 0.03) n.xy += rings(p, Wet.x) * 0.16; much = 0.60 * (k - 2.0); }
  else { // every stone lies a little askew and is a little round, so that a street breaks up what it mirrors
    int pv = int(texelFetch(CtlT, ivec2(floor(p)) & 1023, 0).b * 255.0 + 0.5); much = k - 4.0; float fine = 1.0 - smoothstep(0.03, 0.12, Eye.w * 2.0 * Scr.w);
    if (pv == 2) { vec2 s = p * 3.6; s.x += 0.5 * mod(floor(s.y), 2.0); vec2 id = floor(s), r = fract(s) - 0.5; n.xy = ((h2(id + 4.0) - 0.5) * 0.10 + r * 0.24) * fine; much *= 0.42 * mix(0.7, 1.0 - smoothstep(0.26, 0.46, length(r)), fine); }
    else if (pv == 6) { vec2 s = p * 0.95; s.y += 0.37 * mod(floor(s.x), 2.0); n.xy = (h2(floor(s) + 4.0) - 0.5) * 0.030 + (vec2(vn(p * 5.0), vn(p * 5.0 + 9.0)) - 0.5) * 0.030; much *= 0.38; }
    else { n.xy = (vec2(vn(p * 6.0), vn(p * 6.0 + 9.0)) - 0.5) * 0.22; much *= 0.40; } }
  n = normalize(n); vec3 R = reflect(Fwd.xyz, n); vec3 go = vec3(dot(R, Right.xyz), dot(R, Up.xyz), dot(R, Fwd.xyz)); vec2 du = vec2(go.x / half_.x, -go.y / half_.y) * 0.5;
  // along the ray in growing strides, then back and forth to where it went in
  const int N = 30; float L = 18.0, last = 0.02, hit = -1.0; float jit = fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715))));
  for (int i = 0; i < N; i++) { float t = 0.04 + L * pow((float(i) + jit) / float(N), 1.8); vec2 u = uv + du * t; if (u.y < 0.0 || u.x < 0.0 || u.x > 1.0) break; float in_ = d + go.z * t - D(u); if (in_ > 0.03 && in_ < 0.8 + (t - last) * 1.2) { float a = last, b = t; for (int j = 0; j < 5; j++) { float m = (a + b) * 0.5; if (d + go.z * m - D(uv + du * m) > 0.03) b = m; else a = m; } hit = b; break; } last = t; }
  float cl = fb((p + R.xy / max(R.z, 0.2) * 60.0 - Misc.zw) / 34.0); vec3 sky = SkyCol.rgb * mix(0.86, 0.52 + 0.55 * cl, sat(Wind.w * 1.2)) * mix(0.55, 1.0, smoothstep(0.12, 0.40, SkyCol.g)) + SunCol.rgb * 0.02 + vec3(0.75, 0.8, 1.0) * Wet.w * 0.8; sky += SunCol.rgb * pow(sat(dot(R, SunDir.xyz)), 420.0) * 5.0 * (1.0 - sat(Wind.w * 1.3)); if (!river && k < 3.5) sky *= mix(0.86, 0.58, sat(Wet.x * 1.4)); vec3 c = sky;
  c += (SkyCol.rgb + vec3(0.02)) * (n.x + n.y) * (Wet.x > 0.03 && k < 3.5 ? 2.2 : 0.0); float seen = 0.0;
#ifdef RAYS
  if (Rt.z > 0.5) { vec4 g = met(wp + vec3(0, 0, 0.03), R, 60.0, true); if (g.w > 0.0) { c = min(g.rgb, vec3(9.0)); seen = 0.8; } }
#endif
  if (hit > 0.0) { vec2 u = uv + du * hit; float rim = smoothstep(0.0, 0.07, u.y) * smoothstep(0.0, 0.03, u.x) * smoothstep(0.0, 0.03, 1.0 - u.x) * (1.0 - smoothstep(L * 0.75, L, hit)); c = mix(c, min(textureLod(ColorT, u, 0.0).rgb, vec3(9.0)), rim); seen = max(seen, rim); }
  if (river) much *= mix(0.30, 1.0, seen);
  // lamps draw long streaks toward whoever looks, on the screen or off it
  float rough = river ? 0.10 : k < 3.5 ? 0.05 + Wet.x * 0.05 : 0.16; vec3 flat_ = reflect(Fwd.xyz, vec3(0, 0, 1)); for (int i = 0; i < int(Misc.x); i++) { vec3 v = LP[i].xyz - wp; float along = dot(v, R); if (along < 0.2 || along > 30.0) continue; vec3 off = v - R * along; float x = dot(off, Right.xyz), y = dot(off, normalize(cross(Right.xyz, flat_))); float wx = 0.05 + along * rough * 0.22, wy = 0.10 + along * rough * 2.6; c += LC[i].rgb * 0.55 * exp(-x * x / (wx * wx) - y * y / (wy * wy)) / (1.0 + along * 0.10); }
  o0 = vec4(haze(c, wp), sat(much));
}
""";
    /// <summary>Lays the mirror over the ground it was worked out for.</summary>
    public const string SheenFs = Common + """
layout(location=0) in vec2 uv; layout(location=0) out vec4 o0; void main() { o0 = texelFetch(MirrorT, ivec2(gl_FragCoord.xy), 0); if (o0.a < 0.004) discard; }
""";

    public const string BrightFs = Common + """
layout(location=0) in vec2 uv; layout(location=0) out vec4 o0;
void main() { vec2 px = pc.A.yz; vec3 c = vec3(0); for (int i = 0; i < 4; i++) { vec2 o = vec2(i & 1, i >> 1) * 2.0 - 1.0; vec3 a = min(textureLod(ColorT, uv + o * px, 0.0).rgb, vec3(12)); float l = max(a.r, max(a.g, a.b)); c += a * smoothstep(1.35, 2.8, l); } o0 = vec4(c * 0.25, 1); }
""";
    /// <summary>One direction of the glow's blur. SRC is swapped for the picture to read, so no pass ever names the one it writes.</summary>
    public const string BlurFs = Common + """
layout(location=0) in vec2 uv; layout(location=0) out vec4 o0;
void main() { vec2 dir = pc.A.x < 1.5 ? vec2(pc.A.y, 0) : vec2(0, pc.A.z); vec3 c = vec3(0); float w = 0.0; for (int i = -7; i <= 7; i++) { float g = exp(-float(i * i) / 22.0); c += textureLod(SRC, uv + dir * float(i), 0.0).rgb * g; w += g; } o0 = vec4(c / w, 1); }
""";

    public const string GradeFs = Common + """
layout(location=0) in vec2 uv; layout(location=0) out vec4 o0;
vec3 tone(vec3 x) { x *= 0.92; return clamp((x * (2.51 * x + 0.03)) / (x * (2.43 * x + 0.59) + 0.14), 0.0, 1.0); }
void main() {
  vec3 c = textureLod(ColorT, uv, 0.0).rgb + textureLod(BloomT, uv, 0.0).rgb * 0.75; c = tone(c); c = pow(c, vec3(1.0 / 2.2));
  float l = dot(c, vec3(0.3, 0.59, 0.11)); c = mix(vec3(l), c, 0.94); c = mix(c, c * vec3(1.03, 1.0, 0.94) + vec3(0.012, 0.006, 0.0), 0.7); // a little of the sepia plate
  vec2 q = uv * Scr.xy; float paper = fb(q * 0.22) * 0.6 + h1(q + fract(Tim.x) * 0.0) * 0.4; c *= 0.965 + 0.07 * paper;
  vec2 v = uv - 0.5; c *= 1.0 - dot(v, v) * 0.55 * pc.B.x; c = mix(c, mix(vec3(0.10, 0.04, 0.03), c, smoothstep(0.85, 0.35, length(v) * (0.6 + pc.B.y))), pc.B.y * 0.8); c = mix(c, vec3(l) * vec3(0.95, 0.88, 0.76), pc.B.z); c *= 1.0 - pc.B.w; o0 = vec4(c, 1);
}
""";

    public const string FxaaFs = Common + """
layout(location=0) in vec2 uv; layout(location=0) out vec4 o0;
float L(vec3 c) { return dot(c, vec3(0.299, 0.587, 0.114)); }
void main() {
  vec2 px = 1.0 / vec2(textureSize(LdrT, 0)); vec3 m = textureLod(LdrT, uv, 0.0).rgb; float nw = L(textureLod(LdrT, uv + vec2(-1, -1) * px, 0.0).rgb), ne = L(textureLod(LdrT, uv + vec2(1, -1) * px, 0.0).rgb), sw = L(textureLod(LdrT, uv + vec2(-1, 1) * px, 0.0).rgb), se = L(textureLod(LdrT, uv + vec2(1, 1) * px, 0.0).rgb), lm = L(m);
  float mn = min(lm, min(min(nw, ne), min(sw, se))), mx = max(lm, max(max(nw, ne), max(sw, se))); vec2 d = vec2(-((nw + ne) - (sw + se)), (nw + sw) - (ne + se)); float r = max((nw + ne + sw + se) * 0.03125, 0.0078); float s = 1.0 / (min(abs(d.x), abs(d.y)) + r); d = clamp(d * s, vec2(-8), vec2(8)) * px;
  vec3 a = 0.5 * (textureLod(LdrT, uv + d * (1.0 / 3.0 - 0.5), 0.0).rgb + textureLod(LdrT, uv + d * (2.0 / 3.0 - 0.5), 0.0).rgb); vec3 b = a * 0.5 + 0.25 * (textureLod(LdrT, uv - d * 0.5, 0.0).rgb + textureLod(LdrT, uv + d * 0.5, 0.0).rgb); float lb = L(b); o0 = vec4(lb < mn || lb > mx ? a : b, 1);
}
""";
}
