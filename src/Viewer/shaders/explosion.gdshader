shader_type canvas_item;
render_mode blend_mix;

// Gritty multi-stage detonation: brief flash, then a dark, asymmetric,
// domain-warped soot cloud with molten-crimson fissures and ember flecks.
// No bright uniform fireball disc: heat lives in thin ridged veins only.
uniform float progress : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 1.0;
uniform float intensity = 1.0;
uniform vec3 hot_color : source_color = vec3(1.0, 0.72, 0.38);
uniform vec3 mid_color : source_color = vec3(0.85, 0.22, 0.05);
uniform vec3 cool_color : source_color = vec3(0.30, 0.05, 0.03);

float hash(vec2 p) {
    p = fract(p * vec2(127.1, 311.7) + seed * 19.19);
    p += dot(p, p + 34.5);
    return fract(p.x * p.y);
}

float noise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(
        mix(hash(i + vec2(0.0, 0.0)), hash(i + vec2(1.0, 0.0)), u.x),
        mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x),
        u.y
    );
}

float fbm(vec2 p) {
    float v = 0.0;
    float a = 0.52;
    mat2 rot = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8));
    for (int i = 0; i < 5; i++) {
        v += a * noise(p);
        p = rot * p * 2.12 + vec2(2.3, 7.1);
        a *= 0.48;
    }
    return v;
}

float ridged(vec2 p) {
    float v = 0.0;
    float a = 0.55;
    mat2 rot = mat2(vec2(0.8, -0.6), vec2(0.6, 0.8));
    for (int i = 0; i < 4; i++) {
        float n = 1.0 - abs(2.0 * noise(p) - 1.0);
        v += a * n * n;
        p = rot * p * 2.18 + vec2(4.1, 3.7);
        a *= 0.48;
    }
    return v;
}

void fragment() {
    vec2 uv = (UV - vec2(0.5)) * 2.0;
    float r = length(uv);
    float t = clamp(progress, 0.0, 1.0);
    float inv = 1.0 - t;
    float ease = 1.0 - inv * inv;

    // Asymmetric advection: stretch along a seed-dependent axis so the
    // silhouette tears into lobes instead of expanding as a circle.
    vec2 axis = normalize(vec2(cos(seed * 2.7), sin(seed * 2.7)) + vec2(0.001));
    vec2 perp = vec2(-axis.y, axis.x);
    vec2 warped_uv = uv + axis * (dot(uv, axis) * (0.55 + 0.35 * sin(seed))) + perp * (dot(uv, perp) * 0.25);
    float wr = length(warped_uv);
    vec2 radial = wr > 0.001 ? warped_uv / wr : vec2(1.0, 0.0);

    vec2 base_p = warped_uv * (3.4 - 0.9 * ease) - radial * (t * 1.7) + vec2(seed * 2.7, seed * 4.3);
    float warp = fbm(base_p * 0.95);
    float cloud = fbm(base_p + vec2(warp * 2.1, -warp * 1.5));
    float veins = ridged(base_p * 1.45 + vec2(-warp * 1.4, t * 1.9));

    // Ragged blast boundary modulated by cloud density (never a clean circle).
    float blast_r = 0.16 + 0.68 * ease;
    float ragged_r = blast_r * (0.40 + 0.82 * cloud);
    float cloud_mask = 1.0 - smoothstep(ragged_r - 0.20, ragged_r + 0.10, wr);
    cloud_mask = clamp(cloud_mask, 0.0, 1.0);

    // Heat only in thin fissures: ridged veins carve through dark soot.
    // Falls off fast with time so the late stage is smoke, not fire.
    float radial_falloff = 1.0 - smoothstep(0.0, blast_r * (0.72 + 0.38 * cloud), wr);
    float heat = radial_falloff * (0.85 - t * 0.85) + (veins - 0.46) * 0.85 * inv;
    heat = clamp(heat, 0.0, 1.0);

    // Charcoal / soot smoke: darkens as the blast ages, frames the fire.
    vec3 soot_col = mix(vec3(0.02, 0.02, 0.03), vec3(0.13, 0.07, 0.04), smoothstep(0.10, 0.42, heat));
    float soot_alpha = cloud_mask * smoothstep(0.0, 0.10, t + 0.03) * pow(inv, 0.65) * 0.92;

    // Molten-crimson -> burnt-amber fissures; hot_color only in the
    // brightest vein cores, never as a filled disc.
    vec3 fire_col = mix(cool_color, mid_color, smoothstep(0.30, 0.60, heat));
    fire_col = mix(fire_col, hot_color, smoothstep(0.72, 0.95, heat));
    float fire_mask = cloud_mask * smoothstep(0.34, 0.78, heat) * pow(inv, 1.25);

    // Ember flecks: sparse high-frequency speckle inside the soot.
    float fleck_n = noise(base_p * 9.0 + vec2(seed * 7.0, -t * 3.0));
    float fleck = smoothstep(0.86, 0.97, fleck_n) * cloud_mask * pow(inv, 0.8);
    vec3 ember_col = mix(mid_color, hot_color, fleck_n);

    // Sharp, brief initial flash only (t < 0.12), no lingering glow disc.
    float flash = exp(-r * r * (22.0 + t * 60.0)) * max(0.0, 1.0 - t / 0.12) * 1.3;
    float streak = exp(-abs(uv.y) * 46.0) * exp(-abs(uv.x) * 4.2) * max(0.0, 1.0 - t / 0.10) * 0.45;

    // Ragged supersonic pressure wave.
    float shock_r = 0.20 + ease * 0.76;
    float shock_band = exp(-pow((wr - shock_r) / (0.016 + 0.014 * t), 2.0));
    float shock_alpha = shock_band * (0.35 + 0.65 * veins) * inv * inv * 0.30;

    vec3 col = mix(soot_col, fire_col * (1.05 * intensity), clamp(fire_mask * 1.3, 0.0, 1.0));
    col += ember_col * fleck * 0.9 * intensity;
    col += hot_color * (flash + streak) * intensity;
    col += mix(mid_color, hot_color, 0.55) * shock_alpha;

    float alpha = clamp(max(soot_alpha, fire_mask) + flash * 0.9 + streak * 0.5 + shock_alpha + fleck * 0.6, 0.0, 1.0);
    alpha *= 1.0 - smoothstep(0.86, 1.0, wr);

    COLOR = vec4(col, alpha);
}
