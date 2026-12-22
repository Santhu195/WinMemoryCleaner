// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/Santhu195/WinMemoryCleaner

using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;

namespace WinMemoryCleaner.Test
{
    [TestFixture]
    public sealed class PortableConfigTests
    {
        private string _tempDir;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "wmc-portable-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            PortableConfig.BaseDirectory = _tempDir;
        }

        [TearDown]
        public void TearDown()
        {
            PortableConfig.BaseDirectory = null;

            try
            {
                if (Directory.Exists(_tempDir))
                {
                    Directory.Delete(_tempDir, true);
                }
            }
            catch
            {
            }
        }

        [Test]
        public void IsEnabled_WhenNoMarkerOrConfig_ReturnsFalse()
        {
            Assert.IsFalse(PortableConfig.IsEnabled);
        }

        [Test]
        public void IsEnabled_WhenMarkerExists_ReturnsTrue()
        {
            File.WriteAllText(PortableConfig.MarkerFilePath, string.Empty);

            Assert.IsTrue(PortableConfig.IsEnabled);
        }

        [Test]
        public void SaveAndLoad_RoundTripsValues()
        {
            var data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "AlwaysOnTop", "True" },
                { "TrayIconFontSize", "12" },
                { "ProcessExclusionList", "chrome|code" }
            };

            Assert.IsTrue(PortableConfig.Save(data));
            Assert.IsTrue(PortableConfig.IsEnabled);

            var loaded = PortableConfig.Load();

            Assert.AreEqual("True", loaded["AlwaysOnTop"]);
            Assert.AreEqual("12", loaded["TrayIconFontSize"]);
            Assert.AreEqual("chrome|code", loaded["ProcessExclusionList"]);
        }

        [Test]
        public void Load_WhenConfigCorrupt_ReturnsEmptyDictionary()
        {
            File.WriteAllText(PortableConfig.ConfigFilePath, "{ not valid json");

            var loaded = PortableConfig.Load();

            Assert.IsNotNull(loaded);
            Assert.AreEqual(0, loaded.Count);
        }

        [Test]
        public void Logger_GetEventId_MapsLevelsAndDataToStructuredIds()
        {
            var debugLog = new Log(Enums.Log.Levels.Debug, "dbg");
            var infoLog = new Log(Enums.Log.Levels.Information, "info");
            var warningLog = new Log(Enums.Log.Levels.Warning, "warn");
            var errorLog = new Log(Enums.Log.Levels.Error, "err");
            var optInfoLog = new Log(Enums.Log.Levels.Information, "optimized", new LogOptimizationData { Reason = "Manual" });
            var optErrLog = new Log(Enums.Log.Levels.Error, "failed", new LogOptimizationData { Reason = "Manual" });
            var customLog = new Log(Enums.Log.Levels.Information, "custom", null, null, null, 1099);

            Assert.AreEqual(Constants.App.EventId.Debug, Logger.GetEventId(debugLog));
            Assert.AreEqual(Constants.App.EventId.General, Logger.GetEventId(infoLog));
            Assert.AreEqual(Constants.App.EventId.Warning, Logger.GetEventId(warningLog));
            Assert.AreEqual(Constants.App.EventId.Error, Logger.GetEventId(errorLog));
            Assert.AreEqual(Constants.App.EventId.MemoryOptimized, Logger.GetEventId(optInfoLog));
            Assert.AreEqual(Constants.App.EventId.OptimizationError, Logger.GetEventId(optErrLog));
            Assert.AreEqual(1099, Logger.GetEventId(customLog));
        }

        [Test]
        public void ProcessMemoryInfo_FormatsWorkingSetText()
        {
            var info = new ProcessMemoryInfo { ProcessId = 42, Name = "sample", WorkingSetBytes = 1048576L * 512L };

            Assert.AreEqual(42, info.ProcessId);
            Assert.AreEqual("sample", info.Name);
            Assert.IsTrue(info.WorkingSetText.Contains("512"));
        }
    }
}
