// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/Santhu195/WinMemoryCleaner

using NUnit.Framework;
using System;

namespace WinMemoryCleaner.Test
{
    [TestFixture]
    public class AutoOptimizationPolicyTests
    {
        [Test]
        public void DisabledBoth_ReturnsNull()
        {
            var now = new DateTimeOffset(2024, 1, 1, 12, 0, 0, TimeSpan.Zero);

            var result = AutoOptimizationPolicy.GetReason(now, now.AddHours(-24), now.AddMinutes(-30), 0, 0, 0);

            Assert.IsNull(result);
        }

        [Test]
        public void Schedule_WhenJustBeforeDue_ReturnsNull()
        {
            var now = new DateTimeOffset(2024, 1, 1, 12, 0, 0, TimeSpan.Zero);

            var result = AutoOptimizationPolicy.GetReason(now, now.AddHours(-1).AddTicks(1), now, 1, 0, 0);

            Assert.IsNull(result);
        }

        [Test]
        public void Schedule_WhenExactlyDue_ReturnsSchedule()
        {
            var now = new DateTimeOffset(2024, 1, 1, 12, 0, 0, TimeSpan.Zero);

            var result = AutoOptimizationPolicy.GetReason(now, now.AddHours(-1), now, 1, 0, 0);

            Assert.AreEqual(Enums.Memory.Optimization.Reason.Schedule, result);
        }

        [Test]
        public void LowMemory_WhenFreePercentageIsBelowThreshold_ReturnsLowMemory()
        {
            var now = new DateTimeOffset(2024, 1, 1, 12, 0, 0, TimeSpan.Zero);

            var result = AutoOptimizationPolicy.GetReason(now, now, now.AddMinutes(-Constants.App.AutoOptimizationMemoryUsageInterval), 0, 40, 39);

            Assert.AreEqual(Enums.Memory.Optimization.Reason.LowMemory, result);
        }

        [Test]
        public void LowMemory_WhenFreePercentageEqualsThreshold_ReturnsNull()
        {
            var now = new DateTimeOffset(2024, 1, 1, 12, 0, 0, TimeSpan.Zero);

            var result = AutoOptimizationPolicy.GetReason(now, now, now.AddMinutes(-Constants.App.AutoOptimizationMemoryUsageInterval), 0, 40, 40);

            Assert.IsNull(result);
        }

        [Test]
        public void LowMemory_WhenCooldownIsJustBeforeDue_ReturnsNull()
        {
            var now = new DateTimeOffset(2024, 1, 1, 12, 0, 0, TimeSpan.Zero);

            var result = AutoOptimizationPolicy.GetReason(now, now, now.AddMinutes(-Constants.App.AutoOptimizationMemoryUsageInterval).AddTicks(1), 0, 40, 39);

            Assert.IsNull(result);
        }

        [Test]
        public void LowMemory_WhenCooldownIsExactlyDue_ReturnsLowMemory()
        {
            var now = new DateTimeOffset(2024, 1, 1, 12, 0, 0, TimeSpan.Zero);

            var result = AutoOptimizationPolicy.GetReason(now, now, now.AddMinutes(-Constants.App.AutoOptimizationMemoryUsageInterval), 0, 40, 39);

            Assert.AreEqual(Enums.Memory.Optimization.Reason.LowMemory, result);
        }

        [Test]
        public void Schedule_WhenBothTriggersAreDue_ReturnsSchedule()
        {
            var now = new DateTimeOffset(2024, 1, 1, 12, 0, 0, TimeSpan.Zero);

            var result = AutoOptimizationPolicy.GetReason(now, now.AddHours(-1), now.AddMinutes(-Constants.App.AutoOptimizationMemoryUsageInterval), 1, 40, 39);

            Assert.AreEqual(Enums.Memory.Optimization.Reason.Schedule, result);
        }

        [Test]
        public void Schedule_WhenNonZeroIntervalCrossesDateBoundary_ReturnsSchedule()
        {
            var now = new DateTimeOffset(2024, 1, 2, 0, 0, 0, TimeSpan.Zero);

            var result = AutoOptimizationPolicy.GetReason(now, now.AddHours(-7), now, 7, 35, 100);

            Assert.AreEqual(Enums.Memory.Optimization.Reason.Schedule, result);
        }

        [Test]
        public void IsFullScreenPaused_RespectsBothFlags()
        {
            Assert.IsTrue(AutoOptimizationPolicy.IsFullScreenPaused(true, true));
            Assert.IsFalse(AutoOptimizationPolicy.IsFullScreenPaused(true, false));
            Assert.IsFalse(AutoOptimizationPolicy.IsFullScreenPaused(false, true));
            Assert.IsFalse(AutoOptimizationPolicy.IsFullScreenPaused(false, false));
        }

        [Test]
        public void ShouldOptimizeStandbyList_WhenDisabledOrFullScreenPaused_ReturnsFalse()
        {
            var now = new DateTimeOffset(2024, 1, 1, 12, 0, 0, TimeSpan.Zero);
            var past = now.AddMinutes(-5);
            const long fourGb = 4L * 1024L * 1024L * 1024L;
            const long halfGb = 512L * 1024L * 1024L;

            Assert.IsFalse(AutoOptimizationPolicy.ShouldOptimizeStandbyList(now, past, 0, 1024, fourGb, halfGb, false, true));
            Assert.IsFalse(AutoOptimizationPolicy.ShouldOptimizeStandbyList(now, past, 1024, 1024, fourGb, halfGb, true, true));
            Assert.IsTrue(AutoOptimizationPolicy.ShouldOptimizeStandbyList(now, past, 1024, 1024, fourGb, halfGb, true, false));
        }

        [Test]
        public void ShouldOptimizeStandbyList_EnforcesDualThresholdAndCooldown()
        {
            var now = new DateTimeOffset(2024, 1, 1, 12, 0, 0, TimeSpan.Zero);
            var due = now.AddMinutes(-Constants.App.AutoStandbyListCooldownMinutes);
            var tooSoon = due.AddTicks(1);
            const long mb = 1048576L;

            Assert.IsTrue(AutoOptimizationPolicy.ShouldOptimizeStandbyList(now, due, 2048, 1024, 2048 * mb, 1024 * mb, false, true));
            Assert.IsFalse(AutoOptimizationPolicy.ShouldOptimizeStandbyList(now, tooSoon, 2048, 1024, 4096 * mb, 512 * mb, false, true));
            Assert.IsFalse(AutoOptimizationPolicy.ShouldOptimizeStandbyList(now, due, 2048, 1024, 2047 * mb, 512 * mb, false, true));
            Assert.IsFalse(AutoOptimizationPolicy.ShouldOptimizeStandbyList(now, due, 2048, 1024, 4096 * mb, 1025 * mb, false, true));
            Assert.IsTrue(AutoOptimizationPolicy.ShouldOptimizeStandbyList(now, due, 2048, 0, 2048 * mb, 8192 * mb, false, true));
        }
    }
}
