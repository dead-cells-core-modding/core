namespace AnyAspectRatio
{
    /// <summary>
    /// Configuration for the any aspect ratio mod.
    /// </summary>
    public sealed class AnyAspectRatioConfig
    {
        /// <summary>
        /// Gets or sets a value indicating whether the mod is enabled.
        /// </summary>
        public bool Enabled { get; set; } = true;

        /// <summary>
        /// Gets or sets a value indicating whether the stage size clamps in
        /// <c>Main.onResize</c> are removed so the stage fills a window of any
        /// aspect ratio.
        /// </summary>
        public bool FillWindow { get; set; } = true;

        /// <summary>
        /// Gets or sets the view scale multiplier. The default value of
        /// <c>1.0</c> keeps the game's normal view.
        /// </summary>
        public double Fov { get; set; } = 1.0;

        /// <summary>
        /// Gets or sets a value indicating whether the mod controls the game
        /// window's border, size and position. Has no effect when
        /// <see cref="Enabled"/> is <see langword="false"/>.
        /// </summary>
        public bool ManageWindow { get; set; } = true;

        /// <summary>
        /// Gets or sets a value indicating whether the game's display mode setter
        /// is locked while the mod manages the window. This prevents the game
        /// from changing the window mode behind the mod's back.
        /// </summary>
        public bool LockDisplayMode { get; set; } = true;

        /// <summary>
        /// Gets or sets a value indicating whether the managed window is
        /// borderless.
        /// </summary>
        public bool Borderless { get; set; } = true;

        /// <summary>
        /// Gets or sets the managed window client width in pixels. Set both
        /// <see cref="Width"/> and <see cref="Height"/> to <c>0</c> to use the
        /// full monitor resolution.
        /// </summary>
        public int Width { get; set; } = 1280;

        /// <summary>
        /// Gets or sets the managed window client height in pixels. Set both
        /// <see cref="Width"/> and <see cref="Height"/> to <c>0</c> to use the
        /// full monitor resolution.
        /// </summary>
        public int Height { get; set; } = 800;
    }
}
