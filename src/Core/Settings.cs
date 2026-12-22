// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/IgorMundstein/WinMemoryCleaner

using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Input;

namespace WinMemoryCleaner
{
    public static class Settings
    {
        private static readonly CultureInfo _culture = new CultureInfo(Constants.Win.Locale.Name.English);

        static Settings()
        {
            Load();
            Save();
        }

        public static bool AlwaysOnTop { get; set; }

        public static int AutoOptimizationInterval { get; set; }

        public static int AutoOptimizationMemoryUsage { get; set; }

        public static int AutoStandbyFreeMemoryThresholdMb { get; set; }

        public static int AutoStandbyListThresholdMb { get; set; }

        public static bool AutoUpdate { get; set; }

        public static bool CloseAfterOptimization { get; set; }

        public static bool CloseToTheNotificationArea { get; set; }

        public static bool CompactMode { get; set; }

        public static bool CreateStartMenuShortcut { get; set; }

        public static double FontSize { get; set; }

        public static string Language { get; set; }

        public static Enums.Memory.Areas MemoryAreas { get; set; }

        public static int MinProcessWorkingSetMb { get; set; }

        public static Key OptimizationKey { get; set; }

        public static ModifierKeys OptimizationModifiers { get; set; }

        public static bool PauseInFullscreen { get; set; }

        public static double PositionLeft { get; set; }

        public static double PositionTop { get; set; }

        public static SortedSet<string> ProcessExclusionList { get; private set; }

        public static bool ProtectForegroundProcess { get; set; }

        public static Enums.Priority RunOnPriority { get; set; }

        public static bool RunOnStartup { get; set; }

        public static bool ShowOptimizationNotifications { get; set; }

        public static bool ShowVirtualMemory { get; set; }

        public static bool StartMinimized { get; set; }

        public static Brush TrayIconBackgroundColor { get; set; }

        public static Brush TrayIconDangerColor { get; set; }

        public static byte TrayIconDangerLevel { get; set; }

        public static double TrayIconFontSize { get; set; }

        public static bool TrayIconOptimizeOnMiddleMouseClick { get; set; }

        public static Brush TrayIconOptimizingColor { get; set; }

        public static bool TrayIconShowMemoryUsage { get; set; }

        public static Brush TrayIconTextColor { get; set; }

        public static bool TrayIconUseTransparentBackground { get; set; }

        public static Brush TrayIconWarningColor { get; set; }

        public static byte TrayIconWarningLevel { get; set; }

        public static bool UseHotkey { get; set; }

        private static void Load(bool loadUserValues = true)
        {
            // Default values
            AlwaysOnTop = false;
            AutoOptimizationInterval = 0;
            AutoOptimizationMemoryUsage = 0;
            AutoStandbyFreeMemoryThresholdMb = 1024;
            AutoStandbyListThresholdMb = 0;
            AutoUpdate = false;
            CloseAfterOptimization = false;
            CloseToTheNotificationArea = false;
            CompactMode = false;
            CreateStartMenuShortcut = true;
            FontSize = 14;
            Language = Constants.Win.Locale.Name.English;
            MemoryAreas = Enums.Memory.Areas.CombinedPageList | Enums.Memory.Areas.RegistryCache | Enums.Memory.Areas.StandbyListLowPriority | Enums.Memory.Areas.SystemFileCache | Enums.Memory.Areas.WorkingSet;
            MinProcessWorkingSetMb = 0;
            OptimizationKey = Key.M;
            OptimizationModifiers = ModifierKeys.Control | ModifierKeys.Shift;
            PauseInFullscreen = true;
            PositionLeft = double.NaN;
            PositionTop = double.NaN;
            ProcessExclusionList = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            ProtectForegroundProcess = true;
            RunOnPriority = Enums.Priority.Low;
            RunOnStartup = false;
            ShowOptimizationNotifications = true;
            ShowVirtualMemory = false;
            StartMinimized = false;
            TrayIconBackgroundColor = Brushes.DarkGreen;
            TrayIconDangerColor = Brushes.DarkRed;
            TrayIconDangerLevel = 90;
            TrayIconFontSize = 14;
            TrayIconOptimizeOnMiddleMouseClick = false;
            TrayIconOptimizingColor = Brushes.DimGray;
            TrayIconShowMemoryUsage = false;
            TrayIconTextColor = Brushes.White;
            TrayIconUseTransparentBackground = false;
            TrayIconWarningColor = Brushes.DarkGoldenrod;
            TrayIconWarningLevel = 80;
            UseHotkey = false;

            // User values
            try
            {
                if (!loadUserValues)
                {
                    return;
                }

                if (PortableConfig.IsEnabled)
                {
                    var portable = PortableConfig.Load();

                    if (portable.Count > 0)
                    {
                        string rawExclusions;
                        if (portable.TryGetValue("ProcessExclusionList", out rawExclusions) && !string.IsNullOrWhiteSpace(rawExclusions))
                        {
                            foreach (var name in rawExclusions.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                            {
                                ProcessExclusionList.Add(name.RemoveWhitespaces().Replace(".exe", string.Empty).ToLower(_culture));
                            }
                        }

                        Func<string, object, object> getPortable = (name, fallback) =>
                        {
                            string raw;
                            return portable.TryGetValue(name, out raw) ? (object)raw : fallback;
                        };

                        AlwaysOnTop = Convert.ToBoolean(getPortable(Helper.NameOf(() => AlwaysOnTop), AlwaysOnTop), _culture);
                        AutoOptimizationInterval = Convert.ToInt32(getPortable(Helper.NameOf(() => AutoOptimizationInterval), AutoOptimizationInterval), _culture);
                        AutoOptimizationMemoryUsage = Convert.ToInt32(getPortable(Helper.NameOf(() => AutoOptimizationMemoryUsage), AutoOptimizationMemoryUsage), _culture);
                        AutoStandbyFreeMemoryThresholdMb = Convert.ToInt32(getPortable(Helper.NameOf(() => AutoStandbyFreeMemoryThresholdMb), AutoStandbyFreeMemoryThresholdMb), _culture);
                        AutoStandbyListThresholdMb = Convert.ToInt32(getPortable(Helper.NameOf(() => AutoStandbyListThresholdMb), AutoStandbyListThresholdMb), _culture);
                        AutoUpdate = Convert.ToBoolean(getPortable(Helper.NameOf(() => AutoUpdate), AutoUpdate), _culture);
                        CloseAfterOptimization = Convert.ToBoolean(getPortable(Helper.NameOf(() => CloseAfterOptimization), CloseAfterOptimization), _culture);
                        CloseToTheNotificationArea = Convert.ToBoolean(getPortable(Helper.NameOf(() => CloseToTheNotificationArea), CloseToTheNotificationArea), _culture);
                        CompactMode = Convert.ToBoolean(getPortable(Helper.NameOf(() => CompactMode), CompactMode), _culture);
                        CreateStartMenuShortcut = Convert.ToBoolean(getPortable(Helper.NameOf(() => CreateStartMenuShortcut), CreateStartMenuShortcut), _culture);
                        FontSize = Convert.ToDouble(getPortable(Helper.NameOf(() => FontSize), FontSize), _culture);
                        Language = Convert.ToString(getPortable(Helper.NameOf(() => Language), Language), CultureInfo.InvariantCulture);

                        Enums.Memory.Areas pAreas;
                        if (Enum.TryParse(Convert.ToString(getPortable(Helper.NameOf(() => MemoryAreas), MemoryAreas), _culture), out pAreas) && pAreas.IsValid())
                        {
                            if ((pAreas & Enums.Memory.Areas.StandbyList) != 0 && (pAreas & Enums.Memory.Areas.StandbyListLowPriority) != 0)
                            {
                                pAreas &= ~Enums.Memory.Areas.StandbyListLowPriority;
                            }

                            MemoryAreas = pAreas;
                        }

                        MinProcessWorkingSetMb = Convert.ToInt32(getPortable(Helper.NameOf(() => MinProcessWorkingSetMb), MinProcessWorkingSetMb), _culture);

                        Key pKey;
                        if (Enum.TryParse(Convert.ToString(getPortable(Helper.NameOf(() => OptimizationKey), OptimizationKey), _culture), out pKey) && pKey.IsValid())
                        {
                            OptimizationKey = pKey;
                        }

                        ModifierKeys pModifiers;
                        if (Enum.TryParse(Convert.ToString(getPortable(Helper.NameOf(() => OptimizationModifiers), OptimizationModifiers), _culture), out pModifiers) && pModifiers.IsValid())
                        {
                            OptimizationModifiers = pModifiers;
                        }

                        PauseInFullscreen = Convert.ToBoolean(getPortable(Helper.NameOf(() => PauseInFullscreen), PauseInFullscreen), _culture);
                        PositionLeft = Convert.ToDouble(getPortable(Helper.NameOf(() => PositionLeft), PositionLeft), _culture);
                        PositionTop = Convert.ToDouble(getPortable(Helper.NameOf(() => PositionTop), PositionTop), _culture);
                        ProtectForegroundProcess = Convert.ToBoolean(getPortable(Helper.NameOf(() => ProtectForegroundProcess), ProtectForegroundProcess), _culture);

                        Enums.Priority pPriority;
                        if (Enum.TryParse(Convert.ToString(getPortable(Helper.NameOf(() => RunOnPriority), RunOnPriority), _culture), out pPriority) && pPriority.IsValid())
                        {
                            RunOnPriority = pPriority;
                        }

                        RunOnStartup = Convert.ToBoolean(getPortable(Helper.NameOf(() => RunOnStartup), RunOnStartup), _culture);
                        ShowOptimizationNotifications = Convert.ToBoolean(getPortable(Helper.NameOf(() => ShowOptimizationNotifications), ShowOptimizationNotifications), _culture);
                        ShowVirtualMemory = Convert.ToBoolean(getPortable(Helper.NameOf(() => ShowVirtualMemory), ShowVirtualMemory), _culture);
                        StartMinimized = Convert.ToBoolean(getPortable(Helper.NameOf(() => StartMinimized), StartMinimized), _culture);
                        TrayIconBackgroundColor = Convert.ToString(getPortable(Helper.NameOf(() => TrayIconBackgroundColor), TrayIconBackgroundColor), _culture).ToBrush(TrayIconBackgroundColor);
                        TrayIconDangerColor = Convert.ToString(getPortable(Helper.NameOf(() => TrayIconDangerColor), TrayIconDangerColor), _culture).ToBrush(TrayIconDangerColor);
                        TrayIconDangerLevel = Convert.ToByte(getPortable(Helper.NameOf(() => TrayIconDangerLevel), TrayIconDangerLevel), _culture);
                        TrayIconFontSize = Convert.ToDouble(getPortable(Helper.NameOf(() => TrayIconFontSize), TrayIconFontSize), _culture);
                        TrayIconOptimizeOnMiddleMouseClick = Convert.ToBoolean(getPortable(Helper.NameOf(() => TrayIconOptimizeOnMiddleMouseClick), TrayIconOptimizeOnMiddleMouseClick), _culture);
                        TrayIconOptimizingColor = Convert.ToString(getPortable(Helper.NameOf(() => TrayIconOptimizingColor), TrayIconOptimizingColor), _culture).ToBrush(TrayIconOptimizingColor);
                        TrayIconShowMemoryUsage = Convert.ToBoolean(getPortable(Helper.NameOf(() => TrayIconShowMemoryUsage), TrayIconShowMemoryUsage), _culture);
                        TrayIconTextColor = Convert.ToString(getPortable(Helper.NameOf(() => TrayIconTextColor), TrayIconTextColor), _culture).ToBrush(TrayIconTextColor);
                        TrayIconUseTransparentBackground = Convert.ToBoolean(getPortable(Helper.NameOf(() => TrayIconUseTransparentBackground), TrayIconUseTransparentBackground), _culture);
                        TrayIconWarningColor = Convert.ToString(getPortable(Helper.NameOf(() => TrayIconWarningColor), TrayIconWarningColor), _culture).ToBrush(TrayIconWarningColor);
                        TrayIconWarningLevel = Convert.ToByte(getPortable(Helper.NameOf(() => TrayIconWarningLevel), TrayIconWarningLevel), _culture);
                        UseHotkey = Convert.ToBoolean(getPortable(Helper.NameOf(() => UseHotkey), UseHotkey), _culture);
                    }

                    return;
                }

                // Process Exclusion List
                using (var key = Registry.LocalMachine.OpenSubKey(Constants.App.Registry.Key.ProcessExclusionList))
                {
                    if (key != null)
                    {
                        foreach (var name in key.GetValueNames())
                        {
                            ProcessExclusionList.Add(name.RemoveWhitespaces().Replace(".exe", string.Empty).ToLower(_culture));
                        }
                    }
                }

                // Settings
                using (var key = Registry.LocalMachine.OpenSubKey(Constants.App.Registry.Key.Settings))
                {
                    if (key != null)
                    {
                        AlwaysOnTop = Convert.ToBoolean(key.GetValue(Helper.NameOf(() => AlwaysOnTop), AlwaysOnTop), _culture);
                        AutoOptimizationInterval = Convert.ToInt32(key.GetValue(Helper.NameOf(() => AutoOptimizationInterval), AutoOptimizationInterval), _culture);
                        AutoOptimizationMemoryUsage = Convert.ToInt32(key.GetValue(Helper.NameOf(() => AutoOptimizationMemoryUsage), AutoOptimizationMemoryUsage), _culture);
                        AutoStandbyFreeMemoryThresholdMb = Convert.ToInt32(key.GetValue(Helper.NameOf(() => AutoStandbyFreeMemoryThresholdMb), AutoStandbyFreeMemoryThresholdMb), _culture);
                        AutoStandbyListThresholdMb = Convert.ToInt32(key.GetValue(Helper.NameOf(() => AutoStandbyListThresholdMb), AutoStandbyListThresholdMb), _culture);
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
                            {
                                memoryAreas &= ~Enums.Memory.Areas.StandbyListLowPriority;
                            }

                            MemoryAreas = memoryAreas;
                        }

                        Key optimizationKey;

                        if (Enum.TryParse(Convert.ToString(key.GetValue(Helper.NameOf(() => OptimizationKey), OptimizationKey), _culture), out optimizationKey) && optimizationKey.IsValid())
                        {
                            OptimizationKey = optimizationKey;
                        }

                        ModifierKeys optimizationModifiers;

                        if (Enum.TryParse(Convert.ToString(key.GetValue(Helper.NameOf(() => OptimizationModifiers), OptimizationModifiers), _culture), out optimizationModifiers) && optimizationModifiers.IsValid())
                        {
                            OptimizationModifiers = optimizationModifiers;
                        }

                        MinProcessWorkingSetMb = Convert.ToInt32(key.GetValue(Helper.NameOf(() => MinProcessWorkingSetMb), MinProcessWorkingSetMb), _culture);
                        PauseInFullscreen = Convert.ToBoolean(key.GetValue(Helper.NameOf(() => PauseInFullscreen), PauseInFullscreen), _culture);
                        PositionLeft = Convert.ToDouble(key.GetValue(Helper.NameOf(() => PositionLeft), PositionLeft), _culture);
                        PositionTop = Convert.ToDouble(key.GetValue(Helper.NameOf(() => PositionTop), PositionTop), _culture);
                        ProtectForegroundProcess = Convert.ToBoolean(key.GetValue(Helper.NameOf(() => ProtectForegroundProcess), ProtectForegroundProcess), _culture);

                        Enums.Priority runOnPriority;

                        if (Enum.TryParse(Convert.ToString(key.GetValue(Helper.NameOf(() => RunOnPriority), RunOnPriority), _culture), out runOnPriority) && runOnPriority.IsValid())
                        {
                            RunOnPriority = runOnPriority;
                        }

                        RunOnStartup = Convert.ToBoolean(key.GetValue(Helper.NameOf(() => RunOnStartup), RunOnStartup), _culture);
                        ShowOptimizationNotifications = Convert.ToBoolean(key.GetValue(Helper.NameOf(() => ShowOptimizationNotifications), ShowOptimizationNotifications), _culture);
                        ShowVirtualMemory = Convert.ToBoolean(key.GetValue(Helper.NameOf(() => ShowVirtualMemory), ShowVirtualMemory), _culture);
                        StartMinimized = Convert.ToBoolean(key.GetValue(Helper.NameOf(() => StartMinimized), StartMinimized), _culture);
                        TrayIconBackgroundColor = Convert.ToString(key.GetValue(Helper.NameOf(() => TrayIconBackgroundColor), TrayIconBackgroundColor), _culture).ToBrush(TrayIconBackgroundColor);
                        TrayIconDangerColor = Convert.ToString(key.GetValue(Helper.NameOf(() => TrayIconDangerColor), TrayIconDangerColor), _culture).ToBrush(TrayIconDangerColor);
                        TrayIconDangerLevel = Convert.ToByte(key.GetValue(Helper.NameOf(() => TrayIconDangerLevel), TrayIconDangerLevel), _culture);
                        TrayIconFontSize = Convert.ToDouble(key.GetValue(Helper.NameOf(() => TrayIconFontSize), TrayIconFontSize), _culture);
                        TrayIconOptimizeOnMiddleMouseClick = Convert.ToBoolean(key.GetValue(Helper.NameOf(() => TrayIconOptimizeOnMiddleMouseClick), TrayIconOptimizeOnMiddleMouseClick), _culture);
                        TrayIconOptimizingColor = Convert.ToString(key.GetValue(Helper.NameOf(() => TrayIconOptimizingColor), TrayIconOptimizingColor), _culture).ToBrush(TrayIconOptimizingColor);
                        TrayIconShowMemoryUsage = Convert.ToBoolean(key.GetValue(Helper.NameOf(() => TrayIconShowMemoryUsage), TrayIconShowMemoryUsage), _culture);
                        TrayIconTextColor = Convert.ToString(key.GetValue(Helper.NameOf(() => TrayIconTextColor), TrayIconTextColor), _culture).ToBrush(TrayIconTextColor);
                        TrayIconUseTransparentBackground = Convert.ToBoolean(key.GetValue(Helper.NameOf(() => TrayIconUseTransparentBackground), TrayIconUseTransparentBackground), _culture);
                        TrayIconWarningColor = Convert.ToString(key.GetValue(Helper.NameOf(() => TrayIconWarningColor), TrayIconWarningColor), _culture).ToBrush(TrayIconWarningColor);
                        TrayIconWarningLevel = Convert.ToByte(key.GetValue(Helper.NameOf(() => TrayIconWarningLevel), TrayIconWarningLevel), _culture);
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

        public static void Reset(bool keepLanguage = false)
        {
            var language = Language;

            Load(false);

            if (keepLanguage)
            {
                Language = language;
            }

            Save();
        }

        public static void Save()
        {
            try
            {
                if (PortableConfig.IsEnabled)
                {
                    var portable = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        { "ProcessExclusionList", string.Join("|", ProcessExclusionList.Select(p => p.RemoveWhitespaces().Replace(".exe", string.Empty).ToLower(_culture)).ToArray()) },
                        { Helper.NameOf(() => AlwaysOnTop), AlwaysOnTop.ToString(_culture) },
                        { Helper.NameOf(() => AutoOptimizationInterval), AutoOptimizationInterval.ToString(_culture) },
                        { Helper.NameOf(() => AutoOptimizationMemoryUsage), AutoOptimizationMemoryUsage.ToString(_culture) },
                        { Helper.NameOf(() => AutoStandbyFreeMemoryThresholdMb), AutoStandbyFreeMemoryThresholdMb.ToString(_culture) },
                        { Helper.NameOf(() => AutoStandbyListThresholdMb), AutoStandbyListThresholdMb.ToString(_culture) },
                        { Helper.NameOf(() => AutoUpdate), AutoUpdate.ToString(_culture) },
                        { Helper.NameOf(() => CloseAfterOptimization), CloseAfterOptimization.ToString(_culture) },
                        { Helper.NameOf(() => CloseToTheNotificationArea), CloseToTheNotificationArea.ToString(_culture) },
                        { Helper.NameOf(() => CompactMode), CompactMode.ToString(_culture) },
                        { Helper.NameOf(() => CreateStartMenuShortcut), CreateStartMenuShortcut.ToString(_culture) },
                        { Helper.NameOf(() => FontSize), FontSize.ToString(_culture) },
                        { Helper.NameOf(() => Language), Language },
                        { Helper.NameOf(() => MemoryAreas), ((int)MemoryAreas).ToString(_culture) },
                        { Helper.NameOf(() => MinProcessWorkingSetMb), MinProcessWorkingSetMb.ToString(_culture) },
                        { Helper.NameOf(() => OptimizationKey), ((int)OptimizationKey).ToString(_culture) },
                        { Helper.NameOf(() => OptimizationModifiers), ((int)OptimizationModifiers).ToString(_culture) },
                        { Helper.NameOf(() => PauseInFullscreen), PauseInFullscreen.ToString(_culture) },
                        { Helper.NameOf(() => PositionLeft), PositionLeft.ToString(_culture) },
                        { Helper.NameOf(() => PositionTop), PositionTop.ToString(_culture) },
                        { Helper.NameOf(() => ProtectForegroundProcess), ProtectForegroundProcess.ToString(_culture) },
                        { Helper.NameOf(() => RunOnPriority), ((int)RunOnPriority).ToString(_culture) },
                        { Helper.NameOf(() => RunOnStartup), RunOnStartup.ToString(_culture) },
                        { Helper.NameOf(() => ShowOptimizationNotifications), ShowOptimizationNotifications.ToString(_culture) },
                        { Helper.NameOf(() => ShowVirtualMemory), ShowVirtualMemory.ToString(_culture) },
                        { Helper.NameOf(() => StartMinimized), StartMinimized.ToString(_culture) },
                        { Helper.NameOf(() => TrayIconBackgroundColor), TrayIconBackgroundColor.GetHex(true) },
                        { Helper.NameOf(() => TrayIconDangerColor), TrayIconDangerColor.GetHex(true) },
                        { Helper.NameOf(() => TrayIconDangerLevel), TrayIconDangerLevel.ToString(_culture) },
                        { Helper.NameOf(() => TrayIconFontSize), TrayIconFontSize.ToString(_culture) },
                        { Helper.NameOf(() => TrayIconOptimizeOnMiddleMouseClick), TrayIconOptimizeOnMiddleMouseClick.ToString(_culture) },
                        { Helper.NameOf(() => TrayIconOptimizingColor), TrayIconOptimizingColor.GetHex(true) },
                        { Helper.NameOf(() => TrayIconShowMemoryUsage), TrayIconShowMemoryUsage.ToString(_culture) },
                        { Helper.NameOf(() => TrayIconTextColor), TrayIconTextColor.GetHex(true) },
                        { Helper.NameOf(() => TrayIconUseTransparentBackground), TrayIconUseTransparentBackground.ToString(_culture) },
                        { Helper.NameOf(() => TrayIconWarningColor), TrayIconWarningColor.GetHex(true) },
                        { Helper.NameOf(() => TrayIconWarningLevel), TrayIconWarningLevel.ToString(_culture) },
                        { Helper.NameOf(() => UseHotkey), UseHotkey.ToString(_culture) }
                    };

                    PortableConfig.Save(portable);
                    return;
                }

                // Process Exclusion List
                Registry.LocalMachine.DeleteSubKey(Constants.App.Registry.Key.ProcessExclusionList, false);

                if (ProcessExclusionList.Any())
                {
                    using (var key = Registry.LocalMachine.CreateSubKey(Constants.App.Registry.Key.ProcessExclusionList))
                    {
                        if (key != null)
                        {
                            foreach (var process in ProcessExclusionList)
                            {
                                key.SetValue(process.RemoveWhitespaces().Replace(".exe", string.Empty).ToLower(_culture), string.Empty, RegistryValueKind.String);
                            }
                        }
                    }
                }

                // Settings
                using (var key = Registry.LocalMachine.CreateSubKey(Constants.App.Registry.Key.Settings))
                {
                    if (key != null)
                    {
                        key.SetValue(Helper.NameOf(() => AlwaysOnTop), AlwaysOnTop ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => AutoOptimizationInterval), AutoOptimizationInterval);
                        key.SetValue(Helper.NameOf(() => AutoOptimizationMemoryUsage), AutoOptimizationMemoryUsage);
                        key.SetValue(Helper.NameOf(() => AutoStandbyFreeMemoryThresholdMb), AutoStandbyFreeMemoryThresholdMb);
                        key.SetValue(Helper.NameOf(() => AutoStandbyListThresholdMb), AutoStandbyListThresholdMb);
                        key.SetValue(Helper.NameOf(() => AutoUpdate), AutoUpdate ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => CloseAfterOptimization), CloseAfterOptimization ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => CloseToTheNotificationArea), CloseToTheNotificationArea ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => CompactMode), CompactMode ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => CreateStartMenuShortcut), CreateStartMenuShortcut ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => FontSize), FontSize);
                        key.SetValue(Helper.NameOf(() => Language), Language);
                        key.SetValue(Helper.NameOf(() => MemoryAreas), (int)MemoryAreas);
                        key.SetValue(Helper.NameOf(() => MinProcessWorkingSetMb), MinProcessWorkingSetMb);
                        key.SetValue(Helper.NameOf(() => OptimizationKey), (int)OptimizationKey);
                        key.SetValue(Helper.NameOf(() => OptimizationModifiers), (int)OptimizationModifiers);
                        key.SetValue(Helper.NameOf(() => PauseInFullscreen), PauseInFullscreen ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => PositionLeft), PositionLeft);
                        key.SetValue(Helper.NameOf(() => PositionTop), PositionTop);
                        key.SetValue(Helper.NameOf(() => ProtectForegroundProcess), ProtectForegroundProcess ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => RunOnPriority), (int)RunOnPriority);
                        key.SetValue(Helper.NameOf(() => RunOnStartup), RunOnStartup ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => ShowOptimizationNotifications), ShowOptimizationNotifications ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => ShowVirtualMemory), ShowVirtualMemory ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => StartMinimized), StartMinimized ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => TrayIconBackgroundColor), TrayIconBackgroundColor.GetHex(true));
                        key.SetValue(Helper.NameOf(() => TrayIconDangerColor), TrayIconDangerColor.GetHex(true));
                        key.SetValue(Helper.NameOf(() => TrayIconDangerLevel), TrayIconDangerLevel);
                        key.SetValue(Helper.NameOf(() => TrayIconFontSize), TrayIconFontSize);
                        key.SetValue(Helper.NameOf(() => TrayIconOptimizeOnMiddleMouseClick), TrayIconOptimizeOnMiddleMouseClick ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => TrayIconOptimizingColor), TrayIconOptimizingColor.GetHex(true));
                        key.SetValue(Helper.NameOf(() => TrayIconShowMemoryUsage), TrayIconShowMemoryUsage ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => TrayIconTextColor), TrayIconTextColor.GetHex(true));
                        key.SetValue(Helper.NameOf(() => TrayIconUseTransparentBackground), TrayIconUseTransparentBackground ? 1 : 0);
                        key.SetValue(Helper.NameOf(() => TrayIconWarningColor), TrayIconWarningColor.GetHex(true));
                        key.SetValue(Helper.NameOf(() => TrayIconWarningLevel), TrayIconWarningLevel);
                        key.SetValue(Helper.NameOf(() => UseHotkey), UseHotkey ? 1 : 0);
                    }
                }
            }
            catch (Exception e)
            {
                Logger.Error(e);
            }
        }
    }
}
