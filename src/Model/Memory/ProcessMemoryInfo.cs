// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/Santhu195/WinMemoryCleaner

namespace WinMemoryCleaner
{
    public class ProcessMemoryInfo
    {
        public string Name { get; set; }

        public int ProcessId { get; set; }

        public long WorkingSetBytes { get; set; }

        public string WorkingSetText
        {
            get
            {
                var unit = WorkingSetBytes.ToMemoryUnit();
                return string.Format(Localizer.Culture, "{0:0.#} {1}", unit.Key, unit.Value);
            }
        }
    }
}
