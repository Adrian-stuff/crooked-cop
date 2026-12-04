// Pointer input on the board: tap or click a station to pick it, drag to pan, scroll or pinch to zoom.
// Everything goes through Input System actions with pointer and touch bindings, so it works the same
// with a mouse and on a phone. The camera is a Cinemachine orbital rig around a focus point, which
// follows your own token until you drag the map; Recenter (or your next move) picks it up again.
//
// All camera smoothing happens here, in one critically damped step on the focus point and one on the
// zoom; the rig itself has no damping. (Damping in three places — the focus, the rig's position and its
// aim — let the aim swing toward the target before the position caught up, so the view tilted back and
// forth on every move.) Follow, camera angle and smoothing are player settings, kept in PlayerPrefs.
using System;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace CrookedCop.Board
{
    public class BoardInput : MonoBehaviour
    {
        [SerializeField] BoardView board;
        [SerializeField] Transform focus;               // what the camera orbits
        [SerializeField] CinemachineOrbitalFollow orbit;
        [SerializeField] float minRadius = 5f;
        [SerializeField] float maxRadius = 24f;
        [SerializeField] float tapPixels = 12f;          // more movement than this is a drag, not a tap
        [SerializeField] float followRadius = 12f;       // how close the camera sits while following you
        [SerializeField] float overviewRadius = 19f;     // the whole board

        const string FollowKey = "cam-follow", AngleKey = "cam-angle", SmoothKey = "cam-smooth";
        public const float DefaultAngle = 78f, MinAngle = 45f, MaxAngle = 89f;
        public const float DefaultSmoothing = 0.45f, MinSmoothing = 0.1f, MaxSmoothing = 1f; // seconds

        public event Action<string> StationTapped;
        public event Action<string> StationHovered;      // null when the pointer leaves all stations

        InputAction point, press, scroll, touch0, touch1, touch1Press;
        Vector2 pressPos, lastPos;
        bool pressing, dragging, pressStartedOverUi;
        float pinchStart, radiusAtPinch;
        string hovered;
        Vector3? followTarget;  // your token, when you have one on the board
        bool following;
        Vector3 goal, focusVel;  // where the focus is heading, and its speed on the way
        float radiusGoal, radiusVel;

        // ---------- Settings ----------

        public bool FollowEnabled { get; private set; }
        public float Angle { get; private set; }      // degrees above the board: 89 is straight down
        public float Smoothing { get; private set; }  // seconds the camera takes to settle
        public event Action SettingsChanged;

        public void SetFollow(bool on)
        {
            FollowEnabled = on;
            if (!on) following = false;
            else if (followTarget.HasValue) following = true;
            SaveSettings();
        }

        public void SetAngle(float degrees) { Angle = Mathf.Clamp(degrees, MinAngle, MaxAngle); SaveSettings(); }
        public void SetSmoothing(float seconds) { Smoothing = Mathf.Clamp(seconds, MinSmoothing, MaxSmoothing); SaveSettings(); }

        public void ResetSettings()
        {
            FollowEnabled = true; Angle = DefaultAngle; Smoothing = DefaultSmoothing;
            if (followTarget.HasValue) following = true;
            SaveSettings();
        }

        void SaveSettings()
        {
            PlayerPrefs.SetInt(FollowKey, FollowEnabled ? 1 : 0);
            PlayerPrefs.SetFloat(AngleKey, Angle);
            PlayerPrefs.SetFloat(SmoothKey, Smoothing);
            PlayerPrefs.Save();
            SettingsChanged?.Invoke();
        }

        // The zoom the camera is heading to; it eases there over the smoothing time.
        public float Radius
        {
            get => radiusGoal;
            set => radiusGoal = Mathf.Clamp(value, minRadius, maxRadius);
        }

        void Awake()
        {
            point = new InputAction("Point", InputActionType.PassThrough, "<Pointer>/position");
            press = new InputAction("Press", InputActionType.Button, "<Pointer>/press");
            scroll = new InputAction("Zoom", InputActionType.PassThrough, "<Mouse>/scroll/y");
            touch0 = new InputAction("Touch0", InputActionType.PassThrough, "<Touchscreen>/touch0/position");
            touch1 = new InputAction("Touch1", InputActionType.PassThrough, "<Touchscreen>/touch1/position");
            touch1Press = new InputAction("Touch1Press", InputActionType.Button, "<Touchscreen>/touch1/press");

            FollowEnabled = PlayerPrefs.GetInt(FollowKey, 1) == 1;
            Angle = Mathf.Clamp(PlayerPrefs.GetFloat(AngleKey, DefaultAngle), MinAngle, MaxAngle);
            Smoothing = Mathf.Clamp(PlayerPrefs.GetFloat(SmoothKey, DefaultSmoothing), MinSmoothing, MaxSmoothing);
            radiusGoal = orbit != null ? orbit.Radius : overviewRadius;
            if (orbit != null) orbit.VerticalAxis.Value = Angle;
            if (focus != null) goal = focus.position;
        }

        void OnEnable()
        {
            foreach (var a in new[] { point, press, scroll, touch0, touch1, touch1Press }) a.Enable();
            press.started += OnPressStarted;
            press.canceled += OnPressEnded;
            touch1Press.started += OnPinchStarted;
        }

        void OnDisable()
        {
            press.started -= OnPressStarted;
            press.canceled -= OnPressEnded;
            touch1Press.started -= OnPinchStarted;
            foreach (var a in new[] { point, press, scroll, touch0, touch1, touch1Press }) a.Disable();
        }

        void OnDestroy()
        {
            foreach (var a in new[] { point, press, scroll, touch0, touch1, touch1Press }) a.Dispose();
        }

        // ---------- Public controls (also used by the on-screen zoom buttons) ----------

        public void ZoomBy(float factor) => Radius = Radius * factor;

        // Back to your token if you have one on the board, else the whole board.
        public void Recenter()
        {
            if (followTarget.HasValue)
            {
                following = FollowEnabled;
                goal = followTarget.Value; // with follow off, this looks once and stays
                Radius = Mathf.Min(Radius, followRadius);
            }
            else { following = false; goal = Vector3.zero; Radius = overviewRadius; }
        }

        // Where your token is (null: not on the board). follow: start following it now, e.g. after
        // you move or when your turn starts; otherwise only an already-following camera tracks it.
        public void SetFollowTarget(Vector3? target, bool follow)
        {
            var first = target.HasValue && !followTarget.HasValue;
            var lost = !target.HasValue && followTarget.HasValue;
            followTarget = target;
            if (!target.HasValue)
            {
                following = false;
                if (lost) Recenter(); // your token left the board (or you left the game): show the whole board
                return;
            }
            if ((follow || first) && FollowEnabled)
            {
                if (!following && first) Radius = followRadius;
                following = true;
            }
        }

        public bool Following => following;

        // Picks whatever station is under a screen point, or null.
        public string StationAt(Vector2 screen)
        {
            var cam = Camera.main;
            if (cam == null) return null;
            return Physics.Raycast(cam.ScreenPointToRay(screen), out var hit, 200f) && hit.collider.TryGetComponent<StationView>(out var st)
                ? st.Id : null;
        }

        // ---------- Pointer handling ----------

        // InputSystemUIInputModule tracks the last pointer (mouse or touch) itself.
        bool OverUi() => EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

        void OnPressStarted(InputAction.CallbackContext _)
        {
            pressPos = lastPos = point.ReadValue<Vector2>();
            pressing = true;
            dragging = false;
            pressStartedOverUi = OverUi();
        }

        void OnPressEnded(InputAction.CallbackContext _)
        {
            if (pressing && !dragging && !pressStartedOverUi && !touch1Press.IsPressed())
            {
                var id = StationAt(point.ReadValue<Vector2>());
                if (id != null) StationTapped?.Invoke(id);
            }
            pressing = false;
            dragging = false;
        }

        void OnPinchStarted(InputAction.CallbackContext _)
        {
            pinchStart = Vector2.Distance(touch0.ReadValue<Vector2>(), touch1.ReadValue<Vector2>());
            radiusAtPinch = Radius;
            dragging = true; // a pinch is never a tap
        }

        void Update()
        {
            var pos = point.ReadValue<Vector2>();

            if (touch1Press.IsPressed())
            {
                var d = Vector2.Distance(touch0.ReadValue<Vector2>(), touch1.ReadValue<Vector2>());
                if (pinchStart > 1f && d > 1f) Radius = radiusAtPinch * pinchStart / d;
                lastPos = pos;
                return;
            }

            if (pressing && !pressStartedOverUi)
            {
                if (!dragging && (pos - pressPos).magnitude > tapPixels) dragging = true;
                if (dragging) { following = false; Pan(pos - lastPos); }
            }
            lastPos = pos;

            MoveCamera();

            var wheel = scroll.ReadValue<float>();
            if (Mathf.Abs(wheel) > 0.01f && !OverUi()) ZoomBy(wheel > 0 ? 0.9f : 1.1f);

            var over = pressing || OverUi() ? null : StationAt(pos);
            if (over != hovered)
            {
                hovered = over;
                board.SetHover(over);
                StationHovered?.Invoke(over);
            }
        }

        // Glide the focus and the zoom to where they're heading, settling without overshoot; the rig
        // keeps a fixed angle around the focus, so the view slides rather than tilts.
        void MoveCamera()
        {
            if (following && followTarget.HasValue) goal = followTarget.Value;
            var dt = Time.unscaledDeltaTime;
            if (focus != null)
                focus.position = Vector3.SmoothDamp(focus.position, goal, ref focusVel, Smoothing, Mathf.Infinity, dt);
            if (orbit != null)
            {
                orbit.Radius = Mathf.SmoothDamp(orbit.Radius, radiusGoal, ref radiusVel, Smoothing * 0.6f, Mathf.Infinity, dt);
                orbit.VerticalAxis.Value = Mathf.MoveTowards(orbit.VerticalAxis.Value, Angle, 120f * dt);
            }
        }

        void Pan(Vector2 deltaPixels)
        {
            var cam = Camera.main;
            if (cam == null || focus == null) return;
            // Drag the board under the finger: move the focus against the drag, on the board plane.
            var right = Vector3.ProjectOnPlane(cam.transform.right, Vector3.up).normalized;
            var fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
            var unitsPerPixel = Radius * 0.0018f;
            var p = goal - (right * deltaPixels.x + fwd * deltaPixels.y) * unitsPerPixel;
            var half = new Vector2(board.Map.Width, board.Map.Height) * BoardView.Scale * 0.5f;
            p.x = Mathf.Clamp(p.x, -half.x, half.x);
            p.z = Mathf.Clamp(p.z, -half.y, half.y);
            focus.position = goal = p; // a drag moves the board straight away, under your finger
            focusVel = Vector3.zero;
        }
    }
}
