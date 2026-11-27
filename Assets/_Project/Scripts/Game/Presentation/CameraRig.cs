using UnityEngine;
using UnityEngine.InputSystem;

namespace HeroTown.Game
{
    /// <summary>Orthographic isometric camera: WASD/arrows to pan, mouse wheel to zoom.</summary>
    public sealed class CameraRig : MonoBehaviour
    {
        public float PanSpeed = 8f;
        public float MinZoom = 3.5f;
        public float MaxZoom = 11f;
        public float PanLimit = 9f;

        Camera cam;
        Vector3 anchor;
        Vector3 focus;
        Vector3 targetFocus;
        float targetZoom = 7f;

        public Camera Camera => cam;
        public bool InputEnabled { get; set; } = true;

        public void Init(Camera camera)
        {
            cam = camera;
            cam.orthographic = true;
            cam.orthographicSize = targetZoom;
            cam.transform.rotation = Quaternion.Euler(50f, 30f, 0f);
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.72f, 0.82f);
        }

        /// <summary>Jumps to look at a map's centre (used when switching Factory / Town view).</summary>
        public void LookAt(Vector3 point, bool instant)
        {
            // Aim a little below the map centre so the card tray at the bottom of the screen doesn't cover it.
            if (cam != null) point -= Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized * 1.0f;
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
                if (Mathf.Abs(scroll) > 0.01f)
                    targetZoom = Mathf.Clamp(targetZoom - Mathf.Sign(scroll) * 0.6f, MinZoom, MaxZoom);
            }

            focus = Vector3.Lerp(focus, targetFocus, 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime));
            cam.orthographicSize = Mathf.Lerp(cam.orthographicSize, targetZoom, 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime));
            cam.transform.position = focus - cam.transform.forward * 40f;
        }
    }
}
