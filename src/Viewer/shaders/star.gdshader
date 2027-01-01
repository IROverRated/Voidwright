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
        // Three-layer corona with contrastier exponential falloff: tight
        // inner, mid, and a faint broad outer glow (no milky halo).
        float corona_inner = exp(-max(0.0, r - body_r * 0.85) * 8.5) * (0.9 + 0.4 * corona_noise);
        float corona_mid = exp(-max(0.0, r - body_r) * 4.5) * (0.55 + 0.35 * corona_noise);
        float corona_outer = exp(-r * 3.4) * 0.16;
        // Crisp directional coronal streamers / flare spikes, tinted by
        // spectral (star_color), slowly rotating.
        float flare_rot = t * 0.35 + seed * 1.7;
        float flare = pow(abs(cos((angle - flare_rot) * 3.5)), 32.0) * exp(-max(0.0, r - body_r) * 4.5) * 0.7;
        float streamers = pow(abs(cos((angle - t * 0.2) * 3.0)), 16.0) * exp(-max(0.0, r - body_r) * 4.0) * 0.55;
        // Subtle limb prominences just outside the photosphere.
        float prom_noise = fbm(vec2(angle * 4.0, r * 8.0) + vec2(t * 0.3, 0.0) + seed * 2.3);
        float prominence = smoothstep(body_r + 0.14, body_r + 0.02, r) * smoothstep(0.55, 0.85, prom_noise) * 0.5;

        if (r <= body_r) {
            // Spherical projection for surface granulation / convection cells.
            vec2 sp = uv / body_r;
            float z = sqrt(max(0.0, 1.0 - dot(sp, sp)));
            vec2 sphere_uv = sp / (0.55 + z * 0.65);
            float gran_raw = fbm(sphere_uv * 5.5 + vec2(t * 0.35, -t * 0.22) + seed * 3.1);
            // Higher-contrast granulation: remap mid-tones to dark/bright cells.
            float gran = smoothstep(0.25, 0.75, gran_raw);
            float limb = pow(z, 0.65);
            // Preserve spectral tint: only a modest white-out at disc centre.
            vec3 hot_core = mix(star_color, vec3(1.0, 0.99, 0.95), 0.25 * limb);
            vec3 surf = mix(star_color * 0.55, hot_core * 1.3, gran * 0.65 + limb * 0.35);
            float edge = smoothstep(body_r, body_r - 0.02, r);
            vec3 col = mix(star_color * (corona_inner + corona_mid + corona_outer + flare + streamers), surf, edge);
            COLOR = vec4(col, 1.0);
        } else {
            vec3 col = star_color * (corona_inner * 1.15 + corona_mid + corona_outer + flare * 1.2 + streamers + prominence);
            float alpha = clamp(corona_inner + corona_mid + corona_outer + flare + streamers + prominence, 0.0, 1.0) * smoothstep(1.0, 0.72, r);
            COLOR = vec4(col, alpha);
        }
    }
}
