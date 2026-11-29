"""
Graceful Anime RPG Humanoid Showcase Animations Generator (Blender 4.x / 5.x).
Usage:
  blender -b --python anime_showcase_motions.py -- <donor_rig.fbx> <output_motions.fbx>

Combines genuine Bandai Namco Research studio motion capture BVH clips with stylized
anime breathing/figurine idles and anatomical palm-inward finger articulation:
  - AnimeIdle        : 6.0s living breathing anime RPG idle with organic gaze & contrapposto
  - AnimeWalk        : Real Bandai Namco studio mocap (`walk_feminine`), seamlessly looped in-place
  - AnimeRun         : Real Bandai Namco studio mocap (`run_feminine`), seamlessly looped in-place
  - AnimeWalkNeutral : Real Bandai Namco studio mocap (`walk_normal`), seamlessly looped for Rover
  - AnimeRunNeutral  : Real Bandai Namco studio mocap (`run_normal`), seamlessly looped for Rover
  - AnimePose        : Soft anime figurine showcase pose with gentle breathing contrapposto
"""
import math
import sys
from pathlib import Path

import bpy
from mathutils import Matrix, Quaternion, Vector


MOCAP_DIR = Path(__file__).resolve().parent.parent / "MotionCapture" / "BandaiNamco"

BVH_JOINTS = (
    "Hips", "Spine", "Chest", "Neck", "Head",
    "Shoulder_L", "UpperArm_L", "LowerArm_L", "Hand_L",
    "Shoulder_R", "UpperArm_R", "LowerArm_R", "Hand_R",
    "UpperLeg_L", "LowerLeg_L", "Foot_L", "Toes_L",
    "UpperLeg_R", "LowerLeg_R", "Foot_R", "Toes_R",
)


def _ortho_basis(primary, secondary_hint):
    """Build a right-handed 3x3 orthonormal basis with columns [primary, perp_y, perp_z]."""
    x = primary.normalized()
    z = x.cross(secondary_hint)
    if z.length < 1e-5:
        alt = Vector((0.0, 0.0, 1.0)) if abs(x.z) < 0.9 else Vector((1.0, 0.0, 0.0))
        z = x.cross(alt)
    z.normalize()
    y = z.cross(x).normalized()
    return Matrix((x, y, z)).transposed()


def _torso_basis(up_vec, left_hint):
    """Canonical AnimeCS torso basis: +X = Left, +Y = Back (-Front), +Z = Up (Identity at rest)."""
    z = up_vec.normalized()
    y = z.cross(left_hint)
    if y.length < 1e-5:
        y = Vector((0.0, 1.0, 0.0))
    else:
        y.normalize()
    x = y.cross(z).normalized()
    return Matrix((x, y, z)).transposed()


def _set_bone(rig, rest, heads, rotations, shift, name, world=None, target=None, tip=None, frame=None):
    if name not in rest:
        return
    b = rest[name]
    p = rig.pose.bones[name]
    parent = rotations[b.parent.name] if b.parent and b.parent.name in rotations else Quaternion()
    original = b.matrix_local.to_quaternion()

    if b.parent is None or b.parent.name not in heads:
        h = b.head_local + shift
    else:
        h = heads[b.parent.name] + rotations[b.parent.name] @ (b.head_local - b.parent.head_local)

    if target is not None:
        ray = (rest[tip].head_local if tip and tip in rest else b.tail_local) - b.head_local
        if ray.length > 1e-6 and (target - h).length > 1e-6:
            world = ray.rotation_difference(target - h)
    if world is None:
        world = parent

    local = original.inverted() @ parent.inverted() @ world @ original
    if p.rotation_quaternion.dot(local) < 0:
        local.negate()
    p.rotation_mode = "QUATERNION"
    p.rotation_quaternion = local
    if b.parent is None:
        p.location = original.inverted() @ shift
    heads[name] = h
    rotations[name] = world

    if frame is not None:
        p.keyframe_insert(data_path="rotation_quaternion", frame=frame, group=name)
        if b.parent is None:
            p.keyframe_insert(data_path="location", frame=frame, group=name)


def _two_bone(rig, rest, heads, rotations, shift, a, b, c, goal, hint, frame=None):
    if a not in rest or b not in rest or c not in rest:
        return
    start = heads[rest[a].parent.name] + rotations[rest[a].parent.name] @ (rest[a].head_local - rest[a].parent.head_local)
    line = goal - start
    if line.length < 1e-5:
        return
    axis = line.normalized()
    la = (rest[b].head_local - rest[a].head_local).length
    lb = (rest[c].head_local - rest[b].head_local).length
    d = min(la + lb - 0.002, max(abs(la - lb) + 0.002, line.length))
    along = (la * la - lb * lb + d * d) / (2.0 * d)
    bend = hint - axis * hint.dot(axis)
    if bend.length < 1e-5:
        bend = Vector((0.0, -1.0, 0.0))
    else:
        bend.normalize()
    elbow = start + axis * along + bend * math.sqrt(max(0.0, la * la - along * along))
    _set_bone(rig, rest, heads, rotations, shift, a, target=elbow, tip=b, frame=frame)
    _set_bone(rig, rest, heads, rotations, shift, b, target=start + axis * d, tip=c, frame=frame)


def _pose_fingers(rig, rest, heads, rotations, shift, side, hand_rot, curl_base, frame, spread=0.04):
    # True anatomical palm-inward anime RPG hand silhouette:
    # In rest A-pose, +Y (Left) / -Y (Right) is the exact flexion hinge axis that curls fingers cleanly into the palm!
    sign = 1.0 if side == "Left" else -1.0
    flex_axis = (hand_rot @ Vector((0.0, sign, 0.0))).normalized()
    splay_axis = (hand_rot @ Vector((-sign * 0.59, 0.0, -0.81))).normalized()
    thumb_axis = (hand_rot @ Vector((-sign * 0.45, 0.35, 0.82))).normalized()
    finger_specs = (
        ("Thumb",  0.38,  0.00),
        ("Index",  0.62,  1.00),
        ("Middle", 0.88,  0.20),
        ("Ring",   1.18, -0.45),
        ("Little", 1.42, -1.05),
    )
    for finger, f_scale, splay_w in finger_specs:
        cum_rot = hand_rot
        for j, joint in enumerate(("Proximal", "Intermediate", "Distal")):
            name = side + finger + joint
            if name in rest:
                joint_mul = 0.85 if j == 0 else 1.15 if j == 1 else 0.78
                angle = curl_base * f_scale * joint_mul
                axis = thumb_axis if finger == "Thumb" else flex_axis
                delta = Quaternion(axis, angle)
                if j == 0 and finger != "Thumb" and abs(spread) > 1e-4:
                    delta = Quaternion(splay_axis, spread * splay_w) @ delta
                cum_rot = delta @ cum_rot
                _set_bone(rig, rest, heads, rotations, shift, name, cum_rot, frame=frame)


def _sample_bvh_world_frames(bvh_path):
    """Import a Bandai Namco BVH temporarily, sample world joint positions + head rotation per frame, then clean up."""
    before = set(bpy.data.objects)
    before_acts = set(bpy.data.actions)
    bpy.ops.import_anim.bvh(filepath=str(bvh_path), global_scale=0.01)
    new_objs = [o for o in bpy.data.objects if o not in before]
    arm = next(o for o in new_objs if o.type == "ARMATURE")
    act = arm.animation_data.action
    f_start, f_end = int(round(act.frame_range[0])), int(round(act.frame_range[1]))
    sc = bpy.context.scene

    samples = []
    for f in range(f_start, f_end + 1):
        sc.frame_set(f)
        mw = arm.matrix_world
        pts = {}
        for jn in BVH_JOINTS:
            if jn in arm.pose.bones:
                pts[jn] = (mw @ arm.pose.bones[jn].head).copy()
        head_mat = (mw.to_3x3() @ arm.pose.bones["Head"].matrix.to_3x3()).normalized()
        samples.append((pts, head_mat))

    for obj in new_objs:
        bpy.data.objects.remove(obj, do_unlink=True)
    for a in list(bpy.data.actions):
        if a not in before_acts:
            bpy.data.actions.remove(a)
    return samples


def _find_best_stride_loop(samples, min_len, max_len, trim_ratio=0.14):
    """Find the cleanest full 2-step stride cycle [f0, f0 + L] minimizing pose + velocity discrepancy."""
    n = len(samples)
    trim = max(2, int(n * trim_ratio))
    lo = min(trim, max(1, n - max_len - 4))
    hi = max(lo + 1, n - trim)
    if hi - lo <= min_len + 2:
        lo, hi = 1, n - 2

    check_joints = (
        "UpperLeg_L", "LowerLeg_L", "Foot_L", "UpperLeg_R", "LowerLeg_R", "Foot_R",
        "UpperArm_L", "LowerArm_L", "Hand_L", "UpperArm_R", "LowerArm_R", "Hand_R",
        "Chest",
    )

    def rel_vec(idx):
        pts = samples[idx][0]
        hp = pts["Hips"]
        out = [pts[j] - hp for j in check_joints]
        out.append(Vector((0.0, 0.0, hp.z)))
        return out

    rel = [rel_vec(i) for i in range(n)]
    best = (1e9, lo, min(min_len, max(8, hi - lo - 1)))

    for length in range(min_len, min(max_len, hi - lo - 2) + 1):
        for f0 in range(lo, hi - length - 1):
            f1 = f0 + length
            pos_err = 0.0
            vel_err = 0.0
            for k in range(len(rel[0])):
                pos_err += (rel[f0][k] - rel[f1][k]).length_squared
                v0 = rel[f0 + 1][k] - rel[max(0, f0 - 1)][k]
                v1 = rel[min(n - 1, f1 + 1)][k] - rel[f1 - 1][k]
                vel_err += (v0 - v1).length_squared
            # Prefer cycles starting near neutral passing / mid-stance (feet close in Y) for smooth state-machine entry
            score = pos_err + 1.8 * vel_err
            if score < best[0]:
                best = (score, f0, length)
    return best[1], best[2], math.sqrt(best[0])


def _retarget_bvh_to_donor(rig, action_name, bvh_path, min_len, max_len, finger_curl, arm_clear_deg=3.5, hip_lean_scale=0.85):
    """Retarget a real Bandai Namco BVH stride cycle cleanly onto the donor Humanoid rig."""
    rest = rig.data.bones
    samples = _sample_bvh_world_frames(bvh_path)
    f0, length, loop_rms = _find_best_stride_loop(samples, min_len, max_len)
    blend_frames = min(6, max(3, length // 6))

    # Measure donor rest limb orthonormal reference frames once (100% immune to BVH bone-roll conventions)
    donor_leg_len = (
        (rest["LeftLowerLeg"].head_local - rest["LeftUpperLeg"].head_local).length
        + (rest["LeftFoot"].head_local - rest["LeftLowerLeg"].head_local).length
    )
    p0 = samples[f0][0]
    bvh_leg_len = (
        (p0["LowerLeg_L"] - p0["UpperLeg_L"]).length
        + (p0["Foot_L"] - p0["LowerLeg_L"]).length
    )
    height_scale = donor_leg_len / max(0.2, bvh_leg_len)

    rest_frames = {
        "LeftUpperLeg":  _ortho_basis(rest["LeftLowerLeg"].head_local - rest["LeftUpperLeg"].head_local, Vector((0, -1, 0))),
        "LeftLowerLeg":  _ortho_basis(rest["LeftFoot"].head_local - rest["LeftLowerLeg"].head_local, Vector((0, -1, 0))),
        "LeftFoot":      _ortho_basis(rest["LeftToes"].head_local - rest["LeftFoot"].head_local, Vector((1, 0, 0))),
        "RightUpperLeg": _ortho_basis(rest["RightLowerLeg"].head_local - rest["RightUpperLeg"].head_local, Vector((0, -1, 0))),
        "RightLowerLeg": _ortho_basis(rest["RightFoot"].head_local - rest["RightLowerLeg"].head_local, Vector((0, -1, 0))),
        "RightFoot":     _ortho_basis(rest["RightToes"].head_local - rest["RightFoot"].head_local, Vector((1, 0, 0))),
        "LeftUpperArm":  _ortho_basis(rest["LeftLowerArm"].head_local - rest["LeftUpperArm"].head_local, Vector((0, 1, 0))),
        "LeftLowerArm":  _ortho_basis(rest["LeftHand"].head_local - rest["LeftLowerArm"].head_local, Vector((0, 1, 0))),
        "RightUpperArm": _ortho_basis(rest["RightLowerArm"].head_local - rest["RightUpperArm"].head_local, Vector((0, 1, 0))),
        "RightLowerArm": _ortho_basis(rest["RightHand"].head_local - rest["RightLowerArm"].head_local, Vector((0, 1, 0))),
    }

    # Measure flat-stance foot pitch offset in BVH so grounded boots sit 100% level on the stage floor
    flat_foot_pitch = {}
    for side, bside in (("Left", "_L"), ("Right", "_R")):
        rest_fvec = (rest[side + "Toes"].head_local - rest[side + "Foot"].head_local).normalized()
        rest_pitch = math.atan2(rest_fvec.z, -rest_fvec.y)
        best_z = 1e9
        best_pitch = rest_pitch
        for k in range(f0, f0 + length + 1):
            pts = samples[min(len(samples) - 1, k)][0]
            fz = pts["Foot" + bside].z
            if fz < best_z:
                best_z = fz
                fv = (pts["Toes" + bside] - pts["Foot" + bside]).normalized()
                best_pitch = math.atan2(fv.z, math.hypot(fv.x, fv.y))
        flat_foot_pitch[side] = rest_pitch - best_pitch

    # Measure average BVH travel heading so slight studio floor yaw drift aligns straight to -Y
    hip_start = samples[f0][0]["Hips"]
    hip_end = samples[min(len(samples) - 1, f0 + length)][0]["Hips"]
    travel = Vector((hip_end.x - hip_start.x, hip_end.y - hip_start.y, 0.0))
    yaw_fix = 0.0
    if travel.length > 0.25:
        # Desired travel direction is (0, -1, 0)
        yaw_fix = math.atan2(travel.x, -travel.y)
    yaw_mat = Quaternion((0.0, 0.0, 1.0), yaw_fix).to_matrix()

    def rotated_pts(idx):
        pts, _ = samples[min(len(samples) - 1, max(0, idx))]
        return {k: (yaw_mat @ v) for k, v in pts.items()}

    # Compute baseline BVH hip height & average pelvis X for clean in-place root stabilization
    pts_cycle = [rotated_pts(f0 + i) for i in range(length + blend_frames + 1)]
    hip0_xy = Vector((pts_cycle[0]["Hips"].x, pts_cycle[0]["Hips"].y, 0.0))
    hipL_xy = Vector((pts_cycle[length]["Hips"].x, pts_cycle[length]["Hips"].y, 0.0))
    mean_hip_z = sum(p["Hips"].z for p in pts_cycle[:length]) / float(length)
    min_foot_z_bvh = min(min(p["Foot_L"].z, p["Foot_R"].z) for p in pts_cycle[:length])
    donor_foot_z = min(rest["LeftFoot"].head_local.z, rest["RightFoot"].head_local.z)
    donor_hip_z = rest["Hips"].head_local.z
    # Calibrate standing hip height so the lowest ankle height matches donor rest ankle height cleanly
    base_hip_shift_z = (mean_hip_z - min_foot_z_bvh) * height_scale + donor_foot_z - donor_hip_z

    # Pre-solve world rotations & hip shift for each raw sample frame in [0 .. length + blend_frames]
    def solve_frame(pts, frac):
        # In-place hip shift: strip linear horizontal travel, keep real pelvic lateral sway & vertical bounce
        drift_xy = hip0_xy.lerp(hipL_xy, frac)
        hip_rel_x = (pts["Hips"].x - drift_xy.x) * height_scale
        hip_rel_y = (pts["Hips"].y - drift_xy.y) * height_scale * 0.45
        hip_rel_z = base_hip_shift_z + (pts["Hips"].z - mean_hip_z) * height_scale
        shift = Vector((hip_rel_x, hip_rel_y, hip_rel_z))

        pelvis_left = (pts["UpperLeg_L"] - pts["UpperLeg_R"]).normalized()
        chest_left = (pts["Shoulder_L"] - pts["Shoulder_R"]).normalized()

        hips_m = _torso_basis(pts["Spine"] - pts["Hips"], pelvis_left)
        spine_m = _torso_basis(pts["Chest"] - pts["Spine"], pelvis_left.lerp(chest_left, 0.45))
        chest_m = _torso_basis(pts["Neck"] - pts["Chest"], chest_left)
        neck_m = _torso_basis(pts["Head"] - pts["Neck"], chest_left)

        hips_q = hips_m.to_quaternion()
        # Slightly moderate excessive mocap torso pitch so anime silhouettes stay poised & elegant
        hips_q = Quaternion().slerp(hips_q, hip_lean_scale)
        spine_q = spine_m.to_quaternion()
        chest_q = chest_m.to_quaternion()
        upper_chest_q = spine_q.slerp(chest_q, 0.65)
        neck_q = chest_q.slerp(neck_m.to_quaternion(), 0.55)
        # Keep gaze smoothly level and forward-looking with natural subtle follow-through
        head_yaw = (neck_q.to_euler("XYZ").z) * 0.45
        head_roll = (neck_q.to_euler("XYZ").y) * 0.35
        head_pitch = max(-0.14, min(0.14, neck_q.to_euler("XYZ").x * 0.35))
        head_q = Quaternion((0, 0, 1), head_yaw) @ Quaternion((0, 1, 0), head_roll) @ Quaternion((1, 0, 0), head_pitch)

        hips_fwd = (hips_q @ Vector((0.0, -1.0, 0.0))).normalized()
        chest_fwd = (chest_q @ Vector((0.0, -1.0, 0.0))).normalized()

        w = {
            "Hips": hips_q,
            "Spine": spine_q,
            "Chest": chest_q,
            "UpperChest": upper_chest_q,
            "Neck": neck_q,
            "Head": head_q,
        }

        # Legs: exact world direction + singularity-free anatomical knee pole vector
        for side, bside, sign in (("Left", "_L", 1.0), ("Right", "_R", -1.0)):
            hip_p = pts["UpperLeg" + bside]
            knee_p = pts["LowerLeg" + bside]
            foot_p = pts["Foot" + bside]
            toe_p = pts["Toes" + bside]

            hf = foot_p - hip_p
            hf_len2 = max(1e-6, hf.length_squared)
            proj = hip_p + hf * max(0.0, min(1.0, (knee_p - hip_p).dot(hf) / hf_len2))
            knee_off = knee_p - proj
            knee_pole = hips_fwd
            if knee_off.length > 0.02:
                cand = knee_off.normalized()
                if cand.dot(hips_fwd) > -0.25:
                    blend_k = min(1.0, max(0.0, (knee_off.length - 0.02) / 0.06))
                    knee_pole = hips_fwd.lerp(cand, blend_k).normalized()

            u_thigh = (knee_p - hip_p).normalized()
            u_shin = (foot_p - knee_p).normalized()
            thigh_m = _ortho_basis(u_thigh, knee_pole)
            shin_m = _ortho_basis(u_shin, knee_pole)
            w[side + "UpperLeg"] = (thigh_m @ rest_frames[side + "UpperLeg"].transposed()).to_quaternion()
            w[side + "LowerLeg"] = (shin_m @ rest_frames[side + "LowerLeg"].transposed()).to_quaternion()

            foot = toe_p - foot_p
            rest_foot = rest[side + "Toes"].head_local - rest[side + "Foot"].head_local
            rest_pitch = math.atan2(rest_foot.z, -rest_foot.y)
            pitch = math.atan2(foot.z, math.hypot(foot.x, foot.y)) + flat_foot_pitch[side]
            foot_q = Quaternion((1, 0, 0), rest_pitch - pitch)
            w[side + "Foot"] = foot_q
            # Keep toes softly aligned with foot yaw/pitch
            w[side + "Toes"] = foot_q

            # Arms: clavicle + upper arm + lower arm with singularity-free elbow backward pole + gentle dress clearance
            sh_p = pts["Shoulder" + bside]
            ua_p = pts["UpperArm" + bside]
            el_p = pts["LowerArm" + bside]
            hd_p = pts["Hand" + bside]

            # Damped shoulder rotation relative to chest
            sh_dir = (ua_p - sh_p).normalized()
            sh_rest = (rest[side + "UpperArm"].head_local - rest[side + "Shoulder"].head_local).normalized()
            sh_delta = (chest_q @ sh_rest).rotation_difference(sh_dir)
            w[side + "Shoulder"] = Quaternion().slerp(sh_delta, 0.45) @ chest_q

            arm_line = hd_p - ua_p
            al2 = max(1e-6, arm_line.length_squared)
            el_proj = ua_p + arm_line * max(0.0, min(1.0, (el_p - ua_p).dot(arm_line) / al2))
            el_off = el_p - el_proj
            elbow_fallback = (-chest_fwd * 0.80 + (sign * chest_left) * 0.42 + Vector((0.0, 0.0, -0.22))).normalized()
            elbow_pole = elbow_fallback
            if el_off.length > 0.02:
                cand = el_off.normalized()
                if cand.dot(elbow_fallback) > -0.35:
                    blend_e = min(1.0, max(0.0, (el_off.length - 0.02) / 0.055))
                    elbow_pole = elbow_fallback.lerp(cand, blend_e).normalized()

            u_ua = (el_p - ua_p).normalized()
            u_la = (hd_p - el_p).normalized()
            # Gentle outward dress-clearance abduction so graceful hands never plunge into wide anime skirts
            if arm_clear_deg > 0.0:
                clear_q = Quaternion(chest_fwd, sign * math.radians(arm_clear_deg))
                u_ua = (clear_q @ u_ua).normalized()
                u_la = (clear_q @ u_la + sign * .045 * chest_left).normalized()

            ua_m = _ortho_basis(u_ua, elbow_pole)
            la_m = _ortho_basis(u_la, elbow_pole)
            ua_q = (ua_m @ rest_frames[side + "UpperArm"].transposed()).to_quaternion()
            la_q = (la_m @ rest_frames[side + "LowerArm"].transposed()).to_quaternion()
            w[side + "UpperArm"] = ua_q
            w[side + "LowerArm"] = la_q
            # Natural graceful wrist follow-through
            w[side + "Hand"] = Quaternion((0, 1, 0), sign * -0.14) @ Quaternion((1, 0, 0), -0.08) @ la_q

        return shift, w

    raw_frames = [solve_frame(pts_cycle[i], i / float(length)) for i in range(length + blend_frames + 1)]

    # Seamless periodic crossfade across the final `blend_frames` so frame[length] == frame[0] with smooth velocity!
    looped = []
    for i in range(length + 1):
        shift_a, rots_a = raw_frames[i]
        if i >= length - blend_frames:
            t = (i - (length - blend_frames)) / float(blend_frames)
            t_smooth = t * t * (3.0 - 2.0 * t)
            # Match against continuation sample (wrapped into start of cycle)
            j = i - length  # negative or 0; blend toward raw_frames[j + blend_frames]?
            # Better: at i = length, blend 100% to raw_frames[0]; for i in [length-B, length], blend raw_frames[i] -> raw_frames[i - length] shifted seamlessly:
            # Since raw_frames[i] is approaching raw_frames[length] ≈ raw_frames[0], compute endpoint discrepancy delta and distribute smoothly!
            shift_end, rots_end = raw_frames[length]
            shift_start, rots_start = raw_frames[0]
            shift_corr = (shift_start - shift_end) * t_smooth
            shift_out = shift_a + shift_corr
            rots_out = {}
            for bn, qa in rots_a.items():
                q_end = rots_end[bn]
                q_start = rots_start[bn]
                if q_end.dot(q_start) < 0:
                    q_start = -q_start
                q_delta = q_start @ q_end.inverted()
                rots_out[bn] = Quaternion().slerp(q_delta, t_smooth) @ qa
            looped.append((shift_out, rots_out))
        else:
            looped.append((shift_a, rots_a))

    # Write keyframes onto the donor rig Action
    act = bpy.data.actions.new(action_name)
    act.use_fake_user = True
    rig.animation_data.action = act

    write_order = (
        "Hips", "Spine", "Chest", "UpperChest", "Neck", "Head",
        "LeftUpperLeg", "LeftLowerLeg", "LeftFoot", "LeftToes",
        "RightUpperLeg", "RightLowerLeg", "RightFoot", "RightToes",
        "LeftShoulder", "LeftUpperArm", "LeftLowerArm", "LeftHand",
        "RightShoulder", "RightUpperArm", "RightLowerArm", "RightHand",
    )

    for i, (shift, w) in enumerate(looped):
        frame = 1.0 + float(i)
        heads, rotations = {}, {}
        for bn in write_order:
            if bn in w:
                # Limit signed endpoint X after loop blending. Keep the mocap
                # sagittal direction and bone length, including the knee pole.
                if bn.endswith(("UpperLeg", "LowerLeg", "UpperArm", "LowerArm")):
                    side = "Left" if bn.startswith("Left") else "Right"
                    sign = 1 if side == "Left" else -1
                    joint = bn[len(side):]
                    tip, margin = {"UpperLeg": ("LowerLeg", .062), "LowerLeg": ("Foot", .057),
                                   "UpperArm": ("LowerArm", .225), "LowerArm": ("Hand", .318)}[joint]
                    b = rest[bn]
                    start = heads[b.parent.name] + rotations[b.parent.name] @ (b.head_local - b.parent.head_local)
                    ray = w[bn] @ (rest[side + tip].head_local - b.head_local)
                    min_x = margin + sign * (heads["Hips"].x - start.x)
                    if sign * ray.x < min_x:
                        x = min(min_x, ray.length * .97)
                        yz = Vector((0, ray.y, ray.z)).normalized() * math.sqrt(ray.length_squared - x*x)
                        new_ray = Vector((sign * x, yz.y, yz.z))
                        w[bn] = ray.rotation_difference(new_ray) @ w[bn]
                _set_bone(rig, rest, heads, rotations, shift, bn, w[bn], frame=frame)
        for side in ("Left", "Right"):
            _pose_fingers(rig, rest, heads, rotations, shift, side, rotations[side + "Hand"], finger_curl, frame, spread=0.035)

    bpy.context.view_layer.update()
    print(
        f"[AnimeShowcaseMotions] Retargeted {action_name:16s} from {bvh_path.name} "
        f"(loop frames {f0}..{f0 + length}, len={length}, rms={loop_rms:.3f}, scale={height_scale:.3f})",
        flush=True,
    )
    return act


def pose_anime(rig, action_name, frac, frame):
    rest = rig.data.bones
    heads, rotations = {}, {}
    tau = frac * 2.0 * math.pi
    s = math.sin(tau)
    c = math.cos(tau)

    # Coordinate convention of AnimeCS Blender rig: +X = Left, -Y = Front, +Z = Up
    if action_name in ("AnimeIdle", "AnimeCrouch"):
        # Living 6.0s Wuthering Waves / Azur Promilia anime RPG idle:
        breath = 0.5 - 0.5 * math.cos(2.0 * tau)
        breath_lag = 0.5 - 0.5 * math.cos(2.0 * tau - 0.55)
        arm_lag = math.sin(2.0 * tau - 0.95)
        wrist_lag = math.sin(2.0 * tau - 1.45)
        weight_sway = math.sin(tau)

        dip = -0.010 + 0.0045 * breath
        hip_x = 0.018 + 0.009 * weight_sway
        shift = Vector((hip_x, 0.0, dip))
        if action_name == "AnimeCrouch":
            shift += Vector((0, .075, -.285))

        hip_rot = Quaternion((0, 1, 0), 0.042 + 0.014 * weight_sway) @ Quaternion((0, 0, 1), -0.045 + 0.015 * math.cos(tau))
        _set_bone(rig, rest, heads, rotations, shift, "Hips", hip_rot, frame=frame)
        _set_bone(rig, rest, heads, rotations, shift, "Spine",
                  Quaternion((1, 0, 0), 0.012 - 0.010 * breath) @ Quaternion((0, 1, 0), -0.018 - 0.006 * weight_sway), frame=frame)
        _set_bone(rig, rest, heads, rotations, shift, "Chest",
                  Quaternion((1, 0, 0), -0.014 - 0.020 * breath) @ Quaternion((0, 1, 0), -0.022 - 0.008 * weight_sway) @ Quaternion((0, 0, 1), 0.028), frame=frame)
        _set_bone(rig, rest, heads, rotations, shift, "UpperChest",
                  Quaternion((1, 0, 0), -0.010 - 0.014 * breath) @ Quaternion((0, 0, 1), 0.018), frame=frame)

        gaze_yaw = 0.065 * math.sin(tau + 0.35) + 0.022 * math.sin(2.0 * tau - 0.4)
        gaze_roll = 0.032 + 0.024 * math.sin(tau - 0.6)
        gaze_pitch = 0.014 * breath_lag + 0.018 * math.cos(tau + 0.2)
        _set_bone(rig, rest, heads, rotations, shift, "Neck",
                  Quaternion((0, 0, 1), gaze_yaw * 0.35) @ Quaternion((0, 1, 0), gaze_roll * 0.35), frame=frame)
        _set_bone(rig, rest, heads, rotations, shift, "Head",
                  Quaternion((1, 0, 0), gaze_pitch) @ Quaternion((0, 1, 0), gaze_roll * 0.65) @ Quaternion((0, 0, 1), gaze_yaw * 0.65), frame=frame)

        for side, sign in (("Left", 1.0), ("Right", -1.0)):
            u, l, f, t = [side + k for k in ("UpperLeg", "LowerLeg", "Foot", "Toes")]
            foot_goal = rest[f].head_local.copy()
            foot_goal.x += sign * (0.024 if sign > 0 else 0.006)
            foot_goal.y += -0.042 if sign > 0 else 0.022
            _two_bone(rig, rest, heads, rotations, shift, u, l, f, foot_goal, Vector((sign * 0.06, -1.0, 0.0)), frame=frame)
            _set_bone(rig, rest, heads, rotations, shift, f, Quaternion((0, 0, 1), sign * (0.11 if sign > 0 else 0.06)), frame=frame)
            _set_bone(rig, rest, heads, rotations, shift, t, Quaternion((0, 0, 1), sign * (0.11 if sign > 0 else 0.06)), frame=frame)

            _set_bone(rig, rest, heads, rotations, shift, side + "Shoulder",
                      Quaternion((0, 1, 0), sign * (-0.025 - 0.016 * breath_lag)), frame=frame)
            ua, la, hd = [side + k for k in ("UpperArm", "LowerArm", "Hand")]
            ua_pos = heads[rest[ua].parent.name] + rotations[rest[ua].parent.name] @ (rest[ua].head_local - rest[ua].parent.head_local)
            arm_len = (rest[la].head_local - rest[ua].head_local).length + (rest[hd].head_local - rest[la].head_local).length
            lat_out = 0.160 if sign > 0 else 0.148
            fwd_off = (-0.048 if sign > 0 else -0.028) + 0.011 * arm_lag
            hand_goal = ua_pos + Vector((sign * (lat_out + 0.006 * breath_lag), fwd_off, -arm_len * (0.935 - 0.010 * breath_lag)))
            hand_goal = ua_pos + Quaternion((0, -1, 0), sign * math.radians(11)) @ (hand_goal - ua_pos)
            if action_name == "AnimeCrouch":
                hand_goal += Vector((sign * .025, -.08, .085))
            _two_bone(rig, rest, heads, rotations, shift, ua, la, hd, hand_goal, Vector((sign * 0.48, 0.84, -0.14)), frame=frame)
            hand_rot = Quaternion((0, 1, 0), sign * (-0.16 + 0.03 * wrist_lag)) @ Quaternion((1, 0, 0), -0.10 + 0.035 * wrist_lag) @ rotations[la]
            _set_bone(rig, rest, heads, rotations, shift, hd, hand_rot, frame=frame)
            _pose_fingers(rig, rest, heads, rotations, shift, side, hand_rot, 0.28 + 0.035 * breath_lag, frame, spread=0.045)

    else:  # AnimePose (Figurine showcase contrapposto)
        breath = 0.5 - 0.5 * c
        shift = Vector((0.028 + 0.004 * s, 0.0, -0.012 + 0.004 * breath))
        _set_bone(rig, rest, heads, rotations, shift, "Hips", Quaternion((0, 1, 0), 0.075) @ Quaternion((0, 0, 1), -0.14), frame=frame)
        _set_bone(rig, rest, heads, rotations, shift, "Spine", Quaternion((0, 1, 0), -0.035) @ Quaternion((0, 0, 1), 0.06), frame=frame)
        _set_bone(rig, rest, heads, rotations, shift, "Chest", Quaternion((1, 0, 0), -0.02 - 0.015 * breath) @ Quaternion((0, 1, 0), -0.045) @ Quaternion((0, 0, 1), 0.10), frame=frame)
        _set_bone(rig, rest, heads, rotations, shift, "UpperChest", Quaternion((1, 0, 0), -0.015 - 0.010 * breath) @ Quaternion((0, 0, 1), 0.05), frame=frame)
        _set_bone(rig, rest, heads, rotations, shift, "Neck", Quaternion((0, 1, 0), 0.03), frame=frame)
        _set_bone(rig, rest, heads, rotations, shift, "Head", Quaternion((0, 1, 0), 0.075 + 0.012 * s) @ Quaternion((0, 0, 1), 0.06) @ Quaternion((1, 0, 0), 0.025), frame=frame)

        for side, sign in (("Left", 1.0), ("Right", -1.0)):
            u, l, f, t = [side + k for k in ("UpperLeg", "LowerLeg", "Foot", "Toes")]
            foot_goal = rest[f].head_local.copy()
            if sign > 0:
                foot_goal.x += 0.055
                foot_goal.y += -0.095
            else:
                foot_goal.x -= 0.010
                foot_goal.y += 0.035
            _two_bone(rig, rest, heads, rotations, shift, u, l, f, foot_goal, Vector((sign * 0.12, -1.0, 0.0)), frame=frame)
            _set_bone(rig, rest, heads, rotations, shift, f, Quaternion((0, 0, 1), sign * 0.16), frame=frame)
            _set_bone(rig, rest, heads, rotations, shift, t, Quaternion((0, 0, 1), sign * 0.16), frame=frame)

            _set_bone(rig, rest, heads, rotations, shift, side + "Shoulder", Quaternion((0, 1, 0), sign * (-0.03 - 0.01 * breath)), frame=frame)
            ua, la, hd = [side + k for k in ("UpperArm", "LowerArm", "Hand")]
            ua_pos = heads[rest[ua].parent.name] + rotations[rest[ua].parent.name] @ (rest[ua].head_local - rest[ua].parent.head_local)
            arm_len = (rest[la].head_local - rest[ua].head_local).length + (rest[hd].head_local - rest[la].head_local).length
            if sign > 0:
                hand_goal = ua_pos + Vector((0.20, -0.14, -arm_len * 0.78))
                hint = Vector((0.65, 0.72, -0.20))
            else:
                hand_goal = ua_pos + Vector((-0.145, -0.05, -arm_len * 0.90))
                hint = Vector((-0.55, 0.80, -0.15))
            hand_goal = ua_pos + Quaternion((0, -1, 0), sign * math.radians(11)) @ (hand_goal - ua_pos)
            _two_bone(rig, rest, heads, rotations, shift, ua, la, hd, hand_goal, hint, frame=frame)
            hand_rot = Quaternion((0, 1, 0), sign * -0.18) @ Quaternion((1, 0, 0), -0.15) @ rotations[la]
            _set_bone(rig, rest, heads, rotations, shift, hd, hand_rot, frame=frame)
            _pose_fingers(rig, rest, heads, rotations, shift, side, hand_rot, 0.24 if sign > 0 else 0.30, frame, spread=0.06 if sign > 0 else 0.035)

    bpy.context.view_layer.update()


def _smooth_action(act):
    fcurves = getattr(act, "fcurves", None)
    if fcurves is None and hasattr(act, "layers"):
        fcurves = []
        for layer in act.layers:
            for strip in layer.strips:
                if hasattr(strip, "channelbags"):
                    for bag in strip.channelbags:
                        fcurves.extend(bag.fcurves)
    if fcurves:
        for fcurve in fcurves:
            for kp in fcurve.keyframe_points:
                kp.interpolation = "BEZIER"
                kp.handle_left_type = "AUTO_CLAMPED"
                kp.handle_right_type = "AUTO_CLAMPED"


def verify_export(path):
    """Read the exported takes back and measure signed donor-space distances in metres."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.fps = 30
    bpy.ops.import_scene.fbx(filepath=str(path.resolve()), anim_offset=0)
    rig = next(o for o in scene.objects if o.type == "ARMATURE")
    bones = rig.pose.bones
    actions = [a for a in bpy.data.actions if a.name.split("|")[-1].startswith("Anime")]
    if len(actions) != 7:
        raise ValueError(f"Expected seven exported takes, found {len(actions)}")
    for act in actions:
        rig.animation_data.action = act
        ankle = knee = wrist = shoulder = math.inf
        roll = 0
        first, last = (round(f) for f in act.frame_range)
        for frame in range(first, last + 1):
            scene.frame_set(frame)
            def point(name):
                return rig.matrix_world @ bones[name].head
            ankle = min(ankle, point("LeftFoot").x - point("RightFoot").x)
            knee = min(knee, point("LeftLowerLeg").x - point("RightLowerLeg").x)
            for side, sign in (("Left", 1), ("Right", -1)):
                foot = bones[side + "Foot"]
                delta = foot.matrix.to_quaternion() @ foot.bone.matrix_local.to_quaternion().inverted()
                lateral = rig.matrix_world.to_quaternion() @ (delta @ Vector((1, 0, 0)))
                roll = max(roll, abs(math.degrees(math.asin(max(-1, min(1, lateral.z))))))
                wrist = min(wrist, sign * (point(side + "Hand").x - point(side + "UpperLeg").x))
                arm = point(side + "LowerArm") - point(side + "UpperArm")
                shoulder = min(shoulder, math.degrees(math.atan2(sign * arm.x, -arm.z)))
        print(f"{act.name} frames={last-first+1} ankle={ankle*100:.2f}cm knee={knee*100:.2f}cm "
              f"roll={roll:.2f}deg wrist_to_hip={wrist*100:.2f}cm shoulder={shoulder:.2f}deg", flush=True)
        if ankle < .10 or knee <= 0 or roll > 1 or wrist < .16 or shoulder <= 0:
            raise ValueError(f"Clearance check failed for {act.name}")


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    characters = Path(__file__).resolve().parents[2] / "Assets/Content/Art/Characters"
    if args and args[0] == "--verify":
        verify_export(characters / "AnimeShowcaseMotions.fbx")
        return
    donor_fbx = Path(args[0]) if args else characters / "Aegis_Rover/Rover.fbx"
    out_fbx = Path(args[1]) if args else characters / "AnimeShowcaseMotions.fbx"

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(donor_fbx), automatic_bone_orientation=False)

    rig = next(o for o in bpy.context.scene.objects if o.type == "ARMATURE")
    for obj in list(bpy.context.scene.objects):
        if obj != rig:
            bpy.data.objects.remove(obj, do_unlink=True)
    for act in list(bpy.data.actions):
        bpy.data.actions.remove(act)

    bpy.context.scene.render.fps = 30
    anim = rig.animation_data_create()

    # 1. Stylized living Idle & Figurine Pose
    for name, length, steps in (("AnimeIdle", 180, 36), ("AnimeCrouch", 180, 36), ("AnimePose", 120, 20)):
        act = bpy.data.actions.new(name)
        act.use_fake_user = True
        anim.action = act
        for i in range(steps + 1):
            frac = i / float(steps)
            frame = 1.0 + length * frac
            pose_anime(rig, name, frac, frame)
        _smooth_action(act)

    # 2. Genuine Bandai Namco Studio Motion Capture Walk & Run (Feminine + Neutral styles)
    mocap_specs = [
        ("AnimeWalk",        MOCAP_DIR / "dataset-1_walk_feminine_001.bvh", 28, 42, 0.28, 12, 0.85),
        ("AnimeRun",         MOCAP_DIR / "dataset-1_run_feminine_001.bvh",  18, 28, 0.48, 14, 0.88),
        ("AnimeWalkNeutral", MOCAP_DIR / "dataset-2_walk_normal_001.bvh",   28, 42, 0.30, 12, 0.90),
        ("AnimeRunNeutral",  MOCAP_DIR / "dataset-2_run_normal_001.bvh",    18, 28, 0.54, 14, 0.90),
    ]
    exported_count = 3
    for name, bvh_path, lo, hi, curl, clear_deg, lean in mocap_specs:
        if not bvh_path.exists():
            raise FileNotFoundError(f"Missing Bandai Namco BVH mocap clip: {bvh_path}")
        act = _retarget_bvh_to_donor(rig, name, bvh_path, lo, hi, curl, arm_clear_deg=clear_deg, hip_lean_scale=lean)
        _smooth_action(act)
        exported_count += 1

    anim.action = None
    for pb in rig.pose.bones:
        pb.matrix_basis = Matrix.Identity(4)

    bpy.ops.object.select_all(action="DESELECT")
    rig.select_set(True)
    bpy.context.view_layer.objects.active = rig
    out_fbx.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=str(out_fbx),
        use_selection=True,
        bake_anim=True,
        bake_anim_use_all_actions=True,
        bake_anim_use_nla_strips=False,
        bake_anim_simplify_factor=0.02,
        add_leaf_bones=False,
        axis_forward="-Z",
        axis_up="Y",
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
    )
    print(f"[AnimeShowcaseMotions] Exported {exported_count} real-mocap + anime RPG clips -> {out_fbx}", flush=True)


if __name__ == "__main__":
    main()
