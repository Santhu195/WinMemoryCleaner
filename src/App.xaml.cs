// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/IgorMundstein/WinMemoryCleaner

using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Threading;

namespace WinMemoryCleaner
{
    public partial class App : IDisposable
    {
        private static EventWaitHandle _activateEvent;
        private static RegisteredWaitHandle _activateWaitHandle;
        private static bool _isRunning;
        private static Mutex _mutex;
        private static NotifyIcon _notifyIcon;
        private static readonly List<string> _notifications = new List<string>();
        private static readonly object _showHidelock = new object();

        public App()
        {
            // Log
            Logger.Level = IsInDebugMode ? Enums.Log.Levels.Debug : Enums.Log.Levels.Information;

            // Events
            AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
            Dispatcher.UnhandledException += OnDispatcherUnhandledException;
        }

        public static bool IsInDebugMode
        {
            get
            {
#if DEBUG
                return true;
#else
                return false;
#endif
            }
        }

        public static bool IsInDesignMode
        {
            get
            {
                return DesignerProperties.GetIsInDesignMode(new DependencyObject());
            }
        }

        public static string Path { get; private set; }

        public static Version Version { get; private set; }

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
                Logger.Dispose();

                try
                {
                    SystemEvents.PowerModeChanged -= OnPowerModeChanged;
                }
                catch
                {
                }

                try
                {
                    if (_activateWaitHandle != null)
                    {
                        _activateWaitHandle.Unregister(null);
                        _activateWaitHandle = null;
                    }
                }
                catch
                {
                }

                if (_activateEvent != null)
                {
                    try
                    {
                        _activateEvent.Dispose();
                    }
                    catch
                    {
                    }

                    _activateEvent = null;
                }

                if (_mutex != null)
                {
                    try
                    {
                        _mutex.ReleaseMutex();
                    }
                    catch
                    {
                    }

                    try
                    {
                        _mutex.Dispose();
                    }
                    catch
                    {
                    }

                    _mutex = null;
                }

                try
                {
                    if (_notifyIcon != null)
                    {
                        _notifyIcon.Dispose();
                    }
                }
                catch
                {
                }
            }
        }

        private void Initialize()
        {
            // DI/IOC
            DependencyInjection.RegisterSingleton<IHotkeyService, HotkeyService>();
            DependencyInjection.RegisterSingleton<IMemoryService, MemoryService>();
            DependencyInjection.RegisterSingleton<INotificationService, NotificationService>();
            DependencyInjection.RegisterSingleton<IOperatingSystem, OperatingSystemService>();

            // App properties
            Path = Helper.GetExecutablePath();
            Version = Helper.GetVersion();

            // Check if app is already running (retry briefly in case a previous instance is exiting)
            bool createdNew;

            _mutex = new Mutex(true, Constants.App.Id, out createdNew);

            if (!createdNew)
            {
                try
                {
                    if (_mutex.WaitOne(500))
                    {
                        createdNew = true;
                    }
                }
                catch (AbandonedMutexException)
                {
                    createdNew = true;
                }
                catch
                {
                }
            }

            _isRunning = !createdNew;

            if (!_isRunning)
            {
                RegisterActivationListener();
            }

            // App Migration
            if (!_isRunning)
            {
                Migrator.Run();
            }

            // App priority
            SetPriority(Settings.RunOnPriority);
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            e.Handled = true;

            WriteCrashLog("DispatcherUnhandledException", e.Exception);
            Logger.Error(e.Exception);
        }

        /// <summary>Handles power mode changes (suspend/resume from hibernation).</summary>
        private static void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            try
            {
                switch (e.Mode)
                {
                    case PowerModes.Resume:
                        ThreadPool.QueueUserWorkItem(_ =>
                        {
                            try
                            {
                                var operatingSystemService = DependencyInjection.Resolve<IOperatingSystem>();

                                // XP/2003 need more stabilization time before reinitialization
                                Thread.Sleep(operatingSystemService.OperatingSystem.IsWindowsXpOrLess ? 10000 : 5000);

                                // Retry logic for handling transient failures during system resume
                                const int maxRetries = 3;
                                var retryCount = 0;
                                Exception lastException = null;

                                while (retryCount < maxRetries)
                                {
                                    try
                                    {
                                        var mainViewModel = DependencyInjection.Resolve<MainViewModel>();

                                        if (mainViewModel == null)
                                        {
                                            throw new InvalidOperationException("MainViewModel could not be resolved from the DI container");
                                        }

                                        mainViewModel.ReinitializeAfterHibernation();
                                        return;
                                    }
                                    catch (Exception ex)
                                    {
                                        lastException = ex;
                                        retryCount++;

                                        if (retryCount >= maxRetries)
                                        {
                                            var failureException = new InvalidOperationException(string.Format(CultureInfo.InvariantCulture, "Failed to reinitialize after hibernation after {0} attempts", maxRetries), lastException);
                                            Logger.Error(failureException.Message + ": " + failureException.GetMessage());
                                            throw;
                                        }

                                        // Wait before retrying
                                        Thread.Sleep(5000);
                                    }
                                }
                            }
                            catch (Exception threadEx)
                            {
                                Logger.Error("Critical error in power mode resume handling: " + threadEx.GetMessage());
                            }
                        });
                        break;
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Error handling power mode change: " + ex.GetMessage());
            }
        }

        private void OnProcessExit(object sender, EventArgs e)
        {
            Dispose();

            try
            {
                if (Updater.Process != null)
                {
                    Process.Start(Updater.Process);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Error starting update process." + ex);
            }
        }

        private void RegisterActivationListener()
        {
            try
            {
                bool eventCreated;
                _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Constants.App.ActivateEventName, out eventCreated);
                _activateWaitHandle = ThreadPool.RegisterWaitForSingleObject(
                    _activateEvent,
                    (state, timedOut) =>
                    {
                        if (timedOut)
                        {
                            return;
                        }

                        var dispatcher = Dispatcher;

                        if (dispatcher != null && !dispatcher.HasShutdownStarted && !dispatcher.HasShutdownFinished)
                        {
                            dispatcher.BeginInvoke((Action)(() =>
                            {
                                try
                                {
                                    if (MainWindow == null)
                                    {
                                        MainWindow = new MainWindow();
                                    }

                                    ShowAndActivateMainWindow();
                                }
                                catch (ArgumentException)
                                {
                                    try
                                    {
                                        MainWindow.Close();
                                    }
                                    finally
                                    {
                                        MainWindow = new MainWindow();
                                        ShowAndActivateMainWindow();
                                    }
                                }
                                catch (Exception ex)
                                {
                                    Logger.Error(ex);
                                }
                            }));
                        }
                    },
                    null,
                    Timeout.Infinite,
                    false);
            }
            catch (Exception ex)
            {
                Logger.Debug(ex);
            }
        }

        internal static bool SignalRunningInstance(string eventName = null)
        {
            try
            {
                using (var activateEvent = EventWaitHandle.OpenExisting(eventName ?? Constants.App.ActivateEventName))
                {
                    return activateEvent.Set();
                }
            }
            catch
            {
                return false;
            }
        }

        internal static void ShowMainWindowFromTray()
        {
            var app = Current as App;

            if (app == null || app.Dispatcher == null)
            {
                return;
            }

            app.Dispatcher.BeginInvoke((Action)(() =>
            {
                try
                {
                    if (app.MainWindow == null)
                    {
                        app.MainWindow = new MainWindow();
                    }

                    app.ShowAndActivateMainWindow();
                }
                catch (Exception ex)
                {
                    Logger.Error(ex);
                }
            }));
        }

        private void OnNotifyIconClick(object sender, MouseEventArgs e)
        {
            var shouldReleaseMemory = false;

            lock (_showHidelock)
            {
                switch (e.Button)
                {
                    // Show/Hide
                    case MouseButtons.Left:
                        if (MainWindow == null)
                        {
                            return;
                        }

                        if (MainWindow.OwnedWindows.Cast<View>().Any(window => window != null && window.IsDialog))
                        {
                            MainWindow.Activate();
                            MainWindow.SetCurrentValue(Window.TopmostProperty, true);
                            MainWindow.SetCurrentValue(Window.TopmostProperty, Settings.AlwaysOnTop);

                            return;
                        }

                        switch (MainWindow.Visibility)
                        {
                            case Visibility.Collapsed:
                            case Visibility.Hidden:
                                try
                                {
                                    ShowAndActivateMainWindow();
                                }
                                catch (ArgumentException)
                                {
                                    try
                                    {
                                        MainWindow.Close();
                                    }
                                    finally
                                    {
                                        MainWindow = new MainWindow();
                                        ShowAndActivateMainWindow();
                                    }
                                }
                                break;

                            case Visibility.Visible:
                                MainWindow.Hide();

                                MainWindow.ShowInTaskbar = false;
                                break;
                        }

                        shouldReleaseMemory = true;
                        break;

                    // Optimize
                    case MouseButtons.Middle:
                        if (!Settings.TrayIconOptimizeOnMiddleMouseClick)
                        {
                            return;
                        }

                        var mainViewModel = DependencyInjection.Resolve<MainViewModel>();

                        if (mainViewModel.OptimizeCommand.CanExecute(null))
                        {
                            mainViewModel.OptimizeCommand.Execute(null);
                        }

                        break;
                }
            }

            if (shouldReleaseMemory)
            {
                ReleaseMemory();
            }
        }

        internal static Enums.StartupType ParseStartupArguments(string[] args, Version currentVersion, out Enums.Memory.Areas memoryAreas, out List<string> notifications)
        {
            var startupType = Enums.StartupType.App;
            memoryAreas = Enums.Memory.Areas.None;
            notifications = new List<string>();

            if (args == null || args.Length == 0)
            {
                return startupType;
            }

            foreach (var rawArg in args)
            {
                if (string.IsNullOrWhiteSpace(rawArg))
                {
                    continue;
                }

                var argument = rawArg.Trim().Trim('"').Replace("-", "/").Replace("/", string.Empty).Trim();

                if (string.IsNullOrEmpty(argument))
                {
                    continue;
                }

                // Memory areas to optimize (reject arbitrary numeric values)
                if (!char.IsDigit(argument[0]))
                {
                    Enums.Memory.Areas area;

                    if (Enum.TryParse(argument, true, out area) && area != Enums.Memory.Areas.None)
                    {
                        memoryAreas |= area;
                        startupType = Enums.StartupType.Silent;
                    }
                }

                if (argument.Equals(Constants.App.CommandLineArgument.Install, StringComparison.OrdinalIgnoreCase))
                {
                    startupType = Enums.StartupType.Installation;
                }
                else if (argument.Equals(Constants.App.CommandLineArgument.Reset, StringComparison.OrdinalIgnoreCase))
                {
                    startupType = Enums.StartupType.Reset;
                }
                else if (argument.Equals(Constants.App.CommandLineArgument.Service, StringComparison.OrdinalIgnoreCase))
                {
                    startupType = Enums.StartupType.Service;
                }
                else if (argument.Equals(Constants.App.CommandLineArgument.Uninstall, StringComparison.OrdinalIgnoreCase))
                {
                    startupType = Enums.StartupType.Uninstallation;
                }
                else if (currentVersion != null && argument.Equals(currentVersion.ToString(), StringComparison.OrdinalIgnoreCase))
                {
                    notifications.Add(string.Format(Localizer.Culture, Localizer.String.UpdatedToVersion, string.Format(Localizer.Culture, Constants.App.VersionFormat, currentVersion.Major, currentVersion.Minor, currentVersion.Build)));
                }
            }

            if ((memoryAreas & Enums.Memory.Areas.StandbyList) != 0 && (memoryAreas & Enums.Memory.Areas.StandbyListLowPriority) != 0)
            {
                memoryAreas &= ~Enums.Memory.Areas.StandbyListLowPriority;
            }

            return startupType;
        }

        protected override void OnStartup(StartupEventArgs startupEvent)
        {
            var startupType = Enums.StartupType.App;

            try
            {
                Initialize();

                var commandLineArguments = startupEvent != null ? startupEvent.Args.Select(arg => arg.Replace("-", "/").Trim()).ToArray() : null;
                Enums.Memory.Areas memoryAreas;
                List<string> parsedNotifications;

                startupType = ParseStartupArguments(commandLineArguments, Version, out memoryAreas, out parsedNotifications);

                if (parsedNotifications.Count > 0)
                {
                    _notifications.AddRange(parsedNotifications);
                }

                switch (startupType)
                {
                    case Enums.StartupType.App:
                        if (_isRunning)
                        {
                            try
                            {
                                var signaled = SignalRunningInstance();

                                if (!signaled)
                                {
                                    // Fallback to FindWindow if the running instance is an older build without the activation event
                                    var appHandle = NativeMethods.FindWindow(null, Constants.App.Title);

                                    if (appHandle == IntPtr.Zero && Version != null)
                                    {
                                        var versionedTitle = string.Format(Localizer.Culture, "{0} {1}", Constants.App.Title, string.Format(Localizer.Culture, Constants.App.VersionFormat, Version.Major, Version.Minor, Version.Build));
                                        appHandle = NativeMethods.FindWindow(null, versionedTitle);
                                    }

                                    if (appHandle != IntPtr.Zero)
                                    {
                                        int appId;

                                        if (NativeMethods.GetWindowThreadProcessId(appHandle, out appId) != Constants.Win.SystemErrorCode.ErrorSuccess)
                                        {
                                            NativeMethods.AllowSetForegroundWindow(appId);
                                        }

                                        NativeMethods.ShowWindowAsync(appHandle, Constants.Win.ShowWindow.Restore);
                                        NativeMethods.SetForegroundWindow(appHandle);
                                    }
                                    else
                                    {
                                        Logger.Warning("Another instance is already running, but its window could not be activated.");
                                    }
                                }
                            }
                            finally
                            {
                                Shutdown(true);
                            }
                        }

                        if (commandLineArguments != null)
                        {
                            // Update to the latest version
                            Updater.Update(commandLineArguments);
                        }

                        NativeMethods.AllowSetForegroundWindow(Process.GetCurrentProcess().Id);

                        // App startup shortcut
                        Helper.StartMenuShortcut(Settings.CreateStartMenuShortcut);

                        // Theme
                        Themer.Theme = Enums.Theme.Dark;

                        // Notification Areas
                        _notifyIcon = new NotifyIcon();
                        _notifyIcon.MouseUp += OnNotifyIconClick;

                        // DI/IOC
                        DependencyInjection.RegisterInstance(_notifyIcon);

                        var mainWindow = new MainWindow();

                        if (Settings.StartMinimized)
                        {
                            // Ensure Win32 HWND exists even when starting hidden in the tray
                            new WindowInteropHelper(mainWindow).EnsureHandle();
                        }
                        else
                        {
                            ShowAndActivateMainWindow();
                        }

                        // Subscribe to power events
                        SystemEvents.PowerModeChanged += OnPowerModeChanged;

                        // Process notifications
                        foreach (var notification in _notifications)
                        {
                            Logger.Information(notification);
                            DependencyInjection.Resolve<INotificationService>().Notify(notification);
                        }

                        RunOnStartup(Settings.RunOnStartup);
                        ReleaseMemory();
                        break;

                    case Enums.StartupType.Installation:
                        WinServiceInstaller.Install();

                        Shutdown();
                        break;

                    case Enums.StartupType.Reset:
                        try
                        {
                            Logger.EnableConsoleOutput();

                            // Kill all other running instances of the application to prevent conflicts and infinite loops
                            var currentProcess = Process.GetCurrentProcess();
                            var processes = Process.GetProcessesByName(currentProcess.ProcessName).Where(p => p.Id != currentProcess.Id);

                            foreach (var process in processes)
                            {
                                try
                                {
                                    process.Kill();
                                    process.WaitForExit(5000); // Wait up to 5 seconds for process to exit
                                }
                                catch
                                {
                                    // ignorded
                                }
                            }

                            Settings.Reset(keepLanguage: true); // Reset settings to defaults while preserving language preference
                            Settings.AutoUpdate = false;        // Disable auto-update to prevent potential update-related issues

                            Settings.Save();

                            Logger.Information(Localizer.String.ResetCommand);
                        }
                        catch (Exception ex)
                        {
                            Logger.Error(string.Format(Localizer.Culture, Localizer.String.ErrorResetCommand, ex.GetMessage()));
                        }
                        finally
                        {
                            Shutdown(true);
                        }

                        break;

                    case Enums.StartupType.Service:
                        using (var service = new WinService())
                        {
                            if (IsInDebugMode)
                            {
                                service.OnDebug(null);
                            }
                            else
                            {
                                ServiceBase.Run(service);
                            }
                        }

                        Shutdown();
                        break;

                    case Enums.StartupType.Silent:
                        DependencyInjection.Resolve<IMemoryService>().Optimize(Enums.Memory.Optimization.Reason.Manual, memoryAreas);

                        Shutdown();
                        break;

                    case Enums.StartupType.Uninstallation:
                        WinServiceInstaller.Uninstall();

                        Shutdown();
                        break;
                }
            }
            catch (Exception e)
            {
                WriteCrashLog("OnStartup", e);
                Logger.Error(e);

                if (startupType == Enums.StartupType.App)
                {
                    ShowDialog(e);
                }

                Shutdown(true);
            }
        }

        private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            var exception = e.ExceptionObject as Exception;

            WriteCrashLog("UnhandledException", exception != null ? (object)exception : e.ExceptionObject);

            if (exception != null)
            {
                Logger.Error(exception);
            }
            else if (e.ExceptionObject != null)
            {
                Logger.Error(e.ExceptionObject.ToString());
            }
        }

        internal static void WriteCrashLog(string source, object error)
        {
            try
            {
                var logPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "WinMemoryCleaner-crash.log");
                var entry = string.Format(
                    CultureInfo.InvariantCulture,
                    "[{0:yyyy-MM-dd HH:mm:ss.fff}] [{1}] [v{2}] [OS {3}]{4}{5}{4}{4}",
                    DateTime.UtcNow,
                    source ?? "Unknown",
                    Version != null ? Version.ToString() : "unknown",
                    Environment.OSVersion.VersionString,
                    Environment.NewLine,
                    error != null ? error.ToString() : "null");

                File.AppendAllText(logPath, entry, Encoding.UTF8);
            }
            catch
            {
            }
        }

        public static void ReleaseMemory()
        {
            ReleaseMemory(
                ReleaseMemoryMode.Combined,
                () => GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized),
                () =>
                {
                    using (var process = Process.GetCurrentProcess())
                    {
                        NativeMethods.EmptyWorkingSet(process.Handle);
                    }
                });
        }

        internal static void ReleaseMemory(ReleaseMemoryMode mode, Action collectGarbage, Action trimWorkingSet)
        {
            if (mode == ReleaseMemoryMode.GCOnly || mode == ReleaseMemoryMode.Combined)
            {
                try
                {
                    if (collectGarbage != null)
                    {
                        collectGarbage();
                    }
                }
                catch
                {
                }
            }

            if (mode == ReleaseMemoryMode.TrimOnly || mode == ReleaseMemoryMode.Combined)
            {
                try
                {
                    if (trimWorkingSet != null)
                    {
                        trimWorkingSet();
                    }
                }
                catch
                {
                }
            }
        }

        public static void RunOnStartup(bool enable)
        {
            try
            {
                var operatingSystemService = DependencyInjection.Resolve<IOperatingSystem>();

                if (enable)
                {
                    var isTaskCreated = false;

                    string tempXmlFile = null;

                    try
                    {
                        string userSid;

                        using (var identity = WindowsIdentity.GetCurrent())
                        {
                            userSid = identity != null && identity.User != null ? identity.User.Value : string.Empty;
                        }

                        var taskXml = string.Format
                        (
                            CultureInfo.InvariantCulture,
                            @"<?xml version=""1.0"" encoding=""UTF-16""?>
                            <Task version=""1.2""
	                            xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
	                            <RegistrationInfo>
		                            <Author>{3}</Author>
		                            <Description>Runs {0} at logon.</Description>
		                            <Date>{4}</Date>
	                            </RegistrationInfo>
	                            <Triggers>
		                            <LogonTrigger>
			                            <Enabled>true</Enabled>
		                            </LogonTrigger>
	                            </Triggers>
	                            <Principals>
		                            <Principal id=""Author"">
			                            <UserId>{2}</UserId>
			                            <LogonType>InteractiveToken</LogonType>
			                            <RunLevel>HighestAvailable</RunLevel>
		                            </Principal>
	                            </Principals>
	                            <Settings>
		                            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
		                            <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
		                            <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
		                            <AllowHardTerminate>true</AllowHardTerminate>
		                            <StartWhenAvailable>true</StartWhenAvailable>
		                            <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
		                            <IdleSettings>
			                            <WaitTimeout>PT10M</WaitTimeout>
			                            <StopOnIdleEnd>false</StopOnIdleEnd>
			                            <RestartOnIdle>false</RestartOnIdle>
		                            </IdleSettings>
		                            <AllowStartOnDemand>true</AllowStartOnDemand>
		                            <Enabled>true</Enabled>
		                            <Hidden>false</Hidden>
		                            <RunOnlyIfIdle>false</RunOnlyIfIdle>
		                            <WakeToRun>false</WakeToRun>
		                            <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
		                            <Priority>7</Priority>
	                            </Settings>
	                            <Actions Context=""Author"">
		                            <Exec>
			                            <Command>""{1}""</Command>
		                            </Exec>
	                            </Actions>
                            </Task>",
                            SecurityElement.Escape(Constants.App.Title),
                            SecurityElement.Escape(Path),
                            userSid,
                            SecurityElement.Escape(string.Format(CultureInfo.InvariantCulture, "WMC {0} ({1})", string.Format(Localizer.Culture, Constants.App.VersionFormat, Version.Major, Version.Minor, Version.Build), Environment.UserName)),
                            DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)
                        );

                        tempXmlFile = System.IO.Path.GetTempFileName();

                        File.WriteAllText(tempXmlFile, taskXml, Encoding.Unicode);

                        var createResult = operatingSystemService.Run(new ProcessStartInfo("schtasks")
                        {
                            Arguments = string.Format(CultureInfo.InvariantCulture, @"/CREATE /F /TN ""{0}"" /XML ""{1}""", Constants.App.Title, tempXmlFile),
                            CreateNoWindow = true,
                            UseShellExecute = false,
                            WindowStyle = ProcessWindowStyle.Hidden,
                            RedirectStandardError = true
                        });

                        if (createResult.ExitCode == Constants.Win.SystemErrorCode.ErrorSuccess)
                        {
                            isTaskCreated = true;
                        }
                        else
                        {
                            Logger.Error(string.Format(Localizer.Culture, "XML task creation failed (will attempt fallback). Error: {0}", createResult.Error));
                        }
                    }
                    catch (Exception ex)
                    {
                        Logger.Error(string.Format(Localizer.Culture, "An exception occurred during XML task creation (will attempt fallback): {0}", ex.GetMessage()));
                    }
                    finally
                    {
                        if (!string.IsNullOrWhiteSpace(tempXmlFile))
                        {
                            Helper.DeleteFile(tempXmlFile);
                        }
                    }

                    if (!isTaskCreated)
                    {
                        Logger.Information("Attempting basic fallback method to create startup task.");

                        var fallbackResult = operatingSystemService.Run(new ProcessStartInfo("schtasks")
                        {
                            Arguments = string.Format(CultureInfo.InvariantCulture, @"/CREATE /F /SC ONLOGON /TN ""{0}"" /TR ""{1}"" /RU ""{2}""", Constants.App.Title, Path, Environment.UserName),
                            CreateNoWindow = true,
                            UseShellExecute = false,
                            WindowStyle = ProcessWindowStyle.Hidden,
                            RedirectStandardError = true
                        });

                        if (fallbackResult.ExitCode != Constants.Win.SystemErrorCode.ErrorSuccess)
                        {
                            Logger.Error(string.Format(Localizer.Culture, "Fallback task creation also failed for '{0}'. Error: {1}", Constants.App.Title, fallbackResult.Error));
                        }
                    }
                }
                else
                {
                    operatingSystemService.Run(new ProcessStartInfo("schtasks")
                    {
                        Arguments = string.Format(CultureInfo.InvariantCulture, @"/DELETE /F /TN ""{0}""", Constants.App.Title),
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        WindowStyle = ProcessWindowStyle.Hidden
                    });
                }
            }
            catch (Exception e)
            {
                Logger.Error(string.Format(Localizer.Culture, "An error occurred while managing the scheduled task for app startup. Error: {0}", e.GetMessage()));
            }
        }

        public static void SetPriority(Enums.Priority priority)
        {
            bool priorityBoostEnabled;
            ProcessPriorityClass processPriorityClass;
            ThreadPriority threadPriority;
            ThreadPriorityLevel threadPriorityLevel;

            switch (priority)
            {
                case Enums.Priority.Low:
                    priorityBoostEnabled = false;
                    processPriorityClass = ProcessPriorityClass.Idle;
                    threadPriority = ThreadPriority.Lowest;
                    threadPriorityLevel = ThreadPriorityLevel.Idle;
                    break;

                case Enums.Priority.Normal:
                    priorityBoostEnabled = true;
                    processPriorityClass = ProcessPriorityClass.Normal;
                    threadPriority = ThreadPriority.Normal;
                    threadPriorityLevel = ThreadPriorityLevel.Normal;
                    break;

                case Enums.Priority.High:
                    priorityBoostEnabled = true;
                    processPriorityClass = ProcessPriorityClass.High;
                    threadPriority = ThreadPriority.Highest;
                    threadPriorityLevel = ThreadPriorityLevel.Highest;
                    break;

                default:
                    throw new NotImplementedException();
            }

            try
            {
                Thread.CurrentThread.Priority = threadPriority;
            }
            catch
            {
            }

            try
            {
                using (var process = Process.GetCurrentProcess())
                {
                    try
                    {
                        process.PriorityBoostEnabled = priorityBoostEnabled;
                    }
                    catch
                    {
                    }

                    try
                    {
                        process.PriorityClass = processPriorityClass;
                    }
                    catch
                    {
                    }

                    foreach (ProcessThread thread in process.Threads)
                    {
                        using (thread)
                        {
                            try
                            {
                                thread.PriorityBoostEnabled = priorityBoostEnabled;
                            }
                            catch
                            {
                            }

                            try
                            {
                                thread.PriorityLevel = threadPriorityLevel;
                            }
                            catch
                            {
                            }
                        }
                    }
                }
            }
            catch
            {
            }
        }

        /// <summary>Helper to Show, Activate, and Set Focus on the Main Window. Extracts complex UI logic to avoid duplication in the try-catch recovery block.</summary>
        private void ShowAndActivateMainWindow()
        {
            MainWindow.WindowState = WindowState.Normal;

            MainWindow.Show();
            MainWindow.Activate();
            MainWindow.Focus();

            MainWindow.SetCurrentValue(Window.TopmostProperty, true);
            MainWindow.SetCurrentValue(Window.TopmostProperty, Settings.AlwaysOnTop);

            MainWindow.ShowInTaskbar = true;
        }

        private void ShowDialog(Exception exception, string message = null)
        {
            ShowDialog(message ?? exception.GetMessage(), MessageBoxButton.OK, MessageBoxImage.Error);
        }

        private void ShowDialog(string message, MessageBoxButton button = MessageBoxButton.OK, MessageBoxImage icon = MessageBoxImage.None, MessageBoxResult defaultResult = MessageBoxResult.OK, System.Windows.MessageBoxOptions options = System.Windows.MessageBoxOptions.None)
        {
            try
            {
                System.Windows.MessageBox.Show(message, Constants.App.Title, button, icon, defaultResult, options);
            }
            catch
            {
            }
        }

        /// <summary>Initiates the termination of the application lifecycle. Attempts a graceful shutdown via the current application instance first; if that fails or is bypassed, enforces an immediate process exit.</summary>
        public static void Shutdown(bool force = false)
        {
            if (!force && Current != null)
            {
                try
                {
                    Current.Shutdown();
                    return;
                }
                catch
                {
                }
            }

            Environment.Exit(Constants.Win.SystemErrorCode.ErrorSuccess);
        }
    }
}
