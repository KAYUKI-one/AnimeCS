"""
Pure-Python PMX 2.0 -> Blender Humanoid FBX + DanbaidongRP Prep Converter (Blender 4.x / 5.x).
Zero external Blender addon required (works cleanly even when mmd_tools is unavailable).

Features:
  - Parses PMX 2.0 vertices, normals, UVs, skin weights (BDEF1/BDEF2/BDEF4/SDEF), bones, materials
  - Maps Japanese/Chinese/GFL2 bone names into Unity Humanoid skeleton (Hips/Spine/Chest/Neck/Head/Arms/Legs/Fingers)
    plus SpringHair_* / SpringCloth_* secondary-motion chains
  - Copies diffuse textures AND auto-matches native GFL2/PBR Normal Maps (*_n.png -> <Mat>_Normal.png),
    RMO Maps (*_rmo*.png -> <Mat>_RMO.png), and Hair Spec Maps (*_hair_spc*.png -> <Mat>_HairSpec.png)
  - Runs DanbaidongRP UV1/UV2, stylized sphere normals, vertex-color smooth outline normals + Face jawline mask,
    and 512x512 Sculpted Face SDF + Face.txt automatically!

Usage:
  blender -b --python import_pmx_to_danbaidong.py -- <input.pmx> <output_dir> --actor Mishty
"""
import argparse
import math
import os
import re
import shutil
import struct
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix, Vector

sys.path.insert(0, str(Path(__file__).parent))
import danbaidong_character_prep as prep


class PmxReader:
    def __init__(self, data: bytes):
        self.data = data
        self.pos = 0
        magic = self.read_bytes(4)
        if magic != b"PMX ":
            raise ValueError(f"Not a PMX file: {magic}")
        self.version = self.read_fmt("<f")[0]
        gcount = self.read_fmt("<B")[0]
        self.globals = self.read_fmt(f"<{gcount}B")
        self.enc = "utf-16-le" if self.globals[0] == 0 else "utf-8"
        self.add_uv = self.globals[1]
        self.v_sz = self.globals[2]
        self.t_sz = self.globals[3]
        self.m_sz = self.globals[4]
        self.b_sz = self.globals[5]
        self.mo_sz = self.globals[6]
        self.r_sz = self.globals[7]

        self.name_jp = self.read_text()
        self.name_en = self.read_text()
        self.comment_jp = self.read_text()
        self.comment_en = self.read_text()

    def read_bytes(self, n):
        b = self.data[self.pos:self.pos + n]
        self.pos += n
        return b

    def read_fmt(self, fmt):
        sz = struct.calcsize(fmt)
        val = struct.unpack_from(fmt, self.data, self.pos)
        self.pos += sz
        return val

    def read_text(self):
        n = self.read_fmt("<i")[0]
        return self.read_bytes(n).decode(self.enc, errors="replace")

    def read_idx(self, sz, unsigned=False):
        if sz == 1:
            return self.read_fmt("<B" if unsigned else "<b")[0]
        if sz == 2:
            return self.read_fmt("<H" if unsigned else "<h")[0]
        return self.read_fmt("<I" if unsigned else "<i")[0]

    def parse(self):
        # 1. Vertices
        v_count = self.read_fmt("<i")[0]
        pos = np.empty((v_count, 3), dtype=np.float32)
        nrm = np.empty((v_count, 3), dtype=np.float32)
        uv = np.empty((v_count, 2), dtype=np.float32)
        b_idx = np.full((v_count, 4), -1, dtype=np.int32)
        b_w = np.zeros((v_count, 4), dtype=np.float32)

        b_fmt = {1: "<b", 2: "<h", 4: "<i"}[self.b_sz]
        for i in range(v_count):
            px, py, pz, nx, ny, nz, u, v = self.read_fmt("<8f")
            pos[i] = (px, py, pz)
            nrm[i] = (nx, ny, nz)
            uv[i] = (u, 1.0 - v)  # PMX V-top -> Blender/Unity V-bottom
            if self.add_uv:
                self.pos += 16 * self.add_uv
            wtype = self.read_fmt("<B")[0]
            if wtype == 0:  # BDEF1
                b0 = self.read_fmt(b_fmt)[0]
                b_idx[i, 0] = b0
                b_w[i, 0] = 1.0
            elif wtype == 1:  # BDEF2
                b0 = self.read_fmt(b_fmt)[0]
                b1 = self.read_fmt(b_fmt)[0]
                w0 = self.read_fmt("<f")[0]
                b_idx[i, 0], b_idx[i, 1] = b0, b1
                b_w[i, 0], b_w[i, 1] = w0, 1.0 - w0
            elif wtype == 2:  # BDEF4
                b0, b1, b2, b3 = (self.read_fmt(b_fmt)[0] for _ in range(4))
                w0, w1, w2, w3 = self.read_fmt("<4f")
                b_idx[i] = (b0, b1, b2, b3)
                b_w[i] = (w0, w1, w2, w3)
            elif wtype == 3:  # SDEF
                b0 = self.read_fmt(b_fmt)[0]
                b1 = self.read_fmt(b_fmt)[0]
                w0 = self.read_fmt("<f")[0]
                self.pos += 36  # C, R0, R1
                b_idx[i, 0], b_idx[i, 1] = b0, b1
                b_w[i, 0], b_w[i, 1] = w0, 1.0 - w0
            else:  # QDEF
                b0, b1, b2, b3 = (self.read_fmt(b_fmt)[0] for _ in range(4))
                w0, w1, w2, w3 = self.read_fmt("<4f")
                b_idx[i] = (b0, b1, b2, b3)
                b_w[i] = (w0, w1, w2, w3)
            self.pos += 4  # edge scale

        # 2. Faces (indices)
        f_idx_count = self.read_fmt("<i")[0]
        v_dtype = {1: np.uint8, 2: np.uint16, 4: np.uint32}[self.v_sz]
        faces = np.frombuffer(self.data, dtype=v_dtype, count=f_idx_count, offset=self.pos).reshape((-1, 3)).astype(np.int32)
        self.pos += f_idx_count * self.v_sz

        # 3. Textures
        t_count = self.read_fmt("<i")[0]
        textures = [self.read_text() for _ in range(t_count)]

        # 4. Materials
        m_count = self.read_fmt("<i")[0]
        materials = []
        for _ in range(m_count):
            m_jp = self.read_text()
            m_en = self.read_text()
            diffuse = self.read_fmt("<4f")
            self.pos += 16 + 12 + 1 + 16 + 4  # spec(12)+specpow(4)+amb(12)+flag(1)+edgecol(16)+edgesize(4)
            tex_idx = self.read_idx(self.t_sz, unsigned=False)
            self.read_idx(self.t_sz, unsigned=False)  # sph
            self.pos += 1  # sph mode
            toon_flag = self.read_fmt("<B")[0]
            if toon_flag == 0:
                self.read_idx(self.t_sz, unsigned=False)
            else:
                self.pos += 1
            self.read_text()  # memo
            face_vert_count = self.read_fmt("<i")[0]
            materials.append({
                "name_jp": m_jp,
                "name_en": m_en,
                "diffuse": diffuse,
                "tex": textures[tex_idx] if 0 <= tex_idx < len(textures) else "",
                "tri_count": face_vert_count // 3,
            })

        # 5. Bones
        b_count = self.read_fmt("<i")[0]
        bones = []
        for _ in range(b_count):
            bn_jp = self.read_text()
            bn_en = self.read_text()
            bpos = self.read_fmt("<3f")
            parent = self.read_idx(self.b_sz, unsigned=False)
            self.pos += 4  # layer
            flags = self.read_fmt("<H")[0]
            if flags & 0x0001:
                tail_idx = self.read_idx(self.b_sz, unsigned=False)
                tail_off = None
            else:
                tail_idx = -1
                tail_off = self.read_fmt("<3f")
            if (flags & 0x0100) or (flags & 0x0200):
                self.read_idx(self.b_sz, unsigned=False)
                self.pos += 4
            if flags & 0x0400:
                self.pos += 12
            if flags & 0x0800:
                self.pos += 24
            if flags & 0x2000:
                self.pos += 4
            if flags & 0x0020:  # IK
                self.read_idx(self.b_sz, unsigned=False)
                self.pos += 8
                ik_links = self.read_fmt("<i")[0]
                for _ in range(ik_links):
                    self.read_idx(self.b_sz, unsigned=False)
                    lim = self.read_fmt("<B")[0]
                    if lim:
                        self.pos += 24
            bones.append({
                "name_jp": bn_jp,
                "name_en": bn_en,
                "pos": bpos,
                "parent": parent,
                "tail_idx": tail_idx,
                "tail_off": tail_off,
            })

        return pos, nrm, uv, b_idx, b_w, faces, materials, bones

    def read_vertex_morph(self, name):
        entry_sizes = (
            self.mo_sz + 4, self.v_sz + 12, self.b_sz + 28,
            *([self.v_sz + 16] * 5), self.m_sz + 113, self.mo_sz + 4, self.r_sz + 25,
        )
        for _ in range(self.read_fmt("<i")[0]):
            self.read_text()  # Japanese name
            english = self.read_text()
            _, kind, count = self.read_fmt("<BBi")
            if english == name and kind == 1:
                return [(self.read_idx(self.v_sz, unsigned=True), self.read_fmt("<3f")) for _ in range(count)]
            self.pos += entry_sizes[kind] * count
        return []


# Standard PMX Japanese -> Unity Humanoid Bone Name Map
HUMANOID_MAP = {
    "センター": "Root",
    "グルーブ": "Root",
    "腰": "Hips",
    "下半身": "Hips",
    "上半身": "Spine",
    "上半身2": "Chest",
    "上半身3": "UpperChest",
    "首": "Neck",
    "頭": "Head",
    "左目": "LeftEye",
    "右目": "RightEye",
    "左肩": "LeftShoulder",
    "左腕": "LeftUpperArm",
    "左ひじ": "LeftLowerArm",
    "左手首": "LeftHand",
    "右肩": "RightShoulder",
    "右腕": "RightUpperArm",
    "右ひじ": "RightLowerArm",
    "右手首": "RightHand",
    "左足": "LeftUpperLeg",
    "左足D": "LeftUpperLeg",
    "左ひざ": "LeftLowerLeg",
    "左ひざD": "LeftLowerLeg",
    "左足首": "LeftFoot",
    "左足首D": "LeftFoot",
    "左つま先": "LeftToes",
    "左足先EX": "LeftToes",
    "右足": "RightUpperLeg",
    "右足D": "RightUpperLeg",
    "右ひざ": "RightLowerLeg",
    "右ひざD": "RightLowerLeg",
    "右足首": "RightFoot",
    "右足首D": "RightFoot",
    "右つま先": "RightToes",
    "右足先EX": "RightToes",
}
for side_jp, side_en in (("左", "Left"), ("右", "Right")):
    # Thumb uses ０/１/２; four fingers use １/２/３ (０ is palm metacarpal, NOT proximal!)
    HUMANOID_MAP[side_jp + "親指０"] = side_en + "ThumbProximal"
    HUMANOID_MAP[side_jp + "親指１"] = side_en + "ThumbIntermediate"
    HUMANOID_MAP[side_jp + "親指２"] = side_en + "ThumbDistal"
    for f_jp, f_en in (("人指", "Index"), ("中指", "Middle"), ("薬指", "Ring"), ("小指", "Little")):
        for j_jp, j_en in (("１", "Proximal"), ("２", "Intermediate"), ("３", "Distal")):
            HUMANOID_MAP[side_jp + f_jp + j_jp] = side_en + f_en + j_en


def resolve_humanoid_bone_indices(bones, skinned_vcounts):
    """Pick the best bone index for each Unity Humanoid role (preferring skinned deform bones like 左足D over dummy IK bones)."""
    candidates = {}
    for idx, bd in enumerate(bones):
        jp = bd["name_jp"]
        mapped = HUMANOID_MAP.get(jp)
        if not mapped and jp == "上半身1":
            mapped = "UpperChest"
        if mapped:
            candidates.setdefault(mapped, []).append(idx)

    chosen = {}
    for role, idxs in candidates.items():
        if role == "Hips":
            # Prefer '腰' when it parents both UpperBody & Legs; otherwise fallback to first candidate
            hips_pref = [i for i in idxs if bones[i]["name_jp"] == "腰"]
            chosen[hips_pref[0] if hips_pref else idxs[0]] = role
            continue
        if role == "Root":
            chosen[idxs[0]] = role
            continue
        # For limbs (e.g. 左足 vs 左足D), strongly prefer a bone with actual skinned vertices!
        best = max(idxs, key=lambda i: (1 if skinned_vcounts[i] > 0 else 0, 1 if bones[i]["name_jp"].endswith(("D", "EX")) else 0, -i))
        chosen[best] = role
    return chosen


def pmx_to_blender(v):
    # PMX: +X=Right (character left), +Y=Up, -Z=Front -> Blender: +X=Left, -Y=Front, +Z=Up
    return np.stack([v[:, 0], v[:, 2], v[:, 1]], axis=1)


def find_matching_map(pmx_dir: Path, tex_rel: str, suffixes):
    if not tex_rel:
        return None
    stem = Path(tex_rel.replace("\\", "/")).stem
    # Strip trailing _d / _da / _purple etc. to find base stem (e.g. c_MishtySSR0101_slg_cloth1)
    base = re.sub(r"(_da|_d|_purple|_diff|_albedo)$", "", stem, flags=re.IGNORECASE)
    textures = pmx_dir / "Textures"
    for search_dir in (textures / "normalmap", pmx_dir / "normalmap", textures, pmx_dir):
        if not search_dir.exists():
            continue
        for f in search_dir.iterdir():
            if not f.is_file():
                continue
            fl = f.name.lower()
            for suf in suffixes:
                if fl.startswith(base.lower() + suf.lower()):
                    return f
    return None


def classify_material_suffix(m_name: str, tex_name: str) -> str:
    s = (m_name + " " + tex_name).lower()
    if any(k in s for k in ("eyeblend", "eyeglow", "eyehighlight", "glass", "transparent")):
        return "Transparent"
    if any(k in s for k in ("lash", "brow", "睫", "眉")):
        return "Lash"
    if any(k in s for k in ("eye", "瞳", "目")):
        return "Eye"
    if any(k in s for k in ("face", "head", "脸", "顔")):
        return "Face"
    if any(k in s for k in ("hair", "发", "髪")):
        return "Hair"
    if any(k in s for k in ("body_d", "skin", "肌")):
        return "Skin"
    if any(k in s for k in ("sock", "stocking", "丝袜")):
        return "Stockings"
    return "Cloth"


def resolve_tex_path(pmx_dir: Path, tex_rel: str):
    if not tex_rel:
        return None
    rel_clean = tex_rel.replace("\\", "/")
    src = pmx_dir / rel_clean
    if src.exists() and src.is_file():
        return src
    cands = list(pmx_dir.rglob(Path(rel_clean).name))
    return cands[0] if cands else None


def split_lilymain_down(me, uv_layer_idx: int = 0):
    """Split LilyMain_Down (T_R2T1LiliMd10011Down_D_noalpha.png) seamlessly into Skin, WhiteStockings, and Boots/Shorts.

    CRITICAL: Both legs (u >= 0.495, v <= 0.44, z < 0.86) are continuous gradient-denier sheer white silk stockings
    (from sheer upper thigh -> embroidered white lily lace -> opaque white calf). NEVER split them mid-thigh across
    diagonal triangles — keep the entire leg island on LilyMain_Stockings so the artist's gradient stays 100% seamless!
    """
    import bmesh
    src_idx = next((i for i, m in enumerate(me.materials) if m and m.name == "LilyMain_Down"), -1)
    if src_idx < 0:
        return
    skin_idx = prep.ensure_material(me, "LilyMain_Skin")
    stock_idx = prep.ensure_material(me, "LilyMain_Stockings")

    bm = bmesh.new()
    bm.from_mesh(me)
    bm.faces.ensure_lookup_table()
    uv_layer = bm.loops.layers.uv[uv_layer_idx]

    skin_count = 0
    stock_count = 0
    for f in bm.faces:
        if f.material_index != src_idx:
            continue
        us = [l[uv_layer].uv.x for l in f.loops]
        vs = [l[uv_layer].uv.y for l in f.loops]
        u_avg = sum(us) / len(us)
        v_avg = sum(vs) / len(vs)
        z_avg = sum(v.co.z for v in f.verts) / len(f.verts)

        # 1) Full seamless sheer-to-white gradient stockings on BOTH legs (u >= 0.495, v <= 0.438, z < 0.88)
        #    plus sheer floral-lace fingerless arm sleeves (u <= 0.325, v <= 0.555, z > 0.90)
        if (u_avg >= 0.495 and v_avg <= 0.438 and z_avg < 0.88) or \
           (u_avg <= 0.325 and v_avg <= 0.555 and z_avg > 0.90):
            f.material_index = stock_idx
            stock_count += 1
        # 2) Bare warm skin: hands/wrists/chest/neck (u <= 0.565, v >= 0.60) & upper arms/shoulders (0.32..0.505, v <= 0.42, z > 1.05)
        elif (u_avg <= 0.565 and v_avg >= 0.60) or \
             (0.32 <= u_avg <= 0.505 and v_avg <= 0.42 and z_avg > 1.05):
            f.material_index = skin_idx
            skin_count += 1

    bm.to_mesh(me)
    bm.free()
    me.update()
    print(f"  Split LilyMain_Down -> LilyMain_Skin: {skin_count} polys, LilyMain_Stockings (seamless full leg + lace sleeve): {stock_count} polys", flush=True)


LILYMAIN_SKIP_MATS = {"eye hi2", "heng", "MI_Bangs1+", "MI_Hair1+", "emo1", "Cheek", "emo43", "emo目"}


def lilymain_material_spec(m_jp: str, tex_rel: str):
    """Map raw LilyMain PMX materials into clean DanbaidongRP slots with native WuWa HairSpec textures."""
    if m_jp in ("bai", "eye", "hi"):
        return "LilyMain_Eye", tex_rel, None
    if m_jp in ("teeth", "舌头", "bai2", "face"):
        return "LilyMain_Face", tex_rel, None
    if m_jp in ("眉口", "睫毛"):
        return "LilyMain_Lash", tex_rel, None
    if m_jp == "辫子花":
        return "LilyMain_BraidFlower", tex_rel, None
    if m_jp in ("MI_Cloth1", "新規", "袖子", "袖子内"):
        return "LilyMain_Cloth", tex_rel, None
    if m_jp == "MI_Down1":
        return "LilyMain_Down", tex_rel, None
    if m_jp in ("MI_Up1", "头花上", "头花"):
        return "LilyMain_Up", tex_rel, None
    if m_jp == "金属":
        return "LilyMain_Metal", tex_rel, None
    if m_jp == "MI_Bangs1":
        return "LilyMain_HairBangs", tex_rel, "AONMPB/T_R2T1LiliMd10011Bangs_Hi.png"
    if m_jp == "MI_Hair1":
        return "LilyMain_HairBack", tex_rel, "AONMPB/T_R2T1LiliMd10011Hair_Hi.png"
    if m_jp == "MI_jinshu1":
        return "LilyMain_VialMetal", tex_rel, None
    if m_jp in ("MI_yeti02", "MI_yeti03"):
        return "LilyMain_Liquid", tex_rel, None
    if m_jp == "MI_boli1":
        return "LilyMain_Glass", tex_rel, None
    if m_jp == "MI_Alpha1":
        return "LilyMain_Veil", tex_rel, None
    return f"LilyMain_{classify_material_suffix(m_jp, tex_rel)}", tex_rel, None


SUOMI_MATERIALS = {
    "Face": "Face", "Mouth": "Face", "Teeth": "Face", "Tongue": "Face",
    "EyeWhite": "EyeWhite", "Eyes": "Eye",
    "EyeLid": "Lash", "Brows": "Lash", "Lashes": "Lash",
    "Eyes+": "Transparent_EyesPlus", "EyeShadow": "Transparent_EyeShadow",
    "BodySkin": "Skin", "Cloth1A": "Cloth1", "Cloth1B": "Cloth1",
    "Cloth2(metalic)": "Metal_Cloth2", "Lanterns": "Cloth_Lanterns",
    "Socks": "Stockings", "Fur": "Cloth_Fur", "Hair": "Hair",
}


def suomi_eye_blend_mask(triangle_uvs, width, height):
    """Mark the overlay's UV islands with a two-texel margin for filtering."""
    covered = np.zeros((height, width), dtype=bool)
    for triangle in triangle_uvs * (width, height):
        edge_u, edge_v = triangle[1:] - triangle[0]
        area = edge_u[0] * edge_v[1] - edge_u[1] * edge_v[0]
        if abs(area) < 1e-7:
            continue
        x_min, y_min = np.maximum(np.floor(triangle.min(axis=0)).astype(int), 0)
        x_max, y_max = np.minimum(np.ceil(triangle.max(axis=0)).astype(int), (width, height))
        y, x = np.ogrid[y_min:y_max, x_min:x_max]
        x = x + 0.5 - triangle[0, 0]
        y = y + 0.5 - triangle[0, 1]
        u = (x * edge_v[1] - y * edge_v[0]) / area
        v = (edge_u[0] * y - edge_u[1] * x) / area
        covered[y_min:y_max, x_min:x_max] |= (u >= 0) & (v >= 0) & (u + v <= 1)

    padded = np.pad(covered, 2)
    for y in range(5):
        for x in range(5):
            covered |= padded[y:y + height, x:x + width]
    return covered


def bake_suomi_eye_blend(source_path, output_path, triangle_uvs, *, shadow):
    source = bpy.data.images.load(str(source_path), check_existing=False)
    try:
        source.colorspace_settings.name = "Non-Color"
        source.alpha_mode = "CHANNEL_PACKED"
        width, height = source.size
        pixels = np.empty(width * height * 4, dtype=np.float32)
        source.pixels.foreach_get(pixels)
    finally:
        bpy.data.images.remove(source)

    pixels = pixels.reshape((height, width, 4))
    covered = suomi_eye_blend_mask(triangle_uvs, width, height)
    rgb = pixels[:, :, :3]
    alpha = pixels[:, :, 3:4] * covered[:, :, None]
    # EyeBlend reads RGB directly, so the unlit atlas regions need blend-neutral RGB.
    if shadow:
        rgb[:] = 1.0 - (1.0 - rgb) * (alpha * 0.45)
    else:
        rgb *= alpha
    pixels[:, :, 3] = 1.0

    baked = bpy.data.images.new("SuomiEyeBlend", width=width, height=height, alpha=True)
    try:
        baked.colorspace_settings.name = "Non-Color"
        baked.pixels.foreach_set(pixels.ravel())
        baked.filepath_raw = str(output_path.resolve())
        baked.file_format = "PNG"
        baked.save()
    finally:
        bpy.data.images.remove(baked)


def suomi_spring_prefix(name):
    if re.match(r"Hair[A-I]\d", name):
        return "SpringHair_"
    if re.match(r"Skirt_[2-6]_\d+$", name):
        return "SpringCloth_"
    if re.search(r"HairBand|Tie[A-Z]\d|Ribbon", name, re.IGNORECASE):
        return "SpringCloth_Ribbon_"
    return "Bone_"


def suomi_stocking_slot(texture_path, triangle_uvs):
    image = bpy.data.images.load(str(texture_path), check_existing=False)
    try:
        width, height = image.size
        pixels = np.empty(width * height * 4, dtype=np.float32)
        image.pixels.foreach_get(pixels)
        pixels = pixels.reshape((height, width, 4))
        xy = triangle_uvs.mean(axis=1) * (width, height)
        xy = np.clip(xy.astype(np.int32), (0, 0), (width - 1, height - 1))
        luma = pixels[xy[:, 1], xy[:, 0], :3] @ (0.2126, 0.7152, 0.0722)
        return "WhiteStockings" if np.median(luma) > 0.58 else "Stockings"
    finally:
        bpy.data.images.remove(image)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("input_pmx")
    parser.add_argument("output_dir")
    parser.add_argument("--actor")
    parser.add_argument("--profile", default="")
    parser.add_argument("--target_height", type=float, default=1.64)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])

    pmx_path = Path(args.input_pmx)
    pmx_dir = pmx_path.parent
    out_dir = Path(args.output_dir)
    out_dir.mkdir(parents=True, exist_ok=True)
    profile = args.profile.lower()
    actor = args.actor or ("Suomi" if profile == "suomi" else "Mishty")

    print(f"[PMX->Danbaidong] Parsing {pmx_path.name} (actor={actor}, profile={profile or 'generic'})...", flush=True)
    reader = PmxReader(pmx_path.read_bytes())
    pos, nrm, uv, b_idx, b_w, faces, materials, bones = reader.parse()
    blink = reader.read_vertex_morph("Blink") if profile == "suomi" else []
    original_vertex_count = len(pos)
    print(f"  Loaded {len(pos)} verts, {len(faces)} tris, {len(materials)} mats, {len(bones)} bones", flush=True)

    # Filter skipped duplicate/overlay PMX materials (e.g. LilyMain MMD additive hair gloss shells & emoji cards)
    kept_face_chunks = []
    kept_mat_records = []
    tri_cursor = 0
    for md in materials:
        tri_end = min(len(faces), tri_cursor + md["tri_count"])
        if ((profile == "lilymain" and md["name_jp"] in LILYMAIN_SKIP_MATS) or
                (profile == "suomi" and md["name_jp"] in {"Emotions1", "Emotions2"})):
            print(f"  Skipping MMD overlay/duplicate material: {md['name_jp']} ({md['tri_count']} tris)", flush=True)
            tri_cursor = tri_end
            continue
        chunk = faces[tri_cursor:tri_end]
        if len(chunk) > 0:
            kept_face_chunks.append(chunk)
            kept_mat_records.append((md, len(chunk)))
        tri_cursor = tri_end

    if profile in ("lilymain", "suomi"):
        faces_kept = np.concatenate(kept_face_chunks, axis=0)
        used_verts, inv_verts = np.unique(faces_kept.ravel(), return_inverse=True)
        pos = pos[used_verts]
        nrm = nrm[used_verts]
        uv = uv[used_verts]
        b_idx = b_idx[used_verts]
        b_w = b_w[used_verts]
        faces = inv_verts.reshape((-1, 3)).astype(np.int32)
        print(f"  Compacted mesh after filtering: {len(pos)} verts, {len(faces)} tris", flush=True)

    # Compute per-bone skinned vertex counts so we prefer skinned deform bones (e.g. 左足D) over dummy IK bones
    skinned_vcounts = np.zeros(len(bones), dtype=np.int32)
    for k in range(4):
        mask = (b_idx[:, k] >= 0) & (b_w[:, k] > 1e-4)
        np.add.at(skinned_vcounts, b_idx[mask, k], 1)

    # Convert to Blender coordinate frame and normalize height to target_height
    bpos = pmx_to_blender(pos)
    bnrm = pmx_to_blender(nrm)
    z_min, z_max = float(bpos[:, 2].min()), float(bpos[:, 2].max())
    scale = args.target_height / max(z_max - z_min, 1e-4)
    bpos = (bpos - np.array([0.0, 0.0, z_min], dtype=np.float32)) * scale

    # Flip triangle winding because Z/Y axis swap reverses handedness
    faces_bl = faces[:, [0, 2, 1]]

    bpy.ops.wm.read_factory_settings(use_empty=True)

    # Create Armature with clean Unity Humanoid + SpringHair_/SpringCloth_ bone naming
    arm_data = bpy.data.armatures.new(f"{actor}Skeleton")
    arm_obj = bpy.data.objects.new("Skeleton", arm_data)
    bpy.context.collection.objects.link(arm_obj)
    bpy.context.view_layer.objects.active = arm_obj
    bpy.ops.object.mode_set(mode="EDIT")

    humanoid_by_idx = resolve_humanoid_bone_indices(bones, skinned_vcounts)

    # Precompute ancestor chain & subtree skinning so we NEVER break spring chains mid-way on 0-vert helper joints
    # and can freeze tight upper-anchor rings on ultra-deep MMD cloth grids (LilyMain 12..24-bone skirts/sleeves/veils).
    children_map = {i: [] for i in range(len(bones))}
    for i, bd in enumerate(bones):
        pidx = bd["parent"]
        if 0 <= pidx < len(bones) and pidx != i:
            children_map[pidx].append(i)

    subtree_verts = [0] * len(bones)
    def calc_subtree_verts(u):
        tot = int(skinned_vcounts[u])
        for c in children_map[u]:
            tot += calc_subtree_verts(c)
        subtree_verts[u] = tot
        return tot
    for i, bd in enumerate(bones):
        if not (0 <= bd["parent"] < len(bones)):
            calc_subtree_verts(i)

    # Depth from nearest humanoid / structural ancestor
    chain_depth = [0] * len(bones)
    chain_root_jp = [""] * len(bones)
    for i in range(len(bones)):
        cur = i
        d = 0
        root_name = bones[i]["name_jp"]
        seen = set()
        while 0 <= cur < len(bones) and cur not in seen:
            seen.add(cur)
            p = bones[cur]["parent"]
            if p < 0 or p >= len(bones) or p in humanoid_by_idx:
                root_name = bones[cur]["name_jp"]
                break
            cur = p
            d += 1
        chain_depth[i] = d
        chain_root_jp[i] = root_name

    used_names = {}
    bone_final_names = []
    edit_bones = []
    for idx, bd in enumerate(bones):
        raw_jp = bd["name_jp"]
        mapped = humanoid_by_idx.get(idx)
        if mapped and mapped not in used_names:
            name = mapped
        else:
            nl = (raw_jp + " " + bd["name_en"]).lower()
            rjp = chain_root_jp[idx]
            d = chain_depth[idx]
            is_facial = "facial" in nl or "eye" in nl or "brow" in nl or "目" in raw_jp or "眉" in raw_jp or "舌" in raw_jp
            if is_facial or subtree_verts[idx] == 0:
                prefix = "Bone_"
            elif profile == "lilymain":
                # Production AAA layering for LilyMain's dense MMD cloth grid:
                # freeze tight waist/upper-arm/crown anchor rings to rigid Bone_, simulate ONLY flowing lower drapes!
                if "bone_hair" in rjp.lower() or "bone_hair" in nl:
                    prefix = "SpringHair_"
                elif rjp.startswith("スカート"):
                    prefix = "SpringCloth_Skirt_" if d >= 2 else "Bone_"
                elif rjp.startswith(("左袖AA", "右袖AA")):
                    prefix = "SpringCloth_Sleeve_" if d >= 6 else "Bone_"
                elif "头纱" in rjp or "头纱" in raw_jp:
                    prefix = "SpringCloth_Veil_" if d >= 4 else "Bone_"
                elif rjp == "Bone_Piao061_M":
                    prefix = "SpringCloth_Ribbon_" if d >= 1 else "Bone_"
                else:
                    prefix = "Bone_"
            elif profile == "suomi":
                prefix = suomi_spring_prefix(raw_jp)
            elif any(k in nl for k in ("hair", "髪", "发", "耳", "ahoge", "bang")):
                prefix = "SpringHair_"
            elif any(k in nl for k in ("skirt", "coat", "cloth", "ribbon", "tie", "sleeve", "裙", "衣", "带", "袖", "スカート", "头纱", "piao")):
                prefix = "SpringCloth_"
            else:
                prefix = "Bone_"
            source_name = bd["name_en"] or (raw_jp if profile == "suomi" and raw_jp.isascii() else f"B{idx}")
            clean = re.sub(r"[^A-Za-z0-9_]", "_", source_name)
            name = f"{prefix}{clean}_{idx}"
        used_names[name] = idx
        bone_final_names.append(name)

        eb = arm_data.edit_bones.new(name)
        p = np.array(bd["pos"], dtype=np.float32)
        head = Vector((p[0] * scale, p[2] * scale, (p[1] - z_min) * scale))
        eb.head = head
        eb.tail = head + Vector((0.0, 0.0, 0.04))
        edit_bones.append(eb)

    for idx, bd in enumerate(bones):
        eb = edit_bones[idx]
        pidx = bd["parent"]
        if 0 <= pidx < len(edit_bones) and pidx != idx:
            eb.parent = edit_bones[pidx]
        tidx = bd["tail_idx"]
        if 0 <= tidx < len(edit_bones) and (edit_bones[tidx].head - eb.head).length > 1e-4:
            eb.tail = edit_bones[tidx].head
        elif bd["tail_off"] is not None:
            off = Vector((bd["tail_off"][0] * scale, bd["tail_off"][2] * scale, bd["tail_off"][1] * scale))
            if off.length > 1e-4:
                eb.tail = eb.head + off
    if profile == "suomi":
        for idx, eb in enumerate(edit_bones):
            if not eb.name.startswith(("SpringHair_", "SpringCloth_")) or children_map[idx]:
                continue
            # The runtime solver needs a child transform for a weighted terminal segment.
            direction = eb.head - eb.parent.head if eb.parent else eb.tail - eb.head
            if direction.length < 1e-4:
                direction = Vector((0.0, 0.0, -0.02))
            tip = arm_data.edit_bones.new(eb.name + "_End")
            tip.parent = eb
            tip.head = eb.head + direction
            tip.tail = tip.head + direction
            tip.use_deform = False
    bpy.ops.object.mode_set(mode="OBJECT")

    # Create Mesh
    me = bpy.data.meshes.new(f"{actor}Body")
    me.from_pydata(bpos.tolist(), [], faces_bl.tolist())
    me.update()

    # Set UV0
    uv_layer = me.uv_layers.new(name="UV0")
    loop_vids = np.empty(len(me.loops), dtype=np.int32)
    me.loops.foreach_get("vertex_index", loop_vids)
    uv_layer.data.foreach_set("uv", uv[loop_vids].ravel())

    # Assign Materials & copy textures (Diffuse + Native Normal + Native RMO + Native HairSpec!)
    mat_groups = {}
    poly_mat_indices = np.zeros(len(me.polygons), dtype=np.int32)
    tri_cursor = 0
    for md, tri_count in kept_mat_records:
        tri_end = min(len(me.polygons), tri_cursor + tri_count)
        tex_rel = md["tex"].replace("\\", "/")
        if profile == "lilymain":
            mat_name, use_tex_rel, explicit_hair_spec = lilymain_material_spec(md["name_jp"], tex_rel)
            key = mat_name
        elif profile == "suomi":
            suffix = SUOMI_MATERIALS[md["name_jp"]]
            if suffix == "Stockings":
                suffix = suomi_stocking_slot(resolve_tex_path(pmx_dir, tex_rel), uv[faces[tri_cursor:tri_end]])
            mat_name = f"{actor}_{suffix}"
            key = mat_name
            use_tex_rel = tex_rel
            explicit_hair_spec = None
        else:
            role_tag = classify_material_suffix(md["name_jp"] + "_" + md["name_en"], tex_rel)
            key = (tex_rel.lower(), role_tag)
            mat_name = None
            use_tex_rel = tex_rel
            explicit_hair_spec = None

        if key not in mat_groups:
            slot_idx = len(mat_groups)
            if mat_name is None:
                mat_name = f"{actor}_{role_tag}_{slot_idx:02d}"
            mat_groups[key] = (slot_idx, mat_name)
            bmat = bpy.data.materials.new(mat_name)
            me.materials.append(bmat)

            src_tex = resolve_tex_path(pmx_dir, use_tex_rel)
            if profile == "suomi" and suffix in ("Transparent_EyesPlus", "Transparent_EyeShadow"):
                if not src_tex:
                    raise FileNotFoundError(f"Missing Suomi eye blend atlas: {use_tex_rel}")
                bake_suomi_eye_blend(
                    src_tex, out_dir / f"{mat_name}.png", uv[faces[tri_cursor:tri_end]],
                    shadow=suffix == "Transparent_EyeShadow",
                )
            elif src_tex:
                shutil.copyfile(src_tex, out_dir / f"{mat_name}.png")
                norm_src = find_matching_map(pmx_dir, use_tex_rel, ["_n.", "_normal."])
                if norm_src:
                    shutil.copyfile(norm_src, out_dir / f"{mat_name}_Normal.png")
                rmo_src = find_matching_map(pmx_dir, use_tex_rel, ["_rmo"])
                if rmo_src:
                    shutil.copyfile(rmo_src, out_dir / f"{mat_name}_RMO.png")
                if explicit_hair_spec:
                    spc_src = resolve_tex_path(pmx_dir, explicit_hair_spec)
                    if spc_src:
                        shutil.copyfile(spc_src, out_dir / f"{mat_name}_HairSpec.png")
                elif prep.default_role(mat_name) == "hair":
                    spc_src = find_matching_map(pmx_dir, use_tex_rel, ["_spc", "_spec", "_hi."])
                    if spc_src:
                        shutil.copyfile(spc_src, out_dir / f"{mat_name}_HairSpec.png")
        slot_idx = mat_groups[key][0]
        poly_mat_indices[tri_cursor:tri_end] = slot_idx
        tri_cursor = tri_end

    me.polygons.foreach_set("material_index", poly_mat_indices)
    me.polygons.foreach_set("use_smooth", np.ones(len(me.polygons), dtype=bool))

    # Apply imported PMX custom normals cleanly
    loop_nrm = bnrm[loop_vids]
    ln = np.linalg.norm(loop_nrm, axis=1, keepdims=True)
    loop_nrm = np.where(ln > 1e-6, loop_nrm / np.maximum(ln, 1e-6), np.array([0.0, 0.0, 1.0], dtype=np.float32))
    me.normals_split_custom_set(loop_nrm.tolist())

    # Optional profile-specific sub-region split (e.g. LilyMain Skin / WhiteStockings / Boots)
    if profile == "lilymain":
        split_lilymain_down(me, uv_layer_idx=0)
        veil_slot = me.materials.find("LilyMain_Veil")
        if veil_slot >= 0:
            veil_vertices = {
                index for poly in me.polygons if poly.material_index == veil_slot
                for index in poly.vertices
            }
            for index in veil_vertices:
                co = me.vertices[index].co
                radius = math.hypot(co.x, co.y)
                if co.z < 1.07 and radius > 0.05:
                    # Give the outer veil clearance from the skirt below it.
                    radial_scale = 1.0 + 0.0045 / radius
                    co.x *= radial_scale
                    co.y *= radial_scale
            me.update()

        # Share LilyMain_Down.png diffuse for split sub-materials
        down_tex = out_dir / "LilyMain_Down.png"
        if down_tex.exists():
            shutil.copyfile(down_tex, out_dir / "LilyMain_Skin.png")
            shutil.copyfile(down_tex, out_dir / "LilyMain_Stockings.png")

    mesh_obj = bpy.data.objects.new(f"{actor}Body", me)
    bpy.context.collection.objects.link(mesh_obj)
    mesh_obj.parent = arm_obj
    mod = mesh_obj.modifiers.new("Armature", "ARMATURE")
    mod.object = arm_obj

    # Assign skin weights
    vgroups = [mesh_obj.vertex_groups.new(name=bn) for bn in bone_final_names]
    for vi in range(len(pos)):
        ws = b_w[vi]
        ids = b_idx[vi]
        total = float(sum(ws[k] for k in range(4) if ids[k] >= 0 and ws[k] > 1e-4))
        if total <= 1e-5:
            continue
        for k in range(4):
            bi = int(ids[k])
            if 0 <= bi < len(vgroups) and ws[k] > 1e-4:
                vgroups[bi].add([vi], float(ws[k]) / total, "REPLACE")

    if blink:
        mesh_obj.shape_key_add(name="Basis")
        key = mesh_obj.shape_key_add(name="ShowcaseBlink")
        compact_indices = np.full(original_vertex_count, -1, dtype=np.int32)
        compact_indices[used_verts] = np.arange(len(used_verts))
        moved = 0
        for original, (dx, dy, dz) in blink:
            index = int(compact_indices[original])
            if index < 0:
                continue
            key.data[index].co += Vector((dx, dz, dy)) * scale
            moved += 1
        print(f"  Exporting ShowcaseBlink ({moved}/{len(blink)} PMX vertices)", flush=True)

    # Keep the named antenna group and its rest socket on the raw Suomi rig.
    # Standalone prep uses them to fit the antenna before baking normals and UVs.
    if profile != "suomi":
        role_by_slot = {i: prep.default_role(m.name) for i, m in enumerate(me.materials)}
        if profile == "lilymain":
            for i, m in enumerate(me.materials):
                if m.name in ("LilyMain_Liquid", "LilyMain_Glass", "LilyMain_Veil"):
                    role_by_slot[i] = "transparent"
                elif m.name in ("LilyMain_Metal", "LilyMain_VialMetal"):
                    role_by_slot[i] = "metal"
        print(f"  Material roles: {[(me.materials[i].name, role_by_slot[i]) for i in range(len(me.materials))]}", flush=True)
        uv0_hair_spec_slots = [
            i for i, m in enumerate(me.materials)
            if m and role_by_slot.get(i) == "hair" and (out_dir / f"{m.name}_HairSpec.png").exists()
        ]
        if uv0_hair_spec_slots:
            print(f"  Using native UV0 HairSpec for slots: {[me.materials[i].name for i in uv0_hair_spec_slots]}", flush=True)
        bounds = prep.compute_face_and_head_bounds(me, role_by_slot)
        prep.write_uvs_for_danbaidong(me, role_by_slot, bounds, uv0_hair_spec_slots=uv0_hair_spec_slots)
        prep.blend_stylized_normals(me, role_by_slot, bounds, hair_blend=0.30, face_blend=0.28, eye_blend=0.88)
        prep.bake_vertex_color_smooth_normals(me, role_by_slot)
        prep.generate_sculpted_face_sdf(out_dir / f"{actor}FaceSDF.png", size=512)
        prep.write_face_anchor(bounds, out_dir / f"{actor}Face.txt")

    out_fbx = out_dir / f"{actor}.fbx"
    bpy.ops.object.select_all(action="DESELECT")
    arm_obj.select_set(True)
    mesh_obj.select_set(True)
    bpy.context.view_layer.objects.active = arm_obj
    bpy.ops.export_scene.fbx(
        filepath=str(out_fbx),
        use_selection=True,
        use_mesh_modifiers=False,
        bake_anim=False,
        add_leaf_bones=False,
        axis_forward="-Z",
        axis_up="Y",
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        path_mode="STRIP",
        mesh_smooth_type="FACE",
        use_custom_props=False,
        colors_type="LINEAR",
    )
    print(f"[PMX->Danbaidong] Done! Exported {out_fbx}!", flush=True)


if __name__ == "__main__":
    main()
