using System.Drawing;
using System.Windows.Forms;

namespace WinMemoryCleaner
{
    /// <summary>
    /// Tray Icon Context Menu Control
    /// </summary>
    /// <seealso cref="ContextMenuStrip" />
    public sealed class TrayIconContextMenuControl : ContextMenuStrip
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="TrayIconContextMenuControl" /> class.
        /// </summary>
        public TrayIconContextMenuControl()
        {
            BackColor = Color.FromArgb(22, 31, 40);
            ForeColor = Color.FromArgb(237, 244, 249);
            ItemAdded += (sender, e) =>
            {
                if (e.Item is ToolStripMenuItem)
                    e.Item.Padding = new Padding(12, 6, 12, 6);
            };
            Padding = new Padding(4);
            Renderer = new ToolStripRenderer();
            ShowCheckMargin = false;
            ShowImageMargin = false;

            // Rounded border
            var windowCornerPreference = Constants.Windows.DesktopWindowManager.Value.WindowCornerPreferenceRound;
            NativeMethods.DwmSetWindowAttribute(Handle, Constants.Windows.DesktopWindowManager.Attribute.WindowCornerPreference, ref windowCornerPreference, sizeof(int));

            // Border color
            var borderColor = ColorTranslator.ToWin32(GetBorderColor());
            NativeMethods.DwmSetWindowAttribute(Handle, Constants.Windows.DesktopWindowManager.Attribute.BorderColor, ref borderColor, sizeof(int));
        }

        /// <summary>
        /// Gets the border color matching the main window theme.
        /// </summary>
        /// <returns>Border color for consistency with main window</returns>
        private static Color GetBorderColor()
        {
            return Color.FromArgb(57, 69, 80);
        }

        /// <summary>
        /// Tool Strip Renderer
        /// </summary>
        /// <seealso cref="ToolStripProfessionalRenderer" />
        public class ToolStripRenderer : ToolStripProfessionalRenderer
        {
            /// <summary>
            /// Initializes a new instance of the <see cref="ToolStripRenderer" /> class.
            /// </summary>
            public ToolStripRenderer()
                : base(new ToolStripColorTable())
            {
                RoundedEdges = true;
            }

            /// <summary>
            /// </summary>
            /// <param name="e">A <see cref="T:System.Windows.Forms.ToolStripItemTextRenderEventArgs" /> that contains the event data.</param>
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = !e.Item.Enabled ? Color.FromArgb(124, 140, 153)
                    : e.Item.Selected ? Color.FromArgb(126, 230, 202) : e.ToolStrip.ForeColor;
                base.OnRenderItemText(e);
            }

            /// <summary>
            /// </summary>
            /// <param name="e">A <see cref="T:System.Windows.Forms.ToolStripItemRenderEventArgs" /> that contains the event data.</param>
            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (e.Item.Enabled && e.Item.Selected)
                    using (var brush = new SolidBrush(Color.FromArgb(40, 56, 66)))
                        e.Graphics.FillRectangle(brush, 0, 0, e.Item.Width, e.Item.Height);
            }

            /// <summary>
            /// </summary>
            /// <param name="e">A <see cref="T:System.Windows.Forms.ToolStripSeparatorRenderEventArgs" /> that contains the event data.</param>
            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                var toolStripSeparator = e.Item as ToolStripSeparator;

                if (toolStripSeparator == null)
                {
                    base.OnRenderSeparator(e);
                    return;
                }

                using (var pen = new Pen(GetBorderColor(), 1))
                {
                    var y = toolStripSeparator.Height / 2;
                    e.Graphics.DrawLine(pen, 0, y, toolStripSeparator.Width, y);
                }
            }

            /// <summary>
            /// ToolStrip Color Table
            /// </summary>
            /// <seealso cref="ProfessionalColorTable" />
            public class ToolStripColorTable : ProfessionalColorTable
            {
                /// <summary>
                /// Gets the color that is the border color to use on a <see cref="T:System.Windows.Forms.MenuStrip" />.
                /// </summary>
                public override Color MenuBorder
                {
                    get { return GetBorderColor(); }
                }

                /// <summary>
                /// Gets the starting color of the gradient used when a top-level ToolStripMenuItem is pressed down.
                /// </summary>
                public override Color MenuItemPressedGradientBegin
                {
                    get { return Color.Transparent; }
                }

                /// <summary>
                /// Gets the end color of the gradient used when a top-level ToolStripMenuItem is pressed down.
                /// </summary>
                public override Color MenuItemPressedGradientEnd
                {
                    get { return Color.Transparent; }
                }

                /// <summary>
                /// Gets the solid color to use when the menu item is selected.
                /// </summary>
                public override Color MenuItemSelected
                {
                    get { return Color.Transparent; }
                }

                /// <summary>
                /// Gets the starting color of the gradient used when the ToolStripMenuItem is selected.
                /// </summary>
                public override Color MenuItemSelectedGradientBegin
                {
                    get { return Color.Transparent; }
                }

                /// <summary>
                /// Gets the end color of the gradient used when the ToolStripMenuItem is selected.
                /// </summary>
                public override Color MenuItemSelectedGradientEnd
                {
                    get { return Color.Transparent; }
                }
            }
        }
    }
}