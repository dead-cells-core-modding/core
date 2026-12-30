package org.libsdl.app;

public class SDLControllerManager {
    public static native void nativeSetupJNI();
    public static native boolean onNativeButton(int deviceId, int keycode, int scancode, boolean down);
    public static native void onNativeAxis(int deviceId, int axis, float value);
    public static native void onNativeHat(int deviceId, int hatId, int x, int y);
    public static native void onNativeSensor(int deviceId, int sensorType, long sensorTimestamp, float x, float y, float z);
    public static native void onNativePowerInfo(int deviceId, int state, int percent);
    public static native void nativeAddJoystick(int deviceId, String deviceName, String deviceDesc, int vendorId, int productId, int buttonMask, int naxes, int axisMask, int nhats, boolean canRumble, boolean hasRgbLed, boolean hasAccelerometer, boolean hasGyroscope, boolean isUsb);
    public static native void nativeRemoveJoystick(int deviceId);
    public static native void nativeAddHaptic(int deviceId, String deviceName);
    public static native void nativeRemoveHaptic(int deviceId);
}
