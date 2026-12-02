using UnityEngine;

namespace AnimeCS.Match
{
    internal struct ShotInputWindow
    {
        internal int Tick, Sequence, AppliedSequence, PermissionTick;
    }

    /// <summary>Local horizontal prediction. Collision and height are corrected by the next authority snapshot.</summary>
    internal sealed class SeatMotionPrediction
    {
        private struct Frame { public int Tick, Sequence; public SeatIntent Input; }
        internal const int MaxLead = 4;
        private readonly Frame[] _pending = new Frame[MaxLead];
        private readonly MovementTuning _tuning;
        private SeatView _base;
        private int _head, _count;
        internal Vector3 Position { get; private set; }
        private Vector3 _previousPosition, _correction;
        private float _crouch, _previousCrouch, _crouchCorrection;
        private bool _initialized;
        internal int LastHandlingSequence { get; private set; }

        internal SeatMotionPrediction(MovementTuning tuning) => _tuning = tuning ?? SeatMovement.Defaults;
        internal void Clear()
        {
            _head = _count = 0;
            _base = default;
            _initialized = false;
            LastHandlingSequence = 0;
            Position = _previousPosition = _correction = default;
            _previousCrouch = _crouch = _crouchCorrection = 0f;
        }

        internal void Render(float alpha, float dt, out Vector3 position, out float crouch)
        {
            float remaining = Mathf.Exp(-18f * dt);
            _correction *= remaining;
            _crouchCorrection *= remaining;
            position = Vector3.Lerp(_previousPosition, Position, alpha) + _correction;
            crouch = Mathf.Clamp01(Mathf.Lerp(_previousCrouch, _crouch, alpha) + _crouchCorrection);
        }

        internal void Record(int tick, int sequence, in SeatIntent input)
        {
            if (input.Reload || input.SwitchWeapon || input.Cycle != 0 || input.Select != HeldSlot.Current ||
                input.DropHeld || input.DropObjective || input.ThrowUtility || input.Interact || input.Buy != BuySlot.None)
                LastHandlingSequence = sequence;
            if (_count != 0)
            {
                int last = (_head + _count - 1) % MaxLead;
                if (_pending[last].Tick == tick)
                {
                    _pending[last] = new Frame { Tick=tick, Sequence=sequence, Input=input };
                    Correct();
                    return;
                }
            }
            _previousPosition = Position;
            _previousCrouch = _crouch;
            if (_count == MaxLead) { _head = (_head + 1) % MaxLead; _count--; }
            _pending[(_head + _count++) % MaxLead] = new Frame { Tick=tick, Sequence=sequence, Input=input };
            Replay();
        }

        internal void Reconcile(in SeatView authority, int applied)
        {
            _base = authority;
            while (_count > 0 && _pending[_head].Sequence <= applied)
            {
                _head = (_head + 1) % MaxLead;
                _count--;
            }
            Correct();
        }

        private void Correct()
        {
            Vector3 oldPosition = Position;
            float oldCrouch = _crouch;
            Replay();
            var shift = Position - oldPosition;
            if (!_initialized || shift.sqrMagnitude > 2.5f * 2.5f)
            {
                _previousPosition = Position;
                _previousCrouch = _crouch;
                _correction = default;
                _crouchCorrection = 0f;
                _initialized = true;
                return;
            }
            // Move both endpoints into the new authority frame. The inverse shift preserves the current image.
            _previousPosition += shift;
            _correction -= shift;
            _previousCrouch += _crouch - oldCrouch;
            _crouchCorrection -= _crouch - oldCrouch;
        }

        private void Replay()
        {
            Position = _base.Position;
            _crouch = _base.Motion.Crouch;
            if (_base.PredictionSpeed <= 0 || _base.Health <= 0) return;
            var motion = _base.Motion;
            bool stopped = _base.PredictionJustStopped;
            for (int i=0; i<_count; i++)
            {
                var input = _pending[(_head+i) % MaxLead].Input;
                motion.Velocity = SeatMovement.Advance(motion, input, _base.PredictionSpeed, ref stopped, _tuning);
                Position += new Vector3(motion.Velocity.x,0,motion.Velocity.y) * SeatMovement.StepTime;
                float transition = input.Crouch ? _tuning.crouchSeconds : _tuning.standSeconds;
                motion.Crouch = Mathf.MoveTowards(motion.Crouch, input.Crouch ? 1f : 0f,
                    SeatMovement.StepTime / Mathf.Max(SeatMovement.StepTime, transition));
            }
            _crouch = motion.Crouch;
        }
    }

    public sealed partial class SeatDatagramClient
    {
        internal bool CanPredictShot => CanQueueInput && _prediction.LastHandlingSequence <= _accepted;
        internal int AppliedInputSequence => _accepted;
        internal ShotInputWindow ShotWindow => new()
        {
            Tick = _clock.InputTick(SnapshotClock.Now), Sequence = _sequence + 1,
            AppliedSequence = _accepted, PermissionTick = _rosterTick
        };
        internal void RenderPrediction(float alpha, float dt, out Vector3 feet, out float crouch) =>
            _prediction.Render(alpha, dt, out feet, out crouch);
    }
}
