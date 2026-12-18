using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace InsightsSamples.Common
{
    /// <summary>
    /// Mouse and touch input for stations: hover highlights, click or tap activates, and holding the button on
    /// a draggable prop drags it. No pointer lock.
    /// </summary>
    public class StationPointer : MonoBehaviour
    {
        private StationInteractable _hovered;
        private StationDraggable _dragging;
        private InputAction _press;
        // A slow frame can hold more than one press, such as a fast double tap during a hitch: each one counts.
        private readonly Queue<(Vector2 position, double time)> _presses = new Queue<(Vector2, double)>();
        private bool _released;
        private StationInteractable _lastActivated;
        private double _lastActivationStarted = double.NegativeInfinity;
        private double _lastActivationEnded = double.NegativeInfinity;

        private void OnEnable()
        {
            // An action sees every press, even one released within the same frame (a quick tap, or a click
            // from a browser automation tool), which polling wasPressedThisFrame can miss.
            _press = new InputAction("Station Press", InputActionType.Button, "<Pointer>/press");
            _press.performed += HandlePress;
            _press.canceled += HandleRelease;
            _press.Enable();
        }

        private void OnDisable()
        {
            _press.performed -= HandlePress;
            _press.canceled -= HandleRelease;
            _press.Dispose();
            _press = null;
            EndDrag();
        }

        private void Update()
        {
            var pointer = Pointer.current;
            var camera = Camera.main;
            var released = _released;
            _released = false;
            if (pointer == null || camera == null || ShellSignals.SdkPromptOpen)
            {
                _presses.Clear();
                SetHovered(null);
                EndDrag();
                return;
            }

            var position = pointer.position.ReadValue();
            if (_dragging != null)
            {
                _presses.Clear();
                _dragging.DragTo(camera.ScreenPointToRay(position));
                if (released) EndDrag();
                return;
            }

            SetHovered(TargetAt(camera, position)?.GetComponent<StationInteractable>());
            while (_presses.Count > 0)
            {
                var (pressedAt, pressTime) = _presses.Dequeue();
                var target = TargetAt(camera, pressedAt);
                var draggable = target != null ? target.GetComponent<StationDraggable>() : null;
                if (draggable != null && draggable.Interactable)
                {
                    _presses.Clear();
                    _dragging = draggable;
                    draggable.BeginDrag(camera.ScreenPointToRay(pressedAt));
                    if (released) EndDrag();
                    return;
                }
                if (target != null) Activate(target.GetComponent<StationInteractable>(), pressTime);
            }
        }

        private void Activate(StationInteractable interactable, double pressTime)
        {
            if (interactable == null) return;
            // An activation that ends a session can hold the main thread while the SDK sends what's queued, and presses
            // made meanwhile arrive once it returns. One on the same prop made during that activation means "nothing
            // happened yet", not "again". A press made before it started, such as a fast second tap on a keypad key, still
            // counts.
            if (interactable == _lastActivated && pressTime >= _lastActivationStarted && pressTime <= _lastActivationEnded)
                return;
            _lastActivationStarted = InputState.currentTime;
            interactable.Activate();
            _lastActivated = interactable;
            _lastActivationEnded = InputState.currentTime;
        }

        private void HandlePress(InputAction.CallbackContext context)
        {
            if (context.control.device is Pointer pointer)
                _presses.Enqueue((pointer.position.ReadValue(), context.time));
        }

        private void HandleRelease(InputAction.CallbackContext context) => _released = true;

        private void EndDrag()
        {
            if (_dragging != null) _dragging.EndDrag();
            _dragging = null;
        }

        /// <summary>The station prop under a screen position, ignoring trigger colliders such as gaze targets'.</summary>
        internal static Component TargetAt(Camera camera, Vector2 position)
        {
            if (!camera.pixelRect.Contains(position) || PointerOverUi() ||
                !Physics.Raycast(camera.ScreenPointToRay(position), out var hit, 50f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return null;

            var interactable = hit.collider.GetComponentInParent<StationInteractable>();
            if (interactable != null && interactable.Interactable) return interactable;
            var draggable = hit.collider.GetComponentInParent<StationDraggable>();
            return draggable != null && draggable.Interactable ? draggable : null;
        }

        private void SetHovered(StationInteractable target)
        {
            if (_hovered == target) return;
            if (_hovered != null) _hovered.SetHovered(false);
            _hovered = target;
            if (_hovered != null) _hovered.SetHovered(true);
        }

        internal static bool PointerOverUi() =>
            EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }
}
