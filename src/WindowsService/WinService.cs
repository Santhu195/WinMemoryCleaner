// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/IgorMundstein/WinMemoryCleaner

using System;
using System.ServiceProcess;
using System.Threading;
using System.Timers;

namespace WinMemoryCleaner
{
    public class WinService : ServiceBase
    {
        private readonly Computer _computer;
        private int _isOptimizing;
        private readonly IMemoryService _memoryService;
        private DateTimeOffset _lastAutoOptimizationByInterval = DateTimeOffset.Now;
        private DateTimeOffset _lastAutoOptimizationByMemoryUsage = DateTimeOffset.Now;
        private DateTimeOffset _lastAutoOptimizationByStandby = DateTimeOffset.Now;
        private readonly System.Timers.Timer _timer = new System.Timers.Timer(60000);

        public WinService()
        {
            // Resources
            _computer = new Computer();

            // Services
            _memoryService = DependencyInjection.Resolve<IMemoryService>();

            // Service settings
            CanPauseAndContinue = false;
            ServiceName = Constants.App.Name;

            // Timer settings
            _timer.AutoReset = true;
            _timer.Elapsed += OnTimer;
        }

        /// <summary>Gets a value indicating whether the service is installed.</summary>
        public static bool IsInstalled
        {
            get
            {
                var services = ServiceController.GetServices();
                var isInstalled = false;

                foreach (var service in services)
                {
                    if (service == null)
                    {
                        continue;
                    }

                    using (service)
                    {
                        if (!isInstalled && string.Equals(service.ServiceName, Constants.App.Name, StringComparison.OrdinalIgnoreCase))
                        {
                            isInstalled = true;
                        }
                    }
                }

                return isInstalled;
            }
        }

        public static Enums.ServiceStatus Status
        {
            get
            {
                try
                {
                    var services = ServiceController.GetServices();
                    var status = Enums.ServiceStatus.NotInstalled;

                    foreach (var service in services)
                    {
                        if (service == null)
                        {
                            continue;
                        }

                        using (service)
                        {
                            if (status == Enums.ServiceStatus.NotInstalled && string.Equals(service.ServiceName, Constants.App.Name, StringComparison.OrdinalIgnoreCase))
                            {
                                service.Refresh();
                                status = (Enums.ServiceStatus)service.Status;
                            }
                        }
                    }

                    return status;
                }
                catch
                {
                    return Enums.ServiceStatus.NotInstalled;
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Elapsed -= OnTimer;
                _timer.Dispose();
            }

            base.Dispose(disposing);
        }

        public void OnDebug(string[] args)
        {
            OnStart(args);
            OnTimer(null, null);

            System.Threading.Thread.Sleep(System.Threading.Timeout.Infinite);
        }

        /// <summary>Method specifies what code to execute each time a service is started. Here it configures parameters for the timer</summary>
        protected override void OnStart(string[] args)
        {
            _timer.Start();
        }

        /// <summary>Method specifies what code to execute each time a service is stopped. Here it configures parameters for the timer</summary>
        protected override void OnStop()
        {
            _timer.Stop();
        }

        /// <summary>Method specifies what code to execute each time a timer's interval is up</summary>
        private void OnTimer(object sender, ElapsedEventArgs e)
        {
            if (Interlocked.CompareExchange(ref _isOptimizing, 1, 0) != 0)
            {
                return;
            }

            try
            {
                // App priority
                App.SetPriority(Settings.RunOnPriority);

                // Update memory info
                _computer.Memory = _memoryService.Memory;

                var isFullScreen = _memoryService.IsFullScreenAppRunning();

                if (AutoOptimizationPolicy.IsFullScreenPaused(isFullScreen, Settings.PauseInFullscreen))
                {
                    return;
                }

                var reason = AutoOptimizationPolicy.GetReason(
                    DateTimeOffset.Now,
                    _lastAutoOptimizationByInterval,
                    _lastAutoOptimizationByMemoryUsage,
                    Settings.AutoOptimizationInterval,
                    Settings.AutoOptimizationMemoryUsage,
                    _computer.Memory.Physical.Free.Percentage);

                if (reason.HasValue)
                {
                    _memoryService.Optimize(reason.Value, Settings.MemoryAreas);

                    if (reason.Value == Enums.Memory.Optimization.Reason.Schedule)
                    {
                        _lastAutoOptimizationByInterval = DateTimeOffset.Now;
                    }
                    else
                    {
                        _lastAutoOptimizationByMemoryUsage = DateTimeOffset.Now;
                    }

                    return;
                }

                if (_computer.Memory.ListStats != null &&
                    AutoOptimizationPolicy.ShouldOptimizeStandbyList(
                        DateTimeOffset.Now,
                        _lastAutoOptimizationByStandby,
                        Settings.AutoStandbyListThresholdMb,
                        Settings.AutoStandbyFreeMemoryThresholdMb,
                        _computer.Memory.ListStats.StandbyListBytes,
                        _computer.Memory.Physical.Free.Bytes,
                        isFullScreen,
                        Settings.PauseInFullscreen))
                {
                    _memoryService.Optimize(Enums.Memory.Optimization.Reason.LowMemory, Enums.Memory.Areas.StandbyList);
                    _lastAutoOptimizationByStandby = DateTimeOffset.Now;
                    return;
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
            }
            finally
            {
                Interlocked.Exchange(ref _isOptimizing, 0);
            }
        }
    }
}
