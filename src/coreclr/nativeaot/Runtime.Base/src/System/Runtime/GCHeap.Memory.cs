// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    internal static partial class RuntimeExports
    {
        private static unsafe bool TryVirtualCommitForSegment(
            CommitAccountingView* accounting, HeapSegmentPrefix* segment, byte* highAddress,
            nuint size, int* hardLimitExceeded)
        {
            int bucket = HeapSegmentOh(segment);
            Debug.Assert((uint)bucket < accounting->TotalOhCount);
            bool shouldCount = accounting->UseRegions != 0 || bucket != accounting->IgnoredBucket;
            byte* address = segment->Committed;

            // These are direct imports; allocation-critical callers cannot be suspended while the accounting lock is held.
            InternalCalls.RhpGCHeapCommitAccountingBegin(
                shouldCount ? 1 : 0, 1, bucket, address, size, accounting->HeapNumber, segment, highAddress);

            if (!shouldCount)
            {
                return InternalCalls.RhpGCHeapCommitAccountingEnd(
                    0, 0, 0, 0, size, 0, address, 0, hardLimitExceeded, 0, 0,
                    segment, highAddress, accounting->HeapNumber) != 0;
            }

            nuint hardLimit = *accounting->HeapHardLimit;
            bool exceeded = false;
            bool globalLimitExceeded = false;
            nuint baseValue = 0;
            nuint limit = 0;

            if (accounting->HeapHardLimitOh[GcOhSoh] != 0)
            {
                if ((uint)bucket < accounting->TotalOhCount &&
                    unchecked(accounting->CommittedByOh[bucket] + size) > accounting->HeapHardLimitOh[bucket])
                {
                    exceeded = true;
                }
            }
            else
            {
                baseValue = *accounting->CurrentTotalCommitted;
                limit = hardLimit;
                if (unchecked(baseValue + size) > limit)
                {
                    exceeded = true;
                    globalLimitExceeded = true;
                }
            }

            if (hardLimit == 0)
            {
                exceeded = false;
            }

            if (!exceeded)
            {
                if (accounting->CommittedByOhPerHeap is not null &&
                    accounting->HeapNumber != -1 &&
                    (uint)bucket < accounting->TotalOhCount)
                {
                    accounting->CommittedByOhPerHeap[bucket] =
                        unchecked(accounting->CommittedByOhPerHeap[bucket] + size);
                }

                accounting->CommittedByOh[bucket] = unchecked(accounting->CommittedByOh[bucket] + size);
                *accounting->CurrentTotalCommitted =
                    unchecked(*accounting->CurrentTotalCommitted + size);
                if (accounting->HeapNumber < 0)
                {
                    *accounting->CurrentTotalCommittedBookkeeping =
                        unchecked(*accounting->CurrentTotalCommittedBookkeeping + size);
                }
            }

            bool commitSucceeded = InternalCalls.RhpGCHeapCommitAccountingEnd(
                1, exceeded ? 1 : 0, globalLimitExceeded ? 1 : 0, baseValue, size, limit, address,
                hardLimit, hardLimitExceeded, 0, 0, segment, highAddress, accounting->HeapNumber) != 0;

            if (exceeded)
            {
                return false;
            }

            if (commitSucceeded)
            {
                return true;
            }

            InternalCalls.RhpGCHeapCommitAccountingBegin(
                1, 0, bucket, address, size, accounting->HeapNumber, segment, highAddress);

            nuint totalCommittedBeforeRollback = *accounting->CurrentTotalCommitted;
            accounting->CommittedByOh[bucket] = unchecked(accounting->CommittedByOh[bucket] - size);

            if (accounting->CommittedByOhPerHeap is not null &&
                accounting->HeapNumber != -1 &&
                (uint)bucket < accounting->TotalOhCount)
            {
                Debug.Assert(accounting->CommittedByOhPerHeap[bucket] >= size);
                accounting->CommittedByOhPerHeap[bucket] =
                    unchecked(accounting->CommittedByOhPerHeap[bucket] - size);
            }

            *accounting->CurrentTotalCommitted = unchecked(totalCommittedBeforeRollback - size);
            if (accounting->HeapNumber < 0)
            {
                Debug.Assert(*accounting->CurrentTotalCommittedBookkeeping >= size);
                *accounting->CurrentTotalCommittedBookkeeping =
                    unchecked(*accounting->CurrentTotalCommittedBookkeeping - size);
            }

            InternalCalls.RhpGCHeapCommitAccountingEnd(
                1, 0, 0, 0, size, 0, address, hardLimit, hardLimitExceeded, 1,
                totalCommittedBeforeRollback, segment, highAddress, accounting->HeapNumber);
            return false;
        }
    }
}
