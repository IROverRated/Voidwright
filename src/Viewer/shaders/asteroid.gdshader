shader_type canvas_item;

// Instanced procedural 3D-lit asteroid shader (used with MultiMeshInstance2D).
// INSTANCE_CUSTOM: r = seed, g = dominant light angle, b = second light angle,
// a = second light relative intensity (Luminosity/d^2 vs dominant). Tone and
// spin are derived from seed. light2_color is a per-system material uniform.
varying vec4 v_custom;
uniform vec3 light2_color = vec3(1.0, 0.9, 0.8);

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
    mat2 rot = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8));
    for (int i = 0; i < 3; i++) {
        v += a * noise(p);
        p = rot * p * 2.1 + vec2(9.2, 13.7);
        a *= 0.5;
    }
    return v;
}

void vertex() {
    v_custom = INSTANCE_CUSTOM;
}

void fragment() {
    vec2 uv = UV * 2.0 - 1.0;
    float seed = v_custom.r;
    float light_ang = v_custom.g * 6.2831853;
    float light2_ang = v_custom.b * 6.2831853;
    float light2_rel = v_custom.a;
    float tone = fract(seed * 5.31);
    float spin = fract(seed * 13.7 + TIME * 0.03 * (fract(seed * 3.1) < 0.5 ? 1.0 : -1.0));

    // Rotate local coordinates for rock shape & surface detail while keeping lighting world-aligned
    float cs = cos(spin);
    float sn = sin(spin);
    vec2 rot_uv = vec2(uv.x * cs - uv.y * sn, uv.x * sn + uv.y * cs);
    float aspect = mix(0.74, 1.0, fract(seed * 17.3));
    vec2 p = vec2(rot_uv.x, rot_uv.y / aspect);
    float r = length(p);
    float ang = atan(p.y, p.x);

    // Irregular craggy silhouette radius
    float edge_disp = 0.72
        + 0.14 * sin(ang * 2.0 + seed * 6.28)
        + 0.09 * sin(ang * 3.0 - seed * 11.3)
        + 0.06 * sin(ang * 5.0 + seed * 19.7);

    // Soft dusty halo: faint dust just outside the craggy silhouette so a
    // belt of instances reads as a dusty band, not isolated rocks.
    if (r > 1.0) {
        discard;
    }
    if (r > edge_disp) {
        float halo = smoothstep(1.0, edge_disp, r);
        vec3 dust = mix(vec3(0.32, 0.27, 0.22), vec3(0.45, 0.38, 0.30), hash21(vec2(seed * 91.7, r * 23.0)));
        COLOR = vec4(dust, halo * 0.16);
    } else {

    // Normalized radial depth for 3D spherical-ish dome + bumpy rock heightfield
    float rn = r / edge_disp;
    float z = sqrt(max(0.0, 1.0 - rn * rn));

    vec2 rock_uv = p * 2.8 + vec2(seed * 7.3, seed * 13.1);
    float h0 = fbm(rock_uv);
    // Multi-scale fragments: a finer second octave field for rocky detail.
    float h_fine = fbm(rock_uv * 2.7 + vec2(seed * 31.7, seed * 17.9));
    float hx = fbm(rock_uv + vec2(0.08, 0.0));
    float hy = fbm(rock_uv + vec2(0.0, 0.08));

    // Rotate bump gradient back into world-aligned screen space
    vec2 local_bump = vec2((h0 - hx) * 2.4, (h0 - hy) * 2.4);
    vec2 world_bump = vec2(local_bump.x * cs + local_bump.y * sn, -local_bump.x * sn + local_bump.y * cs);

    vec3 base_n = normalize(vec3(uv / max(0.001, edge_disp), z));
    vec3 normal = normalize(base_n + vec3(world_bump, 0.0));

    vec3 light_dir = normalize(vec3(cos(light_ang), sin(light_ang), 0.22));
    float ndl = max(0.0, dot(normal, light_dir));
    float diffuse = smoothstep(0.0, 0.9, ndl);
    float ndl2 = max(0.0, dot(normal, normalize(vec3(cos(light2_ang), sin(light2_ang), 0.22))));
    float diffuse2 = smoothstep(0.0, 0.9, ndl2) * light2_rel;

    // Cohesive stony/metallic asteroid albedo (charcoal to dusty silicate)
    vec3 dark_rock = vec3(0.20, 0.19, 0.21);
    vec3 light_rock = mix(vec3(0.56, 0.53, 0.49), vec3(0.48, 0.50, 0.54), tone);
    vec3 albedo = mix(dark_rock, light_rock, clamp(h0 * 0.65 + h_fine * 0.45, 0.0, 1.0));
    // Dusty patches from the fine scale, keeping the rock from looking flat.
    albedo = mix(albedo, vec3(0.38, 0.33, 0.27), smoothstep(0.62, 0.85, h_fine) * 0.35);

    // Subtle rim & shadow
    float ao = mix(0.65, 1.0, z);
    vec3 col = albedo * (0.05 + diffuse * 1.10 + diffuse2 * 1.10 * light2_color) * ao;
    // Mineral glints: sparse warm gold/copper flecks in fine cells, gently
    // twinkling with TIME and brighter toward the dominant light.
    vec2 glint_cell = floor(rock_uv * 6.0);
    float glint_hash = hash21(glint_cell + seed * 47.0);
    if (glint_hash > 0.86) {
        float twinkle = 0.5 + 0.5 * sin(TIME * (1.2 + fract(seed * 7.7) * 1.6) + glint_hash * 40.0);
        float glint = smoothstep(0.86, 0.99, glint_hash) * (0.25 + 0.75 * twinkle);
        vec3 fleck = mix(vec3(1.0, 0.72, 0.30), vec3(0.85, 0.48, 0.22), fract(glint_hash * 13.1));
        col += fleck * glint * (0.35 + diffuse * 0.9) * 0.55;
    }
        float alpha = smoothstep(edge_disp, edge_disp - 0.06, r);
        COLOR = vec4(col, alpha);
    }
}
