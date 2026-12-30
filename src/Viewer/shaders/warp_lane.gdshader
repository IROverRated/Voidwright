shader_type canvas_item;

// Top-down 2D interstellar warp-lane transit shader.
// Rich domain-warped interstellar nebulae, dark dust lanes, deep-field stars,
// and crisp 3-layer stretched FTL starlight streaming right-to-left.
uniform float progress = 0.0; // 0.0 (entry) -> 1.0 (emergence)
uniform vec2 center_uv = vec2(0.5, 0.5);
uniform vec3 origin_color = vec3(0.35, 0.78, 1.0);
uniform vec3 dest_color = vec3(1.0, 0.85, 0.55);

float hash21(vec2 p) {
    p = fract(p * vec2(127.1, 311.7));
    p += dot(p, p + 34.5);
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
    return mix(
        mix(hash21(i), hash21(i + vec2(1.0, 0.0)), u.x),
        mix(hash21(i + vec2(0.0, 1.0)), hash21(i + vec2(1.0, 1.0)), u.x),
        u.y
    );
}

float fbm(vec2 p) {
    float v = 0.0;
    float a = 0.5;
    mat2 rot = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8));
    for (int i = 0; i < 5; i++) {
        v += a * noise(p);
        p = rot * p * 2.03 + vec2(13.7, 7.1);
        a *= 0.5;
    }
    return v;
}

// Distant pinpoint deep-field stars
vec3 bg_star_layer(vec2 uv, float density, float scroll_x, float layer_seed) {
    vec2 grid = vec2(uv.x * density + scroll_x, uv.y * density);
    vec2 id = floor(grid) + layer_seed;
    vec2 gv = fract(grid) - 0.5;
    float presence = hash21(id + 29.1);
    if (presence < 0.68) return vec3(0.0);
    vec2 rnd = hash22(id);
    float d = length(gv - (rnd - 0.5) * 0.72);
    float core = smoothstep(0.055, 0.0, d);
    vec3 col = mix(vec3(0.72, 0.86, 1.0), vec3(1.0, 0.88, 0.72), rnd.x);
    return col * core * mix(0.25, 0.85, fract(presence * 19.3));
}

// Crisp, thin horizontal stretched FTL starlight streaks streaming right-to-left
vec3 warp_star_layer(vec2 uv, float cols, float rows, float scroll_x, float stretch, float thickness, float layer_seed) {
    vec2 grid = vec2(uv.x * cols + scroll_x, uv.y * rows);
    vec2 id = floor(grid) + layer_seed;
    vec2 gv = fract(grid) - 0.5;

    float presence = hash21(id + 17.3);
    if (presence < 0.76) {
        return vec3(0.0);
    }

    vec2 rnd = hash22(id);
    float y_off = (rnd.y - 0.5) * 0.74;
    float x_off = (rnd.x - 0.5) * 0.36;

    float dy = abs(gv.y - y_off);
    float dx = abs(gv.x - x_off);

    float line_y = exp(-dy * dy / max(0.00008, thickness * thickness));
    float line_x = smoothstep(stretch, 0.0, dx);

    vec3 col = mix(vec3(0.74, 0.90, 1.0), vec3(1.0, 0.93, 0.82), rnd.x);
    col = mix(col, vec3(0.55, 0.90, 1.0), step(0.72, rnd.y));
    float bright = mix(0.45, 1.0, fract(presence * 23.1));

    return col * line_y * line_x * bright;
}

void fragment() {
    vec2 res = 1.0 / SCREEN_PIXEL_SIZE;
    vec2 uv = (UV - center_uv) * vec2(res.x / min(res.x, res.y), res.y / min(res.x, res.y));

    float t = TIME;
    float warp_env = smoothstep(0.0, 0.16, progress) * (1.0 - smoothstep(0.84, 1.0, progress) * 0.45);
    float stretch = mix(0.14, 0.44, warp_env);

    // Deep cosmic void base
    vec3 bg = vec3(0.010, 0.018, 0.044);

    // Rich domain-warped interstellar nebulae clouds scrolling right-to-left
    vec3 lane_tint = mix(origin_color, dest_color, smoothstep(0.15, 0.85, progress));
    vec2 neb_uv = vec2(uv.x * 0.85 + t * 0.35, uv.y * 1.25);
    float w1 = fbm(neb_uv * 0.95);
    float w2 = fbm(neb_uv * 1.45 + vec2(w1 * 1.7, -w1 * 1.4));
    float cloud = fbm(neb_uv * 1.75 + vec2(w2 * 1.5, w1 * 1.2));
    float filaments = smoothstep(0.40, 0.86, fbm(neb_uv * 2.9 + vec2(w2 * 2.1, -w1 * 1.7)));
    float dust_lanes = smoothstep(0.46, 0.78, fbm(neb_uv * 2.0 + vec2(7.3, -4.1) + w1 * 0.9));

    vec3 col_deep = mix(vec3(0.07, 0.20, 0.44), lane_tint * 0.85, 0.45);
    vec3 col_mid  = mix(vec3(0.28, 0.12, 0.44), lane_tint, 0.40);
    vec3 col_warm = mix(vec3(0.50, 0.24, 0.18), dest_color * 0.85, 0.45);

    vec3 nebula = col_deep * smoothstep(0.26, 0.82, cloud) * 0.72
                + col_mid * smoothstep(0.40, 0.86, w2 * cloud * 1.65) * 0.65
                + col_warm * filaments * smoothstep(0.46, 0.88, cloud) * 0.38;

    // Carve dark molecular dust silhouettes across the nebula
    nebula *= mix(1.0, 0.22, dust_lanes * 0.82);

    // Subtle glowing slipstream along the ship's flight corridor (y = 0)
    float lane_band = exp(-uv.y * uv.y / 0.032);
    float stream = smoothstep(0.38, 0.86, fbm(vec2(uv.x * 1.1 + t * 2.4, uv.y * 5.5)));
    vec3 slipstream = mix(vec3(0.22, 0.72, 0.96), lane_tint, 0.35) * lane_band * stream * 0.32;

    // Crisp thin core filament + soft outer energy glow, with a gentle
    // directional shimmer travelling along the lane (right-to-left).
    // No early return: all terms are smooth masks scaled by warp_env.
    float shimmer_phase = uv.x * 14.0 - t * 7.5 + fbm(vec2(uv.x * 2.2 + t * 0.6, uv.y * 3.0)) * 2.2;
    float shimmer = 0.72 + 0.28 * sin(shimmer_phase);
    float pulse = 0.85 + 0.15 * sin(uv.x * 5.0 - t * 3.2);
    float core_filament = exp(-uv.y * uv.y / 0.00045) * shimmer * pulse * warp_env;
    float outer_glow = exp(-uv.y * uv.y / 0.012) * (0.55 + 0.45 * shimmer) * warp_env;
    float edge_filament = exp(-pow(uv.y - 0.055, 2.0) / 0.0009) * 0.18 * shimmer * warp_env
                        + exp(-pow(uv.y + 0.055, 2.0) / 0.0009) * 0.18 * shimmer * warp_env;
    vec3 lane_col = mix(origin_color, dest_color, smoothstep(0.15, 0.85, progress));
    vec3 filament = lane_col * (core_filament * 0.85 + outer_glow * 0.22 + edge_filament);

    // Distant deep-field stars + 3-layer crisp FTL starlight streaks
    vec3 stars = vec3(0.0);
    stars += bg_star_layer(uv, 26.0, t * 0.65, 3.0) * 0.55;
    stars += bg_star_layer(uv, 15.0, t * 1.35, 9.0) * 0.75;
    stars += warp_star_layer(uv, 3.6, 18.0, t * 4.5,  stretch * 0.72, 0.022, 11.0) * 0.60;
    stars += warp_star_layer(uv, 2.4, 12.0, t * 9.5,  stretch * 0.92, 0.018, 37.0) * 0.85;
    stars += warp_star_layer(uv, 1.5,  8.0, t * 16.5, stretch * 1.08, 0.015, 73.0) * 1.05;

    vec3 col = bg + nebula + slipstream + filament + stars;

    // Smooth entry/exit fade
    float alpha = smoothstep(0.0, 0.10, progress) * (1.0 - smoothstep(0.90, 1.0, progress) * 0.35);
    COLOR = vec4(col, clamp(alpha * 0.96, 0.0, 1.0));
}
