using UnityEngine;

namespace StylizedCharacters
{
    /// <summary>Positions a single world camera for either eye-level play or orbit inspection.</summary>
    public sealed class CharacterCamera
    {
        public const string HiddenLayer = "Local Body Hidden";
        public const float EyeForward = 0f;
        public const float NearClip = .05f;
        private static readonly int CachedHiddenLayerMask = LayerMask.GetMask(HiddenLayer);
        private readonly Camera _camera;
        private readonly RaycastHit[] _hits = new RaycastHit[16];
        private float _yaw, _pitch, _distance, _orbitClearance;
        private float _floor, _floorVelocity, _stance, _landing;
        private Vector3 _lastEye;
        private bool _hasEye, _wasGrounded;

        public CharacterCamera(Camera camera) => _camera = camera;
        public bool ThirdPerson { get; private set; }
        public static int HiddenLayerMask => CachedHiddenLayerMask;

        public void SetThirdPerson(bool enabled, float facing)
        {
            if (ThirdPerson == enabled) return;
            ThirdPerson = enabled;
            _hasEye = false;
            _yaw = facing + 26f;
            _pitch = 13f;
            _distance = 2.7f;
            _orbitClearance = _distance;
        }

        public void Orbit(Vector2 lookDegrees, float wheelSteps)
        {
            _yaw = Mathf.Repeat(_yaw + lookDegrees.x, 360);
            _pitch = Mathf.Clamp(_pitch - lookDegrees.y, -35, 73);
            float target = Mathf.Clamp(_distance * Mathf.Pow(.77f, wheelSteps), .60f, 6.5f);
            if (_orbitClearance >= _distance - .001f) _orbitClearance = target;
            _distance = target;
        }

        public void ResetEye()
        {
            _hasEye = false;
            _orbitClearance = _distance;
        }

        public Vector3 SmoothEye(Vector3 eye, float feet, bool grounded, float dt)
        {
            float stance = eye.y - feet;
            if (!_hasEye || (eye - _lastEye).sqrMagnitude > 6.25f)
            {
                _floor = feet;
                _stance = stance;
                _floorVelocity = _landing = 0f;
                _wasGrounded = grounded;
                _hasEye = true;
            }
            _lastEye = eye;
            if (!grounded)
            {
                _floor = feet;
                _stance = stance;
                _floorVelocity = _landing = 0f;
            }
            else
            {
                if (!_wasGrounded) { _landing = -.012f; _floor = feet; _floorVelocity = 0f; }
                _floor = Mathf.SmoothDamp(_floor, feet, ref _floorVelocity, .045f, Mathf.Infinity, dt);
                _stance = Mathf.Lerp(_stance, stance, 1f - Mathf.Exp(-32f * dt));
                _landing *= Mathf.Exp(-23f * dt);
                if (Mathf.Abs(_floor - feet) < .00005f) { _floor = feet; _floorVelocity = 0f; }
                if (Mathf.Abs(_stance - stance) < .00005f) _stance = stance;
                if (Mathf.Abs(_landing) < .00005f) _landing = 0f;
            }
            _wasGrounded = grounded;
            eye.y = _floor + _stance + _landing;
            return eye;
        }

        public void Present(Vector3 eye, float yaw, float pitch, Transform actor, int visibleLayers, bool orbitAllowed = true,
            Vector3 gaitAngles = default)
        {
            _camera.nearClipPlane = NearClip;
            _camera.cullingMask = visibleLayers & ~HiddenLayerMask;
            if (ThirdPerson && orbitAllowed)
            {
                var focus = eye - Vector3.up * .43f;
                var rotation = Quaternion.Euler(_pitch, _yaw, 0);
                var direction = rotation * Vector3.back;
                float halfHeight = NearClip * Mathf.Tan(_camera.fieldOfView * Mathf.Deg2Rad * .5f);
                float radius = Mathf.Max(.11f, halfHeight * Mathf.Sqrt(1f + _camera.aspect * _camera.aspect) + .01f);
                float range = ClearDistance(focus, direction, _distance, radius, actor);
                // Pull in immediately at a wall, then ease out when its edge leaves the camera path.
                _orbitClearance = Mathf.Min(range, Mathf.Lerp(_orbitClearance, range,
                    1f - Mathf.Exp(-15f * Time.unscaledDeltaTime)));
                _camera.transform.SetPositionAndRotation(focus + direction * _orbitClearance, rotation);
                return;
            }
            _camera.transform.SetPositionAndRotation(eye, Quaternion.Euler(-pitch, yaw, 0) * Quaternion.Euler(gaitAngles));
        }

        private float ClearDistance(Vector3 start, Vector3 direction, float distance, float radius, Transform actor)
        {
            int count = Physics.SphereCastNonAlloc(start, radius, direction, _hits, distance,
                Physics.DefaultRaycastLayers & ~HiddenLayerMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = _hits[i];
                if (actor && hit.transform.IsChildOf(actor)) continue;
                distance = Mathf.Min(distance, Mathf.Max(0, hit.distance - .035f));
            }
            return distance;
        }
    }
}
