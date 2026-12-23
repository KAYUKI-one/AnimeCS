using System.Collections.Generic;
using Unity.Animations.SpringBones;
using UnityEngine;

namespace StylizedCharacters
{
    // The generated rigs use their skinned segment's actual affine frame. The package's
    // standalone manager still owns rigs that ship with an authored spring setup.
    internal sealed class SecondaryMotionSolver
    {
        internal sealed class Joint
        {
            internal SpringBone Spring;
            internal SecondaryMotionProfile.SpringSettings Settings;
            internal Quaternion Rest;
            internal Vector3 LocalTip;
            internal int Parent = -1, Root;
            internal int ChainDepth = 1;
            internal int DepthFromRoot;
            internal float Reach;
            internal bool Degenerate;
            internal bool IsHair;
            internal bool IsSkirt;
            internal Matrix4x4 OldParent, NewParent, Frame;
            internal Vector3 OldPosition, NewPosition, OldScale, NewScale;
            internal Vector3 Tip, Velocity;
            internal Quaternion Previous, Solved, Displayed;
            internal Contact[] Contacts;
            internal float[] ContactMarginScale;
            internal float[] MidpointMarginScale;
            internal PlaneContact[] Planes;
            internal RadialLimit Radial;
            internal float MinRadialRadius;
            internal float FrontSectorWeight;
            internal sbyte LiftLegSide;
            internal Vector3 RestLocalRadialDir;
            internal readonly List<(Joint joint, Vector3 separation)> Neighbors = new();
            internal Vector3 DisplayedTip => Spring.transform.TransformPoint(LocalTip);
        }

        /// <summary>
        /// Bone-parented planar limit (KawaiiPhysics PlanarLimit pattern).
        /// Strictly prevents front bangs from penetrating the face/eyes and back hair/capes from slicing through the torso.
        /// </summary>
        internal sealed class PlaneContact
        {
            private readonly Transform _owner;
            private readonly Vector3 _localPoint;
            private readonly Vector3 _localNormal;
            private Matrix4x4 _previous, _current, _frame;

            internal PlaneContact(Transform owner, Vector3 localPoint, Vector3 localNormal)
            {
                _owner = owner;
                _localPoint = localPoint;
                _localNormal = localNormal.normalized;
            }

            internal void Capture(bool reset)
            {
                if (_owner == null) return;
                _previous = reset ? _owner.localToWorldMatrix : _current;
                _current = _owner.localToWorldMatrix;
            }

            internal void Sample(float fraction)
            {
                if (_owner == null) return;
                _frame = Blend(_previous, _current, fraction);
            }

            internal Vector3 Push(Vector3 point, float radius)
            {
                if (_owner == null) return Vector3.zero;
                var origin = _frame.MultiplyPoint3x4(_localPoint);
                var normal = _frame.MultiplyVector(_localNormal);
                float nLen = normal.magnitude;
                if (nLen <= 1e-6f) return Vector3.zero;
                normal /= nLen;
                float signed = Vector3.Dot(point - origin, normal);
                float depth = radius - signed;
                return depth > 0f ? normal * depth : Vector3.zero;
            }
        }

        internal sealed class RadialLimit
        {
            private readonly Transform _anchor;
            private readonly Vector3 _localUp;
            private Matrix4x4 _previous, _current, _frame, _inverse;

            internal RadialLimit(Transform anchor, Vector3 worldUp)
            {
                _anchor = anchor;
                var up = anchor != null ? anchor.InverseTransformDirection(worldUp) : Vector3.up;
                _localUp = up.sqrMagnitude > 1e-6f ? up.normalized : Vector3.up;
            }

            internal void Capture(bool reset)
            {
                if (_anchor == null) return;
                var matrix = _anchor.localToWorldMatrix;
                _previous = reset ? matrix : _current;
                _current = matrix;
            }

            internal void Sample(float fraction)
            {
                if (_anchor == null) return;
                _frame = Blend(_previous, _current, fraction);
                _inverse = _frame.inverse;
            }

            internal Vector3 PushOutward(Vector3 worldPoint, float minHorizontalRadius)
            {
                if (_anchor == null) return Vector3.zero;
                var radial = _inverse.MultiplyPoint3x4(worldPoint);
                radial -= _localUp * Vector3.Dot(radial, _localUp);
                float distance = radial.magnitude;
                return distance > 1e-5f && distance < minHorizontalRadius
                    ? _frame.MultiplyVector(radial * ((minHorizontalRadius - distance) / distance))
                    : Vector3.zero;
            }

            internal Vector3 OutwardDirection(Vector3 worldPoint)
            {
                if (_anchor == null) return Vector3.forward;
                var radial = _inverse.MultiplyPoint3x4(worldPoint);
                radial -= _localUp * Vector3.Dot(radial, _localUp);
                var outward = _frame.MultiplyVector(radial).normalized;
                return outward == Vector3.zero ? Vector3.forward : outward;
            }
        }

        internal sealed class SkirtLiftDriver
        {
            private readonly Transform _hips, _leftThigh, _rightThigh;
            private readonly Transform _leftChild, _rightChild;
            private readonly Vector3 _hipsForwardLocal, _hipsDownLocal;
            private readonly float _leftRestAngle, _rightRestAngle;

            internal float LeftLift01 { get; private set; }
            internal float RightLift01 { get; private set; }
            internal Vector3 HipsForward { get; private set; }
            internal Vector3 HipsUp { get; private set; }

            internal SkirtLiftDriver(Transform hips, Transform leftThigh, Transform rightThigh)
            {
                _hips = hips;
                _leftThigh = leftThigh;
                _rightThigh = rightThigh;
                _leftChild = leftThigh.childCount > 0 ? leftThigh.GetChild(0) : null;
                _rightChild = rightThigh.childCount > 0 ? rightThigh.GetChild(0) : null;
                var animator = hips.GetComponentInParent<Animator>();
                var character = animator ? animator.transform : hips;
                _hipsForwardLocal = hips.InverseTransformDirection(character.forward).normalized;
                _hipsDownLocal = hips.InverseTransformDirection(-character.up).normalized;
                _leftRestAngle = ForwardAngle(leftThigh, _leftChild);
                _rightRestAngle = ForwardAngle(rightThigh, _rightChild);
            }

            internal void Sample()
            {
                HipsForward = _hips.TransformDirection(_hipsForwardLocal);
                HipsUp = _hips.TransformDirection(-_hipsDownLocal);
                LeftLift01 = Lift(_leftThigh, _leftChild, _leftRestAngle);
                RightLift01 = Lift(_rightThigh, _rightChild, _rightRestAngle);
            }

            private float ForwardAngle(Transform thigh, Transform child)
            {
                var direction = child != null ? child.position - thigh.position : -thigh.up;
                var local = _hips.InverseTransformDirection(direction).normalized;
                // Project into the sagittal plane so opening the leg sideways does not lift the skirt.
                return Mathf.Atan2(Vector3.Dot(local, _hipsForwardLocal), Vector3.Dot(local, _hipsDownLocal)) * Mathf.Rad2Deg;
            }

            private float Lift(Transform thigh, Transform child, float restAngle)
            {
                if (thigh == null) return 0f;
                float degrees = Mathf.Clamp(Mathf.DeltaAngle(restAngle, ForwardAngle(thigh, child)), 0f, 55f);
                return Mathf.Clamp01((degrees - 4f) / 38f);
            }
        }

        internal sealed class Contact
        {
            private readonly Behaviour _collider;
            private readonly float _height, _radius;
            private float _localRadiusScale;
            private Matrix4x4 _previous, _current, _frame, _inverse;
            private bool _active;

            internal Contact(SpringCapsuleCollider capsule) : this(capsule, capsule.height, capsule.radius) { }
            internal Contact(SpringSphereCollider sphere) : this(sphere, 0, sphere.radius) { }

            private Contact(Behaviour collider, float height, float radius)
            {
                _collider = collider;
                _height = height;
                _radius = radius;
            }

            internal void Capture(bool reset)
            {
                _previous = reset ? _collider.transform.localToWorldMatrix : _current;
                _current = _collider.transform.localToWorldMatrix;
                _active = _collider.isActiveAndEnabled;
            }

            internal void Sample(float fraction)
            {
                _frame = Blend(_previous, _current, fraction);
                _inverse = _frame.inverse;
                // The inverse Frobenius norm bounds world-to-local stretch even on scaled rigs.
                _localRadiusScale = Mathf.Sqrt(_inverse.MultiplyVector(Vector3.right).sqrMagnitude +
                    _inverse.MultiplyVector(Vector3.up).sqrMagnitude + _inverse.MultiplyVector(Vector3.forward).sqrMagnitude);
            }

            /// <summary>
            /// Measures signed rest-pose distance (in collider local units) so joints authored right against the face/chest
            /// never fight their own collider at idle (eliminates perpetual idle micro-jitter!).
            /// </summary>
            internal float CalibrateScale(Vector3 restPoint, float boneRadius, float minFloor = 0.45f)
            {
                if (!_active || _radius <= 1e-5f) return 1f;
                var local = _inverse.MultiplyPoint3x4(restPoint);
                var center = new Vector3(0, Mathf.Clamp(local.y, 0, _height), 0);
                var offset = local - center;
                float distance = offset.magnitude;
                var normal = distance > 1e-5f ? offset / distance : Vector3.right;
                float metersPerUnit = _frame.MultiplyVector(normal).magnitude;
                if (metersPerUnit <= 1e-6f) return 1f;
                float boneLocalRadius = boneRadius / metersPerUnit;
                float totalRequired = _radius + boneLocalRadius;
                if (distance >= totalRequired) return 1f;
                // Authored rest pose sits closer than the generic collider radius: smoothly trim only this pair's margin
                // to rest distance minus a tiny 1.5mm buffer so it glides cleanly without jittering at rest!
                float allowed = Mathf.Max(_radius * minFloor, distance - boneLocalRadius - (0.0015f / metersPerUnit));
                return Mathf.Clamp(allowed / _radius, minFloor, 1f);
            }

            internal Vector3 Push(Vector3 point, float radius, Vector3 fallback, float radiusScale = 1f)
            {
                if (!_active) return Vector3.zero;
                var local = _inverse.MultiplyPoint3x4(point);
                var center = new Vector3(0, Mathf.Clamp(local.y, 0, _height), 0);
                var offset = local - center;
                float effectiveRadius = _radius * radiusScale;
                float bound = effectiveRadius + radius * _localRadiusScale;
                float distanceSq = offset.sqrMagnitude;
                if (distanceSq >= bound * bound) return Vector3.zero;
                float distance = Mathf.Sqrt(distanceSq);
                var normal = distance > 1e-5f ? offset / distance : _inverse.MultiplyVector(fallback).normalized;
                if (normal == Vector3.zero) normal = Vector3.right;
                var outward = _frame.MultiplyVector(normal);
                float metersPerUnit = outward.magnitude;
                float depth = (effectiveRadius - distance) * metersPerUnit + radius;
                return depth > 0 && metersPerUnit > 1e-6f ? outward * (depth / metersPerUnit) : Vector3.zero;
            }
        }

        private readonly List<Joint> _joints;
        private readonly List<Contact> _contacts;
        private readonly List<PlaneContact> _planes;
        private readonly List<RadialLimit> _radials;
        private readonly SkirtLiftDriver _skirtLift;
        private readonly Transform _characterRoot;
        private Vector3 _oldRootPosition, _newRootPosition, _simulatedRootPosition;
        private float _accumulator, _age;

        internal SecondaryMotionSolver(List<Joint> joints, List<Contact> contacts, List<PlaneContact> planes = null,
            List<RadialLimit> radials = null, SkirtLiftDriver skirtLift = null)
        {
            _joints = joints;
            _contacts = contacts;
            _planes = planes ?? new List<PlaneContact>(0);
            _radials = radials ?? new List<RadialLimit>(0);
            _skirtLift = skirtLift;
            _characterRoot = joints[0].Spring.GetComponentInParent<Animator>().transform;
            CalibrateRestPose();
        }

        private void CalibrateRestPose()
        {
            foreach (var contact in _contacts)
            {
                contact.Capture(true);
                contact.Sample(1f);
            }
            foreach (var plane in _planes)
            {
                plane.Capture(true);
                plane.Sample(1f);
            }
            foreach (var joint in _joints)
            {
                var bone = joint.Spring.transform;
                float worldLen = Vector3.Distance(bone.position, joint.DisplayedTip);
                // Tiny dummy/zero-length bones (< 1.2cm) amplify sub-millimetre corrections into huge jitter rotations.
                joint.Degenerate = worldLen < 0.012f;
                joint.ContactMarginScale = new float[joint.Contacts.Length];
                var restTip = joint.DisplayedTip;
                // A long strand can cross a thigh or shoulder with both endpoints outside the capsule.
                if (worldLen >= .06f && joint.Contacts.Length > 0)
                    joint.MidpointMarginScale = new float[joint.Contacts.Length];
                var midpoint = (bone.position + restTip) * .5f;
                float floor = joint.IsSkirt ? 0.78f : 0.45f;
                for (int i = 0; i < joint.Contacts.Length; i++)
                {
                    joint.ContactMarginScale[i] = joint.Contacts[i].CalibrateScale(restTip, joint.Spring.radius, floor);
                    if (joint.MidpointMarginScale != null)
                        joint.MidpointMarginScale[i] = joint.Contacts[i].CalibrateScale(midpoint, joint.Spring.radius, floor);
                }
            }
        }

        internal void Reset(bool preservePose)
        {
            _age = _accumulator = 0;
            _settled = false;
            foreach (var joint in _joints)
            {
                if (!preservePose) joint.Displayed = Quaternion.identity;
                joint.Spring.transform.localRotation = joint.Rest * joint.Displayed;
            }
            Capture(true);
            foreach (var joint in _joints)
            {
                joint.Tip = joint.DisplayedTip;
                joint.Velocity = Vector3.zero;
                joint.Previous = joint.Solved = joint.Displayed;
                joint.Spring.SetExternalPoseTip(joint.Tip);
            }
        }

        // Distant garments follow the animated skeleton without collision projection. A settled
        // rig needs no more transform writes until the camera returns or the actor is reset.
        private bool _settled;
        internal void Relax(float elapsed)
        {
            if (_settled) return;
            _settled = true;
            float turn = 100f * elapsed;
            foreach (var joint in _joints)
            {
                joint.Displayed = Quaternion.RotateTowards(joint.Displayed, Quaternion.identity, turn);
                joint.Spring.transform.localRotation = joint.Rest * joint.Displayed;
                joint.Spring.SetExternalPoseTip(joint.DisplayedTip);
                if (joint.Displayed != Quaternion.identity) _settled = false;
            }
        }

        internal void Advance(float elapsed, float step, int iterations, float fadeSeconds, Vector3 gravity)
        {
            Capture(false);
            float timeToStep = step - _accumulator;
            _accumulator += elapsed;
            while (_accumulator + 1e-6f >= step)
            {
                _age += step;
                float weight = fadeSeconds > 0 ? Mathf.Clamp01(_age / fadeSeconds) : 1f;
                Simulate(step, Mathf.Clamp01(timeToStep / elapsed), iterations, gravity, weight);
                timeToStep += step;
                _accumulator = Mathf.Max(0, _accumulator - step);
            }

            // Interpolate the local spring rotations, then project them cleanly against this render pose.
            Sample(1f);
            float alpha = _accumulator / step;
            float renderWeight = fadeSeconds > 0 ? Mathf.Clamp01((_age + _accumulator) / fadeSeconds) : 1f;
            float displaySmooth = 1f - Mathf.Exp(-28f * Mathf.Max(0.001f, elapsed));
            foreach (var joint in _joints)
            {
                var bone = joint.Spring.transform;
                if (joint.Degenerate)
                {
                    joint.Displayed = Quaternion.identity;
                    bone.localRotation = joint.Rest;
                    joint.Spring.SetExternalPoseTip(joint.DisplayedTip);
                    continue;
                }
                var parent = bone.parent ? bone.parent.localToWorldMatrix : Matrix4x4.identity;
                var restFrame = parent * Matrix4x4.TRS(bone.localPosition, joint.Rest, Vector3.one);
                var rotation = Quaternion.Slerp(joint.Previous, joint.Solved, alpha);
                // Smooth the free swing first. Filtering after projection pulls the rendered tip back into the body.
                float angleDelta = Quaternion.Angle(joint.Displayed, rotation);
                float follow = Mathf.SmoothStep(displaySmooth, 1f, Mathf.InverseLerp(.5f, 2f, angleDelta));
                rotation = Quaternion.Slerp(joint.Displayed, rotation, follow);
                joint.Displayed = Constrain(joint, restFrame, Vector3.Scale(bone.localScale, joint.LocalTip),
                    rotation, joint.Displayed, elapsed, iterations, renderWeight, out _);
                bone.localRotation = joint.Rest * joint.Displayed;
                joint.Spring.SetExternalPoseTip(joint.DisplayedTip);
            }
        }

        private void Capture(bool reset)
        {
            var rootPosition = _characterRoot.position;
            _oldRootPosition = reset ? rootPosition : _newRootPosition;
            _newRootPosition = rootPosition;
            if (reset) _simulatedRootPosition = rootPosition;
            foreach (var contact in _contacts) contact.Capture(reset);
            foreach (var plane in _planes) plane.Capture(reset);
            foreach (var radial in _radials) radial.Capture(reset);
            foreach (var joint in _joints)
            {
                var bone = joint.Spring.transform;
                var parent = bone.parent ? bone.parent.localToWorldMatrix : Matrix4x4.identity;
                joint.OldParent = reset ? parent : joint.NewParent;
                joint.NewParent = parent;
                joint.OldPosition = reset ? bone.localPosition : joint.NewPosition;
                joint.NewPosition = bone.localPosition;
                joint.OldScale = reset ? bone.localScale : joint.NewScale;
                joint.NewScale = bone.localScale;
            }
        }

        private void Sample(float fraction)
        {
            foreach (var contact in _contacts) contact.Sample(fraction);
            foreach (var plane in _planes) plane.Sample(fraction);
            foreach (var radial in _radials) radial.Sample(fraction);
            _skirtLift?.Sample();
        }

        private void Simulate(float step, float fraction, int iterations, Vector3 gravity, float weight)
        {
            Sample(fraction);
            var rootPosition = Vector3.LerpUnclamped(_oldRootPosition, _newRootPosition, fraction);
            var horizontalRootDelta = rootPosition - _simulatedRootPosition;
            horizontalRootDelta.y = 0f;
            _simulatedRootPosition = rootPosition;
            foreach (var joint in _joints)
            {
                var parent = joint.Parent >= 0 ? _joints[joint.Parent].Frame : Blend(joint.OldParent, joint.NewParent, fraction);
                var position = Vector3.LerpUnclamped(joint.OldPosition, joint.NewPosition, fraction);
                var scale = Vector3.LerpUnclamped(joint.OldScale, joint.NewScale, fraction);
                if (joint.Degenerate)
                {
                    joint.Previous = joint.Solved = Quaternion.identity;
                    joint.Frame = parent * Matrix4x4.TRS(position, joint.Rest, scale);
                    joint.Tip = joint.Frame.MultiplyPoint3x4(joint.LocalTip);
                    joint.Velocity = Vector3.zero;
                    continue;
                }
                var tip = Vector3.Scale(scale, joint.LocalTip);
                var unscaledFrame = parent * Matrix4x4.TRS(position, joint.Rest, Vector3.one);
                var carried = unscaledFrame.MultiplyPoint3x4(joint.Solved * tip);
                var restTip = unscaledFrame.MultiplyPoint3x4(tip);
                var spring = joint.Settings;
                float travel = spring.travelSpeed * step;
                float retention = Mathf.Pow(1 - spring.dampingAt60Hz, step * 60f);
                // KawaiiPhysics WorldDamping: softly damp sudden root-space displacement impulses so turns stay smooth & weighty.
                var rawInertial = joint.Tip - carried;
                const float worldDamping = 0.72f;
                var inertial = Vector3.ClampMagnitude(rawInertial * worldDamping, travel);
                if (joint.IsSkirt)
                {
                    // Compare the capped impulses in moving and stationary root frames, even during a fast strafe.
                    var rootRelative = Vector3.ClampMagnitude((rawInertial + horizontalRootDelta) * worldDamping, travel);
                    inertial.x = Mathf.LerpUnclamped(rootRelative.x, inertial.x, .4f);
                    inertial.z = Mathf.LerpUnclamped(rootRelative.z, inertial.z, .4f);
                }
                inertial *= spring.inertia;
                var forces = (gravity * weight + spring.stiffness * (restTip - carried)) * (step * step);
                var predicted = carried + Vector3.ClampMagnitude(joint.Velocity * (retention * step) + inertial * weight + forces, travel);
                float neighborPull = joint.IsHair ? 0.14f : 0.16f;
                foreach (var (neighbor, separation) in joint.Neighbors)
                {
                    var root = _joints[joint.Root];
                    float spacing = Blend(root.OldParent, root.NewParent, fraction).MultiplyVector(separation).magnitude;
                    var offset = predicted - neighbor.Tip;
                    float distance = offset.magnitude;
                    if (distance > 1e-5f)
                        predicted -= offset * (neighborPull * (distance - Mathf.Clamp(distance, spacing * .74f, spacing * 1.28f)) / distance) * weight;
                }
                if (joint.IsSkirt && joint.FrontSectorWeight > 0.01f && _skirtLift != null)
                {
                    float lift = joint.LiftLegSide > 0 ? _skirtLift.LeftLift01
                        : joint.LiftLegSide < 0 ? _skirtLift.RightLift01
                        : Mathf.Max(_skirtLift.LeftLift01, _skirtLift.RightLift01);
                    if (lift > 0.001f)
                    {
                        var outward = joint.Radial != null ? joint.Radial.OutwardDirection(restTip) : _skirtLift.HipsForward;
                        // Subtle forward clearance only — let gravity keep the skirt hem draped naturally instead of flaring upward.
                        predicted += (outward * 0.95f + _skirtLift.HipsUp * 0.05f) *
                            (lift * joint.FrontSectorWeight * 0.012f * weight);
                    }
                }
                var aim = Aim(unscaledFrame.inverse, tip, predicted, joint.Solved);
                joint.Previous = joint.Solved;
                joint.Solved = Constrain(joint, unscaledFrame, tip, aim, joint.Solved, step, iterations, weight, out var contactNormal);
                joint.Frame = parent * Matrix4x4.TRS(position, joint.Rest * joint.Solved, scale);
                joint.Tip = joint.Frame.MultiplyPoint3x4(joint.LocalTip);
                var vel = Vector3.ClampMagnitude(joint.Tip - carried, travel);
                if (contactNormal.sqrMagnitude > 1e-6f)
                {
                    // Smooth surface sliding (like Genshin / WuWa / Magica Cloth): remove only inward velocity, keep soft tangent glide!
                    float vn = Vector3.Dot(vel, contactNormal);
                    if (vn < 0f) vel -= contactNormal * vn;
                    vel *= 0.80f;
                }
                // Store m/s so a change between full and half-rate simulation preserves momentum.
                joint.Velocity = vel / step;
            }
        }

        private static Quaternion Constrain(Joint joint, Matrix4x4 frame, Vector3 localTip, Quaternion aim,
            Quaternion previous, float elapsed, int iterations, float weight, out Vector3 contactNormal)
        {
            contactNormal = Vector3.zero;
            var inverse = frame.inverse;
            float maxTurn = Mathf.Min(6.5f, joint.Settings.angularSpeed * elapsed);
            // Each joint can move the tips of every segment downstream. Share the
            // displacement allowance across the chain to bound that combined motion.
            if (joint.Reach > 1e-5f)
                maxTurn = Mathf.Min(maxTurn, Mathf.Rad2Deg * joint.Settings.travelSpeed * elapsed / joint.Reach);
            float swing = joint.Settings.swingDegrees;
            float collisionSwing;
            if (joint.IsSkirt)
            {
                // Divide the angular allowance along a chain so several small bends still drape.
                float chainShare = 1f / (1f + .35f * joint.DepthFromRoot);
                collisionSwing = Mathf.Lerp(Mathf.Min(swing * 1.05f, 13f), Mathf.Min(swing * 1.25f, 20f),
                    joint.FrontSectorWeight) * chainShare;
                swing = Mathf.Min(swing, collisionSwing * .85f);
            }
            else collisionSwing = Mathf.Max(swing * 1.25f, swing + 6f);
            Quaternion Limit(Quaternion target, float swingLimit) => Quaternion.RotateTowards(previous,
                Quaternion.RotateTowards(Quaternion.identity, target, swingLimit), maxTurn);
            var rotation = Limit(aim, swing);
            var tip = frame.MultiplyPoint3x4(rotation * localTip);
            var pivot = frame.MultiplyPoint3x4(Vector3.zero);
            var fallback = frame.MultiplyVector(Vector3.right);
            var best = rotation;
            float bestDepth = float.PositiveInfinity;
            for (int i = 0; i <= iterations; i++)
            {
                // Accumulate simultaneous pushes from overlapping body colliders (chest + shoulder + arm)
                // instead of ping-ponging between one collider and another at 60-120Hz!
                var pushSum = Vector3.zero;
                float maxSingleSq = 0f;
                int hits = 0;
                var midpoint = (pivot + tip) * .5f;
                for (int c = 0; c < joint.Contacts.Length; c++)
                {
                    var contact = joint.Contacts[c];
                    var correction = contact.Push(tip, joint.Spring.radius, fallback, joint.ContactMarginScale[c]);
                    float sq = correction.sqrMagnitude;
                    if (joint.MidpointMarginScale != null)
                    {
                        var middle = contact.Push(midpoint, joint.Spring.radius, fallback, joint.MidpointMarginScale[c]);
                        // The midpoint has half the lever arm. Use only the stronger correction per collider.
                        if (middle.sqrMagnitude * 4f > sq)
                        {
                            correction = middle * 2f;
                            sq = correction.sqrMagnitude;
                        }
                    }
                    if (sq > 1e-10f)
                    {
                        pushSum += correction;
                        if (sq > maxSingleSq) maxSingleSq = sq;
                        hits++;
                    }
                }
                // KawaiiPhysics planar limits (Face barrier for front bangs; torso barrier for back hair/capes)
                if (joint.Planes != null)
                {
                    for (int p = 0; p < joint.Planes.Length; p++)
                    {
                        var correction = joint.Planes[p].Push(tip, joint.Spring.radius * 0.5f);
                        float sq = correction.sqrMagnitude;
                        if (sq > 1e-10f)
                        {
                            pushSum += correction;
                            if (sq > maxSingleSq) maxSingleSq = sq;
                            hits++;
                        }
                    }
                }
                if (joint.Radial != null && joint.MinRadialRadius > 1e-4f)
                {
                    var radialPush = joint.Radial.PushOutward(tip, joint.MinRadialRadius);
                    float sq = radialPush.sqrMagnitude;
                    if (sq > 1e-10f)
                    {
                        pushSum += radialPush;
                        if (sq > maxSingleSq) maxSingleSq = sq;
                        hits++;
                    }
                }
                float depth = maxSingleSq;
                if (depth < bestDepth)
                {
                    best = rotation;
                    bestDepth = depth;
                }
                if (hits == 0 || depth < 1e-10f || weight <= 0) break;
                float maxPushLen = Mathf.Sqrt(maxSingleSq) * 1.04f;
                var blendedPush = Vector3.ClampMagnitude(pushSum, maxPushLen);
                if (contactNormal.sqrMagnitude < 1e-6f && blendedPush.sqrMagnitude > 1e-10f)
                    contactNormal = blendedPush.normalized;
                // Damped 0.88x projection with collision swing headroom cleanly clears kicking thighs with zero bounce!
                rotation = Limit(Aim(inverse, localTip, tip + blendedPush * (0.88f * weight), rotation), collisionSwing);
                tip = frame.MultiplyPoint3x4(rotation * localTip);
            }
            return best;
        }

        private static Quaternion Aim(Matrix4x4 inverse, Vector3 restDirection, Vector3 tip, Quaternion fallback)
        {
            var direction = inverse.MultiplyPoint3x4(tip);
            float length = direction.sqrMagnitude;
            return length > 1e-10f && float.IsFinite(length)
                ? Quaternion.FromToRotation(restDirection, direction) : fallback;
        }

        private static Matrix4x4 Blend(Matrix4x4 from, Matrix4x4 to, float fraction)
        {
            if (fraction >= 1) return to;
            var matrix = new Matrix4x4();
            for (int i = 0; i < 4; i++) matrix.SetColumn(i, Vector4.LerpUnclamped(from.GetColumn(i), to.GetColumn(i), fraction));
            return matrix;
        }
    }
}
