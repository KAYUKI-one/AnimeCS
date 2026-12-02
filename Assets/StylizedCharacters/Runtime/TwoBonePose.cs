using UnityEngine;

namespace StylizedCharacters
{
    /// <summary>Solves a limb in rig coordinates so avatar scale does not change the segment lengths.</summary>
    public static class TwoBonePose
    {
        // Leg-only solver. The pole is cached in character space so it turns with the actor.
        internal struct KneeBend
        {
            internal const float MaxExtension = .992f;
            private readonly Vector3 _footForward;
            private Vector3 _pole;

            internal KneeBend(Transform space, Transform foot)
            {
                _footForward = space && foot ? Quaternion.Inverse(Rotation(space, foot)) * Vector3.forward : Vector3.forward;
                _pole = Vector3.zero;
            }

            internal bool Solve(Transform space, Transform thigh, Transform knee, Transform foot, Vector3 target)
            {
                var origin = space.InverseTransformPoint(thigh.position);
                var upper = space.InverseTransformPoint(knee.position) - origin;
                var span = space.InverseTransformPoint(foot.position) - origin;
                var reach = Vector3.ClampMagnitude(target - origin, (upper.magnitude + (span - upper).magnitude) * MaxExtension);
                var axis = reach.normalized;
                var footForward = Vector3.ProjectOnPlane(Rotation(space, foot) * _footForward, Vector3.up).normalized;
                var forward = Vector3.ProjectOnPlane(Vector3.forward, axis).normalized;
                var toe = Vector3.ProjectOnPlane(footForward, axis).normalized;
                if (Vector3.Dot(forward, toe) > 0f) forward = (forward + toe * .25f).normalized;
                if (forward.sqrMagnitude < .0001f) forward = Vector3.ProjectOnPlane(Vector3.up, axis).normalized;

                var bend = Vector3.ProjectOnPlane(upper, span.normalized);
                float bent = Mathf.InverseLerp(.07f, .25f, bend.magnitude / Mathf.Max(.0001f, upper.magnitude));
                var animated = Vector3.ProjectOnPlane(bend, axis).normalized;
                var last = Vector3.ProjectOnPlane(_pole, axis).normalized;
                if (Vector3.Dot(last, forward) < .7f) last = forward;
                // A nearly straight or backwards animation sample cannot select a new bend plane.
                float blend = bent * (1f - Mathf.Exp(-22f * Time.deltaTime));
                if (Vector3.Dot(animated, forward) > 0f)
                    last = Vector3.Slerp(last, Vector3.RotateTowards(forward, animated, .70f, 0f), blend);
                _pole = last;
                return TwoBonePose.Solve(space, thigh, knee, foot, origin + reach, _pole);
            }
        }

        public static Quaternion Rotation(Transform space, Transform bone) => Quaternion.Inverse(space.rotation) * bone.rotation;

        public static void SetRotation(Transform space, Transform bone, Quaternion rotation) => bone.rotation = space.rotation * rotation;

        public static void Rotate(Transform space, Transform bone, Quaternion delta) =>
            SetRotation(space, bone, delta * Rotation(space, bone));

        /// <summary>Turns the root and middle joints toward a rig-local target and bend direction.</summary>
        public static bool Solve(Transform space, Transform root, Transform mid, Transform end,
            Vector3 localTarget, Vector3 localPole)
        {
            var origin = space.InverseTransformPoint(root.position);
            var upper = space.InverseTransformPoint(mid.position) - origin;
            var lower = space.InverseTransformPoint(end.position) - origin - upper;
            float upperLength = upper.magnitude, lowerLength = lower.magnitude;
            const float margin = .0001f;
            if (Mathf.Min(upperLength, lowerLength) <= margin) return false;

            var reach = localTarget - origin;
            var axis = reach.sqrMagnitude > margin * margin ? reach.normalized : (upper + lower).normalized;
            if (axis == Vector3.zero) axis = upper.normalized;
            float distance = Mathf.Clamp(reach.magnitude, Mathf.Abs(upperLength - lowerLength) + margin,
                upperLength + lowerLength - margin);
            float along = (upperLength * upperLength - lowerLength * lowerLength + distance * distance) / (2 * distance);
            var bend = Vector3.ProjectOnPlane(localPole, axis);
            if (bend.sqrMagnitude < margin * margin) bend = Vector3.ProjectOnPlane(upper, axis);
            if (bend.sqrMagnitude < margin * margin)
                bend = Vector3.Cross(axis, Mathf.Abs(axis.y) < .9f ? Vector3.up : Vector3.right);
            var desiredUpper = along * axis + bend.normalized * Mathf.Sqrt(Mathf.Max(0, upperLength * upperLength - along * along));
            Rotate(space, root, Quaternion.FromToRotation(upper, desiredUpper));

            var midPoint = space.InverseTransformPoint(mid.position);
            var desiredLower = origin + axis * distance - midPoint;
            lower = space.InverseTransformPoint(end.position) - midPoint;
            Rotate(space, mid, Quaternion.FromToRotation(lower, desiredLower));
            return true;
        }
    }
}
