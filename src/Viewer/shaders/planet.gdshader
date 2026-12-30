shader_type canvas_item;

// Procedural 2D planet shader with star-relative lighting, atmospheric rim,
// and surface styles per Galaxy body kind.
// planet_kind: 0=rocky, 1=molten, 2=temperate, 3=gas, 4=ice, 5=rogue
uniform int planet_kind = 0;
// Up to 3 lights (one per star). light_dirN = direction from body to star,
// light_colorN = star colour, light_weightN = Luminosity/d^2 normalised by
// the primary's weight (so single-star systems are unchanged).
uniform vec2 light_dir = vec2(-0.7, -0.7);
uniform vec3 light_color = vec3(1.0, 0.95, 0.88);
uniform float light_weight = 1.0;
uniform vec2 light_dir2 = vec2(0.0);
uniform vec3 light_color2 = vec3(1.0, 0.95, 0.88);
uniform float light_weight2 = 0.0;
uniform vec2 light_dir3 = vec2(0.0);
uniform vec3 light_color3 = vec3(1.0, 0.95, 0.88);
uniform float light_weight3 = 0.0;
uniform float seed = 1.0;
// Gas-giant rings (set only for ringed gas giants; see CelestialRenderer).
uniform float ring_enabled = 0.0;
uniform float ring_tilt = 0.0;
uniform float ring_squash = 0.3;
uniform vec3 ring_color = vec3(0.85, 0.74, 0.55);
// <1 when the quad is enlarged to fit rings, so the disc keeps its pixel size.
uniform float disc_scale = 1.0;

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
    for (int i = 0; i < 4; i++) {
        v += a * noise(p);
        p = rot * p * 2.05 + vec2(11.3, 19.7);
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

    float body_r = 0.82 * disc_scale;
    vec2 ldir = normalize(light_dir);
    float t = TIME * 0.06;
    // Dominant light (for halo/spec direction); diffuse sums all lights.
    vec2 dom_dir = ldir; float dom_w = light_weight;
    if (light_weight2 > dom_w) { dom_dir = normalize(light_dir2); dom_w = light_weight2; }
    if (light_weight3 > dom_w) { dom_dir = normalize(light_dir3); dom_w = light_weight3; }

    // Outer atmospheric halo
    vec3 atmo_col = vec3(0.35, 0.65, 1.0);
    float atmo_strength = 0.0;
    if (planet_kind == 2) {
        atmo_col = vec3(0.32, 0.72, 1.0);
        atmo_strength = 0.65;
    } else if (planet_kind == 3) {
        atmo_col = vec3(0.92, 0.74, 0.48);
        atmo_strength = 0.45;
    } else if (planet_kind == 4) {
        atmo_col = vec3(0.55, 0.88, 1.0);
        atmo_strength = 0.40;
    } else if (planet_kind == 1) {
        atmo_col = vec3(1.0, 0.36, 0.12);
        atmo_strength = 0.35;
    } else if (planet_kind == 5) {
        atmo_col = vec3(0.55, 0.42, 0.92);
        atmo_strength = 0.35;
    }

    // Tilted elliptical ring bands, in units of body_r. Front half (rp.y > 0)
    // is drawn over the disc; the back half is occluded by the disc.
    float ring_a = 0.0;
    bool ring_front = false;
    if (ring_enabled > 0.5) {
        float ca = cos(-ring_tilt); float sa = sin(-ring_tilt);
        vec2 rp = vec2(uv.x * ca - uv.y * sa, uv.x * sa + uv.y * ca);
        vec2 rq = vec2(rp.x, rp.y / max(0.18, ring_squash));
        float er = length(rq) / body_r;
        float b1 = smoothstep(1.12, 1.18, er) * (1.0 - smoothstep(1.30, 1.36, er));
        float b2 = smoothstep(1.42, 1.48, er) * (1.0 - smoothstep(1.62, 1.68, er));
        float b3 = smoothstep(1.74, 1.80, er) * (1.0 - smoothstep(1.94, 2.00, er));
        ring_a = max(b1, max(b2 * 0.85, b3 * 0.7));
        ring_a *= 0.75 + 0.25 * noise(vec2(atan(rq.y, rq.x) * 3.0, er * 8.0));
        ring_front = rp.y > 0.0;
    }

    if (r > body_r) {
        float halo = exp(-max(0.0, r - body_r) * 14.0) * atmo_strength;
        // Broad second layer for temperate / gas / ice atmospheres only.
        if (planet_kind == 2 || planet_kind == 3 || planet_kind == 4) {
            halo += exp(-max(0.0, r - body_r) * 5.0) * atmo_strength * 0.45;
        }
        float sun_side = clamp(dot(normalize(uv), dom_dir) * 0.5 + 0.55, 0.15, 1.0);
        float alpha = halo * sun_side * smoothstep(1.0, body_r + 0.02, r);
        vec3 col = atmo_col * light_color;
        if (ring_a > 0.001) {
            col = mix(col, ring_color * light_color, ring_a * 0.55);
            alpha = max(alpha, ring_a * 0.55 * smoothstep(1.0, 0.98, r));
        }
        COLOR = vec4(col, alpha);
    } else {
        vec2 sp = uv / body_r;
        float z = sqrt(max(0.0, 1.0 - dot(sp, sp)));
        vec3 normal = normalize(vec3(sp, z));
        // Sum diffuse over all stars; spec uses the dominant light.
        vec3 light3 = normalize(vec3(dom_dir, 0.18));
        vec3 diffuse_col = vec3(0.0);
        diffuse_col += smoothstep(0.0, 0.92, max(0.0, dot(normal, normalize(vec3(ldir, 0.18))))) * light_color * light_weight;
        if (light_weight2 > 0.001) diffuse_col += smoothstep(0.0, 0.92, max(0.0, dot(normal, normalize(vec3(normalize(light_dir2), 0.18))))) * light_color2 * light_weight2;
        if (light_weight3 > 0.001) diffuse_col += smoothstep(0.0, 0.92, max(0.0, dot(normal, normalize(vec3(normalize(light_dir3), 0.18))))) * light_color3 * light_weight3;
        float diffuse = clamp(length(diffuse_col), 0.0, 1.5);
        float ambient = 0.05;

        // Spherical texture coordinates with gentle rotation
        vec2 tex_uv = vec2(atan(sp.x, z) * 0.95 + t + seed * 2.3, asin(clamp(sp.y, -1.0, 1.0)) * 1.15 + seed * 1.7);

        vec3 albedo = vec3(0.6);
        vec3 emissive = vec3(0.0);
        float spec = 0.0;

        if (planet_kind == 1) {
            // Molten: dark basalt crust + glowing magma cracks
            float rock = fbm(tex_uv * 2.6);
            float cracks = smoothstep(0.56, 0.72, fbm(tex_uv * 5.0 + vec2(rock * 1.5)));
            albedo = mix(vec3(0.16, 0.12, 0.12), vec3(0.36, 0.22, 0.18), rock);
            emissive = vec3(1.0, 0.38, 0.08) * cracks * 1.25;
        } else if (planet_kind == 2) {
            // Temperate: oceans, continents, polar ice, swirling clouds
            float elev = fbm(tex_uv * 2.4);
            float clouds = smoothstep(0.50, 0.78, fbm(tex_uv * 3.6 + vec2(t * 1.4, 0.0) + 9.2));
            vec3 ocean = mix(vec3(0.06, 0.22, 0.48), vec3(0.10, 0.36, 0.62), elev);
            vec3 land = mix(vec3(0.18, 0.48, 0.28), vec3(0.64, 0.56, 0.38), smoothstep(0.52, 0.80, elev));
            float is_land = smoothstep(0.49, 0.53, elev);
            albedo = mix(ocean, land, is_land);
            float polar = smoothstep(0.76, 0.90, abs(sp.y) + (elev - 0.5) * 0.15);
            albedo = mix(albedo, vec3(0.88, 0.94, 0.98), polar);
            albedo = mix(albedo, vec3(0.95, 0.97, 1.0), clouds * 0.65);
            spec = (1.0 - is_land) * (1.0 - clouds) * pow(max(0.0, dot(reflect(-light3, normal), vec3(0.0, 0.0, 1.0))), 16.0) * 0.35;
        } else if (planet_kind == 3) {
            // Gas giant: banded zonal jets + storm swirls
            float swirl = fbm(tex_uv * vec2(1.8, 4.2));
            float bands = sin((sp.y * 8.5 + swirl * 2.4 + seed) * 2.0) * 0.5 + 0.5;
            vec3 c1 = vec3(0.84, 0.66, 0.44);
            vec3 c2 = vec3(0.58, 0.40, 0.28);
            vec3 c3 = vec3(0.92, 0.84, 0.68);
            albedo = mix(c2, c1, bands);
            albedo = mix(albedo, c3, smoothstep(0.62, 0.88, swirl) * 0.6);
        } else if (planet_kind == 4) {
            // Ice world: pale cyan-blue glaciers + fractures
            float ice = fbm(tex_uv * 2.8);
            float crack = smoothstep(0.46, 0.52, abs(fbm(tex_uv * 5.2) - 0.5) * 2.0);
            albedo = mix(vec3(0.52, 0.78, 0.92), vec3(0.88, 0.96, 1.0), ice);
            albedo *= mix(0.78, 1.0, crack);
            spec = pow(max(0.0, dot(reflect(-light3, normal), vec3(0.0, 0.0, 1.0))), 12.0) * 0.25;
        } else if (planet_kind == 5) {
            // Rogue world: moody indigo-violet rocky twilight
            float n = fbm(tex_uv * 3.0);
            albedo = mix(vec3(0.24, 0.20, 0.38), vec3(0.54, 0.44, 0.76), n);
            ambient = 0.16;
        } else {
            // Rocky: dusty highlands & craters
            float n = fbm(tex_uv * 3.2);
            float detail = fbm(tex_uv * 7.5 + 4.1);
            albedo = mix(vec3(0.38, 0.32, 0.28), vec3(0.74, 0.64, 0.52), n * 0.7 + detail * 0.3);
        }

        // Fresnel atmospheric rim on the lit side — APPROVED LOOK (owner,
        // Boreas IX ice planet). Do not retune: exponent 3.0, lit-side
        // factor (0.25 + 0.75 * diffuse), strength via atmo_strength.
        float fresnel = pow(1.0 - z, 3.0) * atmo_strength * (0.25 + 0.75 * diffuse);
        vec3 col = albedo * (ambient + diffuse_col) + emissive + vec3(spec) + atmo_col * fresnel * 0.7;
        // Night-side crescent: darken the hemisphere facing away from the
        // dominant star (light3 direction) and add a faint cool fill.
        float night = smoothstep(0.1, -0.4, dot(normal, light3));
        col *= mix(1.0, 0.62, night);
        col += vec3(0.015, 0.02, 0.035) * night;
        if (ring_front && ring_a > 0.001) {
            col = mix(col, ring_color * light_color * (0.35 + 0.65 * diffuse), ring_a * 0.6);
        }
        float edge = smoothstep(body_r, body_r - 0.025, r);
        COLOR = vec4(col, edge);
    }
}
