using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace S.UI
{
    // After a page change, wait for new navigation input before giving a button focus.
    internal sealed class MenuNavigation : MonoBehaviour
    {
        Selectable entry;
        int openedFrame;
        bool axisHeld;

        internal static void Open(Selectable first = null)
        {
            var events = EventSystem.current;
            if (!events) return;
            events.SetSelectedGameObject(null);
            if (!events.TryGetComponent<MenuNavigation>(out var navigation))
            {
                if (!first) return;
                navigation = events.gameObject.AddComponent<MenuNavigation>();
            }
            navigation.entry = first;
            navigation.openedFrame = Time.frameCount;
            navigation.axisHeld = events.currentInputModule is StandaloneInputModule module && DirectionHeld(module);
            navigation.enabled = first != null;
        }

        static bool DirectionHeld(StandaloneInputModule module) =>
            Mathf.Abs(module.input.GetAxisRaw(module.verticalAxis)) > .6f ||
            Mathf.Abs(module.input.GetAxisRaw(module.horizontalAxis)) > .6f;

        void LateUpdate()
        {
            var events = EventSystem.current;
            if (!entry || !entry.isActiveAndEnabled) { enabled = false; return; }
            if (!events || !events.isFocused || !events.sendNavigationEvents ||
                !(events.currentInputModule is StandaloneInputModule module)) return;
            bool held = DirectionHeld(module);
            bool pressed = held && !axisHeld || module.input.GetButtonDown(module.submitButton);
            axisHeld = held;
            if (Time.frameCount > openedFrame && pressed && !events.currentSelectedGameObject && entry.IsInteractable())
                entry.Select();
        }
    }
}
