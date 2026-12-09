using Invector.vCharacterController;
using UnityStandardAssets.CrossPlatformInput;

namespace OpenworldCrime.Controls
{
    /// <summary>
    /// Reads an Invector <see cref="GenericInput"/> so its on-screen control always works in mobile mode. Invector's
    /// GenericInput first checks the name against Unity's Input Manager (Input.GetButton) and returns nothing - with a warning
    /// every call - when the axis is not defined there, even though mobile input never comes from the Input Manager. Virtual
    /// inputs that only the touch controls write (the helicopter / plane stick and buttons) are therefore read straight from
    /// <see cref="CrossPlatformInputManager"/> under the GenericInput's mobile name. Keyboard / joystick go through GenericInput
    /// unchanged. Stateless helper, no allocation.
    /// </summary>
    public static class TouchAwareInput
    {
        private static bool IsMobile => vInput.instance != null && vInput.instance.inputDevice == InputDevice.Mobile;

        public static bool GetButton(GenericInput input)
        {
            if (input == null || !input.useInput) return false;
            if (IsMobile) return !string.IsNullOrEmpty(input.mobile) && CrossPlatformInputManager.GetButton(input.mobile);
            return input.GetButton();
        }

        public static float GetAxis(GenericInput input)
        {
            if (input == null || !input.useInput) return 0f;
            if (IsMobile)
            {
                if (string.IsNullOrEmpty(input.mobile)) return 0f;
                float value = CrossPlatformInputManager.GetAxis(input.mobile);
                return input.mobileAxisInvert ? -value : value;
            }
            return input.GetAxis();
        }
    }
}
