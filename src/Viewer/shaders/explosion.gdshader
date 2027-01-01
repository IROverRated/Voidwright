shader_type canvas_item;
render_mode blend_mix;

uniform float progress : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 1.0;
uniform float intensity = 1.0;
uniform vec3 hot_color : source_color = vec3(1.0, 0.96, 0.84);
uniform vec3 mid_color : source_color = vec3(1.0, 0.44, 0.09);
uniform vec3 cool_color : source_color = vec3(0.48, 0.08, 0.02);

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

    // Outward-advecting domain-warped turbulence for organic, ragged blast silhouette
    vec2 radial = r > 0.001 ? uv / r : vec2(1.0, 0.0);
    vec2 base_p = uv * (3.1 - 0.9 * ease) - radial * (t * 1.65) + vec2(seed * 2.7, seed * 4.3);
    float warp = fbm(base_p * 0.95);
    float cloud = fbm(base_p + vec2(warp * 1.9, -warp * 1.4));
    float veins = ridged(base_p * 1.35 + vec2(-warp * 1.3, t * 1.8));

    // Strongly ragged blast boundary (never a clean circle)
    float blast_r = 0.16 + 0.68 * ease;
    float ragged_r = blast_r * (0.44 + 0.78 * cloud);
    float cloud_mask = 1.0 - smoothstep(ragged_r - 0.18, ragged_r + 0.12, r);
    cloud_mask = clamp(cloud_mask, 0.0, 1.0);

    // High-contrast temperature field: hot glowing veins carving through dark billowing smoke
    float radial_falloff = 1.0 - smoothstep(0.0, blast_r * (0.78 + 0.40 * cloud), r);
    float heat = radial_falloff * (1.05 - t * 0.92) + (veins - 0.42) * 0.68 * inv;
    heat = clamp(heat, 0.0, 1.0);

    // Dark volumetric charcoal soot/smoke (carves real depth & contrast into the fireball)
    vec3 soot_col = mix(vec3(0.03, 0.03, 0.04), vec3(0.16, 0.08, 0.04), smoothstep(0.12, 0.45, heat));
    float soot_alpha = cloud_mask * smoothstep(0.0, 0.14, t + 0.04) * pow(inv, 0.78) * 0.90;

    // Blackbody plasma/fire ramp: deep crimson -> bright orange -> selective incandescent core
    vec3 fire_col = mix(cool_color, mid_color, smoothstep(0.28, 0.62, heat));
    fire_col = mix(fire_col, hot_color, smoothstep(0.68, 0.94, heat));
    float fire_mask = cloud_mask * smoothstep(0.30, 0.76, heat) * pow(inv, 1.15);

    // Crisp initial ignition flash + brief subtle anamorphic optical streak (only t < 0.20)
    float flash = exp(-r * r * (18.0 + t * 40.0)) * max(0.0, 1.0 - t / 0.20) * 1.15;
    float streak = exp(-abs(uv.y) * 42.0) * exp(-abs(uv.x) * 3.8) * max(0.0, 1.0 - t / 0.18) * 0.52;

    // Subtle, ragged supersonic pressure wave
    float shock_r = 0.20 + ease * 0.76;
    float shock_band = exp(-pow((r - shock_r) / (0.016 + 0.014 * t), 2.0));
    float shock_alpha = shock_band * (0.35 + 0.65 * veins) * inv * inv * 0.34;

    // Composite: dark soot base with hot fire veins erupting through it
    vec3 col = mix(soot_col, fire_col * (1.15 * intensity), clamp(fire_mask * 1.35, 0.0, 1.0));
    col += hot_color * (flash + streak) * intensity;
    col += mix(mid_color, hot_color, 0.55) * shock_alpha;

    float alpha = clamp(max(soot_alpha, fire_mask) + flash * 0.9 + streak * 0.5 + shock_alpha, 0.0, 1.0);
    alpha *= 1.0 - smoothstep(0.86, 1.0, r);

    COLOR = vec4(col, alpha);
}
