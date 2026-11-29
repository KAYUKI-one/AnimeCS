"""Portable DanbaidongRP Character Mesh & Map Preprocessor for Blender 4.x / 5.x.

Prepares any anime character FBX (from MMD/PMX, VRoid, or custom rigs) for DanbaidongRP PBRToon:
1. Optional non-destructive material sub-region splitting (e.g. Eyelash/Eyebrow, Skin, Stockings)
   without altering vertex count, vertex order, bone weights, or shape keys.
2. Symmetric frontal Face SDF UV projection into UV1 (TEXCOORD1) + UV2 (TEXCOORD2), plus a
   512x512 sculpted anime Face SDF texture (R: directional shadow SDF, G/B: nose spec, A: mask).
3. Blended spherical normals on Hair surfaces to eliminate faceted/plastic shading while keeping
   strand silhouettes, plus cylindrical/azimuthal Hair Specular UVs in UV1 for PBRToon/Hair.
4. Angle-weighted tangent-space smooth normals baked into Vertex Color RGB (linear) and per-role
   outline width masks baked into Vertex Color Alpha (DanbaidongRP SN_VertColor standard).
5. First-person/head anchor calibration (<Actor>Face.txt) when not already present.

Usage:
    blender -b --python danbaidong_character_prep.py -- INPUT.fbx OUTPUT.fbx [--actor Lily] [--profile lily] [--out-dir FOLDER]
"""

import argparse
import math
import sys
from collections import defaultdict
from pathlib import Path

import bmesh
import bpy
from mathutils import Quaternion, Vector


# Built-in role detection heuristics (portable across MMD / VRoid / anime characters)
def default_role(mat_name: str) -> str:
    n = mat_name.lower()
    if any(k in n for k in ("eye", "iris", "pupil", "目")):
        return "eye"
    if any(k in n for k in ("lash", "brow", "eyeline", "眉", "睫")):
        return "lash"
    if any(k in n for k in ("face", "head", "颜", "顔", "脸")):
        return "face"
    if any(k in n for k in ("hair", "bang", "fringe", "发", "髪")):
        return "hair"
    if any(k in n for k in ("stocking", "tight", "sock", "丝袜", "袜")):
        return "stockings"
    if any(k in n for k in ("skin", "body", "肌", "肤")):
        return "skin"
    if any(k in n for k in ("veil", "lace", "trans", "alpha", "glow", "纱")):
        return "transparent"
    if any(k in n for k in ("metal", "gold", "silver", "armor", "金属")):
        return "metal"
    return "cloth"


PROFILES = {
    "lily": {
        "roles": {
            "Lily_T00": "eye",
            "Lily_T01": "face",
            "Lily_Lash": "lash",
            "Lily_T02": "metal",
            "Lily_Skin": "skin",
            "Lily_Stockings": "stockings",
            "Lily_T03": "cloth",
            "Lily_T04": "cloth",
            "Lily_T05": "hair",
            "Lily_T06": "hair",
            "Lily_T07": "transparent",
        },
        "splits": [
            # Split eyelashes & eyebrows out of Lily_T01 (face atlas) for FLAG_EYELASH / EyelashOutter see-through
            {
                "source": "Lily_T01",
                "target": "Lily_Lash",
                "rule": "lily_lash",
            },
            # Split hands/arms/neck skin out of Lily_T03 for warm matte SkinRamp shading
            {
                "source": "Lily_T03",
                "target": "Lily_Skin",
                "rule": "lily_skin",
            },
            # Split sheer lavender leg stockings out of Lily_T03 for PBRToon/Stockings shader
            {
                "source": "Lily_T03",
                "target": "Lily_Stockings",
                "rule": "lily_stockings",
            },
        ],
        "hair_sphere_blend": 0.30,
        "face_normal_blend": 0.26,
        "eye_normal_blend": 0.88,
        "use_native_hair_spec": True,
        "fit_veil_chain": True,
    },
    "lilymain": {
        "roles": {
            "LilyMain_Eye": "eye",
            "LilyMain_Face": "face",
            "LilyMain_Lash": "lash",
            "LilyMain_HairBangs": "hair",
            "LilyMain_HairBack": "hair",
            "LilyMain_Skin": "skin",
            "LilyMain_Stockings": "stockings",
            "LilyMain_Metal": "metal",
            "LilyMain_VialMetal": "metal",
            "LilyMain_Veil": "transparent",
            "LilyMain_Glass": "transparent",
            "LilyMain_Liquid": "transparent",
        },
        "hair_sphere_blend": 0.30,
        "face_normal_blend": 0.28,
        "eye_normal_blend": 0.88,
        "use_native_hair_spec": True,
    },
    "mishty": {
        # Measured head geometry: eye_z = 1.457, bear hat brim = 1.555, front bangs = [1.455, 1.550].
        # Raw GFL2 hair_spc has hard horizontal UV cutoffs that also overlap her top scalp parting (z > 1.55);
        # use a head-measured cylindrical forehead band centered squarely at eye_z + 0.048 (z = 1.505) below the beret!
        "roles": {},
        "hair_sphere_blend": 0.30,
        "face_normal_blend": 0.30,
        "eye_normal_blend": 0.88,
        "use_native_hair_spec": False,
        "hair_band_offset": 0.048,
        "hair_band_height": 0.155,
    },
    "suomi": {
        "roles": {
            "Suomi_Transparent_EyesPlus": "transparent",
            "Suomi_Transparent_EyeShadow": "transparent",
        },
        "hair_sphere_blend": 0.30,
        "face_normal_blend": 0.28,
        "eye_normal_blend": 0.88,
        "use_native_hair_spec": False,
        # Eyes center at 1.466 m, brow reaches 1.515 m and the hat begins at ~1.55 m.
        "hair_band_offset": 0.050,
        "hair_band_height": 0.150,
        "outline_uv7": True,
    },
    "rover": {
        "roles": {
            "Rover_T00": "cloth",
            "Rover_T01": "eye",
            "Rover_T02": "face",
            "Rover_Lash": "lash",
            "Rover_T03": "cloth",
            "Rover_Skin": "skin",
            "Rover_T04": "hair",
        },
        "splits": [
            # Split eyelashes & eyebrows out of Rover_T02 (face atlas) for FLAG_EYELASH / EyelashOutter see-through
            {
                "source": "Rover_T02",
                "target": "Rover_Lash",
                "rule": "rover_lash",
            },
            # Split bare forearm, neck, and glove-cutout hand skin out of Rover_T03 for warm fleshy SkinRamp shading
            {
                "source": "Rover_T03",
                "target": "Rover_Skin",
                "rule": "rover_skin",
                "texture_skin_fallback": "Rover_T03.png",
            },
        ],
        "hair_sphere_blend": 0.30,
        "face_normal_blend": 0.30,
        "eye_normal_blend": 0.88,
        "use_native_hair_spec": False,
        "hair_band_offset": 0.064,
        "hair_band_height": 0.195,
    },
    "firefly": {
        "roles": {
            "Firefly_T00": "cloth",
            "Firefly_Skin": "skin",
            "Firefly_Stockings": "stockings",
            "Firefly_T01": "face",
            "Firefly_Lash": "lash",
            "Firefly_Eye": "eye",
            "Firefly_EyeGlow": "transparent",
            "Firefly_T02": "hair",
            "Firefly_Metal": "metal",
            "Firefly_T04": "cloth",
        },
        "splits": [
            # Split hands, fingers, nails, wrists, neck, and bare upper thighs out of Firefly_T00 for fleshy SkinRamp
            {
                "source": "Firefly_T00",
                "target": "Firefly_Skin",
                "rule": "firefly_skin",
            },
            # Split white silk knee-high socks out of Firefly_T00 for WhiteStockings Fresnel silk shading
            {
                "source": "Firefly_T00",
                "target": "Firefly_Stockings",
                "rule": "firefly_stockings",
            },
        ],
        "hair_sphere_blend": 0.30,
        "face_normal_blend": 0.26,
    },
}


def find_islands(bm, mat_index: int):
    faces = [f for f in bm.faces if f.material_index == mat_index]
    visited = set()
    islands = []
    for f in faces:
        if f.index in visited:
            continue
        comp = []
        stack = [f]
        visited.add(f.index)
        while stack:
            cur = stack.pop()
            comp.append(cur)
            for e in cur.edges:
                for nf in e.link_faces:
                    if nf.material_index == mat_index and nf.index not in visited:
                        visited.add(nf.index)
                        stack.append(nf)
        islands.append(comp)
    return islands


def match_split_rule(rule: str, comp, uv_layer) -> bool:
    us = [l[uv_layer].uv.x for f in comp for l in f.loops]
    vs = [l[uv_layer].uv.y for f in comp for l in f.loops]
    xs = [v.co.x for f in comp for v in f.verts]
    ys = [v.co.y for f in comp for v in f.verts]
    zs = [v.co.z for f in comp for v in f.verts]
    u_avg = sum(us) / len(us)
    v_avg = sum(vs) / len(vs)
    x_abs_max = max(abs(x) for x in xs)
    y_max = max(ys)
    z_min, z_max = min(zs), max(zs)

    if rule == "lily_lash":
        # Separate eyelash/eyebrow cards on front of eyes/brows (exclude main face, ears, mouth)
        if len(comp) > 1500:
            return False
        if z_min >= 1.565 and z_max <= 1.635 and y_max < -0.045 and x_abs_max > 0.015:
            # Exclude main skin area; eyelashes/brows sit in lower dark band v <= 0.33 or edge strips
            if v_avg <= 0.33 or u_avg <= 0.05 or u_avg >= 0.95:
                return True
        return False

    if rule == "lily_skin":
        # Hands, fingers, nails, arm skin in top-left skin patch of Lily_T03.png
        return u_avg <= 0.36 and v_avg >= 0.74

    if rule == "lily_stockings":
        # Left & right sheer lavender leg stockings in middle-left of Lily_T03.png
        return u_avg <= 0.36 and 0.12 <= v_avg < 0.74 and z_min >= 0.20 and z_max <= 0.95

    if rule == "rover_lash":
        # Male Rover eyelashes & eyebrows in lower dark band of Rover_T02.png (exclude mouth & ears)
        if len(comp) > 400:
            return False
        if z_min >= 1.595 and z_max <= 1.635 and y_max < -0.085 and x_abs_max > 0.010 and v_avg <= 0.31:
            return True
        return False

    if rule == "rover_skin":
        # Male Rover bare right forearm (top-right UV patch) & neck collar skin (mid-bottom UV patch) in Rover_T03.png
        if u_avg >= 0.82 and v_avg >= 0.86 and x_abs_max >= 0.38:
            return True
        if 0.44 <= u_avg <= 0.54 and 0.14 <= v_avg <= 0.28 and z_min >= 1.50:
            return True
        return False

    if rule == "firefly_skin":
        # Hands/fingers/nails (bottom-left UV), neck/chest (top-left UV), and bare upper thighs (mid-left UV) in Firefly_T00.png
        if u_avg <= 0.165 and v_avg <= 0.205:
            return True
        if u_avg <= 0.22 and v_avg >= 0.80 and z_min >= 1.38:
            return True
        if 0.055 <= u_avg <= 0.24 and 0.565 <= v_avg <= 0.66 and z_min >= 0.70 and z_max <= 0.95:
            return True
        return False

    if rule == "firefly_stockings":
        # White knee-high silk stockings in middle-left of Firefly_T00.png
        return 0.065 <= u_avg <= 0.23 and 0.245 <= v_avg <= 0.575 and z_min >= 0.03 and z_max <= 0.78

    return False


def ensure_material(mesh_data, name: str) -> int:
    for idx, m in enumerate(mesh_data.materials):
        if m and m.name == name:
            return idx
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    mesh_data.materials.append(mat)
    return len(mesh_data.materials) - 1


def apply_material_splits(obj, splits, source_dir: Path = None):
    if not splits:
        return
    me = obj.data
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.faces.ensure_lookup_table()
    uv_layer = bm.loops.layers.uv[0]

    summary = defaultdict(int)
    for spec in splits:
        src_name = spec["source"]
        dst_name = spec["target"]
        rule = spec["rule"]
        src_idx = next((i for i, m in enumerate(me.materials) if m and m.name == src_name), -1)
        if src_idx < 0:
            continue
        dst_idx = ensure_material(me, dst_name)
        islands = find_islands(bm, src_idx)
        for comp in islands:
            if match_split_rule(rule, comp, uv_layer):
                for f in comp:
                    f.material_index = dst_idx
                summary[dst_name] += len(comp)

        # Optional per-face texture-sampled skin cutout pass (e.g. bare hand-back inside a fingerless glove mesh island)
        tex_name = spec.get("texture_skin_fallback")
        if tex_name and source_dir is not None:
            tex_path = source_dir / tex_name
            if tex_path.exists():
                img = bpy.data.images.load(str(tex_path))
                w, h = img.size
                px = list(img.pixels)
                for f in bm.faces:
                    if f.material_index != src_idx:
                        continue
                    u = sum(l[uv_layer].uv.x for l in f.loops) / len(f.loops)
                    v = sum(l[uv_layer].uv.y for l in f.loops) / len(f.loops)
                    x = max(0, min(w - 1, int((u % 1.0) * w)))
                    y = max(0, min(h - 1, int((v % 1.0) * h)))
                    idx = (y * w + x) * 4
                    r, g, b = px[idx], px[idx + 1], px[idx + 2]
                    # Warm peach skin check (strictly excludes grey cloth, black leather, and gold trim)
                    if r > 0.88 and 0.72 <= g <= 0.90 and 0.68 <= b <= 0.88 and (r - g) > 0.06 and (r - b) > 0.09 and (g - b) < 0.08:
                        f.material_index = dst_idx
                        summary[dst_name] += 1
                bpy.data.images.remove(img)

    bm.to_mesh(me)
    bm.free()
    me.update()
    for name, count in summary.items():
        print(f"  Split -> {name}: {count} polygons", flush=True)


def get_role_map(me, profile_cfg):
    overrides = profile_cfg.get("roles", {}) if profile_cfg else {}
    role_by_slot = {}
    for idx, m in enumerate(me.materials):
        name = m.name if m else ""
        role_by_slot[idx] = overrides.get(name, default_role(name))
    return role_by_slot


def compute_face_and_head_bounds(me, role_by_slot):
    face_verts = set()
    eye_verts = set()
    hair_verts = set()
    for p in me.polygons:
        r = role_by_slot.get(p.material_index, "cloth")
        if r == "face":
            face_verts.update(p.vertices)
        elif r == "eye":
            eye_verts.update(p.vertices)
        elif r == "hair":
            hair_verts.update(p.vertices)

    if not face_verts:
        raise ValueError("No face polygons found for Face SDF projection.")

    fcoords = [me.vertices[i].co for i in face_verts]
    f_x_max = max(abs(c.x) for c in fcoords)
    f_z_min = min(c.z for c in fcoords)
    f_z_max = max(c.z for c in fcoords)
    f_y_min = min(c.y for c in fcoords)
    f_y_max = max(c.y for c in fcoords)

    if eye_verts:
        ecoords = [me.vertices[i].co for i in eye_verts]
        eye_center = Vector((
            0.5 * (min(c.x for c in ecoords) + max(c.x for c in ecoords)),
            0.5 * (min(c.y for c in ecoords) + max(c.y for c in ecoords)),
            0.5 * (min(c.z for c in ecoords) + max(c.z for c in ecoords)),
        ))
    else:
        eye_center = Vector((0.0, f_y_min + 0.02, f_z_min + 0.56 * (f_z_max - f_z_min)))

    head_center = Vector((
        0.0,
        0.5 * (f_y_min + f_y_max) + 0.025,
        f_z_min + 0.55 * (f_z_max - f_z_min),
    ))
    return {
        "face_width": f_x_max * 2.10,
        "face_chin": f_z_min,
        "face_height": (f_z_max - f_z_min) * 1.08,
        "eye_center": eye_center,
        "head_center": head_center,
        "hair_z_min": min((me.vertices[i].co.z for i in hair_verts), default=f_z_min),
        "hair_z_max": max((me.vertices[i].co.z for i in hair_verts), default=f_z_max + 0.08),
    }


def write_uvs_for_danbaidong(me, role_by_slot, bounds, uv0_hair_spec_slots=None, hair_band_offset: float = 0.064, hair_band_height: float = 0.0):
    # Ensure at least 3 UV channels: UV0 (diffuse), UV1 (Face SDF / Hair Spec), UV2 (backup Face SDF)
    while len(me.uv_layers) < 3:
        me.uv_layers.new(name=f"UV{len(me.uv_layers)}")

    uv0 = me.uv_layers[0].data
    uv1 = me.uv_layers[1].data
    uv2 = me.uv_layers[2].data
    uv0_hair_spec_slots = set(uv0_hair_spec_slots or ())

    width = max(bounds["face_width"], 1e-4)
    chin = bounds["face_chin"]
    height = max(bounds["face_height"], 1e-4)
    head_c = bounds["head_center"]
    eye_z = bounds["eye_center"].z
    # Band height centered around per-character measured forehead/bangs for cylindrical HairSpecTex angel-ring highlight
    hair_band_h = hair_band_height if hair_band_height > 1e-4 else max(height * 1.25, 0.20)

    for p in me.polygons:
        role = role_by_slot.get(p.material_index, "cloth")
        if role in ("face", "eye", "lash"):
            for li in p.loop_indices:
                v = me.vertices[me.loops[li].vertex_index].co
                # Symmetrical frontal projection matching DanbaidongRP PBRToonFace.shader:
                # Blender +X is character Left (-X in Unity); UV1.x = 0.5 + x / width puts
                # character Right (x < 0) at UV1.x < 0.5 so 1 - UV1.x > 0.5 (lit when light is from right).
                u = min(0.995, max(0.005, 0.5 + v.x / width))
                vv = min(0.995, max(0.005, 0.04 + (v.z - chin) / height))
                uv1[li].uv = (u, vv)
                uv2[li].uv = (u, vv)
        elif role == "hair":
            if p.material_index in uv0_hair_spec_slots:
                # Preserve artist-authored UV0 layout in UV1 so native WuWa *_HairSpec.png angel-rings align pixel-for-pixel!
                for li in p.loop_indices:
                    uv1[li].uv = uv0[li].uv
                    uv2[li].uv = uv0[li].uv
            else:
                for li in p.loop_indices:
                    v = me.vertices[me.loops[li].vertex_index].co
                    rel = v - head_c
                    # Azimuth around head (front = -Y -> angle 0 -> u = 0.5)
                    angle = math.atan2(rel.x, -rel.y)  # [-pi, pi]
                    u = (angle / (2.0 * math.pi) + 0.5) % 1.0
                    # Per-character measured forehead band height (e.g. Mishty +4.8cm below beret, Rover +6.4cm on tall crown)
                    band_center_z = eye_z + hair_band_offset
                    vv = 0.5 + (v.z - band_center_z) / hair_band_h
                    vv = min(0.98, max(0.02, vv))
                    uv1[li].uv = (u, vv)
                    uv2[li].uv = uv0[li].uv
        else:
            for li in p.loop_indices:
                uv1[li].uv = uv0[li].uv
                uv2[li].uv = uv0[li].uv


def blend_stylized_normals(me, role_by_slot, bounds, hair_blend: float = 0.30, face_blend: float = 0.30, eye_blend: float = 0.88, reset_hair_normals: bool = False):
    """Apply soft spherical normal blending on hair, gentle smoothing on face, and clean frontal normal alignment on eyes."""
    # Capture existing split normals before modification
    orig_normals = [Vector(l.normal).normalized() for l in me.loops]
    if reset_hair_normals:
        # Recompute clean geometric vertex normals for hair loops (used when re-prepping an already-blended FBX)
        v_nrm = [Vector((0.0, 0.0, 0.0)) for _ in me.vertices]
        for p in me.polygons:
            if role_by_slot.get(p.material_index, "cloth") == "hair":
                wn = Vector(p.normal) * max(p.area, 1e-8)
                for vi in p.vertices:
                    v_nrm[vi] += wn
        for p in me.polygons:
            if role_by_slot.get(p.material_index, "cloth") == "hair":
                for li in p.loop_indices:
                    vn = v_nrm[me.loops[li].vertex_index]
                    if vn.length > 1e-6:
                        orig_normals[li] = vn.normalized()
    head_c = bounds["head_center"]
    eye_c = bounds["eye_center"]
    # Slightly behind face center for pleasing anime sphere shading
    face_sphere_c = Vector((0.0, eye_c.y + 0.065, eye_c.z - 0.005))
    hair_sphere_c = Vector((0.0, head_c.y + 0.015, head_c.z + 0.02))
    # Clean frontal-slightly-upward normal for anime eyes so recessed spherical sclera sockets NEVER reflect dark floor or shift grey!
    eye_front_dir = Vector((0.0, -1.0, 0.12)).normalized()

    new_normals = list(orig_normals)
    for p in me.polygons:
        role = role_by_slot.get(p.material_index, "cloth")
        if role == "hair" and hair_blend > 0.0:
            for li in p.loop_indices:
                v = me.vertices[me.loops[li].vertex_index].co
                sdir = v - hair_sphere_c
                # Slightly flatten Z component so crown highlight wraps gracefully like anime hair
                sdir.z *= 0.80
                if sdir.length > 1e-5:
                    sdir.normalize()
                    blended = orig_normals[li].lerp(sdir, hair_blend).normalized()
                    new_normals[li] = blended
        elif role == "face" and face_blend > 0.0:
            for li in p.loop_indices:
                v = me.vertices[me.loops[li].vertex_index].co
                sdir = v - face_sphere_c
                if sdir.length > 1e-5:
                    sdir.normalize()
                    blended = orig_normals[li].lerp(sdir, face_blend).normalized()
                    new_normals[li] = blended
        elif role == "eye" and eye_blend > 0.0:
            for li in p.loop_indices:
                blended = orig_normals[li].lerp(eye_front_dir, eye_blend).normalized()
                new_normals[li] = blended

    me.normals_split_custom_set(new_normals)
    me.update()
    print(f"  Applied stylized normals (hair_blend={hair_blend:.2f}, face_blend={face_blend:.2f}, eye_blend={eye_blend:.2f})", flush=True)


def bake_vertex_color_smooth_normals(me, role_by_slot, outline_uv7=False):
    """Fast vectorized baking of smooth normals + per-part outline width mask into Vertex Color RGBA."""
    import numpy as np

    num_verts = len(me.vertices)
    num_loops = len(me.loops)
    num_polys = len(me.polygons)

    # Read vertex coordinates and loop vertex indices via fast C-level foreach_get
    coords = np.empty(num_verts * 3, dtype=np.float32)
    me.vertices.foreach_get("co", coords)
    coords = coords.reshape((num_verts, 3))

    loop_vids = np.empty(num_loops, dtype=np.int32)
    me.loops.foreach_get("vertex_index", loop_vids)

    poly_mat = np.empty(num_polys, dtype=np.int32)
    me.polygons.foreach_get("material_index", poly_mat)
    poly_lstart = np.empty(num_polys, dtype=np.int32)
    me.polygons.foreach_get("loop_start", poly_lstart)
    poly_ltotal = np.empty(num_polys, dtype=np.int32)
    me.polygons.foreach_get("loop_total", poly_ltotal)

    # Role -> base outline width multiplier stored in vertex color alpha
    role_outline_alpha = {
        "face": 0.58,
        "eye": 0.0,
        "lash": 0.0,
        "transparent": 0.0,
        "hair": 0.86,
        "skin": 0.64,
        "stockings": 0.62,
        "cloth": 0.88,
        "metal": 0.90,
    }
    max_slot = max(int(poly_mat.max()) + 1, len(me.materials), 1)
    slot_alpha = np.array(
        [role_outline_alpha.get(role_by_slot.get(i, "cloth"), 0.82) for i in range(max_slot)],
        dtype=np.float32,
    )
    poly_alphas = slot_alpha[poly_mat]
    loop_alphas = np.repeat(poly_alphas, poly_ltotal)
    loop_mat = np.repeat(poly_mat, poly_ltotal)
    f_coords = coords[loop_vids]

    # Flexible Suomi-style variable line weight (Vertex Color Alpha):
    # 1) Face: smoothly taper from 0.0 across interior eyes/nose/mouth -> crisp delicate 0.58 along chin/jaw/outer cheek!
    face_slots = [i for i, r in role_by_slot.items() if r == "face"]
    if face_slots:
        is_face_loop = np.isin(loop_mat, face_slots)
        if np.any(is_face_loop):
            face_pts = f_coords[is_face_loop]
            y_front = float(np.percentile(face_pts[:, 1], 15))
            z_chin = float(face_pts[:, 2].min())
            z_top = float(face_pts[:, 2].max())
            z_h = max(z_top - z_chin, 1e-4)
            # Normalized distance from interior face center (eyes/nose/mouth); smooth transition prevents abrupt jumps!
            dx = np.abs(f_coords[:, 0]) / 0.056
            dy = np.maximum(0.0, (f_coords[:, 1] - (y_front + 0.018)) / 0.032)
            dz_low = np.maximum(0.0, ((z_chin + 0.24 * z_h) - f_coords[:, 2]) / (0.14 * z_h))
            dz_high = np.maximum(0.0, (f_coords[:, 2] - (z_chin + 0.72 * z_h)) / (0.14 * z_h))
            rim_t = np.clip(np.maximum(np.maximum(dx, dy), np.maximum(dz_low, dz_high)) - 0.55, 0.0, 1.0)
            rim_t = rim_t * rim_t * (3.0 - 2.0 * rim_t)
            loop_alphas = np.where(is_face_loop, loop_alphas * rim_t, loop_alphas)

    # 2) Hair: lighter airy ink on the top scalp dome (0.42), smoothly thickening toward hanging tips & side bangs (0.92)!
    hair_slots = [i for i, r in role_by_slot.items() if r == "hair"]
    if hair_slots:
        is_hair_loop = np.isin(loop_mat, hair_slots)
        if np.any(is_hair_loop):
            hair_pts = f_coords[is_hair_loop]
            hz_max = float(np.percentile(hair_pts[:, 2], 98))
            hz_min = float(np.percentile(hair_pts[:, 2], 5))
            hz_span = max(hz_max - hz_min, 0.12)
            # Top 25% crown dome -> softer 0.44x; lower bangs/tips -> crisp 1.0x
            crown_t = np.clip((f_coords[:, 2] - (hz_max - 0.30 * hz_span)) / (0.30 * hz_span), 0.0, 1.0)
            hair_weight = 1.0 - 0.56 * (crown_t * crown_t)
            loop_alphas = np.where(is_hair_loop, loop_alphas * hair_weight, loop_alphas)

    # 3) Cloth open thin boundary edges (e.g. single-sided pleated skirt hems): taper to 0.30 so paper-thin hems never get thick black bars!
    cloth_slots = [i for i, r in role_by_slot.items() if r == "cloth"]
    if cloth_slots:
        is_cloth_loop = np.isin(loop_mat, cloth_slots)
        bm_b = bmesh.new()
        bm_b.from_mesh(me)
        boundary_vids = np.zeros(num_verts, dtype=np.float32)
        for e in bm_b.edges:
            if len(e.link_faces) == 1:
                boundary_vids[e.verts[0].index] = 1.0
                boundary_vids[e.verts[1].index] = 1.0
        bm_b.free()
        is_open_edge = boundary_vids[loop_vids] > 0.5
        loop_alphas = np.where(is_cloth_loop & is_open_edge, loop_alphas * 0.32, loop_alphas)

    # Compute smooth normals per welded spatial position using polygon normals weighted by area
    poly_normals = np.empty(num_polys * 3, dtype=np.float32)
    me.polygons.foreach_get("normal", poly_normals)
    poly_normals = poly_normals.reshape((num_polys, 3))
    poly_areas = np.empty(num_polys, dtype=np.float32)
    me.polygons.foreach_get("area", poly_areas)
    weighted_pn = poly_normals * poly_areas[:, None]

    # Accumulate per vertex index
    v_smooth = np.zeros((num_verts, 3), dtype=np.float64)
    loop_pn = np.repeat(weighted_pn, poly_ltotal, axis=0)
    np.add.at(v_smooth, loop_vids, loop_pn)

    # Weld split vertices at identical spatial positions (quantized to 0.05 mm)
    q = np.round(coords * 20000.0).astype(np.int64)
    _, inv = np.unique(q, axis=0, return_inverse=True)
    num_unique = int(inv.max()) + 1
    u_smooth = np.zeros((num_unique, 3), dtype=np.float64)
    np.add.at(u_smooth, inv, v_smooth)
    norms = np.linalg.norm(u_smooth, axis=1, keepdims=True)
    u_smooth = np.where(norms > 1e-8, u_smooth / np.maximum(norms, 1e-8), np.array([0.0, 0.0, 1.0]))
    sn_loops = u_smooth[inv[loop_vids]].astype(np.float32)

    # Project into loop tangent space (Unity CharacterOutlineImport also refines RGB to Unity's exact MikkTSpace tangents while preserving A!)
    me.calc_tangents(uvmap=me.uv_layers[0].name)
    loop_n = np.empty(num_loops * 3, dtype=np.float32)
    me.loops.foreach_get("normal", loop_n)
    loop_n = loop_n.reshape((num_loops, 3))
    loop_t = np.empty(num_loops * 3, dtype=np.float32)
    me.loops.foreach_get("tangent", loop_t)
    loop_t = loop_t.reshape((num_loops, 3))
    loop_bsign = np.empty(num_loops, dtype=np.float32)
    me.loops.foreach_get("bitangent_sign", loop_bsign)
    loop_bt = np.cross(loop_n, loop_t) * loop_bsign[:, None]

    lx = np.sum(loop_t * sn_loops, axis=1)
    ly = np.sum(loop_bt * sn_loops, axis=1)
    lz = np.sum(loop_n * sn_loops, axis=1)
    local = np.stack([lx, ly, lz], axis=1)
    lnorms = np.linalg.norm(local, axis=1, keepdims=True)
    local = np.where(lnorms > 1e-8, local / np.maximum(lnorms, 1e-8), np.array([0.0, 0.0, 1.0], dtype=np.float32))

    if outline_uv7:
        while len(me.uv_layers) < 8:
            me.uv_layers.new(name=f"UV{len(me.uv_layers)}", do_init=False)
        # Pack the tangent-space unit vector into two coordinates for FBX UV7.
        octahedron = local[:, :2] / np.abs(local).sum(axis=1, keepdims=True)
        folded = (1.0 - np.abs(octahedron[:, ::-1])) * np.where(octahedron < 0.0, -1.0, 1.0)
        octahedron = np.where(local[:, 2:] < 0.0, folded, octahedron)
        me.uv_layers[7].data.foreach_set("uv", (octahedron * 0.5 + 0.5).astype(np.float32).ravel())

    rgba = np.empty((num_loops, 4), dtype=np.float32)
    rgba[:, :3] = np.clip(local * 0.5 + 0.5, 0.0, 1.0)
    rgba[:, 3] = loop_alphas

    while len(me.color_attributes) > 0:
        me.color_attributes.remove(me.color_attributes[0])
    col_attr = me.color_attributes.new(name="SmoothNormalOutline", type="BYTE_COLOR", domain="CORNER")
    col_attr.data.foreach_set("color", rgba.ravel())

    me.free_tangents()
    me.update()
    print(f"  Baked smooth normals + outline width mask into Vertex Color ({num_loops} corners)", flush=True)


def generate_sculpted_face_sdf(out_path: Path, size: int = 512):
    """Generate a high-res 512x512 sculpted anime Face SDF (DanbaidongRP R/G/B/A standard).

    R: Directional shadow SDF (right half > 0.5 lit when light is from right, left half < 0.5).
       Includes soft anime cheek crescent, brow ridge arch, and delicate nose-bridge contour.
    G & B: Subtle nose-tip specular SDF bounds.
    A: Clean face shadow mask (1.0 across face).
    """
    pixels = [0.0] * (size * size * 4)
    idx = 0
    for row in range(size):
        v = (row + 0.5) / size  # 0 = chin, 1 = hairline
        for col in range(size):
            u = (col + 0.5) / size  # 0 = left cheek, 1 = right cheek
            x = 2.0 * u - 1.0  # [-1, +1]

            # Smooth anime directional terminator with sculpted 3D figurine volume (Suomi / WuWa style):
            # - Linear horizontal sweep (0.5 + 0.44*x)
            # - Sculpted cheek dome & subtle brow/eye-socket depth
            # - Classic anime nose-bridge contour (soft wedge on lit side + gentle shadow recess on far side)
            cheek_arch = 0.085 * math.exp(-((v - 0.36) / 0.23) ** 2) * (1.0 - x * x)
            forehead_dip = -0.105 * max(0.0, v - 0.58) ** 1.55
            chin_dip = -0.090 * max(0.0, 0.25 - v) ** 1.45
            nose_ridge = 0.125 * math.exp(-((v - 0.43) / 0.11) ** 2 - ((x - 0.085) / 0.15) ** 2)
            nose_far_recess = -0.055 * math.exp(-((v - 0.42) / 0.10) ** 2 - ((x + 0.07) / 0.12) ** 2)
            eye_soft = 0.030 * math.exp(-((v - 0.52) / 0.09) ** 2 - ((abs(x) - 0.30) / 0.20) ** 2)

            sdf = 0.50 + 0.45 * x + nose_ridge + nose_far_recess + cheek_arch + eye_soft + forehead_dip + chin_dip
            sdf = min(0.985, max(0.015, sdf))

            # Subtle anime nose-tip highlight SDF in G & B (PBRToonFace requires g >= step AND b >= 1 - step)
            nose_spot = math.exp(-((v - 0.405) / 0.036) ** 2 - (x / 0.052) ** 2)
            g = min(1.0, max(0.0, 0.88 * nose_spot))
            b = min(1.0, max(0.0, 0.88 * nose_spot))

            pixels[idx] = sdf
            pixels[idx + 1] = g
            pixels[idx + 2] = b
            pixels[idx + 3] = 1.0
            idx += 4

    img = bpy.data.images.new("DanbaidongFaceSDF", width=size, height=size, alpha=True)
    img.colorspace_settings.name = "Non-Color"
    img.pixels.foreach_set(pixels)
    img.filepath_raw = str(out_path.resolve())
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)
    print(f"  Generated 512x512 Face SDF -> {out_path}", flush=True)


def write_face_anchor(bounds, out_path: Path):
    eye = bounds["eye_center"]
    # Match cast.py Unity coordinate conversion: (-x, z, -y)
    unity_eye = (-eye.x, eye.z, -eye.y)
    out_path.write_text(" ".join(f"{v:.7f}" for v in unity_eye), encoding="ascii")
    print(f"  Wrote eye calibration -> {out_path}: {unity_eye}", flush=True)


def fit_lily_veil_chain(armature):
    # Lily_T07's lowest left corner is at (-0.063, 0.177, 1.286) m and is driven by 02_1.
    # Its original solver tip (02_2 head) is ~20 cm below the fabric. Move the pivot midway
    # down the veil and the unweighted tip to the hem. Keep the original skin groups and mesh.
    to_armature = armature.matrix_world.inverted()
    pivot = to_armature @ Vector((-0.040, 0.119, 1.435))
    hem = to_armature @ Vector((-0.064, 0.177, 1.286))
    extension = (hem - pivot).normalized() * (to_armature.to_3x3() @ Vector((0, 0, 0.02))).length
    bpy.context.view_layer.objects.active = armature
    bpy.ops.object.mode_set(mode="EDIT")
    bones = armature.data.edit_bones
    root = bones["SpringHair_Head_02_0"]
    middle = bones["SpringHair_Head_02_1"]
    tip = bones["SpringHair_Head_02_2"]
    end = bones["SpringHair_Head_02_End"]
    root.tail = pivot
    middle.head, middle.tail = pivot, hem
    tip.head, tip.tail = hem, hem + extension
    end.head, end.tail = tip.tail, tip.tail + extension
    bpy.ops.object.mode_set(mode="OBJECT")
    print("  Fitted Lily_T07 SpringHair_Head_02 chain to the weighted veil hem", flush=True)


def fit_suomi_antenna(body):
    # Use the PMX radio's skin group, including its split UV islands. Turn around
    # the actual socket in model space so both the weights and the mount stay intact.
    group = next(g for g in body.vertex_groups if "_Antenna_" in g.name)
    rig = body.find_armature()
    pivot = rig.matrix_world @ rig.data.bones[group.name].head_local
    tilt = Quaternion((0, 1, 0), math.radians(12))
    to_mesh = body.matrix_world.inverted().to_3x3()
    mesh = body.data
    keys = mesh.shape_keys.key_blocks
    for v in mesh.vertices:
        if not any(g.group == group.index and g.weight > 0 for g in v.groups):
            continue
        offset = body.matrix_world @ v.co - pivot
        # Keep the short portion seated inside the radio fixed.
        blend = max(0.0, min(1.0, offset.z / .035))
        delta = to_mesh @ ((tilt @ offset - offset) * (blend * blend * (3 - 2 * blend)))
        for key in keys:
            key.data[v.index].co += delta
        v.co = keys[0].data[v.index].co


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("input_fbx")
    parser.add_argument("output_fbx")
    parser.add_argument("--actor", default="")
    parser.add_argument("--profile", default="")
    parser.add_argument("--out-dir", default="")
    parser.add_argument("--reset-hair-normals", action="store_true")
    parser.add_argument("--antenna-only", action="store_true", help="Fit the antenna on a prepared Suomi without rebaking its shading")
    parser.add_argument("--veil-chain-only", action="store_true", help="Fit the Lily rig without rebaking an already prepared mesh")
    args = parser.parse_args(argv)

    in_path = Path(args.input_fbx).resolve()
    out_path = Path(args.output_fbx).resolve()
    out_dir = Path(args.out_dir).resolve() if args.out_dir else out_path.parent
    actor = args.actor or out_path.stem
    profile_cfg = PROFILES.get(args.profile.lower(), {})
    if args.antenna_only and args.profile.lower() != "suomi":
        parser.error("--antenna-only requires --profile suomi")
    if args.veil_chain_only and not profile_cfg.get("fit_veil_chain"):
        parser.error("--veil-chain-only requires --profile lily")

    print(f"[DanbaidongPrep] Processing {in_path} -> {out_path} (actor={actor}, profile={args.profile})", flush=True)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(in_path), use_custom_normals=True, ignore_leaf_bones=False,
                             colors_type="LINEAR" if args.antenna_only else "SRGB")

    mesh_objs = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    armatures = [o for o in bpy.context.scene.objects if o.type == "ARMATURE"]
    if not mesh_objs:
        raise RuntimeError(f"No mesh found in {in_path}")

    body = max(mesh_objs, key=lambda o: len(o.data.vertices))
    orig_verts = len(body.data.vertices)
    orig_shapes = list(body.data.shape_keys.key_blocks.keys()) if body.data.shape_keys else []
    print(f"  Body mesh: {body.name} ({orig_verts} verts, shapes={orig_shapes})", flush=True)

    if profile_cfg.get("fit_veil_chain"):
        fit_lily_veil_chain(body.find_armature())

    if args.profile.lower() == "suomi":
        fit_suomi_antenna(body)
    if not args.veil_chain_only and not args.antenna_only:
        # 1. Material sub-region splitting (zero vertex changes)
        apply_material_splits(body, profile_cfg.get("splits"), source_dir=in_path.parent)

        role_by_slot = get_role_map(body.data, profile_cfg)
        print("  Material roles:", [(m.name, role_by_slot[i]) for i, m in enumerate(body.data.materials)], flush=True)

        # 2. Compute face/head bounds & write UV1/UV2
        # Respect per-character calibrated hair spec mode (explicitly measured per model rather than blanket filename guessing!)
        allow_native_hair_spec = profile_cfg.get("use_native_hair_spec", True)
        uv0_hair_spec_slots = [
            i for i, m in enumerate(body.data.materials)
            if allow_native_hair_spec and m and role_by_slot.get(i) == "hair" and (out_dir / f"{m.name}_HairSpec.png").exists()
        ]
        if uv0_hair_spec_slots:
            print(f"  Using native UV0 HairSpec for slots: {[body.data.materials[i].name for i in uv0_hair_spec_slots]}", flush=True)
        else:
            print(
                f"  Using calibrated cylindrical forehead HairSpec "
                f"(offset={profile_cfg.get('hair_band_offset', 0.064):.3f}m, height={profile_cfg.get('hair_band_height', 0.0):.3f}m)",
                flush=True,
            )
        bounds = compute_face_and_head_bounds(body.data, role_by_slot)
        write_uvs_for_danbaidong(
            body.data,
            role_by_slot,
            bounds,
            uv0_hair_spec_slots=uv0_hair_spec_slots,
            hair_band_offset=profile_cfg.get("hair_band_offset", 0.064),
            hair_band_height=profile_cfg.get("hair_band_height", 0.0),
        )

        # 3. Blend stylized spherical normals on hair, smooth face, and flatten eye normals forward
        blend_stylized_normals(
            body.data,
            role_by_slot,
            bounds,
            hair_blend=profile_cfg.get("hair_sphere_blend", 0.30),
            face_blend=profile_cfg.get("face_normal_blend", 0.30),
            eye_blend=profile_cfg.get("eye_normal_blend", 0.88),
            reset_hair_normals=args.reset_hair_normals,
        )

        # 4. Bake smooth normals into Vertex Color RGB + outline width mask into A
        bake_vertex_color_smooth_normals(body.data, role_by_slot, outline_uv7=profile_cfg.get("outline_uv7", False))

        # 5. Generate Face SDF map & eye anchor file
        generate_sculpted_face_sdf(out_dir / f"{actor}FaceSDF.png", size=512)
        face_txt = out_dir / f"{actor}Face.txt"
        if not face_txt.exists() or args.profile.lower() == "suomi":
            write_face_anchor(bounds, face_txt)

    assert len(body.data.vertices) == orig_verts, "Vertex count changed unexpectedly!"

    # 6. Export FBX preserving armature, shape keys, linear vertex colors, custom normals, and UVs
    bpy.ops.object.select_all(action="DESELECT")
    export_objs = list(armatures) + list(mesh_objs)
    for o in export_objs:
        o.hide_set(False)
        o.select_set(True)
    bpy.context.view_layer.objects.active = armatures[0] if armatures else body

    has_shapes = any(o.type == "MESH" and o.data.shape_keys for o in export_objs)
    has_actions = len(bpy.data.actions) > 0
    if has_actions:
        for act in bpy.data.actions:
            # Strip duplicated armature prefix so FBX exporter writes canonical "Skeleton|<ClipName>" matching Unity .meta takeName!
            if "|" in act.name:
                act.name = act.name.split("|")[-1]
        print(f"  Preserving {len(bpy.data.actions)} embedded animation clips during export", flush=True)
    bpy.ops.export_scene.fbx(
        filepath=str(out_path),
        use_selection=True,
        axis_forward="-Z",
        axis_up="Y",
        add_leaf_bones=False,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        path_mode="STRIP",
        mesh_smooth_type="FACE",
        use_mesh_modifiers=not has_shapes,
        use_custom_props=False,
        bake_anim=has_actions,
        bake_anim_use_all_actions=has_actions,
        bake_anim_use_nla_strips=False,
        bake_anim_simplify_factor=0.0,
        colors_type="LINEAR",
    )
    print(f"[DanbaidongPrep] Done! Exported {out_path}", flush=True)


if __name__ == "__main__":
    main()
