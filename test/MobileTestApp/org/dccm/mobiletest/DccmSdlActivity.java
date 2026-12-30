package org.dccm.mobiletest;

import android.content.Intent;
import android.os.Bundle;
import org.libsdl.app.SDLActivity;

public class DccmSdlActivity extends SDLActivity
{
    @Override
    protected String[] getLibraries()
    {
        return new String[] { "SDL3" };
    }

    @Override
    protected void main()
    {
        while (!isFinishing())
        {
            try
            {
                Thread.sleep(1000);
            }
            catch (InterruptedException ignored)
            {
                break;
            }
        }
    }

    @Override
    protected void onCreate(Bundle savedInstanceState)
    {
        super.onCreate(savedInstanceState);
        Intent service = new Intent("dev.dccm.mobiletest.START_DCCM");
        service.setPackage(getPackageName());
        service.putExtra("dccm_start_game", getIntent().getBooleanExtra("dccm_start_game", false));
        startService(service);
    }
}
