// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/Santhu195/WinMemoryCleaner

using NUnit.Framework;
using System;
using System.Threading;

namespace WinMemoryCleaner.Test
{
    [TestFixture]
    public class StartupActivationTests
    {
        [Test]
        public void SignalRunningInstance_WhenEventDoesNotExist_ReturnsFalse()
        {
            var missingEvent = "WinMemoryCleaner_TestMissing_" + Guid.NewGuid().ToString("N");

            Assert.IsFalse(App.SignalRunningInstance(missingEvent));
        }

        [Test]
        public void SignalRunningInstance_WhenEventExists_SetsEventAndReturnsTrue()
        {
            var eventName = "WinMemoryCleaner_TestActivate_" + Guid.NewGuid().ToString("N");
            bool createdNew;

            using (var waitHandle = new EventWaitHandle(false, EventResetMode.AutoReset, eventName, out createdNew))
            {
                Assert.IsTrue(createdNew);
                Assert.IsTrue(App.SignalRunningInstance(eventName));
                Assert.IsTrue(waitHandle.WaitOne(1000));
            }
        }

        [Test]
        public void Logger_EventIdIsResolvedIntoJsonPayload()
        {
            var log = new Log(Enums.Log.Levels.Information, "Memory optimized", new LogOptimizationData { Reason = "Manual" });
            log.EventId = Logger.GetEventId(log);

            var json = Helper.Serialize(log, true);

            Assert.AreEqual(Constants.App.EventId.MemoryOptimized, log.EventId);
            StringAssert.Contains("\"eventId\":1001", json);
        }
    }
}
