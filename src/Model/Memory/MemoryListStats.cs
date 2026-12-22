// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/Santhu195/WinMemoryCleaner

namespace WinMemoryCleaner
{
    public class MemoryListStats
    {
        public long CommitLimitBytes { get; set; }

        public long CommitTotalBytes { get; set; }

        public long FreePageBytes { get; set; }

        public long KernelNonPagedBytes { get; set; }

        public long KernelPagedBytes { get; set; }

        public long ModifiedBytes { get; set; }

        public long ModifiedNoWriteBytes { get; set; }

        public long StandbyListBytes { get; set; }

        public long StandbyLowPriorityBytes { get; set; }

        public long ZeroedBytes { get; set; }

        public bool HasData
        {
            get
            {
                return StandbyListBytes > 0
                    || ModifiedBytes > 0
                    || ZeroedBytes > 0
                    || KernelPagedBytes > 0
                    || KernelNonPagedBytes > 0
                    || CommitTotalBytes > 0;
            }
        }
    }
}
