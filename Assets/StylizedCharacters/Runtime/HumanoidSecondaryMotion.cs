using System;
using System.Collections.Generic;
using Unity.Animations.SpringBones;
using UnityEngine;

namespace StylizedCharacters
{
    /// <summary>Runs cosmetic hair and garment constraints after the character's final animated pose.</summary>
    [RequireComponent(typeof(Animator)), DisallowMultipleComponent, DefaultExecutionOrder(1000)]
    public sealed partial class HumanoidSecondaryMotion : MonoBehaviour
    {
        public const float BodyClearance = .024f;
        [Tooltip("Optional roots of skinned chains with arbitrary bone names. Each terminal child is the segment tip.")]
        [SerializeField] private Transform[] hairRoots = Array.Empty<Transform>();
        [SerializeField] private Transform[] clothRoots = Array.Empty<Transform>();
        [SerializeField, HideInInspector] private Transform[] hairJoints = Array.Empty<Transform>();
        [SerializeField, HideInInspector] private Transform[] clothJoints = Array.Empty<Transform>();
        [SerializeField, Range(0, 1)] private float hairMotion = .62f;
        [SerializeField, Range(0, 1)] private float clothMotion = .48f;
        [SerializeField, Range(0, 80)] private float hairSwingDegrees = 17f;
        [SerializeField, Range(0, 60)] private float clothSwingDegrees = 10f;
        [SerializeField] private Vector3 gravity = new Vector3(0, -.75f, 0);
        [SerializeField] private SecondaryMotionProfile profile;

        private readonly List<SecondaryMotionSolver.Joint> _joints = new();
        private Animator _animator;
        private SecondaryMotionSolver _solver;
        private List<SecondaryMotionSolver.RadialLimit> _radials;
        private SecondaryMotionSolver.RadialLimit _hipsRadial;
        private SecondaryMotionSolver.SkirtLiftDriver _skirtLift;
        private bool _reset = true;
        private bool _preservePose;
        private Vector3 _previousPosition;
        private Quaternion _previousRotation;
        private Transform _viewCamera;
        private Renderer[] _viewRenderers;
        private float _invisibleSeconds;
        private bool _resting;
        private bool _halfRate;
        public int JointCount => _joints.Count;

        /// <summary>Presentation-only components suitable for an isolated imported visual.</summary>
        public static bool IsVisualBehaviour(MonoBehaviour component) =>
            component is HumanoidSecondaryMotion || component is SpringBone || component is SpringManager ||
            component is SpringCapsuleCollider || component is SpringSphereCollider || component is SpringPanelCollider;

        public static HumanoidSecondaryMotion Attach(GameObject model) => Attach(model, null);

        public static HumanoidSecondaryMotion Attach(GameObject model, SecondaryMotionProfile fallbackProfile)
        {
            if (!model) return null;
            var animator = model.GetComponentInChildren<Animator>(true);
            if (!animator || !animator.avatar || !animator.isHuman) return null;
            var existing = animator.GetComponent<HumanoidSecondaryMotion>();
            if (existing)
            {
                if (existing._solver == null && !existing.profile) existing.profile = fallbackProfile;
                existing.enabled = true;
                return existing;
            }
            if (animator.GetComponentInChildren<SpringManager>(true)) return null;
            foreach (var bone in animator.GetComponentsInChildren<Transform>(true))
                if (IsExportedJoint(bone))
                {
                    var motion = animator.gameObject.AddComponent<HumanoidSecondaryMotion>();
                    motion.profile = fallbackProfile;
                    return motion;
                }
            return null;
        }

        private static bool IsExportedJoint(Transform node) => node.childCount > 0 &&
            (node.name.StartsWith("SpringHair_", StringComparison.Ordinal) ||
             node.name.StartsWith("SpringCloth_", StringComparison.Ordinal));

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            if (!_animator || !_animator.isHuman) return;

            _radials = new List<SecondaryMotionSolver.RadialLimit>();
            var hips = _animator.GetBoneTransform(HumanBodyBones.Hips);
            if (hips == null) return;

            _hipsRadial = new SecondaryMotionSolver.RadialLimit(hips, transform.up);
            _radials.Add(_hipsRadial);
            var leftThigh = _animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            var rightThigh = _animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            if (leftThigh && rightThigh)
                _skirtLift = new SecondaryMotionSolver.SkirtLiftDriver(hips, leftThigh, rightThigh);
        }

        private void Start()
        {
            if (!_animator || !_animator.isHuman) { enabled = false; return; }
            // An imported rig with its own authored solver has one owner.
            if (GetComponentInChildren<SpringManager>(true)) { enabled = false; return; }
            var palette = GetComponentsInChildren<Transform>(true);
            var upper = new List<SpringCapsuleCollider>();
            var lower = new List<SpringCapsuleCollider>();
            var chest = _animator.GetBoneTransform(HumanBodyBones.Chest) ? HumanBodyBones.Chest : HumanBodyBones.Spine;
            AddCapsule(chest, HumanBodyBones.Neck, .35f, upper, BodyClearance);
            AddCapsule(HumanBodyBones.Hips, chest, .39f, lower, BodyClearance);
            upper.AddRange(lower);
            // Full anime upper-arm & deltoid coverage so off-shoulder sleeves, chains, and side hair never clip through arms!
            AddCapsule(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, .22f, upper, BodyClearance * .65f);
            AddCapsule(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, .22f, upper, BodyClearance * .65f);
            AddCapsule(HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, .38f, upper, BodyClearance * .50f, name: "LeftDeltoid");
            AddCapsule(HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, .38f, upper, BodyClearance * .50f, name: "RightDeltoid");
            int thighStart = lower.Count;
            AddCapsule(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, .185f, lower, .015f, forwardOffset: .04f);
            AddCapsule(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, .185f, lower, .015f, forwardOffset: .04f);
            for (int i = thighStart; i < lower.Count; i++) upper.Add(lower[i]);
            AddCapsule(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, .155f, lower, BodyClearance * .60f);
            AddCapsule(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, .155f, lower, BodyClearance * .60f);
            AddCapsule(HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, .14f, upper);
            AddCapsule(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, .14f, upper);
            AddCapsule(chest, HumanBodyBones.Neck, .28f, upper, name: "Back", forwardOffset: -.23f);
            AddBackpackContacts(palette, upper);
            // Front upper chest / clavicle guard so long front hair & braids never clip into the chest/collar while running!
            AddCapsule(chest, HumanBodyBones.Neck, .34f, upper, BodyClearance * 1.15f, name: "FrontChest", forwardOffset: .24f);
            AddCapsule(HumanBodyBones.Neck, HumanBodyBones.Head, .42f, upper, BodyClearance, name: "NeckGuard");
            var hips = _animator.GetBoneTransform(HumanBodyBones.Hips);
            var leftHip = _animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            var rightHip = _animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            if (hips && leftHip && rightHip)
            {
                var left = hips.InverseTransformPoint(leftHip.position);
                var right = hips.InverseTransformPoint(rightHip.position);
                var offset = hips.InverseTransformVector(-transform.forward *
                    (Vector3.Distance(leftHip.position, rightHip.position) * .15f));
                AddCapsule("Pelvis", hips, left + offset, right + offset, .38f, lower, .014f);
            }
            var skirtColliders = lower.GetRange(thighStart, lower.Count - thighStart).ToArray();
            var upperColliders = upper.ToArray();
            var lowerColliders = lower.ToArray();
            var torsoAndLegs = new List<SpringCapsuleCollider>(upper);
            foreach (var collider in lower)
                if (!torsoAndLegs.Contains(collider)) torsoAndLegs.Add(collider);
            var coatColliders = torsoAndLegs.ToArray();
            var heads = new List<SpringSphereCollider>();
            var head = _animator.GetBoneTransform(HumanBodyBones.Head);
            var neck = _animator.GetBoneTransform(HumanBodyBones.Neck);
            if (head && neck)
            {
                var up = head.position - neck.position;
                float headScale = Mathf.Max(.06f, up.magnitude);
                var skull = new GameObject("Head spring collider").AddComponent<SpringSphereCollider>();
                skull.transform.SetParent(head, false);
                skull.transform.position = head.position + up * .52f;
                skull.radius = Mathf.Max(.001f, skull.transform.InverseTransformVector(up).magnitude * .82f);
                heads.Add(skull);

                // Dedicated face/cheek guard sphere so front bangs & side locks stay outside the face mesh during fast motion!
                var faceGuard = new GameObject("Face spring collider").AddComponent<SpringSphereCollider>();
                faceGuard.transform.SetParent(head, false);
                faceGuard.transform.position = head.position + up * .26f + transform.forward * (headScale * .28f);
                faceGuard.radius = Mathf.Max(.001f, faceGuard.transform.InverseTransformVector(up).magnitude * .66f);
                heads.Add(faceGuard);
            }
            // Shoulder spheres prevent side braids and back hair from clipping through deltoids/collar
            foreach (var shoulderBone in new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm })
            {
                var shoulder = _animator.GetBoneTransform(shoulderBone);
                if (!shoulder) continue;
                var guard = new GameObject(shoulderBone + " spring collider").AddComponent<SpringSphereCollider>();
                guard.transform.SetParent(shoulder, false);
                guard.transform.localPosition = Vector3.zero;
                guard.radius = Mathf.Max(.001f, guard.transform.InverseTransformVector(Vector3.one * .078f).magnitude / 1.732f);
                heads.Add(guard);
            }
            var headColliders = heads.ToArray();
            var automaticHair = new HashSet<Transform>(hairJoints);
            var automaticCloth = new HashSet<Transform>(clothJoints);
            var indices = new Dictionary<Transform, int>();
            var contacts = new List<SecondaryMotionSolver.Contact>();
            var planes = new List<SecondaryMotionSolver.PlaneContact>();
            var chestBone = _animator.GetBoneTransform(chest);
            SecondaryMotionSolver.PlaneContact torsoBackPlane = null;
            if (chestBone != null)
            {
                // KawaiiPhysics back barrier prevents long back hair / veils / capes from flipping forward through the torso!
                var localBackNormal = chestBone.InverseTransformDirection(-transform.forward).normalized;
                var localBackPoint = chestBone.InverseTransformPoint(chestBone.position - transform.forward * 0.045f);
                torsoBackPlane = new SecondaryMotionSolver.PlaneContact(chestBone, localBackPoint, localBackNormal);
                planes.Add(torsoBackPlane);
            }
            var capsuleContacts = new Dictionary<SpringCapsuleCollider, SecondaryMotionSolver.Contact>();
            foreach (var collider in coatColliders)
            {
                var contact = new SecondaryMotionSolver.Contact(collider);
                capsuleContacts.Add(collider, contact);
                contacts.Add(contact);
            }
            var sphereContacts = new SecondaryMotionSolver.Contact[heads.Count];
            for (int i = 0; i < heads.Count; i++)
            {
                sphereContacts[i] = new SecondaryMotionSolver.Contact(heads[i]);
                contacts.Add(sphereContacts[i]);
            }
            foreach (var node in palette)
            {
                if (node.childCount == 0 || node.name.EndsWith("_End", StringComparison.Ordinal)) continue;
                bool hair = node.name.StartsWith("SpringHair_", StringComparison.Ordinal) || BelongsTo(node, hairRoots) || automaticHair.Contains(node);
                if (!hair && !node.name.StartsWith("SpringCloth_", StringComparison.Ordinal) &&
                    !BelongsTo(node, clothRoots) && !automaticCloth.Contains(node)) continue;
                if (node.name.IndexOf("Skirt", StringComparison.OrdinalIgnoreCase) >= 0) hair = false;
                var settings = SettingsFor(node, hair);
                var spring = node.GetComponent<SpringBone>();
                if (!spring) spring = node.gameObject.AddComponent<SpringBone>();
                spring.radius = Mathf.Clamp(Vector3.Distance(node.position, node.GetChild(0).position) * settings.radiusScale, .008f, .022f);
                spring.stiffnessForce = settings.stiffness;
                spring.dragForce = settings.dampingAt60Hz;
                spring.springForce = Vector3.zero;
                // A cape can reach the shoulders and thighs during the same turn.
                bool aboveWaist = hips && Vector3.Dot(node.position - hips.position, transform.up) > 0;
                spring.capsuleColliders = hair ? upperColliders : aboveWaist ? coatColliders : lowerColliders;
                spring.sphereColliders = hair ? headColliders : Array.Empty<SpringSphereCollider>();
                spring.panelColliders = Array.Empty<SpringPanelCollider>();
                var joint = new SecondaryMotionSolver.Joint
                {
                    Spring = spring,
                    Rest = node.localRotation,
                    LocalTip = node.InverseTransformPoint(spring.ComputeChildPosition()),
                    Settings = settings,
                    IsHair = hair,
                    Root = _joints.Count
                };
                if (node.parent && indices.TryGetValue(node.parent, out int parentIndex))
                {
                    joint.Parent = parentIndex;
                    joint.Root = _joints[parentIndex].Root;
                    joint.DepthFromRoot = _joints[parentIndex].DepthFromRoot + 1;
                }
                indices.Add(node, _joints.Count);
                _joints.Add(joint);
            }
            if (_joints.Count == 0) { enabled = false; return; }
            var manager = gameObject.AddComponent<SpringManager>();
            manager.automaticUpdates = false;
            manager.enabled = false;
            manager.collideWithGround = false;
            manager.enableLengthLimits = manager.enableAngleLimits = false;
            MeasureChainReach();
            ConfigureHairZonesAndGradient(head, chestBone, hips, torsoBackPlane, planes);
            foreach (var joint in _joints)
            {
                var spring = joint.Spring;
                if (joint.IsSkirt)
                {
                    spring.capsuleColliders = skirtColliders;
                    spring.sphereColliders = Array.Empty<SpringSphereCollider>();
                }
                joint.Contacts = new SecondaryMotionSolver.Contact[spring.capsuleColliders.Length + spring.sphereColliders.Length];
                for (int i = 0; i < spring.capsuleColliders.Length; i++)
                    joint.Contacts[i] = capsuleContacts[spring.capsuleColliders[i]];
                if (spring.sphereColliders.Length > 0)
                    Array.Copy(sphereContacts, 0, joint.Contacts, spring.capsuleColliders.Length, sphereContacts.Length);
            }
            BindGarmentNeighbors();
            BindHairNeighbors(head);
            _solver = new SecondaryMotionSolver(_joints, contacts, planes, _radials, _skirtLift);
        }

        private enum HairZone { BackHair, SideLock, FrontBang }

        /// <summary>
        /// Geometrically classifies hair chains (FrontBang / SideLock / BackHair) in head-local space,
        /// attaches KawaiiPhysics planar barriers (preventing bangs from piercing eyes/face and back hair from crossing the torso),
        /// and applies a smooth root-to-tip stiffness/damping curve so hair tips glide coherently instead of twitching like spikes.
        /// </summary>
        private void ConfigureHairZonesAndGradient(
            Transform head, Transform chestBone, Transform hips,
            SecondaryMotionSolver.PlaneContact torsoBackPlane,
            List<SecondaryMotionSolver.PlaneContact> planes)
        {
            var leftLowerLeg = _animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            var rightLowerLeg = _animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            var leftFoot = _animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            var rightFoot = _animator.GetBoneTransform(HumanBodyBones.RightFoot);
            float rootY = transform.position.y;
            float lowerLegHeightLimit = rootY + (hips ? (hips.position.y - rootY) * .56f : .45f);

            var hasSpringChild = new bool[_joints.Count];
            for (int i = 0; i < _joints.Count; i++)
                if (_joints[i].Parent >= 0) hasSpringChild[_joints[i].Parent] = true;

            var zoneByRoot = new Dictionary<int, HairZone>();
            var facePlaneByRoot = new Dictionary<int, SecondaryMotionSolver.PlaneContact>();
            var frontBraidByRoot = new bool[_joints.Count];

            if (head != null)
            {
                var headPos = head.position;
                var fwd = transform.forward;
                var right = transform.right;
                foreach (var joint in _joints)
                {
                    if (!joint.IsHair || joint.Parent >= 0) continue;
                    var offset = joint.DisplayedTip - headPos;
                    float localFwd = Vector3.Dot(offset, fwd);
                    float localRight = Mathf.Abs(Vector3.Dot(offset, right));
                    var zone = localFwd > 0.015f && localRight < 0.090f ? HairZone.FrontBang
                        : localFwd > -0.025f ? HairZone.SideLock
                        : HairZone.BackHair;
                    zoneByRoot[joint.Root] = zone;

                    if (zone == HairZone.FrontBang)
                    {
                        // Anchor a Head-parented face barrier plane 4mm behind this bang's rest tip so it can sway sideways/outward
                        // cleanly without EVER penetrating backward into the eyes, nose, or cheeks!
                        var planeWorldPos = joint.DisplayedTip - fwd * 0.004f;
                        var localPt = head.InverseTransformPoint(planeWorldPos);
                        var localNrm = head.InverseTransformDirection(fwd).normalized;
                        var facePlane = new SecondaryMotionSolver.PlaneContact(head, localPt, localNrm);
                        planes.Add(facePlane);
                        facePlaneByRoot[joint.Root] = facePlane;
                    }
                }

                if (chestBone != null)
                {
                    var localFwdNormal = chestBone.InverseTransformDirection(fwd).normalized;
                    for (int i = 0; i < _joints.Count; i++)
                    {
                        var joint = _joints[i];
                        if (!joint.IsHair || hasSpringChild[i] ||
                            !zoneByRoot.TryGetValue(joint.Root, out var zone) || zone != HairZone.SideLock)
                            continue;

                        var root = _joints[joint.Root];
                        var tip = joint.DisplayedTip;
                        if (root.ChainDepth < 2 || !root.Spring.transform.IsChildOf(head) ||
                            tip.y >= headPos.y - 0.12f || Vector3.Dot(tip - chestBone.position, fwd) <= 0.02f)
                            continue;

                        // Keep the braid end forward of the collar as the chest turns.
                        var localPt = chestBone.InverseTransformPoint(tip - fwd * 0.003f);
                        var plane = new SecondaryMotionSolver.PlaneContact(chestBone, localPt, localFwdNormal);
                        planes.Add(plane);
                        joint.Planes = new[] { plane };
                        frontBraidByRoot[joint.Root] = true;
                    }
                }
            }

            for (int i = 0; i < _joints.Count; i++)
            {
                var joint = _joints[i];
                var s = joint.Settings;
                int totalDepth = Mathf.Max(1, _joints[joint.Root].ChainDepth);
                float chainT = totalDepth > 1 ? (float)joint.DepthFromRoot / (totalDepth - 1) : 1f;
                bool isLeaf = !hasSpringChild[i];

                // KawaiiPhysics root-to-tip smooth curve: firm roots, sweeping mid-body, calm heavy-damped tips (zero spiky micro-jitter!)
                if (joint.DepthFromRoot == 0 && totalDepth > 1)
                {
                    s.stiffness *= 1.20f;
                    s.inertia *= 0.76f;
                }
                else if (isLeaf && totalDepth > 1)
                {
                    s.dampingAt60Hz = Mathf.Clamp(s.dampingAt60Hz + 0.16f, 0.12f, 0.74f);
                    s.swingDegrees *= 0.62f;
                    s.inertia *= 0.60f;
                    s.angularSpeed *= 0.74f;
                }
                else if (chainT > 0.65f)
                {
                    s.dampingAt60Hz = Mathf.Clamp(s.dampingAt60Hz + 0.08f, 0.10f, 0.68f);
                    s.swingDegrees *= 0.80f;
                }

                if (joint.IsHair && zoneByRoot.TryGetValue(joint.Root, out var zone))
                {
                    if (zone == HairZone.FrontBang)
                    {
                        // Front bangs: crisp, gentle curtain sway with strict face barrier plane (like Genshin / WuWa!)
                        s.swingDegrees = Mathf.Min(s.swingDegrees * 0.40f, 8.5f);
                        s.stiffness *= 1.48f;
                        s.dampingAt60Hz = Mathf.Clamp(s.dampingAt60Hz + 0.13f, 0.16f, 0.72f);
                        s.inertia *= 0.52f;
                        if (facePlaneByRoot.TryGetValue(joint.Root, out var fp))
                            joint.Planes = new[] { fp };
                    }
                    else if (zone == HairZone.SideLock)
                    {
                        s.swingDegrees = Mathf.Min(s.swingDegrees * 0.58f, 12f);
                        s.stiffness *= 1.24f;
                        s.dampingAt60Hz = Mathf.Clamp(s.dampingAt60Hz + 0.08f, 0.14f, 0.70f);
                        s.inertia *= 0.72f;
                        if (frontBraidByRoot[joint.Root])
                        {
                            s.swingDegrees = Mathf.Min(s.swingDegrees, 7.5f);
                            s.dampingAt60Hz += 0.10f;
                        }
                    }
                    else if (torsoBackPlane != null && chestBone != null)
                    {
                        // Back hair/braids/veils that hang behind the chest stay cleanly behind the back barrier plane
                        float behindChest = Vector3.Dot(joint.DisplayedTip - chestBone.position, -transform.forward);
                        if (behindChest > 0.045f && joint.DisplayedTip.y < chestBone.position.y + 0.18f)
                            joint.Planes = new[] { torsoBackPlane };
                    }
                }
                else if (!joint.IsHair)
                {
                    // Depth-normalized swing budget for dense multi-bone MMD cloth chains (e.g. 10..20-bone skirts, sleeves, veils):
                    // prevents cumulative 150°+ whipping/curling and keeps complex outfits calm & graceful like WuWa / Genshin!
                    if (totalDepth > 5)
                    {
                        float depthScale = Mathf.Clamp(5f / totalDepth, 0.34f, 1.0f);
                        s.swingDegrees *= depthScale;
                        s.stiffness *= Mathf.Lerp(1.0f, 1.45f, 1f - depthScale);
                        s.dampingAt60Hz = Mathf.Clamp(s.dampingAt60Hz + 0.14f, 0.24f, 0.80f);
                        s.inertia *= Mathf.Lerp(1.0f, 0.65f, 1f - depthScale);
                    }

                    // Ankle/shin-height small ribbons, sock bows, and shoe laces experience high centrifugal velocity during fast turns.
                    // Clamp their swing & inertia so they stay sleek against the calf/boot without flying outward!
                    var rootTransform = _joints[joint.Root].Spring.transform;
                    bool isSleeve = rootTransform.name.IndexOf("Sleeve", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    rootTransform.name.Contains("袖");
                    bool onLowerLeg = (leftLowerLeg && rootTransform.IsChildOf(leftLowerLeg)) ||
                                      (rightLowerLeg && rootTransform.IsChildOf(rightLowerLeg)) ||
                                      (leftFoot && rootTransform.IsChildOf(leftFoot)) ||
                                      (rightFoot && rootTransform.IsChildOf(rightFoot)) ||
                                      joint.DisplayedTip.y < lowerLegHeightLimit;
                    bool namedSkirt = joint.Spring.name.IndexOf("Skirt", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        rootTransform.name.IndexOf("Skirt", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (onLowerLeg && !namedSkirt)
                    {
                        s.swingDegrees = Mathf.Min(s.swingDegrees * 0.22f, 4.5f);
                        s.stiffness *= 2.10f;
                        s.dampingAt60Hz = Mathf.Clamp(s.dampingAt60Hz + 0.22f, 0.34f, 0.82f);
                        s.inertia *= 0.22f;
                        s.angularSpeed *= 0.52f;
                    }
                    else if (isSleeve && !namedSkirt)
                    {
                        // Long drooping anime sleeves: calm heavily-damped drape so they never snap sideways into skirts or jitter!
                        s.swingDegrees = Mathf.Min(s.swingDegrees, 7.5f);
                        s.stiffness *= 1.38f;
                        s.dampingAt60Hz = Mathf.Clamp(s.dampingAt60Hz + 0.16f, 0.34f, 0.82f);
                        s.inertia *= 0.52f;
                    }
                    else
                    {
                        // Mark hip/waist-level skirt chains so the solver grants extra collider push-out headroom over moving thighs!
                        var restTip = joint.DisplayedTip;
                        joint.IsSkirt = namedSkirt || (hips && restTip.y <= hips.position.y + .08f && restTip.y >= lowerLegHeightLimit);
                        if (hips && joint.IsSkirt)
                        {
                            var localUp = hips.InverseTransformDirection(transform.up).normalized;
                            var localRadial = hips.InverseTransformPoint(restTip);
                            localRadial -= localUp * Vector3.Dot(localRadial, localUp);
                            float horizDist = localRadial.magnitude;
                            if (horizDist > 0.06f)
                            {
                                joint.Radial = _hipsRadial;
                                joint.MinRadialRadius = horizDist * (horizDist > 0.14f ? 0.87f : 0.78f);
                                joint.RestLocalRadialDir = localRadial / horizDist;
                            }

                            var horizWorldDir = Vector3.ProjectOnPlane(restTip - hips.position, transform.up).normalized;
                            float fwdDot = Vector3.Dot(horizWorldDir, transform.forward);
                            // Only gently lift the narrow front thigh panel; never flare side skirt panels horizontally.
                            joint.FrontSectorWeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.68f, .96f, fwdDot));
                            float sideDot = Vector3.Dot(horizWorldDir, transform.right);
                            joint.LiftLegSide = sideDot < -0.22f ? (sbyte)1 : sideDot > 0.22f ? (sbyte)-1 : (sbyte)0;
                        }
                        if (!joint.IsSkirt && torsoBackPlane != null && chestBone != null)
                        {
                            // Back capes / veils / ribbons hanging behind the torso also respect the back plane
                            float behindChest = Vector3.Dot(restTip - chestBone.position, -transform.forward);
                            if (behindChest > 0.055f && restTip.y > chestBone.position.y - 0.35f)
                                joint.Planes = new[] { torsoBackPlane };
                        }
                    }

                    if (chestBone != null &&
                        (rootTransform.name.IndexOf("Ribbon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         rootTransform.name.IndexOf("Piao", StringComparison.OrdinalIgnoreCase) >= 0) &&
                        (hips == null || Vector3.Dot(rootTransform.position - hips.position, transform.up) > 0f) &&
                        Vector3.Dot(rootTransform.position - chestBone.position, transform.forward) > 0f)
                    {
                        s.swingDegrees = Mathf.Min(s.swingDegrees, 8f);
                        s.stiffness *= 1.35f;
                    }
                }

                joint.Settings = s;
            }
        }

        /// <summary>
        /// Links neighboring parallel back/side hair locks at matching chain depth so hair moves as a smooth unified volume
        /// (Wuthering Waves / Genshin style) rather than splitting into spiky independent needles.
        /// </summary>
        private void BindHairNeighbors(Transform head)
        {
            if (head == null) return;
            foreach (var joint in _joints)
            {
                if (!joint.IsHair) continue;
                float nearest = 0.10f;
                SecondaryMotionSolver.Joint neighbor = null;
                var dir = joint.DisplayedTip - joint.Spring.transform.position;
                float len = dir.magnitude;
                if (len < 0.015f) continue;
                var dirNorm = dir / len;
                foreach (var candidate in _joints)
                {
                    if (!candidate.IsHair || candidate.Root == joint.Root || candidate.DepthFromRoot != joint.DepthFromRoot)
                        continue;
                    var otherDir = candidate.DisplayedTip - candidate.Spring.transform.position;
                    float otherLen = otherDir.magnitude;
                    if (otherLen < 0.015f || Vector3.Dot(dirNorm, otherDir / otherLen) < 0.84f ||
                        Mathf.Abs(len - otherLen) > len * 0.40f) continue;
                    float spacing = Vector3.Distance(joint.DisplayedTip, candidate.DisplayedTip);
                    if (spacing < 0.018f || spacing >= nearest) continue;
                    nearest = spacing;
                    neighbor = candidate;
                }
                if (neighbor != null)
                {
                    var rootParent = _joints[joint.Root].Spring.transform.parent;
                    var sep = rootParent != null
                        ? rootParent.InverseTransformVector(joint.DisplayedTip - neighbor.DisplayedTip)
                        : joint.DisplayedTip - neighbor.DisplayedTip;
                    joint.Neighbors.Add((neighbor, sep));
                }
            }
        }

        private void MeasureChainReach()
        {
            for (int i = _joints.Count - 1; i >= 0; i--)
            {
                var joint = _joints[i];
                joint.Reach += Vector3.Distance(joint.Spring.transform.position, joint.DisplayedTip);
                if (joint.Parent < 0) continue;
                var parent = _joints[joint.Parent];
                parent.Reach = Mathf.Max(parent.Reach, joint.Reach);
                parent.ChainDepth = Mathf.Max(parent.ChainDepth, joint.ChainDepth + 1);
            }
            foreach (var joint in _joints)
                joint.Reach *= _joints[joint.Root].ChainDepth;
        }

        private SecondaryMotionProfile.SpringSettings SettingsFor(Transform node, bool hair)
        {
            var part = hair ? SecondaryMotionProfile.Part.Hair : SecondaryMotionProfile.Part.Skirt;
            if (!hair)
                for (var branch = node; branch && branch != transform; branch = branch.parent)
                {
                    if (branch.name.IndexOf("sleeve", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        branch.name.Contains("袖"))
                    { part = SecondaryMotionProfile.Part.Sleeve; break; }
                    if (branch.name.IndexOf("ribbon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        branch.name.IndexOf("scarf", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        branch.name.IndexOf("piaodai", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        branch.name.Contains("飘带") || branch.name.Contains("飄帶"))
                    { part = SecondaryMotionProfile.Part.Ribbon; break; }
                }
            if (profile) return profile.For(part);
            var settings = part switch
            {
                SecondaryMotionProfile.Part.Hair => SecondaryMotionProfile.Hair,
                SecondaryMotionProfile.Part.Sleeve => SecondaryMotionProfile.Sleeve,
                SecondaryMotionProfile.Part.Ribbon => SecondaryMotionProfile.Ribbon,
                _ => SecondaryMotionProfile.Skirt
            };
            settings.inertia = hair ? hairMotion : settings.inertia * clothMotion / .48f;
            settings.swingDegrees = Mathf.Min(75f, settings.swingDegrees * (hair ? hairSwingDegrees / 17f : clothSwingDegrees / 10f));
            return settings;
        }

        private void BindGarmentNeighbors()
        {
            const float radius = .15f;
            var cells = new Dictionary<(Transform family, int depth, Vector3Int cell), List<int>>();
            var anchors = new Transform[_joints.Count];
            var tips = new Vector3[_joints.Count];
            var directions = new Vector3[_joints.Count];
            var lengths = new float[_joints.Count];
            for (int i = 0; i < _joints.Count; i++)
            {
                var joint = _joints[i];
                if (joint.IsHair) continue;
                var root = _joints[joint.Root].Spring.transform;
                var anchor = root.parent;
                if (!anchor || !root.name.StartsWith("SpringCloth_", StringComparison.Ordinal)) continue;
                var tip = joint.DisplayedTip;
                var direction = tip - joint.Spring.transform.position;
                float length = direction.magnitude;
                if (length < .008f) continue;
                anchors[i] = anchor;
                tips[i] = tip;
                lengths[i] = length;
                directions[i] = direction / length;
                var key = (anchor.parent ? anchor.parent : anchor, joint.DepthFromRoot, Vector3Int.FloorToInt(tip / radius));
                if (!cells.TryGetValue(key, out var entries)) cells.Add(key, entries = new List<int>());
                entries.Add(i);
            }

            for (int i = 0; i < _joints.Count; i++)
            {
                var anchor = anchors[i];
                if (!anchor) continue;
                var joint = _joints[i];
                var family = anchor.parent ? anchor.parent : anchor;
                var cell = Vector3Int.FloorToInt(tips[i] / radius);
                float nearestSq = radius * radius;
                int nearest = -1;
                for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                for (int z = -1; z <= 1; z++)
                {
                    var key = (family, joint.DepthFromRoot, cell + new Vector3Int(x, y, z));
                    if (!cells.TryGetValue(key, out var candidates)) continue;
                    foreach (int other in candidates)
                    {
                        if (_joints[other].Root == joint.Root ||
                            (anchor != anchors[other] && anchor.parent != anchors[other].parent) ||
                            Mathf.Abs(lengths[i] - lengths[other]) > lengths[i] * .38f ||
                            Vector3.Dot(directions[i], directions[other]) < .82f) continue;
                        float spacingSq = (tips[i] - tips[other]).sqrMagnitude;
                        if (spacingSq < .005f * .005f || spacingSq >= nearestSq) continue;
                        nearestSq = spacingSq;
                        nearest = other;
                    }
                }
                if (nearest >= 0)
                    joint.Neighbors.Add((_joints[nearest], anchor.InverseTransformVector(tips[i] - tips[nearest])));
            }
        }

        private static bool BelongsTo(Transform joint, Transform[] roots)
        {
            foreach (var root in roots) if (root && joint.IsChildOf(root)) return true;
            return false;
        }

        private void AddBackpackContacts(Transform[] palette, List<SpringCapsuleCollider> group)
        {
            var chest = _animator.GetBoneTransform(HumanBodyBones.UpperChest);
            if (!chest) chest = _animator.GetBoneTransform(HumanBodyBones.Chest);
            if (!chest) chest = _animator.GetBoneTransform(HumanBodyBones.Spine);
            var left = _animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            var right = _animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            if (!chest || !left || !right) return;
            float span = Vector3.Distance(left.position, right.position);
            var back = -transform.forward;
            Transform anchor = null;
            float nearest = float.PositiveInfinity;
            foreach (var node in palette)
            {
                if (node.name.IndexOf("bag", StringComparison.OrdinalIgnoreCase) < 0 &&
                    node.name.IndexOf("backpack", StringComparison.OrdinalIgnoreCase) < 0) continue;
                float depth = Vector3.Dot(node.position - chest.position, back);
                if (depth < span * .25f || depth >= nearest) continue;
                anchor = node;
                nearest = depth;
            }
            if (!anchor) return;
            // Suomi's main rear pack pivot sits below the flap. The second
            // rounded crossbar follows the bulge lower down the rear panel.
            var half = transform.right * (span * .40f);
            AddRow("Backpack upper rim", anchor.position + (transform.up * .28f + back * .10f) * span, .29f);
            AddRow("Backpack rear", anchor.position + (back * .40f - transform.up * .16f) * span, .36f);

            void AddRow(string label, Vector3 center, float radius)
            {
                AddCapsule(label, chest, chest.InverseTransformPoint(center - half),
                    chest.InverseTransformPoint(center + half), radius, group, .01f);
            }
        }

        private void AddCapsule(HumanBodyBones from, HumanBodyBones to, float relativeRadius,
            List<SpringCapsuleCollider> group, float clearance = 0, string name = null, float forwardOffset = 0)
        {
            var start = _animator.GetBoneTransform(from);
            var end = _animator.GetBoneTransform(to);
            if (!start || !end) return;
            var axis = start.InverseTransformPoint(end.position);
            var offset = start.InverseTransformVector(transform.forward *
                (Vector3.Distance(start.position, end.position) * forwardOffset));
            AddCapsule(name ?? from.ToString(), start, axis * .12f + offset, axis * .86f + offset,
                relativeRadius / .74f, group, clearance);
        }

        private static void AddCapsule(string name, Transform parent, Vector3 start, Vector3 end,
            float relativeRadius, List<SpringCapsuleCollider> group, float clearance)
        {
            var axis = end - start;
            if (axis.sqrMagnitude < 1e-10f) return;
            var capsule = new GameObject(name + " spring collider").AddComponent<SpringCapsuleCollider>();
            capsule.transform.SetParent(parent, false);
            capsule.transform.localRotation = Quaternion.FromToRotation(Vector3.up, axis.normalized);
            capsule.transform.localPosition = start;
            capsule.height = axis.magnitude;
            capsule.radius = axis.magnitude * relativeRadius +
                clearance * capsule.transform.InverseTransformVector(Vector3.right).magnitude;
            group.Add(capsule);
        }

        /// <summary>Clears spring velocity on the next LateUpdate. Camera changes can keep the displayed pose.</summary>
        public void ResetMotion(bool preservePose = false)
        {
            _preservePose = preservePose && (!_reset || _preservePose);
            _reset = true;
        }

        // Standalone rigs and the review stage keep full precision. Only match presenters opt in.
        public void SetViewCamera(Transform viewCamera)
        {
            _viewCamera = viewCamera;
            _viewRenderers = GetComponentsInChildren<SkinnedMeshRenderer>(true);
        }

        private int MotionLod(float elapsed)
        {
            if (!_viewCamera) return 0;
            bool visible = false;
            foreach (var skin in _viewRenderers)
                if (skin && skin.isVisible) { visible = true; break; }
            _invisibleSeconds = visible ? 0f : _invisibleSeconds + elapsed;
            float distanceSq = (_viewCamera.position - transform.position).sqrMagnitude;
            // Hysteresis avoids resetting a chain each time the viewer crosses a distance threshold.
            float restDistance = _resting ? 22f : 24f;
            if (distanceSq > restDistance * restDistance || _invisibleSeconds > .75f) return 2;
            float halfRateDistance = _halfRate ? 11f : 12f;
            _halfRate = distanceSq >= halfRateDistance * halfRateDistance;
            return _halfRate ? 1 : 0;
        }

        private void OnEnable()
        {
            _invisibleSeconds = 0f;
            _resting = false;
            _halfRate = false;
            ResetMotion();
        }

        private void OnDisable()
        {
            foreach (var joint in _joints)
                if (joint.Spring) joint.Spring.transform.localRotation = joint.Rest;
        }

        private void LateUpdate()
        {
            if (_solver == null) return;
            var position = transform.position;
            var rotation = transform.rotation;
            float elapsed = Time.deltaTime;
            bool discontinuity = elapsed > .12f || (position - _previousPosition).sqrMagnitude > 1f ||
                Quaternion.Angle(rotation, _previousRotation) > 95f;
            int lod = MotionLod(elapsed);
            bool resume = _resting && lod < 2;
            bool resetting = _reset || discontinuity || resume;
            bool preservePose = (_preservePose || (resume && !_reset)) && !discontinuity;
            if (resetting)
            {
                _solver.Reset(preservePose);
                _reset = false;
                _preservePose = false;
            }
            else if (elapsed > 0 && (!_animator.runtimeAnimatorController || _animator.speed > 0))
            {
                if (lod == 2) _solver.Relax(elapsed);
                else
                {
                    float step = profile ? profile.Step : 1f / 120f;
                    int iterations = profile ? profile.Iterations : 4;
                    _solver.Advance(elapsed, lod == 1 ? step * 2f : step,
                        lod == 1 ? Mathf.Max(1, iterations / 2) : iterations,
                        profile ? profile.FadeIn : .12f, profile ? profile.Gravity : gravity);
                }
            }
            _resting = lod == 2;
#if UNITY_EDITOR
            SampleDebug(resetting && !preservePose);
#endif
            _previousPosition = position;
            _previousRotation = rotation;
        }
    }
}
