// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace System.Runtime
{
    internal static partial class RuntimeExports
    {
        private const nuint FreeListEmpty = 1;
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

        // Mirrors gc_heap::uoh_try_fit while the allocation lock is held. Native code grows segments, and
        // finishes the allocation after the lock is released. A BGC cookie taken here is released before
        // returning, so it is never pending across the native/managed boundary.
        [UnmanagedCallersOnly(EntryPoint = "RhpGCHeapUohTryFit", CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe void RhpGCHeapUohTryFit(UohTryFitInput* uohInput, UohTryFitResult* result)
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
            if (*uohInput->BackgroundRunning != 0)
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
            if (*uohInput->BackgroundGcState == BackgroundGcStatePlanning)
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

        private static unsafe bool SpinConditionMet(ExclusiveSyncView* view, int condition, byte* obj)
        {
            return condition switch
            {
                SpinUntilRwpObjectChanges => ReadRwpObject(view) != obj,
                SpinUntilFreeAllocIndex => FindFreeAllocIndex(view) != -1,
                _ => Volatile.Read(ref *view->NeedsChecking) == 0,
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
