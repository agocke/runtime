// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // What the plan phase does after everything is planned. When the GC compacts, the plan becomes final. When it
    // sweeps instead, the older generation goes back to what it was before the plan phase allocated in it.
    internal static partial class RuntimeExports
    {
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct PlanUndoView
        {
            // Has room for all buckets of the older generation.
            internal byte* SavedBuckets;

            // Null unless the background GC is about to sweep and gen1 is condemned.
            internal nuint* BackgroundSizeAtEndOfMark;
            internal OldestGenerationGrowth* Growth;
            internal byte* HasOldestGenerationGrown;

            // The state of the older generation before the plan phase.
            internal nuint FreeListSpace;
            internal nuint FreeObjectSpace;
            internal nuint FreeListAllocated;
            internal nuint EndSegmentAllocated;
            internal nuint CondemnedAllocated;
            internal nuint AllocationPointer;
            internal nuint AllocationLimit;
            internal nuint ContextStartRegion;
            internal nuint AllocationSegment;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct OldestGenerationGrowth
        {
            internal nuint FreeListAllocated;
            internal nuint FreeListRejected;
            internal nuint EndSegmentAllocated;
            internal nuint CondemnedAllocated;
            internal nuint PinnedAllocated;
            internal nuint PinnedAllocatedAdvance;
        }

        private const int PlanGenerationShift = 6;
        private const nuint ResetMemoryThreshold = 128 * 1024;
        private const int SweepPolicy = 0;
        private const int CompactPolicy = 1;

        private static unsafe void SaveOlderGeneration(PlanPlugsView* view)
        {
            PlanOlderView* older = view->Older;
            PlanUndoView* undo = view->Undo;
            ThreadGapView* freeLists = &older->FreeLists;
            for (uint bucketIndex = 0; bucketIndex < freeLists->BucketCount; bucketIndex++)
            {
                byte* bucket = FreeListBucketAddress(freeLists, bucketIndex);
                Debug.Assert(*(nuint*)(bucket + (nint)older->OffsetBucketDamageCount) == 0);
                CopyBucket(freeLists, bucket, undo->SavedBuckets + (nint)(bucketIndex * freeLists->BucketSize));
            }

            *(int*)OlderField(view, older->OffsetGenerationAllocateEndSegment) = 0;
            if (freeLists->LinkPrevious != 0)
            {
                *(int*)OlderField(view, older->OffsetGenerationSetBackgroundMarkBit) = 0;
                *OlderField(view, view->OffsetGenerationLastFreeListAllocated) = 0;
            }

            undo->FreeListSpace = *freeLists->FreeListSpace;
            undo->FreeObjectSpace = *freeLists->FreeObjectSpace;
            undo->FreeListAllocated = *OlderField(view, older->OffsetGenerationFreeListAllocated);
            undo->EndSegmentAllocated = *OlderField(view, older->OffsetGenerationEndSegmentAllocated);
            undo->CondemnedAllocated = *OlderField(view, view->OffsetGenerationCondemnedAllocated);
            undo->AllocationPointer = *OlderField(view, view->OffsetGenerationAllocationPointer);
            undo->AllocationLimit = *OlderField(view, view->OffsetGenerationAllocationLimit);
            undo->ContextStartRegion = *OlderField(view, view->OffsetGenerationContextStartRegion);
            undo->AllocationSegment = *OlderField(view, view->OffsetGenerationAllocationSegment);
            Debug.Assert(undo->AllocationPointer == 0);
            Debug.Assert(undo->AllocationLimit == 0);
        }

        // Records how much gen2 grew in a gen1 GC.
        private static unsafe void RecordOldestGenerationGrowth(PlanPlugsView* view)
        {
            PlanOlderView* older = view->Older;
            PlanUndoView* undo = view->Undo;
            OldestGenerationGrowth* growth = undo->Growth;
            growth->FreeListRejected = *older->FreeLists.FreeObjectSpace - undo->FreeObjectSpace;
            growth->FreeListAllocated =
                *OlderField(view, older->OffsetGenerationFreeListAllocated) - undo->FreeListAllocated;
            growth->EndSegmentAllocated =
                *OlderField(view, older->OffsetGenerationEndSegmentAllocated) - undo->EndSegmentAllocated;
            growth->CondemnedAllocated =
                *OlderField(view, view->OffsetGenerationCondemnedAllocated) - undo->CondemnedAllocated;
            growth->PinnedAllocated = *view->OldestPinnedCompactBeforeAdvance;
            growth->PinnedAllocatedAdvance =
                *OlderField(view, view->OffsetGenerationPinnedCompactSize) - *view->OldestPinnedCompactBeforeAdvance;
            if (growth->EndSegmentAllocated + growth->CondemnedAllocated > 0)
            {
                *undo->HasOldestGenerationGrown = 1;
            }
        }

        // The heaps have to do the same, so all of them compact if one wants to. They all sweep if one ran out of
        // regions.
        [RuntimeExport("RhpGCHeapMergeCompactionPolicies")]
        internal static unsafe void RhpGCHeapMergeCompactionPolicies(
            byte** heaps, int heapCount, nuint offsetPolicy, nuint offsetSpecialSweep)
        {
            bool shouldCompact = false;
            bool specialSweep = false;
            for (int i = 0; i < heapCount; i++)
            {
                shouldCompact |= *(int*)(heaps[i] + (nint)offsetPolicy) > SweepPolicy;
                specialSweep |= *(heaps[i] + (nint)offsetSpecialSweep) != 0;
            }

            for (int i = 0; i < heapCount; i++)
            {
                *(heaps[i] + (nint)offsetSpecialSweep) = specialSweep ? (byte)1 : (byte)0;
                int* policy = (int*)(heaps[i] + (nint)offsetPolicy);
                if (specialSweep)
                {
                    *policy = SweepPolicy;
                }
                else if (shouldCompact && *policy < CompactPolicy)
                {
                    *policy = CompactPolicy;
                }
            }
        }

        [RuntimeExport("RhpGCHeapCommitPlan")]
        internal static unsafe void RhpGCHeapCommitPlan(PlanPlugsView* view)
        {
            PlanUndoView* undo = view->Undo;
            if (undo->BackgroundSizeAtEndOfMark is not null)
            {
                *undo->BackgroundSizeAtEndOfMark +=
                    *OlderField(view, view->Older->OffsetGenerationEndSegmentAllocated) - undo->EndSegmentAllocated;
            }

            *ConsingField(view, view->OffsetGenerationAllocationLimit) =
                *ConsingField(view, view->OffsetGenerationAllocationPointer);
            if (view->OlderGeneration is null)
            {
                return;
            }

            CommitFreeListChanges(view->Older);
            FixOlderAllocationArea(view);
        }

        [RuntimeExport("RhpGCHeapUndoPlan")]
        internal static unsafe void RhpGCHeapUndoPlan(PlanPlugsView* view)
        {
            if (view->OlderGeneration is null)
            {
                return;
            }

            PlanOlderView* older = view->Older;
            PlanUndoView* undo = view->Undo;
            ThreadGapView* freeLists = &older->FreeLists;
            RestoreFreeLists(older, undo->SavedBuckets);
            *freeLists->FreeListSpace = undo->FreeListSpace;
            *freeLists->FreeObjectSpace = undo->FreeObjectSpace;
            if (view->CondemnedGeneration == view->MaxGeneration - 1 && older->RemovedWithoutUndo is not null)
            {
                *freeLists->FreeListSpace -= *older->RemovedWithoutUndo;
                *freeLists->FreeObjectSpace += *older->RemovedWithoutUndo;
            }

            *OlderField(view, older->OffsetGenerationFreeListAllocated) = undo->FreeListAllocated;
            *OlderField(view, older->OffsetGenerationEndSegmentAllocated) = undo->EndSegmentAllocated;
            *OlderField(view, view->OffsetGenerationCondemnedAllocated) = undo->CondemnedAllocated;
            *OlderField(view, view->Start->OffsetGenerationSweepAllocated) +=
                *DynamicDataField(view, view->CondemnedGeneration, view->OffsetSurvivedSize);
            *OlderField(view, view->OffsetGenerationAllocationLimit) = undo->AllocationLimit;
            *OlderField(view, view->OffsetGenerationAllocationPointer) = undo->AllocationPointer;
            *OlderField(view, view->OffsetGenerationContextStartRegion) = undo->ContextStartRegion;
            *OlderField(view, view->OffsetGenerationAllocationSegment) = undo->AllocationSegment;
            FixOlderAllocationArea(view);
        }

        private static unsafe void CopyBucket(ThreadGapView* freeLists, byte* source, byte* destination)
        {
            Debug.Assert(freeLists->BucketSize % (nuint)sizeof(nuint) == 0);
            for (nuint i = 0; i < freeLists->BucketSize / (nuint)sizeof(nuint); i++)
            {
                ((nuint*)destination)[i] = ((nuint*)source)[i];
            }
        }

        // Only as many items as the damage count says have undo information.
        private static unsafe void RestoreFreeLists(PlanOlderView* older, byte* savedBuckets)
        {
            ThreadGapView* freeLists = &older->FreeLists;
            bool isDoublyLinked = freeLists->LinkPrevious != 0;
            uint firstBucketIndex = 0;
            if (isDoublyLinked)
            {
                // Nothing is unlinked from the first bucket with undo, so what was removed from it is gone.
                byte* bucket = freeLists->FirstBucket;
                Debug.Assert(*(nuint*)(bucket + (nint)older->OffsetBucketDamageCount) == 0);
                byte* head = *(byte**)(bucket + (nint)freeLists->OffsetBucketHead);
                if (head is not null)
                {
                    ((byte**)head)[3] = null;
                }

                *(byte**)(bucket + (nint)older->OffsetBucketAddedHead) = null;
                *(byte**)(bucket + (nint)older->OffsetBucketAddedTail) = null;
                firstBucketIndex = 1;
            }

            for (uint bucketIndex = firstBucketIndex; bucketIndex < freeLists->BucketCount; bucketIndex++)
            {
                byte* bucket = FreeListBucketAddress(freeLists, bucketIndex);
                nuint damageCount = *(nuint*)(bucket + (nint)older->OffsetBucketDamageCount);
                CopyBucket(freeLists, savedBuckets + (nint)(bucketIndex * freeLists->BucketSize), bucket);
                Debug.Assert(*(nuint*)(bucket + (nint)older->OffsetBucketDamageCount) == 0);
                if (freeLists->BucketCount > 1)
                {
                    byte** item = *(byte***)(bucket + (nint)freeLists->OffsetBucketHead);
                    while (item is not null && damageCount != 0)
                    {
                        if (item[-1] != (byte*)FreeListEmpty)
                        {
                            damageCount--;
                            item[2] = item[-1];
                            item[-1] = (byte*)FreeListEmpty;
                        }

                        item = (byte**)item[2];
                    }

                    if (isDoublyLinked)
                    {
                        *(byte**)(bucket + (nint)older->OffsetBucketAddedHead) = null;
                        *(byte**)(bucket + (nint)older->OffsetBucketAddedTail) = null;
                    }
                }

                byte** tail = *(byte***)(bucket + (nint)freeLists->OffsetBucketTail);
                Debug.Assert(tail is null || tail[2] is null);
            }
        }

        private static unsafe void CommitFreeListChanges(PlanOlderView* older)
        {
            ThreadGapView* freeLists = &older->FreeLists;
            if (freeLists->BucketCount == 1)
            {
                return;
            }

            bool isDoublyLinked = freeLists->LinkPrevious != 0;
            for (uint bucketIndex = 0; bucketIndex < freeLists->BucketCount; bucketIndex++)
            {
                byte* bucket = FreeListBucketAddress(freeLists, bucketIndex);
                byte** head = (byte**)(bucket + (nint)freeLists->OffsetBucketHead);
                nuint* damageCount = (nuint*)(bucket + (nint)older->OffsetBucketDamageCount);
                byte* item = *head;
                if (isDoublyLinked && item is not null)
                {
                    ((byte**)item)[3] = null;
                }

                for (; item is not null && *damageCount != 0; item = ((byte**)item)[2])
                {
                    byte** links = (byte**)item;
                    if (links[-1] != (byte*)FreeListEmpty)
                    {
                        links[-1] = (byte*)FreeListEmpty;
                        if (isDoublyLinked && links[2] is not null)
                        {
                            ((byte**)links[2])[3] = item;
                        }

                        (*damageCount)--;
                    }
                }

                *damageCount = 0;
                if (isDoublyLinked)
                {
                    PrependAddedFreeItems(older, bucket);
                }
            }
        }

        // The free items that were added while planning are on their own list until now.
        private static unsafe void PrependAddedFreeItems(PlanOlderView* older, byte* bucket)
        {
            byte** head = (byte**)(bucket + (nint)older->FreeLists.OffsetBucketHead);
            byte** tail = (byte**)(bucket + (nint)older->FreeLists.OffsetBucketTail);
            byte** addedHead = (byte**)(bucket + (nint)older->OffsetBucketAddedHead);
            byte** addedTail = (byte**)(bucket + (nint)older->OffsetBucketAddedTail);
            Debug.Assert((*addedHead is null) == (*addedTail is null));
            if (*addedHead is not null)
            {
                Debug.Assert(((byte**)*addedTail)[2] is null);
                if (*head is not null)
                {
                    ((byte**)*addedTail)[2] = *head;
                    ((byte**)*head)[3] = *addedTail;
                }

                *head = *addedHead;
                if (*tail is null)
                {
                    *tail = *addedTail;
                }
            }

            *addedHead = null;
            *addedTail = null;
        }

        // Turns the rest of the allocation context into a free object.
        private static unsafe void FixOlderAllocationArea(PlanPlugsView* view)
        {
            byte** pointer = (byte**)OlderField(view, view->OffsetGenerationAllocationPointer);
            byte** limit = (byte**)OlderField(view, view->OffsetGenerationAllocationLimit);
            HeapSegmentPrefix* region = *(HeapSegmentPrefix**)OlderField(view, view->OffsetGenerationAllocationSegment);
            byte** planAllocated = RegionPlanAllocated(view, region);
            if (*limit == *planAllocated)
            {
                *planAllocated = *pointer;
            }
            else if (*limit != *pointer)
            {
                ThreadGapView* freeLists = &view->Older->FreeLists;
                byte* freeObject = *pointer;
                nuint size = (nuint)(*limit - freeObject);
                Debug.Assert(size >= view->AlignedMinObjectSize);
                MakeUnusedArray(freeLists, freeObject, size);
                if (size >= freeLists->MinFreeListSize)
                {
                    ThreadFreeListItemFront(freeLists, freeObject, size);
                    *freeLists->FreeListSpace += size;
                }
                else
                {
                    *freeLists->FreeObjectSpace += size;
                }
            }

            *pointer = null;
            *limit = null;
        }

        private static unsafe void ThreadFreeListItemFront(ThreadGapView* freeLists, byte* item, nuint size)
        {
            byte* bucket = FreeListBucketAddress(freeLists, FirstSuitableBucket(freeLists, size));
            byte** head = (byte**)(bucket + (nint)freeLists->OffsetBucketHead);
            byte** tail = (byte**)(bucket + (nint)freeLists->OffsetBucketTail);
            Debug.Assert((*head is null) == (*tail is null));
            byte** links = (byte**)item;
            links[2] = *head;
            links[-1] = (byte*)FreeListEmpty;
            if (freeLists->LinkPrevious != 0)
            {
                links[3] = null;
                if (*head is not null)
                {
                    ((byte**)*head)[3] = item;
                }
            }

            *head = item;
            if (*tail is null)
            {
                *tail = item;
            }
        }

        // The space in front of each pinned plug is free after compaction.
        [RuntimeExport("RhpGCHeapThreadGapsBeforePins")]
        internal static unsafe void RhpGCHeapThreadGapsBeforePins(PlanPlugsView* view)
        {
            for (*view->MarkStackBottom = 0; *view->MarkStackBottom != *view->MarkStackTop; (*view->MarkStackBottom)++)
            {
                byte* entry = PinnedPlugEntry(view, *view->MarkStackBottom);
                nuint size = *(nuint*)(entry + (nint)view->OffsetMarkLength);
                if (size == 0)
                {
                    continue;
                }

                byte* gap = *(byte**)(entry + (nint)view->OffsetMarkFirst) - (nint)size;
                int generation = view->Enter->RegionToGeneration[(nuint)gap >> view->Enter->SegmentShift] >> PlanGenerationShift;
                Debug.Assert(generation <= view->MaxGeneration);
                nuint startBrick = PlanBrickOf(view, gap);
                nuint endBrick = PlanBrickOf(view, gap + (nint)size);
                if (startBrick != endBrick)
                {
                    SetBrick(view->BrickTable, startBrick, (nint)(gap - PlanBrickAddress(view, startBrick)));
                    for (nuint brick = startBrick + 1; brick < endBrick; brick++)
                    {
                        SetBrick(view->BrickTable, brick, (nint)startBrick - (nint)brick);
                    }
                }

                if (size > ResetMemoryThreshold && generation == view->MaxGeneration)
                {
                    InternalCalls.RhpGCHeapPlanResetMemory(view->Heap, gap, size);
                }

                ThreadGap(&view->Start->Generations[generation], gap, size);
            }
        }
    }
}
