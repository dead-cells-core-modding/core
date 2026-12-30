using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Serilog;

namespace ModCore.Mobile.Utils
{
    /// <summary>
    /// Temporary managed Bilibili SDK bridge. Until the Android host supplies the SDK callbacks,
    /// SDK initialization and ownership queries report success.
    /// </summary>
    internal static class MobileBilibiliHdll
    {
        private static readonly ILogger Logger = Log.ForContext("SourceContext", nameof(MobileBilibiliHdll));
        private static nint authCallback;
        private static nint asyncCallback;

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "init")]
        public static int Init( nint callback )
        {
            authCallback = callback;
            Logger.Information("Temporary Bilibili SDK init succeeded");
            HaxeClosureInvoker.InvokeAuthSuccess(callback);
            return 1;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "shutdown")]
        public static void Shutdown()
        {
            authCallback = 0;
            asyncCallback = 0;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "is_sdk_init")]
        public static int IsSdkInit()
        {
            return 1;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "login")]
        public static void Login()
        {
            Logger.Information("Temporary Bilibili SDK login accepted");
            HaxeClosureInvoker.InvokeAuthSuccess(authCallback);
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "delete_account")]
        public static void DeleteAccount( nint callback )
        {
            asyncCallback = callback;
            HaxeClosureInvoker.InvokeAsyncSuccess(callback);
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "is_game_owner")]
        public static int IsGameOwner()
        {
            return 1;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "purchase_game")]
        public static void PurchaseGame( int flag, nint callback )
        {
            asyncCallback = callback;
            HaxeClosureInvoker.InvokeAsyncSuccess(callback);
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "create_role")]
        public static void CreateRole()
        {
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "show_privacy_policy")]
        public static void ShowPrivacyPolicy( nint callback )
        {
            asyncCallback = callback;
            HaxeClosureInvoker.InvokeAsyncSuccess(callback);
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "show_user_agreement")]
        public static void ShowUserAgreement( nint callback )
        {
            asyncCallback = callback;
            HaxeClosureInvoker.InvokeAsyncSuccess(callback);
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "add_product")]
        public static void AddProduct( nint product )
        {
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "restore_purchases")]
        public static void RestorePurchases( nint callback )
        {
            asyncCallback = callback;
            HaxeClosureInvoker.InvokeAsyncSuccess(callback);
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "purchase_dlc")]
        public static void PurchaseDlc( nint product, nint callback )
        {
            asyncCallback = callback;
            HaxeClosureInvoker.InvokeAsyncSuccess(callback);
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "is_dlc_owner")]
        public static int IsDlcOwner( nint product )
        {
            return 1;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "open_cloud_manager")]
        public static void OpenCloudManager( nint product, nint callback )
        {
            asyncCallback = callback;
            HaxeClosureInvoker.InvokeAsyncSuccess(callback);
        }
    }
}
