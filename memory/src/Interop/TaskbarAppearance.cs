using System;
using System.ComponentModel;
using System.IO;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace WinMemoryCleaner
{
    internal static class TaskbarAppearance
    {
        private const string Bridge = "MemoryCleaner.Taskbar.dll";
        private const uint LoadFromModuleAndSystem = 0x00000900;
        private static readonly ThemeCallback OnThemeChanged = PublishTheme;
        private static readonly StatusCallback OnNativeStatus = ReportNativeStatus;
        private static readonly string DiagnosticsPath = Path.Combine(Path.GetTempPath(), "WinMemoryCleaner-Taskbar.log");
        private static readonly object DiagnosticsLock = new object();
        private static Thread _worker;
        private static volatile bool _bridgeLoaded;
        private static volatile bool _stopping;
        private static Timer _fallbackTimer;
        private static int _theme;
        private static int _themeUpdatePending;

        internal static event Action Changed;

        internal static uint Theme
        {
            get { return (uint)Thread.VolatileRead(ref _theme); }
        }

        internal static void Start()
        {
            if (_worker != null)
                return;

            _worker = new Thread(Run) { IsBackground = true, Name = "Taskbar appearance" };
            _worker.SetApartmentState(ApartmentState.STA);
            _fallbackTimer = new Timer(UseSystemThemeIfPending, null, 3000, Timeout.Infinite);
            _worker.Start();
        }

        internal static void Refresh()
        {
            var requested = DateTime.Now;
            var message = !_stopping && _bridgeLoaded && RequestTaskbarRefresh()
                ? "Refresh posted to the TB worker."
                : "Refresh was not posted. The TB worker has no active message queue.";
            ThreadPool.QueueUserWorkItem(_ => LogStatus(message, requested));
        }

        internal static void Stop()
        {
            if (_worker == null)
                return;

            _stopping = true;
            CancelFallback();
            if (_bridgeLoaded)
                StopTaskbar();

            _worker.Join(3000);
        }

        private static void Run()
        {
            try
            {
                lock (DiagnosticsLock)
                {
                    try { File.WriteAllText(DiagnosticsPath, string.Empty); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }

                LogStatus("Starting the TB bridge. Administrator: " + App.IsAdministrator() + ".");
#if SINGLE_EXE
                var path = Path.Combine(NativeBundle.Prepare(), Bridge);
#else
                var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Bridge);
#endif
                if (_stopping)
                    return;

                // Keep the module loaded for the life of any callbacks registered with Explorer.
                if (LoadLibraryEx(path, IntPtr.Zero, LoadFromModuleAndSystem) == IntPtr.Zero)
                    throw new Win32Exception();

                LogStatus("TB bridge DLL loaded. Starting the native worker.");
                _bridgeLoaded = true;
                if (_stopping)
                    return;

                var result = RunTaskbar(OnThemeChanged, OnNativeStatus);
                LogStatus("The native worker returned 0x" + result.ToString("X8", CultureInfo.InvariantCulture) + ".");
                Marshal.ThrowExceptionForHR(result);
            }
            catch (Exception ex)
            {
                var win32 = ex as Win32Exception;
                LogStatus(win32 == null
                    ? ex.GetType().Name + ": " + ex.Message
                    : "Win32 error " + win32.NativeErrorCode.ToString(CultureInfo.InvariantCulture) + ": " + win32.Message);
                Logger.Error("Taskbar appearance: " + ex.Message);
            }
            finally
            {
                _bridgeLoaded = false;
            }
        }

        private static void PublishTheme(uint theme)
        {
            CancelFallback();
            Interlocked.Exchange(ref _theme, (int)theme);
            NotifyThemeChanged();
        }

        private static void CancelFallback()
        {
            var timer = Interlocked.Exchange(ref _fallbackTimer, null);
            if (timer != null)
                timer.Dispose();
        }

        private static void UseSystemThemeIfPending(object state)
        {
            CancelFallback();
            if (_stopping || Theme != 0)
                return;

            // Keep the memory monitor usable if Explorer is unavailable. A real
            // TB callback always wins, even if it arrives during this registry read.
            var fallback = 2;
            try
            {
                var light = Microsoft.Win32.Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "SystemUsesLightTheme", 0);
                if (object.Equals(light, 1))
                    fallback = 1;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }

            if (Interlocked.CompareExchange(ref _theme, fallback, 0) == 0)
                NotifyThemeChanged();
        }

        private static void NotifyThemeChanged()
        {
            if (_stopping)
                return;

            var application = Application.Current;
            var dispatcher = application == null ? null : application.Dispatcher;
            if (dispatcher == null || dispatcher.HasShutdownStarted || Interlocked.Exchange(ref _themeUpdatePending, 1) != 0)
                return;

            dispatcher.BeginInvoke(DispatcherPriority.Send, (Action)delegate
            {
                Interlocked.Exchange(ref _themeUpdatePending, 0);
                var changed = Changed;
                if (_stopping || changed == null)
                    return;

                changed();
            });
        }

        private static void LogStatus(string message, DateTime? timestamp = null)
        {
            lock (DiagnosticsLock)
            {
                try
                {
                    File.AppendAllText(DiagnosticsPath, (timestamp ?? DateTime.Now).ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)
                        + "  " + message + Environment.NewLine);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private static void ReportNativeStatus(string stage, int result)
        {
            // Stop may have occurred before the native thread created its queue.
            if (_stopping)
            {
                StopTaskbar();
                return;
            }
            LogStatus(stage + " [0x" + result.ToString("X8", CultureInfo.InvariantCulture) + "]");
        }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate void ThemeCallback(uint theme);

        [UnmanagedFunctionPointer(CallingConvention.Winapi, CharSet = CharSet.Unicode)]
        private delegate void StatusCallback([MarshalAs(UnmanagedType.LPWStr)] string stage, int result);

        [DllImport("kernel32.dll", EntryPoint = "LoadLibraryExW", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);

        [DllImport(Bridge)]
        private static extern int RunTaskbar(ThemeCallback callback, StatusCallback reportStatus);

        [DllImport(Bridge)]
        private static extern bool RequestTaskbarRefresh();

        [DllImport(Bridge)]
        private static extern bool StopTaskbar();
    }
}
