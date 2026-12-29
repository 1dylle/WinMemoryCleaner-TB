using System;
using System.Drawing;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;
using System.Windows.Input;
using Cursors = System.Windows.Input.Cursors;
using WpfApplication = System.Windows.Application;

namespace WinMemoryCleaner
{
    /// <summary>
    /// Displays memory use and commands in the notification area.
    /// </summary>
    public class NotificationService : INotificationService
    {
        private readonly NotifyIcon _notifyIcon;
        private readonly object _trayLock = new object();
        private readonly NumberIconCache _numberIcons = new NumberIconCache();
        private Memory _memory = new Memory();
        private ToolStripItem _optimizeItem;
        private ToolStripItem _exitItem;
        private volatile bool _disposed;
        private bool _isOptimizing;

        /// <summary>
        /// Initializes the notification icon and its menu.
        /// </summary>
        public NotificationService(NotifyIcon notifyIcon)
        {
            _notifyIcon = notifyIcon;
            if (_notifyIcon == null)
                return;

            TaskbarAppearance.Changed += RefreshColor;
            Initialize();
        }

        /// <summary>
        /// Updates the notification area menu and tooltip for the current language.
        /// </summary>
        public void Initialize()
        {
            lock (_trayLock)
            {
                if (_disposed || _notifyIcon == null)
                    return;

                var previousMenu = _notifyIcon.ContextMenuStrip;
                var menu = new TrayIconContextMenuControl();
                menu.Items.Add(Localizer.String.Home, null, (sender, args) => App.OpenHome());
                _optimizeItem = menu.Items.Add(Localizer.String.Optimize, null, (sender, args) => App.OptimizeFromTray());
                menu.Items.Add(Localizer.String.Refresh, null, (sender, args) => TaskbarAppearance.Refresh());
                menu.Items.Add(new ToolStripSeparator());
                _exitItem = menu.Items.Add(Localizer.String.Exit, null, (sender, args) => App.Shutdown());
                _notifyIcon.ContextMenuStrip = menu;

                if (previousMenu != null)
                    previousMenu.Dispose();

                _notifyIcon.Text = GetText(_memory);
                RefreshIcon();
                _notifyIcon.Visible = true;
            }
        }

        /// <summary>
        /// Releases the notification icon, its menu, and the theme subscription.
        /// </summary>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// Releases the notification area resources.
        /// </summary>
        protected virtual void Dispose(bool disposing)
        {
            if (!disposing)
                return;

            lock (_trayLock)
            {
                if (_disposed)
                    return;

                _disposed = true;
                TaskbarAppearance.Changed -= RefreshColor;

                if (_notifyIcon != null)
                {
                    var menu = _notifyIcon.ContextMenuStrip;
                    _notifyIcon.Visible = false;
                    _notifyIcon.Dispose();
                    if (menu != null)
                        menu.Dispose();
                }

                _numberIcons.Dispose();
            }
        }

        /// <summary>
        /// Shows or hides the loading cursor and enables/disables the context menu
        /// </summary>
        /// <param name="running">if set to <c>true</c> shows loading cursor and disables menu</param>
        public void Loading(bool running)
        {
            var app = WpfApplication.Current;
            if (_disposed || app == null || app.Dispatcher.HasShutdownStarted)
                return;

            app.Dispatcher.Invoke((Action)delegate
            {
                if (_disposed)
                    return;
                Mouse.OverrideCursor = running ? Cursors.Wait : null;

                if (_optimizeItem != null)
                    _optimizeItem.Enabled = !running;
                if (_exitItem != null)
                    _exitItem.Enabled = !running;
            });
        }

        /// <summary>
        /// Displays a balloon tip notification from the system tray
        /// /// </summary>
        /// <param name="message">The notification message text</param>
        /// <param name="title">The notification title</param>
        /// <param name="timeout">The time period in seconds to display the notification</param>
        /// <param name="icon">The notification icon type</param>
        public void Notify(string message, string title = null, int timeout = 5, Enums.Icon.Notification icon = Enums.Icon.Notification.None)
        {
            if (_disposed || _notifyIcon == null)
                return;

            try
            {
                _notifyIcon.ShowBalloonTip(timeout * 1000, title, message, (ToolTipIcon)icon);
            }
            catch (Exception ex)
            {
                Logger.Debug(ex);
            }
        }

        /// <summary>
        /// Updates the tray from the latest memory sample.
        /// </summary>
        public void Update(Memory memory, bool isOptimizing = false)
        {
            if (memory == null)
                throw new ArgumentNullException("memory");

            lock (_trayLock)
            {
                if (_disposed || _notifyIcon == null)
                    return;

                _memory = memory;
                _isOptimizing = isOptimizing;

                try
                {
                    var text = GetText(memory);
                    if (_notifyIcon.Text != text)
                        _notifyIcon.Text = text;

                    RefreshIcon();
                }
                catch (Exception ex)
                {
                    Logger.Debug(ex);
                }
            }
        }

        private void RefreshColor()
        {
            lock (_trayLock)
            {
                if (_disposed)
                    return;

                try
                {
                    RefreshIcon();
                }
                catch (Exception ex)
                {
                    Logger.Debug(ex);
                }
            }
        }

        private void RefreshIcon()
        {
            var percentage = _memory.Physical.Used.Percentage;
            var theme = TaskbarAppearance.Theme;
            if (_memory.Physical.Total.Bytes == 0 || theme == 0)
            {
                if (_notifyIcon.Icon == null)
                    _notifyIcon.Icon = SystemIcons.Application;
                return;
            }
            var textColor = GetTextColor(percentage, theme, _isOptimizing);
            var icon = _numberIcons.Get(percentage, textColor);
            if (!ReferenceEquals(icon, _notifyIcon.Icon))
                _notifyIcon.Icon = icon;
        }

        // Accessed under _trayLock. Keep just the last two frames for repeated theme switches.
        private sealed class NumberIconCache : IDisposable
        {
            private struct Frame
            {
                internal int Percentage;
                internal Color TextColor;
                internal Icon Icon;

                internal bool Matches(int percentage, Color textColor)
                {
                    return Icon != null && Percentage == percentage && TextColor == textColor;
                }
            }

            private Frame _current;
            private Frame _previous;

            internal Icon Get(int percentage, Color textColor)
            {
                if (_current.Matches(percentage, textColor))
                    return _current.Icon;

                var next = _previous;
                if (!next.Matches(percentage, textColor))
                {
                    next = new Frame
                    {
                        Percentage = percentage,
                        TextColor = textColor,
                        Icon = DrawNumber(percentage, textColor)
                    };
                    if (_previous.Icon != null)
                        _previous.Icon.Dispose();
                }

                _previous = _current;
                _current = next;
                return _current.Icon;
            }

            public void Dispose()
            {
                if (_current.Icon != null)
                    _current.Icon.Dispose();
                if (_previous.Icon != null)
                    _previous.Icon.Dispose();
            }
        }

        internal static Color GetTextColor(int percentage, uint theme, bool cleaning)
        {
            if (cleaning)
                return theme == 1 ? Color.DarkGreen : Color.LightGreen;
            if (percentage >= Settings.TrayIconDangerLevel)
                return Settings.TrayIconDangerColor;
            if (percentage >= Settings.TrayIconWarningLevel)
                return Settings.TrayIconWarningColor;
            return theme == 1 ? Color.Black : Color.White;
        }

        private static Icon DrawNumber(int percentage, Color textColor)
        {
            using (var image = new Bitmap(16, 16))
            using (var graphics = Graphics.FromImage(image))
            using (var brush = new SolidBrush(textColor))
            using (var font = new Font("Consolas", percentage >= 100 ? 9F : 14F, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                graphics.Clear(Color.Transparent);
                graphics.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
                var text = percentage.ToString(CultureInfo.InvariantCulture);
                graphics.DrawString(text, font, brush, 8F, 9F, format);

                var handle = image.GetHicon();
                try
                {
                    using (var icon = Icon.FromHandle(handle))
                        return (Icon)icon.Clone();
                }
                finally
                {
                    NativeMethods.DestroyIcon(handle);
                }
            }
        }

        private static string GetText(Memory memory)
        {
            const double gibibyte = 1073741824.0;
            var format = "{0} {1:0.#}/{2:0.#} GB ({3}%)";
            var physical = string.Format(Localizer.Culture, format, Localizer.String.PhysicalMemory,
                memory.Physical.Used.Bytes / gibibyte, memory.Physical.Total.Bytes / gibibyte, memory.Physical.Used.Percentage);
            var virtualMemory = string.Format(Localizer.Culture, format, Localizer.String.VirtualMemory,
                memory.Virtual.Used.Bytes / gibibyte, memory.Virtual.Total.Bytes / gibibyte, memory.Virtual.Used.Percentage);
            var text = physical + Environment.NewLine + virtualMemory;
            if (text.Length <= 63)
                return text;

            text = string.Format(Localizer.Culture, "{0} {1}%{2}{3} {4}%", Localizer.String.PhysicalMemory,
                memory.Physical.Used.Percentage, Environment.NewLine, Localizer.String.VirtualMemory, memory.Virtual.Used.Percentage);
            return text.Length <= 63 ? text : text.Substring(0, 63);
        }
    }
}
