// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Runtime
{
    internal static partial class RuntimeExports
    {
        private const nuint FreeListEmpty = 1;

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct SohFreeListBucket
        {
            internal byte** Head;
            internal byte** Tail;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct SohFreeListInput
        {
            internal SohFreeListBucket* Buckets;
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

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe void UnlinkSohFreeListItem(
            SohFreeListBucket* bucket, byte* item, byte* previous, bool repairList)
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
        private static unsafe void MakeSohFreeObject(SohFreeListInput* input, byte* address, nuint size)
        {
            RhpGCHeapMakeUnusedArray(
                address, size, input->FreeObjectMethodTable, input->NumComponentsOffset,
                input->FreeObjectBaseSize, input->ArrayBaseSize, input->MinFreeList,
                2 * (nuint)sizeof(byte*), 3 * (nuint)sizeof(byte*), FreeListEmpty,
                input->AlignmentConstant, input->DefaultAlignedMinObjectSize,
                input->HeapVerifyGc, input->DoublyLinkedFreeList,
                sizeof(nuint) == sizeof(ulong) ? 1U : 0U);
        }

        private static unsafe void PrepareSohAllocationContext(SohFreeListInput* input, byte* start, nuint limitSize)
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
                    MakeSohFreeObject(input, hole, freeObjectSize);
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
                    MakeSohFreeObject(input, *input->AllocPtr, alignedMinObjectSize);
                    *input->AllocPtr += (nint)alignedMinObjectSize;
                }
            }

            *input->AllocLimit = start + (nint)limitSize - (nint)alignedMinObjectSize;
            nuint addedBytes = unchecked(limitSize - (input->IsSohGeneration != 0 ? alignedMinObjectSize : 0));
            *input->AllocBytes = unchecked(*input->AllocBytes + (long)addedBytes);
            *input->TotalAllocBytes = unchecked(*input->TotalAllocBytes + (ulong)addedBytes);
        }

        [UnmanagedCallersOnly(EntryPoint = "RhpGCHeapConsumeSohFreeList", CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe byte* RhpGCHeapConsumeSohFreeList(SohFreeListInput* input, nuint* limit)
        {
            *limit = 0;
            bool discardIfNoFit = input->BucketCount == 1;
            nuint paddedSize = unchecked(input->Size + input->AlignedMinObjectSize);
            for (uint bucketIndex = input->FirstBucket; bucketIndex < input->BucketCount; bucketIndex++)
            {
                SohFreeListBucket* bucket = input->Buckets + bucketIndex;
                byte* previous = null;
                byte* item = *bucket->Head;
                while (item is not null)
                {
                    nuint itemSize = unchecked(
                        input->FreeObjectBaseSize + *(nuint*)(item + (nint)input->NumComponentsOffset));
                    if (paddedSize <= itemSize)
                    {
                        UnlinkSohFreeListItem(bucket, item, previous,
                            input->DoublyLinkedFreeList != 0 && !discardIfNoFit);

                        nuint minimumSize = input->ZeroingOptional == 0 && input->IsYoungestGeneration != 0
                            ? input->AllocationQuantum : 0;
                        nuint desiredSize = paddedSize > minimumSize ? paddedSize : minimumSize;
                        nuint physicalLimit = itemSize < desiredSize ? itemSize : desiredSize;
                        nint logicalLimit = *input->NewAllocation > (nint)paddedSize
                            ? *input->NewAllocation : (nint)paddedSize;
                        nuint allocationLimit = (nuint)(logicalLimit < (nint)physicalLimit
                            ? logicalLimit : (nint)physicalLimit);
                        *input->NewAllocation = unchecked(*input->NewAllocation - (nint)allocationLimit);

                        byte* remain = item + (nint)allocationLimit;
                        nuint remainSize = unchecked(itemSize - allocationLimit);
                        if (remainSize >= input->AlignedMinFreeList)
                        {
                            MakeSohFreeObject(input, remain, remainSize);

                            uint remainBucket = 0;
                            nuint bucketSize = input->FirstBucketSize;
                            while (remainBucket + 1 < input->BucketCount && remainSize >= bucketSize)
                            {
                                remainBucket++;
                                bucketSize <<= 1;
                            }

                            SohFreeListBucket* target = input->Buckets + remainBucket;
                            byte* head = *target->Head;
                            ((byte**)remain)[2] = head;
                            ((byte**)remain)[-1] = (byte*)FreeListEmpty;
                            if (*target->Tail is null)
                            {
                                *target->Tail = head;
                            }
                            if (input->DoublyLinkedFreeList != 0 && input->IsMaxGeneration != 0)
                            {
                                if (head is not null)
                                {
                                    ((byte**)head)[3] = remain;
                                }
                                ((byte**)remain)[3] = null;
                            }

                            *target->Head = remain;
                            if (*target->Tail is null)
                            {
                                *target->Tail = remain;
                            }
                        }
                        else
                        {
                            allocationLimit = unchecked(allocationLimit + remainSize);
                        }

                        *input->FreeListSpace = unchecked(*input->FreeListSpace - allocationLimit);
                        PrepareSohAllocationContext(input, item, allocationLimit);
                        *limit = allocationLimit;
                        return item;
                    }

                    byte* next = ((byte**)item)[2];
                    if (discardIfNoFit)
                    {
                        *input->FreeObjectSpace = unchecked(*input->FreeObjectSpace + itemSize);
                        UnlinkSohFreeListItem(bucket, item, previous, false);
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
    }
}
