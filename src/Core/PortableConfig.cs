// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/Santhu195/WinMemoryCleaner

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace WinMemoryCleaner
{
    internal static class PortableConfig
    {
        private const string ConfigFileName = "WinMemoryCleaner.config.json";
        private const string MarkerFileName = "WinMemoryCleaner.portable";
        private static readonly object _syncLock = new object();
        private static string _overrideBaseDirectory;

        internal static string BaseDirectory
        {
            get
            {
                if (!string.IsNullOrEmpty(_overrideBaseDirectory))
                {
                    return _overrideBaseDirectory;
                }

                return AppDomain.CurrentDomain.BaseDirectory;
            }
            set { _overrideBaseDirectory = value; }
        }

        internal static string ConfigFilePath
        {
            get { return Path.Combine(BaseDirectory, ConfigFileName); }
        }

        internal static string MarkerFilePath
        {
            get { return Path.Combine(BaseDirectory, MarkerFileName); }
        }

        internal static bool IsEnabled
        {
            get
            {
                try
                {
                    return File.Exists(MarkerFilePath) || File.Exists(ConfigFilePath);
                }
                catch
                {
                    return false;
                }
            }
        }

        internal static Dictionary<string, string> Load()
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            lock (_syncLock)
            {
                try
                {
                    if (!File.Exists(ConfigFilePath))
                    {
                        return values;
                    }

                    var json = File.ReadAllText(ConfigFilePath, Encoding.UTF8);

                    if (string.IsNullOrWhiteSpace(json))
                    {
                        return values;
                    }

                    var serializer = new JavaScriptSerializer();
                    var parsed = serializer.Deserialize<Dictionary<string, string>>(json);

                    if (parsed != null)
                    {
                        foreach (var pair in parsed)
                        {
                            if (!string.IsNullOrEmpty(pair.Key))
                            {
                                values[pair.Key] = pair.Value;
                            }
                        }
                    }
                }
                catch
                {
                }
            }

            return values;
        }

        internal static bool Save(Dictionary<string, string> values)
        {
            if (values == null)
            {
                return false;
            }

            lock (_syncLock)
            {
                try
                {
                    var serializer = new JavaScriptSerializer();
                    var json = Helper.FormatJson(serializer.Serialize(values));
                    var tempPath = ConfigFilePath + ".tmp";

                    File.WriteAllText(tempPath, json + Environment.NewLine, new UTF8Encoding(false));

                    if (File.Exists(ConfigFilePath))
                    {
                        File.Delete(ConfigFilePath);
                    }

                    File.Move(tempPath, ConfigFilePath);
                    return true;
                }
                catch
                {
                    return false;
                }
            }
        }
    }
}
