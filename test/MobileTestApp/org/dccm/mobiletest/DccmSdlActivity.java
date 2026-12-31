package org.dccm.mobiletest;

import android.content.Intent;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.view.View;
import android.view.inputmethod.InputMethodManager;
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
        service.putExtra("dccm_run_tests", getIntent().getBooleanExtra("dccm_run_tests", false));
        startService(service);

        Handler handler = new Handler(Looper.getMainLooper());
        handler.postDelayed(new Runnable()
        {
            @Override
            public void run()
            {
                View view = getCurrentFocus();
                InputMethodManager imm = (InputMethodManager)getSystemService(INPUT_METHOD_SERVICE);
                if (view != null && imm != null)
                {
                    imm.hideSoftInputFromWindow(view.getWindowToken(), 0);
                }
                handler.postDelayed(this, 1000);
            }
        }, 5000);
    }
}
