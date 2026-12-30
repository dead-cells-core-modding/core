using Android.App;
using Android.Content;
using Android.OS;
using Android.Runtime;

namespace DccmMobileTestApp
{
    [Service(Exported = false)]
    [IntentFilter(new[] { "dev.dccm.mobiletest.START_DCCM" })]
    public class DccmHostService : Service
    {
        private static int started;

        public override IBinder? OnBind( Intent? intent )
        {
            return null;
        }

        public override StartCommandResult OnStartCommand( Intent? intent, StartCommandFlags flags, int startId )
        {
            if (Interlocked.Exchange(ref started, 1) != 0)
            {
                return StartCommandResult.NotSticky;
            }

            var startGame = intent?.GetBooleanExtra("dccm_start_game", false) == true;
            new Thread(() => DccmHostRunner.Run(this, startGame)).Start();
            return StartCommandResult.NotSticky;
        }
    }
}
