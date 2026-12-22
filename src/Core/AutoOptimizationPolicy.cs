// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/Santhu195/WinMemoryCleaner

using System;

namespace WinMemoryCleaner
{
    internal static class AutoOptimizationPolicy
    {
        internal static Enums.Memory.Optimization.Reason? GetReason(
            DateTimeOffset now,
            DateTimeOffset lastAutoOptimizationByInterval,
            DateTimeOffset lastAutoOptimizationByMemoryUsage,
            int autoOptimizationInterval,
            int autoOptimizationMemoryUsage,
            int freePhysicalMemoryPercentage)
        {
            if (autoOptimizationInterval > 0 &&
                now.Subtract(lastAutoOptimizationByInterval).TotalHours >= autoOptimizationInterval)
            {
                return Enums.Memory.Optimization.Reason.Schedule;
            }

            if (autoOptimizationMemoryUsage > 0 &&
                freePhysicalMemoryPercentage < autoOptimizationMemoryUsage &&
                now.Subtract(lastAutoOptimizationByMemoryUsage).TotalMinutes >= Constants.App.AutoOptimizationMemoryUsageInterval)
            {
                return Enums.Memory.Optimization.Reason.LowMemory;
            }

            return null;
        }

        internal static bool IsFullScreenPaused(bool isFullScreen, bool pauseInFullScreen)
        {
            return pauseInFullScreen && isFullScreen;
        }

        internal static bool ShouldOptimizeStandbyList(
            DateTimeOffset now,
            DateTimeOffset lastStandbyOptimization,
            int standbyThresholdMb,
            int freeMemoryThresholdMb,
            long standbyListBytes,
            long freePhysicalBytes,
            bool isFullScreen,
            bool pauseInFullScreen)
        {
            if (standbyThresholdMb <= 0 || IsFullScreenPaused(isFullScreen, pauseInFullScreen))
            {
                return false;
            }

            if (now.Subtract(lastStandbyOptimization).TotalMinutes < Constants.App.AutoStandbyListCooldownMinutes)
            {
                return false;
            }

            const long bytesPerMb = 1048576L;
            var standbyThresholdBytes = (long)standbyThresholdMb * bytesPerMb;
            var freeThresholdBytes = (long)freeMemoryThresholdMb * bytesPerMb;

            return standbyListBytes >= standbyThresholdBytes &&
                   (freeMemoryThresholdMb <= 0 || freePhysicalBytes <= freeThresholdBytes);
        }
    }
}
