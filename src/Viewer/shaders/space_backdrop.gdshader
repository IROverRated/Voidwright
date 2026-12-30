shader_type canvas_item;

// Rich deep-space backdrop with domain-warped nebulae clouds, dark dust lanes,
// and 4-layer parallax deep-field starfield.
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
    for (int i = 0; i < 5; i++) {
        v += a * noise(p);
        p = rot * p * 2.03 + vec2(17.1, 31.7);
        a *= 0.5;
    }
    return v;
}

vec3 star_layer(vec2 uv, float density, float size_scale, float time, float layer_seed, float threshold) {
    vec2 gv = fract(uv * density) - 0.5;
    vec2 id = floor(uv * density) + layer_seed;
    vec2 rnd = hash22(id);
    float presence = hash21(id + 19.37);
    if (presence < threshold) {
        return vec3(0.0);
    }

    vec2 offset = (rnd - 0.5) * 0.76;
    float d = length(gv - offset);
    float radius = mix(0.018, 0.062, fract(presence * 31.7)) * size_scale;
    float core = smoothstep(radius, 0.0, d);
    float halo = exp(-d * d / max(0.0003, radius * radius * 2.4)) * 0.30;

    float twinkle = 0.84 + 0.16 * sin(time * (1.0 + rnd.x * 2.4) + rnd.y * 6.2831);
    // Realistic stellar temperature mix (O/B blue, A/F white, G/K warm gold, M pale amber)
    vec3 col = mix(vec3(0.74, 0.86, 1.0), vec3(1.0, 0.90, 0.76), rnd.y);
    col = mix(col, vec3(0.58, 0.78, 1.0), step(0.84, rnd.x));
    col = mix(col, vec3(1.0, 0.72, 0.56), step(0.92, rnd.y));

    float brightness = mix(0.28, 1.0, pow(fract(presence * 17.3), 1.6));
    return col * (core + halo) * twinkle * brightness;
}

// Elongated, gently warped cosmic dust band. Stretched coordinates make
// broad, diagonal filaments rather than round clouds; brightness is kept
// low so foreground stars, lanes and faction halos stay legible.
float dust_band(vec2 p, float stretch, float warp_amt, float seed) {
    vec2 q = vec2(p.x * stretch + p.y * 0.35, p.y * 0.22 - p.x * 0.10 + seed);
    return smoothstep(0.38, 0.78, fbm(q * 1.4 + vec2(warp_amt, -warp_amt * 0.6)));
}

void fragment() {
    vec2 res = 1.0 / SCREEN_PIXEL_SIZE;
    vec2 uv = (FRAGCOORD.xy - 0.5 * res) / min(res.x, res.y);

    // Deep cosmic void base
    float radial = length(uv);
    vec3 bg = mix(vec3(0.010, 0.018, 0.042), vec3(0.004, 0.007, 0.018), clamp(radial * 0.85, 0.0, 1.0));

    // World-anchored parallax coordinates (zoom-stable)
    float parallax_scale = mix(0.00025, 0.000018, mode_system);
    vec2 neb_uv = uv * mix(1.25, 1.65, mode_system) + camera_offset * (parallax_scale * 0.60) + vec2(seed_offset * 3.7, seed_offset * 1.9);

    // Domain-warped interstellar nebula clouds + dark molecular dust lanes
    float w1 = fbm(neb_uv * 0.95);
    float w2 = fbm(neb_uv * 1.35 + vec2(w1 * 1.65, -w1 * 1.35));
    float cloud = fbm(neb_uv * 1.65 + vec2(w2 * 1.5, w1 * 1.2));
    float filaments = smoothstep(0.42, 0.86, fbm(neb_uv * 2.8 + vec2(w2 * 2.1, -w1 * 1.8)));
    float dust_lanes = smoothstep(0.46, 0.78, fbm(neb_uv * 2.1 + vec2(7.3, -4.1) + w1 * 0.9));

    // Rich cosmic palette: deep teal-blue + ionized violet-rose + subtle warm gold edges
    vec3 col_deep = mix(vec3(0.06, 0.16, 0.34), tint_primary * 1.35, 0.55);
    vec3 col_mid  = mix(vec3(0.22, 0.10, 0.34), tint_secondary * 1.35, 0.55);
    vec3 col_warm = vec3(0.42, 0.20, 0.16);

    float broad_mask = smoothstep(0.32, 0.82, cloud);
    vec3 nebula = col_deep * broad_mask * 0.52
                + col_mid * smoothstep(0.44, 0.88, w2 * cloud * 1.55) * 0.48
                + col_warm * filaments * smoothstep(0.50, 0.90, cloud) * 0.24;

    // Carve dark molecular dust silhouettes across the nebula for realistic depth
    nebula *= mix(1.0, 0.22, dust_lanes * 0.85);

    // Layered subtle cosmic dust bands: deep navy-indigo, muted teal,
    // and a faint warm galactic-core amber haze (galactic view only).
    float band_indigo = dust_band(neb_uv, 0.85, w1 * 1.2, 3.1);
    float band_teal = dust_band(neb_uv * 1.35 + vec2(11.3, 5.7), 1.15, w2 * 1.1, 9.4);
    float band_amber = dust_band(neb_uv * 0.7 + vec2(-6.2, 2.8), 0.65, w1 * 0.8, 17.9);
    float core_haze = exp(-radial * radial * 1.35) * (1.0 - mode_system);
    bg += vec3(0.10, 0.13, 0.30) * band_indigo * 0.16;
    bg += vec3(0.10, 0.28, 0.30) * band_teal * 0.13;
    bg += vec3(0.38, 0.24, 0.12) * band_amber * core_haze * 0.10;
    bg += vec3(0.36, 0.22, 0.11) * core_haze * 0.045;

    // Subtle galactic core glow in galactic view
    float gal_core = exp(-radial * radial * 2.1) * (1.0 - mode_system) * 0.12;
    bg += nebula + col_deep * gal_core;

    // 4-layer parallax deep-field starfield (micro dust stars + far + mid + near)
    float t = TIME;
    vec2 p_speck = uv + camera_offset * (parallax_scale * 0.12);
    vec2 p_micro = uv + camera_offset * (parallax_scale * 0.22);
    vec2 p_far   = uv + camera_offset * (parallax_scale * 0.45);
    vec2 p_mid   = uv + camera_offset * (parallax_scale * 1.00);
    vec2 p_near  = uv + camera_offset * (parallax_scale * 1.85);

    vec3 stars = vec3(0.0);
    // Crisp multi-scale specks: a very fine, dim layer above the micro
    // layer, then far / mid / near — restrained so foreground stays legible.
    stars += star_layer(p_speck, 52.0, 0.42, t, 101.0 + seed_offset, 0.55) * 0.28;
    stars += star_layer(p_micro, 34.0, 0.55, t,  5.0 + seed_offset, 0.62) * 0.34;
    stars += star_layer(p_far,   19.0, 0.72, t, 11.0 + seed_offset, 0.70) * 0.55;
    stars += star_layer(p_mid,   11.5, 0.90, t, 37.0 + seed_offset, 0.74) * 0.82;
    stars += star_layer(p_near,   6.5, 1.12, t, 73.0 + seed_offset, 0.78) * (0.45 + 0.55 * mode_system);

    COLOR = vec4(bg + stars, 1.0);
}
