// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;

using Internal.Runtime;

namespace System.Runtime
{
    internal static partial class RuntimeExports
    {
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct CardRelocationScanResult
        {
            internal byte* NextObject;
            internal nuint Card;
            internal nuint PendingCrossGenerationReferences;
            internal nuint CrossGenerationReferences;
            internal nuint CondemnedReferences;
            internal nuint ClearedCards;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct RelocateSurvivorsView
        {
            internal byte* PinnedPlugEntry;
            internal byte* MarkStackArray;
            internal nuint* MarkStackBottom;
            internal nuint MarkStackTop;
            internal byte** OldestPinnedPlug;
            internal byte* LowestAddress;
            internal byte* HighestAddress;
            internal byte* GcLow;
            internal byte* GcHigh;
            internal byte* RegionGenerationMap;
            internal short* BrickTable;
            internal uint* CardTable;
            internal nuint MarkSize;
            internal nuint OffsetMarkFirst;
            internal nuint OffsetSavedPrePlugInfo;
            internal nuint OffsetSavedPostPlugInfo;
            internal nuint OffsetSavedPrePlugRelocation;
            internal nuint OffsetSavedPostPlugRelocation;
            internal nuint OffsetSavedPrePlugRelocationStart;
            internal nuint OffsetSavedPostPlugInfoStart;
            internal nuint ObjectAlignment;
            internal nuint PlugAndGapSize;
            internal nuint GapRelocationPairSize;
            internal nuint MinimumPrePinObjectSize;
            internal nuint CardSize;
            internal nuint BrickSize;
            internal int SegmentShift;
            internal int CondemnedGeneration;
            internal int RegionGenerationMask;
            internal int RegionSipMask;
            internal int RegionDemotedMask;
            internal uint* CardBundleTable;
            internal nuint CardBundleSize;
            internal uint InterlockedCardBundles;
            internal uint LohCompaction;
            internal byte* SegmentMappingTable;
            internal nuint SegmentMappingEntrySize;
            internal nuint OffsetRegionHeap;
            internal nint OffsetHeapLohCompacted;
            internal int* LohCompacted;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct CompactRegionView
        {
            internal short* BrickTable;
            internal byte* LowestAddress;
            internal uint* CardTable;
            internal uint* CardBundleTable;
            internal byte* MarkStackArray;
            internal nuint* MarkStackBottom;
            internal nuint MarkStackTop;
            internal byte** OldestPinnedPlug;
            internal nuint MarkSize;
            internal nuint OffsetMarkFirst;
            internal nuint OffsetSavedPrePlugInfo;
            internal nuint OffsetSavedPostPlugInfo;
            internal nuint OffsetSavedPrePlugRelocation;
            internal nuint OffsetSavedPostPlugRelocation;
            internal nuint OffsetSavedPostPlugInfoStart;
            internal nuint AlignedMinObjectSize;
            internal nuint MinFreeItemSizeNoPrev;
            internal nuint FreeObjectMethodTable;
            internal nuint NumComponentsOffset;
            internal nuint FreeObjectSize;
            internal nuint ArrayBaseSize;
            internal nuint MinFreeListSize;
            internal nuint FreeListPrevEmpty;
            internal byte* BeforeLastPlug;
            internal nuint CurrentCompactedBrick;
            internal byte* PinnedPlugEntry;
            internal uint HeapVerifyGc;
            internal uint DoublyLinkedFreeList;
            internal int CopyCards;
            internal uint InterlockedCardBundles;
            internal uint* MarkArray;
            internal byte* BackgroundSavedLowestAddress;
            internal byte* BackgroundSavedHighestAddress;
            internal byte* WriteWatchTable;
            internal uint WriteWatchShift;
            internal uint CopyMarkBits;
        }

        private unsafe struct CompactPlugState
        {
            internal byte* LastPlug;
            internal nint LastPlugRelocation;
            internal bool IsShortened;
        }

        [RuntimeExport("RhpGCHeapCompactRegion")]
        internal static unsafe void RhpGCHeapCompactRegion(
            CompactRegionView* view,
            nuint currentBrick,
            nuint endBrick,
            byte* endAddress)
        {
            CompactPlugState state = default;
            while (currentBrick <= endBrick)
            {
                int brickEntry = view->BrickTable[currentBrick];
                if (brickEntry >= 0)
                {
                    CompactInBrick(view, &state, CompactionBrickAddress(view, currentBrick) + brickEntry - 1);
                }

                currentBrick++;
            }

            if (state.LastPlug is not null)
            {
                CompactPlug(view, &state, state.LastPlug, (nuint)(endAddress - state.LastPlug), state.IsShortened);
            }
        }

        [RuntimeExport("RhpGCHeapCompactLohRegion")]
        internal static unsafe void RhpGCHeapCompactLohRegion(
            CompactRegionView* view,
            ThreadGapView* gapView,
            byte* objectAddress,
            byte* endAddress,
            byte* pinnedQueue,
            nuint* pinnedQueueBottom,
            nuint offsetMarkLength,
            nuint paddingSize)
        {
            const nuint Marked = 1;
            const uint PinnedBit = 0x20000000;
            while (objectAddress < endAddress)
            {
                // LOH objects are 8-byte aligned on every platform that uses regions.
                nuint objectSize = AlignCompactedObjectSize(GetObjectSize(objectAddress));
                if ((*(nuint*)objectAddress & Marked) != 0)
                {
                    *(nuint*)objectAddress &= view->DoublyLinkedFreeList != 0 ? ~Marked : ~(nuint)(sizeof(nuint) - 1);

                    byte* relocatedObject = objectAddress;
                    nuint gapSize;
                    uint* syncBlockValue = (uint*)objectAddress - 1;
                    if ((*syncBlockValue & PinnedBit) != 0)
                    {
                        // Pinned objects are visited in the same order in the plan and compact phases.
                        byte* entry = pinnedQueue + (nint)(*pinnedQueueBottom * view->MarkSize);
                        (*pinnedQueueBottom)++;
                        Debug.Assert(*(byte**)(entry + (nint)view->OffsetMarkFirst) == objectAddress);
                        gapSize = *(nuint*)(entry + (nint)offsetMarkLength);
                        *syncBlockValue &= ~PinnedBit;
                    }
                    else
                    {
                        gapSize = paddingSize;
                        relocatedObject += *(nint*)(objectAddress - 2 * sizeof(nuint));
                        CopyCompactedPlug(view, relocatedObject, objectAddress, objectSize);
                    }

                    ThreadGap(gapView, relocatedObject - (nint)gapSize, gapSize);
                }

                objectAddress += (nint)objectSize;
            }
        }

        private static unsafe void CompactInBrick(CompactRegionView* view, CompactPlugState* state, byte* tree)
        {
            // Compacting earlier plugs can overwrite this node's relocation metadata.
            short* children = (short*)(tree - 2 * sizeof(nuint));
            short leftChild = children[0];
            short rightChild = children[1];
            nint relocation = NodeRelocationDistance(tree);

            if (leftChild != 0)
            {
                CompactInBrick(view, state, tree + leftChild);
            }

            bool hasPrePlugInfo = false;
            bool hasPostPlugInfo = false;
            if (tree == *view->OldestPinnedPlug)
            {
                nuint markIndex = *view->MarkStackBottom;
                Debug.Assert(markIndex < view->MarkStackTop);
                byte* entry = view->MarkStackArray + (nint)(markIndex * view->MarkSize);
                Debug.Assert(*(byte**)(entry + (nint)view->OffsetMarkFirst) == tree);
                hasPrePlugInfo = *(int*)(entry + (nint)view->OffsetSavedPrePlugInfo) != 0;
                hasPostPlugInfo = *(int*)(entry + (nint)view->OffsetSavedPostPlugInfo) != 0;
                view->PinnedPlugEntry = entry;
                *view->MarkStackBottom = markIndex + 1;
                *view->OldestPinnedPlug = markIndex + 1 < view->MarkStackTop
                    ? *(byte**)(entry + (nint)(view->MarkSize + view->OffsetMarkFirst))
                    : null;
            }

            if (state->LastPlug is not null)
            {
                byte* lastPlugEnd = tree - (nint)NodeGapSize(tree);
                nuint lastPlugSize = (nuint)(lastPlugEnd - state->LastPlug);
                bool checkLastObject = state->IsShortened || hasPrePlugInfo;
                Debug.Assert(checkLastObject || lastPlugSize >= view->AlignedMinObjectSize);
                CompactPlug(view, state, state->LastPlug, lastPlugSize, checkLastObject);
            }
            else
            {
                Debug.Assert(!hasPrePlugInfo);
            }

            state->LastPlug = tree;
            state->LastPlugRelocation = relocation;
            state->IsShortened = hasPostPlugInfo;

            if (rightChild != 0)
            {
                CompactInBrick(view, state, tree + rightChild);
            }
        }

        private static unsafe void CompactPlug(
            CompactRegionView* view,
            CompactPlugState* state,
            byte* plug,
            nuint size,
            bool checkLastObject)
        {
            byte* relocatedPlug = plug + state->LastPlugRelocation;
            if (checkLastObject)
            {
                size += 3 * (nuint)sizeof(nuint);
                SwapCompactionPlugAndSaved(view, state->IsShortened);
            }

            Debug.Assert(NodeRelocationDistance(plug) == state->LastPlugRelocation);

            nuint paddingSize = 0;
            bool alreadyPadded = (*(nuint*)plug & 1) != 0;
            if (alreadyPadded)
            {
                *(nuint*)plug &= view->DoublyLinkedFreeList != 0 ? ~(nuint)1 : ~(nuint)(sizeof(nuint) - 1);
                paddingSize = view->AlignedMinObjectSize;
            }

            bool realigned = (*(nint*)(plug - 3 * sizeof(nuint)) & 1) != 0;
            if (realigned)
            {
                paddingSize += alreadyPadded
                    ? (nuint)sizeof(nuint)
                    : view->AlignedMinObjectSize | (nuint)sizeof(nuint);
            }

            if (paddingSize != 0)
            {
                FormatCompactionPadding(view, relocatedPlug, paddingSize);
            }

            if ((*(nuint*)plug & 1) != 0)
            {
                FormatCompactionPadding(view, relocatedPlug, view->AlignedMinObjectSize);
            }

            CopyCompactedPlug(view, relocatedPlug, plug, size);

            nuint currentRelocatedBrick = view->CurrentCompactedBrick;
            nuint relocatedPlugBrick = CompactionBrickOf(view, relocatedPlug);
            if (relocatedPlugBrick != currentRelocatedBrick)
            {
                if (view->BeforeLastPlug is not null)
                {
                    SetBrick(view->BrickTable, currentRelocatedBrick,
                        (nint)(view->BeforeLastPlug - CompactionBrickAddress(view, currentRelocatedBrick)));
                }

                currentRelocatedBrick = relocatedPlugBrick;
            }

            nuint endBrick = CompactionBrickOf(view, relocatedPlug + (nint)size - 1);
            if (endBrick != currentRelocatedBrick)
            {
                SetBrick(view->BrickTable, currentRelocatedBrick,
                    (nint)(relocatedPlug - CompactionBrickAddress(view, currentRelocatedBrick)));
                for (nuint brick = currentRelocatedBrick + 1; brick < endBrick; brick++)
                {
                    SetBrick(view->BrickTable, brick, -1);
                }

                view->BeforeLastPlug = CompactionBrickAddress(view, endBrick) - 1;
                currentRelocatedBrick = endBrick;
            }
            else
            {
                view->BeforeLastPlug = relocatedPlug;
            }

            view->CurrentCompactedBrick = currentRelocatedBrick;
            if (checkLastObject)
            {
                SwapCompactionPlugAndSaved(view, state->IsShortened);
            }
        }

        private static unsafe void SwapCompactionPlugAndSaved(CompactRegionView* view, bool postPlug)
        {
            byte* entry = view->PinnedPlugEntry;
            Debug.Assert(*(int*)(entry + (nint)(postPlug ? view->OffsetSavedPostPlugInfo : view->OffsetSavedPrePlugInfo)) != 0);
            nuint* saved = (nuint*)(entry + (nint)(postPlug ? view->OffsetSavedPostPlugRelocation : view->OffsetSavedPrePlugRelocation));
            nuint* plugInfo = (nuint*)(postPlug
                ? *(byte**)(entry + (nint)view->OffsetSavedPostPlugInfoStart)
                : *(byte**)(entry + (nint)view->OffsetMarkFirst) - 4 * sizeof(nuint));

            for (int i = 0; i < 3; i++)
            {
                nuint temp = plugInfo[i];
                plugInfo[i] = saved[i];
                saved[i] = temp;
            }
        }

        private static unsafe void FormatCompactionPadding(CompactRegionView* view, byte* relocatedPlug, nuint size)
        {
            byte* padding = relocatedPlug - (nint)size;
            FormatCompactionFreeObject(view, padding, size);

            nuint firstBrick = CompactionBrickOf(view, padding);
            nuint endBrick = CompactionBrickOf(view, relocatedPlug);
            if (firstBrick != endBrick)
            {
                SetBrick(view->BrickTable, firstBrick, (nint)(padding - CompactionBrickAddress(view, firstBrick)));
                for (nuint brick = firstBrick + 1; brick < endBrick; brick++)
                {
                    SetBrick(view->BrickTable, brick, (nint)firstBrick - (nint)brick);
                }
            }
        }

        private static unsafe void FormatCompactionFreeObject(CompactRegionView* view, byte* address, nuint size)
        {
            Debug.Assert(size >= view->AlignedMinObjectSize);
            SetFreeObject(
                address, size, view->FreeObjectMethodTable, view->NumComponentsOffset, view->FreeObjectSize,
                view->ArrayBaseSize, view->MinFreeListSize, 2 * (nuint)sizeof(nuint), 3 * (nuint)sizeof(nuint),
                view->FreeListPrevEmpty, view->HeapVerifyGc, view->DoublyLinkedFreeList);
        }

        private static unsafe void CopyCompactedPlug(CompactRegionView* view, byte* dest, byte* src, nuint size)
        {
            if (dest == src)
            {
                return;
            }

            const nuint BgcMarkedByFgc = 2;
            const nuint MakeFreeObjectInCompact = 4;
            if (view->CopyMarkBits != 0)
            {
                CopyCompactionMarkBits(view, dest, src, size);
            }

            bool setBackgroundMarkBits = false;
            bool makeFreeObject = false;
            if (view->DoublyLinkedFreeList != 0)
            {
                setBackgroundMarkBits = (*(nuint*)src & BgcMarkedByFgc) != 0;
                if (setBackgroundMarkBits)
                {
                    *(nuint*)src &= ~BgcMarkedByFgc;
                }

                makeFreeObject = size <= view->MinFreeItemSizeNoPrev && (*(nuint*)src & MakeFreeObjectInCompact) != 0;
                if (makeFreeObject)
                {
                    *(nuint*)src &= ~MakeFreeObjectInCompact;
                }
            }

            Debug.Assert(size % (nuint)sizeof(nuint) == 0);
            CopyCompactionMemory(
                (nuint*)dest - 1,
                (nuint*)src - 1,
                size / (nuint)sizeof(nuint));

            if (setBackgroundMarkBits)
            {
                byte* destObject = dest;
                byte* destEnd = dest + (nint)size;
                while (destObject < destEnd)
                {
                    byte* nextObject = destObject + (nint)AlignCompactedObjectSize(GetObjectSize(destObject));
                    SetCompactionMarkBit(view, destObject);
                    destObject = nextObject;
                }
            }

            if (makeFreeObject)
            {
                nuint fillerSize = *(nuint*)(dest + (nint)view->MinFreeItemSizeNoPrev);
                FormatCompactionFreeObject(view, dest + (nint)size, fillerSize);
            }

            if (view->WriteWatchTable is not null)
            {
                // The object header at the end of the range holds no references.
                nuint firstByte = (nuint)dest >> (int)view->WriteWatchShift;
                nuint lastByte = ((nuint)dest + size - (nuint)sizeof(nuint) - 1) >> (int)view->WriteWatchShift;
                for (nuint index = firstByte; index <= lastByte; index++)
                {
                    view->WriteWatchTable[index] = 0xff;
                }
            }

            CopyCompactionCards(
                view->CardTable, view->CardBundleTable, view->InterlockedCardBundles != 0, dest, src, size, view->CopyCards != 0);
        }

        private static unsafe nuint AlignCompactedObjectSize(nuint size) =>
            (size + (nuint)sizeof(nuint) - 1) & ~((nuint)sizeof(nuint) - 1);

        private static unsafe void CopyCompactionMarkBits(CompactRegionView* view, byte* dest, byte* src, nuint size)
        {
            nint relocation = (nint)dest - (nint)src;
            byte* sourceEnd = src + (nint)size;
            while (src < sourceEnd)
            {
                byte* nextObject = src + (nint)AlignCompactedObjectSize(GetObjectSize(src));

                // Objects outside the range covered by the background GC count as marked.
                bool marked = true;
                if (src >= view->BackgroundSavedLowestAddress && src < view->BackgroundSavedHighestAddress)
                {
                    uint* markWord = GetCompactionMarkWord(view, src, out uint markBit);
                    marked = (*markWord & markBit) != 0;
                    if (marked)
                    {
                        *markWord &= ~markBit;
                    }
                }

                if (marked)
                {
                    SetCompactionMarkBit(view, src + relocation);
                }

                src = nextObject;
            }
        }

        private static unsafe void SetCompactionMarkBit(CompactRegionView* view, byte* objectAddress)
        {
            // With regions every heap saves the same background GC range.
            if (objectAddress >= view->BackgroundSavedLowestAddress && objectAddress < view->BackgroundSavedHighestAddress)
            {
                uint* markWord = GetCompactionMarkWord(view, objectAddress, out uint markBit);

                // A mark word covers less than a region, so no other heap updates it.
                *markWord |= markBit;
            }
        }

        private static unsafe uint* GetCompactionMarkWord(CompactRegionView* view, byte* objectAddress, out uint markBit)
        {
            nuint bitIndex = (nuint)objectAddress / (2 * (nuint)sizeof(nuint));
            markBit = 1u << (int)(bitIndex % 32);
            return view->MarkArray + (nint)(bitIndex / 32);
        }

        private static unsafe void CopyCompactionMemory(nuint* dest, nuint* src, nuint words)
        {
            // The native copy proceeds forward even when the source and destination overlap.
            while (words >= 4)
            {
                dest[0] = src[0];
                dest[1] = src[1];
                dest[2] = src[2];
                dest[3] = src[3];
                dest += 4;
                src += 4;
                words -= 4;
            }

            if ((words & 2) != 0)
            {
                dest[0] = src[0];
                dest[1] = src[1];
                dest += 2;
                src += 2;
            }

            if ((words & 1) != 0)
            {
                *dest = *src;
            }
        }

        private static unsafe nuint CompactionBrickOf(CompactRegionView* view, byte* address)
        {
            return (nuint)(address - view->LowestAddress) >> (sizeof(nuint) == 8 ? 12 : 11);
        }

        private static unsafe byte* CompactionBrickAddress(CompactRegionView* view, nuint brick)
        {
            return view->LowestAddress + (nint)(brick << (sizeof(nuint) == 8 ? 12 : 11));
        }

        private unsafe struct RelocatePlugState
        {
            internal byte* LastPlug;
            internal bool IsShortened;
        }

        [RuntimeExport("RhpGCHeapRelocateSurvivorsInRegion")]
        internal static unsafe void RhpGCHeapRelocateSurvivorsInRegion(
            RelocateSurvivorsView* view,
            nuint currentBrick,
            nuint endBrick,
            byte* endAddress)
        {
            Debug.Assert(view->MarkSize != 0);
            Debug.Assert(view->ObjectAlignment != 0);
            Debug.Assert(view->CardSize != 0);
            Debug.Assert(view->BrickSize != 0);

            RelocatePlugState state = default;
            for (; currentBrick <= endBrick; currentBrick++)
            {
                int brickEntry = view->BrickTable[currentBrick];
                if (brickEntry >= 0)
                {
                    byte* tree = view->LowestAddress + (nint)(currentBrick * view->BrickSize) + brickEntry - 1;
                    RelocateSurvivorsInBrick(view, &state, tree);
                }
            }

            if (state.LastPlug is not null)
            {
                Debug.Assert(!state.IsShortened);
                RelocateSurvivorsInPlug(view, state.LastPlug, endAddress, state.IsShortened);
            }
        }

        [RuntimeExport("RhpGCHeapRelocateMarkedLohObjects")]
        internal static unsafe void RhpGCHeapRelocateMarkedLohObjects(
            RelocateSurvivorsView* view,
            byte* objectAddress,
            byte* endAddress,
            nuint* totalReferences,
            nuint* zeroReferences)
        {
            const nuint Marked = 1;
            while (objectAddress < endAddress)
            {
                nuint objectSize = GetObjectSize(objectAddress);
                Debug.Assert(objectSize != 0);
                if ((*(nuint*)objectAddress & Marked) != 0 && ContainsGCPointers(objectAddress))
                {
                    GCDescSlotEnumerator slots = default;
                    slots.Initialize(
                        GetMethodTable(objectAddress),
                        objectAddress,
                        objectSize,
                        null,
                        useStartAddress: false,
                        (byte*)((nuint)objectAddress + objectSize - (nuint)sizeof(nuint)));

                    while (slots.MoveNext())
                    {
                        byte** slot = slots.Current;
                        if (*slot is null)
                        {
                            (*zeroReferences)++;
                        }

                        (*totalReferences)++;
                        RelocateSurvivorReference(view, slot);
                    }
                }

                objectAddress = (byte*)((nuint)objectAddress +
                    ((objectSize + view->ObjectAlignment - 1) & ~(view->ObjectAlignment - 1)));
            }
        }

        [RuntimeExport("RhpGCHeapRelocateUohObjects")]
        internal static unsafe void RhpGCHeapRelocateUohObjects(
            RelocateSurvivorsView* view,
            byte* objectAddress,
            byte* endAddress)
        {
            Debug.Assert(view->ObjectAlignment != 0);
            Debug.Assert(view->CardSize != 0);
            Debug.Assert(view->BrickSize != 0);

            RelocateObjects(view, objectAddress, endAddress);
        }

        [RuntimeExport("RhpGCHeapRelocateSweptInPlanObjects")]
        internal static unsafe void RhpGCHeapRelocateSweptInPlanObjects(
            RelocateSurvivorsView* view,
            byte* objectAddress,
            byte* endAddress,
            int parentPlanGeneration,
            int regionPlanGenerationShift)
        {
            // A negative parent generation selects the ordinary demotion check.
            if (parentPlanGeneration < 0)
            {
                RelocateObjects(view, objectAddress, endAddress);
                return;
            }

            while (objectAddress < endAddress)
            {
                nuint objectSize = GetObjectSize(objectAddress);
                Debug.Assert(objectSize != 0);
                if (ContainsGCPointers(objectAddress))
                {
                    GCDescSlotEnumerator slots = default;
                    slots.Initialize(
                        GetMethodTable(objectAddress),
                        objectAddress,
                        objectSize,
                        null,
                        useStartAddress: false,
                        (byte*)((nuint)objectAddress + objectSize - (nuint)sizeof(nuint)));

                    while (slots.MoveNext())
                    {
                        byte** slot = slots.Current;
                        byte* referencedObject = RelocateSurvivorAddress(view, *slot);
                        *slot = referencedObject;
                        if (referencedObject >= view->LowestAddress &&
                            referencedObject < view->HighestAddress &&
                            view->RegionGenerationMap[(nuint)referencedObject >> view->SegmentShift] >> regionPlanGenerationShift < parentPlanGeneration)
                        {
                            SetRelocationCard(view, (byte*)slot);
                        }
                    }
                }

                objectAddress = (byte*)((nuint)objectAddress +
                    ((objectSize + view->ObjectAlignment - 1) & ~(view->ObjectAlignment - 1)));
            }
        }

        [RuntimeExport("RhpGCHeapRelocateThroughCardsRange")]
        internal static unsafe void RhpGCHeapRelocateThroughCardsRange(
            byte* firstObject,
            byte* startAddress,
            byte* limit,
            int currentGeneration,
            byte* gcLow,
            byte* gcHigh,
            byte* ephemeralLow,
            byte* ephemeralHigh,
            byte* regionGenerationMap,
            int segmentShift,
            int condemnedGeneration,
            int regionGenerationMask,
            int regionSipMask,
            int regionPlanGenerationShift,
            nuint objectAlignment,
            nuint cardSize,
            nuint brickSize,
            byte* lowestAddress,
            short* brickTable,
            uint* cardTable,
            nuint firstCard,
            nuint pendingCrossGenerationReferences,
            CardRelocationScanResult* result)
        {
            Debug.Assert(firstObject is not null);
            Debug.Assert(startAddress is not null);
            Debug.Assert(limit is not null);
            Debug.Assert(regionGenerationMap is not null);
            Debug.Assert(brickTable is not null);
            Debug.Assert(cardTable is not null);
            Debug.Assert(result is not null);
            Debug.Assert(objectAlignment != 0 && (objectAlignment & (objectAlignment - 1)) == 0);
            Debug.Assert(cardSize != 0);
            Debug.Assert(brickSize != 0);

            result->Card = firstCard;
            result->PendingCrossGenerationReferences = pendingCrossGenerationReferences;
            result->CrossGenerationReferences = 0;
            result->CondemnedReferences = 0;
            result->ClearedCards = 0;

            byte* objectAddress = firstObject;
            while (objectAddress < limit)
            {
                nuint objectSize = GetObjectSize(objectAddress);
                Debug.Assert(objectSize != 0);
                byte* nextObject = (byte*)((nuint)objectAddress +
                    ((objectSize + objectAlignment - 1) & ~(objectAlignment - 1)));
                if (nextObject > limit)
                {
                    break;
                }

                if (nextObject >= startAddress && ContainsGCPointers(objectAddress))
                {
                    MethodTable* methodTable = GetMethodTable(objectAddress);
                    GCDescSlotEnumerator slots = default;
                    slots.Initialize(
                        methodTable,
                        objectAddress,
                        objectSize,
                        startAddress,
                        useStartAddress: true,
                        (byte*)((nuint)objectAddress + objectSize - (nuint)sizeof(nuint)));

                    while (slots.MoveNext())
                    {
                        byte** slot = slots.Current;
                        nuint card = (nuint)slot / cardSize;
                        if (card > result->Card)
                        {
                            if (result->PendingCrossGenerationReferences == 0)
                            {
                                ClearCards(cardTable, result->Card, card);
                                result->ClearedCards += card - result->Card;
                            }

                            result->CrossGenerationReferences += result->PendingCrossGenerationReferences;
                            result->PendingCrossGenerationReferences = 0;
                            result->Card = card;
                        }

                        byte* referencedObject = *slot;
                        if (referencedObject is null ||
                            referencedObject < ephemeralLow ||
                            referencedObject >= ephemeralHigh)
                        {
                            continue;
                        }

                        nuint regionIndex = (nuint)referencedObject >> segmentShift;
                        byte regionInfo = regionGenerationMap[regionIndex];
                        if ((regionInfo & regionGenerationMask) <= condemnedGeneration)
                        {
                            result->CondemnedReferences++;
                            if (referencedObject >= gcLow &&
                                referencedObject < gcHigh &&
                                (regionInfo & (regionGenerationMask | regionSipMask)) <= condemnedGeneration)
                            {
                                referencedObject = RelocateAddress(referencedObject, lowestAddress, brickTable, brickSize);
                                *slot = referencedObject;
                            }
                        }

                        regionIndex = (nuint)referencedObject >> segmentShift;
                        int planGeneration = regionGenerationMap[regionIndex] >> regionPlanGenerationShift;
                        if (planGeneration < currentGeneration)
                        {
                            result->PendingCrossGenerationReferences++;
                        }
                    }
                }

                FixBrickToHighest(brickTable, lowestAddress, brickSize, objectAddress, nextObject);
                objectAddress = nextObject;
            }

            result->NextObject = objectAddress;
        }

        private static unsafe void RelocateSurvivorsInBrick(
            RelocateSurvivorsView* view,
            RelocatePlugState* state,
            byte* tree)
        {
            short leftChild = *(short*)(tree - (nint)(2 * sizeof(nuint)));
            if (leftChild != 0)
            {
                RelocateSurvivorsInBrick(view, state, tree + leftChild);
            }

            bool hasPrePlugInfo = false;
            bool hasPostPlugInfo = false;
            if (tree == *view->OldestPinnedPlug)
            {
                nuint markIndex = *view->MarkStackBottom;
                Debug.Assert(markIndex < view->MarkStackTop);
                byte* markEntry = view->MarkStackArray + (nint)(markIndex * view->MarkSize);
                Debug.Assert(*(byte**)(markEntry + (nint)view->OffsetMarkFirst) == tree);
                hasPrePlugInfo = *(int*)(markEntry + (nint)view->OffsetSavedPrePlugInfo) != 0;
                hasPostPlugInfo = *(int*)(markEntry + (nint)view->OffsetSavedPostPlugInfo) != 0;
                view->PinnedPlugEntry = markEntry;
                *view->MarkStackBottom = markIndex + 1;
                *view->OldestPinnedPlug = markIndex + 1 < view->MarkStackTop
                    ? *(byte**)(view->MarkStackArray + (nint)((markIndex + 1) * view->MarkSize + view->OffsetMarkFirst))
                    : null;
            }

            byte* lastPlug = state->LastPlug;
            if (lastPlug is not null)
            {
                nuint gapSize = NodeGapSize(tree);
                byte* lastPlugEnd = tree - (nint)gapSize;
                bool checkLastObject = state->IsShortened || hasPrePlugInfo;
                RelocateSurvivorsInPlug(view, lastPlug, lastPlugEnd, checkLastObject);
            }
            else
            {
                Debug.Assert(!hasPrePlugInfo);
            }

            state->LastPlug = tree;
            state->IsShortened = hasPostPlugInfo;

            short rightChild = *(short*)(tree - (nint)(2 * sizeof(nuint)) + sizeof(short));
            if (rightChild != 0)
            {
                RelocateSurvivorsInBrick(view, state, tree + rightChild);
            }
        }

        private static unsafe void RelocateSurvivorsInPlug(
            RelocateSurvivorsView* view,
            byte* plug,
            byte* plugEnd,
            bool checkLastObject)
        {
            if (checkLastObject)
            {
                RelocateShortenedSurvivors(view, plug, plugEnd);
                return;
            }

            RelocateObjects(view, plug, plugEnd);
        }

        private static unsafe void RelocateObjects(RelocateSurvivorsView* view, byte* objectAddress, byte* endAddress)
        {
            while (objectAddress < endAddress)
            {
                nuint objectSize = GetObjectSize(objectAddress);
                byte* nextObject = (byte*)((nuint)objectAddress +
                    ((objectSize + view->ObjectAlignment - 1) & ~(view->ObjectAlignment - 1)));
                RelocateObject(view, objectAddress, objectSize);
                Debug.Assert(objectSize != 0);
                objectAddress = nextObject;
            }
        }

        private static unsafe void RelocateShortenedSurvivors(
            RelocateSurvivorsView* view,
            byte* plug,
            byte* plugEnd)
        {
            byte* pinnedPlugEntry = view->PinnedPlugEntry;
            Debug.Assert(pinnedPlugEntry is not null);
            byte* pinnedPlug = *(byte**)(pinnedPlugEntry + (nint)view->OffsetMarkFirst);
            int prePlugInfo = *(int*)(pinnedPlugEntry + (nint)view->OffsetSavedPrePlugInfo);
            int postPlugInfo = *(int*)(pinnedPlugEntry + (nint)view->OffsetSavedPostPlugInfo);
            bool isPinned = plug == pinnedPlug;
            bool checkShortObject = isPinned
                ? (postPlugInfo & (1 << (sizeof(int) * 8 - 1))) != 0
                : (prePlugInfo & (1 << (sizeof(int) * 8 - 1))) != 0;

            plugEnd += (nint)view->GapRelocationPairSize;

            byte* objectAddress = plug;
            while (objectAddress < plugEnd)
            {
                if (checkShortObject && (uint)((nuint)plugEnd - (nuint)objectAddress) < (uint)view->MinimumPrePinObjectSize)
                {
                    if (isPinned)
                    {
                        byte* savedPlugInfoStart = *(byte**)(pinnedPlugEntry + (nint)view->OffsetSavedPostPlugInfoStart);
                        byte* savedInfoToRelocate = pinnedPlugEntry + (nint)view->OffsetSavedPostPlugRelocation;
                        RelocateSavedShortReferences(view, postPlugInfo, savedPlugInfoStart, savedInfoToRelocate);
                    }
                    else
                    {
                        RelocatePrePlugInfo(view, pinnedPlugEntry, pinnedPlug);
                        byte* savedPlugInfoStart = pinnedPlug - (nint)view->PlugAndGapSize;
                        byte* savedInfoToRelocate = pinnedPlugEntry + (nint)view->OffsetSavedPrePlugRelocation;
                        RelocateSavedShortReferences(view, prePlugInfo, savedPlugInfoStart, savedInfoToRelocate);
                    }

                    break;
                }

                nuint objectSize = GetObjectSize(objectAddress);
                byte* nextObject = (byte*)((nuint)objectAddress +
                    ((objectSize + view->ObjectAlignment - 1) & ~(view->ObjectAlignment - 1)));
                if (nextObject >= plugEnd)
                {
                    byte* shortenedEnd = nextObject - (nint)view->PlugAndGapSize;
                    RelocateShortenedObject(view, objectAddress, objectSize, shortenedEnd, pinnedPlugEntry, isPinned);
                }
                else
                {
                    RelocateObject(view, objectAddress, objectSize);
                }

                Debug.Assert(objectSize != 0);
                objectAddress = nextObject;
            }
        }

        private static unsafe void RelocateShortenedObject(
            RelocateSurvivorsView* view,
            byte* objectAddress,
            nuint objectSize,
            byte* shortenedEnd,
            byte* pinnedPlugEntry,
            bool isPinned)
        {
            byte* pinnedPlug = *(byte**)(pinnedPlugEntry + (nint)view->OffsetMarkFirst);
            if (!isPinned)
            {
                RelocatePrePlugInfo(view, pinnedPlugEntry, pinnedPlug);
            }

            byte* savedPlugInfoStart = isPinned
                ? *(byte**)(pinnedPlugEntry + (nint)view->OffsetSavedPostPlugInfoStart)
                : pinnedPlug - (nint)view->PlugAndGapSize;
            byte* savedInfoToRelocate = isPinned
                ? pinnedPlugEntry + (nint)view->OffsetSavedPostPlugRelocation
                : pinnedPlugEntry + (nint)view->OffsetSavedPrePlugRelocation;

            if (!ContainsGCPointers(objectAddress))
            {
                return;
            }

            GCDescSlotEnumerator slots = default;
            slots.Initialize(
                GetMethodTable(objectAddress),
                objectAddress,
                objectSize,
                null,
                useStartAddress: false,
                (byte*)((nuint)objectAddress + objectSize - (nuint)sizeof(nuint)));

            while (slots.MoveNext())
            {
                byte** slot = slots.Current;
                if ((byte*)slot >= shortenedEnd)
                {
                    nuint index = ((nuint)slot - (nuint)savedPlugInfoStart) / (nuint)sizeof(byte*);
                    RelocateShortReference(view, slot, (byte**)(savedInfoToRelocate + (nint)(index * (nuint)sizeof(byte*))));
                }
                else
                {
                    RelocateSurvivorReference(view, slot);
                }
            }
        }

        private static unsafe void RelocateSavedShortReferences(
            RelocateSurvivorsView* view,
            int flags,
            byte* savedPlugInfoStart,
            byte* savedInfoToRelocate)
        {
            int maximumShortBits = (int)(view->GapRelocationPairSize / (nuint)sizeof(byte*));
            int shortBitStart = sizeof(int) * 8 - 1 - maximumShortBits;
            for (int bit = 0; bit < maximumShortBits; bit++)
            {
                if ((flags & (1 << (shortBitStart + bit))) != 0)
                {
                    byte** addressToSetCard = (byte**)savedPlugInfoStart + bit;
                    byte** addressToRelocate = (byte**)(savedInfoToRelocate + (nint)((nuint)bit * (nuint)sizeof(byte*)));
                    RelocateShortReference(view, addressToSetCard, addressToRelocate);
                }
            }
        }

        private static unsafe void RelocatePrePlugInfo(
            RelocateSurvivorsView* view,
            byte* pinnedPlugEntry,
            byte* pinnedPlug)
        {
            byte* prePlugStart = pinnedPlug - (nint)view->PlugAndGapSize + sizeof(byte*);
            prePlugStart = RelocateSurvivorAddress(view, prePlugStart);
            *(byte**)(pinnedPlugEntry + (nint)view->OffsetSavedPrePlugRelocationStart) = prePlugStart - sizeof(byte*);
        }

        private static unsafe void RelocateObject(RelocateSurvivorsView* view, byte* objectAddress, nuint objectSize)
        {
            if (!ContainsGCPointers(objectAddress))
            {
                return;
            }

            GCDescSlotEnumerator slots = default;
            slots.Initialize(
                GetMethodTable(objectAddress),
                objectAddress,
                objectSize,
                null,
                useStartAddress: false,
                (byte*)((nuint)objectAddress + objectSize - (nuint)sizeof(nuint)));

            while (slots.MoveNext())
            {
                RelocateSurvivorReference(view, slots.Current);
            }
        }

        private static unsafe void RelocateSurvivorReference(RelocateSurvivorsView* view, byte** slot)
        {
            *slot = RelocateSurvivorAddress(view, *slot);
            MarkDemotedReference(view, *slot, (byte*)slot);
        }

        private static unsafe void RelocateShortReference(
            RelocateSurvivorsView* view,
            byte** addressToSetCard,
            byte** addressToRelocate)
        {
            *addressToRelocate = RelocateSurvivorAddress(view, *addressToRelocate);
            MarkDemotedReference(view, *addressToRelocate, (byte*)addressToSetCard);
        }

        private static unsafe byte* RelocateSurvivorAddress(RelocateSurvivorsView* view, byte* oldAddress)
        {
            if (oldAddress < view->GcLow || oldAddress >= view->GcHigh)
            {
                return oldAddress;
            }

            nuint regionIndex = (nuint)oldAddress >> view->SegmentShift;
            byte regionInfo = view->RegionGenerationMap[regionIndex];
            if ((regionInfo & (view->RegionGenerationMask | view->RegionSipMask)) > view->CondemnedGeneration)
            {
                return oldAddress;
            }

            if (view->LohCompaction != 0 &&
                view->BrickTable[((nuint)oldAddress - (nuint)view->LowestAddress) / view->BrickSize] == 0)
            {
                return RelocateLohAddress(view, oldAddress);
            }

            return RelocateAddress(oldAddress, view->LowestAddress, view->BrickTable, view->BrickSize);
        }

        private static unsafe byte* RelocateLohAddress(RelocateSurvivorsView* view, byte* oldAddress)
        {
            nuint index = (nuint)oldAddress >> view->SegmentShift;
            HeapSegmentPrefix* region = (HeapSegmentPrefix*)(view->SegmentMappingTable + (nint)(index * view->SegmentMappingEntrySize));

            // Allocated is zero for a freed region and holds a negative index
            // adjustment for the trailing basic units of a large region.
            nint firstField = (nint)region->Allocated;
            if (firstField == 0)
            {
                return oldAddress;
            }

            if (firstField < 0)
            {
                region = (HeapSegmentPrefix*)((byte*)region + firstField * (nint)view->SegmentMappingEntrySize);
            }

            if (oldAddress < region->Mem || oldAddress >= region->Reserved ||
                (region->Flags & (HeapSegmentFlagsLoh | HeapSegmentFlagsReadOnly)) != HeapSegmentFlagsLoh)
            {
                return oldAddress;
            }

            int* lohCompacted = view->LohCompacted is not null
                ? view->LohCompacted
                : (int*)(*(byte**)((byte*)region + (nint)view->OffsetRegionHeap) + view->OffsetHeapLohCompacted);
            if (*lohCompacted == 0)
            {
                return oldAddress;
            }

            // plan_loh stored the distance in the padding that precedes each LOH object.
            return oldAddress + *(nint*)(oldAddress - 2 * sizeof(nuint));
        }

        private static unsafe void MarkDemotedReference(
            RelocateSurvivorsView* view,
            byte* referencedObject,
            byte* parentObject)
        {
            if (referencedObject < view->LowestAddress || referencedObject >= view->HighestAddress)
            {
                return;
            }

            nuint regionIndex = (nuint)referencedObject >> view->SegmentShift;
            if ((view->RegionGenerationMap[regionIndex] & view->RegionDemotedMask) != 0)
            {
                SetRelocationCard(view, parentObject);
            }
        }

        private static unsafe void SetRelocationCard(RelocateSurvivorsView* view, byte* parentObject)
        {
            SetCard(view->CardTable, view->CardBundleTable, view->CardBundleSize,
                view->InterlockedCardBundles != 0, (nuint)parentObject / view->CardSize);
        }

        private static unsafe byte* RelocateAddress(
            byte* oldAddress,
            byte* lowestAddress,
            short* brickTable,
            nuint brickSize)
        {
            nuint brick = ((nuint)oldAddress - (nuint)lowestAddress) / brickSize;
            int brickEntry = brickTable[brick];
            if (brickEntry == 0)
            {
                return oldAddress;
            }

            while (true)
            {
                while (brickEntry < 0)
                {
                    brick = unchecked((nuint)((nint)brick + brickEntry));
                    brickEntry = brickTable[brick];
                }

                byte* node = (byte*)((nuint)lowestAddress + brick * brickSize + (nuint)(brickEntry - 1));
                byte* foundNode = TreeSearch(node, oldAddress);
                if (foundNode <= oldAddress)
                {
                    return oldAddress + NodeRelocationDistance(foundNode);
                }

                if (NodeIsLeft(foundNode))
                {
                    return oldAddress + NodeRelocationDistance(foundNode) + (nint)NodeGapSize(foundNode);
                }

                brick--;
                brickEntry = brickTable[brick];
            }
        }

        private const nuint CompactionCardBundleSize = 32;

        private static unsafe void CopyCompactionCards(
            uint* cardTable,
            uint* cardBundleTable,
            bool interlockedBundles,
            byte* dest,
            byte* src,
            nuint size,
            bool copyCards)
        {
            nuint cardSize = sizeof(nuint) == 8 ? 256u : 128u;
            nuint destinationAddress = (nuint)dest;
            nuint cardMask = cardSize - 1;
            nuint startDestinationCardAddress = unchecked((destinationAddress + cardSize - 1) & ~cardMask);
            nuint startDestinationCard = startDestinationCardAddress / cardSize;

            if (!copyCards)
            {
                nuint endDestinationAddress = unchecked(destinationAddress + size);
                nuint endDestinationCardAddress = endDestinationAddress & ~cardMask;
                ClearCards(cardTable, startDestinationCard, endDestinationCardAddress / cardSize);
                return;
            }

            nuint sourceAddress = (nuint)src;
            nuint relocationDistance = unchecked(sourceAddress - destinationAddress);
            nuint sourceBoundaryCard = unchecked(startDestinationCardAddress + relocationDistance) / cardSize;
            nuint endDestinationCard = unchecked(destinationAddress + size - 1) / cardSize;
            nuint endSourceCard = unchecked(sourceAddress + size - 1) / cardSize;
            nuint firstDestinationCard = destinationAddress / cardSize;
            nuint firstSourceCard = sourceAddress / cardSize;

            if (startDestinationCard != firstDestinationCard &&
                sourceBoundaryCard <= endSourceCard &&
                CompactionCardIsSet(cardTable, sourceBoundaryCard))
            {
                SetCard(cardTable, cardBundleTable, CompactionCardBundleSize, interlockedBundles, firstDestinationCard);
            }

            if (CompactionCardIsSet(cardTable, firstSourceCard))
            {
                SetCard(cardTable, cardBundleTable, CompactionCardBundleSize, interlockedBundles, firstDestinationCard);
            }

            CopyCompactionCardRange(
                cardTable, cardBundleTable, interlockedBundles, startDestinationCard, sourceBoundaryCard, endDestinationCard,
                (destinationAddress & cardMask) != (sourceAddress & cardMask));

            nuint sourceEndBoundaryCard = unchecked(endDestinationCard * cardSize + relocationDistance) / cardSize;
            if (sourceEndBoundaryCard >= firstSourceCard && CompactionCardIsSet(cardTable, sourceEndBoundaryCard))
            {
                SetCard(cardTable, cardBundleTable, CompactionCardBundleSize, interlockedBundles, endDestinationCard);
            }

            if (CompactionCardIsSet(cardTable, endSourceCard))
            {
                SetCard(cardTable, cardBundleTable, CompactionCardBundleSize, interlockedBundles, endDestinationCard);
            }

            if (cardBundleTable is not null)
            {
                nuint startBundle = firstDestinationCard / CardWordWidth / CompactionCardBundleSize;
                nuint endCardWord = endDestinationCard / CardWordWidth;
                nuint endBundle = (endCardWord + CompactionCardBundleSize - 1) / CompactionCardBundleSize;
                SetCompactionCardBundles(cardBundleTable, interlockedBundles, startBundle, endBundle);
            }
        }

        private static unsafe bool CompactionCardIsSet(uint* cardTable, nuint card)
        {
            return (cardTable[card / CardWordWidth] & (1u << (int)(card % CardWordWidth))) != 0;
        }

        private static unsafe void CopyCompactionCardRange(
            uint* cardTable,
            uint* cardBundleTable,
            bool interlockedBundles,
            nuint destinationCard,
            nuint sourceCard,
            nuint endCard,
            bool copyNextCard)
        {
            if (destinationCard >= endCard)
            {
                return;
            }

            nuint sourceWord = sourceCard / CardWordWidth;
            nuint destinationWord = destinationCard / CardWordWidth;
            int sourceBit = (int)(sourceCard % CardWordWidth);
            int destinationBit = (int)(destinationCard % CardWordWidth);
            uint sourceWordValue = cardTable[sourceWord];
            uint destinationWordValue = cardTable[destinationWord];

            for (nuint card = destinationCard; card < endCard; card++)
            {
                uint destinationBitMask = 1u << destinationBit;
                if ((sourceWordValue & (1u << sourceBit)) != 0)
                {
                    destinationWordValue |= destinationBitMask;
                }
                else
                {
                    destinationWordValue &= ~destinationBitMask;
                }

                if (++sourceBit == CardWordWidth)
                {
                    sourceWordValue = cardTable[++sourceWord];
                    sourceBit = 0;
                }

                if (copyNextCard && (sourceWordValue & (1u << sourceBit)) != 0)
                {
                    destinationWordValue |= destinationBitMask;
                }

                if (++destinationBit == CardWordWidth)
                {
                    StoreCompactionCardWord(cardTable, cardBundleTable, interlockedBundles, destinationWord, destinationWordValue);
                    destinationWordValue = cardTable[++destinationWord];
                    destinationBit = 0;
                }
            }

            StoreCompactionCardWord(cardTable, cardBundleTable, interlockedBundles, destinationWord, destinationWordValue);
        }

        private static unsafe void StoreCompactionCardWord(
            uint* cardTable,
            uint* cardBundleTable,
            bool interlockedBundles,
            nuint word,
            uint value)
        {
            cardTable[word] = value;
            if (value != 0 && cardBundleTable is not null)
            {
                nuint bundle = word / CompactionCardBundleSize;
                SetBundleBits(&cardBundleTable[bundle / CardWordWidth], 1u << (int)(bundle % CardWordWidth), interlockedBundles);
            }
        }

        private static unsafe void SetCompactionCardBundles(
            uint* cardBundleTable,
            bool interlockedBundles,
            nuint startBundle,
            nuint endBundle)
        {
            nuint startWord = startBundle / CardWordWidth;
            int startBit = (int)(startBundle % CardWordWidth);
            if (startBundle == endBundle)
            {
                SetBundleBits(&cardBundleTable[startWord], 1u << startBit, interlockedBundles);
                return;
            }

            nuint endWord = endBundle / CardWordWidth;
            int endBit = (int)(endBundle % CardWordWidth);
            uint startMask = uint.MaxValue << startBit;
            uint endMask = (1u << endBit) - 1;
            if (startWord == endWord)
            {
                SetBundleBits(&cardBundleTable[startWord], startMask & endMask, interlockedBundles);
                return;
            }

            SetBundleBits(&cardBundleTable[startWord], startMask, interlockedBundles);
            if (endBit != 0)
            {
                SetBundleBits(&cardBundleTable[endWord], endMask, interlockedBundles);
            }

            for (nuint word = startWord + 1; word < endWord; word++)
            {
                cardBundleTable[word] = uint.MaxValue;
            }
        }

        private static unsafe byte* TreeSearch(byte* tree, byte* oldAddress)
        {
            byte* candidate = null;
            while (true)
            {
                if (tree < oldAddress)
                {
                    short rightChild = *(short*)(tree - (nint)(2 * sizeof(nuint)) + sizeof(short));
                    if (rightChild == 0)
                    {
                        break;
                    }

                    Debug.Assert(candidate is null || candidate < tree);
                    candidate = tree;
                    tree += rightChild;
                }
                else if (tree > oldAddress)
                {
                    short leftChild = *(short*)(tree - (nint)(2 * sizeof(nuint)));
                    if (leftChild == 0)
                    {
                        break;
                    }

                    tree += leftChild;
                }
                else
                {
                    break;
                }
            }

            return tree <= oldAddress ? tree : candidate is not null ? candidate : tree;
        }

        // These offsets match the default native plug headers; the native caller excludes FEATURE_STRUCTALIGN.
        private static unsafe nint NodeRelocationDistance(byte* node)
        {
            return *(nint*)(node - (nint)(3 * sizeof(nuint))) & ~(nint)3;
        }

        private static unsafe bool NodeIsLeft(byte* node)
        {
            return (*(nint*)(node - (nint)(3 * sizeof(nuint))) & 2) != 0;
        }

        private static unsafe nuint NodeGapSize(byte* node)
        {
            return *(nuint*)(node - (nint)(4 * sizeof(nuint)));
        }
    }
}
