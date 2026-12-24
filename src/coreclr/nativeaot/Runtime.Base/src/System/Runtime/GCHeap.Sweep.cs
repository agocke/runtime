// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    internal static partial class RuntimeExports
    {
        private const uint MakeFreeListThreadGap = 1;

        private const uint MakeFreeListResetAllocationPointers = 2;

        private const uint MakeFreeListMakeUnusedArray = 3;

        private const uint ThreadGapClear = 1;

        private const uint ThreadGapReset = 2;

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct MakeFreeListAction
        {
            internal byte* Address;
            internal nuint Size;
            internal int GenerationNumber;
            internal uint Kind;
            internal uint Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct ResetMemoryRequest
        {
            internal byte* Address;
            internal nuint Size;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct ThreadGapView
        {
            internal short* BrickTable;
            internal byte* LowestAddress;
            internal uint* CardTable;
            internal byte* FirstBucket;
            internal byte* OtherBuckets;
            internal nuint BucketSize;
            internal nuint OffsetBucketHead;
            internal nuint OffsetBucketTail;
            internal nuint* FreeListSpace;
            internal nuint* FreeObjectSpace;
            internal nuint FreeObjectMethodTable;
            internal nuint NumComponentsOffset;
            internal nuint FreeObjectSize;
            internal nuint ArrayBaseSize;
            internal nuint MinFreeListSize;
            internal nuint FreeListPrevEmpty;
            internal nuint AlignmentConstant;
            internal nuint AlignedMinObjectSize;
            internal ResetMemoryRequest* Resets;
            internal uint ResetCount;
            internal uint ResetCapacity;
            internal uint FirstBucketBits;
            internal uint BucketCount;
            internal uint LinkPrevious;
            internal uint ClearCards;
            internal uint HeapVerifyGc;
            internal uint DoublyLinkedFreeList;
        }

        [RuntimeExport("RhpGCHeapMakeFreeListsInRegion")]
        internal static unsafe nuint RhpGCHeapMakeFreeListsInRegion(
            ThreadGapView* view,
            nuint currentBrick,
            nuint endBrick)
        {
            const int BrickShift = 12;
            for (; currentBrick <= endBrick; currentBrick++)
            {
                int brickEntry = view->BrickTable[currentBrick];
                if (brickEntry >= 0)
                {
                    // Only the gap before the first plug of a brick can be larger than the brick,
                    // so one free request is enough to process it.
                    if (view->ResetCapacity != 0 && view->ResetCount == view->ResetCapacity)
                    {
                        return currentBrick;
                    }

                    byte* brickAddress = view->LowestAddress + (nint)(currentBrick << BrickShift);
                    byte* highestPlug = MakeFreeListInNode(view, brickAddress + brickEntry - 1);
                    SetBrick(view->BrickTable, currentBrick, (nint)(highestPlug - brickAddress));
                }
                else if (brickEntry > short.MinValue)
                {
                    // Initialize to -1 for a faster find_first_object.
                    SetBrick(view->BrickTable, currentBrick, -1);
                }
            }

            return currentBrick;
        }

        // Threads the gap in front of every plug in the tree and returns the highest plug.
        private static unsafe byte* MakeFreeListInNode(ThreadGapView* view, byte* tree)
        {
            const nuint SpecialHeaderBits = 7;

            // The gap in front of the plug holds this node's data, and threading overwrites it.
            short* children = (short*)(tree - 2 * sizeof(nuint));
            short leftChild = children[0];
            short rightChild = children[1];
            nuint gapSize = NodeGapSize(tree);

            if (leftChild != 0)
            {
                MakeFreeListInNode(view, tree + leftChild);
            }

            *(nuint*)tree &= ~SpecialHeaderBits;
            ThreadGap(view, tree - (nint)gapSize, gapSize);

            return rightChild != 0 ? MakeFreeListInNode(view, tree + rightChild) : tree;
        }

        private static unsafe void ThreadGap(ThreadGapView* view, byte* gap, nuint size)
        {
            if (size == 0)
            {
                return;
            }

            // The beginning of a segment gap is not aligned.
            Debug.Assert(size >= view->AlignedMinObjectSize);
            if (view->ResetCapacity != 0 && size > 128 * 1024)
            {
                Debug.Assert(view->ResetCount < view->ResetCapacity);
                ResetMemoryRequest* request = view->Resets + view->ResetCount;
                request->Address = gap;
                request->Size = size;
                view->ResetCount++;
            }

            MakeUnusedArray(view, gap, size);

            if (view->ClearCards != 0)
            {
                nuint cardSize = sizeof(nuint) == 8 ? 256u : 128u;
                nuint endAddress = (nuint)gap + AlignObjectSize(size, (nuint)sizeof(nuint) - 1);
                ClearCards(view->CardTable, ((nuint)gap + cardSize - 1) / cardSize, endAddress / cardSize);
            }

            if (size >= view->MinFreeListSize)
            {
                *view->FreeListSpace += size;
                ThreadFreeListItem(view, gap, size);
            }
            else
            {
                *view->FreeObjectSpace += size;
            }
        }

        private static unsafe void MakeUnusedArray(ThreadGapView* view, byte* address, nuint size)
        {
            RhpGCHeapMakeUnusedArray(
                address, size, view->FreeObjectMethodTable, view->NumComponentsOffset, view->FreeObjectSize,
                view->ArrayBaseSize, view->MinFreeListSize, 2 * (nuint)sizeof(nuint), 3 * (nuint)sizeof(nuint),
                view->FreeListPrevEmpty, view->AlignmentConstant, view->AlignedMinObjectSize, view->HeapVerifyGc,
                view->DoublyLinkedFreeList, sizeof(nuint) == 8 ? 1u : 0u);
        }

        private static unsafe uint FirstSuitableBucket(ThreadGapView* view, nuint size)
        {
            // Bucket 0 takes sizes up to first_bucket_bits + 1 bits, each later bucket one bit more,
            // and the last bucket takes everything else.
            nuint remaining = size >> (int)view->FirstBucketBits >> 1;
            uint bucketIndex = 0;
            while (remaining != 0 && bucketIndex < view->BucketCount - 1)
            {
                remaining >>= 1;
                bucketIndex++;
            }

            return bucketIndex;
        }

        private static unsafe byte* FreeListBucketAddress(ThreadGapView* view, uint bucketIndex) =>
            bucketIndex == 0
                ? view->FirstBucket
                : view->OtherBuckets + (nint)((bucketIndex - 1) * view->BucketSize);

        private static unsafe void ThreadFreeListItem(ThreadGapView* view, byte* item, nuint size)
        {
            byte* bucket = FreeListBucketAddress(view, FirstSuitableBucket(view, size));
            byte** head = (byte**)(bucket + (nint)view->OffsetBucketHead);
            byte** tail = (byte**)(bucket + (nint)view->OffsetBucketTail);

            byte** itemSlots = (byte**)item;
            itemSlots[2] = null;
            itemSlots[-1] = (byte*)FreeListEmpty;
            if (view->LinkPrevious != 0)
            {
                itemSlots[3] = *tail;
            }

            if (*head is null)
            {
                Debug.Assert(*tail is null);
                *head = item;
            }
            else
            {
                Debug.Assert(item != *tail);
                ((byte**)*tail)[2] = item;
            }

            *tail = item;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe nuint AlignObjectSize(nuint size, nuint alignment)
        {
            return unchecked((size + alignment) & ~alignment);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe void SetFreeObject(
            byte* objectAddress,
            nuint size,
            nuint freeObjectMethodTable,
            nuint numComponentsOffset,
            nuint freeObjectBaseSize,
            nuint arrayBaseSize,
            nuint minFreeList,
            nuint freeListSlotOffset,
            nuint freeListPrevOffset,
            nuint freeListPrevEmpty,
            uint heapVerifyGc,
            uint doublyLinkedFreeList)
        {
            *(nuint*)objectAddress = freeObjectMethodTable;
            nuint numComponents = unchecked(size - freeObjectBaseSize);
            *(nuint*)(objectAddress + (nint)numComponentsOffset) = numComponents;

            if (heapVerifyGc != 0)
            {
                FillBytes(objectAddress + (nint)arrayBaseSize, numComponents, 0xcc);
                if (doublyLinkedFreeList != 0 && numComponents > 0)
                {
                    *(nuint*)(objectAddress + (nint)freeListSlotOffset) = 0;
                }
            }

            if (doublyLinkedFreeList != 0 && size >= minFreeList)
            {
                *(nuint*)(objectAddress + (nint)freeListPrevOffset) = freeListPrevEmpty;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe void FillBytes(byte* address, nuint size, byte value)
        {
            nuint pattern = value;
            pattern |= pattern << 8;
            pattern |= pattern << 16;
            if (sizeof(nuint) == sizeof(ulong))
            {
                pattern |= pattern << 32;
            }

            while (size >= (nuint)sizeof(nuint))
            {
                *(nuint*)address = pattern;
                address += sizeof(nuint);
                size -= (nuint)sizeof(nuint);
            }

            while (size != 0)
            {
                *address++ = value;
                size--;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe int MakeFreeListChild(
            byte* nodeHeader,
            nuint childOffset,
            uint childDivisor,
            int childMask)
        {
            short value = *(short*)(nodeHeader + (nint)childOffset);
            if (childDivisor == 1)
            {
                return value;
            }

            return (value / (int)childDivisor) & childMask;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe byte* MakeFreeListGenerationLimit(
            byte* generationData,
            nuint generationSize,
            int generationNumber,
            nuint generationAllocationStartOffset,
            byte* ephemeralReserved,
            uint promotion)
        {
            if (promotion != 0)
            {
                if (generationNumber <= 1)
                {
                    return ephemeralReserved;
                }

                generationNumber -= 2;
            }
            else
            {
                if (generationNumber <= 0)
                {
                    return ephemeralReserved;
                }

                generationNumber--;
            }

            byte* generation = GenerationAddress(generationData, generationSize, generationNumber);
            return *(byte**)(generation + (nint)generationAllocationStartOffset);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe bool AppendMakeFreeListAction(
            MakeFreeListAction* actions,
            uint* actionCount,
            uint actionCapacity,
            byte* address,
            nuint size,
            int generationNumber,
            uint kind,
            uint flags)
        {
            if (*actionCount >= actionCapacity)
            {
                *actionCount = uint.MaxValue;
                return false;
            }

            MakeFreeListAction* action = actions + *actionCount;
            action->Address = address;
            action->Size = size;
            action->GenerationNumber = generationNumber;
            action->Kind = kind;
            action->Flags = flags;
            *actionCount = *actionCount + 1;
            return true;
        }

        private static unsafe bool EmitMakeFreeListNode(
            byte* tree,
            int* freeListGenNumber,
            byte** currentGenLimit,
            byte* generationData,
            nuint generationSize,
            nuint generationAllocationStartOffset,
            byte* ephemeralReserved,
            byte* ephemeralLow,
            byte* ephemeralHigh,
            int maxGeneration,
            uint promotion,
            uint useRegions,
            uint concurrent,
            nuint alignedMinObjectSize,
            nuint pairHeaderSize,
            nuint gapHeaderSize,
            nuint nodeLeftOffset,
            nuint nodeRightOffset,
            nuint nodeGapOffset,
            uint childDivisor,
            int childMask,
            uint shortPlugs,
            nuint shortPlugClearMask,
            uint doublyLinkedFreeList,
            nuint bgcMarkBit,
            nuint freeObjInCompactBit,
            MakeFreeListAction* actions,
            uint* actionCount,
            uint actionCapacity,
            byte** highestPlug)
        {
            *highestPlug = null;
            if (tree is null)
            {
                return true;
            }

            byte* pairHeader = tree - (nint)pairHeaderSize;
            byte* gapHeader = tree - (nint)gapHeaderSize;
            int leftNode = MakeFreeListChild(pairHeader, nodeLeftOffset, childDivisor, childMask);
            int rightNode = MakeFreeListChild(pairHeader, nodeRightOffset, childDivisor, childMask);

            if (leftNode != 0 &&
                !EmitMakeFreeListNode(
                    tree + leftNode,
                    freeListGenNumber,
                    currentGenLimit,
                    generationData,
                    generationSize,
                    generationAllocationStartOffset,
                    ephemeralReserved,
                    ephemeralLow,
                    ephemeralHigh,
                    maxGeneration,
                    promotion,
                    useRegions,
                    concurrent,
                    alignedMinObjectSize,
                    pairHeaderSize,
                    gapHeaderSize,
                    nodeLeftOffset,
                    nodeRightOffset,
                    nodeGapOffset,
                    childDivisor,
                    childMask,
                    shortPlugs,
                    shortPlugClearMask,
                    doublyLinkedFreeList,
                    bgcMarkBit,
                    freeObjInCompactBit,
                    actions,
                    actionCount,
                    actionCapacity,
                    highestPlug))
            {
                return false;
            }

            nuint gapSize = *(nuint*)(gapHeader + (nint)nodeGapOffset);
            byte* gap = tree - (nint)gapSize;
            *highestPlug = tree;

            if (shortPlugs != 0)
            {
                nuint header = *(nuint*)tree;
                if ((header & shortPlugClearMask) != 0)
                {
                    *(nuint*)tree = header & ~shortPlugClearMask;
                }
            }

            if (doublyLinkedFreeList != 0)
            {
                nuint header = *(nuint*)tree;
                if ((header & bgcMarkBit) != 0)
                {
                    *(nuint*)tree = header & ~bgcMarkBit;
                    header &= ~bgcMarkBit;
                }

                if ((header & freeObjInCompactBit) != 0)
                {
                    *(nuint*)tree = header & ~freeObjInCompactBit;
                }
            }

            byte* maxPointer = (byte*)unchecked((nuint)(-1));
            while (useRegions == 0 &&
                (*currentGenLimit == maxPointer ||
                (tree >= *currentGenLimit &&
                    tree >= ephemeralLow &&
                    tree < ephemeralHigh)))
            {
                if (*currentGenLimit != maxPointer)
                {
                    *freeListGenNumber = *freeListGenNumber - 1;
                }

                if (!AppendMakeFreeListAction(
                    actions,
                    actionCount,
                    actionCapacity,
                    gap,
                    0,
                    *freeListGenNumber,
                    MakeFreeListResetAllocationPointers,
                    0))
                {
                    return false;
                }

                *currentGenLimit = MakeFreeListGenerationLimit(
                    generationData,
                    generationSize,
                    *freeListGenNumber,
                    generationAllocationStartOffset,
                    ephemeralReserved,
                    promotion);

                if (gapSize >= 2 * alignedMinObjectSize)
                {
                    if (!AppendMakeFreeListAction(
                        actions,
                        actionCount,
                        actionCapacity,
                        gap,
                        alignedMinObjectSize,
                        *freeListGenNumber,
                        MakeFreeListMakeUnusedArray,
                        0))
                    {
                        return false;
                    }

                    gapSize -= alignedMinObjectSize;
                    gap += (nint)alignedMinObjectSize;
                }
                else
                {
                    if (!AppendMakeFreeListAction(
                        actions,
                        actionCount,
                        actionCapacity,
                        gap,
                        gapSize,
                        *freeListGenNumber,
                        MakeFreeListMakeUnusedArray,
                        0))
                    {
                        return false;
                    }

                    gapSize = 0;
                }
            }

            if (gapSize != 0 &&
                !AppendMakeFreeListAction(
                    actions,
                    actionCount,
                    actionCapacity,
                    gap,
                    gapSize,
                    *freeListGenNumber,
                    MakeFreeListThreadGap,
                    ThreadGapAction(
                        gapSize,
                        *freeListGenNumber,
                        maxGeneration,
                        concurrent,
                        *freeListGenNumber == 0 ? 1U : 0U)))
            {
                return false;
            }

            if (rightNode != 0 &&
                !EmitMakeFreeListNode(
                    tree + rightNode,
                    freeListGenNumber,
                    currentGenLimit,
                    generationData,
                    generationSize,
                    generationAllocationStartOffset,
                    ephemeralReserved,
                    ephemeralLow,
                    ephemeralHigh,
                    maxGeneration,
                    promotion,
                    useRegions,
                    concurrent,
                    alignedMinObjectSize,
                    pairHeaderSize,
                    gapHeaderSize,
                    nodeLeftOffset,
                    nodeRightOffset,
                    nodeGapOffset,
                    childDivisor,
                    childMask,
                    shortPlugs,
                    shortPlugClearMask,
                    doublyLinkedFreeList,
                    bgcMarkBit,
                    freeObjInCompactBit,
                    actions,
                    actionCount,
                    actionCapacity,
                    highestPlug))
            {
                return false;
            }

            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe void UnsetFreeObject(
            byte* objectAddress,
            nuint plugSkew,
            nuint freeObjectBaseSize,
            uint clearSyncBlock)
        {
            if (clearSyncBlock != 0)
            {
                *(nuint*)(objectAddress - (nint)plugSkew) = 0;
            }

            nuint clearSize = unchecked(freeObjectBaseSize - plugSkew);
            for (nuint offset = 0; offset < clearSize; offset += (nuint)sizeof(nuint))
            {
                *(nuint*)(objectAddress + (nint)offset) = 0;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe nuint RawObjectSize(
            byte* objectAddress,
            nuint specialHeaderBits,
            nuint numComponentsOffset)
        {
            nuint rawMethodTable = *(nuint*)objectAddress & ~specialHeaderBits;
            Internal.Runtime.MethodTable* methodTable = (Internal.Runtime.MethodTable*)rawMethodTable;
            nuint objectSize = methodTable->RawBaseSize;
            if (methodTable->HasComponentSize)
            {
                objectSize += (nuint)(*(uint*)(objectAddress + (nint)numComponentsOffset)) *
                    methodTable->ComponentSize;
            }

            return objectSize;
        }

        [RuntimeExport("RhpGCHeapGetThreadGapAction")]
        internal static uint RhpGCHeapGetThreadGapAction(
            nuint size,
            int generationNumber,
            int maxGeneration,
            uint concurrent,
            uint youngestGeneration)
        {
            return ThreadGapAction(size, generationNumber, maxGeneration, concurrent, youngestGeneration);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static uint ThreadGapAction(
            nuint size,
            int generationNumber,
            int maxGeneration,
            uint concurrent,
            uint youngestGeneration)
        {
            if (size == 0)
            {
                return 0;
            }

            uint action = 0;
            if (concurrent == 0 && youngestGeneration == 0)
            {
                action |= ThreadGapClear;
            }

            if (generationNumber == maxGeneration)
            {
                action |= ThreadGapReset;
            }

            return action;
        }

        [RuntimeExport("RhpGCHeapMakeFreeListInBrick")]
        internal static unsafe uint RhpGCHeapMakeFreeListInBrick(
            byte* tree,
            int freeListGenNumber,
            byte* currentGenLimit,
            byte* generationData,
            nuint generationSize,
            nuint generationAllocationStartOffset,
            byte* ephemeralReserved,
            byte* ephemeralLow,
            byte* ephemeralHigh,
            int maxGeneration,
            uint promotion,
            uint useRegions,
            uint concurrent,
            nuint alignedMinObjectSize,
            nuint pairHeaderSize,
            nuint gapHeaderSize,
            nuint nodeLeftOffset,
            nuint nodeRightOffset,
            nuint nodeGapOffset,
            uint childDivisor,
            int childMask,
            uint shortPlugs,
            nuint shortPlugClearMask,
            uint doublyLinkedFreeList,
            nuint bgcMarkBit,
            nuint freeObjInCompactBit,
            MakeFreeListAction* actions,
            uint actionCapacity,
            int* finalFreeListGenNumber,
            byte** finalCurrentGenLimit,
            byte** highestPlug)
        {
            uint actionCount = 0;
            bool success = EmitMakeFreeListNode(
                tree,
                &freeListGenNumber,
                &currentGenLimit,
                generationData,
                generationSize,
                generationAllocationStartOffset,
                ephemeralReserved,
                ephemeralLow,
                ephemeralHigh,
                maxGeneration,
                promotion,
                useRegions,
                concurrent,
                alignedMinObjectSize,
                pairHeaderSize,
                gapHeaderSize,
                nodeLeftOffset,
                nodeRightOffset,
                nodeGapOffset,
                childDivisor,
                childMask,
                shortPlugs,
                shortPlugClearMask,
                doublyLinkedFreeList,
                bgcMarkBit,
                freeObjInCompactBit,
                actions,
                &actionCount,
                actionCapacity,
                highestPlug);

            *finalFreeListGenNumber = freeListGenNumber;
            *finalCurrentGenLimit = currentGenLimit;
            return success ? actionCount : uint.MaxValue;
        }

        [RuntimeExport("RhpGCHeapMakeUnusedArray")]
        internal static unsafe void RhpGCHeapMakeUnusedArray(
            byte* objectAddress,
            nuint size,
            nuint freeObjectMethodTable,
            nuint numComponentsOffset,
            nuint freeObjectBaseSize,
            nuint arrayBaseSize,
            nuint minFreeList,
            nuint freeListSlotOffset,
            nuint freeListPrevOffset,
            nuint freeListPrevEmpty,
            nuint alignmentConstant,
            nuint alignedMinObjectSize,
            uint heapVerifyGc,
            uint doublyLinkedFreeList,
            uint host64Bit)
        {
            SetFreeObject(
                objectAddress,
                size,
                freeObjectMethodTable,
                numComponentsOffset,
                freeObjectBaseSize,
                arrayBaseSize,
                minFreeList,
                freeListSlotOffset,
                freeListPrevOffset,
                freeListPrevEmpty,
                heapVerifyGc,
                doublyLinkedFreeList);

            if (host64Bit == 0)
            {
                return;
            }

            nuint sizeAsObject = unchecked((nuint)(uint)(size - freeObjectBaseSize) + freeObjectBaseSize);
            if (sizeAsObject < size)
            {
                byte* currentObject = objectAddress + (nint)sizeAsObject;
                nuint remainingSize = unchecked(size - sizeAsObject);

                while (remainingSize > uint.MaxValue)
                {
                    nuint currentSize = unchecked(
                        uint.MaxValue -
                        alignmentConstant -
                        AlignObjectSize(alignedMinObjectSize, alignmentConstant));
                    SetFreeObject(
                        currentObject,
                        currentSize,
                        freeObjectMethodTable,
                        numComponentsOffset,
                        freeObjectBaseSize,
                        arrayBaseSize,
                        minFreeList,
                        freeListSlotOffset,
                        freeListPrevOffset,
                        freeListPrevEmpty,
                        heapVerifyGc,
                        doublyLinkedFreeList);
                    remainingSize = unchecked(remainingSize - currentSize);
                    currentObject += (nint)currentSize;
                }

                SetFreeObject(
                    currentObject,
                    remainingSize,
                    freeObjectMethodTable,
                    numComponentsOffset,
                    freeObjectBaseSize,
                    arrayBaseSize,
                    minFreeList,
                    freeListSlotOffset,
                    freeListPrevOffset,
                    freeListPrevEmpty,
                    heapVerifyGc,
                    doublyLinkedFreeList);
            }
        }

        [RuntimeExport("RhpGCHeapClearUnusedArray")]
        internal static unsafe void RhpGCHeapClearUnusedArray(
            byte* objectAddress,
            nuint size,
            nuint plugSkew,
            nuint freeObjectBaseSize,
            nuint alignmentConstant,
            nuint alignedMinObjectSize,
            uint host64Bit)
        {
            UnsetFreeObject(objectAddress, plugSkew, freeObjectBaseSize, 1);

            if (host64Bit == 0)
            {
                return;
            }

            nuint sizeAsObject = unchecked((nuint)(uint)(size - freeObjectBaseSize) + freeObjectBaseSize);
            if (sizeAsObject < size)
            {
                byte* currentObject = objectAddress + (nint)sizeAsObject;
                nuint remainingSize = unchecked(size - sizeAsObject);

                while (remainingSize > uint.MaxValue)
                {
                    nuint currentSize = unchecked(
                        uint.MaxValue -
                        alignmentConstant -
                        AlignObjectSize(alignedMinObjectSize, alignmentConstant));
                    UnsetFreeObject(currentObject, plugSkew, freeObjectBaseSize, 0);
                    remainingSize = unchecked(remainingSize - currentSize);
                    currentObject += (nint)currentSize;
                }

                UnsetFreeObject(currentObject, plugSkew, freeObjectBaseSize, 0);
            }
        }

        [RuntimeExport("RhpGCHeapGetResetMemoryRange")]
        internal static unsafe uint RhpGCHeapGetResetMemoryRange(
            byte* objectAddress,
            nuint size,
            nuint minFreeList,
            nuint plugSkew,
            nuint pageSize,
            nuint* pageStart,
            nuint* resetSize)
        {
            if (size <= 128 * 1024)
            {
                *pageStart = 0;
                *resetSize = 0;
                return 0;
            }

            unchecked
            {
                nuint sizeToSkip = minFreeList - plugSkew;
                nuint start = (nuint)objectAddress + sizeToSkip;
                *pageStart = (start + pageSize - 1) & ~(pageSize - 1);
                nuint end = ((nuint)objectAddress + size - sizeToSkip - plugSkew) &
                    ~(pageSize - 1);
                *resetSize = end - *pageStart;
            }

            return 1;
        }

        [RuntimeExport("RhpGCHeapUohObjectMarked")]
        internal static unsafe uint RhpGCHeapUohObjectMarked(
            byte* objectAddress,
            uint clear,
            byte* lowestAddress,
            byte* highestAddress,
            nuint objectHeaderSize,
            nuint syncBlockValueOffset,
            nuint markBit,
            nuint clearMarkedMask,
            uint pinnedBit)
        {
            return UohObjectMarked(
                objectAddress,
                clear,
                lowestAddress,
                highestAddress,
                objectHeaderSize,
                syncBlockValueOffset,
                markBit,
                clearMarkedMask,
                pinnedBit);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe uint UohObjectMarked(
            byte* objectAddress,
            uint clear,
            byte* lowestAddress,
            byte* highestAddress,
            nuint objectHeaderSize,
            nuint syncBlockValueOffset,
            nuint markBit,
            nuint clearMarkedMask,
            uint pinnedBit)
        {
            if (objectAddress < lowestAddress || objectAddress >= highestAddress)
            {
                return 1;
            }

            nuint rawMethodTable = *(nuint*)objectAddress;
            if ((rawMethodTable & markBit) == 0)
            {
                return 0;
            }

            if (clear != 0)
            {
                *(nuint*)objectAddress = rawMethodTable & ~clearMarkedMask;
                uint* syncBlockValue = (uint*)(objectAddress - (nint)objectHeaderSize +
                    (nint)syncBlockValueOffset);
                *syncBlockValue &= ~pinnedBit;
            }

            return 1;
        }

        [RuntimeExport("RhpGCHeapSweepUohSegment")]
        internal static unsafe uint RhpGCHeapSweepUohSegment(
            HeapSegmentPrefix* segment,
            byte* objectAddress,
            byte* plugEnd,
            uint resumeState,
            nuint alignmentConstant,
            nuint methodTableMask,
            nuint numComponentsOffset,
            byte* lowestAddress,
            byte* highestAddress,
            nuint objectHeaderSize,
            nuint syncBlockValueOffset,
            nuint markBit,
            nuint clearMarkedMask,
            uint pinnedBit,
            byte** gapStart,
            nuint* gapSize,
            byte** nextObjectAddress,
            byte** nextPlugEnd)
        {
            *gapStart = null;
            *gapSize = 0;
            *nextObjectAddress = objectAddress;
            *nextPlugEnd = plugEnd;
            bool continueMarkedPlug = resumeState != 0;

            while (true)
            {
                if (continueMarkedPlug)
                {
                    bool marked = true;
                    while (marked)
                    {
                        objectAddress += (nint)AlignObjectSize(
                            RawObjectSize(objectAddress, methodTableMask, numComponentsOffset),
                            alignmentConstant);
                        if (objectAddress >= segment->Allocated)
                        {
                            *nextObjectAddress = objectAddress;
                            *nextPlugEnd = objectAddress;
                            return 1;
                        }

                        marked = UohObjectMarked(
                            objectAddress,
                            1,
                            lowestAddress,
                            highestAddress,
                            objectHeaderSize,
                            syncBlockValueOffset,
                            markBit,
                            clearMarkedMask,
                            pinnedBit) != 0;
                    }

                    plugEnd = objectAddress;
                    continueMarkedPlug = false;
                }

                while (objectAddress < segment->Allocated)
                {
                    if (UohObjectMarked(
                        objectAddress,
                        1,
                        lowestAddress,
                        highestAddress,
                        objectHeaderSize,
                        syncBlockValueOffset,
                        markBit,
                        clearMarkedMask,
                        pinnedBit) != 0)
                    {
                        byte* plugStart = objectAddress;
                        if (plugStart > plugEnd)
                        {
                            *gapStart = plugEnd;
                            *gapSize = (nuint)(plugStart - plugEnd);
                            *nextObjectAddress = plugStart;
                            *nextPlugEnd = plugEnd;
                            return 0;
                        }

                        continueMarkedPlug = true;
                        break;
                    }

                    while (objectAddress < segment->Allocated &&
                        UohObjectMarked(
                            objectAddress,
                            0,
                            lowestAddress,
                            highestAddress,
                            objectHeaderSize,
                            syncBlockValueOffset,
                            markBit,
                            clearMarkedMask,
                            pinnedBit) == 0)
                    {
                        objectAddress += (nint)AlignObjectSize(
                            RawObjectSize(objectAddress, methodTableMask, numComponentsOffset),
                            alignmentConstant);
                    }
                }

                if (objectAddress >= segment->Allocated)
                {
                    *nextObjectAddress = objectAddress;
                    *nextPlugEnd = plugEnd;
                    return 1;
                }
            }
        }

        [RuntimeExport("RhpGCHeapSegClearMarkBits")]
        internal static unsafe void RhpGCHeapSegClearMarkBits(
            byte* start,
            byte* allocated,
            nuint methodTableMask,
            nuint clearMarkedMask,
            nuint numComponentsOffset,
            nuint alignmentConstant)
        {
            while (start < allocated)
            {
                nuint rawMethodTable = *(nuint*)start;
                if ((rawMethodTable & 1) != 0)
                {
                    *(nuint*)start = rawMethodTable & ~clearMarkedMask;
                }

                start += (nint)AlignObjectSize(
                    RawObjectSize(start, methodTableMask, numComponentsOffset),
                    alignmentConstant);
            }
        }

    }
}
