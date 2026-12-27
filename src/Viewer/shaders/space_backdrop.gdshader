shader_type canvas_item;

// Parallax deep-space backdrop with procedural nebulae and 3-layer starfield.
uniform vec2 camera_offset = vec2(0.0);
uniform float camera_zoom = 1.0;
uniform float mode_system = 0.0; // 0.0 = galactic, 1.0 = system/pilot
uniform vec3 tint_primary = vec3(0.09, 0.22, 0.42);
uniform vec3 tint_secondary = vec3(0.28, 0.12, 0.38);
uniform float seed_offset = 0.0;

float hash21(vec2 p) {
    p = fract(p * vec2(234.34, 435.345));
    p += dot(p, p + 34.23);
    return fract(p.x * p.y);
}

vec2 hash22(vec2 p) {
    vec3 p3 = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973));
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.xx + p3.yz) * p3.zy);
}

float noise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    float a = hash21(i);
    float b = hash21(i + vec2(1.0, 0.0));
    float c = hash21(i + vec2(0.0, 1.0));
    float d = hash21(i + vec2(1.0, 1.0));
    return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
}

float fbm(vec2 p) {
    float v = 0.0;
    float a = 0.5;
    mat2 rot = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8));
    for (int i = 0; i < 4; i++) {
        v += a * noise(p);
        p = rot * p * 2.03 + vec2(17.1, 31.7);
        a *= 0.5;
    }
    return v;
}

vec3 star_layer(vec2 uv, float density, float size_scale, float time, float layer_seed) {
    vec2 gv = fract(uv * density) - 0.5;
    vec2 id = floor(uv * density) + layer_seed;
    vec2 rnd = hash22(id);
    float presence = hash21(id + 19.37);
    if (presence < 0.72) {
        return vec3(0.0);
    }

    vec2 offset = (rnd - 0.5) * 0.72;
    float d = length(gv - offset);
    float radius = mix(0.025, 0.075, fract(presence * 31.7)) * size_scale;
    float core = smoothstep(radius, 0.0, d);
    float halo = exp(-d * d / max(0.0004, radius * radius * 2.8)) * 0.35;

    float twinkle = 0.78 + 0.22 * sin(time * (1.2 + rnd.x * 2.8) + rnd.y * 6.2831);
    // Subtle spectral variation: blue-white, warm white, pale amber
    vec3 col = mix(vec3(0.76, 0.88, 1.0), vec3(1.0, 0.91, 0.78), rnd.y);
    col = mix(col, vec3(0.62, 0.82, 1.0), step(0.82, rnd.x));

    float brightness = mix(0.35, 1.0, fract(presence * 17.3));
    return col * (core + halo) * twinkle * brightness;
}

void fragment() {
    // Aspect-corrected screen UV centered at 0
    vec2 res = 1.0 / SCREEN_PIXEL_SIZE;
    vec2 uv = (FRAGCOORD.xy - 0.5 * res) / min(res.x, res.y);

    // Base deep-space void gradient
    float radial = length(uv);
    vec3 bg = mix(vec3(0.016, 0.028, 0.062), vec3(0.006, 0.011, 0.026), clamp(radial * 0.85, 0.0, 1.0));

    // Parallax coordinates (camera_offset is in stable world units, independent of zoom)
    float parallax_scale = mix(0.00025, 0.000018, mode_system);
    vec2 neb_uv = uv * mix(1.35, 1.85, mode_system) + camera_offset * (parallax_scale * 0.65) + vec2(seed_offset * 3.7, seed_offset * 1.9);
    float n1 = fbm(neb_uv);
    float n2 = fbm(neb_uv * 1.85 + vec2(n1 * 1.4, -n1 * 1.1));
    float dust = smoothstep(0.36, 0.86, n2);
    float wisp = smoothstep(0.45, 0.90, n1 * n2 * 1.65);

    vec3 nebula = tint_primary * dust * 0.42 + tint_secondary * wisp * 0.34;
    // Soft galactic core glow when in galactic view
    float gal_core = exp(-radial * radial * 2.2) * (1.0 - mode_system) * 0.14;
    bg += nebula + tint_primary * gal_core;

    // 3-layer parallax starfield (distant stars stay steady on zoom and drift gently with travel)
    float t = TIME;
    vec2 p_far = uv + camera_offset * (parallax_scale * 0.45);
    vec2 p_mid = uv + camera_offset * (parallax_scale * 1.0);
    vec2 p_near = uv + camera_offset * (parallax_scale * 1.85);

    vec3 stars = vec3(0.0);
    stars += star_layer(p_far, 18.0, 0.72, t, 11.0 + seed_offset) * 0.55;
    stars += star_layer(p_mid, 11.0, 0.92, t, 37.0 + seed_offset) * 0.80;
    stars += star_layer(p_near, 6.5, 1.15, t, 73.0 + seed_offset) * (0.45 + 0.55 * mode_system);

    COLOR = vec4(bg + stars, 1.0);
}
