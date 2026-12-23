using AnimeCS.Match;
using UnityEngine;

namespace AnimeCS.Play
{
    // Presentation-only coordinates. Inputs have already been resolved by the seat's movement simulation.
    internal struct LocomotionPose
    {
        internal float BodyYaw, Twist, Crouch, Vertical, AirTurn;
        internal Vector2 Direction;
        internal Vector2 TorsoLean;
        internal bool Airborne, Landed, JustReset;
        private bool _initialized, _turning;
        private int _round;
        private float _frame, _previousAim, _turnFrom, _turnTo, _turnTime;
        private Vector2 _carriedVelocity;
        private float _landing;
        internal const float TurnThreshold = 48f, HipLead = 42f;
        internal void Sample(in SeatView seat, float speed, float alpha, float? eyeYaw = null)
        {
            float frame = seat.Match.Tick + alpha;
            JustReset = !_initialized || _round != seat.Match.Round || frame + .01f < _frame;
            if (JustReset)
            {
                this = default; _initialized = JustReset = true; _round = seat.Match.Round;
                BodyYaw = _previousAim = seat.Yaw; _frame = frame; Crouch = seat.Motion.Crouch;
                _carriedVelocity = seat.Motion.Velocity;
            }
            float dt = Mathf.Clamp((frame - _frame) * SeatMovement.StepTime, 0, .12f);
            _frame = frame;
            var motion = seat.Motion;
            bool moving = motion.Velocity.sqrMagnitude > .08f;
            float twist = Mathf.DeltaAngle(BodyYaw, seat.Yaw);
            float step = 0;
            if (eyeYaw.HasValue)
            {
                _turning = false;
                BodyYaw = eyeYaw.Value;
            }
            else if (moving || !motion.Grounded)
            {
                _turning = false;
                float lead = 0;
                if (moving && motion.Grounded)
                {
                    float heading = Mathf.Atan2(motion.Velocity.x, motion.Velocity.y) * Mathf.Rad2Deg;
                    float relative = Mathf.DeltaAngle(seat.Yaw, heading);
                    lead = HipLead * Mathf.Sin(relative * Mathf.Deg2Rad);
                }
                BodyYaw = Mathf.MoveTowardsAngle(BodyYaw, seat.Yaw + lead, dt * 240f);
            }
            else
            {
                if (!_turning && Mathf.Abs(twist) >= TurnThreshold)
                {
                    _turning = true; _turnFrom = BodyYaw; _turnTo = seat.Yaw; _turnTime = 0;
                }
                if (_turning)
                {
                    _turnTime = Mathf.Min(1, _turnTime + dt / .29f);
                    BodyYaw = _turnFrom + Mathf.DeltaAngle(_turnFrom, _turnTo) * Mathf.SmoothStep(0,1,_turnTime);
                    step = Mathf.Sign(Mathf.DeltaAngle(_turnFrom, _turnTo)) * Mathf.Sin(_turnTime * Mathf.PI) * .43f;
                    if (_turnTime >= 1) _turning = false;
                }
            }
            Twist = eyeYaw.HasValue ? 0f : Mathf.Clamp(Mathf.DeltaAngle(BodyYaw, seat.Yaw), -65, 65);
            float pace = Mathf.Clamp01(motion.Velocity.magnitude / Mathf.Max(.1f, speed));
            var toBody = Quaternion.Euler(0f, -BodyYaw, 0f);
            var worldDirection = new Vector3(motion.Velocity.x, 0f, motion.Velocity.y).normalized;
            var localDirection = toBody * worldDirection;
            var target = moving ? new Vector2(localDirection.x, localDirection.z) * pace : Vector2.zero;
            // In-place pivots take a short forward step instead of blending a sideways clip.
            target.y += Mathf.Abs(step) * Mathf.Lerp(1,.65f,motion.Crouch);
            float blendRate = !moving && !_turning ? 24f : Vector2.Dot(Direction, target) < 0f ? 22f : 16f;
            Direction = Vector2.Lerp(Direction, target, 1f - Mathf.Exp(-dt * blendRate));
            float rate = dt > .00001f ? Mathf.DeltaAngle(_previousAim, seat.Yaw) / dt : 0;
            AirTurn = Mathf.Lerp(AirTurn, Mathf.Clamp(rate/170f,-1,1), 1f-Mathf.Exp(-dt*11f));
            Landed = Airborne && motion.Grounded; Airborne = !motion.Grounded;
            // The lagging velocity stays in world space so a fast look turn alone cannot tilt the body.
            if (Landed) _landing = Mathf.InverseLerp(1.5f, 6f, -Vertical);
            var change = (motion.Velocity - _carriedVelocity) / Mathf.Max(1f, speed);
            _carriedVelocity = Vector2.Lerp(_carriedVelocity, motion.Velocity, 1f - Mathf.Exp(-dt * 9f));
            var acceleration = toBody * new Vector3(change.x, 0f, change.y);
            float balance = motion.Grounded && !eyeYaw.HasValue ? 1f - .65f * motion.Crouch : 0f;
            var lean = new Vector2(1.8f * localDirection.z * pace + 4f * acceleration.z + 5f * _landing,
                -1.5f * localDirection.x * pace - 5f * acceleration.x);
            TorsoLean = Vector2.Lerp(TorsoLean, Vector2.ClampMagnitude(lean, 6f) * balance,
                1f - Mathf.Exp(-dt * 21f));
            _landing *= Mathf.Exp(-dt * 13f);
            Vertical = motion.VerticalSpeed; Crouch = motion.Crouch; _previousAim = seat.Yaw;
        }
    }
}
