package org.haxe;

import android.app.Activity;
import android.content.Context;
import java.lang.reflect.Field;
import java.util.Map;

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

    public static Activity getActivity()
    {
        try
        {
            Class<?> activityThread = Class.forName("android.app.ActivityThread");
            Object thread = activityThread.getMethod("currentActivityThread").invoke(null);
            Field activitiesField = activityThread.getDeclaredField("mActivities");
            activitiesField.setAccessible(true);
            Object activities = activitiesField.get(thread);
            if (activities instanceof Map)
            {
                for (Object record : ((Map<?, ?>) activities).values())
                {
                    Field activityField = record.getClass().getDeclaredField("activity");
                    activityField.setAccessible(true);
                    Object activity = activityField.get(record);
                    if (activity instanceof Activity)
                    {
                        return (Activity) activity;
                    }
                }
            }
        }
        catch (Throwable ignored)
        {
        }

        return null;
    }
}
