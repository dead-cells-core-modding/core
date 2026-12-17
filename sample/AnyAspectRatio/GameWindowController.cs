using SDL3;
using Serilog;

namespace AnyAspectRatio
{
    /// <summary>
    /// Controls the size, border and position of the game's SDL window.
    /// </summary>
    internal sealed class GameWindowController
    {
        private const int UpdateIntervalMs = 250;

        private long nextUpdateTick;
        private bool disabled;
        private bool warnedNoWindow;
        private bool warnedNoDisplay;

        /// <summary>
        /// Reapplies the configured window state if the update interval has
        /// elapsed.
        /// </summary>
        /// <param name="settings">The current configuration.</param>
        /// <param name="logger">The logger.</param>
        public void Update( AnyAspectRatioConfig settings, ILogger logger )
        {
            if (disabled)
            {
                return;
            }

            var now = Environment.TickCount64;
            if (now < nextUpdateTick)
            {
                return;
            }

            nextUpdateTick = now + UpdateIntervalMs;
            Apply(settings, logger);
        }

        /// <summary>
        /// Applies the configured window state immediately.
        /// </summary>
        /// <param name="settings">The current configuration.</param>
        /// <param name="logger">The logger.</param>
        public void Apply( AnyAspectRatioConfig settings, ILogger logger )
        {
            if (disabled)
            {
                return;
            }

            try
            {
                ApplyCore(settings, logger);
            }
            catch (Exception ex)
            {
                // Calling SDL can fail when the window backend is not SDL or SDL
                // is not available. Disable window management instead of
                // throwing on every frame.
                disabled = true;
                logger.Error(ex, "Unable to control the game window; window management disabled");
            }
        }

        private void ApplyCore( AnyAspectRatioConfig settings, ILogger logger )
        {
            var window = FindMainWindow();
            if (window == IntPtr.Zero)
            {
                if (!warnedNoWindow)
                {
                    warnedNoWindow = true;
                    logger.Warning("Game window not found; window management will keep retrying");
                }
                return;
            }

            warnedNoWindow = false;

            var flags = SDL.GetWindowFlags(window);

            if ((flags & SDL.WindowFlags.Fullscreen) != 0)
            {
                SDL.SetWindowFullscreen(window, false);
            }

            if (settings.Borderless)
            {
                if ((flags & SDL.WindowFlags.Borderless) == 0)
                {
                    SDL.SetWindowBordered(window, false);
                }
            }
            else if ((flags & SDL.WindowFlags.Borderless) != 0)
            {
                SDL.SetWindowBordered(window, true);
            }

            var display = SDL.GetDisplayForWindow(window);
            if (display == 0 || !SDL.GetDisplayBounds(display, out var screen))
            {
                if (!warnedNoDisplay)
                {
                    warnedNoDisplay = true;
                    logger.Warning("Unable to query the display of the game window");
                }
                return;
            }

            warnedNoDisplay = false;

            var placement = screen;
            if (!settings.Borderless && SDL.GetDisplayUsableBounds(display, out var usable))
            {
                placement = usable;
            }

            var width = settings.Width > 0 ? settings.Width : screen.W;
            var height = settings.Height > 0 ? settings.Height : screen.H;

            SDL.GetWindowSize(window, out var currentWidth, out var currentHeight);
            if (currentWidth != width || currentHeight != height)
            {
                SDL.SetWindowSize(window, width, height);
            }

            SDL.GetWindowBordersSize(window, out var top, out var left, out var bottom, out var right);
            var outerWidth = width + left + right;
            var outerHeight = height + top + bottom;
            var x = placement.X + (placement.W - outerWidth) / 2;
            var y = placement.Y + (placement.H - outerHeight) / 2;

            SDL.GetWindowPosition(window, out var currentX, out var currentY);
            if (currentX != x || currentY != y)
            {
                SDL.SetWindowPosition(window, x, y);
            }
        }

        private static IntPtr FindMainWindow()
        {
            var windows = SDL.GetWindows(out var count);
            if (windows is null || count <= 0)
            {
                return IntPtr.Zero;
            }

            var best = IntPtr.Zero;
            var bestArea = 0;
            foreach (var window in windows)
            {
                if (window == IntPtr.Zero)
                {
                    continue;
                }

                var flags = SDL.GetWindowFlags(window);
                if ((flags & (SDL.WindowFlags.Hidden | SDL.WindowFlags.Utility |
                    SDL.WindowFlags.Tooltip | SDL.WindowFlags.PopupMenu)) != 0)
                {
                    continue;
                }

                if (!SDL.GetWindowSize(window, out var width, out var height) ||
                    width < 320 || height < 180)
                {
                    continue;
                }

                var area = width * height;
                if (area > bestArea)
                {
                    best = window;
                    bestArea = area;
                }
            }

            return best;
        }
    }
}
