shader_type canvas_item;

// Instanced procedural 3D-lit asteroid shader (used with MultiMeshInstance2D).
// INSTANCE_CUSTOM: r = seed, g = light_angle (rad toward star), b = warmth/tone, a = aspect_ratio
varying vec4 v_custom;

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
    float tone = v_custom.b;
    float spin = v_custom.a * 6.2831853;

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

    if (r > edge_disp) {
        discard;
    }

    // Normalized radial depth for 3D spherical-ish dome + bumpy rock heightfield
    float rn = r / edge_disp;
    float z = sqrt(max(0.0, 1.0 - rn * rn));

    vec2 rock_uv = p * 2.8 + vec2(seed * 7.3, seed * 13.1);
    float h0 = fbm(rock_uv);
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

    // Cohesive stony/metallic asteroid albedo (charcoal to dusty silicate)
    vec3 dark_rock = vec3(0.20, 0.19, 0.21);
    vec3 light_rock = mix(vec3(0.56, 0.53, 0.49), vec3(0.48, 0.50, 0.54), tone);
    vec3 albedo = mix(dark_rock, light_rock, h0);

    // Subtle rim & shadow
    float ao = mix(0.65, 1.0, z);
    vec3 col = albedo * (0.05 + diffuse * 1.10) * ao;
    float alpha = smoothstep(edge_disp, edge_disp - 0.06, r);
    COLOR = vec4(col, alpha);
}
