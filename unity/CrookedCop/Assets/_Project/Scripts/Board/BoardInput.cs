// Pointer input on the board: tap or click a station to pick it, drag to pan, scroll or pinch to zoom.
// Everything goes through Input System actions with pointer and touch bindings, so it works the same
// with a mouse and on a phone. The camera is a Cinemachine orbital rig around a focus point, which
// follows your own token until you drag the map; Recenter (or your next move) picks it up again.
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

        public event Action<string> StationTapped;
        public event Action<string> StationHovered;      // null when the pointer leaves all stations

        InputAction point, press, scroll, touch0, touch1, touch1Press;
        Vector2 pressPos, lastPos;
        bool pressing, dragging, pressStartedOverUi;
        float pinchStart, radiusAtPinch;
        string hovered;
        Vector3? followTarget;  // your token, when you have one on the board
        bool following;

        public float Radius
        {
            get => orbit != null ? orbit.Radius : 0f;
            set { if (orbit != null) orbit.Radius = Mathf.Clamp(value, minRadius, maxRadius); }
        }

        void Awake()
        {
            point = new InputAction("Point", InputActionType.PassThrough, "<Pointer>/position");
            press = new InputAction("Press", InputActionType.Button, "<Pointer>/press");
            scroll = new InputAction("Zoom", InputActionType.PassThrough, "<Mouse>/scroll/y");
            touch0 = new InputAction("Touch0", InputActionType.PassThrough, "<Touchscreen>/touch0/position");
            touch1 = new InputAction("Touch1", InputActionType.PassThrough, "<Touchscreen>/touch1/position");
            touch1Press = new InputAction("Touch1Press", InputActionType.Button, "<Touchscreen>/touch1/press");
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
            if (followTarget.HasValue) { following = true; Radius = Mathf.Min(Radius, followRadius); }
            else { following = false; if (focus != null) focus.position = Vector3.zero; Radius = overviewRadius; }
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
            if (follow || first)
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

            // Ease the focus toward your token; the orbital rig's damping smooths the rest.
            if (following && followTarget.HasValue && focus != null)
                focus.position = Vector3.Lerp(focus.position, followTarget.Value, 1f - Mathf.Exp(-6f * Time.deltaTime));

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

        void Pan(Vector2 deltaPixels)
        {
            var cam = Camera.main;
            if (cam == null || focus == null) return;
            // Drag the board under the finger: move the focus against the drag, on the board plane.
            var right = Vector3.ProjectOnPlane(cam.transform.right, Vector3.up).normalized;
            var fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
            var unitsPerPixel = Radius * 0.0018f;
            var p = focus.position - (right * deltaPixels.x + fwd * deltaPixels.y) * unitsPerPixel;
            var half = new Vector2(board.Map.Width, board.Map.Height) * BoardView.Scale * 0.5f;
            p.x = Mathf.Clamp(p.x, -half.x, half.x);
            p.z = Mathf.Clamp(p.z, -half.y, half.y);
            focus.position = p;
        }
    }
}
