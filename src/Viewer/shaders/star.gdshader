shader_type canvas_item;

// Procedural 2D star shader with animated granulation, limb darkening, corona,
// plus special rendering for Black Holes (star_kind = 1) and Neutron Stars (star_kind = 2).
uniform vec3 star_color = vec3(1.0, 0.86, 0.55);
uniform int star_kind = 0; // 0 = normal star, 1 = black hole, 2 = neutron star
uniform float seed = 1.0;

float hash21(vec2 p) {
    p = fract(p * vec2(127.1, 311.7));
    p += dot(p, p + 34.5);
    return fract(p.x * p.y);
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
    for (int i = 0; i < 4; i++) {
        v += a * noise(p);
        p = p * 2.05 + vec2(7.3, 13.1);
        a *= 0.5;
    }
    return v;
}

void fragment() {
    vec2 uv = UV * 2.0 - 1.0;
    float r = length(uv);
    if (r > 1.0) {
        discard;
    }

    float t = TIME * 0.25;
    float angle = atan(uv.y, uv.x);

    if (star_kind == 1) {
        // Black hole: dark event horizon + glowing relativistic accretion ring
        float horizon = smoothstep(0.32, 0.35, r);
        float ring = exp(-pow((r - 0.42) / 0.075, 2.0));
        float swirl = fbm(vec2(angle * 3.0 + t * 2.0, r * 10.0) + seed);
        float halo = exp(-pow((r - 0.38) / 0.28, 2.0)) * 0.45;
        vec3 acc_col = mix(vec3(1.0, 0.48, 0.16), vec3(0.95, 0.82, 1.0), swirl);
        vec3 col = acc_col * (ring * (0.8 + 0.7 * swirl) + halo * 0.6) * horizon;
        float alpha = clamp(ring + halo + (1.0 - horizon), 0.0, 1.0);
        // Keep the event horizon opaque black
        col *= horizon;
        COLOR = vec4(col, alpha * smoothstep(1.0, 0.78, r));
    } else if (star_kind == 2) {
        // Neutron star: intense blue-white core + pulsing magnetosphere
        float core_r = 0.24;
        float core = smoothstep(core_r + 0.02, core_r - 0.04, r);
        float glow = exp(-r * 4.5) * 1.15;
        float rays = pow(abs(cos(angle * 2.0 + t * 1.5)), 8.0) * exp(-r * 2.6) * 0.85;
        vec3 col = mix(star_color, vec3(1.0), core) * (core * 1.5 + glow + rays);
        float alpha = clamp(core + glow + rays, 0.0, 1.0) * smoothstep(1.0, 0.72, r);
        COLOR = vec4(col, alpha);
    } else {
        // Main-sequence / giant / white dwarf star
        float body_r = 0.44;
        float corona_noise = fbm(vec2(cos(angle) * 2.5, sin(angle) * 2.5) + vec2(t * 0.6, -t * 0.4) + seed);
        float corona = exp(-max(0.0, r - body_r * 0.85) * 4.8) * (0.72 + 0.38 * corona_noise);
        float outer_glow = exp(-r * 2.7) * 0.32;

        if (r <= body_r) {
            // Spherical projection for surface granulation
            vec2 sp = uv / body_r;
            float z = sqrt(max(0.0, 1.0 - dot(sp, sp)));
            vec2 sphere_uv = sp / (0.55 + z * 0.65);
            float gran = fbm(sphere_uv * 4.2 + vec2(t * 0.35, -t * 0.22) + seed * 3.1);
            float limb = pow(z, 0.45);
            vec3 hot_core = mix(star_color, vec3(1.0, 0.99, 0.95), 0.65 * limb);
            vec3 surf = mix(star_color * 0.68, hot_core * 1.22, gran * 0.55 + limb * 0.45);
            float edge = smoothstep(body_r, body_r - 0.02, r);
            vec3 col = mix(star_color * (corona + outer_glow), surf, edge);
            COLOR = vec4(col, 1.0);
        } else {
            vec3 col = star_color * (corona * 1.15 + outer_glow);
            float alpha = clamp(corona + outer_glow, 0.0, 1.0) * smoothstep(1.0, 0.72, r);
            COLOR = vec4(col, alpha);
        }
    }
}
