package org.libsdl.app;

import android.app.Activity;
import android.content.Context;
import android.content.res.AssetManager;
import android.view.Surface;
import java.io.File;

public class SDLActivity {
    public static Activity getContext() {
        return org.haxe.HashLinkActivity.getActivity();
    }

    public static String getPackageName() {
        Context context = getContext();
        return context == null ? "dev.dccm.mobiletest" : context.getPackageName();
    }

    public static File getFilesDir() {
        Context context = getContext();
        return context == null ? new File("/data/data/dev.dccm.mobiletest/files") : context.getFilesDir();
    }

    public static AssetManager getAssets() {
        Context context = getContext();
        return context == null ? null : context.getAssets();
    }

    public static void showFileDialog(String ignored) {
    }

    public static void requestPermission(String permission, int requestCode) {
    }

    public static boolean showToast(String message, int duration, int gravity, int xOffset, int yOffset) {
        return false;
    }

    public static boolean sendMessage(int command, int param) {
        return false;
    }

    public static int openFileDescriptor(String path, String mode, boolean async) {
        return -1;
    }

    public static void manualBackButton() {
    }

    public static boolean showFileDialog(String[] fileList, boolean save, int filter, String defaultName, int requestCode) {
        return false;
    }

    public static String[] getSAFDocumentChildrenNames(String uri) {
        return new String[0];
    }

    public static SAFDocument getSAFDocument(String uri) {
        return null;
    }

    public static String getPreferredLocales() {
        return "";
    }

    public static void setBackButtonTrapEnabled(boolean enabled) {
    }

    public static String clipboardGetText() {
        return "";
    }

    public static boolean clipboardHasText() {
        return false;
    }

    public static void clipboardSetText(String text) {
    }

    public static int createCustomCursor(int[] colors, int width, int height, int hotSpotX, int hotSpotY) {
        return 0;
    }

    public static void destroyCustomCursor(int cursorId) {
    }

    public static Surface getNativeSurface() {
        return null;
    }

    public static void initTouch() {
    }

    public static void minimizeWindow() {
    }

    public static boolean setActivityTitle(String title) {
        return false;
    }

    public static boolean setCustomCursor(int cursorId) {
        return false;
    }

    public static void setDesiredHDRHeadroom(float headroom) {
    }

    public static void setOrientation(int orientation, int resizable, boolean hintFullscreenMode, String hintResizable) {
    }

    public static boolean setRelativeMouseEnabled(boolean enabled) {
        return false;
    }

    public static boolean setSystemCursor(int cursorId) {
        return false;
    }

    public static void setWindowStyle(boolean fullscreen) {
    }

    public static boolean shouldMinimizeOnFocusLoss() {
        return false;
    }

    public static boolean showTextInput(int x, int y, int w, int h, int inputType) {
        return false;
    }

    public static boolean supportsRelativeMouse() {
        return false;
    }

    public static class SAFDocument {
    }

    public static String getDeviceFormFactor() {
        return "Phone";
    }

    public static boolean getManifestEnvironmentVariables() {
        return false;
    }

    public static boolean isAndroidTV() {
        return false;
    }

    public static boolean isChromebook() {
        return false;
    }

    public static boolean isDeXMode() {
        return false;
    }

    public static boolean isGooglePlayOnPC() {
        return false;
    }

    public static boolean isTablet() {
        return false;
    }

    public static boolean openURL(String url) {
        return false;
    }

    public static native String nativeGetVersion();
    public static native void nativeSetupJNI();
    public static native int nativeGetCompiledSubsystems();
    public static native boolean nativeIsHIDAPIEnabled();
    public static native void nativeInitMainThread();
    public static native void nativeCleanupMainThread();
    public static native int nativeRunMain(String library, String function, Object array);
    public static native void nativeLowMemory();
    public static native void onNativeLocaleChanged();
    public static native void onNativeDarkModeChanged(boolean enabled);
    public static native void nativeSendQuit();
    public static native void nativeQuit();
    public static native void nativePause();
    public static native void nativeResume();
    public static native void nativeFocusChanged(boolean hasFocus);
    public static native String nativeGetHint(String name);
    public static native boolean nativeGetHintBoolean(String name, boolean defaultValue);
    public static native void nativeSetenv(String name, String value);
    public static native void nativePermissionResult(int requestCode, boolean result);
    public static native boolean nativeAllowRecreateActivity();
    public static native int nativeCheckSDLThreadCounter();
    public static native void onNativeFileDialog(int requestCode, String[] fileList, int filter);
    public static native void onNativeDropFile(String filename);
    public static native void nativeSetScreenResolution(int surfaceWidth, int surfaceHeight, int deviceWidth, int deviceHeight, float density, float rate);
    public static native void nativeSetScreenHDRHeadroom(float headroom);
    public static native void onNativeResize();
    public static native void nativeSetNaturalOrientation(int orientation);
    public static native void onNativeRotationChanged(int rotation);
    public static native void onNativeInsetsChanged(int left, int right, int top, int bottom);
    public static native void nativeAddTouch(int touchId, String name);
    public static native void onNativeSurfaceCreated();
    public static native void onNativeSurfaceChanged();
    public static native void onNativeSurfaceDestroyed();
    public static native void onNativeScreenKeyboardShown();
    public static native void onNativeScreenKeyboardHidden();
    public static native void onNativeKeyDown(int keycode);
    public static native void onNativeKeyUp(int keycode);
    public static native boolean onNativeSoftReturnKey();
    public static native void onNativeKeyboardFocusLost();
    public static native void onNativeTouch(int touchDeviceId, int pointerFingerId, int action, float x, float y, float p);
    public static native void onNativePinchStart(float spanX, float spanY, float focusX, float focusY);
    public static native void onNativePinchUpdate(float scale, float spanX, float spanY, float focusX, float focusY);
    public static native void onNativePinchEnd();
    public static native void onNativeMouse(int button, int action, float x, float y, boolean relative);
    public static native void onNativePen(int penId, int deviceType, int button, int action, float x, float y, float p);
    public static native void onNativeClipboardChanged();
}
