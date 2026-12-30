package org.libsdl.app;

public class SDLAudioManager {
    public static native void nativeSetupJNI();
    public static native void nativeAddAudioDevice(boolean recording, String name, int deviceId);
    public static native void nativeRemoveAudioDevice(boolean recording, int deviceId);
}
