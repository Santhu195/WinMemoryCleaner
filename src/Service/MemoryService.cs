// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/IgorMundstein/WinMemoryCleaner

using Microsoft.Win32.SafeHandles;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace WinMemoryCleaner
{
    public class MemoryService : IMemoryService
    {
        private readonly IOperatingSystem _operatingSystemService;
        private Memory _memory = new Memory(new Structs.Win.MemoryStatusEx());

        public MemoryService(IOperatingSystem operatingSystemService)
        {
            if (operatingSystemService == null)
            {
                throw new ArgumentNullException("operatingSystemService");
            }

            _operatingSystemService = operatingSystemService;
        }

        public Memory Memory
        {
            get
            {
                try
                {
                    var memoryStatusEx = new Structs.Win.MemoryStatusEx();
                    int lastError;

                    if (!GetGlobalMemoryStatus(memoryStatusEx, out lastError))
                    {
                        Logger.Error(new Win32Exception(lastError));
                    }
                    else
                    {
                        _memory = new Memory(memoryStatusEx);
                        PopulateMemoryListStats(_memory);
                    }
                }
                catch (Exception e)
                {
                    Logger.Error(e);
                }

                return _memory;
            }
        }

        public event Action<byte, string> OnOptimizeProgressUpdate;

        protected virtual bool GetGlobalMemoryStatus(Structs.Win.MemoryStatusEx memoryStatusEx, out int lastError)
        {
            if (memoryStatusEx == null)
            {
                throw new ArgumentNullException("memoryStatusEx");
            }

            var ok = NativeMethods.GlobalMemoryStatusEx(memoryStatusEx);
            lastError = ok ? Constants.Win.SystemErrorCode.ErrorSuccess : Marshal.GetLastWin32Error();
            return ok;
        }

        protected virtual int QuerySystemMemoryListInformation(out long modifiedNoWritePages)
        {
            Structs.Win.SystemMemoryListInformation info;
            var result = QuerySystemMemoryListInformationDetails(out info);
            modifiedNoWritePages = result == Constants.Win.SystemErrorCode.ErrorSuccess
                ? info.ModifiedNoWritePageCount.ToInt64()
                : 0;
            return result;
        }

        private static int QuerySystemMemoryListInformationDetails(out Structs.Win.SystemMemoryListInformation info)
        {
            info = default(Structs.Win.SystemMemoryListInformation);
            var bufferSize = Marshal.SizeOf(typeof(Structs.Win.SystemMemoryListInformation));
            var buffer = Marshal.AllocHGlobal(bufferSize);

            try
            {
                var returnLength = 0;
                var result = NativeMethods.NtQuerySystemInformation(Constants.Win.SystemInformationClass.SystemMemoryListInformation, buffer, (uint)bufferSize, out returnLength);

                if (result == Constants.Win.SystemErrorCode.ErrorSuccess)
                {
                    info = (Structs.Win.SystemMemoryListInformation)Marshal.PtrToStructure(buffer, typeof(Structs.Win.SystemMemoryListInformation));
                }

                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static void PopulateMemoryListStats(Memory memory)
        {
            if (memory == null)
            {
                return;
            }

            var stats = new MemoryListStats();
            long pageSize = Environment.SystemPageSize;

            try
            {
                Structs.Win.SystemMemoryListInformation info;

                if (QuerySystemMemoryListInformationDetails(out info) == Constants.Win.SystemErrorCode.ErrorSuccess)
                {
                    stats.ZeroedBytes = info.ZeroPageCount.ToInt64() * pageSize;
                    stats.FreePageBytes = info.FreePageCount.ToInt64() * pageSize;
                    stats.ModifiedBytes = info.ModifiedPageCount.ToInt64() * pageSize;
                    stats.ModifiedNoWriteBytes = info.ModifiedNoWritePageCount.ToInt64() * pageSize;

                    if (info.PageCountByPriority != null && info.PageCountByPriority.Length > 0)
                    {
                        stats.StandbyLowPriorityBytes = info.PageCountByPriority[0].ToInt64() * pageSize;

                        long totalStandbyPages = 0;

                        for (var i = 0; i < info.PageCountByPriority.Length; i++)
                        {
                            totalStandbyPages += info.PageCountByPriority[i].ToInt64();
                        }

                        stats.StandbyListBytes = totalStandbyPages * pageSize;
                    }
                }
            }
            catch
            {
            }

            try
            {
                Structs.Win.PerformanceInformation perfInfo;
                perfInfo.Cb = Marshal.SizeOf(typeof(Structs.Win.PerformanceInformation));

                if (NativeMethods.GetPerformanceInfo(out perfInfo, (uint)perfInfo.Cb))
                {
                    var perfPageSize = perfInfo.PageSize.ToInt64();

                    if (perfPageSize <= 0)
                    {
                        perfPageSize = pageSize;
                    }

                    stats.CommitTotalBytes = perfInfo.CommitTotal.ToInt64() * perfPageSize;
                    stats.CommitLimitBytes = perfInfo.CommitLimit.ToInt64() * perfPageSize;
                    stats.KernelPagedBytes = perfInfo.KernelPaged.ToInt64() * perfPageSize;
                    stats.KernelNonPagedBytes = perfInfo.KernelNonpaged.ToInt64() * perfPageSize;
                }
            }
            catch
            {
            }

            memory.ListStats = stats;
        }

        protected virtual int QueryUserNotificationState()
        {
            int state;
            var hr = NativeMethods.SHQueryUserNotificationState(out state);
            return hr == 0 ? state : 0;
        }

        public bool IsFullScreenAppRunning()
        {
            try
            {
                var state = QueryUserNotificationState();

                return state == Constants.Win.QueryUserNotificationState.RunningD3DFullScreen
                    || state == Constants.Win.QueryUserNotificationState.PresentationMode
                    || state == Constants.Win.QueryUserNotificationState.Busy;
            }
            catch
            {
                return false;
            }
        }

        protected virtual int GetForegroundProcessId()
        {
            try
            {
                var hWnd = NativeMethods.GetForegroundWindow();

                if (hWnd == IntPtr.Zero)
                {
                    return 0;
                }

                int processId;
                NativeMethods.GetWindowThreadProcessId(hWnd, out processId);
                return processId;
            }
            catch
            {
                return 0;
            }
        }

        public bool TrimProcessWorkingSet(int processId)
        {
            if (processId <= 0)
            {
                return false;
            }

            try
            {
                using (var process = Process.GetProcessById(processId))
                {
                    int lastError;
                    return EmptyProcessWorkingSet(process.Handle, out lastError);
                }
            }
            catch
            {
                return false;
            }
        }

        protected virtual int SetSystemInformation(int informationClass, IntPtr infoPtr, int infoLength)
        {
            return NativeMethods.NtSetSystemInformation(informationClass, infoPtr, (uint)infoLength);
        }

        protected virtual int ConvertNtStatusToDosError(int ntStatus)
        {
            return NativeMethods.RtlNtStatusToDosError(ntStatus);
        }

        protected virtual bool SetSystemFileCacheSize(IntPtr minSize, IntPtr maxSize, int flags, out int lastError)
        {
            var ok = NativeMethods.SetSystemFileCacheSize(minSize, maxSize, flags);
            lastError = ok ? Constants.Win.SystemErrorCode.ErrorSuccess : Marshal.GetLastWin32Error();
            return ok;
        }

        protected virtual bool EmptyProcessWorkingSet(IntPtr processHandle, out int lastError)
        {
            var ok = NativeMethods.EmptyWorkingSet(processHandle);
            lastError = ok ? Constants.Win.SystemErrorCode.ErrorSuccess : Marshal.GetLastWin32Error();
            return ok;
        }

        protected virtual string[] GetFixedDriveNames()
        {
            return DriveInfo.GetDrives()
                .Where(drive => drive != null && drive.DriveType == DriveType.Fixed && !string.IsNullOrWhiteSpace(drive.Name))
                .Select(drive => drive.Name)
                .ToArray();
        }

        protected virtual SafeFileHandle OpenDriveHandle(string driveLetter)
        {
            return OpenVolumeHandle(driveLetter);
        }

        protected virtual bool SendDriveControl(SafeFileHandle handle, int ioControlCode, IntPtr inBuffer, int inBufferSize, out int bytesReturned, out int lastError)
        {
            var ok = NativeMethods.DeviceIoControl(handle, ioControlCode, inBuffer, inBufferSize, IntPtr.Zero, 0, out bytesReturned, IntPtr.Zero);
            lastError = ok ? Constants.Win.SystemErrorCode.ErrorSuccess : Marshal.GetLastWin32Error();
            return ok;
        }

        protected virtual bool FlushDriveBuffers(SafeFileHandle handle, out int lastError)
        {
            var ok = NativeMethods.FlushFileBuffers(handle);
            lastError = ok ? Constants.Win.SystemErrorCode.ErrorSuccess : Marshal.GetLastWin32Error();
            return ok;
        }

        protected virtual void ReleaseAppMemory()
        {
            App.ReleaseMemory();
        }

        internal bool HasCompressedMemory()
        {
            try
            {
                long pages;
                var result = QuerySystemMemoryListInformation(out pages);

                if (result == Constants.Win.SystemErrorCode.ErrorSuccess)
                {
                    // > 100 MB (Performance check)
                    return pages * Environment.SystemPageSize > 104857600;
                }

                return true;
            }
            catch
            {
                return true;
            }
        }

        internal static SafeFileHandle OpenVolumeHandle(string driveLetter)
        {
            if (string.IsNullOrWhiteSpace(driveLetter))
            {
                return null;
            }

            return NativeMethods.CreateFile
            (
                @"\\.\" + driveLetter.TrimEnd(':', '\\') + ":",
                FileAccess.ReadWrite,
                FileShare.Read | FileShare.Write,
                IntPtr.Zero,
                FileMode.Open,
                (int)FileAttributes.Normal | Constants.Win.File.FlagsNoBuffering,
                IntPtr.Zero
            );
        }

        internal static bool EvaluatePrivilegeResult(bool adjustSucceeded, int lastError)
        {
            return adjustSucceeded && lastError == Constants.Win.SystemErrorCode.ErrorSuccess;
        }

        protected virtual bool SetIncreasePrivilege(string privilegeName)
        {
            var result = false;
            var lastError = Constants.Win.SystemErrorCode.ErrorSuccess;

            using (var current = WindowsIdentity.GetCurrent(TokenAccessLevels.Query | TokenAccessLevels.AdjustPrivileges))
            {
                Structs.Win.TokenPrivileges newState;
                newState.Count = 1;
                newState.Luid = 0L;
                newState.Attr = Constants.Win.PrivilegeAttribute.Enabled;

                if (NativeMethods.LookupPrivilegeValue(null, privilegeName, ref newState.Luid))
                {
                    var adjusted = NativeMethods.AdjustTokenPrivileges(current.Token, false, ref newState, 0, IntPtr.Zero, IntPtr.Zero);
                    lastError = Marshal.GetLastWin32Error();
                    result = EvaluatePrivilegeResult(adjusted, lastError);
                }
                else
                {
                    lastError = Marshal.GetLastWin32Error();
                }

                if (!result)
                {
                    Logger.Error(new Win32Exception(lastError));
                }
            }

            return result;
        }

        public void Optimize(Enums.Memory.Optimization.Reason reason, Enums.Memory.Areas areas)
        {
            if (areas == Enums.Memory.Areas.None)
            {
                return;
            }

            var optimizationReason = reason.GetString();
            var stopwatch = new Stopwatch();
            var totalStopwatch = Stopwatch.StartNew();
            var optimizationTiming = new OptimizationTiming(() => totalStopwatch.Elapsed);
            var value = (byte)0;

            var error = new LogOptimizationData { Reason = optimizationReason };
            var info = new LogOptimizationData { Reason = optimizationReason };

            if ((areas & Enums.Memory.Areas.WorkingSet) != 0)
            {
                try
                {
                    if (OnOptimizeProgressUpdate != null)
                    {
                        value++;
                        OnOptimizeProgressUpdate(value, Localizer.String.WorkingSet);
                    }

                    stopwatch.Restart();

                    OptimizeWorkingSet();

                    info.MemoryAreas.Add(new LogOptimizationDataMemoryArea
                    {
                        Name = Localizer.String.WorkingSet,
                        Duration = string.Format(Localizer.Culture, "{0:0.0} {1}", stopwatch.Elapsed.TotalSeconds, Localizer.String.Seconds.ToLower(Localizer.Culture))
                    });
                }
                catch (Exception e)
                {
                    error.MemoryAreas.Add(new LogOptimizationDataMemoryArea
                    {
                        Name = Localizer.String.WorkingSet,
                        Duration = string.Format(Localizer.Culture, "{0:0.0} {1}", stopwatch.Elapsed.TotalSeconds, Localizer.String.Seconds.ToLower(Localizer.Culture)),
                        Error = e.GetMessage()
                    });
                }
            }

            if ((areas & Enums.Memory.Areas.SystemFileCache) != 0)
            {
                try
                {
                    if (OnOptimizeProgressUpdate != null)
                    {
                        value++;
                        OnOptimizeProgressUpdate(value, Localizer.String.SystemFileCache);
                    }

                    stopwatch.Restart();

                    OptimizeSystemFileCache();

                    info.MemoryAreas.Add(new LogOptimizationDataMemoryArea
                    {
                        Name = Localizer.String.SystemFileCache,
                        Duration = string.Format(Localizer.Culture, "{0:0.0} {1}", stopwatch.Elapsed.TotalSeconds, Localizer.String.Seconds.ToLower(Localizer.Culture))
                    });
                }
                catch (Exception e)
                {
                    error.MemoryAreas.Add(new LogOptimizationDataMemoryArea
                    {
                        Name = Localizer.String.SystemFileCache,
                        Duration = string.Format(Localizer.Culture, "{0:0.0} {1}", stopwatch.Elapsed.TotalSeconds, Localizer.String.Seconds.ToLower(Localizer.Culture)),
                        Error = e.GetMessage()
                    });
                }
            }

            if ((areas & Enums.Memory.Areas.ModifiedPageList) != 0)
            {
                try
                {
                    if (OnOptimizeProgressUpdate != null)
                    {
                        value++;
                        OnOptimizeProgressUpdate(value, Localizer.String.ModifiedPageList);
                    }

                    stopwatch.Restart();

                    OptimizeModifiedPageList();

                    info.MemoryAreas.Add(new LogOptimizationDataMemoryArea
                    {
                        Name = Localizer.String.ModifiedPageList,
                        Duration = string.Format(Localizer.Culture, "{0:0.0} {1}", stopwatch.Elapsed.TotalSeconds, Localizer.String.Seconds.ToLower(Localizer.Culture))
                    });
                }
                catch (Exception e)
                {
                    error.MemoryAreas.Add(new LogOptimizationDataMemoryArea
                    {
                        Name = Localizer.String.ModifiedPageList,
                        Duration = string.Format(Localizer.Culture, "{0:0.0} {1}", stopwatch.Elapsed.TotalSeconds, Localizer.String.Seconds.ToLower(Localizer.Culture)),
                        Error = e.GetMessage()
                    });
                }
            }

            if ((areas & (Enums.Memory.Areas.StandbyList | Enums.Memory.Areas.StandbyListLowPriority)) != 0)
            {
                var lowPriority = (areas & Enums.Memory.Areas.StandbyList) == 0;
                var standbyList = lowPriority ? Localizer.String.StandbyListLowPriority : Localizer.String.StandbyList;

                try
                {
                    if (OnOptimizeProgressUpdate != null)
                    {
                        value++;
                        OnOptimizeProgressUpdate(value, standbyList);
                    }

                    stopwatch.Restart();

                    OptimizeStandbyList(lowPriority);

                    info.MemoryAreas.Add(new LogOptimizationDataMemoryArea
                    {
                        Name = standbyList,
                        Duration = string.Format(Localizer.Culture, "{0:0.0} {1}", stopwatch.Elapsed.TotalSeconds, Localizer.String.Seconds.ToLower(Localizer.Culture))
                    });
                }
                catch (Exception e)
                {
                    error.MemoryAreas.Add(new LogOptimizationDataMemoryArea
                    {
                        Name = standbyList,
                        Duration = string.Format(Localizer.Culture, "{0:0.0} {1}", stopwatch.Elapsed.TotalSeconds, Localizer.String.Seconds.ToLower(Localizer.Culture)),
                        Error = e.GetMessage()
                    });
                }
            }

            if ((areas & Enums.Memory.Areas.CombinedPageList) != 0)
            {
                try
                {
                    if (OnOptimizeProgressUpdate != null)
                    {
                        value++;
                        OnOptimizeProgressUpdate(value, Localizer.String.CombinedPageList);
                    }

                    stopwatch.Restart();

                    OptimizeCombinedPageList();

                    info.MemoryAreas.Add(new LogOptimizationDataMemoryArea
                    {
                        Name = Localizer.String.CombinedPageList,
                        Duration = string.Format(Localizer.Culture, "{0:0.0} {1}", stopwatch.Elapsed.TotalSeconds, Localizer.String.Seconds.ToLower(Localizer.Culture))
                    });
                }
                catch (Exception e)
                {
                    error.MemoryAreas.Add(new LogOptimizationDataMemoryArea
                    {
                        Name = Localizer.String.CombinedPageList,
                        Duration = string.Format(Localizer.Culture, "{0:0.0} {1}", stopwatch.Elapsed.TotalSeconds, Localizer.String.Seconds.ToLower(Localizer.Culture)),
                        Error = e.GetMessage()
                    });
                }
            }

            if ((areas & Enums.Memory.Areas.RegistryCache) != 0)
            {
                try
                {
                    if (OnOptimizeProgressUpdate != null)
                    {
                        value++;
                        OnOptimizeProgressUpdate(value, Localizer.String.RegistryCache);
                    }

                    stopwatch.Restart();

                    OptimizeRegistryCache();

                    info.MemoryAreas.Add(new LogOptimizationDataMemoryArea
                    {
                        Name = Localizer.String.RegistryCache,
                        Duration = string.Format(Localizer.Culture, "{0:0.0} {1}", stopwatch.Elapsed.TotalSeconds, Localizer.String.Seconds.ToLower(Localizer.Culture))
                    });
                }
                catch (Exception e)
                {
                    error.MemoryAreas.Add(new LogOptimizationDataMemoryArea
                    {
                        Name = Localizer.String.RegistryCache,
                        Duration = string.Format(Localizer.Culture, "{0:0.0} {1}", stopwatch.Elapsed.TotalSeconds, Localizer.String.Seconds.ToLower(Localizer.Culture)),
                        Error = e.GetMessage()
                    });
                }
            }

            if ((areas & Enums.Memory.Areas.ModifiedFileCache) != 0)
            {
                try
                {
                    if (OnOptimizeProgressUpdate != null)
                    {
                        value++;
                        OnOptimizeProgressUpdate(value, Localizer.String.ModifiedFileCache);
                    }

                    stopwatch.Restart();

                    OptimizeModifiedFileCache();

                    info.MemoryAreas.Add(new LogOptimizationDataMemoryArea
                    {
                        Name = Localizer.String.ModifiedFileCache,
                        Duration = string.Format(Localizer.Culture, "{0:0.0} {1}", stopwatch.Elapsed.TotalSeconds, Localizer.String.Seconds.ToLower(Localizer.Culture))
                    });
                }
                catch (Exception e)
                {
                    error.MemoryAreas.Add(new LogOptimizationDataMemoryArea
                    {
                        Name = Localizer.String.ModifiedFileCache,
                        Duration = string.Format(Localizer.Culture, "{0:0.0} {1}", stopwatch.Elapsed.TotalSeconds, Localizer.String.Seconds.ToLower(Localizer.Culture)),
                        Error = e.GetMessage()
                    });
                }
            }

            try
            {
                if (OnOptimizeProgressUpdate != null)
                {
                    value++;
                    OnOptimizeProgressUpdate(value, Localizer.String.GarbageCollector);
                }

                optimizationTiming.Complete(ReleaseAppMemory);

                var appReleaseTiming = new LogOptimizationDataMemoryArea
                {
                    Name = Localizer.String.GarbageCollector,
                    Duration = string.Format(Localizer.Culture, "{0:0.0} {1}", optimizationTiming.FinalAppReleaseDuration.TotalSeconds, Localizer.String.Seconds.ToLower(Localizer.Culture))
                };

                // Include final-stage timing without turning failed native work into a success notification.
                if (info.MemoryAreas.Any())
                {
                    info.MemoryAreas.Add(appReleaseTiming);
                }

                if (error.MemoryAreas.Any())
                {
                    error.MemoryAreas.Add(appReleaseTiming);
                }
            }
            catch
            {
            }

            var totalRuntime = optimizationTiming.Elapsed;

            try
            {
                if (info.MemoryAreas.Any())
                {
                    info.Duration = string.Format(Localizer.Culture, "{0:0.0} {1}", totalRuntime.TotalSeconds, Localizer.String.Seconds.ToLower(Localizer.Culture));

                    Logger.Log(new Log(Enums.Log.Levels.Information, Localizer.String.MemoryOptimized, info));
                }

                if (error.MemoryAreas.Any())
                {
                    error.Duration = string.Format(Localizer.Culture, "{0:0.0} {1}", totalRuntime.TotalSeconds, Localizer.String.Seconds.ToLower(Localizer.Culture));

                    Logger.Log(new Log(Enums.Log.Levels.Error, Localizer.String.Invalid, error));
                }
            }
            catch
            {
            }
        }

        private void OptimizeCombinedPageList()
        {
            if (!_operatingSystemService.OperatingSystem.HasCombinedPageList)
            {
                throw new InvalidOperationException(string.Format(Localizer.Culture, Localizer.String.ErrorMemoryAreaOptimizationNotSupported, Localizer.String.CombinedPageList));
            }

            if (!SetIncreasePrivilege(Constants.Win.Privilege.SeProfSingleProcessName))
            {
                throw new InvalidOperationException(string.Format(Localizer.Culture, Localizer.String.ErrorAdminPrivilegeRequired, Constants.Win.Privilege.SeProfSingleProcessName));
            }

            if (!HasCompressedMemory())
            {
                return;
            }

            var memoryCombineInformationEx = new Structs.Win.MemoryCombineInformationEx();
            var size = Marshal.SizeOf(memoryCombineInformationEx);
            var buffer = Marshal.AllocHGlobal(size);

            try
            {
                Marshal.StructureToPtr(memoryCombineInformationEx, buffer, false);

                var result = SetSystemInformation(Constants.Win.SystemInformationClass.SystemCombinePhysicalMemoryInformation, buffer, size);

                if (result != Constants.Win.SystemErrorCode.ErrorSuccess)
                {
                    throw new Win32Exception(ConvertNtStatusToDosError(result));
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private void OptimizeModifiedFileCache()
        {
            if (!_operatingSystemService.OperatingSystem.HasModifiedFileCache)
            {
                throw new InvalidOperationException(string.Format(Localizer.Culture, Localizer.String.ErrorMemoryAreaOptimizationNotSupported, Localizer.String.ModifiedFileCache));
            }

            foreach (var driveName in GetFixedDriveNames())
            {
                if (string.IsNullOrWhiteSpace(driveName))
                {
                    continue;
                }

                using (var handle = OpenDriveHandle(driveName))
                {
                    if (handle == null || handle.IsInvalid)
                    {
                        continue;
                    }

                    int bytesReturned;
                    int lastError;

                    if (_operatingSystemService.OperatingSystem.IsWindows7OrGreater)
                    {
                        try
                        {
                            var buffer = Marshal.AllocHGlobal(1);

                            try
                            {
                                if (!SendDriveControl(handle, Constants.Win.Drive.IoControlResetWriteOrder, buffer, 1, out bytesReturned, out lastError))
                                {
                                    throw new Win32Exception(lastError);
                                }
                            }
                            finally
                            {
                                Marshal.FreeHGlobal(buffer);
                            }
                        }
                        catch
                        {
                        }

                        if (_operatingSystemService.OperatingSystem.IsWindows8OrGreater)
                        {
                            try
                            {
                                if (!SendDriveControl(handle, Constants.Win.Drive.FsctlDiscardVolumeCache, IntPtr.Zero, 0, out bytesReturned, out lastError))
                                {
                                    throw new Win32Exception(lastError);
                                }
                            }
                            catch
                            {
                            }
                        }
                    }

                    if (!FlushDriveBuffers(handle, out lastError))
                    {
                        throw new Win32Exception(lastError);
                    }
                }
            }
        }

        private void OptimizeModifiedPageList()
        {
            if (!_operatingSystemService.OperatingSystem.HasModifiedPageList)
            {
                throw new InvalidOperationException(string.Format(Localizer.Culture, Localizer.String.ErrorMemoryAreaOptimizationNotSupported, Localizer.String.ModifiedPageList));
            }

            if (!SetIncreasePrivilege(Constants.Win.Privilege.SeProfSingleProcessName))
            {
                throw new InvalidOperationException(string.Format(Localizer.Culture, Localizer.String.ErrorAdminPrivilegeRequired, Constants.Win.Privilege.SeProfSingleProcessName));
            }

            var buffer = Marshal.AllocHGlobal(sizeof(int));

            try
            {
                Marshal.WriteInt32(buffer, Constants.Win.SystemMemoryListCommand.MemoryFlushModifiedList);

                var result = SetSystemInformation(Constants.Win.SystemInformationClass.SystemMemoryListInformation, buffer, sizeof(int));

                if (result != Constants.Win.SystemErrorCode.ErrorSuccess)
                {
                    throw new Win32Exception(ConvertNtStatusToDosError(result));
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private void OptimizeRegistryCache()
        {
            if (!_operatingSystemService.OperatingSystem.HasRegistryHive)
            {
                throw new InvalidOperationException(string.Format(Localizer.Culture, Localizer.String.ErrorMemoryAreaOptimizationNotSupported, Localizer.String.RegistryCache));
            }

            var result = SetSystemInformation(Constants.Win.SystemInformationClass.SystemRegistryReconciliationInformation, IntPtr.Zero, 0);

            if (result != Constants.Win.SystemErrorCode.ErrorSuccess)
            {
                throw new Win32Exception(ConvertNtStatusToDosError(result));
            }
        }

        private void OptimizeStandbyList(bool lowPriority = false)
        {
            if (!_operatingSystemService.OperatingSystem.HasStandbyList)
            {
                throw new InvalidOperationException(string.Format(Localizer.Culture, Localizer.String.ErrorMemoryAreaOptimizationNotSupported, Localizer.String.StandbyList));
            }

            if (!SetIncreasePrivilege(Constants.Win.Privilege.SeProfSingleProcessName))
            {
                throw new InvalidOperationException(string.Format(Localizer.Culture, Localizer.String.ErrorAdminPrivilegeRequired, Constants.Win.Privilege.SeProfSingleProcessName));
            }

            var command = lowPriority ? Constants.Win.SystemMemoryListCommand.MemoryPurgeLowPriorityStandbyList : Constants.Win.SystemMemoryListCommand.MemoryPurgeStandbyList;
            var buffer = Marshal.AllocHGlobal(sizeof(int));

            try
            {
                Marshal.WriteInt32(buffer, command);

                var result = SetSystemInformation(Constants.Win.SystemInformationClass.SystemMemoryListInformation, buffer, sizeof(int));

                if (result != Constants.Win.SystemErrorCode.ErrorSuccess)
                {
                    throw new Win32Exception(ConvertNtStatusToDosError(result));
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private void OptimizeSystemFileCache()
        {
            if (!_operatingSystemService.OperatingSystem.HasSystemFileCache)
            {
                throw new InvalidOperationException(string.Format(Localizer.Culture, Localizer.String.ErrorMemoryAreaOptimizationNotSupported, Localizer.String.SystemFileCache));
            }

            if (!SetIncreasePrivilege(Constants.Win.Privilege.SeIncreaseQuotaName))
            {
                throw new InvalidOperationException(string.Format(Localizer.Culture, Localizer.String.ErrorAdminPrivilegeRequired, Constants.Win.Privilege.SeIncreaseQuotaName));
            }

            var systemFileCacheInformation = new Structs.Win.SystemFileCacheInformation
            {
                MinimumWorkingSet = (IntPtr)(-1),
                MaximumWorkingSet = (IntPtr)(-1)
            };
            var size = Marshal.SizeOf(systemFileCacheInformation);
            var buffer = Marshal.AllocHGlobal(size);

            try
            {
                Marshal.StructureToPtr(systemFileCacheInformation, buffer, false);

                var result = SetSystemInformation(Constants.Win.SystemInformationClass.SystemFileCacheInformation, buffer, size);

                if (result != Constants.Win.SystemErrorCode.ErrorSuccess)
                {
                    throw new Win32Exception(ConvertNtStatusToDosError(result));
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }

            var fileCacheSize = (IntPtr)(-1);
            int lastError;

            if (!SetSystemFileCacheSize(fileCacheSize, fileCacheSize, 0, out lastError))
            {
                throw new Win32Exception(lastError);
            }
        }

        private void OptimizeWorkingSet()
        {
            if (!_operatingSystemService.OperatingSystem.HasWorkingSet)
            {
                throw new InvalidOperationException(string.Format(Localizer.Culture, Localizer.String.ErrorMemoryAreaOptimizationNotSupported, Localizer.String.WorkingSet));
            }

            var errors = new StringBuilder();

            if (Settings.ProcessExclusionList.Any() || Settings.ProtectForegroundProcess || Settings.MinProcessWorkingSetMb > 0)
            {
                if (!SetIncreasePrivilege(Constants.Win.Privilege.SeDebugName))
                {
                    throw new InvalidOperationException(string.Format(Localizer.Culture, Localizer.String.ErrorAdminPrivilegeRequired, Constants.Win.Privilege.SeDebugName));
                }

                var foregroundPid = Settings.ProtectForegroundProcess ? GetForegroundProcessId() : 0;
                var minWorkingSetBytes = Settings.MinProcessWorkingSetMb > 0 ? (long)Settings.MinProcessWorkingSetMb * 1048576L : 0L;
                var processes = Process.GetProcesses();

                foreach (var process in processes)
                {
                    if (process == null)
                    {
                        continue;
                    }

                    using (process)
                    {
                        var processName = string.Empty;

                        try
                        {
                            if (foregroundPid > 0 && process.Id == foregroundPid)
                            {
                                continue;
                            }

                            if (minWorkingSetBytes > 0 && process.WorkingSet64 < minWorkingSetBytes)
                            {
                                continue;
                            }

                            processName = process.ProcessName;

                            if (Settings.ProcessExclusionList.Contains(processName, StringComparer.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            int lastError;

                            if (!EmptyProcessWorkingSet(process.Handle, out lastError))
                            {
                                throw new Win32Exception(lastError);
                            }
                        }
                        catch (InvalidOperationException)
                        {
                        }
                        catch (Win32Exception e)
                        {
                            if (e.NativeErrorCode != Constants.Win.SystemErrorCode.ErrorAccessDenied)
                            {
                                errors.Append(string.Format(Localizer.Culture, "{0}: {1} | ", processName, e.GetMessage()));
                            }
                        }
                    }
                }

                if (errors.Length > 3)
                {
                    errors.Remove(errors.Length - 3, 3);
                }
            }
            else
            {
                if (!SetIncreasePrivilege(Constants.Win.Privilege.SeProfSingleProcessName))
                {
                    throw new InvalidOperationException(string.Format(Localizer.Culture, Localizer.String.ErrorAdminPrivilegeRequired, Constants.Win.Privilege.SeProfSingleProcessName));
                }

                var buffer = Marshal.AllocHGlobal(sizeof(int));

                try
                {
                    Marshal.WriteInt32(buffer, Constants.Win.SystemMemoryListCommand.MemoryEmptyWorkingSets);

                    var result = SetSystemInformation(Constants.Win.SystemInformationClass.SystemMemoryListInformation, buffer, sizeof(int));

                    if (result != Constants.Win.SystemErrorCode.ErrorSuccess)
                    {
                        var e = new Win32Exception(ConvertNtStatusToDosError(result));

                        if (e != null)
                        {
                            if (errors.Length > 0)
                            {
                                errors.Append(" | ");
                            }

                            errors.Append(e.GetMessage());
                        }
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }

            if (errors.Length > 0)
            {
                throw new InvalidOperationException(errors.ToString());
            }
        }
    }
}
