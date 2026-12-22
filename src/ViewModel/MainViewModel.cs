// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/IgorMundstein/WinMemoryCleaner

using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using WpfApplication = System.Windows.Application;

namespace WinMemoryCleaner
{
    public class MainViewModel : ViewModel, IDisposable
    {
        private ObservableCollection<SolidColorBrush> _brushes;
        private readonly CancellationTokenSource _cancellationTokenSource = new CancellationTokenSource();
        private Computer _computer;
        private readonly IHotkeyService _hotKeyService;
        private bool _isOptimizationKeyValid;
        private bool _isOptimizationRunning;
        private bool _isReiniziliating;
        private DateTimeOffset _lastAutoOptimizationByInterval = DateTimeOffset.Now;
        private DateTimeOffset _lastAutoOptimizationByMemoryUsage = DateTimeOffset.Now;
        private DateTimeOffset _lastAutoOptimizationByStandby = DateTimeOffset.Now;
        private string _lastOptimizationStatus;
        private readonly object _lockObject = new object();
        private ObservableCollection<ObservableItem<bool>> _memoryAreaItems;
        private readonly IMemoryService _memoryService;
        private byte _optimizationProgressPercentage;
        private string _optimizationProgressStep = Localizer.String.Optimize;
        private byte _optimizationProgressTotal = byte.MaxValue;
        private byte _optimizationProgressValue = byte.MinValue;
        private string _selectedProcess;
        private bool _showTopProcesses;
        private ObservableCollection<ProcessMemoryInfo> _topProcesses = new ObservableCollection<ProcessMemoryInfo>();
        private ObservableCollection<ObservableItem<bool>> _trayIconItems;

        public MainViewModel(IHotkeyService hotKeyService, IMemoryService memoryService, INotificationService notificationService, IOperatingSystem operatingSystemService)
            : base(notificationService, operatingSystemService)
        {
            _hotKeyService = hotKeyService;
            _memoryService = memoryService;

            // Commands
            AddProcessToExclusionListCommand = new RelayCommand<string>(AddProcessToExclusionList, () => CanAddProcessToExclusionList);
            BrowseProcessExclusionCommand = new RelayCommand(BrowseProcessExclusion);
            ExcludeProcessCommand = new RelayCommand<ProcessMemoryInfo>(ExcludeProcess);
            OptimizeCommand = new RelayCommand(() => OptimizeAsync(Enums.Memory.Optimization.Reason.Manual), () => CanOptimize);
            RefreshTopProcessesCommand = new RelayCommand(RefreshTopProcesses);
            RemoveProcessFromExclusionListCommand = new RelayCommand<string>(RemoveProcessFromExclusionList);
            ResetSettingsToDefaultConfigurationCommand = new RelayCommand(ResetSettingsToDefaultConfiguration);
            TrimProcessCommand = new RelayCommand<ProcessMemoryInfo>(TrimProcess);

            // Properties
            FontSize = Settings.FontSize;
            MemoryUsageThresholds = Enumerable.Range(1, 99).Select(number => (byte)number).ToList();

            // Models
            Computer = new Computer();

            if (App.IsInDesignMode)
            {
                _hotKeyService = new HotkeyService();

                Settings.AutoUpdate = true;

                Computer.OperatingSystem.IsWindows81OrGreater = true;
                Computer.OperatingSystem.IsWindows8OrGreater = true;
                Computer.OperatingSystem.IsWindowsVistaOrGreater = true;
                Computer.OperatingSystem.IsWindowsXpOrGreater = true;
                IsOptimizationKeyValid = true;
            }
            else
            {
                _memoryService.OnOptimizeProgressUpdate += OnOptimizeProgressUpdate;
                Localizer.StaticPropertyChanged += OnLocalizerStaticPropertyChanged;

                Computer.OperatingSystem = OperatingSystemService.OperatingSystem;
                UseHotkey = Settings.UseHotkey;

                MonitorAsync();
            }
        }

        public bool AlwaysOnTop
        {
            get { return Settings.AlwaysOnTop; }
            set
            {
                try
                {
                    IsBusy = true;

                    Settings.AlwaysOnTop = value;
                    Settings.Save();

                    RaisePropertyChanged();
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        /// <summary>Gets or sets the automatic optimization interval.</summary>
        public int AutoOptimizationInterval
        {
            get { return Settings.AutoOptimizationInterval; }
            set
            {
                try
                {
                    IsBusy = true;

                    _lastAutoOptimizationByInterval = DateTimeOffset.Now;

                    Settings.AutoOptimizationInterval = value;
                    Settings.Save();

                    RaisePropertyChanged();
                    RaisePropertyChanged(() => AutoOptimizationMemoryIntervalDescription);
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        /// <summary>Gets or sets the automatic optimization memory usage.</summary>
        public int AutoOptimizationMemoryUsage
        {
            get { return Settings.AutoOptimizationMemoryUsage; }
            set
            {
                try
                {
                    IsBusy = true;

                    _lastAutoOptimizationByMemoryUsage = DateTimeOffset.Now;

                    Settings.AutoOptimizationMemoryUsage = value;
                    Settings.Save();

                    RaisePropertyChanged();
                    RaisePropertyChanged(() => AutoOptimizationMemoryUsageDescription);
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        /// <summary>Gets the automatic optimization memory interval description.</summary>
        public string AutoOptimizationMemoryIntervalDescription
        {
            get { return string.Format(Localizer.Culture, Localizer.String.EveryHour, AutoOptimizationInterval); }
        }

        /// <summary>Gets the automatic optimization memory usage description.</summary>
        public string AutoOptimizationMemoryUsageDescription
        {
            get { return string.Format(Localizer.Culture, Localizer.String.WhenFreePhysicalMemoryIsBelow, AutoOptimizationMemoryUsage); }
        }

        /// <summary>Gets the automatic optimization memory usage warning.</summary>
        public string AutoOptimizationMemoryUsageWarning
        {
            get { return string.Format(Localizer.Culture, Localizer.String.AutoOptimizationInterval, Constants.App.AutoOptimizationMemoryUsageInterval); }
        }

        public int AutoStandbyFreeMemoryThresholdMb
        {
            get { return Settings.AutoStandbyFreeMemoryThresholdMb; }
            set
            {
                try
                {
                    IsBusy = true;

                    Settings.AutoStandbyFreeMemoryThresholdMb = value;
                    Settings.Save();

                    RaisePropertyChanged();
                    RaisePropertyChanged(() => AutoStandbyFreeMemoryThresholdDescription);
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public string AutoStandbyFreeMemoryThresholdDescription
        {
            get { return string.Format(Localizer.Culture, Localizer.String.StandbyFreeMemoryThreshold, AutoStandbyFreeMemoryThresholdMb); }
        }

        public int AutoStandbyListThresholdMb
        {
            get { return Settings.AutoStandbyListThresholdMb; }
            set
            {
                try
                {
                    IsBusy = true;

                    _lastAutoOptimizationByStandby = DateTimeOffset.Now;

                    Settings.AutoStandbyListThresholdMb = value;
                    Settings.Save();

                    RaisePropertyChanged();
                    RaisePropertyChanged(() => AutoStandbyListThresholdDescription);
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public string AutoStandbyListThresholdDescription
        {
            get { return string.Format(Localizer.Culture, Localizer.String.StandbyListThreshold, AutoStandbyListThresholdMb); }
        }

        public bool HasMemoryBreakdown
        {
            get
            {
                return Computer != null
                    && Computer.Memory != null
                    && Computer.Memory.ListStats != null
                    && Computer.Memory.ListStats.HasData;
            }
        }

        public string LastOptimizationStatus
        {
            get { return _lastOptimizationStatus; }
            private set
            {
                _lastOptimizationStatus = value;
                RaisePropertyChanged();
            }
        }

        public string MemoryBreakdownText
        {
            get
            {
                if (!HasMemoryBreakdown)
                {
                    return string.Empty;
                }

                var s = Computer.Memory.ListStats;
                var standby = s.StandbyListBytes.ToMemoryUnit();
                var modified = s.ModifiedBytes.ToMemoryUnit();
                var zeroed = s.ZeroedBytes.ToMemoryUnit();
                var paged = s.KernelPagedBytes.ToMemoryUnit();
                var nonPaged = s.KernelNonPagedBytes.ToMemoryUnit();

                return string.Format(
                    Localizer.Culture,
                    "Standby: {0:0.#} {1} | Modified: {2:0.#} {3} | Zeroed: {4:0.#} {5} | Paged: {6:0.#} {7} | Non-paged: {8:0.#} {9}",
                    standby.Key, standby.Value,
                    modified.Key, modified.Value,
                    zeroed.Key, zeroed.Value,
                    paged.Key, paged.Value,
                    nonPaged.Key, nonPaged.Value);
            }
        }

        public string MemoryBreakdownToolTip
        {
            get
            {
                if (!HasMemoryBreakdown)
                {
                    return null;
                }

                var s = Computer.Memory.ListStats;
                var standby = s.StandbyListBytes.ToMemoryUnit();
                var standbyLow = s.StandbyLowPriorityBytes.ToMemoryUnit();
                var modified = s.ModifiedBytes.ToMemoryUnit();
                var modifiedNoWrite = s.ModifiedNoWriteBytes.ToMemoryUnit();
                var free = s.FreePageBytes.ToMemoryUnit();
                var zeroed = s.ZeroedBytes.ToMemoryUnit();
                var paged = s.KernelPagedBytes.ToMemoryUnit();
                var nonPaged = s.KernelNonPagedBytes.ToMemoryUnit();
                var commitTotal = s.CommitTotalBytes.ToMemoryUnit();
                var commitLimit = s.CommitLimitBytes.ToMemoryUnit();

                return string.Format(
                    Localizer.Culture,
                    "Standby: {0:0.#} {1} (Low priority: {2:0.#} {3}){20}" +
                    "Modified: {4:0.#} {5} (No-write: {6:0.#} {7}){20}" +
                    "Free pages: {8:0.#} {9} | Zeroed: {10:0.#} {11}{20}" +
                    "Kernel paged: {12:0.#} {13} | Non-paged: {14:0.#} {15}{20}" +
                    "Commit charge: {16:0.#} {17} / {18:0.#} {19}",
                    standby.Key, standby.Value,
                    standbyLow.Key, standbyLow.Value,
                    modified.Key, modified.Value,
                    modifiedNoWrite.Key, modifiedNoWrite.Value,
                    free.Key, free.Value,
                    zeroed.Key, zeroed.Value,
                    paged.Key, paged.Value,
                    nonPaged.Key, nonPaged.Value,
                    commitTotal.Key, commitTotal.Value,
                    commitLimit.Key, commitLimit.Value,
                    Environment.NewLine);
            }
        }

        public int MinProcessWorkingSetMb
        {
            get { return Settings.MinProcessWorkingSetMb; }
            set
            {
                try
                {
                    IsBusy = true;

                    Settings.MinProcessWorkingSetMb = value;
                    Settings.Save();

                    RaisePropertyChanged();
                    RaisePropertyChanged(() => MinProcessMemoryDescription);
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public string MinProcessMemoryDescription
        {
            get { return string.Format(Localizer.Culture, Localizer.String.MinProcessMemory, MinProcessWorkingSetMb); }
        }

        public bool PauseInFullscreen
        {
            get { return Settings.PauseInFullscreen; }
            set
            {
                try
                {
                    IsBusy = true;

                    Settings.PauseInFullscreen = value;
                    Settings.Save();

                    RaisePropertyChanged();
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public bool ProtectForegroundProcess
        {
            get { return Settings.ProtectForegroundProcess; }
            set
            {
                try
                {
                    IsBusy = true;

                    Settings.ProtectForegroundProcess = value;
                    Settings.Save();

                    RaisePropertyChanged();
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        /// <summary>Gets or sets a value indicating whether [automatic update].</summary>
        public bool AutoUpdate
        {
            get { return Settings.AutoUpdate; }
            set
            {
                try
                {
                    IsBusy = true;

                    Settings.AutoUpdate = Updater.IsAutoUpdateSupported && value;

                    Settings.Save();

                    RaisePropertyChanged();
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public ObservableCollection<SolidColorBrush> Brushes
        {
            get
            {
                if (_brushes == null)
                {
                    _brushes = new ObservableCollection<SolidColorBrush>(App.IsInDesignMode ? new List<SolidColorBrush> { System.Windows.Media.Brushes.White } : Themer.Brushes);
                }

                return _brushes;
            }
        }

        public bool CanAddProcessToExclusionList
        {
            get { return SelectedProcess != null; }
        }

        public bool CanOptimize
        {
            get { return MemoryAreas != Enums.Memory.Areas.None && !IsOptimizationRunning; }
        }

        public bool CanRunOnStartup
        {
            get { return !WinService.IsInstalled; }
        }

        public bool CloseAfterOptimization
        {
            get { return Settings.CloseAfterOptimization; }
            set
            {
                try
                {
                    IsBusy = true;

                    Settings.CloseAfterOptimization = value;
                    Settings.Save();

                    RaisePropertyChanged();
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public bool CloseToTheNotificationArea
        {
            get { return Settings.CloseToTheNotificationArea; }
            set
            {
                try
                {
                    IsBusy = true;

                    Settings.CloseToTheNotificationArea = value;
                    Settings.Save();

                    RaisePropertyChanged();
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public bool CompactMode
        {
            get { return Settings.CompactMode; }
            set
            {
                try
                {
                    IsBusy = true;

                    Settings.CompactMode = value;
                    Settings.Save();

                    RaisePropertyChanged();
                    RaisePropertyChanged(() => Title);

                    App.ReleaseMemory();
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public bool CreateStartMenuShortcut
        {
            get { return Settings.CreateStartMenuShortcut; }
            set
            {
                try
                {
                    IsBusy = true;

                    Settings.CreateStartMenuShortcut = value;
                    Settings.Save();

                    Helper.StartMenuShortcut(value);

                    RaisePropertyChanged();
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public Computer Computer
        {
            get { return _computer; }
            private set
            {
                _computer = value;
                RaisePropertyChanged();
            }
        }

        public double FontSize
        {
            get { return Settings.FontSize; }
            set
            {
                try
                {
                    IsBusy = true;

                    Settings.FontSize = value;
                    Settings.Save();

                    if (WpfApplication.Current != null)
                    {
                        WpfApplication.Current.Dispatcher.Invoke((Action)(() => WpfApplication.Current.Resources["FontSize"] = value));
                    }

                    RaisePropertyChanged();
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public bool IsOptimizationKeyValid
        {
            get { return _isOptimizationKeyValid; }
            set
            {
                if (_isReiniziliating)
                {
                    return;
                }

                _isOptimizationKeyValid = value;
                RaisePropertyChanged();
            }
        }

        public bool IsOptimizationRunning
        {
            get { return _isOptimizationRunning; }
            set
            {
                _isOptimizationRunning = value;
                RaisePropertyChanged();
            }
        }

        public List<Key> KeyboardKeys
        {
            get
            {
                return _hotKeyService.Keys;
            }
        }

        public Dictionary<ModifierKeys, string> KeyboardModifiers
        {
            get
            {
                return _hotKeyService.Modifiers;
            }
        }

        public Language Language
        {
            get
            {
                return Localizer.Language;
            }
            set
            {
                try
                {
                    IsBusy = true;

                    if (Localizer.Language != null && Localizer.Language.Equals(value))
                    {
                        return;
                    }

                    Localizer.Language = value;

                    if (!App.IsInDesignMode)
                    {
                        Computer.Memory = _memoryService.Memory;
                        RaisePropertyChanged(() => Computer);

                        _memoryAreaItems = null;
                        _trayIconItems = null;

                        NotificationService.Initialize();
                        NotificationService.Update(Computer.Memory, IsOptimizationRunning);
                    }

                    RaisePropertyChanged(string.Empty);

                    if (OnLanguageChangeCompleted != null)
                    {
                        WpfApplication.Current.Dispatcher.Invoke((Action)delegate
                        {
                            OnLanguageChangeCompleted();
                        });
                    }
                }
                catch (Exception e)
                {
                    NotificationService.Notify(e.GetMessage());
                    Logger.Error(e);
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public ObservableCollection<ObservableItem<bool>> MemoryAreaItems
        {
            get
            {
                if (_memoryAreaItems == null)
                {
                    var items = new List<ObservableItem<bool>>();

                    Action<string, Enums.Memory.Areas, bool, string> add = (name, area, isEnabled, toolTip) => items.Add(new ObservableItem<bool>
                        (
                            name,
                            () => (MemoryAreas & area) == area,
                            (value) => UpdateMemoryArea(area, value),
                            isEnabled,
                            toolTip
                        ));

                    add(Localizer.String.CombinedPageList, Enums.Memory.Areas.CombinedPageList, Computer.OperatingSystem.HasCombinedPageList, Localizer.String.CombinedPageListDescription);
                    add(Localizer.String.ModifiedFileCache, Enums.Memory.Areas.ModifiedFileCache, Computer.OperatingSystem.HasModifiedFileCache, Localizer.String.ModifiedFileCacheDescription);
                    add(Localizer.String.ModifiedPageList, Enums.Memory.Areas.ModifiedPageList, Computer.OperatingSystem.HasModifiedPageList, Localizer.String.ModifiedPageListDescription);
                    add(Localizer.String.RegistryCache, Enums.Memory.Areas.RegistryCache, Computer.OperatingSystem.HasRegistryHive, Localizer.String.RegistryCacheDescription);
                    add(Localizer.String.StandbyList, Enums.Memory.Areas.StandbyList, Computer.OperatingSystem.HasStandbyList, Localizer.String.StandbyListDescription);
                    add(Localizer.String.StandbyListLowPriority, Enums.Memory.Areas.StandbyListLowPriority, Computer.OperatingSystem.HasStandbyList, Localizer.String.StandbyListLowPriorityDescription);
                    add(Localizer.String.SystemFileCache, Enums.Memory.Areas.SystemFileCache, Computer.OperatingSystem.HasSystemFileCache, Localizer.String.SystemFileCacheDescription);
                    add(Localizer.String.WorkingSet, Enums.Memory.Areas.WorkingSet, Computer.OperatingSystem.HasWorkingSet, Localizer.String.WorkingSetDescription);

                    _memoryAreaItems = new ObservableCollection<ObservableItem<bool>>(items.OrderBy(item => item.Name));
                }

                return _memoryAreaItems;
            }
        }

        public Enums.Memory.Areas MemoryAreas
        {
            get
            {
                if (!Computer.OperatingSystem.HasCombinedPageList)
                {
                    Settings.MemoryAreas &= ~Enums.Memory.Areas.CombinedPageList;
                }

                if (!Computer.OperatingSystem.HasModifiedPageList)
                {
                    Settings.MemoryAreas &= ~Enums.Memory.Areas.ModifiedPageList;
                }

                if (!Computer.OperatingSystem.HasRegistryHive)
                {
                    Settings.MemoryAreas &= ~Enums.Memory.Areas.RegistryCache;
                }

                if (!Computer.OperatingSystem.HasStandbyList)
                {
                    Settings.MemoryAreas &= ~Enums.Memory.Areas.StandbyList;
                    Settings.MemoryAreas &= ~Enums.Memory.Areas.StandbyListLowPriority;
                }

                if (!Computer.OperatingSystem.HasSystemFileCache)
                {
                    Settings.MemoryAreas &= ~Enums.Memory.Areas.SystemFileCache;
                }

                if (!Computer.OperatingSystem.HasWorkingSet)
                {
                    Settings.MemoryAreas &= ~Enums.Memory.Areas.WorkingSet;
                }

                return Settings.MemoryAreas;
            }
            set
            {
                UpdateMemoryArea(value);
            }
        }

        public List<byte> MemoryUsageThresholds { get; private set; }

        public Key OptimizationKey
        {
            get { return Settings.OptimizationKey; }
            set
            {
                try
                {
                    IsBusy = true;

                    RegisterOptimizationHotkey(Settings.OptimizationModifiers, value);
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public ModifierKeys OptimizationModifiers
        {
            get { return Settings.OptimizationModifiers; }
            set
            {
                try
                {
                    IsBusy = true;

                    RegisterOptimizationHotkey(value, Settings.OptimizationKey);
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public byte OptimizationProgressPercentage
        {
            get { return _optimizationProgressPercentage; }
            set
            {
                _optimizationProgressPercentage = value;
                RaisePropertyChanged();
            }
        }

        public string OptimizationProgressStep
        {
            get { return _optimizationProgressStep; }
            set
            {
                _optimizationProgressStep = value;
                RaisePropertyChanged();
            }
        }

        public byte OptimizationProgressTotal
        {
            get { return _optimizationProgressTotal; }
            set
            {
                _optimizationProgressTotal = value;
                RaisePropertyChanged();
            }
        }

        public byte OptimizationProgressValue
        {
            get { return _optimizationProgressValue; }
            set
            {
                _optimizationProgressValue = value;
                RaisePropertyChanged();
            }
        }

        public string PhysicalMemoryHeader
        {
            get
            {
                return string.Format(Localizer.Culture, "{0} ({1:0.#} {2})", Localizer.String.PhysicalMemory, Computer.Memory.Physical.Total.Value, Computer.Memory.Physical.Total.Unit);
            }
        }

        public ObservableCollection<string> Processes
        {
            get
            {
                var processNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var process in Process.GetProcesses())
                {
                    if (process == null)
                    {
                        continue;
                    }

                    using (process)
                    {
                        try
                        {
                            var processName = process.ProcessName;

                            if (!string.IsNullOrWhiteSpace(processName)
                                && !processName.Equals(Constants.App.Name, StringComparison.OrdinalIgnoreCase)
                                && !Settings.ProcessExclusionList.Contains(processName, StringComparer.OrdinalIgnoreCase))
                            {
                                processNames.Add(processName.ToLower(Localizer.Culture).Replace(".exe", string.Empty));
                            }
                        }
                        catch
                        {
                        }
                    }
                }

                var processes = new ObservableCollection<string>(processNames.OrderBy(name => name));

                if (!processes.Contains(SelectedProcess, StringComparer.OrdinalIgnoreCase))
                {
                    SelectedProcess = processes.FirstOrDefault();
                }

                return processes;
            }
        }

        public ObservableCollection<string> ProcessExclusionList
        {
            get { return new ObservableCollection<string>(Settings.ProcessExclusionList); }
        }

        public bool RunOnLowPriority
        {
            get { return Settings.RunOnPriority == Enums.Priority.Low; }
            set
            {
                try
                {
                    IsBusy = true;

                    var priority = value ? Enums.Priority.Low : Enums.Priority.Normal;

                    App.SetPriority(priority);

                    Settings.RunOnPriority = priority;
                    Settings.Save();

                    RaisePropertyChanged();
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public bool RunOnStartup
        {
            get { return Settings.RunOnStartup; }
            set
            {
                try
                {
                    IsBusy = true;

                    App.RunOnStartup(value);

                    Settings.RunOnStartup = value;
                    Settings.Save();

                    RaisePropertyChanged();
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public string SelectedProcess
        {
            get { return _selectedProcess; }
            set
            {
                _selectedProcess = value;
                RaisePropertyChanged();
            }
        }

        public ObservableCollection<ObservableItem<bool>> SettingItems
        {
            get
            {
                return new ObservableCollection<ObservableItem<bool>>
                (
                    new List<ObservableItem<bool>>
                    {
                       new ObservableItem<bool>(Localizer.String.AlwaysOnTop, () => AlwaysOnTop, value => AlwaysOnTop = value),
                       new ObservableItem<bool>(Localizer.String.AutoUpdate, () => AutoUpdate, value => AutoUpdate = value, Updater.IsAutoUpdateSupported),
                       new ObservableItem<bool>(Localizer.String.CloseAfterOptimization, () => CloseAfterOptimization, value => CloseAfterOptimization = value),
                       new ObservableItem<bool>(Localizer.String.CloseToTheNotificationArea, () => CloseToTheNotificationArea, value => CloseToTheNotificationArea = value),
                       new ObservableItem<bool>(Localizer.String.CreateStartMenuShortcut, () => CreateStartMenuShortcut, value => CreateStartMenuShortcut = value),
                       new ObservableItem<bool>(Localizer.String.PauseInFullscreen, () => PauseInFullscreen, value => PauseInFullscreen = value),
                       new ObservableItem<bool>(Localizer.String.ProtectForegroundProcess, () => ProtectForegroundProcess, value => ProtectForegroundProcess = value),
                       new ObservableItem<bool>(Localizer.String.RunOnLowPriority, () => RunOnLowPriority, value => RunOnLowPriority = value),
                       new ObservableItem<bool>(Localizer.String.RunOnStartup, () => RunOnStartup, value => RunOnStartup = value),
                       new ObservableItem<bool>(Localizer.String.ShowOptimizationNotifications, () => ShowOptimizationNotifications, value => ShowOptimizationNotifications = value),
                       new ObservableItem<bool>(Localizer.String.ShowVirtualMemory, () => ShowVirtualMemory, value => ShowVirtualMemory = value),
                       new ObservableItem<bool>(Localizer.String.StartMinimized, () => StartMinimized, value => StartMinimized = value)
                    }
                    .OrderBy(item => item.Name)
                );
            }
        }

        public bool ShowOptimizationNotifications
        {
            get { return Settings.ShowOptimizationNotifications; }
            set
            {
                try
                {
                    IsBusy = true;

                    Settings.ShowOptimizationNotifications = value;
                    Settings.Save();

                    RaisePropertyChanged();
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public bool ShowVirtualMemory
        {
            get { return Settings.ShowVirtualMemory; }
            set
            {
                try
                {
                    IsBusy = true;

                    Settings.ShowVirtualMemory = value;
                    Settings.Save();

                    NotificationService.Update(Computer.Memory, IsOptimizationRunning);

                    RaisePropertyChanged();
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public bool StartMinimized
        {
            get { return Settings.StartMinimized; }
            set
            {
                try
                {
                    IsBusy = true;

                    Settings.StartMinimized = value;
                    Settings.Save();

                    RaisePropertyChanged();
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        /// <summary>Gets or sets a value indicating can [use hotkey].</summary>
        public bool UseHotkey
        {
            get { return Settings.UseHotkey; }
            set
            {
                try
                {
                    IsBusy = true;

                    Settings.UseHotkey = value;
                    Settings.Save();

                    if (value)
                    {
                        RegisterOptimizationHotkey(Settings.OptimizationModifiers, Settings.OptimizationKey);
                    }
                    else
                    {
                        UnregisterOptimizationHotkey();
                    }

                    RaisePropertyChanged();
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        private const string BetaTitleSuffix = "\u200E (BETA)\u200E";

        private static string GetInformationalVersion(Assembly assembly)
        {
            if (assembly == null)
            {
                return null;
            }

            try
            {
                var attributes = assembly.GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), false);

                if (attributes != null && attributes.Length > 0)
                {
                    var attribute = attributes[0] as AssemblyInformationalVersionAttribute;

                    if (attribute != null)
                    {
                        return attribute.InformationalVersion;
                    }
                }
            }
            catch (Exception e)
            {
                Logger.Debug(e);
            }

            return null;
        }

        internal static string GetBetaTitleSuffix(bool isInDebugMode, string versionTag)
        {
            if (isInDebugMode)
            {
                return BetaTitleSuffix;
            }

            if (!string.IsNullOrWhiteSpace(versionTag) && versionTag.IndexOf("beta", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return BetaTitleSuffix;
            }

            return null;
        }

        public string Title
        {
            get
            {
                var assembly = Assembly.GetExecutingAssembly();
                var beta = GetBetaTitleSuffix(App.IsInDebugMode, GetInformationalVersion(assembly));
                var version = App.IsInDesignMode || App.Version == null ? assembly.GetName().Version : App.Version;

                return CompactMode
                    ? string.Format(Localizer.Culture, "{0}{1}", Constants.App.Title, beta)
                    : string.Format(Localizer.Culture, "{0} {1}{2}", Constants.App.Title, string.Format(Localizer.Culture, Constants.App.VersionFormat, version.Major, version.Minor, version.Build), beta);
            }
        }

        public Brush TrayIconBackgroundColor
        {
            get
            {
                if (App.IsInDesignMode)
                {
                    return System.Windows.Media.Brushes.White;
                }

                var brush = Settings.TrayIconBackgroundColor as System.Drawing.SolidBrush;

                if (brush == null)
                {
                    return Brushes.FirstOrDefault(b => b.Color == Colors.White) ?? Brushes.First();
                }

                return Brushes.FirstOrDefault(mediaBrush => mediaBrush.Color.IsEquals(brush.Color))
                    ?? Brushes.FirstOrDefault(b => b.Color == Colors.White)
                    ?? Brushes.First();
            }
            set
            {
                if (value == null)
                {
                    return;
                }

                Settings.TrayIconBackgroundColor = value.ToBrush();
                Settings.Save();

                NotificationService.Update(Computer.Memory, IsOptimizationRunning);

                RaisePropertyChanged();
            }
        }

        /// <summary>Gets or sets the color of the tray icon on the danger level.</summary>
        public Brush TrayIconDangerColor
        {
            get
            {
                if (App.IsInDesignMode)
                {
                    return System.Windows.Media.Brushes.White;
                }

                var brush = Settings.TrayIconDangerColor as System.Drawing.SolidBrush;

                if (brush == null)
                {
                    return Brushes.FirstOrDefault(b => b.Color == Colors.DarkRed) ?? Brushes.First();
                }

                return Brushes.FirstOrDefault(mediaBrush => mediaBrush.Color.IsEquals(brush.Color))
                    ?? Brushes.FirstOrDefault(b => b.Color == Colors.DarkRed)
                    ?? Brushes.First();
            }
            set
            {
                if (value == null)
                {
                    return;
                }

                Settings.TrayIconDangerColor = value.ToBrush();
                Settings.Save();

                NotificationService.Update(Computer.Memory, IsOptimizationRunning);

                RaisePropertyChanged();
            }
        }

        public bool ShowTopProcesses
        {
            get { return _showTopProcesses; }
            set
            {
                _showTopProcesses = value;
                RaisePropertyChanged();

                if (value)
                {
                    RefreshTopProcesses();
                }
            }
        }

        public ObservableCollection<ProcessMemoryInfo> TopProcesses
        {
            get { return _topProcesses; }
            private set
            {
                _topProcesses = value;
                RaisePropertyChanged();
            }
        }

        public double TrayIconFontSize
        {
            get { return Settings.TrayIconFontSize; }
            set
            {
                try
                {
                    IsBusy = true;

                    Settings.TrayIconFontSize = value;
                    Settings.Save();

                    NotificationService.Update(Computer.Memory, IsOptimizationRunning);

                    RaisePropertyChanged();
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public byte TrayIconDangerLevel
        {
            get { return Settings.TrayIconDangerLevel; }
            set
            {
                try
                {
                    IsBusy = true;

                    Settings.TrayIconDangerLevel = value;
                    Settings.Save();

                    NotificationService.Update(Computer.Memory, IsOptimizationRunning);

                    RaisePropertyChanged();
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public bool TrayIconOptimizeOnMiddleMouseClick
        {
            get { return Settings.TrayIconOptimizeOnMiddleMouseClick; }
            set
            {
                try
                {
                    IsBusy = true;

                    Settings.TrayIconOptimizeOnMiddleMouseClick = value;
                    Settings.Save();

                    RaisePropertyChanged();
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public Brush TrayIconOptimizingColor
        {
            get
            {
                if (App.IsInDesignMode)
                {
                    return System.Windows.Media.Brushes.White;
                }

                var brush = Settings.TrayIconOptimizingColor as System.Drawing.SolidBrush;

                if (brush == null)
                {
                    return Brushes.FirstOrDefault(b => b.Color == Colors.DimGray) ?? Brushes.First();
                }

                return Brushes.FirstOrDefault(mediaBrush => mediaBrush.Color.IsEquals(brush.Color))
                    ?? Brushes.FirstOrDefault(b => b.Color == Colors.DimGray)
                    ?? Brushes.First();
            }
            set
            {
                if (value == null)
                {
                    return;
                }

                Settings.TrayIconOptimizingColor = value.ToBrush();
                Settings.Save();

                NotificationService.Update(Computer.Memory, IsOptimizationRunning);

                RaisePropertyChanged();
            }
        }

        public ObservableCollection<ObservableItem<bool>> TrayIconItems
        {
            get
            {
                if (_trayIconItems == null)
                {
                    _trayIconItems = new ObservableCollection<ObservableItem<bool>>
                    (
                        new List<ObservableItem<bool>>
                        {
                            new ObservableItem<bool>(Localizer.String.OptimizeOnMiddleMouseClick, () => TrayIconOptimizeOnMiddleMouseClick, value => TrayIconOptimizeOnMiddleMouseClick = value),
                            new ObservableItem<bool>(Localizer.String.ShowMemoryUsage, () => TrayIconShowMemoryUsage, value => TrayIconShowMemoryUsage = value),
                            new ObservableItem<bool>(Localizer.String.UseTransparentBackground, () => TrayIconUseTransparentBackground, value => TrayIconUseTransparentBackground = value, TrayIconShowMemoryUsage)
                        }
                    );
                }
                return _trayIconItems;
            }
        }

        public bool TrayIconShowMemoryUsage
        {
            get { return Settings.TrayIconShowMemoryUsage; }
            set
            {
                try
                {
                    IsBusy = true;

                    Settings.TrayIconShowMemoryUsage = value;
                    Settings.Save();

                    NotificationService.Update(Computer.Memory, IsOptimizationRunning);

                    RaisePropertyChanged();

                    var useTransparentBackgroundItem = TrayIconItems.FirstOrDefault(item => item.Name == Localizer.String.UseTransparentBackground);

                    if (useTransparentBackgroundItem != null)
                    {
                        useTransparentBackgroundItem.IsEnabled = value;
                    }
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public Brush TrayIconTextColor
        {
            get
            {
                if (App.IsInDesignMode)
                {
                    return System.Windows.Media.Brushes.White;
                }

                var brush = Settings.TrayIconTextColor as System.Drawing.SolidBrush;

                if (brush == null)
                {
                    return Brushes.FirstOrDefault(b => b.Color == Colors.White) ?? Brushes.First();
                }

                return Brushes.FirstOrDefault(mediaBrush => mediaBrush.Color.IsEquals(brush.Color))
                    ?? Brushes.FirstOrDefault(b => b.Color == Colors.White)
                    ?? Brushes.First();
            }
            set
            {
                if (value == null)
                {
                    return;
                }

                Settings.TrayIconTextColor = value.ToBrush();
                Settings.Save();

                NotificationService.Update(Computer.Memory, IsOptimizationRunning);

                RaisePropertyChanged();
            }
        }

        public bool TrayIconUseTransparentBackground
        {
            get { return Settings.TrayIconUseTransparentBackground; }
            set
            {
                try
                {
                    IsBusy = true;

                    Settings.TrayIconUseTransparentBackground = value;
                    Settings.Save();

                    NotificationService.Update(Computer.Memory, IsOptimizationRunning);

                    RaisePropertyChanged();
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        /// <summary>Gets or sets the color of the tray icon on the warning level.</summary>
        public Brush TrayIconWarningColor
        {
            get
            {
                if (App.IsInDesignMode)
                {
                    return System.Windows.Media.Brushes.White;
                }

                var brush = Settings.TrayIconWarningColor as System.Drawing.SolidBrush;

                if (brush == null)
                {
                    return Brushes.FirstOrDefault(b => b.Color == Colors.DarkRed) ?? Brushes.First();
                }

                return Brushes.FirstOrDefault(mediaBrush => mediaBrush.Color.IsEquals(brush.Color))
                  ?? Brushes.FirstOrDefault(b => b.Color == Colors.DarkRed)
                  ?? Brushes.First();
            }
            set
            {
                if (value == null)
                {
                    return;
                }

                Settings.TrayIconWarningColor = value.ToBrush();
                Settings.Save();

                NotificationService.Update(Computer.Memory, IsOptimizationRunning);

                RaisePropertyChanged();
            }
        }

        public byte TrayIconWarningLevel
        {
            get { return Settings.TrayIconWarningLevel; }
            set
            {
                try
                {
                    IsBusy = true;

                    Settings.TrayIconWarningLevel = value;
                    Settings.Save();

                    NotificationService.Update(Computer.Memory, IsOptimizationRunning);

                    RaisePropertyChanged();
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public string VirtualMemoryHeader
        {
            get
            {
                return string.Format(Localizer.Culture, "{0} ({1:0.#} {2})", Localizer.String.VirtualMemory, Computer.Memory.Virtual.Total.Value, Computer.Memory.Virtual.Total.Unit);
            }
        }

        /// <summary>Performs application-defined tasks associated with freeing, releasing, or resetting unmanaged resources.</summary>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>Releases unmanaged and - optionally - managed resources.</summary>
        protected virtual void Dispose(bool disposing)
        {
            if (disposing)
            {
                Localizer.StaticPropertyChanged -= OnLocalizerStaticPropertyChanged;

                if (_cancellationTokenSource != null)
                {
                    try
                    {
                        _cancellationTokenSource.Cancel();
                    }
                    catch
                    {
                    }

                    try
                    {
                        _cancellationTokenSource.Token.WaitHandle.WaitOne(100);
                    }
                    catch
                    {
                    }

                    try
                    {
                        _cancellationTokenSource.Dispose();
                    }
                    catch
                    {
                    }
                }

                if (_hotKeyService != null)
                {
                    try
                    {
                        _hotKeyService.Dispose();
                    }
                    catch
                    {
                    }
                }
            }
        }

        public ICommand AddProcessToExclusionListCommand { get; private set; }

        public ICommand BrowseProcessExclusionCommand { get; private set; }

        public ICommand ExcludeProcessCommand { get; private set; }

        public ICommand OptimizeCommand { get; private set; }

        public ICommand RefreshTopProcessesCommand { get; private set; }

        public ICommand RemoveProcessFromExclusionListCommand { get; private set; }

        public ICommand ResetSettingsToDefaultConfigurationCommand { get; private set; }

        public ICommand TrimProcessCommand { get; private set; }

        public event Action OnAddProcessToExclusionListCommandCompleted;

        public event Action OnLanguageChangeCompleted;

        public event Action OnOptimizeCommandCompleted;

        public event Action OnRemoveProcessFromExclusionListCommandCompleted;

        public event Action OnResetSettingsCompleted;

        private void ExcludeProcess(ProcessMemoryInfo info)
        {
            if (info == null || string.IsNullOrWhiteSpace(info.Name))
            {
                return;
            }

            AddProcessToExclusionList(info.Name.ToLower(Localizer.Culture));
        }

        private void RefreshTopProcesses()
        {
            try
            {
                var list = new List<ProcessMemoryInfo>();

                foreach (var process in Process.GetProcesses())
                {
                    if (process == null)
                    {
                        continue;
                    }

                    using (process)
                    {
                        try
                        {
                            if (process.Id <= 4)
                            {
                                continue;
                            }

                            var name = process.ProcessName;

                            if (string.IsNullOrWhiteSpace(name))
                            {
                                continue;
                            }

                            list.Add(new ProcessMemoryInfo
                            {
                                ProcessId = process.Id,
                                Name = name,
                                WorkingSetBytes = process.WorkingSet64
                            });
                        }
                        catch
                        {
                        }
                    }
                }

                var top = new ObservableCollection<ProcessMemoryInfo>(
                    list.OrderByDescending(p => p.WorkingSetBytes).Take(10));

                if (WpfApplication.Current != null && WpfApplication.Current.Dispatcher != null && !WpfApplication.Current.Dispatcher.CheckAccess())
                {
                    WpfApplication.Current.Dispatcher.BeginInvoke((Action)(() => TopProcesses = top));
                }
                else
                {
                    TopProcesses = top;
                }
            }
            catch (Exception e)
            {
                Logger.Debug(e);
            }
        }

        private void TrimProcess(ProcessMemoryInfo info)
        {
            if (info == null || info.ProcessId <= 0)
            {
                return;
            }

            try
            {
                _memoryService.TrimProcessWorkingSet(info.ProcessId);
                RefreshTopProcesses();
            }
            catch (Exception e)
            {
                Logger.Debug(e);
            }
        }

        private void BrowseProcessExclusion()
        {
            try
            {
                var dialog = new OpenFileDialog
                {
                    Filter = "Executable files (*.exe)|*.exe",
                    CheckFileExists = true,
                    Multiselect = false
                };

                if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.FileName))
                {
                    var processName = Path.GetFileNameWithoutExtension(dialog.FileName);

                    if (!string.IsNullOrWhiteSpace(processName))
                    {
                        AddProcessToExclusionList(processName.ToLower(Localizer.Culture));
                    }
                }
            }
            catch (Exception e)
            {
                Logger.Error(e);
            }
        }

        private void AddProcessToExclusionList(string process)
        {
            try
            {
                IsBusy = true;

                if (!Settings.ProcessExclusionList.Contains(process, StringComparer.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(process))
                {
                    if (Settings.ProcessExclusionList.Add(process))
                    {
                        Settings.Save();

                        RaisePropertyChanged(() => Processes);
                        RaisePropertyChanged(() => ProcessExclusionList);

                        if (OnAddProcessToExclusionListCommandCompleted != null)
                        {
                            WpfApplication.Current.Dispatcher.Invoke((Action)delegate
                                    {
                                        OnAddProcessToExclusionListCommandCompleted();
                                    });
                        }
                    }
                }
            }
            finally
            {
                IsBusy = false;
            }
        }

        private void MonitorApp(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    // Check if it's busy
                    if (IsBusy)
                    {
                        if (cancellationToken.WaitHandle.WaitOne(1000))
                        {
                            break;
                        }

                        continue;
                    }

                    // Delay
                    if (cancellationToken.WaitHandle.WaitOne(60000))
                    {
                        break;
                    }

                    // Update app
                    Updater.Update();

                    // App priority
                    App.SetPriority(Settings.RunOnPriority);

                    // Auto Optimization
                    lock (_lockObject)
                    {
                        if (CanOptimize)
                        {
                            var isFullScreen = _memoryService.IsFullScreenAppRunning();

                            if (AutoOptimizationPolicy.IsFullScreenPaused(isFullScreen, Settings.PauseInFullscreen))
                            {
                                continue;
                            }

                            var reason = AutoOptimizationPolicy.GetReason(
                                DateTimeOffset.Now,
                                _lastAutoOptimizationByInterval,
                                _lastAutoOptimizationByMemoryUsage,
                                Settings.AutoOptimizationInterval,
                                Settings.AutoOptimizationMemoryUsage,
                                Computer.Memory.Physical.Free.Percentage);

                            if (reason.HasValue)
                            {
                                OptimizeAsync(reason.Value);

                                if (reason.Value == Enums.Memory.Optimization.Reason.Schedule)
                                {
                                    _lastAutoOptimizationByInterval = DateTimeOffset.Now;
                                }
                                else
                                {
                                    _lastAutoOptimizationByMemoryUsage = DateTimeOffset.Now;
                                }

                                continue;
                            }

                            if (Computer.Memory.ListStats != null &&
                                AutoOptimizationPolicy.ShouldOptimizeStandbyList(
                                    DateTimeOffset.Now,
                                    _lastAutoOptimizationByStandby,
                                    Settings.AutoStandbyListThresholdMb,
                                    Settings.AutoStandbyFreeMemoryThresholdMb,
                                    Computer.Memory.ListStats.StandbyListBytes,
                                    Computer.Memory.Physical.Free.Bytes,
                                    isFullScreen,
                                    Settings.PauseInFullscreen))
                            {
                                OptimizeAsync(Enums.Memory.Optimization.Reason.LowMemory, Enums.Memory.Areas.StandbyList);
                                _lastAutoOptimizationByStandby = DateTimeOffset.Now;
                                continue;
                            }
                        }
                    }
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception e)
                {
                    Logger.Debug(e);
                }
            }
        }

        private void MonitorAsync()
        {
            var cancellationToken = _cancellationTokenSource.Token;

            // Monitor App Resources
            try
            {
                ThreadPool.QueueUserWorkItem(_ => MonitorApp(cancellationToken));
            }
            catch (Exception e)
            {
                Logger.Error(e);
            }

            // Monitor Computer Resources
            try
            {
                ThreadPool.QueueUserWorkItem(_ => MonitorComputer(cancellationToken));
            }
            catch (Exception e)
            {
                Logger.Error(e);
            }
        }

        private void MonitorComputer(CancellationToken cancellationToken)
        {
            // App priority
            App.SetPriority(Settings.RunOnPriority);

            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    // Check if it's busy
                    if (IsBusy)
                    {
                        if (cancellationToken.WaitHandle.WaitOne(1000))
                        {
                            break;
                        }

                        continue;
                    }

                    lock (_lockObject)
                    {
                        // Update memory info
                        Computer.Memory = _memoryService.Memory;

                        RaisePropertyChanged(() => Computer);
                        RaisePropertyChanged(() => HasMemoryBreakdown);
                        RaisePropertyChanged(() => MemoryBreakdownText);
                        RaisePropertyChanged(() => MemoryBreakdownToolTip);
                        RaisePropertyChanged(() => VirtualMemoryHeader);

                        if (ShowTopProcesses)
                        {
                            RefreshTopProcesses();
                        }

                        NotificationService.Update(Computer.Memory, IsOptimizationRunning);
                    }

                    // Delay
                    if (cancellationToken.WaitHandle.WaitOne(5000))
                    {
                        break;
                    }
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception e)
                {
                    Logger.Debug(e);
                }
            }
        }

        private void OnLocalizerStaticPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e != null && string.IsNullOrEmpty(e.PropertyName))
            {
                _memoryAreaItems = null;
                _trayIconItems = null;

                RaisePropertyChanged(() => MemoryAreaItems);
                RaisePropertyChanged(() => TrayIconItems);
            }
        }

        private void OnOptimizeProgressUpdate(byte value, string step)
        {
            OptimizationProgressPercentage = (byte)(value * 100 / OptimizationProgressTotal);
            OptimizationProgressStep = step;
            OptimizationProgressValue = value;
        }

        private void Optimize(Enums.Memory.Optimization.Reason reason, Enums.Memory.Areas? overrideAreas = null)
        {
            lock (_lockObject)
            {
                try
                {
                    IsBusy = true;
                    IsOptimizationRunning = true;

                    NotificationService.Update(Computer.Memory, IsOptimizationRunning);

                    // App priority
                    App.SetPriority(Settings.RunOnPriority);

                    // Memory optimize
                    var tempPhysicalAvailable = Computer.Memory.Physical.Free.Bytes;
                    var tempVirtualAvailable = Computer.Memory.Virtual.Free.Bytes;
                    var areas = overrideAreas.HasValue ? overrideAreas.Value : Settings.MemoryAreas;

                    _memoryService.Optimize(reason, areas);

                    // Update memory info
                    Computer.Memory = _memoryService.Memory;
                    RaisePropertyChanged(() => Computer);
                    RaisePropertyChanged(() => HasMemoryBreakdown);
                    RaisePropertyChanged(() => MemoryBreakdownText);
                    RaisePropertyChanged(() => MemoryBreakdownToolTip);

                    var physicalDeltaBytes = Computer.Memory.Physical.Free.Bytes - tempPhysicalAvailable;
                    var freedForStatus = (physicalDeltaBytes > 0 ? physicalDeltaBytes : 0).ToMemoryUnit();
                    LastOptimizationStatus = string.Format(
                        Localizer.Culture,
                        "{0}: {1:HH:mm:ss} ({2}) +{3:0.#} {4}",
                        Localizer.String.LastOptimization,
                        DateTime.Now,
                        reason.GetString(),
                        freedForStatus.Key,
                        freedForStatus.Value);

                    // Notification
                    if (Settings.ShowOptimizationNotifications)
                    {
                        var physicalReleased = (physicalDeltaBytes > 0 ? physicalDeltaBytes : 0).ToMemoryUnit();
                        var virtualDeltaBytes = Computer.Memory.Virtual.Free.Bytes - tempVirtualAvailable;
                        var virtualReleased = (virtualDeltaBytes > 0 ? virtualDeltaBytes : 0).ToMemoryUnit();

                        var message = Settings.ShowVirtualMemory
                            ? string.Format(Localizer.Culture, "{1}{0}{0}{2}: {3}{0}{4}: {5:0.#} {6}{0}{7}: {8:0.#} {9}", Environment.NewLine, Localizer.String.MemoryOptimized.ToUpper(Localizer.Culture), Localizer.String.Reason, reason.GetString(), Localizer.String.PhysicalMemory, physicalReleased.Key, physicalReleased.Value, Localizer.String.VirtualMemory, virtualReleased.Key, virtualReleased.Value)
                            : string.Format(Localizer.Culture, "{1}{0}{0}{2}: {3}{0}{4}: {5:0.#} {6}", Environment.NewLine, Localizer.String.MemoryOptimized.ToUpper(Localizer.Culture), Localizer.String.Reason, reason.GetString(), Localizer.String.PhysicalMemory, physicalReleased.Key, physicalReleased.Value);

                        Notify(message);
                    }
                }
                finally
                {
                    IsOptimizationRunning = false;
                    IsBusy = false;

                    NotificationService.Update(Computer.Memory, IsOptimizationRunning);

                    // Raise the event after IsOptimizationRunning is set to false
                    // Use BeginInvoke to ensure it runs after all property changes propagate
                    if (WpfApplication.Current != null && WpfApplication.Current.Dispatcher != null)
                    {
                        WpfApplication.Current.Dispatcher.BeginInvoke((Action)(() =>
                            // Force command manager to re-evaluate CanExecute on all commands
                            CommandManager.InvalidateRequerySuggested()), System.Windows.Threading.DispatcherPriority.Normal);

                        // Raise completion event with lower priority to ensure commands are refreshed first
                        if (OnOptimizeCommandCompleted != null)
                        {
                            WpfApplication.Current.Dispatcher.BeginInvoke((Action)(() => OnOptimizeCommandCompleted()), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                        }
                    }
                }
            }
        }

        private static byte CountSetBits(int value)
        {
            byte count = 0;

            while (value != 0)
            {
                value &= value - 1;
                count++;
            }

            return count;
        }

        private void OptimizeAsync(Enums.Memory.Optimization.Reason reason, Enums.Memory.Areas? overrideAreas = null)
        {
            try
            {
                if (IsOptimizationRunning)
                {
                    return;
                }

                var areas = overrideAreas.HasValue ? overrideAreas.Value : Settings.MemoryAreas;

                OptimizationProgressStep = Localizer.String.Optimize;
                OptimizationProgressValue = 0;
                OptimizationProgressTotal = (byte)(CountSetBits((int)areas) + 1);

                ThreadPool.QueueUserWorkItem(_ => Optimize(reason, overrideAreas));
            }
            catch (Exception e)
            {
                Logger.Error(e);
            }
        }

        private void RegisterOptimizationHotkey(ModifierKeys modifiers, Key key)
        {
            UnregisterOptimizationHotkey();

            Settings.OptimizationKey = key;
            Settings.OptimizationModifiers = modifiers;

            var hotKey = new Hotkey(Settings.OptimizationModifiers, Settings.OptimizationKey);

            IsOptimizationKeyValid = _hotKeyService.Register(hotKey, () => OptimizeAsync(Enums.Memory.Optimization.Reason.Manual));

            if (!_isReiniziliating && !IsOptimizationKeyValid)
            {
                var message = string.Format(Localizer.Culture, Localizer.String.HotkeyIsInUseByOperatingSystem, hotKey);

                Logger.Warning(message);
                NotificationService.Notify(message);

                return;
            }

            Settings.Save();

            RaisePropertyChanged(() => OptimizationKey);
            RaisePropertyChanged(() => OptimizationModifiers);
        }

        /// <summary>Reinitializes app after system resume from hibernation.</summary>
        public void ReinitializeAfterHibernation()
        {
            try
            {
                lock (_lockObject)
                {
                    _isReiniziliating = true;

                    if (UseHotkey)
                    {
                        RegisterOptimizationHotkey(Settings.OptimizationModifiers, Settings.OptimizationKey);
                    }

                    Computer.Memory = _memoryService.Memory;

                    NotificationService.Update(Computer.Memory, IsOptimizationRunning);

                    RaisePropertyChanged(string.Empty);

                    App.ReleaseMemory();
                }
            }
            catch (Exception e)
            {
                Logger.Error("Error after system resume from hibernation: " + e.GetMessage());
            }
            finally
            {
                _isReiniziliating = false;
            }
        }

        private void RemoveProcessFromExclusionList(string process)
        {
            try
            {
                IsBusy = true;

                if (Settings.ProcessExclusionList.Remove(process))
                {
                    Settings.Save();
                }

                RaisePropertyChanged(() => Processes);
                RaisePropertyChanged(() => ProcessExclusionList);

                if (OnRemoveProcessFromExclusionListCommandCompleted != null)
                {
                    WpfApplication.Current.Dispatcher.Invoke((Action)delegate
                    {
                        OnRemoveProcessFromExclusionListCommandCompleted();
                    });
                }
            }
            finally
            {
                IsBusy = false;
            }
        }

        private void ResetSettingsToDefaultConfiguration()
        {
            try
            {
                IsBusy = true;

                Settings.Reset(true);
                Themer.Theme = Enums.Theme.Dark;

                FontSize = Settings.FontSize;
                OptimizationKey = Settings.OptimizationKey;
                OptimizationModifiers = Settings.OptimizationModifiers;

                _memoryAreaItems = null;
                _trayIconItems = null;

                NotificationService.Initialize();
                NotificationService.Update(Computer.Memory, IsOptimizationRunning);

                RaisePropertyChanged(() => MemoryAreaItems);
                RaisePropertyChanged(() => MemoryAreas);
                RaisePropertyChanged(() => CanOptimize);

                RaisePropertyChanged(string.Empty);

                if (OnResetSettingsCompleted != null)
                {
                    WpfApplication.Current.Dispatcher.Invoke((Action)delegate
                    {
                        OnResetSettingsCompleted();
                    });
                }
            }
            finally
            {
                IsBusy = false;
            }
        }

        private void UnregisterOptimizationHotkey()
        {
            _hotKeyService.Unregister(new Hotkey(Settings.OptimizationModifiers, Settings.OptimizationKey));

            IsOptimizationKeyValid = true;
        }

        private void UpdateMemoryArea(Enums.Memory.Areas area, bool? enabled = null)
        {
            try
            {
                IsBusy = true;

                // enabled == null -> preserve previous toggle behavior
                if (enabled.HasValue)
                {
                    if (enabled.Value)
                    {
                        Settings.MemoryAreas |= area;
                    }
                    else
                    {
                        Settings.MemoryAreas &= ~area;
                    }
                }
                else
                {
                    // toggle bits present in 'area'
                    if ((Settings.MemoryAreas & area) != 0)
                    {
                        Settings.MemoryAreas &= ~area;
                    }
                    else
                    {
                        Settings.MemoryAreas |= area;
                    }
                }

                // Enforce mutual exclusion between the two standby list options
                switch (area)
                {
                    case Enums.Memory.Areas.StandbyList:
                        if ((Settings.MemoryAreas & Enums.Memory.Areas.StandbyListLowPriority) != 0)
                        {
                            Settings.MemoryAreas &= ~Enums.Memory.Areas.StandbyListLowPriority;
                        }

                        break;

                    case Enums.Memory.Areas.StandbyListLowPriority:
                        if ((Settings.MemoryAreas & Enums.Memory.Areas.StandbyList) != 0)
                        {
                            Settings.MemoryAreas &= ~Enums.Memory.Areas.StandbyList;
                        }

                        break;
                }

                Settings.Save();

                // Update UI without recreating collection (preserves focus)
                if (_memoryAreaItems != null)
                {
                    foreach (var item in _memoryAreaItems)
                    {
                        item.Refresh();
                    }

                    RaisePropertyChanged(() => CanOptimize);
                }
                else
                {
                    // first access will build collection
                    RaisePropertyChanged(() => MemoryAreaItems);
                    RaisePropertyChanged(() => CanOptimize);
                }
            }
            finally
            {
                IsBusy = false;
            }
        }
    }
}

