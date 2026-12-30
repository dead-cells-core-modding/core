package org.haxe;

import android.content.Context;

public class HashLinkActivity
{
    public static Context getContext()
    {
        try
        {
            Class<?> activityThread = Class.forName("android.app.ActivityThread");
            return (Context) activityThread.getMethod("currentApplication").invoke(null);
        }
        catch (Throwable ignored)
        {
            return null;
        }
    }
}
