using UnityEngine;
using UnityEngine.InputSystem;

namespace HeroTown.Game
{
    /// <summary>
    /// Orthographic isometric camera. WASD/arrows pan, the mouse wheel zooms, Q/E rotate in 60-degree steps
    /// (one hex side at a time). Buttons on screen call <see cref="ZoomBy"/> and <see cref="RotateBy"/>.
    /// </summary>
    public sealed class CameraRig : MonoBehaviour
    {
        const float Pitch = 50f;
        const float RotateStep = 60f;
        /// <summary>World units to aim below the map centre so the card tray doesn't cover it.</summary>
        const float TrayOffset = 1f;

        public float PanSpeed = 8f;
        public float MinZoom = 3.5f;
        public float MaxZoom = 14f;
        public float PanLimit = 9f;

        Camera cam;
        Vector3 anchor;
        Vector3 focus;
        Vector3 targetFocus;
        float targetZoom = 7f;
        float yaw = 30f;
        float targetYaw = 30f;

        public Camera Camera => cam;
        public bool InputEnabled { get; set; } = true;
        /// <summary>While placing a building, Q/E turn the building instead of the camera.</summary>
        public bool RotationLocked { get; set; }
        /// <summary>Right-drag turns the view; off while the path tool uses right-click to remove paths.</summary>
        public bool RightDragEnabled { get; set; } = true;

        public void Init(Camera camera)
        {
            cam = camera;
            cam.orthographic = true;
            cam.orthographicSize = targetZoom;
            cam.transform.rotation = Quaternion.Euler(Pitch, yaw, 0f);
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.72f, 0.82f);
        }

        /// <summary>Sets how far out the camera is zoomed (orthographic size).</summary>
        public void SetZoom(float size) => targetZoom = Mathf.Clamp(size, MinZoom, MaxZoom);

        /// <summary>Jumps the zoom straight to a size this frame (for transitions); the target zoom is unchanged.</summary>
        public void SnapZoom(float size)
        {
            if (cam != null) cam.orthographicSize = size;
        }

        /// <summary>Zooms towards a size beyond the normal limits (for transitions).</summary>
        public void ZoomUnclamped(float size) => targetZoom = size;

        /// <summary>Positive zooms out, negative zooms in.</summary>
        public void ZoomBy(float amount) => SetZoom(targetZoom + amount);

        /// <summary>Turns the view around the point it's looking at; positive is clockwise.</summary>
        public void RotateBy(float degrees) => targetYaw += degrees;

        public void RotateStepLeft() => RotateBy(-RotateStep);
        public void RotateStepRight() => RotateBy(RotateStep);

        /// <summary>Jumps to look at a map's centre (used when moving between town, areas and the world map).</summary>
        public void LookAt(Vector3 point, bool instant)
        {
            anchor = point;
            targetFocus = point;
            if (instant) focus = point;
        }

        void LateUpdate()
        {
            if (cam == null) return;
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;

            if (InputEnabled && keyboard != null)
            {
                if (keyboard.qKey.wasPressedThisFrame && !RotationLocked) RotateStepLeft();
                if (keyboard.eKey.wasPressedThisFrame && !RotationLocked) RotateStepRight();

                var input = Vector2.zero;
                if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) input.y += 1;
                if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) input.y -= 1;
                if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) input.x += 1;
                if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) input.x -= 1;

                var forward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
                var right = Vector3.ProjectOnPlane(cam.transform.right, Vector3.up).normalized;
                targetFocus += (forward * input.y + right * input.x) * (PanSpeed * Time.unscaledDeltaTime * targetZoom / 7f);
                var offset = Vector3.ClampMagnitude(targetFocus - anchor, PanLimit);
                targetFocus = anchor + offset;
            }

            if (InputEnabled && mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f) ZoomBy(-Mathf.Sign(scroll) * 0.6f);

                // Hold the right mouse button and drag sideways to turn the view freely.
                if (RightDragEnabled && !RotationLocked && mouse.rightButton.isPressed)
                {
                    float dx = mouse.delta.ReadValue().x;
                    if (Mathf.Abs(dx) > 0.01f)
                    {
                        targetYaw += dx * 0.35f;
                        yaw = targetYaw;
                    }
                }
            }

            float t = 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime);
            yaw = Mathf.Lerp(yaw, targetYaw, 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));
            focus = Vector3.Lerp(focus, targetFocus, t);
            cam.orthographicSize = Mathf.Lerp(cam.orthographicSize, targetZoom, t);
            cam.transform.rotation = Quaternion.Euler(Pitch, yaw, 0f);

            var flatForward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
            var aim = focus - flatForward * TrayOffset;
            cam.transform.position = aim - cam.transform.forward * 40f;
        }
    }
}
