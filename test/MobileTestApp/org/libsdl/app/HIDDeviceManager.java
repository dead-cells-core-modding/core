package org.libsdl.app;

public class HIDDeviceManager {
    public native void HIDDeviceRegisterCallback();
    public native void HIDDeviceReleaseCallback();
    public native void HIDDeviceConnected(int deviceId, String identifier, int vendorId, int productId, String serialNumber, int releaseNumber, String manufacturer, String product, int interfaceNumber, int interfaceClass, int interfaceSubclass, int interfaceProtocol, boolean bluetooth, int reportId);
    public native void HIDDeviceOpenPending(int deviceId);
    public native void HIDDeviceOpenResult(int deviceId, boolean opened);
    public native void HIDDeviceDisconnected(int deviceId);
    public native void HIDDeviceInputReport(int deviceId, byte[] value);
    public native void HIDDeviceReportResponse(int deviceId, byte[] value);
}
