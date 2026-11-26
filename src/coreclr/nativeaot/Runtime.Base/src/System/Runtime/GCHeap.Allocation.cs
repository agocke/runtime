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
        internal unsafe struct UohFreeListInput
        {
            internal FreeListInput Common;
            internal nuint* FreeListAllocated;
            internal uint* ConcurrentMarkInProgress;
            internal int* BackgroundGcState;
            internal int* UohAllocThreadCount;
            internal nuint LohPad;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct UohSegmentEndInput
        {
            internal FreeListInput Common;
            internal byte** Allocated;
            internal byte* Committed;
            internal byte* Reserved;
            internal int* BackgroundRunning;
            internal nuint* BgcUohCurrentSize;
            internal int* BackgroundGcState;
            internal int* UohAllocThreadCount;
            internal nuint LohPad;
            internal nuint GrownLimit;
            internal uint ClearSyncBlock;
            internal HeapSegmentPrefix* Segment;
            internal nuint UohDeleteFlag;
            internal uint* ConcurrentMarkInProgress;
            internal uint NativeFallback;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct UohFreeListFit
        {
            internal byte* Item;
            internal byte* Previous;
            internal uint Bucket;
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

        [UnmanagedCallersOnly(EntryPoint = "RhpGCHeapConsumeUohFreeList", CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe byte* RhpGCHeapConsumeUohFreeList(
            UohFreeListInput* uohInput, nuint* limit, UohFreeListFit* fit)
        {
            FreeListInput* input = &uohInput->Common;
            *limit = 0;
            fit->Item = null;
            fit->Previous = null;
            fit->Bucket = 0;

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
                        // A concurrent mark makes uoh_alloc_set publish a BGC cookie, which native code must own.
                        if (*uohInput->ConcurrentMarkInProgress != 0)
                        {
                            fit->Item = item;
                            fit->Previous = previous;
                            fit->Bucket = bucketIndex;
                            return null;
                        }

                        if (*uohInput->BackgroundGcState == BackgroundGcStatePlanning)
                        {
                            Interlocked.Increment(ref *uohInput->UohAllocThreadCount);
                        }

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

                        PrepareAllocationContext(input, item, allocationLimit);
                        *limit = allocationLimit;
                        return item;
                    }

                    previous = item;
                    item = ((byte**)item)[2];
                }
            }

            return null;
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

        // Returns the allocation start, or null. A null result with a nonzero limit asks native code to
        // grow the segment to cover that limit and call back with GrownLimit set.
        [UnmanagedCallersOnly(EntryPoint = "RhpGCHeapAllocateUohSegmentEnd", CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe byte* RhpGCHeapAllocateUohSegmentEnd(UohSegmentEndInput* uohInput, nuint* limitOut)
        {
            return AllocateUohSegmentEnd(uohInput, limitOut);
        }

        // Native code handles segment growth, or resumes the search natively during a concurrent mark.
        [UnmanagedCallersOnly(EntryPoint = "RhpGCHeapFindUohSegmentEnd", CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe byte* RhpGCHeapFindUohSegmentEnd(UohSegmentEndInput* uohInput, nuint* limitOut)
        {
            *limitOut = 0;
            uohInput->NativeFallback = 0;

            if (uohInput->GrownLimit != 0)
            {
                if (uohInput->ConcurrentMarkInProgress is not null && *uohInput->ConcurrentMarkInProgress != 0)
                {
                    uohInput->NativeFallback = 1;
                    return null;
                }

                HeapSegmentPrefix* grownSegment = uohInput->Segment;
                uohInput->Allocated = &grownSegment->Allocated;
                uohInput->Committed = grownSegment->Committed;
                uohInput->Reserved = grownSegment->Reserved;
                return AllocateUohSegmentEnd(uohInput, limitOut);
            }

            HeapSegmentPrefix* segment = HeapSegmentReadWrite(uohInput->Segment);
            while (segment is not null)
            {
                uohInput->Segment = segment;
                if ((segment->Flags & uohInput->UohDeleteFlag) != 0)
                {
                    segment = HeapSegmentNextReadWrite(segment);
                    continue;
                }

                if (uohInput->ConcurrentMarkInProgress is not null && *uohInput->ConcurrentMarkInProgress != 0)
                {
                    uohInput->NativeFallback = 1;
                    return null;
                }

                uohInput->Allocated = &segment->Allocated;
                uohInput->Committed = segment->Committed;
                uohInput->Reserved = segment->Reserved;

                byte* start = AllocateUohSegmentEnd(uohInput, limitOut);
                if (start is not null || *limitOut != 0)
                {
                    return start;
                }

                segment = HeapSegmentNextReadWrite(segment);
            }

            uohInput->Segment = null;
            return null;
        }

        private static unsafe byte* AllocateUohSegmentEnd(UohSegmentEndInput* uohInput, nuint* limitOut)
        {
            FreeListInput* input = &uohInput->Common;
            *limitOut = 0;

            byte** allocated = uohInput->Allocated;
            nuint size = input->Size;
            nuint limit = uohInput->GrownLimit;
            if (limit == 0)
            {
                nuint pad = unchecked(input->AlignedMinObjectSize + uohInput->LohPad);

                byte* end = uohInput->Committed - (nint)pad;
                if (SizeFits(input, size, *allocated, end))
                {
                    limit = LimitFromSize(input, size, (nuint)(end - *allocated));
                }
                else
                {
                    end = uohInput->Reserved - (nint)pad;
                    if (uohInput->Reserved != uohInput->Committed && SizeFits(input, size, *allocated, end))
                    {
                        *limitOut = LimitFromSize(input, size, (nuint)(end - *allocated));
                    }

                    return null;
                }
            }

            *input->NewAllocation = unchecked(*input->NewAllocation - (nint)limit);

            if (*uohInput->BackgroundGcState == BackgroundGcStatePlanning)
            {
                Interlocked.Increment(ref *uohInput->UohAllocThreadCount);
            }

            nuint lohPad = uohInput->LohPad;
            if (lohPad != 0)
            {
                MakeFreeObject(input, *allocated, lohPad);
                *input->FreeObjectSpace = unchecked(*input->FreeObjectSpace + lohPad);
                *allocated += (nint)lohPad;
                limit = unchecked(limit - lohPad);
            }

            if (uohInput->ClearSyncBlock != 0)
            {
                // Make sure heap verification sees the cleared sync block before allocated moves.
                ((void**)*allocated)[-1] = null;
                Interlocked.MemoryBarrier();
            }

            byte* oldAllocated = *allocated;
            if (*uohInput->BackgroundRunning != 0)
            {
                *uohInput->BgcUohCurrentSize = unchecked(*uohInput->BgcUohCurrentSize + limit);
            }

            *allocated += (nint)limit;
            PrepareAllocationContext(input, oldAllocated, limit);
            *limitOut = limit;
            return oldAllocated;
        }
    }
}
