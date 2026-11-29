using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Drawing;
using System.Linq;
using System.Windows.Input;

#pragma warning disable CS1591 // Missing XML comment for publicly visible type or member

namespace WinMemoryCleaner
{
    public static class Settings
    {
        private const string UserSettings = Constants.App.Registry.Key.Settings + @"\TaskbarMerge";
        private const string UserExclusions = UserSettings + @"\ProcessExclusionList";
        private static readonly CultureInfo _culture = new CultureInfo(Constants.Windows.Locale.Name.English);

        #region Constructors

        static Settings()
        {
            Load();
            Save();
        }

        #endregion

        #region Properties

        public static bool AlwaysOnTop { get; set; }

        public static int AutoOptimizationInterval { get; set; }

        public static int AutoOptimizationMemoryUsage { get; set; }

        public static bool AutoUpdate { get; set; }

        public static bool CloseAfterOptimization { get; set; }

        public static bool CloseToTheNotificationArea { get; set; }

        public static bool CompactMode { get; set; }

        public static bool CreateStartMenuShortcut { get; set; }

        public static double FontSize { get; set; }

        public static string Language { get; set; }

        public static Enums.Memory.Areas MemoryAreas { get; set; }

        public static Key OptimizationKey { get; set; }

        public static ModifierKeys OptimizationModifiers { get; set; }

        public static SortedSet<string> ProcessExclusionList { get; private set; }

        public static Enums.Priority RunOnPriority { get; set; }

        public static bool RunOnStartup { get; set; }

        public static bool ShowOptimizationNotifications { get; set; }

        public static bool ShowVirtualMemory { get; set; }

        public static bool StartMinimized { get; set; }

        public static byte TrayIconWarningLevel { get; set; }

        public static Color TrayIconWarningColor { get; set; }

        public static byte TrayIconDangerLevel { get; set; }

        public static Color TrayIconDangerColor { get; set; }

        public static bool UseHotkey { get; set; }

        #endregion

        #region Methods

        private static void Load(bool loadUserValues = true)
        {
            // Default values
            AlwaysOnTop = false;
            AutoOptimizationInterval = 0;
            AutoOptimizationMemoryUsage = 0;
            AutoUpdate = true;
            CloseAfterOptimization = false;
            CloseToTheNotificationArea = false;
            CompactMode = false;
            CreateStartMenuShortcut = true;
            FontSize = 14;
            Language = Constants.Windows.Locale.Name.English;
            MemoryAreas = Enums.Memory.Areas.CombinedPageList | Enums.Memory.Areas.ModifiedFileCache | Enums.Memory.Areas.ModifiedPageList | Enums.Memory.Areas.RegistryCache | Enums.Memory.Areas.StandbyList | Enums.Memory.Areas.SystemFileCache | Enums.Memory.Areas.WorkingSet;
            OptimizationKey = Key.M;
            OptimizationModifiers = ModifierKeys.Control | ModifierKeys.Shift;
            ProcessExclusionList = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            RunOnPriority = Enums.Priority.Low;
            RunOnStartup = false;
            ShowOptimizationNotifications = true;
            ShowVirtualMemory = false;
            StartMinimized = false;
            UseHotkey = false;
            TrayIconWarningLevel = 80;
            TrayIconDangerLevel = 90;
            TrayIconWarningColor = Color.DarkGoldenrod;
            TrayIconDangerColor = Color.DarkRed;

            // User values
            try
            {
                if (!loadUserValues)
                    return;

                using (var current = Registry.CurrentUser.OpenSubKey(UserSettings))
                using (var legacy = Registry.LocalMachine.OpenSubKey(Constants.App.Registry.Key.Settings))
                {
                    using (var exclusions = current == null
                        ? Registry.LocalMachine.OpenSubKey(Constants.App.Registry.Key.ProcessExclusionList)
                        : Registry.CurrentUser.OpenSubKey(UserExclusions))
                    {
                        if (exclusions != null)
                        {
                            foreach (var name in exclusions.GetValueNames())
                                ProcessExclusionList.Add(name.RemoveWhitespaces().Replace(".exe", string.Empty).ToLower(_culture));
                        }
                    }

                    TrayIconWarningLevel = ReadTrayLevel(current, "TrayIconWarningLevel",
                        ReadTrayLevel(legacy, "TrayIconWarningLevel", TrayIconWarningLevel));
                    TrayIconWarningColor = ReadTrayColor(current, "TrayIconWarningColor",
                        ReadTrayColor(legacy, "TrayIconWarningColor", TrayIconWarningColor));
                    TrayIconDangerLevel = ReadTrayLevel(current, "TrayIconDangerLevel",
                        ReadTrayLevel(legacy, "TrayIconDangerLevel", TrayIconDangerLevel));
                    TrayIconDangerColor = ReadTrayColor(current, "TrayIconDangerColor",
                        ReadTrayColor(legacy, "TrayIconDangerColor", TrayIconDangerColor));

                    var key = current ?? legacy;
                    if (key != null)
                    {
                        AlwaysOnTop = Convert.ToBoolean(key.GetValue(Helper.NameOf(() => AlwaysOnTop), AlwaysOnTop), _culture);
                        AutoOptimizationInterval = Convert.ToInt32(key.GetValue(Helper.NameOf(() => AutoOptimizationInterval), AutoOptimizationInterval), _culture);
                        AutoOptimizationMemoryUsage = Convert.ToInt32(key.GetValue(Helper.NameOf(() => AutoOptimizationMemoryUsage), AutoOptimizationMemoryUsage), _culture);
                        AutoUpdate = Convert.ToBoolean(key.GetValue(Helper.NameOf(() => AutoUpdate), AutoUpdate), _culture);
                        CloseAfterOptimization = Convert.ToBoolean(key.GetValue(Helper.NameOf(() => CloseAfterOptimization), CloseAfterOptimization), _culture);
                        CloseToTheNotificationArea = Convert.ToBoolean(key.GetValue(Helper.NameOf(() => CloseToTheNotificationArea), CloseToTheNotificationArea), _culture);
                        CompactMode = Convert.ToBoolean(key.GetValue(Helper.NameOf(() => CompactMode), CompactMode), _culture);
                        CreateStartMenuShortcut = Convert.ToBoolean(key.GetValue(Helper.NameOf(() => CreateStartMenuShortcut), CreateStartMenuShortcut), _culture);
                        FontSize = Convert.ToDouble(key.GetValue(Helper.NameOf(() => FontSize), FontSize), _culture);
                        Language = Convert.ToString(key.GetValue(Helper.NameOf(() => Language), Language), CultureInfo.InvariantCulture);

                        Enums.Memory.Areas memoryAreas;

                        if (Enum.TryParse(Convert.ToString(key.GetValue(Helper.NameOf(() => MemoryAreas), MemoryAreas), _culture), out memoryAreas) && memoryAreas.IsValid())
                        {
                            if ((memoryAreas & Enums.Memory.Areas.StandbyList) != 0 && (memoryAreas & Enums.Memory.Areas.StandbyListLowPriority) != 0)
                                memoryAreas &= ~Enums.Memory.Areas.StandbyListLowPriority;

                            MemoryAreas = memoryAreas;
                        }

                        Key optimizationKey;

                        if (Enum.TryParse(Convert.ToString(key.GetValue(Helper.NameOf(() => OptimizationKey), OptimizationKey), _culture), out optimizationKey) && optimizationKey.IsValid())
                            OptimizationKey = optimizationKey;

                        ModifierKeys optimizationModifiers;

                        if (Enum.TryParse(Convert.ToString(key.GetValue(Helper.NameOf(() => OptimizationModifiers), OptimizationModifiers), _culture), out optimizationModifiers) && optimizationModifiers.IsValid())
                            OptimizationModifiers = optimizationModifiers;

                        Enums.Priority runOnPriority;

                        if (Enum.TryParse(Convert.ToString(key.GetValue(Helper.NameOf(() => RunOnPriority), RunOnPriority), _culture), out runOnPriority) && runOnPriority.IsValid())
                            RunOnPriority = runOnPriority;

                        RunOnStartup = Convert.ToBoolean(key.GetValue(Helper.NameOf(() => RunOnStartup), RunOnStartup), _culture);
                        ShowOptimizationNotifications = Convert.ToBoolean(key.GetValue(Helper.NameOf(() => ShowOptimizationNotifications), ShowOptimizationNotifications), _culture);
                        ShowVirtualMemory = Convert.ToBoolean(key.GetValue(Helper.NameOf(() => ShowVirtualMemory), ShowVirtualMemory), _culture);
                        StartMinimized = Convert.ToBoolean(key.GetValue(Helper.NameOf(() => StartMinimized), StartMinimized), _culture);
                        UseHotkey = Convert.ToBoolean(key.GetValue(Helper.NameOf(() => UseHotkey), UseHotkey), _culture);
                    }
                    else
                    {
                        // Smart language setter for the first run
                        var culture = CultureInfo.CurrentCulture;
                        var languages = Localizer.Languages.Select(language => language.Name).ToList();

                        do
                        {
                            if (languages.Contains(culture.Name, StringComparer.OrdinalIgnoreCase))
                            {
                                Localizer.Language = new Language(culture);
                                Language = culture.Name;
                                break;
                            }

                            culture = culture.Parent;
                        }
                        while (culture.LCID != CultureInfo.InvariantCulture.LCID);
                    }
                }
            }
            catch (Exception e)
            {
                Logger.Error(e);
            }
        }

        private static byte ReadTrayLevel(RegistryKey key, string name, byte fallback)
        {
            byte value;
            return key != null && byte.TryParse(Convert.ToString(key.GetValue(name), _culture), out value)
                && value >= 1 && value <= 99 ? value : fallback;
        }

        private static Color ReadTrayColor(RegistryKey key, string name, Color fallback)
        {
            var value = key == null ? null : key.GetValue(name) as string;
            if (string.IsNullOrEmpty(value) || value[0] != '#')
                return fallback;

            uint argb;
            if ((value.Length != 7 && value.Length != 9) ||
                !uint.TryParse(value.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out argb))
                return fallback;

            return Color.FromArgb(unchecked((int)(value.Length == 7 ? argb | 0xff000000u : argb)));
        }

        public static void Reset(bool keepLanguage = false)
        {
            var language = Language;

            Load(false);

            if (keepLanguage)
                Language = language;

            Save();
        }

        public static void Save()
        {
            try
            {
                // Process Exclusion List
                Registry.CurrentUser.DeleteSubKey(UserExclusions, false);

                if (ProcessExclusionList.Any())
                {
                    using (var key = Registry.CurrentUser.CreateSubKey(UserExclusions))
                    {
                        if (key != null)
                        {
                            foreach (var process in ProcessExclusionList)
                                key.SetValue(process.RemoveWhitespaces().Replace(".exe", string.Empty).ToLower(_culture), string.Empty, RegistryValueKind.String);
                        }
                    }
                }

                // Settings
                using (var key = Registry.CurrentUser.CreateSubKey(UserSettings))
                {
                    if (key != null)
                    {
                        key.SetValue(Helper.NameOf(() => AlwaysOnTop), AlwaysOnTop ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => AutoOptimizationInterval), AutoOptimizationInterval);
                        key.SetValue(Helper.NameOf(() => AutoOptimizationMemoryUsage), AutoOptimizationMemoryUsage);
                        key.SetValue(Helper.NameOf(() => AutoUpdate), AutoUpdate ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => CloseAfterOptimization), CloseAfterOptimization ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => CloseToTheNotificationArea), CloseToTheNotificationArea ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => CompactMode), CompactMode ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => CreateStartMenuShortcut), CreateStartMenuShortcut ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => FontSize), FontSize);
                        key.SetValue(Helper.NameOf(() => Language), Language);
                        key.SetValue(Helper.NameOf(() => MemoryAreas), (int)MemoryAreas);
                        key.SetValue(Helper.NameOf(() => OptimizationKey), (int)OptimizationKey);
                        key.SetValue(Helper.NameOf(() => OptimizationModifiers), (int)OptimizationModifiers);
                        key.SetValue(Helper.NameOf(() => RunOnPriority), (int)RunOnPriority);
                        key.SetValue(Helper.NameOf(() => RunOnStartup), RunOnStartup ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => ShowOptimizationNotifications), ShowOptimizationNotifications ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => ShowVirtualMemory), ShowVirtualMemory ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => StartMinimized), StartMinimized ? 1 : 0);
                        key.SetValue("TrayIconWarningLevel", TrayIconWarningLevel);
                        key.SetValue("TrayIconWarningColor", TrayIconWarningColor.GetHex(true));
                        key.SetValue("TrayIconDangerLevel", TrayIconDangerLevel);
                        key.SetValue("TrayIconDangerColor", TrayIconDangerColor.GetHex(true));
                        key.SetValue(Helper.NameOf(() => UseHotkey), UseHotkey ? 1 : 0);
                    }
                }
            }
            catch (Exception e)
            {
                Logger.Error(e);
            }
        }

        #endregion
    }
}

#pragma warning restore CS1591 // Missing XML comment for publicly visible type or member