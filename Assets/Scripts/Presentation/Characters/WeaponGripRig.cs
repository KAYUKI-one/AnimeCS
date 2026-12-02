using AnimeCS.Content;
using StylizedCharacters;
using UnityEngine;

namespace AnimeCS.Play
{
    // Poses the skinned arms after the locomotion animator has written its pose.
    // Contacts are middle knuckles in the authored display model's coordinate system.
    internal sealed class WeaponGripRig
    {
        private readonly Transform _space, _viewFrame;
        private readonly Arm _right, _left;
        private float _eyeToShoulder;
        private bool _hasEyeHeight;
        internal const float WorldGripDrop = .04f;
        public bool Valid => _right.Ready && _left.Ready;

        public WeaponGripRig(Animator animator) : this(animator, null, null) { }

        internal WeaponGripRig(Animator animator, Transform viewFrame, System.Func<Transform, Transform> copy)
        {
            _space = animator ? (copy == null ? animator.transform : copy(animator.transform)) : null;
            _viewFrame = viewFrame;
            _right = new Arm(animator, false, _space, viewFrame, copy);
            _left = new Arm(animator, true, _space, viewFrame, copy);
        }

        internal void PlaceViewShoulders(Transform skeleton)
        {
            if (!Valid) return;
            float reach = (_right.WorldLength + _left.WorldLength) * .5f;
            var center = (_left.Shoulder.position + _right.Shoulder.position) * .5f;
            var anchor = _viewFrame.TransformPoint(new Vector3(.015f, -.62f * reach, .34f * reach));
            skeleton.position += anchor - center;
        }

        internal void RestoreClavicles()
        {
            _right.RestorePose();
            _left.RestorePose();
        }

        internal void ResetTracking()
        {
            _hasEyeHeight = false;
            _left.ResetPole();
            _right.ResetPole();
        }

        private void BeginPose()
        {
            _right.BeginPose();
            _left.BeginPose();
        }

        private void EndPose()
        {
            _right.EndPose();
            _left.EndPose();
        }

        public void RestAtSides(Transform body)
        {
            if (!Valid) return;
            BeginPose();
            RestArm(_right, body, 1f);
            RestArm(_left, body, -1f);
            EndPose();
        }

        private void RestArm(Arm arm, Transform body, float side)
        {
            var down = (-body.up + body.right * (side * .18f) + body.forward * .045f).normalized;
            var target = arm.Origin + _space.InverseTransformVector(down).normalized * arm.MaxReach;
            arm.Solve(target, Quaternion.LookRotation(down, body.forward));
        }

        private Vector3 CameraContact(Transform body, Quaternion aim, Vector3 eye, bool compact, float sight)
        {
            var shoulderLine = _right.Shoulder.position - _left.Shoulder.position;
            var center = _left.Shoulder.position + shoulderLine * .5f;
            float reach = (_right.WorldLength + _left.WorldLength) * .5f;
            if (_viewFrame)
            {
                float width = shoulderLine.magnitude;
                var offset = new Vector3(width * (compact ? .45f : .53f),
                    -reach * (compact ? .27f : .29f), reach * (compact ? .92f : .76f));
                var sighted = new Vector3(0f, -.13f * reach, offset.z);
                return eye + aim * Vector3.Lerp(offset, sighted, sight);
            }
            float height = Mathf.Clamp(Vector3.Dot(eye - center, body.up), .12f * reach, 1.2f * reach);
            _eyeToShoulder = _hasEyeHeight ? Mathf.Lerp(_eyeToShoulder, height, 1f - Mathf.Exp(-5f * Time.deltaTime)) : height;
            _hasEyeHeight = true;
            var hip = new Vector3(shoulderLine.magnitude * (compact ? .58f : .53f),
                -.38f * _eyeToShoulder - .12f * reach, reach * (compact ? .83f : .62f));
            var aimed = new Vector3(0f, -.25f * _eyeToShoulder, reach * (compact ? .80f : .59f));
            return eye + aim * Vector3.Lerp(hip, aimed, sight);
        }

        private Vector3 AnimatedContact(Transform body, Transform mount, WeaponDefinition weapon, Quaternion aim)
        {
            var shoulder = _right.Shoulder.position;
            var line = shoulder - _left.Shoulder.position;
            if (weapon.ShoulderPad.sqrMagnitude > .0001f)
            {
                var pocket = shoulder - line * .06f - body.up * (_right.WorldLength * .08f);
                return Vector3.Lerp(_right.AnimatedKnuckle, pocket + mount.TransformVector(weapon.Grip - weapon.ShoulderPad), .24f);
            }
            var inFront = shoulder - line * .22f + (aim * Vector3.forward * .66f - body.up * .22f) * _right.WorldLength;
            return Vector3.Lerp(_right.AnimatedKnuckle, inFront, .18f);
        }

        public void Pose(Transform body, Transform mount, WeaponDefinition weapon, Quaternion aim, bool view, float swing=0,
            WeaponActionPose action=default, Bounds? insert=null, bool localEyes=false, Vector3? eye=null, float sight=0f)
        {
            if (!Valid || !mount || !weapon) return;
            if (weapon.Class == WeaponClass.Knife)
            {
                PoseKnife(body, mount, weapon, aim, view, swing, action, localEyes, eye);
                return;
            }
            BeginPose();
            bool pistol = weapon.Class == WeaponClass.Pistol;
            var frame = view ? aim * Quaternion.Euler(pistol ? -3.5f : 2.6f, pistol ? -7f : -3.2f, 0f) : aim;
            if (_viewFrame)
            {
                if (!pistol) frame = aim * Quaternion.Euler(3.5f, -4f, -2f);
                frame = Quaternion.Slerp(frame, aim, sight);
            }
            var model = weapon.Rotation(view);
            var neutral = frame * model;
            var rotation = frame * Quaternion.Euler(action.Angles) * model;
            mount.rotation = rotation;
            var contact = view || (localEyes && eye.HasValue)
                ? CameraContact(body, aim, eye ?? body.position, pistol, sight)
                : AnimatedContact(body, mount, weapon, aim);
            contact += aim * (weapon.Offset(view) + action.Offset);
            bool wrap = pistol || weapon.UprightSupport;
            var grips = new Contacts
            {
                Right = weapon.Grip, Left = weapon.Support,
                RightPalm = Quaternion.LookRotation(new Vector3(.29f,-.06f,.96f), Vector3.up),
                LeftPalm = wrap ? Quaternion.LookRotation(new Vector3(.07f,.14f,.99f), Vector3.up)
                    : Quaternion.LookRotation(new Vector3(.85f,.18f,.49f), Vector3.forward)
            };
            if (_viewFrame)
            {
                if (!pistol) grips.Right += new Vector3(-.007f, -.001f, -.016f);
                grips.RightPalm = Quaternion.LookRotation(new Vector3(-.14f, .24f, .96f), Vector3.up);
                grips.LeftPalm = wrap
                    ? Quaternion.LookRotation(pistol ? new Vector3(-.21f, .30f, .93f) : new Vector3(.31f, .23f, .92f), Vector3.up)
                    : Quaternion.LookRotation(new Vector3(.82f, .16f, .55f), Vector3.forward);
            }
            if (action.Release > 0f)
            {
                var handling = Vector3.Lerp(weapon.Grip, weapon.Support, pistol ? .10f : .47f);
                handling += new Vector3(-.060f, -.09f - action.Handle * .105f, .015f);
                var turn = action.InsertRotation.Equals(default(Quaternion)) ? Quaternion.identity : action.InsertRotation;
                if (insert.HasValue)
                {
                    var b = insert.Value;
                    handling = b.center + action.InsertOffset + turn * new Vector3(-b.extents.x-.006f, -.013f, b.extents.z*.29f);
                }
                grips.Left = Vector3.Lerp(grips.Left, handling, action.Release);
                grips.Left.x -= Mathf.Sin(Mathf.PI * action.Release) * .064f;
                grips.LeftPalm = Quaternion.Slerp(grips.LeftPalm,
                    turn * Quaternion.LookRotation(new Vector3(.16f,.035f,.985f), Vector3.up), action.Release);
            }
            FitBoth(body, mount, grips, contact, rotation, neutral);
            _right.PoseFingers(mount.rotation, false, wrap, longGunGrip: _viewFrame && !pistol);
            _left.PoseFingers(mount.rotation, true, wrap, pistolSupport: _viewFrame && pistol);
            if (insert.HasValue && action.Release > 0f)
            {
                var bounds = insert.Value;
                bounds.center += action.InsertOffset;
                _left.CurlAroundInsert(mount, bounds, action.Release);
            }
            EndPose();
        }

        internal void PoseDevice(Transform body, Transform mount, Quaternion aim, bool view, WeaponActionPose action,
            bool localEyes=false, Vector3? eye=null)
        {
            if (!Valid || !mount) return;
            BeginPose();
            var grips = new Contacts
            {
                Left = new Vector3(-.204f,.045f,-.027f), Right = new Vector3(.207f,.045f,-.024f),
                LeftPalm = Quaternion.LookRotation(new Vector3(.45f,.12f,.87f), Vector3.right),
                RightPalm = Quaternion.LookRotation(new Vector3(-.45f,.12f,.87f), Vector3.left)
            };
            var model = Quaternion.Euler(-14f,-7f,0f);
            var rotation = aim * Quaternion.Euler(action.Angles) * model;
            var center = (_right.Shoulder.position + _left.Shoulder.position) * .5f;
            float reach = (_right.WorldLength + _left.WorldLength) * .5f;
            center = view || (localEyes && eye.HasValue)
                ? CameraContact(body, aim, eye ?? body.position, false, 0f) - aim * Vector3.right * .5f * Vector3.Distance(_right.Shoulder.position, _left.Shoulder.position)
                : center + (aim * Vector3.forward * .65f - body.up * .45f) * reach;
            mount.rotation = rotation;
            FitBoth(body, mount, grips, center + aim * action.Offset + mount.TransformVector(grips.Right), rotation, aim * model);
            _left.PoseFingers(mount.rotation, true, true);
            _right.PoseFingers(mount.rotation, false, true);
            EndPose();
        }

        internal void PoseKnife(Transform body, Transform mount, WeaponDefinition knife, Quaternion aim, bool view, float swing,
            WeaponActionPose action, bool localEyes=false, Vector3? eye=null)
        {
            if (!Valid || !mount) return;
            BeginPose();
            var grip = knife ? knife.Grip : new Vector3(.035f,-.01f,.003f);
            var rotation = knife
                ? aim * Quaternion.Euler(action.Angles) * Quaternion.Euler(view ? -23f : -24f, view ? -57f-25f*swing : -18f-26f*swing, view ? -17f : -12f) * knife.Rotation(view)
                : aim * Quaternion.Euler(action.Angles) * Quaternion.Euler(-12f,18f,9f);
            var palm = rotation * Quaternion.LookRotation(new Vector3(.46f,.75f,.45f), Vector3.forward);
            var contact = view || (localEyes && eye.HasValue)
                ? CameraContact(body, aim, eye ?? body.position, true, 0f)
                : _right.Shoulder.position + (body.right * .14f - body.up * .34f + aim * Vector3.forward * .71f) * _right.WorldLength;
            contact += aim * (action.Offset + (knife ? knife.Offset(view) : Vector3.zero) + new Vector3(-.10f,.055f,.06f) * swing);
            if (_viewFrame)
            {
                var offset = new Vector3(.48f, -.28f, .94f) * _right.WorldLength;
                contact = body.TransformPoint(offset) + aim * (action.Offset + (knife ? knife.Offset(true) : Vector3.zero)
                    + new Vector3(-.10f, .055f, .06f) * swing);
            }
            var wrist = _space.InverseTransformPoint(contact) - _right.PalmOffset(palm);
            var delta = _right.Envelope(wrist).Nearest(Vector3.zero);
            mount.rotation = rotation;
            mount.position = contact + _space.TransformVector(delta) - mount.TransformVector(grip);
            _right.Solve(wrist + delta, palm);
            if (knife) _right.KnifeFingers(mount, grip);
            else _right.PoseFingers(rotation, false, true);
            if (_viewFrame)
            {
                var guard = aim * Quaternion.LookRotation(new Vector3(.67f, .30f, .68f), new Vector3(.30f, .79f, -.59f));
                var knuckle = body.TransformPoint(new Vector3(-.38f, -.29f, .89f) * _left.WorldLength);
                var target = _space.InverseTransformPoint(knuckle + aim * action.Offset * .18f) - _left.PalmOffset(guard);
                _left.Solve(target + _left.Envelope(target).Nearest(Vector3.zero), guard, new Vector3(-.98f, -.56f, -.18f));
                _left.GuardFingers(guard);
            }
            else
            {
                _left.RelaxTowards(-body.right * .65f - body.up * .46f + body.forward * .52f);
                _left.OpenFingers(aim);
            }
            EndPose();
        }

        private struct Contacts
        {
            public Vector3 Right, Left;
            public Quaternion RightPalm, LeftPalm;
        }

        private struct Placement
        {
            public Quaternion Rotation;
            public Vector3 Grip, RightWrist, LeftWrist;

            public void Translate(Vector3 delta)
            {
                Grip += delta;
                RightWrist += delta;
                LeftWrist += delta;
            }
        }

        private bool TryPlacement(Transform mount, in Contacts grips, Vector3 preferred, Quaternion rotation, out Placement pose)
        {
            mount.rotation = rotation;
            var separation = _space.InverseTransformVector(mount.TransformVector(grips.Left - grips.Right));
            pose = new Placement
            {
                Rotation = rotation, Grip = preferred,
                RightWrist = preferred - _right.PalmOffset(rotation * grips.RightPalm),
                LeftWrist = preferred + separation - _left.PalmOffset(rotation * grips.LeftPalm)
            };
            if (!ReachShell.Closest(_right.Envelope(pose.RightWrist), _left.Envelope(pose.LeftWrist), out var delta)) return false;
            pose.Translate(delta);
            return true;
        }

        private void FitBoth(Transform body, Transform mount, in Contacts grips, Vector3 worldGrip, Quaternion desired, Quaternion neutral)
        {
            var preferred = _space.InverseTransformPoint(worldGrip);
            if (!TryPlacement(mount, grips, preferred, desired, out var pose))
            {
                var right = _right.Envelope(pose.RightWrist);
                var left = _left.Envelope(pose.LeftWrist);
                var gap = left.Center - right.Center;
                float distance = gap.magnitude;
                float shortage = distance > right.Max + left.Max ? distance - right.Max - left.Max :
                    distance - Mathf.Max(right.Min - left.Max, left.Min - right.Max);
                var shift = gap.normalized * shortage;
                _right.Protract(body, shift);
                _left.Protract(body, -shift);
                if (!TryPlacement(mount, grips, preferred, desired, out pose))
                    pose = RecoverPlacement(mount, grips, preferred, desired, neutral);
            }
            mount.rotation = pose.Rotation;
            mount.position = _space.TransformPoint(pose.Grip) - mount.TransformVector(grips.Right);
            _right.Solve(pose.RightWrist, pose.Rotation * grips.RightPalm);
            _left.Solve(pose.LeftWrist, pose.Rotation * grips.LeftPalm);
        }

        private Placement RecoverPlacement(Transform mount, in Contacts grips, Vector3 preferred, Quaternion desired, Quaternion neutral)
        {
            // Remove only as much action angle as necessary. Extreme aims may also need to turn the base grip span.
            var safe = neutral;
            if (!TryPlacement(mount, grips, preferred, safe, out var best))
            {
                var shoulderLine = _space.TransformVector(_left.Origin - _right.Origin);
                var wristLine = _space.TransformVector(best.LeftWrist - best.RightWrist);
                var right = _right.Envelope(best.RightWrist);
                var left = _left.Envelope(best.LeftWrist);
                if ((left.Center - right.Center).magnitude < Mathf.Max(left.Min - right.Max, right.Min - left.Max))
                    shoulderLine = -shoulderLine;
                safe = Quaternion.FromToRotation(wristLine, shoulderLine) * neutral;
                if (!TryPlacement(mount, grips, preferred, safe, out best))
                {
                    // Even aligned contact spans can exceed both physical arms on an oversized custom prop.
                    // Keep the main grip and let the support arm stop at its anatomical limit.
                    right = _right.Envelope(best.RightWrist);
                    left = _left.Envelope(best.LeftWrist);
                    best.Translate(right.Nearest(left.Center));
                    best.LeftWrist += _left.Envelope(best.LeftWrist).Nearest(Vector3.zero);
                    return best;
                }
            }
            float low = 0f, high = 1f;
            for (int i = 0; i < 8; i++)
            {
                float t = (low + high) * .5f;
                if (TryPlacement(mount, grips, preferred, Quaternion.Slerp(safe, desired, t), out var candidate))
                {
                    best = candidate;
                    low = t;
                }
                else high = t;
            }
            return best;
        }

        // Each shell contains the rig-local translations of the entire prop that one wrist can reach.
        private readonly struct ReachShell
        {
            internal readonly Vector3 Center;
            internal readonly float Min, Max;

            public ReachShell(Vector3 center, float min, float max)
            {
                Center = center;
                Min = min;
                Max = max;
            }

            private bool Contains(Vector3 point)
            {
                float squared = (point - Center).sqrMagnitude;
                float epsilon = Max * Max * .000002f;
                return squared >= Min * Min - epsilon && squared <= Max * Max + epsilon;
            }

            public Vector3 Nearest(Vector3 point)
            {
                var ray = point - Center;
                float distance = ray.magnitude;
                if (distance >= Min && distance <= Max) return point;
                return Center + (distance > .000001f ? ray / distance : Vector3.forward) * Mathf.Clamp(distance, Min, Max);
            }

            public static bool Closest(ReachShell a, ReachShell b, out Vector3 translation)
            {
                translation = a.Nearest(Vector3.zero);
                if (b.Contains(translation)) return true;
                translation = b.Nearest(Vector3.zero);
                if (a.Contains(translation)) return true;

                // Otherwise both bounds are active. Their sphere surfaces meet on a circle.
                var centers = b.Center - a.Center;
                float distance = centers.magnitude;
                if (distance <= .000001f || distance > a.Max + b.Max) return false;
                var axis = centers / distance;
                float best = float.PositiveInfinity;
                TestCircle(a.Center, axis, distance, a.Max, b.Max, ref best, ref translation);
                TestCircle(a.Center, axis, distance, a.Min, b.Max, ref best, ref translation);
                TestCircle(a.Center, axis, distance, a.Max, b.Min, ref best, ref translation);
                TestCircle(a.Center, axis, distance, a.Min, b.Min, ref best, ref translation);
                return best < float.PositiveInfinity;
            }

            private static void TestCircle(Vector3 origin, Vector3 axis, float distance, float first, float second,
                ref float best, ref Vector3 nearest)
            {
                if (distance > first + second || distance < Mathf.Abs(first - second)) return;
                float along = (first * first - second * second + distance * distance) / (2f * distance);
                var center = origin + axis * along;
                var radial = Vector3.ProjectOnPlane(-center, axis);
                if (radial.sqrMagnitude < 1e-12f)
                    radial = Vector3.ProjectOnPlane(Mathf.Abs(axis.z) < .9f ? Vector3.forward : Vector3.down, axis);
                var point = center + radial.normalized * Mathf.Sqrt(Mathf.Max(0f, first * first - along * along));
                float squared = point.sqrMagnitude;
                if (squared >= best) return;
                best = squared;
                nearest = point;
            }
        }

        private sealed class Arm
        {
            private struct SavedRotation
            {
                public Transform Bone;
                public Quaternion Source, Applied;
            }

            public readonly Transform Shoulder;
            private readonly Transform _space, _elbow, _hand, _clavicle, _wristTwist, _viewFrame;
            private readonly float _side;
            private readonly Transform[] _fingers = new Transform[15];
            private readonly Vector3[] _localRay = new Vector3[15];
            private readonly SavedRotation[] _rotations = new SavedRotation[20];
            private int _rotationCount;
            private bool _posed, _hasPole;
            private float _minReach, _palmLength, _bendWeight;
            private Quaternion _palmBasis;
            private Vector3 _animatedAxis, _animatedBend, _lastAxis, _pole;
            public bool Ready { get; }
            public Vector3 AnimatedKnuckle { get; private set; }
            public float WorldLength { get; private set; }
            public float MaxReach { get; private set; }
            public Vector3 Origin => _space.InverseTransformPoint(Shoulder.position);

            public Arm(Animator animator, bool left, Transform space, Transform viewFrame, System.Func<Transform, Transform> copy)
            {
                if (!animator || !animator.avatar || !animator.avatar.isValid || !animator.isHuman) return;
                _space = space;
                _viewFrame = viewFrame;
                _side = left ? -1f : 1f;
                Transform Bone(HumanBodyBones id)
                {
                    var bone = animator.GetBoneTransform(id);
                    return bone && copy != null ? copy(bone) : bone;
                }
                Shoulder = Bone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                _clavicle = Bone(left ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder);
                _elbow = Bone(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var mapped = Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                var first = left ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal;
                for (int i = 0; i < _fingers.Length; i++)
                    _fingers[i] = Bone((HumanBodyBones)((int)first + i));
                var index = _fingers[3]; var middle = _fingers[6]; var little = _fingers[12];
                if (!Shoulder || !_elbow || !mapped || !index || !middle || !little) return;
                _hand = mapped;
                for (var parent = middle.parent; parent && parent != _elbow; parent = parent.parent)
                {
                    if (!index.IsChildOf(parent) || !little.IsChildOf(parent)) continue;
                    if (parent != mapped && parent.IsChildOf(mapped))
                    {
                        _hand = parent;
                        _wristTwist = mapped;
                    }
                    break;
                }
                Track(_clavicle); Track(Shoulder); Track(_elbow); Track(_wristTwist); Track(_hand);
                for (int i = 0; i < _fingers.Length; i++)
                {
                    var joint = _fingers[i];
                    if (!joint) continue;
                    Track(joint);
                    Transform next = i % 3 < 2 ? _fingers[i + 1] : null;
                    var ray = next ? next.position - joint.position : joint.position - joint.parent.position;
                    _localRay[i] = Quaternion.Inverse(TwoBonePose.Rotation(_space, joint)) * _space.InverseTransformVector(ray).normalized;
                }
                float reach = Vector3.Distance(Shoulder.position, _elbow.position) + Vector3.Distance(_elbow.position, _hand.position);
                WorldLength = reach;
                Ready = reach > .1f && Vector3.Distance(middle.position, _hand.position) > .015f;
            }

            private void Track(Transform bone)
            {
                if (bone) _rotations[_rotationCount++].Bone = bone;
            }

            public void BeginPose()
            {
                for (int i = 0; i < _rotationCount; i++)
                {
                    ref var entry = ref _rotations[i];
                    var current = entry.Bone.localRotation;
                    // Standalone wardrobe sleeves can be posed without a BeforeAnimation callback.
                    // Only undo our own write when the animator has not supplied a new sample.
                    if (_posed && current.Equals(entry.Applied))
                    {
                        current = entry.Source;
                        entry.Bone.localRotation = current;
                    }
                    entry.Source = current;
                }
                _posed = true;
                AnimatedKnuckle = _fingers[6].position;
                var upper = _space.InverseTransformVector(_elbow.position - Shoulder.position);
                _animatedAxis = _space.InverseTransformVector(_hand.position - Shoulder.position).normalized;
                _animatedBend = Vector3.ProjectOnPlane(upper, _animatedAxis);
                _bendWeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.055f, .24f, _animatedBend.magnitude / upper.magnitude));

                if (_wristTwist)
                {
                    // Strip the swing of a mis-mapped hand. The shortest swing leaves the forearm's axial twist.
                    var palmSegment = _space.InverseTransformVector(_hand.position - _wristTwist.position);
                    var forearm = _space.InverseTransformVector(_wristTwist.position - _elbow.position);
                    TwoBonePose.Rotate(_space, _wristTwist, Quaternion.FromToRotation(palmSegment, forearm));
                }
                float lowerLength = _space.InverseTransformVector(_hand.position - _elbow.position).magnitude;
                float upperLength = upper.magnitude;
                float length = upperLength + lowerLength;
                WorldLength = Vector3.Distance(Shoulder.position, _elbow.position) + Vector3.Distance(_elbow.position, _hand.position);
                MaxReach = .94f * length;
                _minReach = Mathf.Min(MaxReach, Mathf.Max(.30f * length, Mathf.Abs(upperLength - lowerLength) + .00011f));
                var along = _space.InverseTransformVector(_fingers[6].position - _hand.position);
                var across = _space.InverseTransformVector(_fingers[3].position - _fingers[12].position);
                _palmLength = along.magnitude;
                _palmBasis = Quaternion.Inverse(TwoBonePose.Rotation(_space, _hand)) * Quaternion.LookRotation(along, across);
            }

            public void EndPose()
            {
                for (int i = 0; i < _rotationCount; i++) _rotations[i].Applied = _rotations[i].Bone.localRotation;
            }

            public void RestorePose()
            {
                if (!_posed) return;
                for (int i = 0; i < _rotationCount; i++) _rotations[i].Bone.localRotation = _rotations[i].Source;
                _posed = false;
            }

            public void ResetPole() => _hasPole = false;
            public ReachShell Envelope(Vector3 wrist) => new(Origin - wrist, _minReach, MaxReach);
            public Vector3 PalmOffset(Quaternion palm) =>
                _space.InverseTransformVector(palm * Vector3.forward).normalized * _palmLength;

            public void Protract(Transform body, Vector3 desiredShift)
            {
                if (!_clavicle) return;
                var arm = _space.InverseTransformVector(Shoulder.position - _clavicle.position);
                var up = _space.InverseTransformVector(body.up).normalized;
                var forward = Vector3.ProjectOnPlane(_space.InverseTransformVector(body.forward), up);
                float turn = Mathf.Clamp(Vector3.SignedAngle(Vector3.ProjectOnPlane(arm, up), forward, up), -8f, 8f);
                var travel = Quaternion.AngleAxis(turn, up) * arm - arm;
                if (travel.sqrMagnitude < 1e-12f) return;
                float fraction = Mathf.Clamp01(Vector3.Dot(desiredShift, travel) / travel.sqrMagnitude);
                if (fraction <= 0f) return;
                var rotation = Quaternion.AngleAxis(turn * fraction, up);
                TwoBonePose.Rotate(_space, _clavicle, rotation);
                _animatedAxis = rotation * _animatedAxis;
                _animatedBend = rotation * _animatedBend;
            }

            public void RelaxTowards(Vector3 worldDirection)
            {
                var span = _space.InverseTransformVector(_hand.position - Shoulder.position);
                TwoBonePose.Rotate(_space, Shoulder, Quaternion.FromToRotation(span, _space.InverseTransformVector(worldDirection)));
            }

            public void Solve(Vector3 target, Quaternion palm, Vector3 viewPole = default)
            {
                var axis = (target - Origin).normalized;
                // Transport the recorded bend plane onto the target axis. A straight source arm cannot define a pole.
                var bend = Quaternion.FromToRotation(_animatedAxis, axis) * _animatedBend;
                var animated = Vector3.ProjectOnPlane(bend, axis).normalized;
                if (_viewFrame)
                {
                    if (viewPole == Vector3.zero) viewPole = new Vector3(_side * .32f, -1f, -.22f);
                    _pole = _space.InverseTransformVector(_viewFrame.TransformDirection(viewPole));
                }
                else if (_hasPole)
                {
                    _pole = Quaternion.FromToRotation(_lastAxis, axis) * _pole;
                    float dt = Mathf.Clamp(Time.deltaTime, 0f, .05f);
                    float angle = Vector3.SignedAngle(_pole, animated, axis) * _bendWeight * (1f - Mathf.Exp(-22f * dt));
                    _pole = Quaternion.AngleAxis(angle, axis) * _pole;
                }
                else
                {
                    _pole = _bendWeight > 0f ? animated : Vector3.zero;
                    if (_pole.sqrMagnitude < .0001f)
                        _pole = Vector3.ProjectOnPlane(Mathf.Abs(axis.y) < .9f ? Vector3.down : Vector3.back, axis).normalized;
                    _hasPole = true;
                }
                _lastAxis = axis;
                TwoBonePose.Solve(_space, Shoulder, _elbow, _hand, target, _pole);
                var orientation = Quaternion.LookRotation(_space.InverseTransformVector(palm * Vector3.forward),
                    _space.InverseTransformVector(palm * Vector3.up));
                var desired = orientation * Quaternion.Inverse(_palmBasis);
                if (_viewFrame && _wristTwist)
                {
                    var axisOfTwist = _space.InverseTransformVector(_hand.position - _wristTwist.position).normalized;
                    var delta = desired * Quaternion.Inverse(TwoBonePose.Rotation(_space, _hand));
                    var axial = Vector3.Project(new Vector3(delta.x, delta.y, delta.z), axisOfTwist);
                    var twist = new Quaternion(axial.x, axial.y, axial.z, delta.w).normalized;
                    TwoBonePose.Rotate(_space, _wristTwist, Quaternion.Slerp(Quaternion.identity, twist, .55f));
                }
                TwoBonePose.SetRotation(_space, _hand, desired);
            }

            private void TurnFinger(int index, Vector3 direction, float weight = 1f)
            {
                var joint = _fingers[index];
                var rotation = TwoBonePose.Rotation(_space, joint);
                var delta = Quaternion.FromToRotation(rotation * _localRay[index], _space.InverseTransformVector(direction));
                TwoBonePose.SetRotation(_space, joint, Quaternion.Slerp(Quaternion.identity, delta, weight) * rotation);
            }

            public void CurlAroundInsert(Transform mount, Bounds bounds, float weight)
            {
                for(int finger=0;finger<5;finger++)
                {
                    var knuckle=_fingers[finger*3];if(!knuckle)continue;
                    var start=mount.InverseTransformPoint(knuckle.position);
                    float y=Mathf.Clamp(start.y,bounds.min.y+.004f,bounds.max.y-.004f);
                    // The fingers pass round the side silhouette; the thumb closes on the opposite face.
                    float front=Mathf.Min(bounds.max.z+.004f,start.z+.024f);
                    float back=Mathf.Max(bounds.min.z-.003f,start.z-.028f);
                    for(int link=0;link<3;link++)
                    {
                        int i=finger*3+link;var joint=_fingers[i];if(!joint)continue;
                        var local = finger==0 ? link switch
                        {
                            0=>new Vector3(bounds.min.x-.003f,y+.008f,back),
                            1=>new Vector3(bounds.center.x,y+.005f,back),
                            _=>new Vector3(bounds.max.x+.002f,y,back+.010f)
                        } : link switch
                        {
                            0=>new Vector3(bounds.min.x-.003f,y,front),
                            1=>new Vector3(bounds.center.x+.002f,y-.002f,front+.003f),
                            _=>new Vector3(bounds.max.x+.003f,y-.003f,front-.011f)
                        };
                        Vector3 ray=mount.TransformPoint(local)-joint.position;
                        if(ray.sqrMagnitude<.000001f)continue;
                        TurnFinger(i, ray, weight);
                    }
                }
            }

            public void KnifeFingers(Transform mount,Vector3 contact)
            {
                for(int finger=0;finger<5;finger++)
                {
                    var first=_fingers[finger*3];if(!first)continue;
                    float z=mount.InverseTransformPoint(first.position).z;
                    for(int link=0;link<3;link++)
                    {
                        int i=finger*3+link;var joint=_fingers[i];if(!joint)continue;
                        var onGrip=finger==0 ? link switch {
                            0=> new Vector3(-.023f,-.006f,contact.z+.029f), 1=>new Vector3(-.019f,.005f,contact.z+.044f),
                            _=>new Vector3(-.007f,.013f,contact.z+.049f) }
                            : link switch { 0=>new Vector3(.009f,.017f,z),1=>new Vector3(.018f,-.008f,z),_=>new Vector3(-.003f,-.017f,z) };
                        var direction=mount.TransformPoint(onGrip)-joint.position;
                        if(direction.sqrMagnitude>.0000001f)
                            TurnFinger(i, direction);
                    }
                }
            }
            public void GuardFingers(Quaternion palm)
            {
                // Palm forward runs from wrist to middle knuckle. Palm right points into the curled left hand.
                for (int i = 0; i < _fingers.Length; i++)
                {
                    if (!_fingers[i]) continue;
                    int finger = i / 3, joint = i % 3;
                    Vector3 ray;
                    if (finger == 0)
                        ray = joint == 0 ? new Vector3(.32f, .63f, .71f) :
                            joint == 1 ? new Vector3(.58f, .28f, .76f) : new Vector3(.68f, -.15f, .72f);
                    else
                    {
                        float baseCurl = 30f + (finger - 1) * 10f;
                        float curl = (baseCurl + (joint >= 1 ? 31f + finger : 0f) + (joint == 2 ? 22f + finger * 2f : 0f)) * Mathf.Deg2Rad;
                        ray = new Vector3(Mathf.Sin(curl), (2.5f - finger) * .045f, Mathf.Cos(curl));
                    }
                    TurnFinger(i, palm * ray);
                }
            }

            public void OpenFingers(Quaternion aim)
            {
                for(int i=0;i<_fingers.Length;i++)
                {
                    var joint=_fingers[i];if(!joint)continue;
                    int finger=i/3,link=i%3;
                    var ray=finger==0 ? new Vector3(.76f,-.12f-link*.08f,.55f) :
                        new Vector3(.18f+(2-finger)*.096f,.32f-link*.33f,.96f);
                    TurnFinger(i, aim * ray);
                }
            }
            public void PoseFingers(Quaternion aim, bool left, bool wrap, bool pistolSupport = false, bool longGunGrip = false)
            {
                for (int i=0; i<_fingers.Length; i++)
                {
                    var joint = _fingers[i];
                    if (!joint) continue;
                    int finger = i/3, link = i%3;
                    Vector3 dir;
                    if (pistolSupport)
                    {
                        dir = finger == 0 ? new Vector3(link == 0 ? .12f : .03f, link == 0 ? .36f : -.06f, 1f) :
                            link == 0 ? new Vector3(.32f, .02f, 1f) :
                            link == 1 ? new Vector3(.96f, .05f, .20f) : new Vector3(.73f, .01f, -.70f);
                    }
                    else if (finger == 0)
                        dir = left ? (wrap ? new Vector3(.18f,link==0 ? .66f : .19f,1) :
                            link==0 ? new Vector3(.52f,.74f,.46f) : new Vector3(.10f,.45f,.88f))
                                   : (link==0 ? new Vector3(-.65f,.43f,.68f) : new Vector3(.03f,.13f,1));
                    else if (!left && finger == 1)
                        dir = _viewFrame ? link switch
                        {
                            0 => new Vector3(.04f,.24f,1f), 1 => new Vector3(-.26f,.08f,.96f),
                            _ => new Vector3(-.69f,-.20f,.68f)
                        } : new Vector3(-.06f,.17f,1);
                    else if (left && !wrap)
                        dir = link==0 ? new Vector3(.04f,1,-.06f) : link==1 ? new Vector3(-.83f,.55f,-.08f) : new Vector3(-1,-.3f,-.07f);
                    else if (longGunGrip)
                        // Cross the front of the grip, then curl back down its far side.
                        dir = link==0 ? new Vector3(-.95f,-.09f,.29f) : link==1 ? new Vector3(.16f,.02f,-.99f) : new Vector3(.84f,.12f,-.53f);
                    else
                    {
                        float side = left ? 1 : -1;
                        dir = link==0 ? new Vector3(.76f*side,-.16f,.62f) :
                              link==1 ? new Vector3(.95f*side,-.08f,-.32f) : new Vector3(.10f*side,.04f,-1);
                    }
                    TurnFinger(i, aim * dir);
                }
            }
        }
    }
}
