// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

using Internal.Runtime;

namespace System.Runtime
{
    internal static partial class RuntimeExports
    {
        private const nuint FreeListEmpty = 1;
        private const int MaxSohBucketCount = 13;
        private const int BackgroundGcStatePlanning = 1;

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct FreeListBucket
        {
            internal byte** Head;
            internal byte** Tail;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct FreeListInput
        {
            internal FreeListBucket* Buckets;
            internal nint* NewAllocation;
            internal nuint* FreeListSpace;
            internal nuint* FreeObjectSpace;
            internal byte** AllocPtr;
            internal byte** AllocLimit;
            internal long* AllocBytes;
            internal ulong* TotalAllocBytes;
            internal bool* Gen0AllocatedAfterGc;
            internal nuint Size;
            internal nuint AlignedMinObjectSize;
            internal nuint AlignedMinFreeList;
            internal nuint AllocationQuantum;
            internal nuint FirstBucketSize;
            internal nuint FreeObjectMethodTable;
            internal nuint NumComponentsOffset;
            internal nuint FreeObjectBaseSize;
            internal nuint ArrayBaseSize;
            internal nuint MinFreeList;
            internal nuint AlignmentConstant;
            internal nuint DefaultAlignedMinObjectSize;
            internal uint FirstBucket;
            internal uint BucketCount;
            internal uint ZeroingOptional;
            internal uint IsYoungestGeneration;
            internal uint IsMaxGeneration;
            internal uint IsSohGeneration;
            internal uint UseRegions;
            internal uint HeapVerifyGc;
            internal uint DoublyLinkedFreeList;
            internal nuint AllocationRunningAmountBefore;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct CommitAccountingView
        {
            internal nuint* HeapHardLimit;
            internal nuint* HeapHardLimitOh;
            internal nuint* CurrentTotalCommitted;
            internal nuint* CurrentTotalCommittedBookkeeping;
            internal nuint* CommittedByOh;
            internal nuint* CommittedByOhPerHeap;
            internal nuint PageSize;
            internal nuint CommitMinThreshold;
            internal int HeapNumber;
            internal int IgnoredBucket;
            internal uint UseRegions;
            internal uint TotalOhCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct SohTryFitView
        {
            internal HeapSegmentPrefix** EphemeralHeapSegment;
            internal byte** Allocated;
            internal uint* FgnMaxgenPercent;
            internal int* ShouldExpandInFullGc;
            internal uint UseRegions;
            internal uint HasHeapHardLimit;
            internal uint ClearSyncBlock;
            internal nuint EndGen0RegionSpace;
            internal nuint FreeRegionsSpace;
            internal nuint TotalCommitSpace;
            internal nuint HeapHardLimit;
            internal nuint CurrentTotalCommitted;
            internal byte* EndSpaceAfterGcDynamicData;
            internal nuint EndSpaceAfterGcMinSizeOffset;
            internal nuint EndSpaceAfterGcFl;
            internal uint SufficientGen0Space;
            internal uint NumHeaps;
            internal CommitAccountingView CommitAccounting;
        }

        private unsafe struct SohTryFitResult
        {
            internal byte* Start;
            internal nuint Limit;
            internal HeapSegmentPrefix* Segment;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct ExclusiveSyncView
        {
            internal byte** RwpObject;
            internal int* NeedsChecking;
            internal byte** AllocObjects;
            internal int SpinCount;
            internal int PendingAllocCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct UohMslView
        {
            internal int* Lock;
            internal int* GcStarted;
            internal int* SuspensionPending;
            internal uint NumProcessors;
            internal uint* YpSpinCountUnit;
            internal void* GcDoneEvent;
            internal int* GcInProgress;
            internal nint* HoldingThread;
            internal int* ReleasedByGc;
            internal int CurrentThreadCreatedByGc;
            internal uint IsMultipleHeaps;
            internal void* Heap;
            internal void* BackgroundGcDoneEvent;
            internal bool* UohMslBeforeGc;
            internal long* MslWaitTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct UohOuterAllocationView
        {
            internal nuint* HeapHardLimit;
            internal nuint LohPad;
            internal int Alignment;
            internal uint IsMultipleHeaps;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct UohBudgetView
        {
            internal nint* NewAllocation;
            internal uint* FgnMaxgenPercent;
            internal uint* Concurrent;
            internal bool* EnableFlTuning;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct UohTryFitView
        {
            internal FreeListBucket* Buckets;
            internal nint* NewAllocation;
            internal nuint* FreeListSpace;
            internal nuint* FreeObjectSpace;
            internal ulong* TotalAllocBytes;
            internal bool* Gen0AllocatedAfterGc;
            internal nuint AllocationQuantum;
            internal nuint FirstBucketSize;
            internal nuint FreeObjectMethodTable;
            internal nuint NumComponentsOffset;
            internal nuint FreeObjectBaseSize;
            internal nuint ArrayBaseSize;
            internal nuint MinObjectSize;
            internal nuint MinFreeList;
            internal nuint AlignmentConstant;
            internal nuint DefaultAlignmentConstant;
            internal uint BucketCount;
            internal uint IsYoungestGeneration;
            internal uint IsMaxGeneration;
            internal uint IsSohGeneration;
            internal uint UseRegions;
            internal uint HeapVerifyGc;
            internal uint DoublyLinkedFreeList;
            internal nuint* FreeListAllocated;
            internal uint* ConcurrentMarkInProgress;
            internal int* BackgroundRunning;
            internal nuint* BgcUohCurrentSize;
            internal int* BackgroundGcState;
            internal int* UohAllocThreadCount;
            internal ExclusiveSyncView* BgcAllocLock;
            internal nuint LohPaddingObjectSize;
            internal nuint UohDeleteFlag;
            internal uint ClearSyncBlock;
            internal nuint* BgcBeginUohSize;
            internal nuint* EndUohSize;
            internal nuint* BgcPlanningAllocation;
            internal nuint* BgcMarkingAllocation;
            internal nuint* NoBgcAllocation;
            internal nuint MinUohSize;
            internal float BgcNormalRatio;
            internal float BgcWaitRatio;
            internal nuint UohSegmentAlignment;
            internal nuint PageSize;
            internal int* LastGcBeforeOom;
            internal uint* FgnMaxgenPercent;
            internal nuint* FullCompactGcCount;
            internal HeapSegmentPrefix** Segment;
            internal CommitAccountingView CommitAccounting;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct UohTryFitInput
        {
            internal FreeListInput Common;
            internal nuint* FreeListAllocated;
            internal uint* ConcurrentMarkInProgress;
            internal int* BackgroundRunning;
            internal nuint* BgcUohCurrentSize;
            internal int* BackgroundGcState;
            internal int* UohAllocThreadCount;
            internal ExclusiveSyncView* BgcAllocLock;
            internal nuint LohPad;
            internal nuint UohDeleteFlag;
            internal uint ClearSyncBlock;
            internal uint HasFreeList;
            internal uint SearchSegments;
            internal HeapSegmentPrefix* Segment;
            internal nuint GrownLimit;
            internal nuint* BgcBeginUohSize;
            internal nuint* EndUohSize;
            internal nuint* BgcPlanningAllocation;
            internal nuint* BgcMarkingAllocation;
            internal nuint* NoBgcAllocation;
            internal nuint MinUohSize;
            internal float BgcNormalRatio;
            internal float BgcWaitRatio;
            internal nuint UohSegmentAlignment;
            internal nuint PageSize;
            internal int* LastGcBeforeOom;
            internal uint* FgnMaxgenPercent;
            internal nuint* FullCompactGcCount;
        }

        private const uint UohTryFitNone = 0;
        private const uint UohTryFitFreeList = 1;
        private const uint UohTryFitSegmentEnd = 2;
        private const uint UohTryFitGrowSegment = 3;

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct UohTryFitResult
        {
            internal byte* Start;
            internal nuint Limit;
            internal HeapSegmentPrefix* Segment;
            internal int Cookie;
            internal uint Status;
        }

        private static unsafe void AllocateUohObject(
            MethodTable* pEEType, nuint requestedSize, uint flags, nuint numElements, bool isSampled,
            nuint samplingBudget, bool randomizedSamplingEnabled, int generation, UohOuterAllocationView* view,
            void* result)
        {
#if TARGET_64BIT
            nuint maxObjectSize = (nuint)(long.MaxValue - 7 - (long)(3 * sizeof(nuint)));
#else
            nuint maxObjectSize = (nuint)(int.MaxValue - 7 - (int)(3 * sizeof(nuint)));
#endif
            if (requestedSize >= maxObjectSize)
            {
                InternalCalls.RhpGCHeapLeaveAllocationCritical();
                InternalCalls.RhpGCHeapUohReportObjectAllocationFailure(requestedSize, 1);
                return;
            }

            nuint alignedSize = (requestedSize + 7) & ~(nuint)7;
            nuint allocationSize = alignedSize + view->LohPad;
            GCAllocContext allocationContext = default;
            UohTryFitResult fitResult = default;
            int state = UohAllocationStateStart;
            int retryCount = 0;
            void* heap = null;

            do
            {
                if (view->IsMultipleHeaps != 0)
                {
                    bool hardLimitRetry = *view->HeapHardLimit != 0 && state == UohAllocationStateRetry;
                    heap = InternalCalls.RhpGCHeapUohSelectHeap(
                        &allocationContext, allocationSize, generation, hardLimitRetry ? 1 : 0);
                    if (hardLimitRetry && (heap is null || retryCount++ == UohAllocationRetryMaxCount))
                    {
                        InternalCalls.RhpGCHeapLeaveAllocationCritical();
                        InternalCalls.RhpGCHeapUohReportObjectAllocationFailure(requestedSize, 0);
                        return;
                    }
                }

                state = TryAllocateMoreSpaceUoh(
                    heap, &allocationContext, allocationSize, flags, generation, view->Alignment, &fitResult);
                if (state == UohAllocationStateRetry)
                {
                    InternalCalls.RhpGCHeapEnterAllocationCritical();
                }
            }
            while (state == UohAllocationStateRetry);

            if (state == UohAllocationStateCanAllocate)
            {
                InternalCalls.RhpGCHeapFinishUohAllocation(
                    heap, generation, allocationSize, &allocationContext, flags, view->Alignment, &fitResult,
                    alignedSize, pEEType, requestedSize, numElements, isSampled ? 1u : 0u, samplingBudget,
                    randomizedSamplingEnabled ? 1u : 0u, result);
                InternalCalls.RhpGCHeapLeaveAllocationCritical();
            }
            else
            {
                InternalCalls.RhpGCHeapUohReportObjectAllocationFailure(requestedSize, 0);
            }
        }

        private static unsafe int TryAllocateMoreSpaceUoh(
            void* heap, GCAllocContext* allocationContext, nuint size, uint flags, int generation, int alignment,
            UohTryFitResult* fitResult)
        {
            UohMslView view = default;
            InternalCalls.RhpGCHeapUohGetMslView(heap, &view);
            if (Volatile.Read(ref *view.GcStarted) != 0)
            {
                InternalCalls.RhpGCHeapLeaveAllocationCritical();
                WaitForGcDone(&view);
                return UohAllocationStateRetry;
            }

            int mslStatus = EnterSpinLockMslCore(&view, protectAllocation: true);
            if (mslStatus == UohMslRetryDifferentHeap)
            {
                return UohAllocationStateRetry;
            }

            UohBudgetView budget = default;
            InternalCalls.RhpGCHeapUohGetBudgetView(heap, generation, &budget);
            if (*budget.FgnMaxgenPercent != 0)
            {
                InternalCalls.RhpGCHeapUohCheckForFullGc(heap, generation, size);
            }

            if (InternalCalls.RhpGCHeapUohShouldTriggerServoGc() != 0)
            {
                mslStatus = TriggerGcForUohAllocation(&view, MaxGeneration, GcReasonBgcTuningLoh);
                if (mslStatus == UohMslRetryDifferentHeap)
                {
                    return UohAllocationStateRetry;
                }
            }
            else if ((budget.EnableFlTuning is null || !*budget.EnableFlTuning) && *budget.NewAllocation < 0)
            {
                bool recheckBudget = false;
                if (InternalCalls.RhpGCHeapUohShouldWaitForBackgroundHighMemory() != 0)
                {
                    mslStatus = UohWaitForBackground(heap, UohWaitReasonGen0Allocation, protectAllocation: true);
                    if (mslStatus == UohMslRetryDifferentHeap)
                    {
                        return UohAllocationStateRetry;
                    }
                    recheckBudget = true;
                }

                if ((!recheckBudget || *budget.NewAllocation < 0) && *budget.Concurrent == 0)
                {
                    mslStatus = TriggerGcForUohAllocation(&view, 0, GcReasonAllocLoh);
                    if (mslStatus == UohMslRetryDifferentHeap)
                    {
                        return UohAllocationStateRetry;
                    }
                }
            }

            int oomReason;
            return AllocateUoh(
                heap, generation, size, allocationContext, flags, alignment, fitResult, &oomReason,
                protectAllocation: true);
        }

        private static unsafe int TriggerGcForUohAllocation(UohMslView* view, int generation, int reason)
        {
            if (view->UohMslBeforeGc is not null)
            {
                *view->UohMslBeforeGc = true;
            }

            LeaveSpinLock(view);
            InternalCalls.RhpGCHeapLeaveAllocationCritical();
            InternalCalls.RhpGCHeapGarbageCollectGeneration((uint)generation, reason);
            return EnterSpinLockMsl(view, protectAllocation: true);
        }

        private static unsafe int UohYieldForBgc(void* heap, bool protectAllocation)
        {
            UohMslView* view = stackalloc UohMslView[1];
            InternalCalls.RhpGCHeapUohGetMslView(heap, view);

            // SPINLOCK_HISTORY is disabled for NativeAOT, so add_saved_spinlock_info is omitted.
            LeaveSpinLock(view);
            if (protectAllocation)
            {
                InternalCalls.RhpGCHeapLeaveAllocationCritical();
            }
            InternalCalls.RhpGCHeapYieldThreadForGc();
            return EnterSpinLockMsl(view, protectAllocation);
        }

        private static unsafe int UohWaitForBackground(void* heap, int waitReason, bool protectAllocation = false)
        {
            UohMslView* view = stackalloc UohMslView[1];
            InternalCalls.RhpGCHeapUohGetMslView(heap, view);

            LeaveSpinLock(view);
            if (protectAllocation)
            {
                InternalCalls.RhpGCHeapLeaveAllocationCritical();
            }
            InternalCalls.RhpGCHeapUohAllocWaitEvent(heap, waitReason, 1);
            InternalCalls.RhpGCHeapWaitForEvent(view->BackgroundGcDoneEvent, InfiniteTimeout);
            InternalCalls.RhpGCHeapUohAllocWaitEvent(heap, waitReason, 0);
            return EnterSpinLockMsl(view, protectAllocation);
        }

        private static unsafe bool TriggerFullCompactGcUoh(
            void* heap, UohTryFitInput* input, int* oomReason, int* mslStatus, bool protectAllocation)
        {
            *mslStatus = 0;
            if (*input->FgnMaxgenPercent != 0)
            {
                InternalCalls.RhpGCHeapUohSendFullGcNotification(heap);
            }

            nuint lastFullCompactGcCount = ReadUohFullCompactGcCount(input);
            if (*input->LastGcBeforeOom == 0)
            {
                *input->LastGcBeforeOom = 1;
            }

            if (input->BackgroundRunning is not null && Volatile.Read(ref *input->BackgroundRunning) != 0)
            {
                *mslStatus = UohWaitForBackground(heap, UohWaitReasonLohOutOfSpaceBackgroundGc, protectAllocation);
                if (*mslStatus == UohMslRetryDifferentHeap)
                {
                    return false;
                }
            }

            nuint currentFullCompactGcCount = ReadUohFullCompactGcCount(input);
            if (currentFullCompactGcCount > lastFullCompactGcCount)
            {
                return true;
            }

            UohMslView* view = stackalloc UohMslView[1];
            InternalCalls.RhpGCHeapUohGetMslView(heap, view);

            // Presence of this pointer mirrors BACKGROUND_GC; without it the native path holds the UOH MSL over GC.
            if (input->BackgroundRunning is not null)
            {
                if (view->UohMslBeforeGc is not null)
                {
                    *view->UohMslBeforeGc = true;
                }

                LeaveSpinLock(view);
                if (protectAllocation)
                {
                    InternalCalls.RhpGCHeapLeaveAllocationCritical();
                }
            }

            InternalCalls.RhpGCHeapGarbageCollectGeneration((uint)MaxGeneration, GcReasonOutOfSpaceLoh);

            if (input->BackgroundRunning is not null)
            {
                *mslStatus = EnterSpinLockMsl(view, protectAllocation);
            }

            currentFullCompactGcCount = ReadUohFullCompactGcCount(input);
            if (currentFullCompactGcCount == lastFullCompactGcCount)
            {
                *oomReason = OomReasonUnproductiveFullGc;
                return false;
            }

            return true;
        }

        private static unsafe int UohAcquireSegment(
            void* heap, UohTryFitInput* input, int generation, nuint segmentSize, int* oomReason, int* didFullCompactGc,
            int* mslStatus, bool protectAllocation)
        {
            UohMslView view = default;
            nuint lastFullCompactGcCount = 0;
            if (protectAllocation)
            {
                InternalCalls.RhpGCHeapUohGetMslView(heap, &view);
                lastFullCompactGcCount = ReadUohFullCompactGcCount(input);
                // A P/Invoke must not expose a managed frame holding the UOH lock to a blocking GC.
                LeaveSpinLock(&view);
                InternalCalls.RhpGCHeapLeaveAllocationCritical();
            }

            int result = InternalCalls.RhpGCHeapUohAcquireSegment(
                heap, generation, segmentSize, oomReason, didFullCompactGc, mslStatus, protectAllocation ? 1 : 0,
                lastFullCompactGcCount);
            if (protectAllocation && *mslStatus != UohMslRetryDifferentHeap)
            {
                *mslStatus = EnterSpinLockMsl(&view, protectAllocation: true);
                if (*mslStatus != UohMslRetryDifferentHeap &&
                    ReadUohFullCompactGcCount(input) > lastFullCompactGcCount)
                {
                    *didFullCompactGc = 1;
                }
            }

            return result;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe nuint ReadUohFullCompactGcCount(UohTryFitInput* input)
        {
            return ReadVolatile(input->FullCompactGcCount);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe void UnlinkFreeListItem(
            FreeListBucket* bucket, byte* item, byte* previous, bool repairList)
        {
            byte* next = ((byte**)item)[2];
            if (previous is not null)
            {
                ((byte**)previous)[2] = next;
            }
            else
            {
                *bucket->Head = next;
            }

            if (*bucket->Tail == item)
            {
                *bucket->Tail = previous;
            }

            if (repairList)
            {
                ((byte**)item)[3] = (byte*)FreeListEmpty;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe void MakeFreeObject(FreeListInput* input, byte* address, nuint size)
        {
            RhpGCHeapMakeUnusedArray(
                address, size, input->FreeObjectMethodTable, input->NumComponentsOffset,
                input->FreeObjectBaseSize, input->ArrayBaseSize, input->MinFreeList,
                2 * (nuint)sizeof(byte*), 3 * (nuint)sizeof(byte*), FreeListEmpty,
                input->AlignmentConstant, input->DefaultAlignedMinObjectSize,
                input->HeapVerifyGc, input->DoublyLinkedFreeList,
                sizeof(nuint) == sizeof(ulong) ? 1U : 0U);
        }

        private static unsafe void PrepareAllocationContext(FreeListInput* input, byte* start, nuint limitSize)
        {
            if (input->Gen0AllocatedAfterGc is not null && !*input->Gen0AllocatedAfterGc)
            {
                *input->Gen0AllocatedAfterGc = true;
            }

            nuint alignedMinObjectSize = input->AlignedMinObjectSize;
            byte* allocLimit = *input->AllocLimit;
            if (allocLimit != start && allocLimit + (nint)alignedMinObjectSize != start)
            {
                byte* hole = *input->AllocPtr;
                if (hole is not null)
                {
                    nuint acSize = unchecked((nuint)(allocLimit - hole));
                    *input->AllocBytes = unchecked(*input->AllocBytes - (long)acSize);
                    *input->TotalAllocBytes = unchecked(*input->TotalAllocBytes - (ulong)acSize);
                    nuint freeObjectSize = unchecked(acSize + alignedMinObjectSize);
                    MakeFreeObject(input, hole, freeObjectSize);
                    *input->FreeObjectSpace = unchecked(*input->FreeObjectSpace + freeObjectSize);
                }
                *input->AllocPtr = start;
            }
            else if (input->IsYoungestGeneration != 0)
            {
                if (input->UseRegions != 0 && *input->AllocPtr is null)
                {
                    *input->AllocPtr = start;
                }
                else
                {
                    MakeFreeObject(input, *input->AllocPtr, alignedMinObjectSize);
                    *input->AllocPtr += (nint)alignedMinObjectSize;
                }
            }

            *input->AllocLimit = start + (nint)limitSize - (nint)alignedMinObjectSize;
            nuint addedBytes = unchecked(limitSize - (input->IsSohGeneration != 0 ? alignedMinObjectSize : 0));
            *input->AllocBytes = unchecked(*input->AllocBytes + (long)addedBytes);
            *input->TotalAllocBytes = unchecked(*input->TotalAllocBytes + (ulong)addedBytes);
        }

        private static unsafe nuint LimitFromSize(FreeListInput* input, nuint size, nuint physicalLimit)
        {
            nuint paddedSize = unchecked(size + input->AlignedMinObjectSize);
            nuint minimumSize = input->ZeroingOptional == 0 && input->IsYoungestGeneration != 0
                ? input->AllocationQuantum : 0;
            nuint desiredSize = paddedSize > minimumSize ? paddedSize : minimumSize;
            nuint newPhysicalLimit = physicalLimit < desiredSize ? physicalLimit : desiredSize;
            nint logicalLimit = *input->NewAllocation > (nint)paddedSize
                ? *input->NewAllocation : (nint)paddedSize;
            return (nuint)(logicalLimit < (nint)newPhysicalLimit ? logicalLimit : (nint)newPhysicalLimit);
        }

        private static unsafe void ThreadFreeListItemFront(FreeListInput* input, byte* item, nuint size)
        {
            uint bucketIndex = 0;
            nuint bucketSize = input->FirstBucketSize;
            while (bucketIndex + 1 < input->BucketCount && size >= bucketSize)
            {
                bucketIndex++;
                bucketSize <<= 1;
            }

            FreeListBucket* bucket = input->Buckets + bucketIndex;
            byte* head = *bucket->Head;
            ((byte**)item)[2] = head;
            ((byte**)item)[-1] = (byte*)FreeListEmpty;
            if (*bucket->Tail is null)
            {
                *bucket->Tail = head;
            }
            if (input->DoublyLinkedFreeList != 0 && input->IsMaxGeneration != 0)
            {
                if (head is not null)
                {
                    ((byte**)head)[3] = item;
                }
                ((byte**)item)[3] = null;
            }

            *bucket->Head = item;
            if (*bucket->Tail is null)
            {
                *bucket->Tail = item;
            }
        }

        [UnmanagedCallersOnly(EntryPoint = "RhpGCHeapConsumeSohFreeList", CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe byte* RhpGCHeapConsumeSohFreeList(FreeListInput* input, nuint* limit)
        {
            return ConsumeSohFreeListCore(input, limit);
        }

        private static unsafe byte* ConsumeSohFreeListCore(FreeListInput* input, nuint* limit)
        {
            *limit = 0;
            bool discardIfNoFit = input->BucketCount == 1;
            nuint paddedSize = unchecked(input->Size + input->AlignedMinObjectSize);
            for (uint bucketIndex = input->FirstBucket; bucketIndex < input->BucketCount; bucketIndex++)
            {
                FreeListBucket* bucket = input->Buckets + bucketIndex;
                byte* previous = null;
                byte* item = *bucket->Head;
                while (item is not null)
                {
                    nuint itemSize = unchecked(
                        input->FreeObjectBaseSize + *(nuint*)(item + (nint)input->NumComponentsOffset));
                    if (paddedSize <= itemSize)
                    {
                        UnlinkFreeListItem(bucket, item, previous,
                            input->DoublyLinkedFreeList != 0 && !discardIfNoFit);

                        nuint allocationLimit = LimitFromSize(input, input->Size, itemSize);
                        *input->NewAllocation = unchecked(*input->NewAllocation - (nint)allocationLimit);

                        byte* remain = item + (nint)allocationLimit;
                        nuint remainSize = unchecked(itemSize - allocationLimit);
                        if (remainSize >= input->AlignedMinFreeList)
                        {
                            MakeFreeObject(input, remain, remainSize);
                            ThreadFreeListItemFront(input, remain, remainSize);
                        }
                        else
                        {
                            allocationLimit = unchecked(allocationLimit + remainSize);
                        }

                        *input->FreeListSpace = unchecked(*input->FreeListSpace - allocationLimit);
                        PrepareAllocationContext(input, item, allocationLimit);
                        *limit = allocationLimit;
                        return item;
                    }

                    byte* next = ((byte**)item)[2];
                    if (discardIfNoFit)
                    {
                        *input->FreeObjectSpace = unchecked(*input->FreeObjectSpace + itemSize);
                        UnlinkFreeListItem(bucket, item, previous, false);
                        *input->FreeListSpace = unchecked(*input->FreeListSpace - itemSize);
                    }
                    else
                    {
                        previous = item;
                    }
                    item = next;
                }
            }

            return null;
        }

        private static unsafe bool TryAllocateSohObject(
            MethodTable* pEEType, nuint requestedSize, uint flags, nuint numElements, byte* eeAllocContext,
            GCAllocContext* allocationContext, void* result)
        {
            FreeListInput input = default;
            FreeListBucket* buckets = stackalloc FreeListBucket[MaxSohBucketCount];
            InternalCalls.RhpGCHeapEnterAllocationCritical();
            if (InternalCalls.RhpGCHeapTryBeginSohAllocation(
                pEEType, requestedSize, flags, allocationContext, &input, buckets,
                (uint)MaxSohBucketCount) == 0)
            {
                InternalCalls.RhpGCHeapLeaveAllocationCritical();
                return false;
            }

            byte* allocationPointer = allocationContext->AllocPtr;
            byte* allocationLimit = allocationContext->AllocLimit;
            byte* combinedLimit = *(byte**)eeAllocContext;
            nuint availableSpace = unchecked((nuint)(allocationLimit - allocationPointer));
            nuint samplingBudget = 0;
            bool isSampled = false;
            bool randomizedSamplingEnabled = InternalCalls.RhpGCHeapIsRandomizedSamplingEnabled() != 0;
            if (randomizedSamplingEnabled)
            {
                samplingBudget = unchecked((nuint)(combinedLimit - allocationPointer));
                isSampled = combinedLimit < allocationLimit && samplingBudget < requestedSize;
            }

            SohTryFitView view = default;
            if (InternalCalls.RhpGCHeapSohGetTryFitView(&view) == 0)
            {
                InternalCalls.RhpGCHeapCancelSohAllocation(input.AllocationRunningAmountBefore);
                InternalCalls.RhpGCHeapLeaveAllocationCritical();
                return false;
            }

            SohTryFitResult fitResult = default;
            int oomReason;
            int state = AllocateSohMoreSpace(
                &input, &view, allocationContext, &fitResult, &oomReason);
            if (state == SohAllocationStateRetry)
            {
                return false;
            }

            if (state == SohAllocationStateCantAllocate)
            {
                InternalCalls.RhpGCHeapSohFinishFailure(input.Size, oomReason);
                InternalCalls.RhpGCHeapLeaveAllocationCritical();
                return true;
            }

            if (randomizedSamplingEnabled && requestedSize > availableSpace && !isSampled)
            {
                samplingBudget = unchecked(
                    (nuint)InternalCalls.RhpGCHeapComputeGeometricRandom() + availableSpace);
                isSampled = samplingBudget < requestedSize;
            }

            InternalCalls.RhpGCHeapFinishSohAllocation(
                fitResult.Start, fitResult.Limit, input.Size, allocationContext, flags, fitResult.Segment, pEEType,
                requestedSize, numElements, isSampled ? 1u : 0u, samplingBudget,
                randomizedSamplingEnabled ? 1u : 0u, result);

            InternalCalls.RhpGCHeapLeaveAllocationCritical();
            return true;
        }

        private static unsafe bool TryFitSoh(
            FreeListInput* input, SohTryFitView* view, GCAllocContext* allocationContext,
            int* commitFailed, int* shortSegmentEnd, SohTryFitResult* result)
        {
            *commitFailed = 0;
            if (shortSegmentEnd is not null)
            {
                *shortSegmentEnd = 0;
            }

            *result = default;
            byte* start = ConsumeSohFreeListCore(input, &result->Limit);
            if (start is not null)
            {
                result->Start = start;
                return true;
            }

            if (shortSegmentEnd is not null)
            {
                *shortSegmentEnd = IsShortOnEndOfSegment(view) ? 1 : 0;
            }

            if (shortSegmentEnd is not null && *shortSegmentEnd != 0)
            {
                return false;
            }

            HeapSegmentPrefix* segment = *view->EphemeralHeapSegment;
            while (segment is not null)
            {
                if (TryFitSohSegmentEnd(input, view, segment, commitFailed, result))
                {
                    return true;
                }

                if (view->UseRegions == 0)
                {
                    return false;
                }

                HeapSegmentPrefix* nextSegment = InternalCalls.RhpGCHeapSohAdvanceRegion(allocationContext, segment);
                if (nextSegment is null)
                {
                    *commitFailed = 1;
                    return false;
                }

                segment = nextSegment;
            }

            return false;
        }

        private static unsafe bool IsShortOnEndOfSegment(SohTryFitView* view)
        {
            if (InternalCalls.RhpGCHeapSohGetShortOnEndOfSegView(view) == 0)
            {
                return false;
            }

            nuint endSpaceAfterGc = EndSpaceAfterGc(
                view->EndSpaceAfterGcDynamicData,
                view->EndSpaceAfterGcMinSizeOffset,
                view->EndSpaceAfterGcFl);
            bool sufficientSpace;
            if (view->UseRegions != 0)
            {
                Debug.Assert(view->EndGen0RegionSpace != unchecked((nuint)(-1)));
                sufficientSpace = SufficientSpaceRegionsForAllocation(
                    view->EndGen0RegionSpace,
                    endSpaceAfterGc,
                    view->FreeRegionsSpace,
                    view->TotalCommitSpace,
                    view->HeapHardLimit,
                    view->CurrentTotalCommitted,
                    view->NumHeaps) != 0;
            }
            else
            {
                HeapSegmentPrefix* segment = *view->EphemeralHeapSegment;
                sufficientSpace = SufficientSpaceEndSeg(
                    segment->Allocated,
                    segment->Committed,
                    segment->Reserved,
                    endSpaceAfterGc,
                    view->HeapHardLimit,
                    view->CurrentTotalCommitted,
                    view->NumHeaps) != 0;
            }

            if (!sufficientSpace)
            {
                sufficientSpace = view->SufficientGen0Space != 0;
            }

            return !sufficientSpace;
        }

        private static unsafe bool TryFitSohSegmentEnd(
            FreeListInput* input, SohTryFitView* view, HeapSegmentPrefix* segment,
            int* commitFailed, SohTryFitResult* result)
        {
            *commitFailed = 0;
            nuint pad = input->AlignedMinObjectSize;
            byte* allocated = *view->Allocated;
            byte* end = segment->Committed - (nint)pad;
            nuint limit;

            if (SizeFits(input, input->Size, allocated, end))
            {
                limit = LimitFromSize(input, input->Size, (nuint)(end - allocated));
            }
            else
            {
                end = segment->Reserved - (nint)pad;
                if (segment->Reserved == segment->Committed ||
                    !SizeFits(input, input->Size, allocated, end))
                {
                    return false;
                }

                limit = LimitFromSize(input, input->Size, (nuint)(end - allocated));
                int hardLimitShortSegmentEnd;
                if (!TryGrowHeapSegment(
                    &view->CommitAccounting, segment, allocated + (nint)limit, &hardLimitShortSegmentEnd))
                {
                    if (view->UseRegions != 0 || hardLimitShortSegmentEnd == 0)
                    {
                        *commitFailed = 1;
                    }
                    else
                    {
                        Debug.Assert(view->HasHeapHardLimit != 0);
                    }

                    return false;
                }
            }

            *input->NewAllocation = unchecked(*input->NewAllocation - (nint)limit);

            if (view->ClearSyncBlock != 0)
            {
                ((void**)allocated)[-1] = null;
                Interlocked.MemoryBarrier();
            }

            byte* oldAllocated = allocated;
            if (input->ZeroingOptional != 0 &&
                (allocated == *input->AllocLimit ||
                    allocated == *input->AllocLimit + (nint)pad))
            {
                Debug.Assert(input->IsYoungestGeneration != 0);
                Debug.Assert(allocated > *input->AllocPtr);

                nuint extra = (nuint)(allocated - *input->AllocPtr);
                limit = unchecked(limit - extra);
                *input->NewAllocation = unchecked(*input->NewAllocation + (nint)extra);
                limit = unchecked(limit + pad);
            }

            *view->Allocated = oldAllocated + (nint)limit;
            PrepareAllocationContext(input, oldAllocated, limit);
            result->Start = oldAllocated;
            result->Limit = limit;
            result->Segment = segment;
            return true;
        }

        private static unsafe bool TryGrowHeapSegment(
            CommitAccountingView* accounting, HeapSegmentPrefix* segment, byte* highAddress,
            int* hardLimitExceeded)
        {
            Debug.Assert(highAddress <= segment->Reserved);

            if (hardLimitExceeded is not null)
            {
                *hardLimitExceeded = 0;
            }

            nuint committed = (nuint)segment->Committed;
            nuint reserved = (nuint)segment->Reserved;
            if (AlignOnPage((nuint)highAddress, accounting->PageSize) > reserved)
            {
                return false;
            }

            if ((nuint)highAddress <= committed)
            {
                return true;
            }

            nuint commitSize = AlignOnPage(
                unchecked((nuint)(highAddress - segment->Committed)), accounting->PageSize);
            if (commitSize < accounting->CommitMinThreshold)
            {
                commitSize = accounting->CommitMinThreshold;
            }

            nuint available = unchecked(reserved - committed);
            if (commitSize > available)
            {
                commitSize = available;
            }

            if (commitSize == 0)
            {
                return false;
            }

            return TryVirtualCommitForSegment(accounting, segment, highAddress, commitSize, hardLimitExceeded);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static nuint AlignOnPage(nuint value, nuint pageSize)
        {
            return unchecked((value + pageSize - 1) & ~(pageSize - 1));
        }

        private static unsafe int AllocateSohMoreSpace(
            FreeListInput* input, SohTryFitView* view, GCAllocContext* allocationContext,
            SohTryFitResult* fitResult, int* oomReason)
        {
            int state = SohAllocationStateStart;
            *oomReason = OomReasonNoFailure;

            InternalCalls.RhpGCHeapLeaveAllocationCritical();
            int initialMslStatus = InternalCalls.RhpGCHeapSohSpinForBackground();
            if (initialMslStatus == SohMslRetryDifferentHeap)
            {
                return SohAllocationStateRetry;
            }

            InternalCalls.RhpGCHeapEnterAllocationCritical();

            while (true)
            {
                switch (state)
                {
                    case SohAllocationStateCanAllocate:
                    case SohAllocationStateCantAllocate:
                        return state;

                    case SohAllocationStateStart:
                        state = SohAllocationStateTryFit;
                        break;

                    case SohAllocationStateTryFit:
                    {
                        int commitFailed = 0;
                        bool canUseExisting = TryFitSoh(
                            input, view, allocationContext, &commitFailed, null, fitResult);
                        state = canUseExisting ? SohAllocationStateCanAllocate :
                            commitFailed != 0 ? SohAllocationStateTriggerFullCompactGc :
                            SohAllocationStateTriggerEphemeralGc;
                        break;
                    }

                    case SohAllocationStateTryFitAfterBackgroundGc:
                    {
                        int commitFailed = 0;
                        int shortSegmentEnd = 0;
                        bool canUseExisting = TryFitSoh(
                            input, view, allocationContext, &commitFailed, &shortSegmentEnd, fitResult);
                        state = canUseExisting ? SohAllocationStateCanAllocate :
                            shortSegmentEnd != 0 ? SohAllocationStateTriggerSecondEphemeralGc :
                            SohAllocationStateTriggerFullCompactGc;
                        break;
                    }

                    case SohAllocationStateTryFitAfterCompactGc:
                    {
                        int commitFailed = 0;
                        int shortSegmentEnd = 0;
                        bool canUseExisting = TryFitSoh(
                            input, view, allocationContext, &commitFailed, &shortSegmentEnd, fitResult);
                        if (canUseExisting)
                        {
                            state = SohAllocationStateCanAllocate;
                        }
                        else if (shortSegmentEnd != 0)
                        {
                            state = SohAllocationStateCantAllocate;
                            *oomReason = OomReasonBudget;
                        }
                        else
                        {
                            Debug.Assert(commitFailed != 0 || view->HasHeapHardLimit != 0);
                            state = SohAllocationStateCantAllocate;
                            *oomReason = OomReasonCantCommit;
                        }

                        break;
                    }

                    case SohAllocationStateCheckAndWaitForBackground:
                    {
                        int didFullCompactGc = 0;
                        int mslStatus;
                        InternalCalls.RhpGCHeapLeaveAllocationCritical();
                        InternalCalls.RhpGCHeapSohCheckAndWaitForBgc(&didFullCompactGc, &mslStatus);
                        if (mslStatus == SohMslRetryDifferentHeap)
                        {
                            return SohAllocationStateRetry;
                        }

                        InternalCalls.RhpGCHeapEnterAllocationCritical();
                        state = didFullCompactGc != 0 ? SohAllocationStateTryFitAfterCompactGc :
                            SohAllocationStateTryFitAfterBackgroundGc;
                        break;
                    }

                    case SohAllocationStateTriggerEphemeralGc:
                    {
                        int mslStatus;
                        InternalCalls.RhpGCHeapLeaveAllocationCritical();
                        bool didFullCompactGc =
                            InternalCalls.RhpGCHeapSohTriggerEphemeralGc(&mslStatus) != 0;
                        if (mslStatus == SohMslRetryDifferentHeap)
                        {
                            return SohAllocationStateRetry;
                        }

                        InternalCalls.RhpGCHeapEnterAllocationCritical();
                        if (didFullCompactGc)
                        {
                            state = SohAllocationStateTryFitAfterCompactGc;
                            break;
                        }

                        int commitFailed = 0;
                        int shortSegmentEnd = 0;
                        bool canUseExisting = TryFitSoh(
                            input, view, allocationContext, &commitFailed, &shortSegmentEnd, fitResult);
                        bool backgroundGcInProgress = InternalCalls.RhpGCHeapIsBackgroundRunning() != 0;
                        if (canUseExisting)
                        {
                            state = SohAllocationStateCanAllocate;
                        }
                        else if (shortSegmentEnd != 0)
                        {
                            state = view->UseRegions == 0 && *view->ShouldExpandInFullGc != 0 ?
                                SohAllocationStateTriggerFullCompactGc :
                                backgroundGcInProgress ? SohAllocationStateCheckAndWaitForBackground :
                                SohAllocationStateTriggerFullCompactGc;
                        }
                        else if (commitFailed != 0)
                        {
                            state = SohAllocationStateTriggerFullCompactGc;
                        }

                        break;
                    }

                    case SohAllocationStateTriggerSecondEphemeralGc:
                    {
                        int mslStatus;
                        InternalCalls.RhpGCHeapLeaveAllocationCritical();
                        bool didFullCompactGc =
                            InternalCalls.RhpGCHeapSohTriggerEphemeralGc(&mslStatus) != 0;
                        if (mslStatus == SohMslRetryDifferentHeap)
                        {
                            return SohAllocationStateRetry;
                        }

                        InternalCalls.RhpGCHeapEnterAllocationCritical();
                        if (didFullCompactGc)
                        {
                            state = SohAllocationStateTryFitAfterCompactGc;
                            break;
                        }

                        int commitFailed = 0;
                        int shortSegmentEnd = 0;
                        bool canUseExisting = TryFitSoh(
                            input, view, allocationContext, &commitFailed, &shortSegmentEnd, fitResult);
                        if (shortSegmentEnd != 0 || commitFailed != 0)
                        {
                            state = SohAllocationStateTriggerFullCompactGc;
                        }
                        else
                        {
                            Debug.Assert(canUseExisting);
                            state = SohAllocationStateCanAllocate;
                        }
                        break;
                    }

                    case SohAllocationStateTriggerFullCompactGc:
                    {
                        if (*view->FgnMaxgenPercent != 0)
                        {
                            InternalCalls.RhpGCHeapSohSendFullGcNotification();
                        }

                        int mslStatus;
                        int oom;
                        InternalCalls.RhpGCHeapLeaveAllocationCritical();
                        bool gotFullCompactGc =
                            InternalCalls.RhpGCHeapSohTriggerFullCompactGc(&oom, &mslStatus) != 0;
                        if (mslStatus == SohMslRetryDifferentHeap)
                        {
                            return SohAllocationStateRetry;
                        }

                        *oomReason = oom;
                        InternalCalls.RhpGCHeapEnterAllocationCritical();
                        state = gotFullCompactGc ? SohAllocationStateTryFitAfterCompactGc :
                            SohAllocationStateCantAllocate;
                        break;
                    }

                    default:
                        Debug.Assert(false);
                        break;
                }
            }
        }

        // Mirrors gc_heap::uoh_try_fit while the allocation lock is held. Native code grows segments, and
        // finishes the allocation after the lock is released. A BGC cookie taken here is released before
        // returning, so it is never pending across the native/managed boundary.
        [UnmanagedCallersOnly(EntryPoint = "RhpGCHeapUohTryFit", CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe void RhpGCHeapUohTryFit(UohTryFitInput* uohInput, UohTryFitResult* result)
        {
            TryFitUoh(uohInput, result);
        }

        [UnmanagedCallersOnly(EntryPoint = "RhpGCHeapAllocateUoh", CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe int RhpGCHeapAllocateUoh(
            void* heap, int generation, nuint size, void* allocationContext, uint flags, int alignmentConstant,
            UohTryFitResult* result, int* oomReason)
        {
            UohMslView view = default;
            InternalCalls.RhpGCHeapUohGetMslView(heap, &view);
            bool protectAllocation = view.BackgroundGcDoneEvent is not null;
            if (!protectAllocation)
            {
                InternalCalls.RhpGCHeapLeaveAllocationCritical();
            }

            return AllocateUoh(
                heap, generation, size, allocationContext, flags, alignmentConstant, result, oomReason,
                protectAllocation);
        }

        private static unsafe int AllocateUoh(
            void* heap, int generation, nuint size, void* allocationContext, uint flags, int alignmentConstant,
            UohTryFitResult* result, int* oomReason, bool protectAllocation)
        {
            int bucketCount = InternalCalls.RhpGCHeapUohGetBucketCount(heap, generation);
            FreeListBucket* buckets = stackalloc FreeListBucket[bucketCount];
            UohTryFitInput* input = stackalloc UohTryFitInput[1];
            ExclusiveSyncView* bgcAllocLockView = stackalloc ExclusiveSyncView[1];
            *input = default;
            *bgcAllocLockView = default;
            *result = default;
            *oomReason = 0;
            CommitAccountingView commitAccounting = default;

            HeapSegmentPrefix** allocationSegment = PopulateUohTryFitInput(
                heap, generation, size, allocationContext, flags, alignmentConstant, input, buckets, bucketCount,
                bgcAllocLockView, &commitAccounting);

            int state = UohAllocationStateStart;
            nuint currentFullCompactGcCount = 0;

            if (input->BackgroundRunning != null)
            {
                if (*input->BackgroundRunning != 0)
                {
                    if (*input->BackgroundGcState == BackgroundGcStatePlanning)
                    {
                        *input->BgcPlanningAllocation = unchecked(*input->BgcPlanningAllocation + size);
                    }
                    else
                    {
                        *input->BgcMarkingAllocation = unchecked(*input->BgcMarkingAllocation + size);
                    }
                }
                else
                {
                    *input->NoBgcAllocation = unchecked(*input->NoBgcAllocation + size);
                }
            }

            if (input->BackgroundRunning is not null && *input->BackgroundRunning != 0)
            {
                int bgcAction = GetInitialUohBackgroundAction(input);
                // Calls below transition only after allocation-critical state is cleared and no BGC cookie is active.
                if (bgcAction == UohBackgroundActionYield)
                {
                    int mslStatus = UohYieldForBgc(heap, protectAllocation);
                    if (mslStatus == UohMslRetryDifferentHeap)
                    {
                        return UohAllocationStateRetry;
                    }
                }
                else if (bgcAction == UohBackgroundActionWait)
                {
                    int mslStatus = UohWaitForBackground(heap, UohWaitReasonAllocDuringBackgroundGc, protectAllocation);
                    if (mslStatus == UohMslRetryDifferentHeap)
                    {
                        return UohAllocationStateRetry;
                    }
                }
            }

            while (true)
            {
                InternalCalls.RhpGCHeapUohUpdateState(heap, state);

                switch (state)
                {
                    case UohAllocationStateStart:
                        state = UohAllocationStateTryFit;
                        break;

                    case UohAllocationStateTryFit:
                    case UohAllocationStateTryFitNewSegment:
                    case UohAllocationStateTryFitAfterCompactGc:
                    case UohAllocationStateTryFitAfterBackgroundGc:
                    {
                        int commitFailed;
                        bool canUseExisting = TryFitUohWithGrowth(
                            input, &commitAccounting, allocationSegment, result, size, protectAllocation, out commitFailed);
                        if (commitFailed != 0)
                        {
                            *oomReason = OomReasonCantCommit;
                        }

                        // A successful fit remains allocation-critical until native allocation completion.
                        state = state switch
                        {
                            UohAllocationStateTryFit =>
                                canUseExisting ? UohAllocationStateCanAllocate :
                                commitFailed != 0 ? UohAllocationStateTriggerFullCompactGc : UohAllocationStateAcquireSegment,
                            UohAllocationStateTryFitNewSegment =>
                                canUseExisting ? UohAllocationStateCanAllocate : UohAllocationStateTryFit,
                            UohAllocationStateTryFitAfterCompactGc =>
                                canUseExisting ? UohAllocationStateCanAllocate :
                                commitFailed != 0 ? UohAllocationStateCantAllocate : UohAllocationStateAcquireAfterCompactGc,
                            _ =>
                                canUseExisting ? UohAllocationStateCanAllocate :
                                commitFailed != 0 ? UohAllocationStateTriggerFullCompactGc : UohAllocationStateAcquireAfterBackgroundGc,
                        };
                        break;
                    }

                    case UohAllocationStateAcquireSegment:
                    {
                        currentFullCompactGcCount = ReadUohFullCompactGcCount(input);
                        int didFullCompactGc;
                        int mslStatus;
                        int canGetNewSegment = UohAcquireSegment(
                            heap, input, generation, GetUohSegmentSize(input, size), oomReason, &didFullCompactGc,
                            &mslStatus, protectAllocation);
                        if (mslStatus == UohMslRetryDifferentHeap)
                        {
                            return UohAllocationStateRetry;
                        }

                        state = canGetNewSegment != 0 ? UohAllocationStateTryFitNewSegment :
                            didFullCompactGc != 0 ? UohAllocationStateCheckRetrySegment :
                            UohAllocationStateCheckAndWaitForBackground;
                        break;
                    }

                    case UohAllocationStateAcquireAfterCompactGc:
                    {
                        currentFullCompactGcCount = ReadUohFullCompactGcCount(input);
                        int didFullCompactGc;
                        int mslStatus;
                        int canGetNewSegment = UohAcquireSegment(
                            heap, input, generation, GetUohSegmentSize(input, size), oomReason, &didFullCompactGc,
                            &mslStatus, protectAllocation);
                        if (mslStatus == UohMslRetryDifferentHeap)
                        {
                            return UohAllocationStateRetry;
                        }

                        state = canGetNewSegment != 0 ? UohAllocationStateTryFitAfterCompactGc :
                            UohAllocationStateCheckRetrySegment;
                        break;
                    }

                    case UohAllocationStateAcquireAfterBackgroundGc:
                    {
                        currentFullCompactGcCount = ReadUohFullCompactGcCount(input);
                        int didFullCompactGc;
                        int mslStatus;
                        int canGetNewSegment = UohAcquireSegment(
                            heap, input, generation, GetUohSegmentSize(input, size), oomReason, &didFullCompactGc,
                            &mslStatus, protectAllocation);
                        if (mslStatus == UohMslRetryDifferentHeap)
                        {
                            return UohAllocationStateRetry;
                        }

                        state = canGetNewSegment != 0 ? UohAllocationStateTryFitNewSegment :
                            didFullCompactGc != 0 ? UohAllocationStateCheckRetrySegment :
                            UohAllocationStateTriggerFullCompactGc;
                        break;
                    }

                    case UohAllocationStateCheckAndWaitForBackground:
                    {
                        bool bgcInProgress = input->BackgroundRunning is not null &&
                            Volatile.Read(ref *input->BackgroundRunning) != 0;
                        bool didFullCompactGc = false;
                        if (bgcInProgress)
                        {
                            nuint lastFullCompactGcCount = ReadUohFullCompactGcCount(input);
                            int mslStatus = UohWaitForBackground(
                                heap, UohWaitReasonLohOutOfSpaceBackgroundGc, protectAllocation);
                            if (mslStatus == UohMslRetryDifferentHeap)
                            {
                                return UohAllocationStateRetry;
                            }

                            nuint fullCompactGcCountAfterWait = ReadUohFullCompactGcCount(input);
                            didFullCompactGc = fullCompactGcCountAfterWait > lastFullCompactGcCount;
                        }

                        state = !bgcInProgress ? UohAllocationStateTriggerFullCompactGc :
                            didFullCompactGc ? UohAllocationStateTryFitAfterCompactGc :
                            UohAllocationStateTryFitAfterBackgroundGc;
                        break;
                    }

                    case UohAllocationStateTriggerFullCompactGc:
                    {
                        int oom = *oomReason;
                        int mslStatus;
                        bool gotFullCompactGc = TriggerFullCompactGcUoh(heap, input, &oom, &mslStatus, protectAllocation);
                        if (mslStatus == UohMslRetryDifferentHeap)
                        {
                            return UohAllocationStateRetry;
                        }

                        if (gotFullCompactGc)
                        {
                            state = UohAllocationStateTryFitAfterCompactGc;
                        }
                        else
                        {
                            *oomReason = oom;
                            state = UohAllocationStateCantAllocate;
                        }
                        break;
                    }

                    case UohAllocationStateCheckRetrySegment:
                    {
                        ulong allocatedSinceCompactGc;
                        ulong totalAllocatedSinceCompactGc;
                        InternalCalls.RhpGCHeapUohGetRetryMetrics(
                            heap, &allocatedSinceCompactGc, &totalAllocatedSinceCompactGc);
                        nuint segmentSize = GetUohSegmentSize(input, size);
                        ulong retryThreshold = unchecked(2 * (ulong)segmentSize);
                        bool shouldRetryGc = allocatedSinceCompactGc >= retryThreshold ||
                            totalAllocatedSinceCompactGc >= retryThreshold;
                        bool shouldRetryGetSegment = false;
                        if (!shouldRetryGc)
                        {
                            nuint lastFullCompactGcCount = currentFullCompactGcCount;
                            currentFullCompactGcCount = ReadUohFullCompactGcCount(input);
                            shouldRetryGetSegment = currentFullCompactGcCount > lastFullCompactGcCount;
                        }

                        state = shouldRetryGc ? UohAllocationStateTriggerFullCompactGc :
                            shouldRetryGetSegment ? UohAllocationStateTryFitAfterCompactGc :
                            UohAllocationStateCantAllocate;
                        break;
                    }

                    case UohAllocationStateCanAllocate:
                        return state;

                    case UohAllocationStateCantAllocate:
                    {
                        int retryEnabled;
                        nuint hardLimit;
                        nuint currentTotalCommitted;
                        nuint minSize;
                        nuint commitMinThreshold;
                        bool shouldRetryOtherHeap = false;
                        if (*oomReason != OomReasonCantCommit)
                        {
                            InternalCalls.RhpGCHeapUohGetOtherHeapRetryData(
                                heap, generation, &retryEnabled, &hardLimit, &currentTotalCommitted,
                                &minSize, &commitMinThreshold);
                            nuint slackSpace = minSize > commitMinThreshold ? minSize : commitMinThreshold;
                            shouldRetryOtherHeap = retryEnabled != 0 &&
                                unchecked(currentTotalCommitted + size) < unchecked(hardLimit - slackSpace);
                        }

                        if (shouldRetryOtherHeap)
                        {
                            state = UohAllocationStateRetry;
                        }
                        else
                        {
                            InternalCalls.RhpGCHeapUohFinishFailure(heap, size, *oomReason);
                            if (protectAllocation)
                            {
                                InternalCalls.RhpGCHeapLeaveAllocationCritical();
                            }
                            return state;
                        }

                        InternalCalls.RhpGCHeapUohFinishFailure(heap, size, 0);
                        if (protectAllocation)
                        {
                            InternalCalls.RhpGCHeapLeaveAllocationCritical();
                        }
                        return state;
                    }

                    default:
                        *oomReason = OomReasonUnproductiveFullGc;
                        state = UohAllocationStateCantAllocate;
                        break;
                }
            }
        }

        private static unsafe HeapSegmentPrefix** PopulateUohTryFitInput(
            void* heap, int generation, nuint size, void* allocationContext, uint flags, int alignmentConstant,
            UohTryFitInput* input, FreeListBucket* buckets, int bucketCount, ExclusiveSyncView* bgcAllocLockView,
            CommitAccountingView* commitAccounting)
        {
            UohTryFitView* view = stackalloc UohTryFitView[1];
            InternalCalls.RhpGCHeapUohGetTryFitView(
                heap, generation, view, buckets, (uint)bucketCount, bgcAllocLockView);

            GCAllocContext* allocContext = (GCAllocContext*)allocationContext;
            FreeListInput* common = &input->Common;
            common->Buckets = view->Buckets;
            common->NewAllocation = view->NewAllocation;
            common->FreeListSpace = view->FreeListSpace;
            common->FreeObjectSpace = view->FreeObjectSpace;
            common->AllocPtr = &allocContext->AllocPtr;
            common->AllocLimit = &allocContext->AllocLimit;
            common->AllocBytes = &allocContext->AllocBytes;
            common->TotalAllocBytes = view->TotalAllocBytes;
            common->Gen0AllocatedAfterGc = view->Gen0AllocatedAfterGc;
            common->Size = size;
            common->AlignedMinObjectSize = Align(view->MinObjectSize, (nuint)alignmentConstant);
            common->AlignedMinFreeList = Align(view->MinFreeList, (nuint)alignmentConstant);
            common->AllocationQuantum = view->AllocationQuantum;
            common->FirstBucketSize = view->FirstBucketSize;
            common->FreeObjectMethodTable = view->FreeObjectMethodTable;
            common->NumComponentsOffset = view->NumComponentsOffset;
            common->FreeObjectBaseSize = view->FreeObjectBaseSize;
            common->ArrayBaseSize = view->ArrayBaseSize;
            common->MinFreeList = view->MinFreeList;
            common->AlignmentConstant = view->AlignmentConstant;
            common->DefaultAlignedMinObjectSize = Align(
                view->MinObjectSize, view->DefaultAlignmentConstant);
            common->BucketCount = view->BucketCount;
            common->ZeroingOptional =
                (flags & (uint)GC_ALLOC_FLAGS.GC_ALLOC_ZEROING_OPTIONAL) != 0 ? 1U : 0U;
            common->IsYoungestGeneration = view->IsYoungestGeneration;
            common->IsMaxGeneration = view->IsMaxGeneration;
            common->IsSohGeneration = view->IsSohGeneration;
            common->UseRegions = view->UseRegions;
            common->HeapVerifyGc = view->HeapVerifyGc;
            common->DoublyLinkedFreeList = view->DoublyLinkedFreeList;
            *commitAccounting = view->CommitAccounting;

            input->FreeListAllocated = view->FreeListAllocated;
            input->ConcurrentMarkInProgress = view->ConcurrentMarkInProgress;
            input->BackgroundRunning = view->BackgroundRunning;
            input->BgcUohCurrentSize = view->BgcUohCurrentSize;
            input->BackgroundGcState = view->BackgroundGcState;
            input->UohAllocThreadCount = view->UohAllocThreadCount;
            input->BgcAllocLock = view->BgcAllocLock;
            input->LohPad = generation == LohGeneration
                ? Align(view->LohPaddingObjectSize, (nuint)alignmentConstant)
                : 0;
            input->UohDeleteFlag = view->UohDeleteFlag;
            input->ClearSyncBlock = view->ClearSyncBlock;
            input->HasFreeList = 0;
            input->SearchSegments = 0;
            input->Segment = *view->Segment;
            input->GrownLimit = 0;
            input->BgcBeginUohSize = view->BgcBeginUohSize;
            input->EndUohSize = view->EndUohSize;
            input->BgcPlanningAllocation = view->BgcPlanningAllocation;
            input->BgcMarkingAllocation = view->BgcMarkingAllocation;
            input->NoBgcAllocation = view->NoBgcAllocation;
            input->MinUohSize = view->MinUohSize;
            input->BgcNormalRatio = view->BgcNormalRatio;
            input->BgcWaitRatio = view->BgcWaitRatio;
            input->UohSegmentAlignment = view->UohSegmentAlignment;
            input->PageSize = view->PageSize;
            input->LastGcBeforeOom = view->LastGcBeforeOom;
            input->FgnMaxgenPercent = view->FgnMaxgenPercent;
            input->FullCompactGcCount = view->FullCompactGcCount;
            common->FirstBucket = FirstSuitableUohBucket(common, size);
            // This points at the native generation field, not into the temporary view.
            return view->Segment;
        }

        private const int UohAllocationStateStart = 0;
        private const int UohAllocationStateCanAllocate = 1;
        private const int UohAllocationStateCantAllocate = 2;
        private const int UohAllocationStateRetry = 3;
        private const int UohAllocationStateTryFit = 4;
        private const int UohAllocationStateTryFitNewSegment = 5;
        private const int UohAllocationStateTryFitAfterCompactGc = 6;
        private const int UohAllocationStateTryFitAfterBackgroundGc = 7;
        private const int UohAllocationStateAcquireSegment = 11;
        private const int UohAllocationStateAcquireAfterCompactGc = 12;
        private const int UohAllocationStateAcquireAfterBackgroundGc = 13;
        private const int UohAllocationStateCheckAndWaitForBackground = 14;
        private const int UohAllocationStateTriggerFullCompactGc = 15;
        private const int UohAllocationStateCheckRetrySegment = 18;

        private const int SohAllocationStateStart = 0;
        private const int SohAllocationStateCanAllocate = 1;
        private const int SohAllocationStateCantAllocate = 2;
        private const int SohAllocationStateRetry = 3;
        private const int SohAllocationStateTryFit = 4;
        private const int SohAllocationStateTryFitAfterCompactGc = 6;
        private const int SohAllocationStateTryFitAfterBackgroundGc = 7;
        private const int SohAllocationStateCheckAndWaitForBackground = 14;
        private const int SohAllocationStateTriggerFullCompactGc = 15;
        private const int SohAllocationStateTriggerEphemeralGc = 16;
        private const int SohAllocationStateTriggerSecondEphemeralGc = 17;

        private const int UohBackgroundActionYield = 1;
        private const int UohBackgroundActionWait = 2;
        private const int UohAllocationRetryMaxCount = 2;
        private const int UohMslRetryDifferentHeap = 1;
        private const int SohMslRetryDifferentHeap = 1;
        private const int UohWaitReasonGen0Allocation = 2;
        private const int UohWaitReasonLohOutOfSpaceBackgroundGc = 7;
        private const int UohWaitReasonAllocDuringBackgroundGc = 11;
        private const int GcReasonAllocLoh = 4;
        private const int GcReasonOutOfSpaceLoh = 6;
        private const int GcReasonBgcTuningLoh = 15;
        private const int OomReasonNoFailure = 0;
        private const int OomReasonBudget = 1;
        private const int OomReasonCantCommit = 2;
        private const int OomReasonUnproductiveFullGc = 6;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe int GetInitialUohBackgroundAction(UohTryFitInput* input)
        {
            nuint currentSize = *input->BgcUohCurrentSize;
            if (currentSize < unchecked(input->MinUohSize * 10))
            {
                return 0;
            }

            if (input->Common.UseRegions == 0 && *input->BgcBeginUohSize >= unchecked(2 * *input->EndUohSize))
            {
                return UohBackgroundActionWait;
            }

            nuint sizeIncreased = unchecked(currentSize - *input->BgcBeginUohSize);
            float increasedRatio = (float)sizeIncreased / (float)*input->BgcBeginUohSize;
            if (increasedRatio < input->BgcNormalRatio)
            {
                return 0;
            }

            return increasedRatio > input->BgcWaitRatio ? UohBackgroundActionWait : UohBackgroundActionYield;
        }

        private static unsafe bool TryFitUohWithGrowth(
            UohTryFitInput* input, CommitAccountingView* commitAccounting, HeapSegmentPrefix** allocationSegment,
            UohTryFitResult* result, nuint size, bool protectAllocation, out int commitFailed)
        {
            commitFailed = 0;
            input->Common.Size = size;
            input->SearchSegments = 0;
            input->GrownLimit = 0;

            // A GC must not change the free lists or invalidate the segment before the fit is complete.
            if (!protectAllocation)
            {
                InternalCalls.RhpGCHeapEnterAllocationCritical();
            }
            input->Segment = *allocationSegment;
            input->HasFreeList = HasUohFreeList(input) ? 1U : 0U;

            while (true)
            {
                TryFitUoh(input, result);

                if (result->Status != UohTryFitGrowSegment)
                {
                    bool canAllocate = result->Status == UohTryFitFreeList || result->Status == UohTryFitSegmentEnd;
                    if (!canAllocate && !protectAllocation)
                    {
                        InternalCalls.RhpGCHeapLeaveAllocationCritical();
                    }

                    return canAllocate;
                }

                int hardLimitShortSegmentEnd;
                bool grew = TryGrowHeapSegment(
                    commitAccounting, result->Segment,
                    result->Segment->Allocated + (nint)result->Limit, &hardLimitShortSegmentEnd);
                if (!grew)
                {
                    if (input->Common.UseRegions != 0 || hardLimitShortSegmentEnd == 0)
                    {
                        commitFailed = 1;
                        if (!protectAllocation)
                        {
                            InternalCalls.RhpGCHeapLeaveAllocationCritical();
                        }
                        return false;
                    }

                    input->Segment = HeapSegmentNextReadWrite(result->Segment);
                    continue;
                }

                input->Segment = result->Segment;
                input->GrownLimit = result->Limit;
            }
        }

        private static unsafe bool HasUohFreeList(UohTryFitInput* input)
        {
            for (uint bucketIndex = input->Common.FirstBucket; bucketIndex < input->Common.BucketCount; bucketIndex++)
            {
                if (*input->Common.Buckets[bucketIndex].Head is not null)
                {
                    return true;
                }
            }

            return false;
        }

        private static unsafe uint FirstSuitableUohBucket(FreeListInput* input, nuint size)
        {
            int firstBucketBits = (sizeof(nuint) * 8) - 1;
            if (input->BucketCount != 1)
            {
                nuint firstBucketSize = input->FirstBucketSize;
                firstBucketBits = 0;
                while (firstBucketSize > 1)
                {
                    firstBucketSize >>= 1;
                    firstBucketBits++;
                }

                firstBucketBits--;
            }

            nuint bucketSizeIndex = (size >> firstBucketBits) | 1;
            uint firstBucket = 0;
            while (bucketSizeIndex > 1)
            {
                bucketSizeIndex >>= 1;
                firstBucket++;
            }

            uint lastBucket = input->BucketCount - 1;
            return firstBucket < lastBucket ? firstBucket : lastBucket;
        }

        private static unsafe nuint GetUohSegmentSize(UohTryFitInput* input, nuint size)
        {
            nuint alignment = input->UohSegmentAlignment;
            nuint requestedSize = unchecked(
                size + (2 * input->Common.AlignedMinObjectSize) + input->PageSize + alignment);
            nuint alignedSize = unchecked(requestedSize / alignment * alignment);
            nuint segmentSize = alignedSize > alignment ? alignedSize : alignment;
            nuint pageMask = input->PageSize - 1;
            return unchecked((segmentSize + pageMask) & ~pageMask);
        }

        private static unsafe void TryFitUoh(UohTryFitInput* uohInput, UohTryFitResult* result)
        {
            result->Start = null;
            result->Limit = 0;
            result->Segment = null;
            result->Cookie = -1;
            result->Status = UohTryFitNone;

            FreeListInput* input = &uohInput->Common;
            if (uohInput->SearchSegments == 0)
            {
                if (uohInput->HasFreeList != 0 && TryFitUohFreeList(uohInput, result))
                {
                    return;
                }

                // Segment-end allocation reserves room for a trailing free object, which the caller adds back.
                uohInput->SearchSegments = 1;
                input->Size = unchecked(input->Size - input->AlignedMinObjectSize);
            }

            if (uohInput->GrownLimit != 0)
            {
                AllocateUohSegmentEnd(uohInput, uohInput->Segment, uohInput->GrownLimit, result);
                return;
            }

            nuint size = input->Size;
            nuint pad = unchecked(input->AlignedMinObjectSize + uohInput->LohPad);
            for (HeapSegmentPrefix* segment = HeapSegmentReadWrite(uohInput->Segment);
                segment is not null;
                segment = HeapSegmentNextReadWrite(segment))
            {
                if ((segment->Flags & uohInput->UohDeleteFlag) != 0)
                {
                    continue;
                }

                byte* allocated = segment->Allocated;
                byte* end = segment->Committed - (nint)pad;
                if (SizeFits(input, size, allocated, end))
                {
                    AllocateUohSegmentEnd(
                        uohInput, segment, LimitFromSize(input, size, (nuint)(end - allocated)), result);
                    return;
                }

                end = segment->Reserved - (nint)pad;
                if (segment->Reserved != segment->Committed && SizeFits(input, size, allocated, end))
                {
                    result->Segment = segment;
                    result->Limit = LimitFromSize(input, size, (nuint)(end - allocated));
                    result->Status = UohTryFitGrowSegment;
                    return;
                }
            }
        }

        private static unsafe bool TryFitUohFreeList(UohTryFitInput* uohInput, UohTryFitResult* result)
        {
            FreeListInput* input = &uohInput->Common;
            nuint size = input->Size;
            for (uint bucketIndex = input->FirstBucket; bucketIndex < input->BucketCount; bucketIndex++)
            {
                FreeListBucket* bucket = input->Buckets + bucketIndex;
                byte* previous = null;
                byte* item = *bucket->Head;
                while (item is not null)
                {
                    nuint itemSize = unchecked(
                        input->FreeObjectBaseSize + *(nuint*)(item + (nint)input->NumComponentsOffset));
                    nint diff = unchecked((nint)(itemSize - size) - (nint)uohInput->LohPad);

                    // must fit exactly or leave formattable space
                    if (diff == 0 || diff >= (nint)input->AlignedMinObjectSize)
                    {
                        int cookie = UohAllocSet(uohInput, item);
                        TrackUohAllocation(uohInput);

                        UnlinkFreeListItem(bucket, item, previous,
                            input->DoublyLinkedFreeList != 0 && input->BucketCount != 1);

                        // Subtract min obj size because limit_from_size adds it. Not needed for LOH
                        nuint allocationLimit = LimitFromSize(
                            input, unchecked(size - input->AlignedMinObjectSize), itemSize);
                        *input->NewAllocation = unchecked(*input->NewAllocation - (nint)allocationLimit);

                        nuint savedItemSize = itemSize;
                        nuint lohPad = uohInput->LohPad;
                        if (lohPad != 0)
                        {
                            MakeFreeObject(input, item, lohPad);
                            *input->FreeObjectSpace = unchecked(*input->FreeObjectSpace + lohPad);
                            allocationLimit = unchecked(allocationLimit - lohPad);
                            item += (nint)lohPad;
                            itemSize = unchecked(itemSize - lohPad);
                        }

                        byte* remain = item + (nint)allocationLimit;
                        nuint remainSize = unchecked(itemSize - allocationLimit);
                        if (remainSize != 0)
                        {
                            MakeFreeObject(input, remain, remainSize);
                        }
                        if (remainSize >= input->AlignedMinFreeList)
                        {
                            if (remainSize >= input->MinFreeList)
                            {
                                *input->FreeListSpace = unchecked(*input->FreeListSpace + remainSize);
                                ThreadFreeListItemFront(input, remain, remainSize);
                            }
                        }
                        else
                        {
                            *input->FreeObjectSpace = unchecked(*input->FreeObjectSpace + remainSize);
                        }
                        *input->FreeListSpace = unchecked(*input->FreeListSpace - savedItemSize);
                        *uohInput->FreeListAllocated = unchecked(*uohInput->FreeListAllocated + allocationLimit);

                        FinishUohAllocation(uohInput, item, allocationLimit, cookie);
                        result->Start = item;
                        result->Limit = allocationLimit;
                        result->Cookie = cookie;
                        result->Status = UohTryFitFreeList;
                        return true;
                    }

                    previous = item;
                    item = ((byte**)item)[2];
                }
            }

            return false;
        }

        private static unsafe bool SizeFits(FreeListInput* input, nuint size, byte* allocPointer, byte* allocLimit)
        {
            // We could have run into cases where this is true when alloc_allocated is the
            // the same as the seg committed.
            if (allocLimit < allocPointer)
            {
                return false;
            }

            return (nuint)(allocLimit - allocPointer) >= unchecked(size + input->AlignedMinObjectSize);
        }

        private static unsafe void AllocateUohSegmentEnd(
            UohTryFitInput* uohInput, HeapSegmentPrefix* segment, nuint limit, UohTryFitResult* result)
        {
            FreeListInput* input = &uohInput->Common;
            *input->NewAllocation = unchecked(*input->NewAllocation - (nint)limit);

            int cookie = UohAllocSet(uohInput, segment->Allocated);
            TrackUohAllocation(uohInput);

            nuint lohPad = uohInput->LohPad;
            if (lohPad != 0)
            {
                MakeFreeObject(input, segment->Allocated, lohPad);
                *input->FreeObjectSpace = unchecked(*input->FreeObjectSpace + lohPad);
                segment->Allocated += (nint)lohPad;
                limit = unchecked(limit - lohPad);
            }

            if (uohInput->ClearSyncBlock != 0)
            {
                // Make sure heap verification sees the cleared sync block before allocated moves.
                ((void**)segment->Allocated)[-1] = null;
                Interlocked.MemoryBarrier();
            }

            byte* oldAllocated = segment->Allocated;
            if (uohInput->BackgroundRunning is not null && *uohInput->BackgroundRunning != 0)
            {
                *uohInput->BgcUohCurrentSize = unchecked(*uohInput->BgcUohCurrentSize + limit);
            }

            segment->Allocated += (nint)limit;
            FinishUohAllocation(uohInput, oldAllocated, limit, cookie);
            result->Start = oldAllocated;
            result->Limit = limit;
            result->Segment = segment;
            result->Cookie = cookie;
            result->Status = UohTryFitSegmentEnd;
        }

        // bgc_track_uoh_alloc
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe void TrackUohAllocation(UohTryFitInput* uohInput)
        {
            if (uohInput->BackgroundGcState is not null &&
                *uohInput->BackgroundGcState == BackgroundGcStatePlanning)
            {
                Interlocked.Increment(ref *uohInput->UohAllocThreadCount);
            }
        }

        // Without a BGC cookie the allocation context is prepared here. With one, this is the locked prefix of
        // bgc_uoh_alloc_clr: format the block so a concurrent mark can walk it, then release the cookie.
        private static unsafe void FinishUohAllocation(UohTryFitInput* uohInput, byte* start, nuint limit, int cookie)
        {
            FreeListInput* input = &uohInput->Common;
            if (cookie == -1)
            {
                PrepareAllocationContext(input, start, limit);
                return;
            }

            MakeFreeObject(input, start, limit);

            // clear_prev_bit: this is a temporary free object, not a free list item.
            if (input->DoublyLinkedFreeList != 0 && limit >= input->MinFreeList)
            {
                ((byte**)start)[3] = null;
            }

            UohAllocDone(uohInput->BgcAllocLock, cookie);
        }

        // exclusive_sync::uoh_alloc_set
        private static unsafe int UohAllocSet(UohTryFitInput* uohInput, byte* obj)
        {
            ExclusiveSyncView* view = uohInput->BgcAllocLock;
            if (view is null || *uohInput->ConcurrentMarkInProgress == 0)
            {
                return -1;
            }

            while (true)
            {
                if (Interlocked.CompareExchange(ref *view->NeedsChecking, 1, 0) == 0)
                {
                    if (ReadRwpObject(view) == obj)
                    {
                        Volatile.Write(ref *view->NeedsChecking, 0);
                        SpinAndSwitch(view, SpinUntilRwpObjectChanges, obj);
                        continue;
                    }

                    int cookie = FindFreeAllocIndex(view);
                    if (cookie != -1)
                    {
                        Volatile.Write(ref *(nint*)&view->AllocObjects[cookie], (nint)obj);
                        Volatile.Write(ref *view->NeedsChecking, 0);
                        return cookie;
                    }

                    Volatile.Write(ref *view->NeedsChecking, 0);
                    SpinAndSwitch(view, SpinUntilFreeAllocIndex, null);
                }
                else
                {
                    SpinAndSwitch(view, SpinUntilNotChecking, null);
                }
            }
        }

        // exclusive_sync::uoh_alloc_done_with_index
        private static unsafe void UohAllocDone(ExclusiveSyncView* view, int cookie)
        {
            Volatile.Write(ref *(nint*)&view->AllocObjects[cookie], 0);
        }

        // exclusive_sync::bgc_mark_set. Waits until nobody is allocating the object, and keeps it from being allocated
        // until BgcMarkDone.
        private static unsafe void BgcMarkSet(ExclusiveSyncView* view, byte* obj)
        {
            while (true)
            {
                if (Interlocked.CompareExchange(ref *view->NeedsChecking, 1, 0) != 0)
                {
                    SpinAndSwitch(view, SpinUntilNotChecking, null);
                    continue;
                }

                int index = 0;
                while (index < view->PendingAllocCount && Volatile.Read(ref *(nint*)&view->AllocObjects[index]) != (nint)obj)
                {
                    index++;
                }

                if (index == view->PendingAllocCount)
                {
                    Volatile.Write(ref *(nint*)view->RwpObject, (nint)obj);
                    Volatile.Write(ref *view->NeedsChecking, 0);
                    return;
                }

                Volatile.Write(ref *view->NeedsChecking, 0);
                SpinAndSwitch(view, SpinUntilAllocObjectChanges + index, obj);
            }
        }

        // exclusive_sync::bgc_mark_done
        private static unsafe void BgcMarkDone(ExclusiveSyncView* view)
        {
            Volatile.Write(ref *(nint*)view->RwpObject, 0);
        }

        private static unsafe byte* ReadRwpObject(ExclusiveSyncView* view)
        {
            return (byte*)Volatile.Read(ref *(nint*)view->RwpObject);
        }

        private static unsafe int FindFreeAllocIndex(ExclusiveSyncView* view)
        {
            for (int i = 0; i < view->PendingAllocCount; i++)
            {
                if (Volatile.Read(ref *(nint*)&view->AllocObjects[i]) == 0)
                {
                    return i;
                }
            }

            return -1;
        }

        private const int SpinUntilRwpObjectChanges = 0;
        private const int SpinUntilFreeAllocIndex = 1;
        private const int SpinUntilNotChecking = 2;
        // The index of the object is added to this.
        private const int SpinUntilAllocObjectChanges = 3;

        private static unsafe bool SpinConditionMet(ExclusiveSyncView* view, int condition, byte* obj)
        {
            return condition switch
            {
                SpinUntilRwpObjectChanges => ReadRwpObject(view) != obj,
                SpinUntilFreeAllocIndex => FindFreeAllocIndex(view) != -1,
                SpinUntilNotChecking => Volatile.Read(ref *view->NeedsChecking) == 0,
                _ => Volatile.Read(ref *(nint*)&view->AllocObjects[condition - SpinUntilAllocObjectChanges]) != (nint)obj,
            };
        }

        // spin_and_switch. Both yields are direct calls, so the allocation critical section stays intact.
        private static unsafe void SpinAndSwitch(ExclusiveSyncView* view, int condition, byte* obj)
        {
            for (int j = 0; j < view->SpinCount; j++)
            {
                if (SpinConditionMet(view, condition, obj))
                {
                    break;
                }

                InternalCalls.RhpGCHeapYieldProcessor();
            }

            if (!SpinConditionMet(view, condition, obj))
            {
                InternalCalls.RhpGCHeapYieldThread();
            }
        }
    }
}
