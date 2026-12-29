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
        private static volatile uint _theme;
        private static int _themeUpdatePending;

        internal static event Action Changed;

        internal static uint Theme
        {
            get { return _theme; }
        }

        internal static void Start()
        {
            if (_worker != null)
                return;

            _worker = new Thread(Run) { IsBackground = true, Name = "Taskbar appearance" };
            _worker.SetApartmentState(ApartmentState.STA);
            _worker.Start();
        }

        internal static void Refresh()
        {
            LogStatus(_bridgeLoaded && RequestTaskbarRefresh()
                ? "Refresh posted to the TB worker."
                : "Refresh was not posted. The TB worker has no active message queue.");
        }

        internal static void Stop()
        {
            if (_worker == null)
                return;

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
                // Keep the module loaded for the life of any callbacks registered with Explorer.
                if (LoadLibraryEx(path, IntPtr.Zero, LoadFromModuleAndSystem) == IntPtr.Zero)
                    throw new Win32Exception();

                LogStatus("TB bridge DLL loaded. Starting the native worker.");
                _bridgeLoaded = true;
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
            // TB's light taskbar theme uses dark text. A pending UI update reads the latest theme.
            _theme = theme;
            var application = Application.Current;
            var dispatcher = application == null ? null : application.Dispatcher;
            if (dispatcher == null || dispatcher.HasShutdownStarted || Interlocked.Exchange(ref _themeUpdatePending, 1) != 0)
                return;

            dispatcher.BeginInvoke(DispatcherPriority.Send, (Action)delegate
            {
                Interlocked.Exchange(ref _themeUpdatePending, 0);
                var changed = Changed;
                if (changed == null)
                    return;

                changed();
            });
        }

        private static void LogStatus(string message)
        {
            lock (DiagnosticsLock)
            {
                try
                {
                    File.AppendAllText(DiagnosticsPath, DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)
                        + "  " + message + Environment.NewLine);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private static void ReportNativeStatus(string stage, int result)
        {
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
